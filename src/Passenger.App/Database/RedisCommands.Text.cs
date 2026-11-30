using System.Globalization;
using System.Text;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Redis's commands as a console writes them, read without its client: a command a line (a line beginning with #
/// a comment), its words split as redis-cli splits them ("double quotes" taking backslash escapes, 'single quotes' none),
/// what each does to its database, which a console's marks and an agent's refusals go by, and each known command's
/// arguments and what it does, which completion offers.</summary>
public static class RedisCommands
{
    /// <summary>A command: its arguments as redis-cli's help writes them, what it does, and what it does to the database.</summary>
    public readonly record struct Command(string Name, [VerbatimWords("a command's arguments as redis-cli's help writes them")] string Arguments, Words Said, SqlEffect Effect);

    /// <summary>The commands completion offers, each with what it does.</summary>
    public static readonly IReadOnlyList<Command> Known =
    [
        new("GET", "key", DatabaseWords.RedisGet, SqlEffect.Reads),
        new("SET", "key value [EX seconds]", DatabaseWords.RedisSet, SqlEffect.ChangesData),
        new("MGET", "key [key ...]", DatabaseWords.RedisMget, SqlEffect.Reads),
        new("INCR", "key", DatabaseWords.RedisIncr, SqlEffect.ChangesData),
        new("DEL", "key [key ...]", DatabaseWords.RedisDel, SqlEffect.ChangesData),
        new("EXISTS", "key [key ...]", DatabaseWords.RedisExists, SqlEffect.Reads),
        new("TYPE", "key", DatabaseWords.RedisType, SqlEffect.Reads),
        new("TTL", "key", DatabaseWords.RedisTtl, SqlEffect.Reads),
        new("EXPIRE", "key seconds", DatabaseWords.RedisExpire, SqlEffect.ChangesData),
        new("PERSIST", "key", DatabaseWords.RedisPersist, SqlEffect.ChangesData),
        new("RENAME", "key newkey", DatabaseWords.RedisRename, SqlEffect.ChangesData),
        new("SCAN", "cursor [MATCH pattern] [COUNT count] [TYPE type]", DatabaseWords.RedisScan, SqlEffect.Reads),
        new("KEYS", "pattern", DatabaseWords.RedisKeys, SqlEffect.Reads),
        new("DBSIZE", string.Empty, DatabaseWords.RedisDbsize, SqlEffect.Reads),
        new("HGET", "key field", DatabaseWords.RedisHget, SqlEffect.Reads),
        new("HGETALL", "key", DatabaseWords.RedisHgetall, SqlEffect.Reads),
        new("HSET", "key field value [field value ...]", DatabaseWords.RedisHset, SqlEffect.ChangesData),
        new("HDEL", "key field [field ...]", DatabaseWords.RedisHdel, SqlEffect.ChangesData),
        new("HKEYS", "key", DatabaseWords.RedisHkeys, SqlEffect.Reads),
        new("HLEN", "key", DatabaseWords.RedisHlen, SqlEffect.Reads),
        new("LRANGE", "key start stop", DatabaseWords.RedisLrange, SqlEffect.Reads),
        new("LPUSH", "key element [element ...]", DatabaseWords.RedisLpush, SqlEffect.ChangesData),
        new("RPUSH", "key element [element ...]", DatabaseWords.RedisRpush, SqlEffect.ChangesData),
        new("LPOP", "key", DatabaseWords.RedisLpop, SqlEffect.ChangesData),
        new("LSET", "key index element", DatabaseWords.RedisLset, SqlEffect.ChangesData),
        new("LLEN", "key", DatabaseWords.RedisLlen, SqlEffect.Reads),
        new("SMEMBERS", "key", DatabaseWords.RedisSmembers, SqlEffect.Reads),
        new("SADD", "key member [member ...]", DatabaseWords.RedisSadd, SqlEffect.ChangesData),
        new("SREM", "key member [member ...]", DatabaseWords.RedisSrem, SqlEffect.ChangesData),
        new("SISMEMBER", "key member", DatabaseWords.RedisSismember, SqlEffect.Reads),
        new("SCARD", "key", DatabaseWords.RedisScard, SqlEffect.Reads),
        new("ZRANGE", "key start stop [WITHSCORES]", DatabaseWords.RedisZrange, SqlEffect.Reads),
        new("ZADD", "key score member [score member ...]", DatabaseWords.RedisZadd, SqlEffect.ChangesData),
        new("ZREM", "key member [member ...]", DatabaseWords.RedisZrem, SqlEffect.ChangesData),
        new("ZSCORE", "key member", DatabaseWords.RedisZscore, SqlEffect.Reads),
        new("ZCARD", "key", DatabaseWords.RedisZcard, SqlEffect.Reads),
        new("XADD", "key * field value [field value ...]", DatabaseWords.RedisXadd, SqlEffect.ChangesData),
        new("XRANGE", "key start end [COUNT count]", DatabaseWords.RedisXrange, SqlEffect.Reads),
        new("XLEN", "key", DatabaseWords.RedisXlen, SqlEffect.Reads),
        new("XDEL", "key id [id ...]", DatabaseWords.RedisXdel, SqlEffect.ChangesData),
        new("INFO", "[section]", DatabaseWords.RedisInfo, SqlEffect.Reads),
        new("PING", string.Empty, DatabaseWords.RedisPing, SqlEffect.Reads),
        new("FLUSHDB", string.Empty, DatabaseWords.RedisFlushdb, SqlEffect.ChangesSchema),
    ];

    /// <summary>The commands beyond <see cref="Known"/> that only read.</summary>
    private static readonly HashSet<string> Reading = new(StringComparer.OrdinalIgnoreCase)
    {
        "GETRANGE", "STRLEN", "PTTL", "EXPIRETIME", "PEXPIRETIME", "RANDOMKEY", "HMGET", "HVALS", "HEXISTS", "HSCAN", "HSTRLEN", "HRANDFIELD",
        "LINDEX", "LPOS", "SMISMEMBER", "SSCAN", "SRANDMEMBER", "SINTER", "SUNION", "SDIFF", "SINTERCARD", "ZRANGEBYSCORE", "ZREVRANGE",
        "ZREVRANGEBYSCORE", "ZRANGEBYLEX", "ZCOUNT", "ZLEXCOUNT", "ZRANK", "ZREVRANK", "ZSCAN", "ZMSCORE", "ZRANDMEMBER", "XREVRANGE", "XINFO",
        "XREAD", "XPENDING", "ECHO", "TIME", "LASTSAVE", "GETBIT", "BITCOUNT", "BITPOS", "PFCOUNT", "GEOPOS", "GEODIST", "GEOHASH", "GEOSEARCH",
        "OBJECT", "DUMP", "TOUCH", "LOLWUT", "COMMAND", "ROLE",
    };

    /// <summary>The commands whose subcommand says what they do, with the subcommands that only read; any other of theirs
    /// changes the server (CONFIG SET, SLOWLOG RESET, MEMORY PURGE).</summary>
    private static readonly Dictionary<string, HashSet<string>> ReadingSubcommands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CONFIG"] = new(StringComparer.OrdinalIgnoreCase) { "GET", "HELP" },
        ["CLIENT"] = new(StringComparer.OrdinalIgnoreCase) { "LIST", "INFO", "GETNAME", "ID", "GETREDIR", "TRACKINGINFO", "HELP" },
        ["SLOWLOG"] = new(StringComparer.OrdinalIgnoreCase) { "GET", "LEN", "HELP" },
        ["LATENCY"] = new(StringComparer.OrdinalIgnoreCase) { "DOCTOR", "GRAPH", "HISTOGRAM", "HISTORY", "LATEST", "HELP" },
        ["MEMORY"] = new(StringComparer.OrdinalIgnoreCase) { "DOCTOR", "MALLOC-STATS", "STATS", "USAGE", "HELP" },
    };

    /// <summary>The commands that change the server or every key rather than some keys' values.</summary>
    private static readonly HashSet<string> Shaping = new(StringComparer.OrdinalIgnoreCase)
    {
        "FLUSHDB", "FLUSHALL", "SWAPDB", "SHUTDOWN", "DEBUG", "SCRIPT", "FUNCTION", "ACL", "MODULE", "REPLICAOF", "SLAVEOF", "FAILOVER",
        "SAVE", "BGSAVE", "BGREWRITEAOF", "MIGRATE", "CLUSTER",
    };

    /// <summary>Where a string or comment starting at <paramref name="at"/> ends, or null where none starts there: a quote's
    /// words, and a line beginning with #.</summary>
    public static int? Skipped(string text, int at)
    {
        char c = text[at];
        if (c == '#' && text.AsSpan(0, at).TrimEnd(" \t").Length is var before && (before == 0 || text[before - 1] == '\n'))
        {
            int end = text.IndexOf('\n', at);
            return end < 0 ? text.Length : end;
        }
        if (c is '"' or '\'')
        {
            for (int i = at + 1; i < text.Length; i++)
            {
                if (c == '"' && text[i] == '\\')
                {
                    i++;
                }
                else if (text[i] == c)
                {
                    return i + 1;
                }
                else if (text[i] == '\n')
                {
                    return i;
                }
            }
            return text.Length;
        }
        return null;
    }

    /// <summary>Each command of a console: a line's words, past the lines that are blank or comments.</summary>
    public static List<(int Start, int End)> Statements(string text)
    {
        List<(int Start, int End)> statements = [];
        for (int start = 0; start < text.Length;)
        {
            int end = text.IndexOf('\n', start);
            end = end < 0 ? text.Length : end;
            ReadOnlySpan<char> line = text.AsSpan(start, end - start);
            int indent = line.Length - line.TrimStart().Length;
            ReadOnlySpan<char> words = line.Trim();
            if (words.Length > 0 && words[0] != '#')
            {
                statements.Add((start + indent, start + indent + words.Length));
            }
            start = end + 1;
        }
        return statements;
    }

    /// <summary>The word a caret is in, as completion takes and replaces it: from the white space before it to the white
    /// space after, a key's punctuation (user:42, cart.items) in it.</summary>
    public static (int Start, int End) WordAt(string text, int caret)
    {
        int start = caret;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1]))
        {
            start--;
        }
        int end = caret;
        while (end < text.Length && !char.IsWhiteSpace(text[end]))
        {
            end++;
        }
        return (start, end);
    }

    /// <summary>A command's words as redis-cli splits them; a quote left open is said as a <see cref="StatementRefusedException"/>.</summary>
    public static List<string> Words(string run)
    {
        List<string> words = [];
        StringBuilder word = new();
        bool inWord = false;
        for (int i = 0; i < run.Length; i++)
        {
            char c = run[i];
            if (char.IsWhiteSpace(c))
            {
                if (inWord)
                {
                    words.Add(word.ToString());
                    word.Clear();
                    inWord = false;
                }
                continue;
            }
            inWord = true;
            if (c is '"' or '\'')
            {
                int close = Skipped(run, i) ?? i;
                if (close > run.Length || close <= i + 1 || run[close - 1] != c || close - 1 == i)
                {
                    throw new StatementRefusedException(DatabaseWords.RedisQuoteLeftOpen(run[i..]));
                }
                string inside = run[(i + 1)..(close - 1)];
                word.Append(c == '"' ? Unescaped(inside) : inside);
                i = close - 1;
                continue;
            }
            word.Append(c);
        }
        if (inWord)
        {
            words.Add(word.ToString());
        }
        return words;
    }

    /// <summary>What a command does to its database: a known one's effect, one that only reads, one whose subcommand says
    /// (<see cref="ReadingSubcommands"/>) by it, one that changes the server; any other taken as changing data.</summary>
    public static SqlEffect EffectOf(string run)
    {
        List<string> words;
        try
        {
            words = Words(run);
        }
        catch (FormatException)
        {
            return SqlEffect.ChangesData;
        }
        if (words.Count == 0)
        {
            return SqlEffect.Reads;
        }
        string name = words[0];
        if (ReadingSubcommands.TryGetValue(name, out HashSet<string>? reading))
        {
            return words.Count > 1 && reading.Contains(words[1]) ? SqlEffect.Reads : SqlEffect.ChangesSchema;
        }
        return Known.FirstOrDefault(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Name: not null } known ? known.Effect
            : Reading.Contains(name) ? SqlEffect.Reads
            : Shaping.Contains(name) ? SqlEffect.ChangesSchema
            : SqlEffect.ChangesData;
    }

    /// <summary>A double-quoted word's escapes, as redis-cli reads them: \n, \r, \t, \b, \a, \xHH and any other character itself.</summary>
    private static string Unescaped(string inside)
    {
        StringBuilder text = new(inside.Length);
        for (int i = 0; i < inside.Length; i++)
        {
            if (inside[i] != '\\' || i + 1 >= inside.Length)
            {
                text.Append(inside[i]);
                continue;
            }
            char next = inside[++i];
            if (next == 'x' && i + 2 < inside.Length && int.TryParse(inside.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
            {
                text.Append((char)code);
                i += 2;
                continue;
            }
            text.Append(next switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'a' => '\a', _ => next });
        }
        return text.ToString();
    }
}

/// <summary>Redis's numbered databases as the explorer names them: db0, db1.</summary>
public static class RedisNames
{
    public static string Database(int number) => $"db{number.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>A database's number from its name (db3) or its number (3); the first, 0, for any other.</summary>
    public static int Number(string name) =>
        int.TryParse(name.StartsWith("db", StringComparison.OrdinalIgnoreCase) ? name[2..] : name, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? number : 0;
}
