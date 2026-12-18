using MongoDB.Bson;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A call of MongoDB's shell a console runs: on a collection (db.orders.find(…)), or on the database itself
/// (db.getCollectionNames(), db.runCommand(…)) where <see cref="Collection"/> is null, with the calls chained after it
/// (.sort(…).limit(…)), each argument read as MongoDB's shell writes values.</summary>
internal sealed record ShellCall(string? Collection, string Method, IReadOnlyList<BsonValue> Arguments, IReadOnlyList<(string Method, IReadOnlyList<BsonValue> Arguments)> Chain);

/// <summary>MongoDB's shell as its statements are read into calls, and what each does to its database, which a console's marks
/// and an agent's refusals go by.</summary>
internal static partial class DocumentShell
{
    /// <summary>The stages of an aggregation that only read; any other, $out and $merge among them, changes data.</summary>
    private static readonly HashSet<string> ReadingStages = new(StringComparer.Ordinal)
    {
        "$addFields", "$bucket", "$bucketAuto", "$collStats", "$count", "$densify", "$documents", "$facet", "$fill", "$geoNear", "$graphLookup", "$group", "$indexStats",
        "$limit", "$listSearchIndexes", "$lookup", "$match", "$planCacheStats", "$project", "$redact", "$replaceRoot", "$replaceWith", "$sample", "$search", "$searchMeta",
        "$set", "$setWindowFields", "$skip", "$sort", "$sortByCount", "$unionWith", "$unset", "$unwind", "$vectorSearch",
    };

    /// <summary>The calls chained after another that shape or count what it read.</summary>
    private static readonly HashSet<string> ReadingChained = new(StringComparer.Ordinal)
    {
        "sort", "skip", "limit", "projection", "project", "count", "itcount", "size", "toArray", "pretty", "batchSize",
    };

    /// <summary>The names that run code of the statement's own in the server or write out, wherever in a value they stand.</summary>
    private static readonly HashSet<string> Doing = new(StringComparer.Ordinal) { "$where", "$function", "$accumulator", "$out", "$merge" };

    /// <summary>What a statement does to its database, decided on the call <see cref="Parse"/> reads of it, which is the one
    /// <see cref="RunAsync"/> runs: a call that only reads reads, an aggregation where each of its stages does, those nested in
    /// it too, db.runCommand for a command known to, and none holding code the server would run; a call that makes or drops a
    /// collection, index or database changes the schema; any other, and one that cannot be read, changes data.</summary>
    public static SqlEffect EffectOf(string run)
    {
        ShellCall call;
        try
        {
            call = Parse(run);
        }
        catch (StatementRefusedException)
        {
            return SqlEffect.ChangesData;
        }
        if (call.Chain.Any(next => !ReadingChained.Contains(next.Method)) || call.Arguments.Concat(call.Chain.SelectMany(next => next.Arguments)).Any(Does))
        {
            return SqlEffect.ChangesData;
        }
        return call.Method switch
        {
            "show" when call.Collection is null => SqlEffect.Reads,
            "aggregate" => call.Arguments is [var pipeline, ..] && ReadsAll(pipeline) ? SqlEffect.Reads : SqlEffect.ChangesData,
            "runCommand" => call.Arguments is [BsonDocument { ElementCount: > 0 } command, ..] && ReadingCommands.Contains(command.GetElement(0).Name) ? SqlEffect.Reads : SqlEffect.ChangesSchema,
            _ when Reading.Contains(call.Method) => SqlEffect.Reads,
            _ when Shaping.Contains(call.Method) => SqlEffect.ChangesSchema,
            _ => SqlEffect.ChangesData,
        };
    }

    /// <summary>Whether a pipeline is one of reading stages alone, each a document of one, those of its $facet, $lookup and
    /// $unionWith among them.</summary>
    private static bool ReadsAll(BsonValue pipeline) => pipeline is BsonArray stages && stages.All(stage => stage is BsonDocument { ElementCount: 1 } one
        && one.GetElement(0) is var only && ReadingStages.Contains(only.Name) && only.Name switch
        {
            "$facet" => only.Value is BsonDocument facets && facets.Elements.All(facet => ReadsAll(facet.Value)),
            "$lookup" or "$unionWith" => only.Value is not BsonDocument joined || !joined.TryGetValue("pipeline", out BsonValue inner) || ReadsAll(inner),
            _ => true,
        });

    /// <summary>Whether a value holds code, or a name that runs or writes (<see cref="Doing"/>), at any depth.</summary>
    private static bool Does(BsonValue value) => value switch
    {
        BsonJavaScript or BsonJavaScriptWithScope => true,
        BsonDocument document => document.Elements.Any(element => Doing.Contains(element.Name) || Does(element.Value)),
        BsonArray array => array.Any(Does),
        _ => false,
    };

    /// <summary>A statement read as a call: <c>show collections</c> and <c>show dbs</c>; db.name.method(…), db["name"] and
    /// db.getCollection("name") for a collection; or a call on db. Throws a <see cref="StatementRefusedException"/> saying what it lacks.</summary>
    public static ShellCall Parse(string run)
    {
        string text = run.Trim().TrimEnd(';').Trim();
        if (text.StartsWith("show ", StringComparison.Ordinal))
        {
            string what = text[5..].Trim();
            return what is "collections" or "tables" or "dbs" or "databases" ? new ShellCall(null, "show", [new BsonString(what)], [])
                : throw new StatementRefusedException(DatabaseWords.ShellShowNotKnown(what));
        }
        int at = 0;
        Space(text, ref at);
        if (Word(text, ref at) != "db")
        {
            throw new StatementRefusedException(DatabaseWords.ShellBeginsWithDb);
        }
        string? collection = null;
        string method;
        IReadOnlyList<BsonValue> arguments;
        if (At(text, at) == '[')
        {
            collection = Bracketed(text, ref at);
            method = Member(text, ref at);
            arguments = Arguments(text, ref at);
        }
        else
        {
            string first = Member(text, ref at);
            if (At(text, at) == '(')
            {
                arguments = Arguments(text, ref at);
                if (first == "getCollection" && At(text, at) == '.')
                {
                    collection = arguments is [BsonString named] ? named.AsString : throw new StatementRefusedException(DatabaseWords.ShellGetCollectionName);
                    method = Member(text, ref at);
                    arguments = Arguments(text, ref at);
                }
                else
                {
                    method = first;
                }
            }
            else
            {
                collection = first;
                method = Member(text, ref at);
                arguments = Arguments(text, ref at);
            }
        }
        List<(string, IReadOnlyList<BsonValue>)> chain = [];
        while (At(text, at) == '.')
        {
            string next = Member(text, ref at);
            chain.Add((next, Arguments(text, ref at)));
        }
        Space(text, ref at);
        return at < text.Length ? throw new StatementRefusedException(DatabaseWords.ShellNothingMayFollow(text[at..])) : new ShellCall(collection, method, arguments, chain);
    }

    private static char At(string text, int at) => at < text.Length ? text[at] : '\0';

    private static void Space(string text, ref int at)
    {
        while (at < text.Length)
        {
            if (char.IsWhiteSpace(text[at]))
            {
                at++;
            }
            else if (text[at] == '/' && Skipped(text, at) is { } past)
            {
                at = past;
            }
            else
            {
                return;
            }
        }
    }

    private static string Word(string text, ref int at)
    {
        int start = at;
        while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] is '_' or '$' or '-'))
        {
            at++;
        }
        return text[start..at];
    }

    /// <summary>A member after a dot: a name, or a bracketed string.</summary>
    private static string Member(string text, ref int at)
    {
        Space(text, ref at);
        if (At(text, at) == '[')
        {
            return Bracketed(text, ref at);
        }
        if (At(text, at) != '.')
        {
            throw new StatementRefusedException(at < text.Length ? DatabaseWords.ShellCallGoesOn(text[at..]) : DatabaseWords.ShellCallGoesOnEnded);
        }
        at++;
        Space(text, ref at);
        string name = Word(text, ref at);
        return name.Length > 0 ? name : throw new StatementRefusedException(DatabaseWords.ShellNameFollowsDot);
    }

    /// <summary>A name in brackets and quotes: db["order items"].</summary>
    private static string Bracketed(string text, ref int at)
    {
        int open = at;
        int close = text.IndexOf(']', open);
        if (close < 0 || BsonValueOf(text[(open + 1)..close]) is not BsonString name)
        {
            throw new StatementRefusedException(DatabaseWords.ShellBracketedName);
        }
        at = close + 1;
        return name.AsString;
    }

    /// <summary>A call's arguments between its parentheses, each read as a value.</summary>
    private static IReadOnlyList<BsonValue> Arguments(string text, ref int at)
    {
        Space(text, ref at);
        if (At(text, at) != '(')
        {
            throw new StatementRefusedException(DatabaseWords.ShellArgumentsInParentheses);
        }
        List<BsonValue> arguments = [];
        int depth = 0;
        int start = at + 1;
        for (int i = at; i < text.Length;)
        {
            if (Skipped(text, i) is { } past && !(text[i] == '/' && depth > 0 && Regex(text, i)))
            {
                i = past;
                continue;
            }
            char c = text[i];
            if (c == '/' && depth > 0 && Regex(text, i))
            {
                i = RegexEnd(text, i);
                continue;
            }
            if (c is '(' or '[' or '{')
            {
                depth++;
            }
            else if (c is ')' or ']' or '}')
            {
                depth--;
                if (depth == 0)
                {
                    Add(text[start..i]);
                    at = i + 1;
                    return arguments;
                }
            }
            else if (c == ',' && depth == 1)
            {
                Add(text[start..i]);
                start = i + 1;
            }
            i++;
        }
        throw new StatementRefusedException(DatabaseWords.ShellParenthesesNotClosed);

        void Add(string argument)
        {
            if (argument.Trim().Length > 0 || arguments.Count > 0)
            {
                arguments.Add(BsonValueOf(argument));
            }
        }
    }

    /// <summary>Whether a slash starts a regular expression, standing where a value does (after a colon, comma or bracket).</summary>
    private static bool Regex(string text, int at)
    {
        int before = at - 1;
        while (before >= 0 && char.IsWhiteSpace(text[before]))
        {
            before--;
        }
        return before >= 0 && text[before] is ':' or ',' or '(' or '[' && at + 1 < text.Length && text[at + 1] is not ('/' or '*');
    }

    private static int RegexEnd(string text, int at)
    {
        for (int i = at + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
            }
            else if (text[i] == '/')
            {
                int end = i + 1;
                while (end < text.Length && char.IsLetter(text[end]))
                {
                    end++;
                }
                return end;
            }
        }
        return text.Length;
    }

    /// <summary>A value as the shell writes it, read by the driver's JSON reader inside a document of its own.</summary>
    private static BsonValue BsonValueOf(string written)
    {
        try
        {
            return BsonDocument.Parse("{ \"v\": " + written.Trim() + " }")["v"];
        }
        catch (Exception unread) when (unread is FormatException or BsonException or EndOfStreamException or ArgumentException)
        {
            throw new StatementRefusedException(DatabaseWords.ShellNotAValue(written.Trim(), SystemFailures.Of(unread)), unread);
        }
    }
}
