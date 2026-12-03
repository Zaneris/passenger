using System.Collections.Concurrent;
using System.Globalization;
using Passenger.Core;

namespace Passenger.Text;

/// <summary>What the .editorconfig files over a file say of it (editorconfig.org): each from the file's folder up to the
/// first marked <c>root = true</c>, in the person's folders (<see cref="FoldersUp"/>), the farthest read first, so the
/// nearest file's sections, and a file's later ones, win where they match the file; <c>unset</c> takes a property back.
/// Read afresh each time, so a change on disk is seen. A section whose glob cannot be used (<see cref="Refused"/>) matches
/// no file, the log naming it once.</summary>
public sealed class EditorConfig
{
    public const string FileName = ".editorconfig";

    /// <summary>Nothing said: no .editorconfig over the file, none looked for.</summary>
    public static readonly EditorConfig None = new([], []);

    /// <summary>Each section's glob compiled, by its text as written.</summary>
    private static readonly ConcurrentDictionary<string, PathGlob> Globs = new(StringComparer.Ordinal);

    /// <summary>The sections matching no file the log has named, by their .editorconfig and glob.</summary>
    private static readonly ConcurrentDictionary<(string File, string Glob), bool> Told = new();

    private readonly Dictionary<string, (string Value, string From)> properties;

    private EditorConfig(Dictionary<string, (string Value, string From)> properties, IReadOnlyList<Place> places)
    {
        this.properties = properties;
        Places = places;
    }

    /// <summary>The properties the .editorconfig files give a file at a (canonical) path.</summary>
    public static EditorConfig For(string path)
    {
        List<(string Folder, ConfigText Config)> chain = [];
        List<Place> places = [];
        foreach (string folder in Path.GetDirectoryName(path) is { } start ? FoldersUp.From(start) : [])
        {
            string? found = FoldersUp.Found(folder, FileName);
            // Stamped before it is read, so a write between is found moved.
            places.Add(new Place(Path.Combine(folder, FileName), found is null ? null : FileStamp.Of(found)));
            if (found is not null && Read(found) is { } config)
            {
                chain.Add((folder, config));
                if (config.Root)
                {
                    break;
                }
            }
        }
        Dictionary<string, (string Value, string From)> properties = new(StringComparer.Ordinal);
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            (string folder, ConfigText config) = chain[i];
            string file = Path.Combine(folder, FileName);
            string relative = "/" + PathNames.Relative(path, folder);
            foreach (ConfigSection section in config.Sections)
            {
                PathGlob glob = Compiled(section.Glob);
                if (glob.Refused is { } why && Told.TryAdd((file, section.Glob), true))
                {
                    PassengerLog.Write(string.Create(CultureInfo.InvariantCulture, $"No file matches the section [{section.Glob}] on line {section.Line} of {file}: {why}"));
                }
                if (!glob.Matches(relative))
                {
                    continue;
                }
                foreach ((string key, string value, _, _, _) in section.Pairs)
                {
                    if (Word(value) == "unset")
                    {
                        properties.Remove(key);
                    }
                    else
                    {
                        properties[key] = (value, file);
                    }
                }
            }
        }
        return new EditorConfig(properties, places);
    }

    /// <summary>Each place the read looked for an .editorconfig over the file, nearest first, to the one marked
    /// <c>root = true</c> or the walk's end: where one is or would be, and its stamp as read (null: none there to read).</summary>
    public IReadOnlyList<Place> Places { get; }

    /// <summary>Those of <paramref name="read"/> whose places stand otherwise now than as they were read: an .editorconfig
    /// written, made, deleted or put in another's place there. Each place is looked at once, however many read it. Reads
    /// the disk.</summary>
    public static IReadOnlySet<EditorConfig> Moved(IEnumerable<EditorConfig> read) => Moved(read, config => config.Places);

    /// <summary>As <see cref="Moved(IEnumerable{EditorConfig})"/>, of reads that each keep their places
    /// (<paramref name="places"/>): a folder's too (<see cref="EditorConfigFolder.Above"/>).</summary>
    public static IReadOnlySet<T> Moved<T>(IEnumerable<T> read, Func<T, IReadOnlyList<Place>> places)
        where T : class
    {
        Dictionary<string, FileStamp?> now = new(PathNames.Comparer);
        HashSet<T> moved = new(ReferenceEqualityComparer.Instance);
        foreach (T config in read)
        {
            foreach (Place place in places(config))
            {
                if (!now.TryGetValue(place.File, out FileStamp? stamp))
                {
                    stamp = Path.GetDirectoryName(place.File) is { } folder && FoldersUp.Found(folder, FileName) is { } found ? FileStamp.Of(found) : null;
                    now[place.File] = stamp;
                }
                if (stamp != place.Stamp)
                {
                    moved.Add(config);
                    break;
                }
            }
        }
        return moved;
    }

    /// <summary>A place an .editorconfig over a file is looked for: its path, and the stamp of the one there as read, through
    /// its links (null: none there to read).</summary>
    public readonly record struct Place(string File, FileStamp? Stamp);

    /// <summary>A property's value as written, or null when no section gives it.</summary>
    public string? this[string name] => properties.TryGetValue(name, out (string Value, string From) found) ? found.Value : null;

    /// <summary>The indentation <c>indent_style</c>, <c>indent_size</c> and <c>tab_width</c> give, over
    /// <paramref name="fallback"/> for what they leave out (<c>tab_width</c> is <c>indent_size</c>'s unless given, and a
    /// tab's indent a tab wide unless sized); null when none of them is given.</summary>
    public IndentOptions? Indent(IndentOptions fallback)
    {
        bool? tabs = Word(this["indent_style"]) switch
        {
            "tab" => true,
            "space" => false,
            _ => null,
        };
        string? size = Word(this["indent_size"]);
        int? sized = Width(size);
        int? tabWidth = Width(this["tab_width"]);
        if (tabs is null && sized is null && tabWidth is null && size != "tab")
        {
            return null;
        }
        int tab = tabWidth ?? sized ?? fallback.TabWidth;
        bool useTabs = tabs ?? fallback.UseTabs;
        int indent = sized ?? (size == "tab" || tabs == true ? tab : fallback.Size);
        return new IndentOptions(indent, useTabs, tab);
    }

    /// <summary>The .editorconfig that gave the indentation (the nearest of those that did), for saying where it came from.</summary>
    public string? IndentFrom => new[] { "indent_style", "indent_size", "tab_width" }
        .Select(name => properties.TryGetValue(name, out (string Value, string From) found) ? found.From : null)
        .OfType<string>()
        .OrderByDescending(file => file.Length)
        .FirstOrDefault();

    /// <summary>The line separator <c>end_of_line</c> asks for; null for none.</summary>
    public LineSeparator? EndOfLine => Word(this["end_of_line"]) is { } word && EndsOfLine.TryGetValue(word, out LineSeparator separator) ? separator : null;

    /// <summary>The line separators <c>end_of_line</c> names, by its words.</summary>
    private static readonly Dictionary<string, LineSeparator> EndsOfLine = new(StringComparer.Ordinal)
    {
        ["lf"] = LineSeparator.LF,
        ["crlf"] = LineSeparator.CRLF,
        ["cr"] = LineSeparator.CR,
    };

    public bool TrimTrailingWhitespace => Flag(this["trim_trailing_whitespace"]) == true;

    public bool InsertFinalNewline => FinalNewline == true;

    /// <summary>What <c>insert_final_newline</c> asks of a file's end: a line break (true), none (false), or nothing (null).</summary>
    public bool? FinalNewline => Flag(this["insert_final_newline"]);

    /// <summary>The encoding <c>charset</c> asks a file be written in (UTF-16 with its BOM, the only way it is read back as
    /// UTF-16); null for none.</summary>
    public FileEncoding? Charset => Word(this["charset"]) is { } word && Charsets.TryGetValue(word, out FileEncoding? encoding) ? encoding : null;

    /// <summary>The encodings <c>charset</c> names, by its words.</summary>
    private static readonly Dictionary<string, FileEncoding> Charsets = new(StringComparer.Ordinal)
    {
        ["latin1"] = FileEncoding.Latin1,
        ["utf-8"] = FileEncoding.Utf8,
        ["utf-8-bom"] = FileEncoding.Utf8Bom,
        ["utf-16be"] = FileEncoding.Utf16BigEndian,
        ["utf-16le"] = FileEncoding.Utf16,
    };

    /// <summary>The value that takes a key back, whatever the key.</summary>
    public const string Unset = "unset";

    /// <summary>The keys editorconfig.org's format defines and Passenger reads, each with what it does and the values it
    /// takes (none listed for a number's or a name's), as an .editorconfig's completion and hover card say them; <c>root</c>
    /// is the file's own, before its first section.</summary>
    public static readonly IReadOnlyList<StandardKey> Standard =
    [
        new("root", TextWords.EditorConfigRoot, ["true", "false"], Numbered: false),
        new("indent_style", TextWords.EditorConfigIndentStyle, ["tab", "space"], Numbered: false),
        new("indent_size", TextWords.EditorConfigIndentSize, ["tab"], Numbered: true),
        new("tab_width", TextWords.EditorConfigTabWidth, [], Numbered: true),
        new("end_of_line", TextWords.EditorConfigEndOfLine, [.. EndsOfLine.Keys], Numbered: false),
        new("charset", TextWords.EditorConfigCharset, [.. Charsets.Keys], Numbered: false),
        new("trim_trailing_whitespace", TextWords.EditorConfigTrimTrailingWhitespace, ["true", "false"], Numbered: false),
        new("insert_final_newline", TextWords.EditorConfigInsertFinalNewline, ["true", "false"], Numbered: false),
    ];

    /// <summary>What a property says and the .editorconfig it comes from, as the status bar's tips name it
    /// ("end_of_line = lf in /src/.editorconfig"); null when no section gives it.</summary>
    public Words? Said(string name) =>
        properties.TryGetValue(name, out (string Value, string From) found) ? TextWords.EditorConfigSays(name, Word(found.Value) ?? string.Empty, found.From) : null;

    /// <summary>A value's first word, lower case, or null for none: the values read are single words, so what follows one
    /// after a space, '#' or ';' (an inline comment, which older versions of the format allowed) is not part of it.</summary>
    public static string? Word(string? value)
    {
        ReadOnlySpan<char> text = value.AsSpan().TrimStart();
        int end = 0;
        while (end < text.Length && !char.IsWhiteSpace(text[end]) && text[end] is not ('#' or ';'))
        {
            end++;
        }
        return end == 0 ? null : text[..end].ToString().ToLowerInvariant();
    }

    /// <summary>A value's word as true or false, in any letter case, or null for one that is neither.</summary>
    public static bool? Flag(string? value) => Word(value) switch
    {
        "true" => true,
        "false" => false,
        _ => null,
    };

    /// <summary>A value's word as a whole number written in digits alone, or null for one that is not.</summary>
    public static int? Number(string? value) =>
        int.TryParse(Word(value), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : null;

    /// <summary>A width in columns, or null for a value that is not one.</summary>
    private static int? Width(string? value) => Number(value) is int width and >= 1 and <= 32 ? width : null;

    /// <summary>A key editorconfig.org's format defines: its name, what it does, the words it takes, and whether it takes a
    /// number too.</summary>
    public sealed record StandardKey(string Name, Words Said, IReadOnlyList<string> Values, bool Numbered);

    /// <summary>A key a section sets as its text has it: the key in lower case, its value as written, the line it is on (from
    /// 1), and where the key and the value are in the text.</summary>
    public readonly record struct ConfigPair(string Key, string Value, int Line, TextRange KeyAt, TextRange ValueAt);

    /// <summary>A section as its text has it: its glob, the line its header is on (from 1), where the glob is in the text,
    /// and its pairs.</summary>
    public sealed record ConfigSection(string Glob, int Line, TextRange GlobAt, IReadOnlyList<ConfigPair> Pairs);

    /// <summary>An .editorconfig's text as its reader takes it (<see cref="Lines"/>): whether it is marked <c>root = true</c>,
    /// the pairs before its first section, and its sections.</summary>
    public sealed record ConfigText(bool Root, IReadOnlyList<ConfigPair> Preamble, IReadOnlyList<ConfigSection> Sections)
    {
        /// <summary>The section an offset of the text is in, the header's line included; null before the first.</summary>
        public ConfigSection? SectionAt(int offset) => Sections.LastOrDefault(s => s.GlobAt.Start - 1 <= offset);
    }

    /// <summary>A key a section sets: the section's glob as written, the line the key is on (from 1), the key in lower case
    /// and its value as written.</summary>
    public readonly record struct Pair(string Glob, int Line, string Key, string Value);

    /// <summary>What an .editorconfig says: whether it is marked <c>root = true</c>, and each key its sections set, in the
    /// file's order.</summary>
    public sealed record Written(bool Root, IReadOnlyList<Pair> Pairs);

    /// <summary>What the .editorconfig at a path says, read as <see cref="For"/> reads it; null where there is none to read.</summary>
    public static Written? WrittenIn(string file) =>
        Read(file) is { } config
            ? new Written(config.Root, [.. config.Sections.SelectMany(s => s.Pairs.Select(p => new Pair(s.Glob, p.Line, p.Key, p.Value)))])
            : null;

    /// <summary>A section of an .editorconfig's text that matches no file: where its glob is in the text, and why.</summary>
    public readonly record struct RefusedSection(TextRange Glob, string Why);

    /// <summary>The sections of an .editorconfig's text whose glob cannot be used, so they match no file: one whose
    /// brackets hold a range in reverse order (<c>[z-a]</c>), or whose braces nest too deep.</summary>
    public static IReadOnlyList<RefusedSection> Refused(string text) => Refused(Lines(text));

    /// <summary>The sections of an .editorconfig's text, read, whose glob cannot be used (<see cref="Refused(string)"/>).</summary>
    public static IReadOnlyList<RefusedSection> Refused(ConfigText text) =>
        [.. text.Sections.Select(s => (Section: s, Compiled(s.Glob).Refused)).Where(s => s.Refused is not null)
            .Select(s => new RefusedSection(s.Section.GlobAt, s.Refused!))];

    /// <summary>A .editorconfig read, or null when there is none to read.</summary>
    private static ConfigText? Read(string file)
    {
        string text;
        try
        {
            if (!File.Exists(file))
            {
                return null;
            }
            text = File.ReadAllText(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return Lines(text);
    }

    /// <summary>An .editorconfig's text read: comments (<c>#</c> or <c>;</c> starting a line), <c>[glob]</c> section
    /// headers, and <c>key = value</c> pairs, keys in any case; <c>root</c> counts only before the first section, and a
    /// line that is none of these is passed over, as is a pair under a header that is no section's.</summary>
    public static ConfigText Lines(string text)
    {
        bool root = false;
        List<ConfigPair> preamble = [];
        List<ConfigSection> sections = [];
        List<ConfigPair>? current = null;
        bool inSections = false;
        int next = 0;
        for (int number = 1; next <= text.Length; number++)
        {
            int end = text.IndexOf('\n', next);
            end = end < 0 ? text.Length : end;
            string raw = text[next..end];
            int start = next + raw.Length - raw.TrimStart().Length;
            next = end + 1;
            string line = raw.Trim();
            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }
            if (line[0] == '[')
            {
                inSections = true;
                current = null;
                if (line.Length > 2 && line[^1] == ']')
                {
                    current = [];
                    sections.Add(new ConfigSection(line[1..^1], number, new TextRange(start + 1, line.Length - 2), current));
                }
                continue;
            }
            int equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                continue;
            }
            string written = line[..equals].TrimEnd();
            string value = line[(equals + 1)..].Trim();
            int valueStart = start + equals + 1 + (line.Length - equals - 1 - line[(equals + 1)..].TrimStart().Length);
            ConfigPair pair = new(written.ToLowerInvariant(), value, number, new TextRange(start, written.Length), new TextRange(valueStart, value.Length));
            if (current is not null)
            {
                current.Add(pair);
            }
            else if (!inSections)
            {
                preamble.Add(pair);
                if (pair.Key == "root")
                {
                    root = Flag(value) == true;
                }
            }
        }
        return new ConfigText(root, preamble, sections);
    }

    /// <summary>Whether a section's glob matches a file, by its path from the .editorconfig's folder ("/src/A.cs"): a
    /// glob with no '/' matches the name in any folder below, one with a '/' the path from the folder.</summary>
    public static bool Matches(string glob, string relative) => Compiled(glob).Matches(relative);

    /// <summary>A section's glob compiled once, as the pattern its '/' makes it.</summary>
    private static PathGlob Compiled(string glob) =>
        Globs.GetOrAdd(glob, static written => PathGlob.Of(written.Contains('/', StringComparison.Ordinal) ? (written.StartsWith('/') ? written : "/" + written) : "/**/" + written));
}
