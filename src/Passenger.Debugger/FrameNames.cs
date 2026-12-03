using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Debugger;

/// <summary>A frame's method as its code names it, with the type arguments it runs with: 'Namespace.Type.Method&lt;T&gt;(
/// ParamType paramName, ...)', each type in it as a person reads one (<see cref="TypeNames.Short"/>). A lambda the compiler made a method of is named by the method it is written in, then
/// "lambda" (Type.Method.lambda(int a)), and a local function by that method, then its own name (Type.Method.Add(int a)),
/// out of the types the compiler keeps their closures in. A program's top-level statements are named as such, by their
/// class (Program (top-level statements)), as is what is written in them (Beat(int beat) in top-level statements).</summary>
internal static class FrameNames
{
    /// <summary>The method the compiler makes of a program's top-level statements.</summary>
    private const string TopLevel = "<Main>$";

    /// <summary>A frame's method in words, as written but where it is a program's top-level statements or written in them.</summary>
    public static Words Of(MetadataReader reader, MethodDefinitionHandle handle, IReadOnlyList<string> typeArguments, IReadOnlyList<string> methodArguments)
    {
        (typeArguments, methodArguments) = (Shown(typeArguments), Shown(methodArguments));
        MethodDefinition method = reader.GetMethodDefinition(handle);
        TypeDefinitionHandle declaring = method.GetDeclaringType();
        string parameters = Parameters(reader, method, new FrameDisplayGenericContext(typeArguments, methodArguments));
        string name = reader.GetString(method.Name);
        if (Written(reader, declaring, name, [.. typeArguments], [.. methodArguments]) is { InTopLevel: true } written)
        {
            return DebuggerWords.InTopLevelStatements($"{written.Own}({parameters})");
        }
        return name == TopLevel ? DebuggerWords.TopLevelStatements(TypeName(reader, declaring, typeArguments))
            : Words.Verbatim($"{Named(reader, handle, typeArguments, methodArguments)}({parameters})");
    }

    /// <summary>A frame's method as a sentence names it: as <see cref="Of"/> names it, without its parameters or its type's
    /// namespace ("Bank.Close", "Program.Main.lambda", "Program (top-level statements)", "Beat in top-level statements").</summary>
    public static Words Short(MetadataReader reader, MethodDefinitionHandle handle, IReadOnlyList<string> typeArguments, IReadOnlyList<string> methodArguments)
    {
        (typeArguments, methodArguments) = (Shown(typeArguments), Shown(methodArguments));
        MethodDefinition method = reader.GetMethodDefinition(handle);
        string name = reader.GetString(method.Name);
        if (Written(reader, method.GetDeclaringType(), name, [.. typeArguments], [.. methodArguments]) is { InTopLevel: true } written)
        {
            return DebuggerWords.InTopLevelStatements(written.Own);
        }
        TypeDefinitionHandle outermost = method.GetDeclaringType();
        while (reader.GetTypeDefinition(outermost).GetDeclaringType() is { IsNil: false } declaring)
        {
            outermost = declaring;
        }
        string space = reader.GetString(reader.GetTypeDefinition(outermost).Namespace);
        string Unspaced(string named) => space.Length > 0 && named.StartsWith($"{space}.", StringComparison.Ordinal) ? named[(space.Length + 1)..] : named;
        return name == TopLevel ? DebuggerWords.TopLevelStatements(Unspaced(TypeName(reader, method.GetDeclaringType(), typeArguments)))
            : Words.Verbatim(Unspaced(Named(reader, handle, typeArguments, methodArguments)));
    }

    /// <summary>A frame's method with its type and the type arguments they run with, before its parameters.</summary>
    private static string Named(MetadataReader reader, MethodDefinitionHandle handle, IReadOnlyList<string> typeArguments, IReadOnlyList<string> methodArguments)
    {
        MethodDefinition method = reader.GetMethodDefinition(handle);
        TypeDefinitionHandle declaring = method.GetDeclaringType();
        string name = reader.GetString(method.Name);
        return Written(reader, declaring, name, [.. typeArguments], [.. methodArguments])?.Whole
            ?? $"{TypeName(reader, declaring, typeArguments)}.{name}{Arguments(methodArguments)}";
    }

    /// <summary>A method's own name as its code writes it: a local function's (<c>&lt;Containing&gt;g__Name|0_0</c>) its own, a
    /// lambda's by the method it is written in and <paramref name="type"/>, the type that is of (<see cref="RecordedCalls.LambdaOf"/>),
    /// any other's as it stands.</summary>
    public static string WrittenName(string name, string? type) => GeneratedNameParser.GetKind(name) switch
    {
        GeneratedNameKind.LocalFunction when GeneratedNameParser.TryParseLocalFunctionName(name, out string? local) && local is not null => local,
        GeneratedNameKind.LambdaMethod when GeneratedNameParser.TryParseSourceMethodNameFromGeneratedName(name, GeneratedNameKind.LambdaMethod, out string? enclosing)
            && enclosing is not null => RecordedCalls.LambdaOf(enclosing == TopLevel ? null : enclosing, type),
        _ => name,
    };

    /// <summary>A lambda's or a local function's name as its code writes it, whole by the type and method it is written in,
    /// and its own alone ("lambda", "Add"), with whether it is written in top-level statements; null for a method of any
    /// other name.</summary>
    private static (string Whole, string Own, bool InTopLevel)? Written(MetadataReader reader, TypeDefinitionHandle declaring, string name, string[] typeArguments, string[] methodArguments)
    {
        GeneratedNameKind kind = GeneratedNameParser.GetKind(name);
        string? local = null;
        if (kind is not (GeneratedNameKind.LambdaMethod or GeneratedNameKind.LocalFunction)
            || !GeneratedNameParser.TryParseSourceMethodNameFromGeneratedName(name, kind, out string? enclosing)
            || (kind is GeneratedNameKind.LocalFunction && !GeneratedNameParser.TryParseLocalFunctionName(name, out local)))
        {
            return null;
        }
        TypeDefinitionHandle written = declaring;
        while (!written.IsNil && GeneratedNameParser.GetKind(reader.GetString(reader.GetTypeDefinition(written).Name)) is GeneratedNameKind.LambdaDisplayClass)
        {
            written = reader.GetTypeDefinition(written).GetDeclaringType();
        }
        if (written.IsNil)
        {
            return null;
        }
        int own = reader.GetTypeDefinition(written).GetGenericParameters().Count;
        if (own > typeArguments.Length)
        {
            return null;
        }
        // Past the written type's type arguments come its method's, then a local function's: split only where that is sure.
        string[] rest = [.. typeArguments[own..], .. methodArguments];
        int? arity = Arity(reader, written, enclosing) is { } count && (local is null ? count == rest.Length : count <= rest.Length) ? count : null;
        string type = TypeName(reader, written, typeArguments[..own]);
        string method = arity is { } taken ? $"{enclosing}{Arguments(rest[..taken])}" : enclosing;
        string named = local is null ? RecordedCalls.Lambda : $"{local}{(arity is { } split ? Arguments(rest[split..]) : string.Empty)}";
        return ($"{type}.{method}.{named}", named, enclosing == TopLevel);
    }

    /// <summary>How many type parameters a type's methods of a name declare, where they all declare as many; null where none
    /// is of that name or they differ.</summary>
    private static int? Arity(MetadataReader reader, TypeDefinitionHandle type, string name)
    {
        int? found = null;
        foreach (MethodDefinitionHandle handle in reader.GetTypeDefinition(type).GetMethods())
        {
            MethodDefinition method = reader.GetMethodDefinition(handle);
            if (!reader.StringComparer.Equals(method.Name, name))
            {
                continue;
            }
            int count = method.GetGenericParameters().Count;
            if (found is { } before && before != count)
            {
                return null;
            }
            found = count;
        }
        return found;
    }

    /// <summary>Type arguments as a person reads them (<see cref="TypeNames.Short"/>).</summary>
    private static string[] Shown(IReadOnlyList<string> arguments) => [.. arguments.Select(TypeNames.Short)];

    private static string Arguments(IReadOnlyList<string> arguments) => arguments.Count > 0 ? $"<{string.Join(", ", arguments)}>" : string.Empty;

    /// <summary>A method's parameters as its source declares them, a by-reference one as in, out or ref readonly where it is
    /// one, so a local function's closure, a parameter the compiler adds with no name, is left out.</summary>
    private static string Parameters(MetadataReader reader, MethodDefinition method, FrameDisplayGenericContext genericContext)
    {
        ImmutableArray<string> parameterTypes = method.DecodeSignature(FrameDisplaySignatureTypeProvider.Instance, genericContext).ParameterTypes;
        ImmutableArray<EntityHandle> parameterHandles = method.DecodeSignature(ManagedDebugger.FieldTypeHandleProvider.Instance, null).ParameterTypes;
        Dictionary<int, Parameter> parameters = method.GetParameters()
            .Select(reader.GetParameter)
            .Where(parameter => parameter.SequenceNumber > 0)
            .ToDictionary(parameter => parameter.SequenceNumber);
        return string.Join(", ", parameterTypes
            .Select((type, index) => parameters.TryGetValue(index + 1, out Parameter parameter) && reader.GetString(parameter.Name) is { Length: > 0 } name
                    ? GeneratedNameParser.GetKind(name) is GeneratedNameKind.TransparentIdentifier
                        ? RangeVariables(reader, method.DecodeSignature(RangeShapes.Instance, genericContext).ParameterTypes[index]) ?? $"{TypeNames.Short(type)} {name}"
                        : $"{TypeNames.Short(Declared(reader, parameter, type))} {name}"
                : ModuleMetadataReader.IsClosure(reader, parameterHandles[index]) ? null
                : type)
            .OfType<string>());
    }

    /// <summary>The range variables a query clause's transparent identifier carries (after a let or a second from), as the
    /// clause's lambda takes them: each by its type and name ("int x, int y"), as the compiler's anonymous type of them names
    /// them, those of one it carries in turn in its place; null where its type is no anonymous type of this module.</summary>
    private static string? RangeVariables(MetadataReader reader, RangeShape carrier)
    {
        if (carrier.Definition.IsNil || carrier.Arguments.IsDefault)
        {
            return null;
        }
        List<string> written = [];
        foreach ((GenericParameterHandle handle, RangeShape argument) in reader.GetTypeDefinition(carrier.Definition).GetGenericParameters().Zip(carrier.Arguments))
        {
            // Each of its type parameters is named for the member it types: <x>j__TPar.
            string declared = reader.GetString(reader.GetGenericParameter(handle).Name);
            if (!GeneratedNameParser.TryParseGeneratedName(declared, out _, out int open, out int close))
            {
                return null;
            }
            string name = declared[(open + 1)..close];
            written.Add(GeneratedNameParser.GetKind(name) is GeneratedNameKind.TransparentIdentifier
                ? RangeVariables(reader, argument) ?? $"{TypeNames.Short(argument.Text)} {name}"
                : $"{TypeNames.Short(argument.Text)} {name}");
        }
        return string.Join(", ", written);
    }

    /// <summary>A type a signature names, written as a frame's name writes it, with the definition and type arguments of a
    /// generic type closed in it, by which a transparent identifier's range variables are read.</summary>
    private sealed record RangeShape(string Text, TypeDefinitionHandle Definition = default, ImmutableArray<RangeShape> Arguments = default);

    /// <summary>Reads a signature's types as <see cref="FrameDisplaySignatureTypeProvider"/> writes them, each kept with its
    /// definition and type arguments (<see cref="RangeShape"/>).</summary>
    private sealed class RangeShapes : ISignatureTypeProvider<RangeShape, FrameDisplayGenericContext>
    {
        public static RangeShapes Instance { get; } = new();

        private static FrameDisplaySignatureTypeProvider Text => FrameDisplaySignatureTypeProvider.Instance;

        public RangeShape GetArrayType(RangeShape elementType, ArrayShape shape) => new(Text.GetArrayType(elementType.Text, shape));
        public RangeShape GetByReferenceType(RangeShape elementType) => new(Text.GetByReferenceType(elementType.Text));
        public RangeShape GetFunctionPointerType(MethodSignature<RangeShape> signature) =>
            new(Text.GetFunctionPointerType(new MethodSignature<string>(signature.Header, signature.ReturnType.Text, signature.RequiredParameterCount, signature.GenericParameterCount,
                [.. signature.ParameterTypes.Select(type => type.Text)])));
        public RangeShape GetGenericInstantiation(RangeShape genericType, ImmutableArray<RangeShape> typeArguments) =>
            new(Text.GetGenericInstantiation(genericType.Text, [.. typeArguments.Select(type => type.Text)]), genericType.Definition, typeArguments);
        public RangeShape GetGenericMethodParameter(FrameDisplayGenericContext genericContext, int index) => new(Text.GetGenericMethodParameter(genericContext, index));
        public RangeShape GetGenericTypeParameter(FrameDisplayGenericContext genericContext, int index) => new(Text.GetGenericTypeParameter(genericContext, index));
        public RangeShape GetModifiedType(RangeShape modifier, RangeShape unmodifiedType, bool isRequired) => unmodifiedType;
        public RangeShape GetPinnedType(RangeShape elementType) => elementType;
        public RangeShape GetPointerType(RangeShape elementType) => new(Text.GetPointerType(elementType.Text));
        public RangeShape GetSZArrayType(RangeShape elementType) => new(Text.GetSZArrayType(elementType.Text));
        public RangeShape GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => new(Text.GetTypeFromDefinition(reader, handle, rawTypeKind), handle);
        public RangeShape GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => new(Text.GetTypeFromReference(reader, handle, rawTypeKind));
        public RangeShape GetTypeFromSpecification(MetadataReader reader, FrameDisplayGenericContext genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        public RangeShape GetPrimitiveType(PrimitiveTypeCode typeCode) => new(Text.GetPrimitiveType(typeCode));
    }

    /// <summary>A by-reference parameter's type as its source declares it: in, out or ref readonly where the compiler marks it
    /// so, else ref (<see cref="FrameDisplaySignatureTypeProvider.GetByReferenceType"/>); any other parameter's as it is.</summary>
    private static string Declared(MetadataReader reader, Parameter parameter, string type)
    {
        const string byReference = "ref ";
        if (!type.StartsWith(byReference, StringComparison.Ordinal))
        {
            return type;
        }
        string kind = ModuleMetadataReader.HasAttribute(reader, parameter.GetCustomAttributes(), [IsReadOnlyAttribute]) ? "in"
            : ModuleMetadataReader.HasAttribute(reader, parameter.GetCustomAttributes(), [RequiresLocationAttribute]) ? "ref readonly"
            : (parameter.Attributes & (ParameterAttributes.Out | ParameterAttributes.In)) is ParameterAttributes.Out ? "out"
            : "ref";
        return $"{kind} {type[byReference.Length..]}";
    }

    /// <summary>What the compiler marks an in parameter with.</summary>
    private const string IsReadOnlyAttribute = "System.Runtime.CompilerServices.IsReadOnlyAttribute";

    /// <summary>What the compiler marks a ref readonly parameter with.</summary>
    private const string RequiresLocationAttribute = "System.Runtime.CompilerServices.RequiresLocationAttribute";

    /// <summary>A frame's type with the type arguments it runs with, its nested types joined by '.', a nullable spelled out.</summary>
    private static string TypeName(MetadataReader reader, TypeDefinitionHandle handle, IReadOnlyList<string> typeArguments)
    {
        string name = MetadataTypeNames.Of(reader, handle, '.');
        return CSharpTypeNames.Closed(name, typeArguments, spelledNullable: true) ?? name;
    }
}
