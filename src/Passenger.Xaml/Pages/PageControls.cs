using System.Collections.Concurrent;
using Passenger.Core;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>What a tag of a page names: a control's type, or a user control's file with its type where that is known. Where what may
/// declare it isn't all read, no type is known and <see cref="Missing"/> says nothing of it.</summary>
public sealed record PageControl(string Name, ClrType? Type, string? Source, bool Missing);

/// <summary>What an attribute of a control sets: a property, of a style or font it holds where its name goes on after a '-', or the
/// event an "On" before its name says.</summary>
public sealed record PageProperty(string Name, ClrMember Member, bool IsEvent, bool Browsable);

/// <summary>The controls a page may use, by its prefixes, and what each takes: its types read as XAML's are. Names are matched in any
/// case, as ASP.NET matches them.</summary>
public sealed class PageControls
{
    private const string ControlType = "System.Web.UI.Control";
    private const string UserControlType = "System.Web.UI.UserControl";
    private const string TemplateType = "System.Web.UI.ITemplate";

    private readonly IReadOnlyList<PagePrefix> prefixes;
    private readonly Func<string, string?> read;
    private readonly bool whole;
    private readonly IReadOnlySet<string> assemblies;

    /// <summary>The controls of a page of <paramref name="types"/>' project by its prefixes, <paramref name="read"/> giving a user
    /// control's text; <paramref name="whole"/> where every prefix its configuration names is among them, and
    /// <paramref name="assemblies"/> those whose types are read as they stand, never of a last build.</summary>
    public PageControls(TypeSystem types, IReadOnlyList<PagePrefix> prefixes, Func<string, string?> read, bool whole, IReadOnlySet<string> assemblies)
    {
        Types = types;
        this.prefixes = prefixes;
        this.read = read;
        this.whole = whole;
        this.assemblies = assemblies;
    }

    public TypeSystem Types { get; }

    /// <summary>The site's folder, for a web site of no project file, whose pages each say where their code is; null for a project.</summary>
    public string? Site { get; init; }

    /// <summary>The file of a page's code, by its own directive, in such a site.</summary>
    public string? CodeOf(PageFile page, string path) => Site is not null && page.Main?["CodeFile"] is { Length: > 0 } code ? PageConfig.Mapped(code, Path.GetDirectoryName(path)!, Site) : null;

    /// <summary>The file of the page's own code (<see cref="CodeOf"/>).</summary>
    public string? Code { get; init; }

    /// <summary>The prefixes, each once as first written.</summary>
    public IEnumerable<string> Prefixes => prefixes.Select(p => p.Prefix).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>What <paramref name="prefix"/> says of its name; a prefix nothing names is <see cref="PageControl.Missing"/> only where
    /// all that may name one was read.</summary>
    public bool Knows(string prefix) => !whole || prefixes.Any(p => p.Prefix.Equals(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>The control a tag names; null for a tag with no prefix.</summary>
    public PageControl? Of(PageTag tag)
    {
        if (tag.Prefix is not { } prefix)
        {
            return null;
        }
        string name = tag.LocalName;
        bool judged = whole;
        foreach (PagePrefix said in prefixes.Where(p => p.Prefix.Equals(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            if (said.TagName is { } own)
            {
                if (own.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return new PageControl(own, ClassOf(said.Source), said.Source, Missing: false);
                }
            }
            else if (said.Namespace is { } space)
            {
                if (InNamespace(said, space).FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } type)
                {
                    return new PageControl(type.Name, type, null, Missing: false);
                }
                judged &= Reads(said);
            }
        }
        return new PageControl(name, null, null, judged && Knows(prefix) && prefixes.Any(p => p.Prefix.Equals(prefix, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The type the server makes of a tag: its control's, or that of an element of HTML's it runs; null for one it sends as it is
    /// written, and one not known.</summary>
    public ClrType? TypeOf(PageTag tag) => tag.Prefix is not null ? Of(tag)?.Type
        : tag.RunsAtServer && PageItems.PropertyOf(this, tag) is null ? Types.Find(PageElements.ClassOf(tag)) : null;

    /// <summary>Every control a prefix offers, each once by its name: those a page can make, abstract types and those of another
    /// assembly left out.</summary>
    public IEnumerable<PageControl> Under(string prefix) =>
        prefixes.Where(p => p.Prefix.Equals(prefix, StringComparison.OrdinalIgnoreCase)).SelectMany(p => p.TagName is { } own ? [new PageControl(own, ClassOf(p.Source), p.Source, false)]
            : p.Namespace is { } space ? InNamespace(p, space).Where(t => t.HasDefaultConstructor && t.Arity == 0 && Types.IsA(t, ControlType)).Select(t => new PageControl(t.Name, t, null, false)) : [])
            .DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>The tags an element of a collection's type may have, by every prefix (a grid's columns).</summary>
    public IEnumerable<(string Prefix, ClrType Type)> Items(ClrType item) =>
        prefixes.Where(p => p.Namespace is not null).SelectMany(p => InNamespace(p, p.Namespace!).Where(t => t.HasDefaultConstructor && t.Arity == 0 && Types.IsA(t, item.FullName)).Select(t => (p.Prefix, t)))
            .DistinctBy(t => (t.Prefix.ToLowerInvariant(), t.t.FullName));

    /// <summary>The types of a prefix's namespace, in its assembly where it names one: the project's own where it names none.</summary>
    private IEnumerable<ClrType> InNamespace(PagePrefix said, string space) =>
        Types.InNamespace(space).Where(t => said.AssemblyName is not { } assembly || t.Origin.AssemblyName.Equals(assembly, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether all that may declare a prefix's types is read, as it stands.</summary>
    private bool Reads(PagePrefix said) => said.AssemblyName is { } assembly && assemblies.Contains(assembly);

    /// <summary>The class a user control's own directive names, where its type is known; what each derives from for one that names none.</summary>
    private ClrType? ClassOf(string? source) => source is null ? null
        : classes.GetOrAdd(source, path => read(path) is not { } text || PageFile.Read(text).Main is not { } said ? null
            : Types.Find(said["Inherits"]?.Split(',')[0].Trim() is { Length: > 0 } name ? name : UserControlType, CodeOf(PageFile.Read(text), path)));

    /// <summary>The class of each user control asked for, its file read once.</summary>
    private readonly ConcurrentDictionary<string, ClrType?> classes = new(PathNames.Comparer);

    /// <summary>Whether a type's every base is known, so what it has is all known.</summary>
    public bool IsWhole(ClrType type) => Types.SelfAndBases(type).Last().FullName == "System.Object";

    /// <summary>Whether a control takes any attribute, writing those that name no property of it to the browser as they are.</summary>
    public bool TakesAny(ClrType type) => !IsWhole(type) || Types.IsA(type, "System.Web.UI.IAttributeAccessor");

    /// <summary>What a control's attributes may set, the nearest type's first: properties a value can be written for, those of the
    /// styles and fonts it holds, and events.</summary>
    public IReadOnlyList<PageProperty> AttributesOf(ClrType type) => [.. Attributes(type, string.Empty, deep: true)];

    private IEnumerable<PageProperty> Attributes(ClrType type, string before, bool deep, bool browsable = true)
    {
        foreach (ClrMember member in Types.MembersOf(type).Where(m => m is { IsStatic: false, IsPublic: true }))
        {
            if (member.Kind == MemberKind.Event && before.Length == 0)
            {
                yield return new PageProperty("On" + member.Name, member, true, browsable && IsBrowsable(member));
            }
            else if (member.Kind == MemberKind.Property && member.Parameters.Count == 0 && Types.Resolve(member.Type) is var held)
            {
                if (IsTemplate(member) || member.Type.IsArray && member.Type.Name != "System.String")
                {
                    continue;
                }
                if (member.CanWrite && !IsInner(member))
                {
                    yield return new PageProperty(before + member.Name, member, false, browsable && IsBrowsable(member));
                }
                if (deep && held is { Kind: ClrTypeKind.Class, FullName: not "System.String" } && !IsCollection(held) && !Types.IsA(held, ControlType))
                {
                    foreach (PageProperty within in Attributes(held, $"{before}{member.Name}-", deep: before.Length == 0, browsable && IsBrowsable(member)))
                    {
                        yield return within;
                    }
                }
            }
        }
    }

    /// <summary>The attribute a name sets on a control; null for none known.</summary>
    public PageProperty? Attribute(ClrType type, string name) => AttributesOf(type).FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>What stands inside a control's tags: its properties as elements, their items straight away where one of them takes
    /// them (<paramref name="Default"/>), or whatever a page may hold, where <paramref name="AsProperties"/> isn't so.</summary>
    public readonly record struct Inside(bool AsProperties, ClrMember? Default);

    /// <summary>What a control's children are, as the nearest type that says does; null where what builds them is the control's own. ASP.NET reads
    /// those of what is no control, a grid's TemplateField or a LoginView's RoleGroup, as its properties whatever it says.</summary>
    public Inside? InsideOf(ClrType type)
    {
        bool parses = Types.IsA(type, ControlType) || Types.IsA(type, "System.Web.UI.IParserAccessor");
        foreach (ClrType at in Types.SelfAndBases(type))
        {
            // .NET Framework's own builders take what their controls say here; another's may take anything.
            if (at.Attribute("ControlBuilder") is not null && !at.Origin.AssemblyName.StartsWith("System.Web", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            if (at.Attribute("ParseChildren") is { } said)
            {
                bool asProperties = said.Arguments.FirstOrDefault() as bool? ?? said.Named.FirstOrDefault(n => n.Key == "ChildrenAsProperties").Value as bool? ?? false;
                string? named = said.StringArgument(1) ?? said.Named.FirstOrDefault(n => n.Key == "DefaultProperty").Value as string;
                ClrMember? member = named is { Length: > 0 } ? Types.MembersOf(type).FirstOrDefault(m => m.Kind == MemberKind.Property && m.Name == named) : null;
                return new Inside(asProperties || !parses && IsWhole(type), member);
            }
        }
        return IsWhole(type) ? new Inside(!parses, null) : null;
    }

    /// <summary>The properties a control's tags are offered as elements: its templates and what it says is written so.</summary>
    public IEnumerable<ClrMember> OfferedIn(ClrType type) => ElementsOf(type).Where(m => IsTemplate(m) || IsInner(m)).DistinctBy(m => m.Name);

    /// <summary>The properties a control's tags may hold as elements: its templates, its collections and what it says is written so.</summary>
    public IEnumerable<ClrMember> ElementsOf(ClrType type) =>
        Types.MembersOf(type).Where(m => m is { Kind: MemberKind.Property, IsStatic: false, IsPublic: true, Parameters.Count: 0 } && (IsTemplate(m) || IsInner(m)
            || Types.Resolve(m.Type) is { Kind: ClrTypeKind.Class, FullName: not "System.String" } held && !Types.IsA(held, ControlType) && (IsCollection(held) || !m.CanWrite)));

    public bool IsTemplate(ClrMember property) => property.Type.Name == TemplateType || Types.Resolve(property.Type)?.FullName == TemplateType;

    /// <summary>What a collection holds, by what its Add takes or its indexer gives; null for one that doesn't say.</summary>
    public ClrType? ItemOf(ClrType collection)
    {
        ClrMember? add = Types.MembersOf(collection).Where(m => m is { Kind: MemberKind.Method, Name: "Add", IsPublic: true, IsStatic: false, Parameters.Count: 1 }).FirstOrDefault(m => m.Parameters[0].Name != "System.String");
        ClrType? item = add is null ? null : Types.Resolve(add.Parameters[0]);
        return item?.FullName == "System.Object" ? null : item;
    }

    private bool IsCollection(ClrType type) => Types.IsA(type, "System.Collections.ICollection") || Types.IsA(type, "System.Collections.IEnumerable");

    /// <summary>Whether a property is written as an element alone, as its PersistenceMode says (InnerProperty and the two after it): a
    /// number of metadata's, its name of source's.</summary>
    private static bool IsInner(ClrMember member) =>
        Said(member, "PersistenceMode") is int and (1 or 2 or 3) || Said(member, "PersistenceMode") is string mode && mode.EndsWith("Property", StringComparison.Ordinal);

    private static bool IsBrowsable(ClrMember member) => Said(member, "Browsable") is not false
        && Said(member, "EditorBrowsable") is not 1 && !(Said(member, "EditorBrowsable") is string state && state.EndsWith(".Never", StringComparison.Ordinal));

    /// <summary>What an attribute of a member is given first; null for a member without it.</summary>
    private static object? Said(ClrMember member, string attribute) => member.Attributes.FirstOrDefault(a => a.ShortName == attribute)?.Arguments.FirstOrDefault();

    /// <summary>The values an attribute may take where they are a few: an enum's names, a bool's two; none for any other.</summary>
    public IReadOnlyList<string> ValuesOf(PageProperty property) => property.IsEvent ? []
        : property.Member.Type.Name == "System.Boolean" || Types.Resolve(property.Member.Type)?.FullName == "System.Boolean" ? ["true", "false"]
        : Types.Resolve(property.Member.Type) is { Kind: ClrTypeKind.Enum } values ? [.. values.Members.Where(m => m is { Kind: MemberKind.Field, IsStatic: true }).Select(m => m.Name)] : [];

    /// <summary>Whether a value is one an attribute can't take, only where its type says all it takes: an enum's or a bool's, or a
    /// whole number's, none of them converted by the control's own code.</summary>
    public bool Refuses(PageProperty property, string value)
    {
        string written = value.Trim();
        ClrType? type = Types.Resolve(property.Member.Type);
        if (property.IsEvent || written.Length == 0 || type is null || property.Member.Has("TypeConverter") || type.Has("TypeConverter"))
        {
            return false;
        }
        return type.FullName switch
        {
            "System.Boolean" => !bool.TryParse(written, out _),
            "System.Int32" => !IsWholeNumber(written),
            _ => type.Kind == ClrTypeKind.Enum && !IsWholeNumber(written) && ValuesOf(property) is { Count: > 0 } names
                && written.Split(',').Any(part => !names.Contains(part.Trim(), StringComparer.OrdinalIgnoreCase)),
        };
    }

    /// <summary>A whole number, in hexadecimal too, as .NET Framework's converter takes one.</summary>
    private static bool IsWholeNumber(string written) =>
        int.TryParse(written, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _) || written.StartsWith('#') || written.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        || written.StartsWith("&h", StringComparison.OrdinalIgnoreCase);
}
