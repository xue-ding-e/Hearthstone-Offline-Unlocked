using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

// Verify the exact client IL shapes that NativeTouchUiOption's two transpilers match and rewrite,
// using pure metadata inspection (no Unity load, no extra client assemblies required).
internal static class TouchUiTranspilerChecks
{
    private readonly struct Instruction
    {
        internal readonly int Offset;
        internal readonly OpCode Op;
        internal readonly string Target;
        internal readonly int BranchTarget;
        internal Instruction(int offset, OpCode op, string target, int branchTarget)
        {
            Offset = offset; Op = op; Target = target; BranchTarget = branchTarget;
        }
    }

    internal static void Run(string gameReferences, Action<bool, string> check)
    {
        using var pe = new PEReader(File.OpenRead(Path.Combine(gameReferences, "Assembly-CSharp.dll")));
        var metadata = pe.GetMetadataReader();
        TypeDefinition Type(string name) => metadata.GetTypeDefinition(metadata.TypeDefinitions.Single(handle => {
            var type = metadata.GetTypeDefinition(handle);
            return type.GetDeclaringType().IsNil && metadata.GetString(type.Name) == name;
        }));
        MethodDefinition Method(TypeDefinition type, string name) => metadata.GetMethodDefinition(type.GetMethods().Single(handle =>
            metadata.GetString(metadata.GetMethodDefinition(handle).Name) == name));

        var awake = Decode(pe.GetMethodBody(Method(Type("OptionsMenu"), "Awake").RelativeVirtualAddress).GetILBytes(), metadata);
        int phone = awake.FindIndex(op => op.Op == OpCodes.Ldsfld && op.Target == "UniversalInputManager.UsePhoneUI");
        int phoneLast = awake.FindLastIndex(op => op.Op == OpCodes.Ldsfld && op.Target == "UniversalInputManager.UsePhoneUI");
        int list = awake.FindIndex(op => (op.Op == OpCodes.Call || op.Op == OpCodes.Callvirt) && op.Target == "OptionsMenu.GetGoodGraphicsResolution");
        int listLast = awake.FindLastIndex(op => (op.Op == OpCodes.Call || op.Op == OpCodes.Callvirt) && op.Target == "OptionsMenu.GetGoodGraphicsResolution");
        check(phone >= 0 && phone == phoneLast && phone + 4 < awake.Count
            && awake[phone + 1].Op == OpCodes.Call && awake[phone + 1].Target.EndsWith(".op_Implicit", StringComparison.Ordinal)
            && (awake[phone + 2].Op == OpCodes.Brtrue || awake[phone + 2].Op == OpCodes.Brtrue_S)
            && awake[phone + 3].Op == OpCodes.Ldarg_0
            && awake[phone + 4].Op == OpCodes.Ldfld && awake[phone + 4].Target == "OptionsMenu.m_graphicsRes"
            && list > phone + 4 && list == listLast,
            "OptionsMenu.Awake must match PatchGraphicsSetup's UsePhoneUI guard and GetGoodGraphicsResolution call site");

        var release = Decode(pe.GetMethodBody(Method(Type("InputManager"), "HandleLeftMouseUp").RelativeVirtualAddress).GetILBytes(), metadata);
        int save = release.FindIndex(op => op.Op == OpCodes.Ldfld && op.Target == "InputManager.m_lastObjectMousedDown");
        int pack = release.FindIndex(op => (op.Op == OpCodes.Call || op.Op == OpCodes.Callvirt) && op.Target == "GameOpenPack.HandleClick");
        int packLast = release.FindLastIndex(op => (op.Op == OpCodes.Call || op.Op == OpCodes.Callvirt) && op.Target == "GameOpenPack.HandleClick");
        int hit = pack + 2;
        bool shapeOk = save >= 0 && save + 1 < release.Count && release[save + 1].Op == OpCodes.Stloc_0
            && pack > save && pack == packLast && hit + 1 < release.Count
            && (release[pack + 1].Op == OpCodes.Br || release[pack + 1].Op == OpCodes.Br_S)
            && (release[hit].Op == OpCodes.Ldloca_S || release[hit].Op == OpCodes.Ldloca)
            && (release[hit + 1].Op == OpCodes.Call || release[hit + 1].Op == OpCodes.Callvirt)
            && release[hit + 1].Target == "RaycastHit.get_transform";
        int cleanup = shapeOk ? release.FindIndex(op => op.Offset == release[pack + 1].BranchTarget) : -1;
        bool cleanupOk = cleanup > pack && cleanup + 4 < release.Count
            && (release[cleanup + 4].Op == OpCodes.Call || release[cleanup + 4].Op == OpCodes.Callvirt)
            && release[cleanup + 4].Target == "InputManager.CancelOption";
        check(shapeOk && cleanupOk,
            "InputManager.HandleLeftMouseUp must match PatchMiniHandRelease's dispatch site and release-cleanup branch target");
        Console.WriteLine($"TOUCH_UI_IL awake={awake.Count} phone={phone} list={list} release={release.Count} save={save} pack={pack} cleanup={cleanup}");
    }

    private static List<Instruction> Decode(byte[] il, MetadataReader metadata)
    {
        var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null))
            .ToDictionary(op => unchecked((ushort)op.Value));
        var list = new List<Instruction>();
        for (int i = 0; i < il.Length;)
        {
            int offset = i;
            ushort code = il[i++];
            if (code == 0xfe) code = (ushort)(0xfe00 | il[i++]);
            var op = opcodes[code];
            string target = "";
            int branch = -1;
            int size = op.OperandType switch {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                _ => 4
            };
            if (op.OperandType == OperandType.ShortInlineBrTarget) branch = i + size + (sbyte)il[i];
            else if (op.OperandType == OperandType.InlineBrTarget) branch = i + size + BitConverter.ToInt32(il, i);
            else if (op.OperandType == OperandType.InlineMethod || op.OperandType == OperandType.InlineField || op.OperandType == OperandType.InlineTok)
                target = MemberName(metadata, MetadataTokens.EntityHandle(BitConverter.ToInt32(il, i)));
            list.Add(new Instruction(offset, op, target, branch));
            i += size;
        }
        return list;
    }

    private static string MemberName(MetadataReader metadata, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.MethodDefinition)
        {
            var m = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
            return metadata.GetString(metadata.GetTypeDefinition(m.GetDeclaringType()).Name) + "." + metadata.GetString(m.Name);
        }
        if (handle.Kind == HandleKind.FieldDefinition)
        {
            var f = metadata.GetFieldDefinition((FieldDefinitionHandle)handle);
            return metadata.GetString(metadata.GetTypeDefinition(f.GetDeclaringType()).Name) + "." + metadata.GetString(f.Name);
        }
        if (handle.Kind == HandleKind.MemberReference)
        {
            var r = metadata.GetMemberReference((MemberReferenceHandle)handle);
            string owner = r.Parent.Kind == HandleKind.TypeReference
                ? metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)r.Parent).Name)
                : r.Parent.Kind == HandleKind.TypeDefinition
                    ? metadata.GetString(metadata.GetTypeDefinition((TypeDefinitionHandle)r.Parent).Name)
                    : "generic";
            return owner + "." + metadata.GetString(r.Name);
        }
        return "";
    }
}
