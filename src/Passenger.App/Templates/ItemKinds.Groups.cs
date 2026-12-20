using Passenger.Core;

namespace Passenger.App.Templates;

/// <summary>A heading of New Item's list and the rows under it, each a family of the templates it folds together (one
/// alone, as yet); the last, of what dotnet new refuses in the folder, <see cref="Refused"/>.</summary>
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
    /// own lead in their order, then Passenger's own, then dotnet new's by name. Nothing is left out.</summary>
    public static IReadOnlyList<ItemGroup> Groups(ItemTarget target, TemplateCatalog? read)
    {
        List<ProjectTemplate> all = [.. Own(target), .. (read?.Items ?? []).Where(t => Fits(t, target.Language))];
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
        List<ItemGroup> groups = [.. order.Where(kinds.ContainsKey).Select(k => new ItemGroup(kinds[k].Kind.Said, [.. Ordered(target, kinds[k].Members).Select(t => Family(t, kinds[k].Kind))]))];
        if (refused.Count > 0)
        {
            groups.Add(new ItemGroup(TemplateWords.ItemsRefused, [.. refused.OrderBy(t => t.Titled.Shown, Collation.Shown).Select(t => Family(t, null))], Refused: true));
        }
        return groups;
    }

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
        string name = template.Own is null && kind is not null ? Cut(template.Name, kind.Cut) : template.Name;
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
