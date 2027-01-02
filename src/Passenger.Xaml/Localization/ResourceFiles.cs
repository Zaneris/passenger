using Passenger.Xaml.Features;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Localization;

/// <summary>How a language's strings are kept: a .resx (the neutral one or a satellite), or an XLIFF 1.2 file of Arcade's
/// XliffTasks (<c>xlf/Name.fr.xlf</c> beside the .resx), which makes the satellites as it builds.</summary>
public enum ResourceFormat
{
    Resx,
    Xliff,
}

/// <summary>One key's entry in a language's file: its name and where it is written (a <c>&lt;data name&gt;</c>'s value, a
/// <c>&lt;trans-unit id&gt;</c>'s), the value (a .resx's <c>&lt;value&gt;</c>, an XLIFF unit's <c>&lt;target&gt;</c>, null with
/// none), an XLIFF target's state, the whole entry's stretch, a .resx's comment or an XLIFF unit's note, and an XLIFF
/// unit's source.</summary>
public sealed record ResourceEntry(string Name, string? Value, string? State, int NameStart, int NameEnd, int Start, int End, string? Comment = null,
    string? Source = null)
{
    /// <summary>Whether it gives its key in its language: a .resx entry always, an XLIFF unit once its target is there and no
    /// longer <c>new</c>.</summary>
    public bool Translated => Value is not null && State != "new";
}

/// <summary>A language's file of a resource: its culture (empty for the neutral .resx), how it keeps its strings, and its entries,
/// read from its text as it was when read (an open file's as the editor has it).</summary>
public sealed record ResourceFile(string Path, string Culture, ResourceFormat Format, IReadOnlyList<ResourceEntry> Entries)
{
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>The language as a person reads it (<see cref="CultureNames"/>), or "the neutral language" for the neutral file.</summary>
    public Words Language => Culture.Length == 0 ? LocalizationWords.NeutralLanguage : CultureNames.Words(Culture);

    /// <summary>A key's entry, as ResourceManager looks it up (its letter case counts); the first of two of one name.</summary>
    public ResourceEntry? Entry(string key) => Entries.FirstOrDefault(e => e.Name == key);
}

/// <summary>Every file of one resource, its neutral .resx and each language's: what a localizer, a generated resource class or
/// XAML's <c>{x:Static}</c> of one reads. <see cref="BasePath"/> is its folder and name, no culture or extension.</summary>
public sealed record ResourceSet(string BasePath, IReadOnlyList<ResourceFile> Files)
{
    public string Name => Path.GetFileName(BasePath);

    public ResourceFile? Neutral => Files.FirstOrDefault(f => f.Culture.Length == 0);

    /// <summary>The cultures its files give, each once, in order of their names.</summary>
    public IReadOnlyList<string> Cultures => [.. Files.Where(f => f.Culture.Length > 0).Select(f => f.Culture).Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Every key any of its files has, each once, in order.</summary>
    public IReadOnlyList<string> Keys => [.. Files.SelectMany(f => f.Entries).Select(e => e.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>How a culture gives a key: the file and entry that translate it; else the file where it is missing (its XLIFF
    /// file over a satellite, as XliffTasks makes the satellite from it) and the untranslated entry there, if any.</summary>
    public (ResourceFile File, ResourceEntry? Entry, bool Translated) In(string culture, string key)
    {
        ResourceFile[] files = [.. Files.Where(f => f.Culture.Equals(culture, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Format == ResourceFormat.Xliff ? 0 : 1)];
        foreach (ResourceFile file in files)
        {
            if (file.Entry(key) is { Translated: true } entry)
            {
                return (file, entry, true);
            }
        }
        return (files[0], files[0].Entry(key), false);
    }

    /// <summary>Each language its files have that lacks a key: the file to give it in, and whether it is there untranslated (an
    /// XLIFF unit still new).</summary>
    public IEnumerable<ResourceGap> Lacking(string key)
    {
        foreach (string culture in Cultures)
        {
            (ResourceFile file, ResourceEntry? entry, bool translated) = In(culture, key);
            if (!translated)
            {
                yield return new ResourceGap(key, BasePath, file, culture, entry is not null);
            }
        }
    }

    /// <summary>What a key is in each language, the neutral file's first: its value, or that it has none, is not
    /// translated yet or wants review.</summary>
    public IReadOnlyList<Words> Languages(string key)
    {
        List<Words> lines = [];
        if (Neutral is { } neutral)
        {
            lines.Add(neutral.Entry(key) is { } given ? LocalizationWords.NeutralValue(given.Value ?? string.Empty) : LocalizationWords.NeutralNone(neutral.Name));
        }
        foreach (string culture in Cultures)
        {
            (ResourceFile file, ResourceEntry? entry, bool translated) = In(culture, key);
            lines.Add(translated ? entry!.State is { } state && state.StartsWith("needs-review", StringComparison.Ordinal)
                    ? LocalizationWords.CultureValueToReview(culture, entry.Value!) : LocalizationWords.CultureValue(culture, entry.Value!)
                : entry is not null ? LocalizationWords.CultureNotTranslated(culture, file.Name)
                : LocalizationWords.CultureNone(culture, file.Name));
        }
        return lines;
    }

    /// <summary>The hover card on a key read through <paramref name="type"/>: the key and the class (with the resource's
    /// name where it is not the class's), then each language's line (<see cref="Languages"/>); C#'s and XAML's alike.</summary>
    public Words Card(string key, string type) =>
        Languages(key).Prepend(LocalizationWords.KeyCard(key, Name == type ? type : $"{type}, {Name}")).Aggregate(Clauses.Below);
}

/// <summary>A key a language of a resource lacks: the key, the resource's base path, the file to give it in, the culture,
/// and whether the file has it untranslated (an XLIFF unit still new).</summary>
public sealed record ResourceGap(string Key, string BasePath, ResourceFile File, string Culture, bool Untranslated)
{
    /// <summary>The words of a warning of it.</summary>
    public Words Message => Untranslated ? XamlDiagnosticWords.NotTranslatedYet(Key, File.Language, File.Name) : XamlDiagnosticWords.NoTranslation(Key, File.Language, File.Name);
}

/// <summary>A resource's files found and read: where a resource's files are by its base path (<see cref="Of"/>) or by the
/// name ResourceManager looks it up by (<see cref="Named"/>, as MSBuild names an embedded .resx), and each language's
/// entries with their places. A file on disk is read again only once its length or time changed, an open one's text once
/// it changed; both read on any thread, so off the UI thread.</summary>
public static class ResourceFiles
{
    private static readonly FileMemo<ResourceFile> Read = new();
    private static readonly ConditionalWeakTable<TextSnapshot, ResourceFile> ReadOpen = [];
    private static readonly Lazy<HashSet<string>> KnownCultures = new(() =>
        new HashSet<string>(CultureInfo.GetCultures(CultureTypes.AllCultures).Select(c => c.Name).Where(n => n.Length > 0), StringComparer.OrdinalIgnoreCase));

    /// <summary>Whether a file keeps a language's strings: a .resx or an XLIFF file.</summary>
    public static bool Holds(string path) =>
        path.EndsWith(".resx", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".xlf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Every file of the resource at a base path (<c>Pages/Home</c>): <c>Home.resx</c>, each <c>Home.&lt;culture&gt;.resx</c>,
    /// and each <c>xlf/Home.&lt;culture&gt;.xlf</c> beside them; a file the editor has open read as it has it (<paramref name="open"/>,
    /// null for one not open), the rest from the disk. Empty where it has none.</summary>
    public static ResourceSet Of(string basePath, Func<string, TextSnapshot?>? open = null)
    {
        string folder = Path.GetDirectoryName(basePath) ?? string.Empty;
        string name = Path.GetFileName(basePath);
        List<ResourceFile> files = [];
        foreach (string path in FilesIn(folder, name + ".*resx"))
        {
            string stem = Path.GetFileNameWithoutExtension(path);
            string culture = stem.Length == name.Length ? string.Empty : CultureOf(stem);
            if (stem.Length == name.Length || culture.Length > 0 && stem.Length == name.Length + 1 + culture.Length && stem.StartsWith(name + ".", StringComparison.Ordinal))
            {
                if (Load(path, culture, ResourceFormat.Resx, open) is { } file)
                {
                    files.Add(file);
                }
            }
        }
        foreach (string path in FilesIn(Path.Combine(folder, "xlf"), name + ".*.xlf"))
        {
            string stem = Path.GetFileNameWithoutExtension(path);
            string culture = CultureOf(stem);
            if (culture.Length > 0 && stem.Length == name.Length + 1 + culture.Length && Load(path, culture, ResourceFormat.Xliff, open) is { } file)
            {
                files.Add(file);
            }
        }
        return new ResourceSet(basePath, [.. files.OrderBy(f => f.Culture, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Format)]);
    }

    /// <summary>A resource's files: those at the base paths beside the code that names it (a Designer file's .resx) first, else
    /// those MSBuild embeds under the name ResourceManager looks it up by, under its project's folder; null where none are.</summary>
    public static ResourceSet? Find(IEnumerable<string> beside, string projectFolder, string rootNamespace, string name, Func<string, TextSnapshot?>? open = null)
    {
        foreach (string basePath in beside.Concat(Named(projectFolder, rootNamespace, name)))
        {
            if (Of(basePath, open) is { Files.Count: > 0 } set)
            {
                return set;
            }
        }
        return null;
    }

    /// <summary>The base paths, under a project's folder, of the resources MSBuild embeds by a name (<c>Shop.Pages.Home</c>): a
    /// .resx is named its project's root namespace, its folders as identifiers (a '-' or a space an '_') and its file name as
    /// written, each joined by a '.', its culture left off (CreateManifestResourceName).</summary>
    public static IReadOnlyList<string> Named(string projectFolder, string rootNamespace, string name)
    {
        string rest = rootNamespace.Length == 0 ? name
            : name.StartsWith(rootNamespace + ".", StringComparison.Ordinal) ? name[(rootNamespace.Length + 1)..] : string.Empty;
        List<string> found = [];
        if (rest.Length > 0)
        {
            Walk(projectFolder, rest.Split('.'), 0, found, 0);
        }
        return found;
    }

    private static void Walk(string folder, string[] segments, int at, List<string> found, int depth)
    {
        string named = string.Join('.', segments[at..]);
        foreach (string path in FilesIn(folder, "*.*resx").Concat(FilesIn(Path.Combine(folder, "xlf"), "*.xlf")))
        {
            string stem = Path.GetFileNameWithoutExtension(path);
            string culture = CultureOf(stem);
            string neutral = culture.Length > 0 ? stem[..^(culture.Length + 1)] : stem;
            string basePath = Path.GetFileName(Path.GetDirectoryName(path)) == "xlf" && path.EndsWith(".xlf", StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(folder, neutral) : Path.Combine(Path.GetDirectoryName(path)!, neutral);
            if (neutral == named && !found.Contains(basePath, StringComparer.Ordinal))
            {
                found.Add(basePath);
            }
        }
        if (depth > 16 || at >= segments.Length - 1)
        {
            return;
        }
        foreach (string sub in FoldersIn(folder))
        {
            string[] parts = Identifier(Path.GetFileName(sub)).Split('.');
            if (parts.Length < segments.Length - at && parts.Select((p, i) => p == segments[at + i]).All(same => same) && !ProjectFolders.HoldsProject(sub))
            {
                Walk(sub, segments, at + parts.Length, found, depth + 1);
            }
        }
    }

    /// <summary>A folder's name as MSBuild writes it in a resource's name (MakeValidEverettFolderIdentifier): each part between
    /// dots made an identifier, a character that cannot be in one an '_', one that cannot start one put after an '_'.</summary>
    internal static string Identifier(string name)
    {
        StringBuilder made = new(name.Length + 1);
        string[] parts = name.Split('.');
        for (int p = 0; p < parts.Length; p++)
        {
            if (p > 0)
            {
                made.Append('.');
            }
            string part = parts[p];
            for (int i = 0; i < part.Length; i++)
            {
                char c = part[i];
                bool valid = char.IsLetterOrDigit(c) || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.ConnectorPunctuation
                    or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
                if (i == 0 && !(char.IsLetter(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.ConnectorPunctuation))
                {
                    made.Append('_');
                    if (valid)
                    {
                        made.Append(c);
                    }
                    continue;
                }
                made.Append(valid ? c : '_');
            }
        }
        return made.ToString() == "_" ? "__" : made.ToString();
    }

    /// <summary>The culture a file's name ends in before its extension (<c>Home.fr</c>, <c>Home.zh-Hans</c>), as MSBuild's
    /// AssignCulture takes one: a culture .NET knows; empty for none.</summary>
    public static string CultureOf(string stem)
    {
        int dot = stem.LastIndexOf('.');
        return dot > 0 && stem[(dot + 1)..] is { Length: > 0 } last && KnownCultures.Value.Contains(last) ? last : string.Empty;
    }

    private static ResourceFile? Load(string path, string culture, ResourceFormat format, Func<string, TextSnapshot?>? open)
    {
        if (open?.Invoke(path) is { } snapshot)
        {
            return ReadOpen.GetValue(snapshot, text => Parse(path, culture, format, text.ToString()));
        }
        return Read.Get(path, file => Parse(file, culture, format, File.ReadAllText(file)));
    }

    /// <summary>A language's file read from its text: a .resx's string entries (an entry of another type, a file's or an
    /// image's, left out), an XLIFF file's units.</summary>
    public static ResourceFile Parse(string path, string culture, ResourceFormat format, string text)
    {
        XmlTree tree = XmlTree.Parse(text);
        List<ResourceEntry> entries = [];
        foreach (XmlElement element in tree.Elements)
        {
            if (format == ResourceFormat.Resx && element.Name == "data" && element.Parent?.Name == "root" && element.Attribute("name") is { HasValue: true } name
                && element.Attribute("type") is null && element.Attribute("mimetype") is null)
            {
                XmlElement? value = element.Children.FirstOrDefault(c => c.Name == "value");
                XmlElement? comment = element.Children.FirstOrDefault(c => c.Name == "comment");
                entries.Add(new ResourceEntry(name.Value, value is null ? string.Empty : ContentOf(text, value), null, name.ValueStart, name.ValueEnd, element.Start,
                    element.End, comment is null ? null : ContentOf(text, comment)));
            }
            else if (format == ResourceFormat.Xliff && element.Name == "trans-unit" && element.Attribute("id") is { HasValue: true } id)
            {
                XmlElement? target = element.Children.FirstOrDefault(c => c.Name == "target");
                XmlElement? source = element.Children.FirstOrDefault(c => c.Name == "source");
                XmlElement? note = element.Children.FirstOrDefault(c => c.Name == "note");
                entries.Add(new ResourceEntry(id.Value, target is null ? null : ContentOf(text, target), target?.Attribute("state")?.Value, id.ValueStart, id.ValueEnd,
                    element.Start, element.End, note is null ? null : ContentOf(text, note), source is null ? null : ContentOf(text, source)));
            }
        }
        return new ResourceFile(path, culture, format, entries);
    }

    /// <summary>An element's content as a reader reads it: its character references read, a CDATA section's text as it is.</summary>
    private static string ContentOf(string text, XmlElement element)
    {
        TextRange content = element.Content;
        string raw = text.Substring(content.Start, Math.Min(content.Length, text.Length - content.Start));
        return XmlEntities.DecodeText(raw);
    }

    /// <summary>A .resx's text with a key given a value: a new <c>&lt;data&gt;</c> after its last string's, written as that one is
    /// (on one line or three, its indentation, xml:space) with no comment, or on three lines with xml:space where it has none (a
    /// file's or an image's type is never copied); every other character kept. Null where the text has no <c>&lt;root&gt;</c> to
    /// hold it, or has the key already.</summary>
    public static string? WithEntry(string text, string key, string value)
    {
        XmlTree tree = XmlTree.Parse(text);
        if (tree.Root is not { Name: "root" } root || !root.IsStartTagClosed || root.EndTagStart is not { } rootEnd
            || root.Children.Any(c => c.Name == "data" && c.Attribute("name")?.Value == key))
        {
            return null;
        }
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string name = XmlEntities.Encode(key, '"');
        string written = XmlEntities.Encode(value);
        XmlElement? last = root.Children.LastOrDefault(c => c.Name == "data" && c.Attribute("name") is { HasValue: true } && c.Attribute("type") is null
            && c.Attribute("mimetype") is null && c.Children.Any(v => v.Name == "value") && c.IsClosed);
        if (last is not null)
        {
            XmlAttribute named = last.Attribute("name")!;
            XmlElement held = last.Children.First(c => c.Name == "value");
            List<(int Start, int End, string Text)> changes = [(named.ValueStart, named.ValueEnd, named.Quote == '\'' ? XmlEntities.Encode(key, '\'') : name)];
            changes.Add(held.IsSelfClosing ? (held.Start, held.End, $"<value>{written}</value>") : (held.Content.Start, held.Content.End, written));
            if (last.Children.FirstOrDefault(c => c.Name == "comment") is { } comment)
            {
                // The comment goes with the white space before it, back to what came before it in the entry.
                int before = last.Children.Where(c => c.End <= comment.Start).Select(c => c.End).DefaultIfEmpty(last.StartTagEnd).Max();
                changes.Add((before, comment.End, string.Empty));
            }
            StringBuilder entry = new(text, last.Start, last.End - last.Start, last.End - last.Start + written.Length);
            foreach ((int start, int end, string replaced) in changes.OrderByDescending(c => c.Start))
            {
                entry.Remove(start - last.Start, end - start).Insert(start - last.Start, replaced);
            }
            return text[..last.End] + newline + IndentOf(text, last.Start, "  ") + entry + text[last.End..];
        }
        string made = $"  <data name=\"{name}\" xml:space=\"preserve\">{newline}    <value>{written}</value>{newline}  </data>{newline}";
        int lineStart = TextNavigation.LineStart(text, rootEnd);
        return text.AsSpan(lineStart, rootEnd - lineStart).IsWhiteSpace()
            ? text[..lineStart] + made + text[lineStart..]
            : text[..rootEnd] + newline + made + text[rootEnd..];
    }

    /// <summary>An XLIFF file's text with a key's unit translated: its target filled in, its state made <c>translated</c> and a
    /// machine's mark on it (<c>state-qualifier</c>) taken off, as the words are now those written, or, for a key it has no unit of, the unit XliffTasks would write for it (its id, the neutral text as its source, the
    /// target, the .resx's comment or an empty note) put among the others in order of their ids, as XliffTasks keeps them;
    /// every other character kept. Null where the text has no <c>&lt;body&gt;</c> to hold a new unit.</summary>
    public static string? WithTarget(string text, string key, string value, string source, string? note)
    {
        XmlTree tree = XmlTree.Parse(text);
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string written = XmlEntities.Encode(value);
        XmlElement[] units = [.. tree.Elements.Where(e => e.Name == "trans-unit" && e.Attribute("id") is { HasValue: true })];
        if (units.FirstOrDefault(u => u.Attribute("id")!.Value == key) is { } unit)
        {
            if (unit.Children.FirstOrDefault(c => c.Name == "target") is { } target)
            {
                if (target.IsSelfClosing)
                {
                    return text[..target.Start] + $"<target state=\"translated\">{written}</target>" + text[target.End..];
                }
                List<(int Start, int End, string With)> edits =
                [
                    (target.Content.Start, target.Content.End, written),
                    target.Attribute("state") is { HasValue: true } state ? (state.ValueStart, state.ValueEnd, "translated") : (target.NameEnd, target.NameEnd, " state=\"translated\""),
                ];
                if (target.Attribute("state-qualifier") is { } qualifier)
                {
                    int from = qualifier.NameStart;
                    while (from > 0 && char.IsWhiteSpace(text[from - 1]))
                    {
                        from--;
                    }
                    edits.Add((from, qualifier.HasValue ? Math.Min(qualifier.ValueEnd + 1, target.Content.Start) : qualifier.NameEnd, string.Empty));
                }
                return edits.OrderByDescending(e => e.Start).Aggregate(text, (wrote, edit) => wrote[..edit.Start] + edit.With + wrote[edit.End..]);
            }
            if (unit.Children.FirstOrDefault(c => c.Name == "source") is not { } given)
            {
                return null;
            }
            return text[..given.End] + newline + IndentOf(text, given.Start, "        ") + $"<target state=\"translated\">{written}</target>" + text[given.End..];
        }
        XmlElement? neighbour = units.FirstOrDefault(u => string.CompareOrdinal(u.Attribute("id")!.Value, key) > 0);
        XmlElement? model = neighbour ?? units.LastOrDefault();
        string outer = model is null ? "      " : IndentOf(text, model.Start, "      ");
        string inner = model?.Children.FirstOrDefault() is { } child ? IndentOf(text, child.Start, outer + "  ") : outer + "  ";
        string made = $"{outer}<trans-unit id=\"{XmlEntities.Encode(key, '"')}\">{newline}{inner}<source>{XmlEntities.Encode(source)}</source>{newline}"
            + $"{inner}<target state=\"translated\">{written}</target>{newline}{inner}{(note is { Length: > 0 } said ? $"<note>{XmlEntities.Encode(said)}</note>" : "<note />")}{newline}{outer}</trans-unit>";
        if (neighbour is not null)
        {
            int lineStart = TextNavigation.LineStart(text, neighbour.Start);
            return text.AsSpan(lineStart, neighbour.Start - lineStart).IsWhiteSpace()
                ? text[..lineStart] + made + newline + text[lineStart..]
                : text[..neighbour.Start] + made.TrimStart() + newline + outer + text[neighbour.Start..];
        }
        if (model is not null)
        {
            return text[..model.End] + newline + made + text[model.End..];
        }
        if (tree.Elements.FirstOrDefault(e => e.Name == "body") is not { EndTagStart: { } bodyEnd })
        {
            return null;
        }
        int bodyLine = TextNavigation.LineStart(text, bodyEnd);
        return text.AsSpan(bodyLine, bodyEnd - bodyLine).IsWhiteSpace()
            ? text[..bodyLine] + made + newline + text[bodyLine..]
            : text[..bodyEnd] + newline + made + newline + text[bodyEnd..];
    }

    /// <summary>A .resx's text with an entry (as <see cref="Parse"/> read it from that text) given a value: its
    /// <c>&lt;value&gt;</c>'s content written, one made after its start tag where it has none; every other character kept.
    /// Null where the text holds no such entry.</summary>
    public static string? WithValue(string text, ResourceEntry entry, string value)
    {
        if (DataOf(text, entry) is not { } data)
        {
            return null;
        }
        string written = XmlEntities.Encode(value);
        return data.Children.FirstOrDefault(c => c.Name == "value") is { } held
            ? held.IsSelfClosing ? text[..held.Start] + $"<value>{written}</value>" + text[held.End..] : text[..held.Content.Start] + written + text[held.Content.End..]
            : Inside(text, data, $"<value>{written}</value>");
    }

    /// <summary>A .resx's text with an entry's comment written: its <c>&lt;comment&gt;</c>'s content, one made after its value on
    /// a line of its own where it has none, or the comment taken away with the white space before it for an empty one; every
    /// other character kept. Null where the text holds no such entry.</summary>
    public static string? WithComment(string text, ResourceEntry entry, string comment)
    {
        if (DataOf(text, entry) is not { } data)
        {
            return null;
        }
        XmlElement? held = data.Children.FirstOrDefault(c => c.Name == "comment");
        if (comment.Length == 0)
        {
            if (held is null)
            {
                return text;
            }
            int before = held.Start;
            while (before > data.StartTagEnd && char.IsWhiteSpace(text[before - 1]))
            {
                before--;
            }
            return text[..before] + text[held.End..];
        }
        string written = XmlEntities.Encode(comment);
        return held is null ? Inside(text, data, $"<comment>{written}</comment>")
            : held.IsSelfClosing ? text[..held.Start] + $"<comment>{written}</comment>" + text[held.End..]
            : text[..held.Content.Start] + written + text[held.Content.End..];
    }

    /// <summary>A .resx's text with an entry's key named anew, written in the quote its name has; every other character kept.
    /// Null where the text holds no such entry, or another entry has that name.</summary>
    public static string? Renamed(string text, ResourceEntry entry, string name)
    {
        if (DataOf(text, entry) is not { } data || data.Attribute("name") is not { HasValue: true } named
            || data.Parent!.Children.Any(c => c != data && c.Name == "data" && c.Attribute("name")?.Value == name))
        {
            return null;
        }
        return text[..named.ValueStart] + XmlEntities.Encode(name, named.Quote == '\'' ? '\'' : '"') + text[named.ValueEnd..];
    }

    /// <summary>A .resx's text without some of its entries, each taken away with its line where it has the line to itself;
    /// every other character kept. Null where the text holds one of them no longer.</summary>
    public static string? Without(string text, IReadOnlyList<ResourceEntry> entries)
    {
        List<(int Start, int End)> cuts = [];
        foreach (ResourceEntry entry in entries)
        {
            if (DataOf(text, entry) is not { } data)
            {
                return null;
            }
            cuts.Add(Cut(text, data.Start, data.End));
        }
        StringBuilder made = new(text);
        foreach ((int start, int end) in cuts.Distinct().OrderByDescending(c => c.Start))
        {
            made.Remove(start, end - start);
        }
        return made.ToString();
    }

    /// <summary>A .resx made whole as Windows Forms' resource writer writes one: its schema and headers, then the elements a
    /// designer wrote (each as <see cref="WithElement"/> takes one), metadata first, then assemblies, then data, in the order
    /// given within each kind; its lines broken with <paramref name="newline"/>.</summary>
    public static string Made(IEnumerable<(string Kind, string Element)> elements, string newline) =>
        string.Join(newline, [.. Written.Split('\n'), .. elements.OrderBy(e => e.Kind switch { "metadata" => 0, "assembly" => 1, _ => 2 }).SelectMany(e => $"  {e.Element}".Split('\n')),
            "</root>", string.Empty]);

    /// <summary>What Windows Forms' resource writer (dotnet/winforms' ResXResourceWriter, MIT) writes before a .resx's elements.</summary>
    private const string Written = """
        <?xml version="1.0" encoding="utf-8"?>
        <root>
          <xsd:schema id="root" xmlns="" xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:msdata="urn:schemas-microsoft-com:xml-msdata">
            <xsd:import namespace="http://www.w3.org/XML/1998/namespace" />
            <xsd:element name="root" msdata:IsDataSet="true">
              <xsd:complexType>
                <xsd:choice maxOccurs="unbounded">
                  <xsd:element name="metadata">
                    <xsd:complexType>
                      <xsd:sequence>
                        <xsd:element name="value" type="xsd:string" minOccurs="0" />
                      </xsd:sequence>
                      <xsd:attribute name="name" use="required" type="xsd:string" />
                      <xsd:attribute name="type" type="xsd:string" />
                      <xsd:attribute name="mimetype" type="xsd:string" />
                      <xsd:attribute ref="xml:space" />
                    </xsd:complexType>
                  </xsd:element>
                  <xsd:element name="assembly">
                    <xsd:complexType>
                      <xsd:attribute name="alias" type="xsd:string" />
                      <xsd:attribute name="name" type="xsd:string" />
                    </xsd:complexType>
                  </xsd:element>
                  <xsd:element name="data">
                    <xsd:complexType>
                      <xsd:sequence>
                        <xsd:element name="value" type="xsd:string" minOccurs="0" msdata:Ordinal="1" />
                        <xsd:element name="comment" type="xsd:string" minOccurs="0" msdata:Ordinal="2" />
                      </xsd:sequence>
                      <xsd:attribute name="name" type="xsd:string" use="required" msdata:Ordinal="1" />
                      <xsd:attribute name="type" type="xsd:string" msdata:Ordinal="3" />
                      <xsd:attribute name="mimetype" type="xsd:string" msdata:Ordinal="4" />
                      <xsd:attribute ref="xml:space" />
                    </xsd:complexType>
                  </xsd:element>
                  <xsd:element name="resheader">
                    <xsd:complexType>
                      <xsd:sequence>
                        <xsd:element name="value" type="xsd:string" minOccurs="0" msdata:Ordinal="1" />
                      </xsd:sequence>
                      <xsd:attribute name="name" type="xsd:string" use="required" />
                    </xsd:complexType>
                  </xsd:element>
                </xsd:choice>
              </xsd:complexType>
            </xsd:element>
          </xsd:schema>
          <resheader name="resmimetype">
            <value>text/microsoft-resx</value>
          </resheader>
          <resheader name="version">
            <value>2.0</value>
          </resheader>
          <resheader name="reader">
            <value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
          </resheader>
          <resheader name="writer">
            <value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
          </resheader>
        """;

    /// <summary>A .resx's text with an element a designer wrote (<paramref name="kind"/> <c>data</c>, <c>metadata</c> or
    /// <c>assembly</c>, named by its name or an assembly's alias) given as <paramref name="element"/>: in place of the one there,
    /// else after the last of its kind, else where the designer's resource writer puts that kind (metadata first, an assembly
    /// before the data that names it, data last); its lines broken as the file breaks them; every other character kept. Null
    /// where the text has no <c>&lt;root&gt;</c>.</summary>
    public static string? WithElement(string text, string kind, string name, string element)
    {
        if (XmlTree.Parse(text).Root is not { Name: "root" } root || !root.IsStartTagClosed || root.EndTagStart is not { } rootEnd)
        {
            return null;
        }
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string written = element.ReplaceLineEndings(newline);
        if (ElementNamed(root, kind, name) is { } held)
        {
            string replaced = text[..held.Start] + written + text[held.End..];
            // What a person noted on the value stays with it.
            return held.Children.FirstOrDefault(c => c.Name == "comment") is { } note && XmlTree.Parse(replaced).Root is { } now && ElementNamed(now, kind, name) is { } put && !put.Children.Any(c => c.Name == "comment")
                ? Inside(replaced, put, text[note.Start..note.End]) : replaced;
        }
        if (root.Children.LastOrDefault(c => c.Name == kind) is { } last)
        {
            return text[..last.End] + newline + IndentOf(text, last.Start, "  ") + written + text[last.End..];
        }
        string[] after = kind switch { "metadata" => ["assembly", "data"], "assembly" => ["data"], _ => [] };
        if (root.Children.FirstOrDefault(c => after.Contains(c.Name)) is { } next)
        {
            return text[..next.Start] + written + newline + IndentOf(text, next.Start, "  ") + text[next.Start..];
        }
        int lineStart = TextNavigation.LineStart(text, rootEnd);
        return text.AsSpan(lineStart, rootEnd - lineStart).IsWhiteSpace()
            ? text[..lineStart] + "  " + written + newline + text[lineStart..]
            : text[..rootEnd] + newline + "  " + written + newline + text[rootEnd..];
    }

    /// <summary>What has a form's .resx keep what it has of components under their new names, every other character kept: what its designer
    /// says of each there and, where it keeps their <paramref name="values"/>, those, with the name and the holder their structure
    /// says. What is kept under a new name already, of a component long gone, gives way where both are.</summary>
    public static IReadOnlyList<TextEdit> Rekeyed(string text, IReadOnlyList<(string Old, string Name)> renames, bool values)
    {
        const string Structure = ">>";
        List<TextEdit> edits = [];
        HashSet<(string Kind, string Name)> taken = [];
        List<(XmlElement Element, string Name)> others = [];
        foreach (XmlElement element in XmlTree.Parse(text).Root is { Name: "root" } root ? root.Children.Where(c => c.Name == "metadata" || (values && c.Name == "data")) : [])
        {
            if (element.Attribute("name") is not { HasValue: true, Value: { } key } named)
            {
                continue;
            }
            int from = key.StartsWith(Structure, StringComparison.Ordinal) ? Structure.Length : 0, dot = key.IndexOf('.', from);
            string? name = dot > from ? Given(key[from..dot]) : null;
            if (from > 0 && ((name is not null && key[dot..] == ".Name") || key.EndsWith(".Parent", StringComparison.Ordinal))
                && element.Children.FirstOrDefault(c => c.Name == "value") is { IsSelfClosing: false } value && Given(text[value.Content.Start..value.Content.End]) is { } said)
            {
                edits.Add(new TextEdit(value.Content.Start, value.Content.Length, said));
            }
            if (name is not null)
            {
                // The name alone, as what stands before it may be written in more ways than one; all of it where the name itself is.
                int at = text.IndexOf(key[from..(dot + 1)], named.ValueStart, named.ValueEnd - named.ValueStart, StringComparison.Ordinal);
                edits.Add(at >= 0 ? new TextEdit(at, dot - from, name) : new TextEdit(named.ValueStart, named.ValueEnd - named.ValueStart, XmlEntities.Encode(key[..from] + name + key[dot..], named.Quote)));
                taken.Add((element.Name, key[..from] + name + key[dot..]));
            }
            else
            {
                others.Add((element, key));
            }
        }
        foreach ((int start, int end) in others.Where(o => taken.Contains((o.Element.Name, o.Name))).Select(o => Cut(text, o.Element.Start, o.Element.End)))
        {
            edits.RemoveAll(e => e.Start >= start && e.End <= end);
            edits.Add(new TextEdit(start, end - start, string.Empty));
        }
        return [.. edits.OrderBy(e => e.Start)];

        string? Given(string component) => renames.Where(r => r.Old == component).Select(r => r.Name).FirstOrDefault();
    }

    /// <summary>A .resx's text without an element a designer wrote, by its kind and name, taken away with its line where it has
    /// the line to itself; the text as it is where it has none.</summary>
    public static string WithoutElement(string text, string kind, string name)
    {
        if (XmlTree.Parse(text).Root is not { Name: "root" } root || ElementNamed(root, kind, name) is not { } held)
        {
            return text;
        }
        (int start, int end) = Cut(text, held.Start, held.End);
        return text[..start] + text[end..];
    }

    /// <summary>A .resx's text with the elements a designer wrote put in (<see cref="WithElement"/>) or taken out, the assemblies
    /// no element names then taken out too; where there is no text, one made whole of those it puts in (<see cref="Made"/>),
    /// its lines broken with <paramref name="newline"/>.</summary>
    public static string WithElements(string? text, IReadOnlyList<DesignResourceChange> elements, string newline)
    {
        if (text is null)
        {
            return Made([.. elements.Where(e => e.Xml is not null).Select(e => (e.Kind, e.Xml!))], newline);
        }
        foreach (DesignResourceChange element in elements)
        {
            text = element.Xml is { } xml ? WithElement(text, element.Kind, element.Name, xml) ?? text : WithoutElement(text, element.Kind, element.Name);
        }
        return elements.Any(e => e.Xml is null) ? WithoutUnnamedAssemblies(text) : text;
    }

    /// <summary>A .resx's text without the assemblies no element's type names by their aliases (<c>System.Drawing.Bitmap,
    /// System.Drawing</c>), as Windows Forms' resource writer writes an alias only for what it writes by it; every other
    /// character kept.</summary>
    public static string WithoutUnnamedAssemblies(string text)
    {
        if (XmlTree.Parse(text).Root is not { Name: "root" } root)
        {
            return text;
        }
        HashSet<string> named = [.. root.Children.Select(c => c.Attribute("type")?.Value?.Split(',')).OfType<string[]>().Where(parts => parts.Length == 2).Select(parts => parts[1].Trim())];
        foreach (string alias in root.Children.Where(c => c.Name == "assembly").Select(c => c.Attribute("alias")?.Value).OfType<string>().Where(a => !named.Contains(a)).ToList())
        {
            text = WithoutElement(text, "assembly", alias);
        }
        return text;
    }

    /// <summary>What an element's removal cuts: its whole lines where it stands alone on them, else the element.</summary>
    private static (int Start, int End) Cut(string text, int start, int end)
    {
        int lineStart = TextNavigation.LineStart(text, start);
        int lineEnd = TextNavigation.NextLineStart(text, end);
        bool alone = text.AsSpan(lineStart, start - lineStart).IsWhiteSpace() && text.AsSpan(end, lineEnd - end).IsWhiteSpace();
        return alone ? (lineStart, lineEnd) : (start, end);
    }

    /// <summary>The root's element of a kind by its name, an assembly's by its alias.</summary>
    private static XmlElement? ElementNamed(XmlElement root, string kind, string name) =>
        root.Children.FirstOrDefault(c => c.Name == kind && c.Attribute(kind == "assembly" ? "alias" : "name")?.Value == name);

    /// <summary>The <c>&lt;data&gt;</c> of a string entry <see cref="Parse"/> read from this text, by where it starts and its name.</summary>
    private static XmlElement? DataOf(string text, ResourceEntry entry) =>
        XmlTree.Parse(text).Root is { Name: "root" } root
            ? root.Children.FirstOrDefault(c => c.Start == entry.Start && c.Name == "data" && c.Attribute("name")?.Value == entry.Name)
            : null;

    /// <summary>An element's text with a child written last inside it, on a line of its own indented as its last child's line
    /// is (or one step past its own), a self-closing element opened to hold it.</summary>
    private static string Inside(string text, XmlElement element, string child)
    {
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string own = IndentOf(text, element.Start, "  ");
        string inner = element.Children.LastOrDefault() is { } last ? IndentOf(text, last.Start, own + "  ") : own + "  ";
        if (element.IsSelfClosing)
        {
            int close = element.End - 2;
            return text[..close].TrimEnd() + ">" + newline + inner + child + newline + own + "</" + element.Name + ">" + text[element.End..];
        }
        int at = element.Children.LastOrDefault()?.End ?? element.StartTagEnd;
        return text[..at] + newline + inner + child + text[at..];
    }

    /// <summary>The spaces and tabs an element's line starts with up to it, else the indentation given.</summary>
    private static string IndentOf(string text, int start, string otherwise)
    {
        int lineStart = TextNavigation.LineStart(text, start);
        return start == lineStart ? string.Empty : TextNavigation.IndentEnd(text, lineStart) >= start ? text[lineStart..start] : otherwise;
    }

    private static IEnumerable<string> FilesIn(string folder, string pattern)
    {
        try
        {
            return Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, pattern).Order(StringComparer.Ordinal)] : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>A folder's folders the project's wildcards enter (<see cref="ProjectFolders.Enters"/>), but for xlf, where a
    /// .resx's translations lie.</summary>
    private static IEnumerable<string> FoldersIn(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.EnumerateDirectories(folder).Where(d => Path.GetFileName(d) != "xlf" && ProjectFolders.Enters(d))]
                : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
