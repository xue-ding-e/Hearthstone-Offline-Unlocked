using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

// Shared by the release launcher and the build-time binding scanner. Client assemblies are read as PE metadata only.
static partial class BindingScan
{
    sealed class Names : ISignatureTypeProvider<string,object>
    {
        public string GetPrimitiveType(PrimitiveTypeCode code) => "System."+code;
        public string GetTypeFromDefinition(MetadataReader r,TypeDefinitionHandle h,byte kind) => TypeName(r,h);
        public string GetTypeFromReference(MetadataReader r,TypeReferenceHandle h,byte kind) => TypeName(r,h);
        public string GetTypeFromSpecification(MetadataReader r,object c,TypeSpecificationHandle h,byte kind) => r.GetTypeSpecification(h).DecodeSignature(this,c);
        public string GetSZArrayType(string e) => e+"[]";
        public string GetArrayType(string e,ArrayShape s) => e+"["+new string(',',s.Rank-1)+"]";
        public string GetByReferenceType(string e) => e+"&";
        public string GetPointerType(string e) => e+"*";
        public string GetPinnedType(string e) => e;
        public string GetGenericInstantiation(string g,ImmutableArray<string> args) => g+"<"+string.Join(",",args)+">";
        public string GetGenericTypeParameter(object c,int i) => "!"+i;
        public string GetGenericMethodParameter(object c,int i) => "!!"+i;
        public string GetFunctionPointerType(MethodSignature<string> s) => "fn";
        public string GetModifiedType(string m,string t,bool required) => t;
    }
    static readonly Names Signatures=new Names();
    public static string TypeName(MetadataReader r,TypeDefinitionHandle h) {
        var t=r.GetTypeDefinition(h);
        if(!t.GetDeclaringType().IsNil) return TypeName(r,t.GetDeclaringType())+"+"+r.GetString(t.Name);
        string space=r.GetString(t.Namespace);
        return (space.Length==0?"":space+".")+r.GetString(t.Name);
    }
    public static string TypeName(MetadataReader r,TypeReferenceHandle h) {
        var t=r.GetTypeReference(h);
        if(t.ResolutionScope.Kind==HandleKind.TypeReference) return TypeName(r,(TypeReferenceHandle)t.ResolutionScope)+"+"+r.GetString(t.Name);
        string space=r.GetString(t.Namespace);
        return (space.Length==0?"":space+".")+r.GetString(t.Name);
    }
    public sealed partial class Client : IDisposable
    {
        readonly List<(string assembly,PEReader pe,MetadataReader md)> modules=new List<(string,PEReader,MetadataReader)>();
        readonly Dictionary<string,(string assembly,MetadataReader md,TypeDefinitionHandle def)> types=new Dictionary<string,(string,MetadataReader,TypeDefinitionHandle)>(StringComparer.Ordinal);
        readonly Dictionary<(string assembly,string name),TypeDefinitionHandle> declared = new Dictionary<(string,string),TypeDefinitionHandle>();
        readonly bool fullClient;
        public Client(IEnumerable<string> folders,bool fullClient=false) {
            this.fullClient=fullClient;
            try {
                foreach(string folder in folders.Where(Directory.Exists))
                    foreach(string dll in Directory.GetFiles(folder,"*.dll").OrderBy(p=>p,StringComparer.Ordinal)) {
                        if(fullClient) SoloStone.Safety.NoLinks(dll);
                        PEReader pe=null;
                        try {
                            pe=new PEReader(File.OpenRead(dll));
                            if(!pe.HasMetadata) continue;
                            var md=pe.GetMetadataReader();
                            string name=md.GetString(md.GetAssemblyDefinition().Name);
                            modules.Add((name,pe,md));
                            pe=null; // ownership transferred to modules
                            foreach(var h in md.TypeDefinitions) {
                                string full=TypeName(md,h);
                                declared[(name,full)]=h;
                                if(!types.ContainsKey(full)) types[full]=(name,md,h);
                            }
                        } catch(BadImageFormatException) when(!fullClient) { }
                        finally { pe?.Dispose(); }
                    }
            } catch { Dispose(); throw; }
        }
        public void Dispose() {
            foreach(var module in modules) module.pe.Dispose();
            modules.Clear();
        }
        public bool HasAssembly(string name) => modules.Any(m=>string.Equals(m.assembly,name,StringComparison.OrdinalIgnoreCase));
        // Null: present. Otherwise why not. Mirrors ClientBindings.Missing.
        public string Problem(string row) {
            var alternatives=ClientBindings.Alternatives(row).Select(option=>option.Split('\t')).ToArray();
            if(!ClientBindings.ValidAlternatives(alternatives)) return "unreadable row: "+row;
            var problems=alternatives.Select(option=>Problem(option,alternatives.Length>1)).ToArray();
            return problems.Any(problem=>problem==null)?null:string.Join(" or ",problems);
        }
        string Problem(string[] p,bool exactAlternative) {
            string kind=p[0], assembly=p[1], type=p[2], member=p[3], signature=p[4];
            if(kind=="A") return HasAssembly(assembly)?null:"assembly not in references: "+assembly;
            if(!types.TryGetValue(type,out var found)) return "type not found: "+type;
            if(assembly!="*" && assembly!=found.assembly) {
                if(!declared.TryGetValue((assembly,type),out var handle)) return "type not found in "+assembly+": "+type;
                found=(assembly,modules.First(m=>m.assembly==assembly).md,handle);
            }
            if(kind=="T") return null;
            for(int depth=0;depth<32;depth++) {
                var def=found.md.GetTypeDefinition(found.def);
                if(Declares(found.md,def,kind,member,signature,exactAlternative)) return null;
                if(exactAlternative || kind=="C") break;
                string next=BaseName(found.md,def);
                if(next==null || !types.TryGetValue(next,out found)) {
                    // The chain left the client DLLs for the core library, which references/game does not hold. This runtime's copy answers for object, Enum, Exception and the like.
                    for(var core=fullClient || next==null?null:Type.GetType(next,false);core!=null;core=core.BaseType)
                        if(core.GetMember(member,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly).Length!=0) return null;
                    break;
                }
            }
            return "member not found: "+type+"."+member+" "+signature;
        }
        static string BaseName(MetadataReader md,TypeDefinition def) {
            var b=def.BaseType;
            if(b.IsNil) return null;
            if(b.Kind==HandleKind.TypeDefinition) return TypeName(md,(TypeDefinitionHandle)b);
            if(b.Kind==HandleKind.TypeReference) return TypeName(md,(TypeReferenceHandle)b);
            if(b.Kind==HandleKind.TypeSpecification) {
                var reader=md.GetBlobReader(md.GetTypeSpecification((TypeSpecificationHandle)b).Signature);
                if(reader.ReadSignatureTypeCode()!=SignatureTypeCode.GenericTypeInstance) return null;
                reader.ReadCompressedInteger(); var inner=reader.ReadTypeHandle();
                return inner.Kind==HandleKind.TypeDefinition?TypeName(md,(TypeDefinitionHandle)inner):inner.Kind==HandleKind.TypeReference?TypeName(md,(TypeReferenceHandle)inner):null;
            }
            return null;
        }
        // AccessTools.EnumeratorMoveNext: the first newobj in the method must make a type with a MoveNext. An existing method is not enough: a transpiler on it needs that MoveNext.
        bool IsIterator(MetadataReader md,MethodDefinition method) {
            if(method.RelativeVirtualAddress==0) return false;
            var il=modules.First(m=>m.md==md).pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
            while(il.RemainingBytes>0) {
                int first=il.ReadByte();
                var op=OpOf(first==0xFE?0xFE00|il.ReadByte():first);
                if(op==OpCodes.Newobj) {
                    var made=(EntityHandle)MetadataTokens.Handle(il.ReadInt32());
                    // A method in a generic class makes its iterator through a type specification.
                    TypeDefinitionHandle owner=default(TypeDefinitionHandle);
                    if(made.Kind==HandleKind.MethodDefinition) owner=md.GetMethodDefinition((MethodDefinitionHandle)made).GetDeclaringType();
                    else if(made.Kind==HandleKind.MemberReference) {
                        var parent=md.GetMemberReference((MemberReferenceHandle)made).Parent;
                        if(parent.Kind==HandleKind.TypeDefinition) owner=(TypeDefinitionHandle)parent;
                        else if(parent.Kind==HandleKind.TypeSpecification) {
                            var reader=md.GetBlobReader(md.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
                            if(reader.ReadSignatureTypeCode()==SignatureTypeCode.GenericTypeInstance) { reader.ReadCompressedInteger(); var inner=reader.ReadTypeHandle(); if(inner.Kind==HandleKind.TypeDefinition) owner=(TypeDefinitionHandle)inner; }
                        }
                    }
                    if(owner.IsNil) return false;
                    return md.GetTypeDefinition(owner).GetMethods().Any(h=>md.GetString(md.GetMethodDefinition(h).Name)=="MoveNext");
                }
                switch(op.OperandType) {
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: il.ReadByte(); break;
                    case OperandType.InlineVar: il.ReadUInt16(); break;
                    case OperandType.InlineI8: case OperandType.InlineR: il.ReadInt64(); break;
                    case OperandType.InlineSwitch: { int n=il.ReadInt32(); for(int i=0;i<n;i++) il.ReadInt32(); break; }
                    case OperandType.ShortInlineR: il.ReadSingle(); break;
                    default: il.ReadInt32(); break;
                }
            }
            return false;
        }
        static Dictionary<int,OpCode> opTable;
        public static OpCode OpOf(int value) {
            if(opTable==null) opTable=typeof(OpCodes).GetFields(BindingFlags.Public|BindingFlags.Static).Select(f=>(OpCode)f.GetValue(null)).ToDictionary(o=>(int)(ushort)o.Value);
            return opTable[value];
        }
        bool Declares(MetadataReader md,TypeDefinition def,string kind,string member,string signature,bool exactAlternative) {
            if(kind=="F") { foreach(var h in def.GetFields()) { var f=md.GetFieldDefinition(h); if(md.GetString(f.Name)==member && (signature=="*" || f.DecodeSignature(Signatures,null)==signature)) return true; } return false; }
            if(kind=="P") { foreach(var h in def.GetProperties()) if(md.GetString(md.GetPropertyDefinition(h).Name)==member) return true; return false; }
            foreach(var h in def.GetMethods()) {
                var m=md.GetMethodDefinition(h);
                if(md.GetString(m.Name)!=member || exactAlternative && m.RelativeVirtualAddress==0) continue;
                var s=m.DecodeSignature(Signatures,null);
                string parameters="("+string.Join(",",s.ParameterTypes)+")";
                if(signature!="*" && signature!=parameters && signature!=s.ReturnType+parameters) continue;
                if(kind!="E" || IsIterator(md,m)) return true;
            }
            return false;
        }
    }

}
