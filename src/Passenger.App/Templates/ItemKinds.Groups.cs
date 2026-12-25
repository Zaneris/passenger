using Passenger.Core;

namespace Passenger.App.Templates;

/// <summary>A heading of New Item's list and the rows under it, each a family of the templates it folds together, the forms
/// of one thing (Class's Interface, Record, Struct and Enum; a page's XAML and C#); the last, of what dotnet new refuses in
/// the folder, <see cref="Refused"/>.</summary>
public sealed record ItemGroup(Words Heading, IReadOnlyList<TemplateFamily> Families, bool Refused = false);

public static partial class ItemKinds
{
    /// <summary>The kinds of item New Item's headings stand for, each by the classifications that make a template one (the
    /// first that takes it, so MAUI's items, tagged Android and Code too, are MAUI's) and the words its heading says of the
    /// names under it, cut from them (".NET MAUI " of ".NET MAUI Window (XAML)").</summary>
    private static readonly ItemKind[] Kinds =
    [
        new("Windows Forms", Words.Verbatim("Windows Forms"), c => c.Contains("WinForms"), []),
        new("WPF", Words.Verbatim("WPF"), c => c.Contains("WPF"), []),
        new("Unity", Words.Verbatim("Unity"), c => c.Contains("Unity"), []),
        new("MAUI", Words.Verbatim(".NET MAUI"), c => c.Contains("MAUI"), [".NET MAUI "]),
        new("Avalonia", Words.Verbatim("Avalonia"), c => c.Contains("Avalonia"), ["Avalonia "]),
        new("Web", TemplateWords.FamilyWeb, c => c.Contains("Web"), []),
        new("Test", TemplateWords.FamilyUnitTest, c => c.Contains("Test"), []),
        new("Android", Words.Verbatim("Android"), c => c.Contains("Android"), ["Android "]),
        new("iOS", Words.Verbatim("iOS"), c => c.Contains("iOS"), ["iOS "]),
        new("Mac Catalyst", Words.Verbatim("Mac Catalyst"), c => c.Contains("Mac Catalyst"), ["Mac Catalyst "]),
        new("MSBuild", Words.Verbatim("MSBuild"), c => c.Contains("MSBuild"), ["MSBuild "]),
        new("Files", TemplateWords.ItemsFiles, c => c.Contains("Config") || c.Contains("Text"), []),
        new("Code", TemplateWords.ItemsCode, c => c.Contains("Common") || c.Contains("Code"), []),
    ];

    /// <summary>The headings that are a product's name, shown as written in every language.</summary>
    public static IReadOnlyList<string> HeadingsAsWritten => [.. Kinds.Where(k => k.Said.IsVerbatim).Select(k => k.Said.English)];

    /// <summary>The kinds that follow the project's own in every folder, in their order.</summary>
    private static readonly string[] Always = ["Code", "Files", "MSBuild"];

    /// <summary>New Item's list for a folder, of a read of dotnet new's (Passenger's own alone given null): its project kind's
    /// own items first, under their kind's heading with the rest of that kind; then Code, Files and MSBuild; then every other
    /// kind under its heading; last what dotnet new refuses there (<see cref="WhyNot"/>), greyed. In a group the project's
    /// own lead in their order, then Passenger's own, then dotnet new's by name, each family where its first stands (<see
    /// cref="Folded"/>). Nothing is left out: dotnet new's twin of one of Passenger's own is that one's <see cref="ProjectTemplate.Twin"/>.</summary>
    public static IReadOnlyList<ItemGroup> Groups(ItemTarget target, TemplateCatalog? read)
    {
        List<ProjectTemplate> theirs = [.. (read?.Items ?? []).Where(t => Fits(t, target.Language))];
        List<ProjectTemplate> own = [.. Own(target).Select(t => TwinOf(t, theirs) is { } twin ? t with { Twin = twin } : t)];
        List<ProjectTemplate> all = [.. own, .. theirs.Where(t => !own.Any(o => o.Twin == t))];
        List<ProjectTemplate> refused = [.. all.Where(t => WhyNot(target, t) is not null)];
        List<ProjectTemplate> made = [.. all.Where(t => !refused.Contains(t))];
        Dictionary<string, (ItemKind Kind, List<ProjectTemplate> Members)> kinds = new(StringComparer.Ordinal);
        foreach (ProjectTemplate template in made)
        {
            ItemKind kind = KindOf(template);
            if (!kinds.TryGetValue(kind.Name, out (ItemKind Kind, List<ProjectTemplate> Members) found))
            {
                kinds[kind.Name] = found = (kind, []);
            }
            found.Members.Add(template);
        }
        List<string> order = [.. FirstAmong(target, made).Select(t => KindOf(t).Name).Distinct()];
        order.AddRange(Always.Where(k => !order.Contains(k)));
        order.AddRange(Kinds.Select(k => k.Name).Where(k => !order.Contains(k)));
        order.AddRange(kinds.Keys.Where(k => !order.Contains(k)).Order(Collation.Shown));
        List<ItemGroup> groups = [.. order.Where(kinds.ContainsKey).Select(k => new ItemGroup(kinds[k].Kind.Said, Folded([.. Ordered(target, kinds[k].Members)], kinds[k].Kind, LeadingForms(target, kinds[k].Members, kinds[k].Kind))))];
        if (refused.Count > 0)
        {
            groups.Add(new ItemGroup(TemplateWords.ItemsRefused, Folded([.. refused.OrderBy(t => t.Titled.Shown, Collation.Shown)], null, new HashSet<string>()), Refused: true));
        }
        return groups;
    }

    /// <summary>dotnet new's template of the same item as one of Passenger's own C# types, or its Razor component, by its short
    /// name (its class of Class); null for any other.</summary>
    private static ProjectTemplate? TwinOf(ProjectTemplate own, List<ProjectTemplate> theirs) => IsOwnType(own) || own.ShortNames.Contains(OwnTemplates.RazorComponentName)
        ? theirs.FirstOrDefault(t => t.ShortNames.Intersect(own.ShortNames, StringComparer.OrdinalIgnoreCase).Any())
        : null;

    private static bool IsOwnType(ProjectTemplate template) => template.Own is not null && OwnTemplates.TypeKinds.Contains(template.Name);

    /// <summary>The forms a group's rows lead with: those the project's kind puts first are of (XAML, of a MAUI project's
    /// ContentPage (XAML)), which every row of the group then opens on alike.</summary>
    private static HashSet<string> LeadingForms(ItemTarget target, List<ProjectTemplate> members, ItemKind kind) =>
        new([.. FirstAmong(target, members).Select(t => Stem(Named(t, kind))?.Form).OfType<string>()], StringComparer.OrdinalIgnoreCase);

    /// <summary>A group's templates as its rows, in their order, each family where its first stands: Passenger's own C# types
    /// one row (Class), and dotnet new's whose names under the heading are one but for a form in brackets one row of that
    /// name, each form a Type named by its brackets (".NET MAUI Window (XAML)" and "(C#)" are Window, XAML and C#), in one
    /// order for every row of the group (<paramref name="leading"/> first, then by name).</summary>
    private static IReadOnlyList<TemplateFamily> Folded(List<ProjectTemplate> members, ItemKind? kind, HashSet<string> leading)
    {
        List<List<ProjectTemplate>> folds = [];
        Dictionary<string, List<ProjectTemplate>> byKey = new(StringComparer.OrdinalIgnoreCase);
        foreach (ProjectTemplate template in members)
        {
            // Passenger's own types are one thing whatever their names, which no name of dotnet new's starts with a space.
            string? key = IsOwnType(template) ? " types" : template.Own is null && Stem(Named(template, kind)) is ({ } stem, _) ? stem : null;
            if (key is not null && byKey.TryGetValue(key, out List<ProjectTemplate>? fold))
            {
                fold.Add(template);
                continue;
            }
            List<ProjectTemplate> made = [template];
            folds.Add(made);
            if (key is not null)
            {
                byKey[key] = made;
            }
        }
        return [.. folds.Select(f => f.Count > 1 ? Fold(f, kind, leading) : Family(f[0], kind))];
    }

    /// <summary>The forms of one thing as one row: Passenger's own types as Class, each Type as Passenger names it; dotnet
    /// new's by their name before the brackets, each Type by what the brackets hold, the leading forms first, then by name.</summary>
    private static TemplateFamily Fold(List<ProjectTemplate> forms, ItemKind? kind, HashSet<string> leading)
    {
        if (forms[0].Own is not null)
        {
            ProjectTemplate[] types = [.. forms.Select(t => t with { Family = forms[0].Name, TypeName = t.Titled.Shown })];
            return new TemplateFamily(forms[0].Name, types) { Said = forms[0].Titled, NamedFor = types[0] };
        }
        string name = Stem(Named(forms[0], kind))!.Value.Stem;
        return new TemplateFamily(name, [.. forms.Select(t => t with { Family = name, TypeName = Stem(Named(t, kind))!.Value.Form })
            .OrderBy(t => !leading.Contains(t.TypeName)).ThenBy(t => t.TypeName, Collation.Shown)]) { Said = Words.Verbatim(name) };
    }

    /// <summary>A name's part before a form in brackets at its end, and the form ("Window" and "XAML" of "Window (XAML)");
    /// null for a name with none.</summary>
    private static (string Stem, string Form)? Stem(string name) =>
        name.EndsWith(')') && name.LastIndexOf(" (", StringComparison.Ordinal) is var open and > 0
            ? (name[..open].Trim(), name[(open + 2)..^1].Trim()) : null;

    /// <summary>A template's name under its heading: dotnet new's with the kind's words cut, Passenger's own as written.</summary>
    private static string Named(ProjectTemplate template, ItemKind? kind) =>
        template.Own is null && kind is not null ? Cut(template.Name, kind.Cut) : template.Name;

    /// <summary>A group's templates in its order: those the project's kind puts first, in its order, then Passenger's own,
    /// then dotnet new's by name.</summary>
    private static IEnumerable<ProjectTemplate> Ordered(ItemTarget target, List<ProjectTemplate> members) =>
        members.OrderBy(t => FirstPlace(target, t)).ThenBy(t => t.Own is null).ThenBy(t => t.Own is null ? t.Titled.Shown : string.Empty, Collation.Shown);

    /// <summary>The kind a template is of: the first of <see cref="Kinds"/> its classifications take, else its first
    /// classification as written, else none's.</summary>
    private static ItemKind KindOf(ProjectTemplate template)
    {
        HashSet<string> classifications = new(template.Classifications, StringComparer.OrdinalIgnoreCase);
        return Kinds.FirstOrDefault(k => k.Takes(classifications))
            ?? (template.Classifications is [{ } first, ..] ? new ItemKind(first, Words.Verbatim(first), _ => false, []) : new ItemKind(string.Empty, TemplateWords.ItemsOther, _ => false, []));
    }

    /// <summary>A template as a row of its own, named as its heading leaves it (Passenger's own as Passenger names them,
    /// dotnet new's with the kind's words cut); a refused one, under no kind's heading, whole.</summary>
    private static TemplateFamily Family(ProjectTemplate template, ItemKind? kind)
    {
        string name = Named(template, kind);
        Words said = template.Own is not null || kind is null ? template.Titled : Words.Verbatim(name);
        return new TemplateFamily(name, [template with { Family = name, TypeName = name }]) { Said = said };
    }

    /// <summary>A name without the words its heading says already, at its start; whole where nothing would be left.</summary>
    private static string Cut(string name, string[] cut)
    {
        foreach (string words in cut)
        {
            if (name.StartsWith(words, StringComparison.OrdinalIgnoreCase) && name.Length > words.Length)
            {
                return name[words.Length..].Trim();
            }
        }
        return name;
    }

    /// <summary>A kind of item: its name, its heading's words, the classifications that make a template one, and the words
    /// cut from a name under its heading.</summary>
    private sealed record ItemKind(string Name, Words Said, Func<IReadOnlySet<string>, bool> Takes, string[] Cut);
}
