namespace Passenger.App.Database;

/// <summary>MongoDB's shell as its words are read without its driver: where its strings and comments stand, and its
/// statements.</summary>
internal static partial class DocumentShell
{
    /// <summary>The calls on a collection that only read.</summary>
    private static readonly HashSet<string> Reading = new(StringComparer.Ordinal)
    {
        "find", "findOne", "aggregate", "countDocuments", "estimatedDocumentCount", "count", "distinct", "getIndexes", "stats", "explain",
        "getCollectionNames", "getName", "listCollections",
    };

    /// <summary>The calls that change a collection's or database's shape rather than its documents.</summary>
    private static readonly HashSet<string> Shaping = new(StringComparer.Ordinal)
    {
        "createIndex", "createIndexes", "dropIndex", "dropIndexes", "drop", "renameCollection", "createCollection", "createView", "dropDatabase",
    };

    /// <summary>The commands db.runCommand runs that only read.</summary>
    private static readonly HashSet<string> ReadingCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "ping", "buildInfo", "serverStatus", "dbStats", "collStats", "listCollections", "listIndexes", "count", "find", "distinct", "hello", "isMaster",
        "connectionStatus", "hostInfo", "listDatabases",
    };

    /// <summary>Where a string or comment starting at <paramref name="at"/> ends, or null where none starts there.</summary>
    public static int? Skipped(string text, int at)
    {
        char c = text[at];
        char next = at + 1 < text.Length ? text[at + 1] : '\0';
        if (c == '/' && next == '/')
        {
            int end = text.IndexOf('\n', at);
            return end < 0 ? text.Length : end;
        }
        if (c == '/' && next == '*')
        {
            int end = text.IndexOf("*/", at + 2, StringComparison.Ordinal);
            return end < 0 ? text.Length : end + 2;
        }
        if (c is '"' or '\'' or '`')
        {
            for (int i = at + 1; i < text.Length; i++)
            {
                if (text[i] == '\\')
                {
                    i++;
                }
                else if (text[i] == c)
                {
                    return i + 1;
                }
            }
            return text.Length;
        }
        return null;
    }

    /// <summary>Each statement of a console, from its first word to its semicolon, or to the end of its line where its brackets
    /// are closed and the next line does not go on with a chained call.</summary>
    public static List<(int Start, int End)> Statements(string text)
    {
        List<(int Start, int End)> statements = [];
        int start = -1;
        int last = -1;
        int depth = 0;
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            if (Skipped(text, i) is { } past)
            {
                bool comment = c == '/';
                if (!comment)
                {
                    start = start < 0 ? i : start;
                    last = past;
                }
                i = past;
                continue;
            }
            if (c == ';' && depth == 0)
            {
                Close();
                i++;
                continue;
            }
            if (c == '\n' && depth == 0 && start >= 0 && !GoesOn(text, i + 1))
            {
                Close();
                i++;
                continue;
            }
            if (!char.IsWhiteSpace(c))
            {
                start = start < 0 ? i : start;
                last = i + 1;
                depth += c is '(' or '[' or '{' ? 1 : c is ')' or ']' or '}' ? -1 : 0;
                depth = Math.Max(0, depth);
            }
            i++;
        }
        Close();
        return statements;

        void Close()
        {
            if (start >= 0 && last > start)
            {
                statements.Add((start, last));
            }
            start = -1;
            last = -1;
            depth = 0;
        }
    }

    /// <summary>Whether the text after a line break goes on with the statement before: its first word a chained call (.sort).</summary>
    private static bool GoesOn(string text, int from)
    {
        for (int i = from; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                continue;
            }
            if (Skipped(text, i) is { } past && text[i] == '/')
            {
                i = past - 1;
                continue;
            }
            return text[i] == '.';
        }
        return false;
    }
}
