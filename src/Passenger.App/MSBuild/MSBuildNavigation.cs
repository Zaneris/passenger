using Passenger.Core;
using Passenger.Host;
using Passenger.Text;
using Passenger.Xaml.Syntax;

namespace Passenger.App.MSBuild;

public enum MSBuildSymbolKind
{
    Property,
    Item,
    Metadata,
    Target,
    Task,
    Element,
    Attribute,
    Import,
    Sdk,
    File,
}

/// <summary>What a name at an offset of an MSBuild file is: a property (set or referenced), an item type, a piece of
/// metadata, a target, a task, a structural element or attribute, an import, an SDK or a file an item names; with the
/// element it is on, where it is written and, for an attribute or metadata, the element or item type it belongs to.</summary>
public sealed record MSBuildSymbol(MSBuildSymbolKind Kind, string Name, TextRange Range, XmlElement? Element, string? Owner = null);

/// <summary>A place Go to Declaration offers: what it is, and where.</summary>
public sealed record MSBuildTarget(Words Title, MSBuildPlace Place);

/// <summary>Hover and Go to Declaration in an MSBuild file: the name at an offset read from the text as typed, described
/// from the project's evaluation (a property's value and where it was last set, an item element's items, a target's
/// definitions, an import's file) and MSBuild's schemas' documentation, and the places it leads to, the SDK's own files
/// among them.</summary>
public static class MSBuildNavigation
{
    public static MSBuildSymbol? At(XmlTree tree, int offset)
    {
        string text = tree.Text;
        if (offset < 0 || offset > text.Length || tree.InComment(offset))
        {
            return null;
        }
        XmlPlace place = tree.PlaceAt(offset);
        switch (place.Kind)
        {
            case XmlPlaceKind.StartTagName or XmlPlaceKind.EndTagName when place.Element is { } element:
                TextRange name = place.Kind == XmlPlaceKind.StartTagName ? element.NameRange : element.EndTagNameRange ?? element.NameRange;
                return MSBuildSyntax.RoleOf(element) switch
                {
                    MSBuildRole.Property => new MSBuildSymbol(MSBuildSymbolKind.Property, element.LocalName, name, element),
                    MSBuildRole.Item => new MSBuildSymbol(MSBuildSymbolKind.Item, element.LocalName, name, element),
                    MSBuildRole.Metadata => new MSBuildSymbol(MSBuildSymbolKind.Metadata, element.LocalName, name, element, element.Parent!.LocalName),
                    MSBuildRole.Task => new MSBuildSymbol(MSBuildSymbolKind.Task, element.LocalName, name, element),
                    MSBuildRole.Project or MSBuildRole.Structure => new MSBuildSymbol(MSBuildSymbolKind.Element, element.LocalName, name, element),
                    _ => null,
                };
            case XmlPlaceKind.AttributeName when place.Element is { } element && place.Attribute is { } attribute:
                return MSBuildSyntax.RoleOf(element) == MSBuildRole.Item && !(attribute.Name is "Include" or "Exclude" or "Remove" or "Update" or "Condition" or "Label")
                    ? new MSBuildSymbol(MSBuildSymbolKind.Metadata, attribute.Name, attribute.NameRange, element, element.LocalName)
                    : new MSBuildSymbol(MSBuildSymbolKind.Attribute, attribute.Name, attribute.NameRange, element, element.LocalName);
            case XmlPlaceKind.AttributeValue when place.Element is { } element && place.Attribute is { } attribute:
                return InValue(text, attribute.ValueStart, attribute.ValueEnd, offset, element) ?? AttributeValue(text, element, attribute, offset);
            case XmlPlaceKind.Content when place.Element is { } element && element.Children.Count == 0:
                TextRange content = element.Content;
                return InValue(text, content.Start, content.End, offset, element)
                    ?? (MSBuildSyntax.RoleOf(element) == MSBuildRole.Property && content.Length > 0
                        ? new MSBuildSymbol(MSBuildSymbolKind.Property, element.LocalName, element.NameRange, element)
                        : null);
        }
        return null;
    }

    /// <summary>A reference in a value: <c>$(Name)</c>, <c>@(Type)</c>, <c>%(Name)</c>.</summary>
    private static MSBuildSymbol? InValue(string text, int start, int end, int offset, XmlElement element) =>
        MSBuildSyntax.ReferenceAt(text, start, end, offset) is not { } reference || reference.Name.Length == 0 ? null : reference.Sigil switch
        {
            '$' => new MSBuildSymbol(MSBuildSymbolKind.Property, reference.Name, reference.NameRange, null),
            '@' => new MSBuildSymbol(MSBuildSymbolKind.Item, reference.Name, reference.NameRange, null),
            _ => new MSBuildSymbol(MSBuildSymbolKind.Metadata, reference.Name, reference.NameRange, null, reference.ItemType),
        };

    /// <summary>What an attribute's value names: a target of a list, an import's file, an SDK, a referenced file.</summary>
    private static MSBuildSymbol? AttributeValue(string text, XmlElement element, XmlAttribute attribute, int offset)
    {
        if (MSBuildSyntax.NamesTargets(element, attribute))
        {
            (string name, TextRange range) = MSBuildSyntax.EntryAt(text, attribute.ValueStart, attribute.ValueEnd, offset);
            return name.Length == 0 || MSBuildSyntax.IsExpression(name) ? null : new MSBuildSymbol(MSBuildSymbolKind.Target, name, range, element);
        }
        if (attribute.Name == "Sdk" || (element.LocalName == "Sdk" && attribute.Name == "Name"))
        {
            return new MSBuildSymbol(MSBuildSymbolKind.Sdk, attribute.Value.Trim(), attribute.ValueRange, element);
        }
        if (element.LocalName == "Import" && attribute.Name == "Project")
        {
            return new MSBuildSymbol(MSBuildSymbolKind.Import, attribute.Value.Trim(), attribute.ValueRange, element);
        }
        if (MSBuildSyntax.RoleOf(element) == MSBuildRole.Item && attribute.Name is "Include" or "Update")
        {
            if (MSBuildSyntax.PackageItems.Contains(element.LocalName))
            {
                return new MSBuildSymbol(MSBuildSymbolKind.Item, element.LocalName, attribute.ValueRange, element);
            }
            (string entry, TextRange range) = MSBuildSyntax.EntryAt(text, attribute.ValueStart, attribute.ValueEnd, offset);
            return entry.Length == 0 || MSBuildSyntax.IsExpression(entry) || entry.IndexOfAny(['*', '?']) >= 0 ? null
                : new MSBuildSymbol(MSBuildSymbolKind.File, Core.ItemPaths.Unescaped(entry), range, element);
        }
        return null;
    }

    /// <summary>The 1-based line and column of an offset, as MSBuild counts its places: an XML reader's lines
    /// (<see cref="Lsp.ServerLines.OfXml"/>).</summary>
    public static (int Line, int Column) PlaceOf(string text, int offset)
    {
        Lsp.LspPosition position = Lsp.ServerLines.OfXml(TextSnapshot.From(text)).PositionOf(Math.Min(offset, text.Length));
        return (position.Line + 1, position.Character + 1);
    }

    /// <summary>The hover card's lines, its first the name as code: what the name is and, from the evaluation, its value
    /// now and where that was set; null where it says nothing.</summary>
    public static IReadOnlyList<Words>? Describe(MSBuildSymbol symbol, MSBuildContext context, VulnerabilityLookup? vulnerabilities = null)
    {
        MSBuildInsight? insight = context.Insight;
        List<Words> card = [];
        switch (symbol.Kind)
        {
            case MSBuildSymbolKind.Property:
                InsightProperty? property = insight?.Property(symbol.Name);
                card.Add(property is null ? Words.Verbatim(symbol.Name) : Assigned(property.Name, property.Value));
                card.Add(property is null ? (insight is { Evaluated: true } ? MSBuildWords.PropertyUnset : MSBuildWords.Property)
                    : MSBuildWords.PropertyFrom(Origin(property, insight!)));
                AppendDocumentation(card, context.Schema.Properties.GetValueOrDefault(symbol.Name)?.Documentation);
                break;
            case MSBuildSymbolKind.Item:
                DescribeItem(card, symbol, context, vulnerabilities);
                break;
            case MSBuildSymbolKind.Metadata:
                card.Add(Words.Verbatim(symbol.Owner is { } owner ? $"%({owner}.{symbol.Name})" : $"%({symbol.Name})"));
                card.Add(MSBuildWords.Metadata);
                AppendDocumentation(card, symbol.Owner is { } type ? Documentation(context, type, symbol.Name) : null);
                break;
            case MSBuildSymbolKind.Target:
                card.Add(Words.Verbatim($"Target {symbol.Name}"));
                if (insight?.Target(symbol.Name) is { } target && target.Defined.Count > 0)
                {
                    card.Add(target.Defined.Count > 1 ? MSBuildWords.TargetInMore(Where(insight.Place(target.Defined[0])), target.Defined.Count - 1)
                        : MSBuildWords.TargetIn(Where(insight.Place(target.Defined[0]))));
                }
                else
                {
                    card.Add(insight is { Evaluated: true } ? MSBuildWords.TargetNowhere : MSBuildWords.Target);
                }
                break;
            case MSBuildSymbolKind.Task:
                card.Add(Words.Verbatim($"Task {symbol.Name}"));
                card.Add(MSBuildWords.Task);
                AppendDocumentation(card, context.Schema.Tasks.GetValueOrDefault(symbol.Name)?.Documentation);
                break;
            case MSBuildSymbolKind.Element:
                card.Add(Words.Verbatim(symbol.Name));
                AppendDocumentation(card, context.Schema.Structure.GetValueOrDefault(symbol.Name)?.Documentation);
                if (symbol.Name == "Import" && symbol.Element is { } import && Imported(import, context) is { Count: > 0 } files)
                {
                    card.Add(MSBuildWords.Imports(Words.Names(files).Aggregate(Clauses.Beside)));
                }
                break;
            case MSBuildSymbolKind.Attribute:
                card.Add(Words.Verbatim($"{symbol.Owner}.{symbol.Name}"));
                AppendDocumentation(card, AttributeDocumentation(context, symbol));
                break;
            case MSBuildSymbolKind.Import:
                card.Add(Words.Verbatim($"Import {symbol.Name}"));
                card.Add(symbol.Element is { } element && Imported(element, context) is { Count: > 0 } imported
                    ? MSBuildWords.Imports(Words.Names(imported).Aggregate(Clauses.Beside))
                    : insight is { Evaluated: true } ? MSBuildWords.ImportsNothing : MSBuildWords.Import);
                break;
            case MSBuildSymbolKind.Sdk:
                card.Add(Words.Verbatim($"Sdk {symbol.Name}"));
                card.Add(insight?.SdkImports(symbol.Name) is { Count: > 0 } sdk ? MSBuildWords.SdkFrom(Words.Verbatim(Path.GetDirectoryName(Path.GetDirectoryName(sdk[0])) ?? string.Empty))
                    : MSBuildWords.Sdk);
                break;
            case MSBuildSymbolKind.File:
                string full = Full(context.Path, symbol.Name);
                card.Add(Words.Verbatim(symbol.Name));
                card.Add(!Core.FoundPaths.Askable(full) || There(full) ? Words.Verbatim(full) : MSBuildWords.NotThere(Words.Verbatim(full)));
                break;
        }
        return card.Count == 0 ? null : card;
    }

    /// <summary>A property or metadata and its value, as the card's code shows them.</summary>
    private static Words Assigned(string name, string value) =>
        value.Trim().Length == 0 ? MSBuildWords.AssignedEmpty(Words.Verbatim(name)) : Words.Verbatim($"{name} = {Shown(value)}");

    /// <summary>An item element's or item type's card: its items as evaluated, the first's metadata, a package's version
    /// (its central one under central package management) and a known vulnerability or deprecation of it.</summary>
    private static void DescribeItem(List<Words> card, MSBuildSymbol symbol, MSBuildContext context, VulnerabilityLookup? vulnerabilities)
    {
        MSBuildInsight? insight = context.Insight;
        string type = symbol.Name;
        InsightItem? made = symbol.Element is { } element && insight is not null
            ? insight.ItemsAt(context.Path, PlaceOf(context.Tree.Text, element.Start).Line, PlaceOf(context.Tree.Text, element.Start).Column)
            : null;
        if (made is not null)
        {
            Words includes = Words.Verbatim($"{type} {string.Join(";", made.Includes.Take(3))}");
            card.Add(made.Count > 3 ? MSBuildWords.MoreItems(includes, made.Count - 3) : includes);
            foreach ((string name, string value) in made.Metadata.Take(8))
            {
                card.Add(Assigned(name, value));
            }
        }
        else if (symbol.Element is { } written && MSBuildSyntax.ValueOf(written, "Include", context.Tree.Text) is { Length: > 0 } include)
        {
            card.Add(Words.Verbatim($"{type} {include}"));
        }
        else
        {
            card.Add(Words.Verbatim($"@({type})"));
        }
        if (MSBuildSyntax.PackageItems.Contains(type) && symbol.Element is { } package && insight is not null
            && MSBuildSyntax.ValueOf(package, "Include", context.Tree.Text) is { Length: > 0 } id)
        {
            string? version = made?.Metadata.GetValueOrDefault(MSBuildNames.VersionOverride) is { Length: > 0 } overridden ? overridden : made?.Metadata.GetValueOrDefault(MSBuildNames.Version);
            if (string.IsNullOrEmpty(version) && type == MSBuildNames.PackageReference && insight.CentralVersions().TryGetValue(id, out (string Version, MSBuildPlace Place) central))
            {
                card.Add(MSBuildWords.CentralVersion(Words.Verbatim(central.Version), Where(central.Place)));
                version = central.Version;
            }
            if (version is { Length: > 0 } && vulnerabilities?.Invoke(id, version) is { } advisory)
            {
                card.AddRange(advisory);
            }
        }
        InsightItemType? known = insight?.ItemType(type);
        card.Add(known is null ? MSBuildWords.Item : MSBuildWords.ItemsIn(known.Count, Words.Verbatim(type)));
        AppendDocumentation(card, context.Schema.Items.GetValueOrDefault(type)?.Documentation);
    }

    /// <summary>The places Go to Declaration offers for a name, the one it would go to first; none where it leads nowhere.</summary>
    public static IReadOnlyList<MSBuildTarget> Targets(MSBuildSymbol symbol, MSBuildContext context)
    {
        MSBuildInsight? insight = context.Insight;
        if (insight is null)
        {
            return symbol.Kind == MSBuildSymbolKind.File && There(Full(context.Path, symbol.Name))
                ? [new MSBuildTarget(Words.Verbatim(symbol.Name), new MSBuildPlace(Full(context.Path, symbol.Name), 1, 1))]
                : [];
        }
        switch (symbol.Kind)
        {
            case MSBuildSymbolKind.Property:
                if (insight.Property(symbol.Name) is not { } property)
                {
                    return [];
                }
                (int line, int column) = symbol.Element is { } own ? PlaceOf(context.Tree.Text, own.Start) : (0, 0);
                return [.. property.Set.Select(insight.Place)
                    .Where(p => !(p.Line == line && p.Column == column && Core.PathNames.Same(p.Path, context.Path)))
                    .Select(p => new MSBuildTarget(MSBuildWords.NameIn(Words.Verbatim(property.Name), Where(p)), p))];
            case MSBuildSymbolKind.Target:
                return insight.Target(symbol.Name) is { } target
                    ? [.. target.Defined.Select(insight.Place).Select(p => new MSBuildTarget(MSBuildWords.NameIn(Words.Verbatim(symbol.Name), Where(p)), p))]
                    : [];
            case MSBuildSymbolKind.Item when symbol.Element is null:
                return insight.ItemType(symbol.Name) is { } type
                    ? [.. type.Defined.Select(insight.Place).Select(p => new MSBuildTarget(MSBuildWords.NameIn(Words.Verbatim(symbol.Name), Where(p)), p))]
                    : [];
            case MSBuildSymbolKind.Import:
            case MSBuildSymbolKind.Element when symbol.Name == "Import":
                return symbol.Element is { } import
                    ? [.. Imported(import, context).Select(f => new MSBuildTarget(Words.Verbatim(Path.GetFileName(f)), new MSBuildPlace(f, 1, 1)))]
                    : [];
            case MSBuildSymbolKind.Sdk:
                return [.. insight.SdkImports(symbol.Name).Select(f => new MSBuildTarget(MSBuildWords.FileOfSdk(Words.Verbatim(Path.GetFileName(f)), Words.Verbatim(symbol.Name)), new MSBuildPlace(f, 1, 1)))];
            case MSBuildSymbolKind.File:
                string full = Full(context.Path, symbol.Name);
                return There(full) ? [new MSBuildTarget(Words.Verbatim(symbol.Name), new MSBuildPlace(full, 1, 1))] : [];
        }
        return [];
    }

    /// <summary>The files an Import element brought in, as the evaluation has them.</summary>
    private static IReadOnlyList<string> Imported(XmlElement import, MSBuildContext context)
    {
        (int line, int column) = PlaceOf(context.Tree.Text, import.Start);
        return context.Insight?.ImportsAt(context.Path, line, column) ?? [];
    }

    /// <summary>The file a project's text names from its own folder, as the file system names it where the disk may be
    /// asked of it (<see cref="Core.FoundPaths"/>), else whole as written.</summary>
    private static string Full(string from, string relative)
    {
        try
        {
            string full = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(from)!, relative.Replace('\\', '/')));
            return Core.FoundPaths.Askable(full) ? Core.PathNames.Canonical(full) : full;
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return relative;
        }
    }

    /// <summary>Whether a file a project's text names is there, a share's or a device's never asked.</summary>
    private static bool There(string full) => Core.FoundPaths.Askable(full) && File.Exists(full);

    /// <summary>Where a property's value came from: the file and line that last set it, the environment, the command line.</summary>
    private static Words Origin(InsightProperty property, MSBuildInsight insight) => property.Origin switch
    {
        PropertyOrigin.Global => MSBuildWords.GlobalProperty,
        PropertyOrigin.Environment => MSBuildWords.FromEnvironment,
        PropertyOrigin.Reserved => MSBuildWords.Reserved,
        _ when property.Set.Count > 1 => MSBuildWords.SetInOver(Where(insight.Place(property.Set[0])), property.Set.Count - 1),
        _ when property.Set.Count > 0 => MSBuildWords.SetIn(Where(insight.Place(property.Set[0]))),
        _ => MSBuildWords.SetByMSBuild,
    };

    /// <summary>A place as a person reads it: the file's name and its line.</summary>
    public static Words Where(MSBuildPlace place) => place.Line > 0
        ? MSBuildWords.FileLine(Words.Verbatim(Path.GetFileName(place.Path)), Words.Verbatim(place.Line.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        : Words.Verbatim(Path.GetFileName(place.Path));

    /// <summary>A value on one line, its runs of white space (a list written a line an entry) as one space, and not too long.</summary>
    public static string Shown(string value)
    {
        string flat = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length == 0 ? "(empty)" : flat.Length > 200 ? flat[..199] + "…" : flat;
    }

    /// <summary>Words as written (MSBuild's documentation, a package's advisory), a line each, none blank.</summary>
    private static void AppendDocumentation(List<Words> card, string? documentation)
    {
        foreach (string line in (documentation ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries).Where(l => l.Length > 0))
        {
            card.Add(Words.Verbatim(line));
        }
    }

    private static string? Documentation(MSBuildContext context, string type, string metadata) =>
        context.Schema.Items.GetValueOrDefault(type) is { } item
            ? item.Child(metadata)?.Documentation ?? item.Attribute(metadata)?.Documentation
            : null;

    private static string? AttributeDocumentation(MSBuildContext context, MSBuildSymbol symbol)
    {
        if (symbol.Element is not { } element)
        {
            return null;
        }
        return MSBuildSyntax.RoleOf(element) switch
        {
            MSBuildRole.Item => context.Schema.Items.GetValueOrDefault(element.LocalName)?.Attribute(symbol.Name)?.Documentation
                ?? context.Schema.Items[MSBuildNames.Compile].Attribute(symbol.Name)?.Documentation,
            MSBuildRole.Task => context.Schema.Tasks.GetValueOrDefault(element.LocalName)?.Attribute(symbol.Name)?.Documentation,
            _ => context.Schema.Structure.GetValueOrDefault(element.LocalName)?.Attribute(symbol.Name)?.Documentation,
        };
    }
}

/// <summary>The card's lines on a package version: its known vulnerability, as NuGet's audit says it, and its owner's
/// deprecation of it; none for neither.</summary>
public delegate IReadOnlyList<Words> VulnerabilityLookup(string id, string version);
