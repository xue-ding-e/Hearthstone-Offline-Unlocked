using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class PinnedSubSpellHooks
{
    internal const string ClientLibrary = "references/game/Assembly-CSharp.dll", BuiltPlugin = "plugin/bin/Release/net48/HSNativeUIProbe.dll";

    internal static void Run()
    {
        void Check(bool value, string name) { if (!value) throw new Exception(name); }
        // SHA-256 of Assembly-CSharp.dll for 37.0.0.254477, 37.0.2.256589 and 37.2.0.258741. The hook names and signatures checked below are
        // read with Mono.Cecil, and the production plugin patches those methods by name, so an uninspected client
        // must fail here until the hooks are inspected again. The IL checks keep the FX telemetry passive: it may observe sub-spell
        // loading and attaching but never create, attach or drive a native spell or write a native field, because presentation must
        // not change gameplay or RNG.
        using (var hash = System.Security.Cryptography.SHA256.Create())
        {
            string digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(ClientLibrary))).Replace("-", "").ToLowerInvariant();
            Check(digest == "786376bddad544709639d4b3ab60ce8799d4b1c6c7d7fc4c225ce79fe07228c6"
                || digest == "2408c5eae3d5ab083b8b290a7278147159e79a3c6e72e1d922ef44028ed16afb"
                || digest == "65e8b8e52c0cf9a62da3c9e649dfd470dbb3b1d64ba9f2fe772245b7e9b60b88", "pinned client assembly hash");
        }
        using (var native = ModuleDefinition.ReadModule(ClientLibrary))
        using (var plugin = ModuleDefinition.ReadModule(BuiltPlugin))
        {
            CheckLocalStuckReconnect(native, plugin);
            CheckLocalBigCardLoad(native, plugin);
            var controller = native.Types.Single(t => t.Name == "SpellController");
            var wait = controller.Methods.Single(m => m.Name == "WaitForCardsThenDoTaskList");
            var startupCalls = IteratorCalls(wait).ToList();
            int dispatch = startupCalls.FindIndex(m => m.Name == "OnProcessTaskList");
            Check(dispatch >= 0 && startupCalls.Count(m => m.Name == "IsCardBusy") == 2
                && startupCalls.FindLastIndex(m => m.Name == "IsCardBusy") < dispatch,
                "pinned iterator checks card readiness before dispatch");
            var sub = native.Types.Single(t => t.Name == "SubSpellController");
            var instance = sub.NestedTypes.Single(t => t.Name == "SubSpellInstance");
            foreach (string field in new[] { "SubSpellStartTask", "SpellInstance", "SpellLoaded" })
                Check(instance.Fields.Any(f => f.Name == field), "pinned sub-spell field " + field);
            foreach (var row in new[] {
                (Name: "GetSubSpellInstanceForTasklist", Result: "SubSpellController/SubSpellInstance", Args: new[] { "PowerTaskList" }),
                (Name: "OnSubSpellLoadAttempted", Result: "System.Void", Args: new[] { "AssetReference", "UnityEngine.GameObject", "System.Object" }),
                (Name: "AttachTasklistToSubSpell", Result: "System.Boolean", Args: new[] { "PowerTaskList", "SubSpellController/SubSpellInstance" }),
                (Name: "OnSubSpellFinished", Result: "System.Void", Args: new[] { "Spell", "System.Object" }),
                (Name: "OnSubSpellStateFinished", Result: "System.Void", Args: new[] { "Spell", "SpellStateType", "System.Object" }) })
                Check(sub.Methods.Any(m => m.Name == row.Name && m.ReturnType.FullName == row.Result
                    && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(row.Args)), "pinned hook " + row.Name);
            var telemetry = plugin.Types.Single(t => t.Name == "NativeFxTelemetry");
            var install = telemetry.Methods.Single(m => m.Name == "InstallHooks");
            foreach (string name in new[] { "GetSubSpellInstanceForTasklist", "OnSubSpellLoadAttempted", "AttachTasklistToSubSpell", "OnSubSpellFinished", "OnSubSpellStateFinished" })
                Check(install.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == name), "production installs " + name);
            foreach (var method in telemetry.Methods.Where(m => m.Name.Contains("Finalizer")))
                Check(method.ReturnType.FullName == "System.Void" && method.Parameters.All(p => p.Name != "__args" && !p.ParameterType.IsByReference),
                    "compiled passive finalizer " + method.Name);
            foreach (var method in telemetry.Methods.Where(m => m.HasBody))
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.OpCode == OpCodes.Stfld || instruction.OpCode == OpCodes.Stsfld)
                    Check(((FieldReference)instruction.Operand).DeclaringType.Scope.Name != "Assembly-CSharp", "no native field writes");
                if (instruction.Operand is MethodReference called && called.DeclaringType.Scope.Name == "Assembly-CSharp")
                    Check(!new[] { "GetSpell", "CreateSpell", "InstantiatePrefab", "ActivateState", "AttachTasklistToSubSpell", "AttachPowerTaskList" }.Contains(called.Name),
                        "telemetry never drives native spell lifecycle " + called.FullName);
            }
        }
        Console.WriteLine("PASS pinned sub-spell declarations, installed hooks and compiled passive IL");
    }

    private static void CheckLocalStuckReconnect(ModuleDefinition native, ModuleDefinition plugin)
    {
        const string hookName = "ReconnectIfStuck", timer = "m_reconnectIfStuckTimer";
        void Check(bool value, string name) { if (!value) throw new Exception(name); }
        bool Calls(MethodDefinition method, string type, string name) => method.Body.Instructions.Any(i =>
            i.Operand is MethodReference called && called.DeclaringType.Name == type && called.Name == name);
        var gameState = native.Types.Single(t => t.Name == "GameState");
        var reconnect = gameState.Methods.Single(m => m.Name == hookName);
        Check(reconnect.Parameters.Count == 0 && reconnect.ReturnType.FullName == "System.Boolean"
            && Calls(reconnect, "Network", "DisconnectFromGameServer")
            && Calls(gameState.Methods.Single(m => m.Name == "CheckReconnectIfStuck"), "GameState", hookName),
            "pinned stuck timer reaches the reconnect/disconnect path");
        Check(gameState.Fields.Any(f => f.Name == timer && f.FieldType.FullName == "System.Single" && !f.IsStatic && !f.IsInitOnly),
            "pinned reconnect timer is writable instance storage");
        var bridge = plugin.Types.Single(t => t.Name == "ClientBridge");
        var install = bridge.Methods.Single(m => m.Name == "Initialize");
        Check(Calls(install, "ClientBridge", "InstallReconnect") && bridge.Methods.Single(m => m.Name == "InstallReconnect")
            .Body.Instructions.Count(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == hookName) == 2,
            "production registers the stuck reconnect prefix");
        var prefix = bridge.Methods.Single(m => m.Name == hookName);
        Check(prefix.Parameters.Any(p => p.Name == "___" + timer && p.ParameterType.FullName == "System.Single&")
            && prefix.Parameters.Any(p => p.Name == "__result" && p.ParameterType.FullName == "System.Boolean&")
            && Calls(prefix, "NativeLocalReconnect", "ShouldRunNativeReconnect")
            && Calls(prefix, "NativeBigCardLoadRecovery", "ReleaseOrphanedHistory")
            && !Calls(prefix, "Network", "DisconnectFromGameServer") && !Calls(prefix, "NativeMatch", "StopNpc"),
            "compiled reconnect prefix uses local recovery without disconnecting the match");
        Console.WriteLine("PASS pinned native reconnect and compiled local timeout hook");
    }

    private static System.Collections.Generic.IEnumerable<MethodReference> IteratorCalls(MethodDefinition factory)
    {
        var iterator = factory.Body.Instructions.Single(i => i.OpCode == OpCodes.Newobj);
        return ((MethodReference)iterator.Operand).DeclaringType.Resolve().Methods.Single(m => m.Name == "MoveNext")
            .Body.Instructions.Where(i => i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
            .Select(i => (MethodReference)i.Operand);
    }

    private static void CheckLocalBigCardLoad(ModuleDefinition native, ModuleDefinition plugin)
    {
        const string loaded = "BigCardLoadedCallback", waiting = "WaitForCardLoadedAndCreateBigCard";
        var history = native.Types.Single(t => t.Name == "HistoryManager");
        var callback = history.Methods.Single(m => m.Name == loaded);
        var start = history.Methods.Single(m => m.Name == waiting);
        const string events = "ContinueWithSecretEvents";
        foreach (string type in new[] { "SecretSpellController", "SigilSpellController", "SideQuestSpellController" })
        {
            var iterator = native.Types.Single(t => t.Name == type).Methods.Single(m => m.Name == events);
            var calls = IteratorCalls(iterator).Select(m => m.Name).ToList();
            int check = calls.IndexOf("HasBigCard");
            if (check < 0 || !calls.Skip(check).Take(3).SequenceEqual(new[] { "HasBigCard", "Get", "NotifyOfSecretSpellFinished" })
                || calls.IndexOf("FireTriggerSpell") <= check)
                throw new Exception("pinned preview wait or trigger continuation changed for " + type);
        }
        if (callback.ReturnType.FullName != "System.Void" || !callback.Parameters.Select(p => p.ParameterType.FullName)
            .SequenceEqual(new[] { "AssetReference", "UnityEngine.GameObject", "System.Object" })
            || start.ReturnType.FullName != "System.Collections.IEnumerator" || !start.Parameters.Select(p => p.ParameterType.FullName)
                .SequenceEqual(new[] { "HistoryManager/BigCardEntry" }))
            throw new Exception("pinned history load callback declarations changed");
        var hooks = plugin.Types.Single(t => t.Name == "NativeBigCardLoadRecovery");
        var install = hooks.Methods.Single(m => m.Name == "Initialize");
        var onLoaded = hooks.Methods.Single(m => m.Name == "OnLoaded");
        var names = install.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr).Select(i => (string)i.Operand).ToArray();
        var completion = hooks.Methods.Single(m => m.Name == "CompleteFailedLoad");
        var fast = history.Methods.Single(m => m.Name == "CreateFastBigCardFromMetaData");
        bool noOpFastFinish = fast.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldftn)
            .Select(i => (MethodReference)i.Operand).Where(m => m.Name.StartsWith("<CreateFastBigCardFromMetaData>b__", StringComparison.Ordinal))
            .Count(m => m.Resolve().Body.Instructions.All(i => i.OpCode == OpCodes.Ret || i.OpCode == OpCodes.Nop)) == 2;
        if (!names.Contains(loaded) || !names.Contains(waiting) || !names.Contains("OnLoaded") || !names.Contains("OnWaiting")
            || !names.Contains(events) || !names.Contains("SkipFailedSecretPreview")
            || !names.Contains("OnRequested") || !IteratorCalls(start).Any(m => m.Name == "InstantiatePrefab"
                && m.DeclaringType.Name == "IAssetLoader" && m.ReturnType.FullName == "System.Boolean"
                && m.Parameters.Count == 4 && m.Parameters[2].ParameterType.FullName == "System.Object")
            || !noOpFastFinish
            || !onLoaded.Body.Instructions.Any(i => i.Operand is MethodReference called && called.Name == "TryClaim")
            || !onLoaded.Body.Instructions.Any(i => i.Operand is MethodReference called && called.Name == "CompleteFailedLoad")
            || !completion.Body.Instructions.Any(i => i.Operand is MethodReference called && called.Name == "GetCurrentBigCard")
            || !names.Contains("m_pendingBigCardEntry"))
            throw new Exception("compiled history recovery lost its native callbacks or generation/owner checks");
        Console.WriteLine("PASS pinned history load callbacks and compiled ownership checks");
    }
}
