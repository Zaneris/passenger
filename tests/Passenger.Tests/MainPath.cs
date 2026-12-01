using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Passenger.Tests;

/// <summary>What a built app's Main makes the runtime load before its first branch is taken, read from the IL: the types
/// Main's instructions, locals and handlers name, then what the app's methods it calls name in turn, but a method kept
/// from inlining (compiled only once called), with the static constructors their types and static fields run, the value
/// types their types' fields hold, Main's attributes and the module's initializer, each named with the assembly the
/// runtime takes it from.</summary>
internal static class MainPath
{
    /// <summary>Each type Main names from outside its own assembly, else each the rest of its path names from outside the
    /// runtime's core library, in words.</summary>
    public static IReadOnlyList<string> Outside(string assembly)
    {
        using PEReader pe = new(File.OpenRead(assembly));
        MetadataReader metadata = pe.GetMetadataReader();
        MethodDefinitionHandle main = (MethodDefinitionHandle)MetadataTokens.EntityHandle(pe.PEHeaders.CorHeader!.EntryPointTokenOrRelativeVirtualAddress);
        Names names = new(metadata);
        List<string> found = [.. Read(pe, metadata, main).Types.Where(t => t.Kind == HandleKind.TypeReference).Select(t => $"Main names {names.Of(t)}")];
        if (found.Count > 0)
        {
            // Compiling Main loads those already: the rest of its path could only add to them.
            return found;
        }
        foreach (CustomAttributeHandle attribute in metadata.GetMethodDefinition(main).GetCustomAttributes())
        {
            found.AddRange(names.OutsideCore(Members(metadata, metadata.GetCustomAttribute(attribute).Constructor).Types, "Main's attributes"));
        }
        Queue<MethodDefinitionHandle> path = new([main]);
        HashSet<MethodDefinitionHandle> read = [main];
        HashSet<TypeDefinitionHandle> owners = [];
        HashSet<TypeDefinitionHandle> initialized = [];
        void Reach(MethodDefinitionHandle? method)
        {
            if (method is { } reached && read.Add(reached))
            {
                path.Enqueue(reached);
            }
        }
        Reach(StaticConstructorOf(metadata, metadata.TypeDefinitions.First()));
        while (path.Count > 0)
        {
            MethodDefinitionHandle method = path.Dequeue();
            Reached named = Read(pe, metadata, method);
            if (method != main)
            {
                found.AddRange(names.OutsideCore(named.Types, names.Of(method)));
            }
            TypeDefinitionHandle owner = metadata.GetMethodDefinition(method).GetDeclaringType();
            owners.Add(owner);
            if (!metadata.GetTypeDefinition(owner).Attributes.HasFlag(TypeAttributes.BeforeFieldInit) && initialized.Add(owner))
            {
                Reach(StaticConstructorOf(metadata, owner));
            }
            foreach (FieldDefinition field in named.Fields.Select(metadata.GetFieldDefinition))
            {
                owners.Add(field.GetDeclaringType());
                if (field.Attributes.HasFlag(FieldAttributes.Static) && initialized.Add(field.GetDeclaringType()))
                {
                    Reach(StaticConstructorOf(metadata, field.GetDeclaringType()));
                }
            }
            foreach (MethodDefinitionHandle called in named.Methods.Where(m => !KeptFromInlining(metadata, m)))
            {
                Reach(called);
            }
        }
        foreach (TypeDefinitionHandle owner in owners)
        {
            foreach (FieldDefinitionHandle field in metadata.GetTypeDefinition(owner).GetFields())
            {
                Types types = new();
                if (metadata.GetFieldDefinition(field).DecodeSignature(types, null))
                {
                    found.AddRange(names.OutsideCore(types.Named, $"{names.Of(owner)}'s field {metadata.GetString(metadata.GetFieldDefinition(field).Name)}"));
                }
            }
        }
        return [.. found.Distinct()];
    }

    /// <summary>What one method names: the app's own methods and fields, and every type, its own or another assembly's.</summary>
    private sealed record Reached(List<MethodDefinitionHandle> Methods, List<FieldDefinitionHandle> Fields, HashSet<EntityHandle> Types);

    private static Reached Read(PEReader pe, MetadataReader metadata, MethodDefinitionHandle handle)
    {
        Reached reached = new([], [], []);
        MethodDefinition method = metadata.GetMethodDefinition(handle);
        if (method.RelativeVirtualAddress == 0)
        {
            return reached;
        }
        MethodBodyBlock body = pe.GetMethodBody(method.RelativeVirtualAddress);
        Types types = new();
        if (!body.LocalSignature.IsNil)
        {
            metadata.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(types, null);
        }
        reached.Types.UnionWith(types.Named);
        reached.Types.UnionWith(body.ExceptionRegions.Where(r => r.Kind == ExceptionRegionKind.Catch).Select(r => r.CatchType));
        BlobReader il = body.GetILReader();
        while (il.RemainingBytes > 0)
        {
            int code = il.ReadByte();
            code = code == 0xFE ? 0xFE00 | il.ReadByte() : code;
            // Every instruction whose operand is a type, a member or a signature; ldstr's is a string.
            if (code is 0x27 or 0x28 or 0x29 or 0x6F or 0x70 or 0x71 or 0x73 or 0x74 or 0x75 or 0x79 or (>= 0x7B and <= 0x81) or 0x8C or 0x8D
                or 0x8F or 0xA3 or 0xA4 or 0xA5 or 0xC2 or 0xC6 or 0xD0 or 0xFE06 or 0xFE07 or 0xFE15 or 0xFE16 or 0xFE1C)
            {
                EntityHandle token = MetadataTokens.EntityHandle(il.ReadInt32());
                Reached members = Members(metadata, token);
                reached.Methods.AddRange(members.Methods);
                reached.Fields.AddRange(members.Fields);
                reached.Types.UnionWith(members.Types);
            }
            else
            {
                // Its size first: a switch's is read from its operand, which the offset must then pass.
                int operand = DroppedTasks.OperandSize(ref il, code);
                il.Offset += operand;
            }
        }
        return reached;
    }

    /// <summary>What a token names: a method or field of the app's, a member of another assembly's type with the types of
    /// its signature, a type, or a signature's types.</summary>
    private static Reached Members(MetadataReader metadata, EntityHandle token)
    {
        Reached reached = new([], [], []);
        Types types = new();
        switch (token.Kind)
        {
            case HandleKind.MethodDefinition:
                reached.Methods.Add((MethodDefinitionHandle)token);
                reached.Types.Add(metadata.GetMethodDefinition((MethodDefinitionHandle)token).GetDeclaringType());
                break;
            case HandleKind.FieldDefinition:
                reached.Fields.Add((FieldDefinitionHandle)token);
                reached.Types.Add(metadata.GetFieldDefinition((FieldDefinitionHandle)token).GetDeclaringType());
                break;
            case HandleKind.MethodSpecification:
                MethodSpecification generic = metadata.GetMethodSpecification((MethodSpecificationHandle)token);
                generic.DecodeSignature(types, null);
                Reached method = Members(metadata, generic.Method);
                reached.Methods.AddRange(method.Methods);
                reached.Types.UnionWith(method.Types);
                break;
            case HandleKind.MemberReference:
                MemberReference member = metadata.GetMemberReference((MemberReferenceHandle)token);
                reached.Types.UnionWith(Members(metadata, member.Parent).Types);
                if (member.GetKind() == MemberReferenceKind.Method)
                {
                    member.DecodeMethodSignature(types, null);
                }
                else
                {
                    member.DecodeFieldSignature(types, null);
                }
                break;
            case HandleKind.TypeSpecification:
                metadata.GetTypeSpecification((TypeSpecificationHandle)token).DecodeSignature(types, null);
                break;
            case HandleKind.StandaloneSignature:
                metadata.GetStandaloneSignature((StandaloneSignatureHandle)token).DecodeMethodSignature(types, null);
                break;
            case HandleKind.TypeReference or HandleKind.TypeDefinition:
                reached.Types.Add(token);
                break;
        }
        reached.Types.UnionWith(types.Named);
        return reached;
    }

    private static bool KeptFromInlining(MetadataReader metadata, MethodDefinitionHandle method) =>
        metadata.GetMethodDefinition(method).ImplAttributes.HasFlag(MethodImplAttributes.NoInlining);

    private static MethodDefinitionHandle? StaticConstructorOf(MetadataReader metadata, TypeDefinitionHandle type) =>
        metadata.GetTypeDefinition(type).GetMethods().Where(m => metadata.StringComparer.Equals(metadata.GetMethodDefinition(m).Name, ".cctor"))
            .Select(m => (MethodDefinitionHandle?)m).FirstOrDefault();

    /// <summary>Types' names, and the assembly the runtime takes another assembly's type from, through its forwarders.</summary>
    private sealed class Names(MetadataReader metadata)
    {
        private static readonly Assembly Core = typeof(object).Assembly;

        /// <summary>Each type of another assembly the runtime takes from outside its core library, as said in a place.</summary>
        public IEnumerable<string> OutsideCore(IEnumerable<EntityHandle> types, string where) =>
            types.Where(t => t.Kind == HandleKind.TypeReference && Loaded((TypeReferenceHandle)t)?.Assembly != Core)
                .Select(t => $"{where} names {Of(t)}, which the runtime takes from {Loaded((TypeReferenceHandle)t)?.Assembly.GetName().Name ?? "an assembly it may not find"}");

        public string Of(EntityHandle type) => type.Kind switch
        {
            HandleKind.TypeReference => $"{Full((TypeReferenceHandle)type)} ({Scope((TypeReferenceHandle)type)})",
            HandleKind.TypeDefinition => metadata.GetString(metadata.GetTypeDefinition((TypeDefinitionHandle)type).Name),
            _ => type.Kind.ToString(),
        };

        public string Of(MethodDefinitionHandle method) =>
            $"{Of(metadata.GetMethodDefinition(method).GetDeclaringType())}.{metadata.GetString(metadata.GetMethodDefinition(method).Name)}";

        private readonly Dictionary<TypeReferenceHandle, Type?> loaded = [];

        private Type? Loaded(TypeReferenceHandle type)
        {
            if (!loaded.TryGetValue(type, out Type? found))
            {
                try
                {
                    found = Assembly.Load(metadata.GetAssemblyReference(ScopeOf(type)).GetAssemblyName()).GetType(Full(type), throwOnError: false);
                }
                catch (Exception error) when (error is FileNotFoundException or FileLoadException or BadImageFormatException)
                {
                    found = null;
                }
                loaded[type] = found;
            }
            return found;
        }

        private string Scope(TypeReferenceHandle type) => metadata.GetString(metadata.GetAssemblyReference(ScopeOf(type)).Name);

        private AssemblyReferenceHandle ScopeOf(TypeReferenceHandle type)
        {
            EntityHandle scope = metadata.GetTypeReference(type).ResolutionScope;
            return scope.Kind == HandleKind.TypeReference ? ScopeOf((TypeReferenceHandle)scope) : (AssemblyReferenceHandle)scope;
        }

        /// <summary>A type's name as reflection takes it, a nested one's after its outer's and a +.</summary>
        private string Full(TypeReferenceHandle type)
        {
            TypeReference reference = metadata.GetTypeReference(type);
            string name = metadata.GetString(reference.Name);
            return reference.ResolutionScope.Kind == HandleKind.TypeReference ? $"{Full((TypeReferenceHandle)reference.ResolutionScope)}+{name}"
                : reference.Namespace.IsNil ? name : $"{metadata.GetString(reference.Namespace)}.{name}";
        }
    }

    /// <summary>Every type a signature names, each decoded as whether it is a value type, which a field's type must be
    /// loaded as for the size of what holds it.</summary>
    private sealed class Types : ISignatureTypeProvider<bool, object?>
    {
        public HashSet<EntityHandle> Named { get; } = [];

        public bool GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            Named.Add(handle);
            return rawTypeKind == (byte)SignatureTypeKind.ValueType;
        }

        public bool GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            Named.Add(handle);
            return rawTypeKind == (byte)SignatureTypeKind.ValueType;
        }

        public bool GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public bool GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode is not (PrimitiveTypeCode.String or PrimitiveTypeCode.Object);

        public bool GetGenericInstantiation(bool genericType, ImmutableArray<bool> typeArguments) => genericType;

        public bool GetArrayType(bool elementType, ArrayShape shape) => false;

        public bool GetSZArrayType(bool elementType) => false;

        public bool GetByReferenceType(bool elementType) => false;

        public bool GetPointerType(bool elementType) => false;

        public bool GetFunctionPointerType(MethodSignature<bool> signature) => false;

        public bool GetGenericMethodParameter(object? genericContext, int index) => false;

        public bool GetGenericTypeParameter(object? genericContext, int index) => false;

        public bool GetModifiedType(bool modifier, bool unmodifiedType, bool isRequired) => unmodifiedType;

        public bool GetPinnedType(bool elementType) => elementType;
    }
}
