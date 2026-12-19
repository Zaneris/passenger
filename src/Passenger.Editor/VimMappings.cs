using Passenger.Core;


namespace Passenger.Editor;

/// <summary>The modes a mapping takes keys in: normal mode, visual mode, an operator waiting for its motion, insert mode.</summary>
[Flags]
public enum VimMapModes
{
    None = 0,
    Normal = 1,
    Visual = 2,
    Operator = 4,
    Insert = 8,
}

/// <summary>One mapping: the keys typed in its modes, the keys pressed in their place, and whether those are mapped again.</summary>
public sealed record VimMapping(VimMapModes Modes, IReadOnlyList<string> Keys, IReadOnlyList<string> To, bool Remaps);

/// <summary>Vim mode's mappings file read: its map, noremap and unmap lines by mode (n, v, x, o, i, and map and map! for
/// several), the leader let mapleader sets for &lt;leader&gt;, and its set lines for the options; each line it cannot
/// read passed over and kept with why, comments (") and blank lines passed over too, as are syntax on and filetype on,
/// which Passenger always does. Keys are written in Vim's notation:
/// &lt;CR&gt;, &lt;Esc&gt;, &lt;Space&gt;, &lt;C-x&gt;, &lt;lt&gt;, &lt;Bar&gt;, &lt;Nop&gt; and the rest.</summary>
public sealed class VimMappings
{
    public static readonly VimMappings None = new([], [], []);

    private readonly IReadOnlyList<VimMapping> mappings;

    private VimMappings(IReadOnlyList<VimMapping> mappings, IReadOnlyList<string> settings, IReadOnlyList<(int Line, Words Why)> problems)
    {
        this.mappings = mappings;
        Settings = settings;
        Problems = problems;
    }

    public IReadOnlyList<VimMapping> All => mappings;

    /// <summary>What each set line names, for :set to do in turn.</summary>
    public IReadOnlyList<string> Settings { get; }

    /// <summary>The lines passed over, from 1, and why.</summary>
    public IReadOnlyList<(int Line, Words Why)> Problems { get; }

    /// <summary>Whether any mapping takes keys in <paramref name="mode"/>.</summary>
    public bool Maps(VimMapModes mode) => mappings.Any(m => (m.Modes & mode) != 0);

    /// <summary>The mapping whose keys are exactly <paramref name="keys"/> in the mode, and whether a longer one begins
    /// with them, so more keys may yet make it.</summary>
    public (VimMapping? Exact, bool Longer) Find(VimMapModes mode, IReadOnlyList<string> keys)
    {
        VimMapping? exact = null;
        bool longer = false;
        foreach (VimMapping mapping in mappings)
        {
            if ((mapping.Modes & mode) == 0 || mapping.Keys.Count < keys.Count || !StartsWith(mapping.Keys, keys))
            {
                continue;
            }
            if (mapping.Keys.Count == keys.Count)
            {
                exact = mapping;
            }
            else
            {
                longer = true;
            }
        }
        return (exact, longer);
    }

    private static bool StartsWith(IReadOnlyList<string> keys, IReadOnlyList<string> start)
    {
        for (int i = 0; i < start.Count; i++)
        {
            if (keys[i] != start[i])
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>A mappings file's text read.</summary>
    public static VimMappings Read(string text)
    {
        List<VimMapping> mappings = [];
        List<string> settings = [];
        List<(int, Words)> problems = [];
        string leader = "\\";
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            while (line.StartsWith(':'))
            {
                line = line[1..].TrimStart();
            }
            if (line.Length == 0 || line.StartsWith('"'))
            {
                continue;
            }
            int nameEnd = 0;
            while (nameEnd < line.Length && (char.IsAsciiLetter(line[nameEnd]) || line[nameEnd] == '!'))
            {
                nameEnd++;
            }
            string name = line[..nameEnd];
            string rest = line[nameEnd..].Trim();
            Words? why = name switch
            {
                "set" or "se" => Setting(rest, settings),
                "syntax" or "sy" or "filetype" or "filet" when AlwaysDone(rest) => null,
                "let" => Leader(rest, ref leader),
                _ when MapCommand(name) is { } map => Map(map.Modes, map.Remaps, map.Removes, rest, leader, mappings),
                _ => VimWords.MappingCommandUnread(name.Length > 0 ? name : line),
            };
            if (why is not null)
            {
                problems.Add((i + 1, why));
            }
        }
        return new VimMappings(mappings, settings, problems);
    }

    /// <summary>Whether a syntax or filetype line asks only for what Passenger always does: a file's colours, its language,
    /// and that language's plugins and indent.</summary>
    private static bool AlwaysDone(string rest) =>
        rest.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [.. string[] words, "on" or "enable"] && words.All(w => w is "plugin" or "indent");

    private static Words? Setting(string rest, List<string> settings)
    {
        if (rest.Length == 0)
        {
            return VimWords.SetNamesOptions;
        }
        settings.Add(rest);
        return null;
    }

    private static Words? Leader(string rest, ref string leader)
    {
        int equals = rest.IndexOf('=', StringComparison.Ordinal);
        string name = equals < 0 ? rest : rest[..equals].Trim();
        if (name is not ("mapleader" or "g:mapleader") || equals < 0)
        {
            return VimWords.LetOnlyLeader(name);
        }
        string value = rest[(equals + 1)..].Trim();
        if (value.Length >= 2 && value[0] is '"' or '\'' && value[^1] == value[0])
        {
            value = value[1..^1];
        }
        value = value.Replace("\\<", "<", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);
        List<string> keys = VimKeys.Written(value, leader);
        if (keys.Count != 1)
        {
            return VimWords.LeaderOneKey(value);
        }
        leader = keys[0];
        return null;
    }

    private const VimMapModes NormalVisualOperator = VimMapModes.Normal | VimMapModes.Visual | VimMapModes.Operator;

    /// <summary>Each map command by its names: the modes it maps in, whether what it maps to is mapped again, and whether
    /// it takes a mapping away.</summary>
    private static readonly Dictionary<string, (VimMapModes Modes, bool Remaps, bool Removes)> MapCommands = new(StringComparer.Ordinal)
    {
        ["map"] = (NormalVisualOperator, true, false),
        ["nmap"] = (VimMapModes.Normal, true, false),
        ["nm"] = (VimMapModes.Normal, true, false),
        ["vmap"] = (VimMapModes.Visual, true, false),
        ["xmap"] = (VimMapModes.Visual, true, false),
        ["omap"] = (VimMapModes.Operator, true, false),
        ["imap"] = (VimMapModes.Insert, true, false),
        ["map!"] = (VimMapModes.Insert, true, false),
        ["noremap"] = (NormalVisualOperator, false, false),
        ["no"] = (NormalVisualOperator, false, false),
        ["nnoremap"] = (VimMapModes.Normal, false, false),
        ["nn"] = (VimMapModes.Normal, false, false),
        ["vnoremap"] = (VimMapModes.Visual, false, false),
        ["vn"] = (VimMapModes.Visual, false, false),
        ["xnoremap"] = (VimMapModes.Visual, false, false),
        ["xn"] = (VimMapModes.Visual, false, false),
        ["onoremap"] = (VimMapModes.Operator, false, false),
        ["ono"] = (VimMapModes.Operator, false, false),
        ["inoremap"] = (VimMapModes.Insert, false, false),
        ["ino"] = (VimMapModes.Insert, false, false),
        ["noremap!"] = (VimMapModes.Insert, false, false),
        ["unmap"] = (NormalVisualOperator, false, true),
        ["nunmap"] = (VimMapModes.Normal, false, true),
        ["vunmap"] = (VimMapModes.Visual, false, true),
        ["xunmap"] = (VimMapModes.Visual, false, true),
        ["ounmap"] = (VimMapModes.Operator, false, true),
        ["iunmap"] = (VimMapModes.Insert, false, true),
        ["unmap!"] = (VimMapModes.Insert, false, true),
    };

    private static (VimMapModes Modes, bool Remaps, bool Removes)? MapCommand(string name) =>
        MapCommands.TryGetValue(name, out (VimMapModes, bool, bool) command) ? command : null;

    private static Words? Map(VimMapModes modes, bool remaps, bool removes, string rest, string leader, List<VimMapping> mappings)
    {
        // <silent>, <nowait> and the like change nothing Vim mode does.
        while (rest.StartsWith('<') && rest.IndexOf('>', StringComparison.Ordinal) is int close and > 0
            && rest[1..close].ToLowerInvariant() is "silent" or "nowait" or "unique" or "special" or "script" or "buffer" or "expr")
        {
            if (rest[1..close].Equals("expr", StringComparison.OrdinalIgnoreCase))
            {
                return VimWords.ExprNotDone;
            }
            rest = rest[(close + 1)..].TrimStart();
        }
        int split = 0;
        while (split < rest.Length && rest[split] is not (' ' or '\t'))
        {
            split++;
        }
        List<string> keys = VimKeys.Written(rest[..split], leader);
        if (keys.Count == 0)
        {
            return VimWords.MappingNamesKeys;
        }
        if (removes)
        {
            int removed = mappings.RemoveAll(m => m.Keys.SequenceEqual(keys) && (m.Modes & modes) != 0);
            return removed > 0 ? null : VimWords.NotMappedThere(rest[..split]);
        }
        string to = rest[split..].Trim();
        if (to.Length == 0)
        {
            return VimWords.MappedToNothing(rest[..split]);
        }
        if (rest.Contains("<Plug>", StringComparison.OrdinalIgnoreCase) || rest.Contains("<SID>", StringComparison.OrdinalIgnoreCase))
        {
            return VimWords.NoPluginFunctions;
        }
        mappings.RemoveAll(m => m.Keys.SequenceEqual(keys) && m.Modes == modes);
        mappings.Add(new VimMapping(modes, keys, to.Equals("<Nop>", StringComparison.OrdinalIgnoreCase) ? [] : VimKeys.Written(to, leader), remaps));
        return null;
    }
}
