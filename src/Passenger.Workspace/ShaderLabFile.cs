using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>What a ShaderLab reading finds wrong at a stretch of the file, in words.</summary>
public sealed record ShaderLabProblem(int Start, int End, Words Said);

/// <summary>An HLSL, CG or GLSL program in a ShaderLab file: its first word, where that starts, where its last word ends
/// (the file's end for one never ended), and whether it was ended.</summary>
public sealed record ShaderLabProgram(string Begun, int Start, int End, bool Ended);

/// <summary>A property a Properties block declares: its name, its type as written, and where it starts and ends.</summary>
public sealed record ShaderLabProperty(string Name, string Type, int Start, int End);

/// <summary>A block of a ShaderLab file the outline shows (a Shader, its Properties, a Category, a SubShader, a Pass): its
/// command as written, its name (a Shader's, a Pass's Name), where its word starts and its brace ends, what it holds, and
/// the tags written in it.</summary>
public sealed class ShaderLabBlock(string kind, int start)
{
    public string Kind { get; } = kind;

    public string? Title { get; internal set; }

    public int Start { get; } = start;

    public int End { get; internal set; } = start;

    public List<ShaderLabBlock> Blocks { get; } = [];

    public List<ShaderLabProperty> Properties { get; } = [];

    public List<(string Key, string Value)> Tags { get; } = [];
}

/// <summary>What completion offers at a place of a ShaderLab file: nothing, the commands of a place, a command's values, a
/// property's type, a tag's key, or a tag's value.</summary>
public enum ShaderLabSpotKind
{
    None,
    Command,
    Value,
    PropertyType,
    TagKey,
    TagValue,
}

/// <summary>A place's spot: what it offers, the block it is in, the command or tag whose value it is, and where the word
/// written there starts.</summary>
public readonly record struct ShaderLabSpot(ShaderLabSpotKind Kind, ShaderLabPlace Place, ShaderLabCommand? Command, string? Tag, int Start);

/// <summary>A ShaderLab file (a Unity <c>.shader</c>) read as Unity's ShaderLab reference writes it: its blocks and commands in
/// their places, the properties and tags it declares, and its programs, passed over to their last word. What it finds
/// wrong is said in words (<see cref="Problems"/>): a command ShaderLab has none of, one out of its place, a value a
/// command does not take, a property or tag written wrongly, a block never closed. Read off the window's thread.</summary>
public sealed partial class ShaderLabFile
{
    private readonly string text;
    private readonly List<int> lineStarts = [0];
    private readonly List<Token> tokens = [];
    private readonly List<ShaderLabProblem> problems = [];
    private readonly List<ShaderLabProgram> programs = [];
    private readonly List<(int Start, int End)> comments = [];
    private readonly List<(ShaderLabPlace Place, int Open, int Close)> bodies = [];
    private readonly List<Run> runs = [];
    private readonly List<(int Start, int End, bool Closed, string? Key)> strings = [];
    private int at;
    private bool unclosedTold;

    private ShaderLabFile(string text)
    {
        this.text = text;
        Root = new ShaderLabBlock(string.Empty, 0) { End = text.Length };
    }

    /// <summary>The file's blocks, its Shader under this root.</summary>
    public ShaderLabBlock Root { get; }

    public IReadOnlyList<ShaderLabProblem> Problems => problems;

    public IReadOnlyList<ShaderLabProgram> Programs => programs;

    public static ShaderLabFile Read(string text)
    {
        ShaderLabFile file = new(text);
        file.Tokenize();
        file.ReadTop();
        file.problems.Sort((a, b) => a.Start.CompareTo(b.Start));
        return file;
    }

    /// <summary>What completion offers at an offset (<see cref="ShaderLabSpotKind"/>).</summary>
    public ShaderLabSpot SpotAt(int offset)
    {
        if (comments.Any(c => c.Start < offset && offset <= c.End) || programs.Any(p => p.Start < offset && offset < p.End))
        {
            return default;
        }
        if (strings.FirstOrDefault(s => s.Start < offset && (offset < s.End || !s.Closed && offset <= s.End)) is { End: > 0 } written)
        {
            int inside = WordStart(offset, written.Start + 1);
            return written.Key switch
            {
                null => default,
                "" => new ShaderLabSpot(ShaderLabSpotKind.TagKey, ShaderLabPlace.Tags, null, null, inside),
                string key => new ShaderLabSpot(ShaderLabSpotKind.TagValue, ShaderLabPlace.Tags, null, key, inside),
            };
        }
        ShaderLabPlace place = bodies.Where(b => b.Open <= offset && offset <= b.Close).Select(b => b.Place).LastOrDefault(ShaderLabPlace.Top);
        int start = WordStart(offset, 0);
        if (place == ShaderLabPlace.Properties)
        {
            return TypeWritten(start) ? new ShaderLabSpot(ShaderLabSpotKind.PropertyType, place, null, null, start) : default;
        }
        if (place is ShaderLabPlace.Tags or ShaderLabPlace.Unread)
        {
            return default;
        }
        int line = LineOf(start);
        for (int i = runs.Count - 1; i >= 0; i--)
        {
            Run run = runs[i];
            if (run.WordEnd > start || LineOf(run.WordEnd) != line || run.ArgumentsEnd < start && !text.AsSpan(run.ArgumentsEnd, start - run.ArgumentsEnd).IsWhiteSpace())
            {
                continue;
            }
            int before = run.Values.Count(v => v < start);
            bool full = run.Command.Shape == ShaderLabShape.Values && before >= run.Command.Count;
            if (!full && run.Command.Shape is ShaderLabShape.Values or ShaderLabShape.Fitting && run.Command.Values.Count > 0)
            {
                return new ShaderLabSpot(ShaderLabSpotKind.Value, place, run.Command, null, start);
            }
            if (!full)
            {
                return default;
            }
            break;
        }
        return new ShaderLabSpot(ShaderLabSpotKind.Command, place, null, null, start);
    }

    /// <summary>Whether the property being written on a line stands at its type, after its shown name's comma: its attributes,
    /// name, parenthesis, quoted name and comma before <paramref name="start"/>, and nothing else.</summary>
    private bool TypeWritten(int start)
    {
        ReadOnlySpan<char> before = text.AsSpan(lineStarts[LineOf(start)], start - lineStarts[LineOf(start)]).TrimEnd();
        if (!before.EndsWith(","))
        {
            return false;
        }
        before = before[..^1].TrimEnd();
        if (!before.EndsWith("\"") || before[..^1].LastIndexOf('"') is not (int quote and >= 0))
        {
            return false;
        }
        before = before[..quote].TrimEnd();
        if (!before.EndsWith("("))
        {
            return false;
        }
        before = before[..^1].TrimEnd();
        int name = before.Length;
        while (name > 0 && IsWordChar(before[name - 1]))
        {
            name--;
        }
        if (name == before.Length)
        {
            return false;
        }
        before = before[..name].Trim();
        while (before.Length > 0 && before[0] == '[' && before.IndexOf(']') is int close and > 0)
        {
            before = before[(close + 1)..].TrimStart();
        }
        return before.IsEmpty;
    }

    private int WordStart(int offset, int least)
    {
        int start = offset;
        while (start > least && IsWordChar(text[start - 1]))
        {
            start--;
        }
        return start;
    }

    private int LineOf(int offset) => Sorted.FirstAfter(lineStarts, s => s, offset) - 1;

    /// <summary>Whether a character is one of a ShaderLab word's: an ASCII letter, digit or underscore.</summary>
    public static bool IsWordChar(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    /// <summary>A command read: what it is, where its word ends, where what it read after it ends, and where each value starts.</summary>
    private sealed record Run(ShaderLabCommand Command, int WordEnd)
    {
        public int ArgumentsEnd { get; set; }

        public List<int> Values { get; } = [];
    }
}
