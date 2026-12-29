using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;

namespace Passenger.Xaml.Metadata;

/// <summary>An xmlns URI's CLR namespace, as an assembly's <c>XmlnsDefinition</c> maps it.</summary>
public sealed record XmlnsDefinition(string Uri, string ClrNamespace, string AssemblyName);

/// <summary>Every type a project's XAML can name: its referenced assemblies' public types, its own C#'s and what its source
/// generators make, by full name and by namespace, with the xmlns URIs the assemblies map to their namespaces. Immutable,
/// built off the UI thread; a change to the project's C# builds a new one from the assemblies already read.</summary>
public sealed class TypeSystem
{
    private readonly Dictionary<string, ClrType> byName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<ClrType>> byNamespace = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<ClrType>> nestedIn = new(StringComparer.Ordinal);
    private readonly List<XmlnsDefinition> definitions = [];
    private readonly Dictionary<string, string> prefixes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<SourcePlace>> parts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CSharpParseOptions> parsing = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<string> globalUsings;

    /// <summary>The types of the assemblies and C# given; <paramref name="implied"/> the xmlns definitions a dialect's compiler
    /// adds to the project's assembly (<see cref="Dialects.XamlDialect.ImpliedDefinitions"/>), <paramref name="generated"/> what
    /// generators add to the C#'s types or make whole, and <paramref name="built"/> the types the newest builds of the project
    /// and those it references hold beyond their C# (<see cref="AssemblyTypes.MadeOutside"/>), where neither declares them.</summary>
    public TypeSystem(IReadOnlyList<AssemblyTypes> assemblies, IReadOnlyList<SourceTypes> sources, string assemblyName, IReadOnlyList<string>? implicitUsings = null,
        IReadOnlyList<XmlnsDefinition>? implied = null, IReadOnlyList<GeneratedPart>? generated = null, IReadOnlyList<ClrType>? built = null)
    {
        Dictionary<string, GeneratedPart> made = new(StringComparer.Ordinal);
        foreach (GeneratedPart part in generated ?? [])
        {
            made[part.FullName] = part;
        }
        AssemblyName = assemblyName;
        Assemblies = assemblies;
        foreach (AssemblyTypes assembly in assemblies)
        {
            foreach (ClrType type in assembly.Types)
            {
                // The first assembly that declares a name keeps it, as the compiler's first reference does.
                if (byName.TryAdd(type.FullName, type))
                {
                    Index(type);
                }
            }
            Definitions(assembly.Attributes, assembly.Name, own: false);
        }
        List<string> usings = [.. implicitUsings ?? []];
        foreach (IGrouping<string, ClrType> parts in sources.SelectMany(s => s.Types).GroupBy(t => t.FullName, StringComparer.Ordinal))
        {
            List<ClrType> all = [.. parts];
            if (made.TryGetValue(parts.Key, out GeneratedPart? part))
            {
                all.Add(Generated([.. parts], part));
            }
            ClrType type = all.Count == 1 ? all[0] : Merged(all);
            this.parts[type.FullName] = [.. parts.Select(p => p.Origin.Place).OfType<SourcePlace>()];
            if (all.Count > 1)
            {
                parted[type.FullName] = [.. parts];
            }
            if (byName.TryGetValue(type.FullName, out ClrType? metadata))
            {
                Unindex(metadata);
            }
            byName[type.FullName] = type;
            Index(type);
        }
        HashSet<string> owned = new(StringComparer.Ordinal);
        foreach (ClrType type in (generated ?? []).Select(p => p.Whole(assemblyName)).OfType<ClrType>().Concat(built ?? []))
        {
            // Of a name a C# file of the project declares, or one already taken, the first holds it.
            if (!this.parts.ContainsKey(type.FullName) && owned.Add(type.FullName))
            {
                if (byName.TryGetValue(type.FullName, out ClrType? metadata))
                {
                    Unindex(metadata);
                }
                byName[type.FullName] = type;
                Index(type);
            }
        }
        foreach (SourceTypes source in sources)
        {
            usings.AddRange(source.GlobalUsings);
            Definitions(source.Attributes, source.AssemblyName ?? assemblyName, own: source.AssemblyName is null || source.AssemblyName == assemblyName);
            if (source.Parsing is { } options)
            {
                parsing[source.Path] = options;
            }
        }
        definitions.AddRange(implied ?? []);
        Aggregate();
        globalUsings = [.. usings.Distinct(StringComparer.Ordinal)];
        Namespaces = [.. byNamespace.Keys.Where(n => n.Length > 0).Order(StringComparer.Ordinal)];
    }

    /// <summary>The namespaces every C# file of the project uses: the SDK's generated global usings (its implicit usings and
    /// <c>&lt;Using&gt;</c> items) and each <c>global using</c> its files declare.</summary>
    public IReadOnlyList<string> GlobalUsings => globalUsings;

    /// <summary>The project's own assembly's name, which its source types are in.</summary>
    public string AssemblyName { get; }

    public IReadOnlyList<AssemblyTypes> Assemblies { get; }

    /// <summary>Every CLR namespace that holds a type, in order.</summary>
    public IReadOnlyList<string> Namespaces { get; }

    public IReadOnlyList<XmlnsDefinition> XmlnsDefinitions => definitions;

    /// <summary>The prefix each xmlns URI suggests for itself (<c>XmlnsPrefix</c>).</summary>
    public IReadOnlyDictionary<string, string> XmlnsPrefixes => prefixes;

    public IEnumerable<ClrType> All => byName.Values;

    public ClrType? Find(string fullName) => byName.GetValueOrDefault(fullName);

    /// <summary>The types more than one part declares, each by its parts.</summary>
    private readonly Dictionary<string, IReadOnlyList<ClrType>> parted = new(StringComparer.Ordinal);

    /// <summary>A type of the project's C# as one file alone declares it, where others have a type of its name in an assembly of their own (a web
    /// site's folders each a _Default); as it is known otherwise.</summary>
    public ClrType? Find(string fullName, string? file) =>
        file is not null && parted.TryGetValue(fullName, out IReadOnlyList<ClrType>? all) && all.Where(p => p.Origin.Place is { } place && PathNames.Same(place.Path, file)).ToArray() is { Length: > 0 } own
            ? own.Length == 1 ? own[0] : Merged(own) : Find(fullName);

    /// <summary>Where the project's C# declares a type, each part of a partial one (a code-behind and its other files).</summary>
    public IReadOnlyList<SourcePlace> PlacesOf(string fullName) => parts.GetValueOrDefault(fullName) ?? [];

    /// <summary>What a C# file whose types these are was parsed with (<see cref="SourceTypes.Parsing"/>); null for a file
    /// not read as C#.</summary>
    public CSharpParseOptions? ParsingOf(string path) => parsing.GetValueOrDefault(path);

    /// <summary>The top-level types of a CLR namespace.</summary>
    public IReadOnlyList<ClrType> InNamespace(string clrNamespace) => byNamespace.TryGetValue(clrNamespace, out List<ClrType>? types) ? types : [];

    /// <summary>The types an xmlns URI's CLR namespaces hold.</summary>
    public IEnumerable<string> NamespacesOf(string uri) => definitions.Where(d => d.Uri == uri).Select(d => d.ClrNamespace).Distinct(StringComparer.Ordinal);

    /// <summary>The CLR namespaces an xmlns URI means: a <c>clr-namespace:</c> or <c>using:</c> one's own, else those the
    /// assemblies map it to.</summary>
    public IReadOnlyList<string> ClrNamespacesOf(string? uri)
    {
        if (uri is null)
        {
            return [];
        }
        if (uri.StartsWith("using:", StringComparison.Ordinal))
        {
            return [uri["using:".Length..].Trim()];
        }
        if (uri.StartsWith("clr-namespace:", StringComparison.Ordinal))
        {
            string rest = uri["clr-namespace:".Length..];
            int semicolon = rest.IndexOf(';');
            return [(semicolon < 0 ? rest : rest[..semicolon]).Trim()];
        }
        return [.. NamespacesOf(uri)];
    }

    /// <summary>The type a reference names: from metadata by its full name; from source as the compiler would resolve it
    /// in its scope (its enclosing types, its namespace and those around it, its aliases, its usings, the project's global
    /// ones). A <c>Nullable&lt;T&gt;</c> is its <c>T</c>.</summary>
    public ClrType? Resolve(TypeRef? reference)
    {
        if (reference is null || reference.IsGenericParameter)
        {
            return null;
        }
        if (reference.Name == "System.Nullable`1" && reference.Arguments.Count == 1)
        {
            return Resolve(reference.Arguments[0]);
        }
        if (reference.Scope is not { } scope)
        {
            return Find(reference.Name);
        }
        return Resolve(reference.Name, scope);
    }

    /// <summary>A name as source writes it, resolved in a scope.</summary>
    public ClrType? Resolve(string name, SourceScope scope)
    {
        if (TypeNames.FromKeyword(name) is { } keyword)
        {
            return Find(keyword);
        }
        int dot = name.IndexOf('.');
        string first = dot < 0 ? name : name[..dot];
        if (scope.Aliases.TryGetValue(first, out string? aliased))
        {
            return Find(dot < 0 ? aliased : aliased + name[dot..]);
        }
        for (int i = scope.Enclosing.Count - 1; i >= 0; i--)
        {
            if (Find($"{scope.Enclosing[i]}+{name.Replace('.', '+')}") is { } nested)
            {
                return nested;
            }
        }
        for (string? space = scope.Namespace; space is not null; space = Outer(space))
        {
            if (Find(space.Length > 0 ? $"{space}.{name}" : name) is { } found)
            {
                return found;
            }
        }
        if (Find(name) is { } full)
        {
            return full;
        }
        foreach (string used in scope.Usings.Concat(globalUsings))
        {
            if (Find($"{used}.{name}") is { } found)
            {
                return found;
            }
        }
        return null;
    }

    /// <summary>The namespace that holds another (<c>A.B</c> for <c>A.B.C</c>), the global one's empty, then none.</summary>
    private static string? Outer(string space)
    {
        if (space.Length == 0)
        {
            return null;
        }
        int dot = space.LastIndexOf('.');
        return dot < 0 ? string.Empty : space[..dot];
    }

    /// <summary>A type's base class, when it resolves to a class (a source type's first base may be an interface).</summary>
    public ClrType? BaseOf(ClrType type)
    {
        if (type.Kind is ClrTypeKind.Interface or ClrTypeKind.Enum || Resolve(type.Base) is not { } found || found.Kind == ClrTypeKind.Interface || found == type)
        {
            return null;
        }
        return found;
    }

    /// <summary>The interfaces a type names, its first base too when that resolves to one; never the type itself, which
    /// source on its way to another name can say (<c>interface IViewModel : IViewModel</c>).</summary>
    public IEnumerable<ClrType> InterfacesOf(ClrType type)
    {
        if (type.Base is { } first && Resolve(first) is { Kind: ClrTypeKind.Interface } asInterface && asInterface != type)
        {
            yield return asInterface;
        }
        foreach (TypeRef named in type.Interfaces)
        {
            if (Resolve(named) is { } found && found != type)
            {
                yield return found;
            }
        }
    }

    /// <summary>A type and its bases, nearest first, each once: half-typed source can make a cycle of bases
    /// (<c>class A : B</c> and <c>class B : A</c>), which ends where it comes round.</summary>
    public IEnumerable<ClrType> SelfAndBases(ClrType type)
    {
        HashSet<ClrType> seen = [];
        for (ClrType? at = type; at is not null && seen.Add(at); at = BaseOf(at))
        {
            yield return at;
        }
    }

    /// <summary>Whether a type is, derives from or implements the one named: its bases and every interface they reach, each
    /// looked at once, so a cycle of them (<c>interface A : B</c> and <c>interface B : A</c>, half-typed) ends.</summary>
    public bool IsA(ClrType type, string fullName)
    {
        HashSet<ClrType> seen = [];
        Stack<ClrType> left = new([type]);
        while (left.TryPop(out ClrType? at))
        {
            if (!seen.Add(at))
            {
                continue;
            }
            if (at.FullName == fullName)
            {
                return true;
            }
            if (BaseOf(at) is { } baseType)
            {
                left.Push(baseType);
            }
            foreach (ClrType implemented in InterfacesOf(at))
            {
                left.Push(implemented);
            }
        }
        return false;
    }

    /// <summary>Every member of a type and its bases, nearest first: a member a type hides keeps only the nearest.</summary>
    public IEnumerable<ClrMember> MembersOf(ClrType type)
    {
        HashSet<(string, MemberKind)> seen = [];
        foreach (ClrType at in SelfAndBases(type))
        {
            foreach (ClrMember member in at.Members)
            {
                if (member.Kind is MemberKind.Constructor || member.Kind == MemberKind.Method || seen.Add((member.Name, member.Kind)))
                {
                    yield return member;
                }
            }
        }
    }

    /// <summary>The types nested in one.</summary>
    public IReadOnlyList<ClrType> NestedIn(ClrType type) => nestedIn.TryGetValue(type.FullName, out List<ClrType>? nested) ? nested : [];

    private void Index(ClrType type)
    {
        if (type.DeclaringTypeName is { } declaring)
        {
            if (!nestedIn.TryGetValue(declaring, out List<ClrType>? nested))
            {
                nestedIn[declaring] = nested = [];
            }
            nested.Add(type);
            return;
        }
        if (!byNamespace.TryGetValue(type.Namespace, out List<ClrType>? types))
        {
            byNamespace[type.Namespace] = types = [];
        }
        types.Add(type);
    }

    private void Unindex(ClrType type)
    {
        if (type.DeclaringTypeName is { } declaring)
        {
            nestedIn.GetValueOrDefault(declaring)?.Remove(type);
        }
        else
        {
            byNamespace.GetValueOrDefault(type.Namespace)?.Remove(type);
        }
    }

    /// <summary>An assembly's xmlns definitions and prefixes: each in the assembly its <c>AssemblyName</c> names, else its
    /// own; MAUI's global namespace is mapped by the project's own assembly alone (<paramref name="own"/>), as MAUI's
    /// compiler reads it.</summary>
    private void Definitions(IReadOnlyList<ClrAttribute> attributes, string assembly, bool own)
    {
        foreach (ClrAttribute attribute in attributes)
        {
            if (attribute.ShortName == "XmlnsDefinition" && attribute.StringArgument(0) is { } uri && attribute.StringArgument(1) is { } clr)
            {
                if (uri == Dialects.MauiDialect.GlobalUri && !own)
                {
                    continue;
                }
                string named = attribute.Named.FirstOrDefault(n => n.Key == "AssemblyName").Value is string full && full.Length > 0 ? full.Split(',')[0].Trim() : assembly;
                definitions.Add(new XmlnsDefinition(uri, clr, named));
            }
            else if (attribute.ShortName == "XmlnsPrefix" && attribute.StringArgument(0) is { } prefixed && attribute.StringArgument(1) is { } prefix)
            {
                prefixes.TryAdd(prefixed, prefix);
            }
        }
    }

    /// <summary>A definition that maps a namespace to another xmlns URI rather than a CLR namespace (MAUI's global one to
    /// MAUI's own) maps it to that URI's CLR namespaces, each in its own assembly.</summary>
    private void Aggregate()
    {
        List<XmlnsDefinition> pointers = [.. definitions.Where(d => d.ClrNamespace.Contains("://", StringComparison.Ordinal))];
        if (pointers.Count == 0)
        {
            return;
        }
        definitions.RemoveAll(d => d.ClrNamespace.Contains("://", StringComparison.Ordinal));
        HashSet<XmlnsDefinition> known = [.. definitions];
        foreach (XmlnsDefinition pointer in pointers)
        {
            foreach (XmlnsDefinition pointed in definitions.Where(d => d.Uri == pointer.ClrNamespace).ToList())
            {
                XmlnsDefinition aggregated = new(pointer.Uri, pointed.ClrNamespace, pointed.AssemblyName);
                if (known.Add(aggregated))
                {
                    definitions.Add(aggregated);
                }
            }
        }
    }

    /// <summary>A part of a type of the project's own C# holding the members generators add to it that its own parts do not
    /// declare themselves (a toolkit's member read from its field or method, a partial property) and the extension properties
    /// they add, placed in no file of its own.</summary>
    private static ClrType Generated(IReadOnlyList<ClrType> written, GeneratedPart part)
    {
        ClrType first = written[0];
        return new ClrType(first.Namespace, first.MetadataName, first.Kind, first.Origin with { Place = null }, type =>
        {
            HashSet<(string, MemberKind, int)> declared = [.. written.SelectMany(p => p.Members).Select(Key)];
            return ClrTypeDetails.None with
            {
                Members = [.. part.Members.Where(m => m.Receiver is null).Select(m => m.Of(type)).Where(m => !declared.Contains(Key(m)))],
                Extensions = part.Extensions(type),
            };
        }, first.DeclaringTypeName);

        // A method by its parameters' count too, as overloads are each a member.
        static (string, MemberKind, int) Key(ClrMember member) => (member.Name, member.Kind, member.Kind == MemberKind.Method ? member.Parameters.Count : 0);
    }

    /// <summary>A partial type's parts as one: every part's members, extensions and attributes, the base whichever part names it.</summary>
    private static ClrType Merged(IReadOnlyList<ClrType> parts)
    {
        ClrType first = parts.FirstOrDefault(p => p.Base is not null) ?? parts[0];
        return new ClrType(first.Namespace, first.MetadataName, first.Kind, first.Origin, merged => new ClrTypeDetails(
            first.Base,
            [.. parts.SelectMany(p => p.Base is not null && p != first ? [p.Base, .. p.Interfaces] : p.Interfaces)],
            [.. parts.SelectMany(p => p.Attributes)],
            [.. parts.SelectMany(p => p.Members.Select(m => Of(merged, m)))],
            parts.Any(p => p.IsAbstract), parts.Any(p => p.IsStatic), parts.All(p => p.IsPublic),
            !parts.Any(p => p.Members.Any(m => m.Kind == MemberKind.Constructor))
                || parts.Any(p => p.Members.Any(m => m.Kind == MemberKind.Constructor && m.Parameters.Count == 0 && m.IsPublic)),
            first.GenericParameters, [.. parts.SelectMany(p => p.Extensions.Select(m => Of(merged, m)))]), first.DeclaringTypeName);

        static ClrMember Of(ClrType merged, ClrMember m) => new(merged, m.Name, m.Kind, m.Type, m.IsStatic, m.IsPublic, m.CanWrite, m.Parameters,
            m.ParameterNames, m.Attributes, m.Place, m.Constant, m.Receiver);
    }
}
