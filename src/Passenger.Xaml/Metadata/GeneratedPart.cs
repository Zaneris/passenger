namespace Passenger.Xaml.Metadata;

/// <summary>What source generators made of a type, as the language server's compilation has it, whichever generator made
/// it: the type by its full name, the files of the project's own that declare it, and the members only generated code
/// declares, each placed where a person goes to it in those files (the field or method it is made of), its extension
/// blocks' properties among them; of a type only generated code declares, no file, its members placed nowhere, and its
/// <see cref="Shape"/>; and the assembly its project compiles it into, where the server says (<see cref="AssemblyName"/>).</summary>
public sealed record GeneratedPart(string FullName, IReadOnlyList<string> Files, IReadOnlyList<GeneratedMember> Members, GeneratedShape? Shape = null,
    string? AssemblyName = null)
{
    /// <summary>What it says, as one string, to tell whether a new answer says anything new.</summary>
    public string Signature => signature ??= string.Join('|', [FullName, AssemblyName ?? string.Empty, Shape?.Signature ?? string.Empty, .. Files, .. Members.Select(m => m.Signature)]);

    private string? signature;

    /// <summary>The type it is where only generated code declares it, of its own assembly, else of the project's
    /// (<paramref name="assemblyName"/>), its members and extension properties its own; null for the part of a type the
    /// project's C# declares.</summary>
    internal ClrType? Whole(string assemblyName) => Shape is { } shape
        ? new ClrType(shape.Namespace, shape.MetadataName, shape.Kind, new TypeOrigin(AssemblyName ?? assemblyName, null, null), type => new ClrTypeDetails(shape.Base,
            shape.Interfaces, shape.Attributes, [.. Members.Where(m => m.Receiver is null).Select(m => m.Of(type))], shape.IsAbstract, shape.IsStatic, IsPublic: true,
            shape.HasDefaultConstructor, shape.GenericParameters, Extensions(type)), shape.DeclaringTypeName)
        : null;

    /// <summary>Its extension properties as members of a type it is made part of; null for none.</summary>
    internal IReadOnlyList<ClrMember>? Extensions(ClrType type) => Members.Any(m => m.Receiver is not null) ? [.. Members.Where(m => m.Receiver is not null).Select(m => m.Of(type))] : null;
}

/// <summary>An assembly attribute generated code declares (an XmlnsDefinition), of the assembly its project compiles it
/// into: null for the project's own.</summary>
public sealed record GeneratedAttribute(ClrAttribute Attribute, string? AssemblyName = null)
{
    internal string Signature => $"{AssemblyName}|{Attribute.Signature}";
}

/// <summary>A type only generated code declares, as <see cref="ClrType"/> and <see cref="ClrTypeDetails"/> hold one: its
/// namespace, its name with its arity and the type it is nested in; its kind, base and interfaces, the attributes a dialect
/// reads, whether it is abstract or static, whether XAML can make one without arguments, and its generic parameters.</summary>
public sealed record GeneratedShape(string Namespace, string MetadataName, string? DeclaringTypeName, ClrTypeKind Kind, TypeRef? Base, IReadOnlyList<TypeRef> Interfaces,
    IReadOnlyList<ClrAttribute> Attributes, bool IsAbstract, bool IsStatic, bool HasDefaultConstructor, IReadOnlyList<string> GenericParameters)
{
    internal string Signature => string.Join(':', [Namespace, MetadataName, DeclaringTypeName ?? string.Empty, Kind.ToString(), Base is null ? string.Empty : GeneratedMember.Said(Base),
        .. Interfaces.Select(GeneratedMember.Said), .. Attributes.Select(a => a.Signature), IsAbstract.ToString(), IsStatic.ToString(),
        HasDefaultConstructor.ToString(), .. GenericParameters]);
}

/// <summary>A member a generator declares, as <see cref="ClrMember"/> holds one; placed nowhere for one of a type only
/// generated code declares. An extension block's property names the type the block extends (<see cref="Receiver"/>).</summary>
public sealed record GeneratedMember(string Name, MemberKind Kind, TypeRef Type, bool IsStatic, bool CanWrite, IReadOnlyList<TypeRef> Parameters,
    IReadOnlyList<string> ParameterNames, IReadOnlyList<ClrAttribute> Attributes, SourcePlace? Place, TypeRef? Receiver = null)
{
    internal string Signature => string.Join(':', [Name, Kind.ToString(), Said(Type), IsStatic.ToString(), CanWrite.ToString(), .. Parameters.Select(Said),
        .. ParameterNames, .. Attributes.Select(a => a.Signature), Place?.Path ?? string.Empty,
        Place?.Line.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty, Place?.Column.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
        Receiver is null ? string.Empty : Said(Receiver)]);

    internal static string Said(TypeRef type) =>
        $"{type.Name}{(type.IsGenericParameter ? "!" : string.Empty)}<{string.Join(',', type.Arguments.Select(Said))}>{(type.IsArray ? "[]" : string.Empty)}";

    /// <summary>The member of a type it is made part of.</summary>
    internal ClrMember Of(ClrType type) =>
        new(type, Name, Kind, Type, IsStatic, isPublic: true, CanWrite, Parameters, ParameterNames, Attributes, Place, receiver: Receiver);
}
