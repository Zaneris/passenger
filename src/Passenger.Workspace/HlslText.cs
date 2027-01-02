namespace Passenger.Workspace;

/// <summary>What a stretch of HLSL writes, its comments and strings passed over: each name with where it starts and ends, the
/// files its <c>#include</c>s name, and the first word of each <c>#pragma</c>. Text alone: nothing is expanded or resolved.</summary>
public sealed class HlslText
{
    private readonly List<(int Start, int End)> names = [];
    private readonly List<(string Path, int Start, int End)> includes = [];
    private readonly List<(string Word, int Start, int End)> pragmas = [];

    /// <summary>The names, in order.</summary>
    public IReadOnlyList<(int Start, int End)> Names => names;

    /// <summary>Each include's path as written, and where it stands between its quotes.</summary>
    public IReadOnlyList<(string Path, int Start, int End)> Includes => includes;

    /// <summary>Each pragma's first word (surface, vertex) and where it stands.</summary>
    public IReadOnlyList<(string Word, int Start, int End)> Pragmas => pragmas;

    /// <summary>The HLSL of a text from <paramref name="start"/> to <paramref name="end"/>.</summary>
    public static HlslText Read(string text, int start, int end)
    {
        HlslText read = new();
        int i = start;
        while (i < end)
        {
            char c = text[i];
            if (c == '/' && i + 1 < end && text[i + 1] is '/' or '*')
            {
                int close = text[i + 1] == '/' ? text.IndexOf('\n', i, end - i) : text.IndexOf("*/", i + 2, end - i - 2, StringComparison.Ordinal);
                i = close < 0 ? end : text[i + 1] == '/' ? close + 1 : close + 2;
            }
            else if (c == '"')
            {
                i = Math.Min(StringEnd(text, i, end) + 1, end);
            }
            else if (c == '#')
            {
                i = read.Directive(text, i + 1, end);
            }
            else if (ShaderLabFile.IsWordChar(c))
            {
                int from = i;
                i = WordEnd(text, i, end);
                if (!char.IsAsciiDigit(c))
                {
                    read.names.Add((from, i));
                }
            }
            else
            {
                i++;
            }
        }
        return read;
    }

    /// <summary>A directive read past its word, and past an include's path or a pragma's first word; where to go on from.</summary>
    private int Directive(string text, int at, int end)
    {
        int word = Past(text, at, end);
        int i = WordEnd(text, word, end);
        ReadOnlySpan<char> named = text.AsSpan(word, i - word);
        int next = Past(text, i, end);
        if (named is "include" or "include_with_pragmas" && next < end && text[next] is '"' or '<')
        {
            int close = text[next] == '"' ? StringEnd(text, next, end) : text.IndexOfAny(['>', '\n'], next, end - next) is >= 0 and int found ? found : end;
            includes.Add((text[(next + 1)..close], next + 1, close));
            return Math.Min(close + 1, end);
        }
        if (named is "pragma")
        {
            i = WordEnd(text, next, end);
            pragmas.Add((text[next..i], next, i));
        }
        return i;
    }

    private static int Past(string text, int at, int end)
    {
        while (at < end && text[at] is ' ' or '\t')
        {
            at++;
        }
        return at;
    }

    private static int WordEnd(string text, int at, int end)
    {
        while (at < end && ShaderLabFile.IsWordChar(text[at]))
        {
            at++;
        }
        return at;
    }

    /// <summary>Where the quote closing the string opened at <paramref name="open"/> stands, or its line's end.</summary>
    private static int StringEnd(string text, int open, int end) => text.IndexOfAny(['"', '\n'], open + 1, end - open - 1) is >= 0 and int close ? close : end;
}
