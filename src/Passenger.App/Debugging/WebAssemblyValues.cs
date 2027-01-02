using System.Text.Json;
using System.Reflection.Metadata;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>A .NET frame of a stop in the browser, as .NET's debug proxy gives it: its id for the proxy, its method, its
/// file and its place there (lines and columns from zero), the object its locals are read from, and the script id of its
/// source, by which the proxy told its module (<see cref="WebAssemblyModules"/>).</summary>
public sealed partial record WebAssemblyFrame(string Id, string Method, string? Path, int Line, int Column, string? Locals, string? Script)
{
    /// <summary>Its method by its type and name as .NET's debugger names one, without the namespace the proxy writes before them
    /// ("Counter.OnInitialized", "Counter..ctor", "Grid&lt;int&gt;.Reload"): its type the longest of its module's
    /// <paramref name="types"/> (<see cref="AssemblyFacts.TypesIn"/>) the whole begins with, as an explicit implementation's own
    /// name has dots too ("Counter.IDisposable.Dispose"); where none is known, the one name before the method's.</summary>
    public string ShortMethod(IReadOnlyDictionary<string, int>? types)
    {
        List<(int Start, int End)> parts = Parts(Method);
        int shown = parts.Count > 1 ? parts[^2].Start : 0;
        for (int last = parts.Count - 2; types is not null && last >= 0; last--)
        {
            if (types.TryGetValue(string.Join('.', parts.Take(last + 1).Select(Plain)), out int space))
            {
                shown = space > 0 ? space + 1 : 0;
                break;
            }
        }
        return string.Join('.', parts.Where(part => part.Start >= shown).Select(part => Plain(part) is { Length: > 0 } name && Method[(part.Start + name.Length)..part.End] is { Length: > 0 } arguments
            ? $"{name}{FullNames().Replace(arguments, each => TypeNames.Keyword(each.Value) ?? TypeNames.Short(each.Value))}" : Method[part.Start..part.End]));

        string Plain((int Start, int End) part) => Method.IndexOf('<', part.Start, part.End - part.Start) is var open && open > part.Start ? Method[part.Start..open] : Method[part.Start..part.End];
    }

    /// <summary>The names a whole method's is made of, cut at each dot but those within angle brackets and a constructor's own (.ctor).</summary>
    private static List<(int Start, int End)> Parts(string method)
    {
        List<(int, int)> parts = [];
        (int start, int depth) = (0, 0);
        for (int at = 0; at < method.Length; at++)
        {
            depth += method[at] switch { '<' => 1, '>' => -1, _ => 0 };
            if (method[at] == '.' && depth == 0 && at > start)
            {
                parts.Add((start, at));
                start = at + 1;
            }
        }
        parts.Add((start, method.Length));
        return parts;
    }

    [GeneratedRegex(@"[\w.]+")]
    private static partial Regex FullNames();
}

/// <summary>A member of an object as the proxy reads it, by its name and what the proxy says of it; or, where the proxy
/// lifted the elements of a RootHidden array or collection into the object's members, that member's name and its
/// elements (<see cref="Run"/>), standing in the place of the first.</summary>
public sealed record WebAssemblyMember(string Name, JsonElement Property, IReadOnlyList<WebAssemblyElement>? Run = null);

/// <summary>An element the proxy lifted from a RootHidden array or collection: its index as C# writes it between
/// brackets, its name as the proxy gave it ("Items[4]") and its value.</summary>
public sealed record WebAssemblyElement(string Index, string Member, JsonElement Value);

/// <summary>What .NET's browser debug proxy says of a stop and a value, read as the Debug window shows it: the frames of the
/// program's .NET code (the browser's own, of its WebAssembly and JavaScript, passed over), a value's words and C# type,
/// and what a breakpoint is asked for by.</summary>
public static class WebAssemblyValues
{
    /// <summary>How the proxy's ids of a .NET frame, scope, object or method begin.</summary>
    private const string DotnetId = "dotnet:";

    /// <summary>How the proxy's address of a .NET source begins, its module after it ("dotnet://Wasm.dll/…").</summary>
    private const string DotnetSource = "dotnet://";

    /// <summary>A stop's .NET frames, the innermost first.</summary>
    public static IReadOnlyList<WebAssemblyFrame> Frames(JsonElement paused) =>
        [.. JsonMembers.Items(paused, "callFrames").Where(f => JsonMembers.Text(f, "callFrameId")?.StartsWith(DotnetId, StringComparison.Ordinal) == true)
            .Select(f => new WebAssemblyFrame(JsonMembers.Text(f, "callFrameId")!, JsonMembers.Text(f, "functionName") ?? string.Empty,
                PathOf(JsonMembers.Text(f, "url")), JsonMembers.Number(JsonMembers.Object(f, "location"), "lineNumber") ?? 0,
                JsonMembers.Number(JsonMembers.Object(f, "location"), "columnNumber") ?? 0,
                JsonMembers.Items(f, "scopeChain").Select(s => JsonMembers.Text(JsonMembers.Object(s, "object"), "objectId")).FirstOrDefault(id => id is not null),
                JsonMembers.Text(JsonMembers.Object(f, "location"), "scriptId")))];

    /// <summary>A .NET source the proxy told of (a scriptParsed): the script id a frame of it names, its module as the
    /// proxy names it ("Wasm.dll"), and its address, a file's where this machine has it (<see cref="PathOf"/>); null for
    /// the browser's own scripts, which name no module.</summary>
    public static (string Script, string Module, string? Url)? SourceOf(JsonElement parsed)
    {
        if (JsonMembers.Text(parsed, "scriptId") is not { } script || JsonMembers.Text(parsed, "dotNetUrl") is not { } address
            || !address.StartsWith(DotnetSource, StringComparison.Ordinal))
        {
            return null;
        }
        int end = address.IndexOf('/', DotnetSource.Length);
        string module = end < 0 ? address[DotnetSource.Length..] : address[DotnetSource.Length..end];
        return module.Length == 0 ? null : (script, module, JsonMembers.Text(parsed, "url"));
    }

    /// <summary>The file a proxy's URL of a source names, canonical; null for one of no file (a <c>dotnet://</c> source
    /// the machine does not have) or another host's, a share's or a device's, never asked (<see cref="FoundPaths"/>).</summary>
    public static string? PathOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? address) && FoundPaths.OfFileAddress(address) is { } path ? PathNames.Canonical(path) : null;

    /// <summary>The pattern a breakpoint in a file is asked for by: the file's path as its program's symbols name it, matched
    /// whole, its separators either way and its letter case as the file system tells it apart.</summary>
    public static string PatternOf(string path, bool ignoreCase)
    {
        string escaped = string.Join(@"[\\/]", path.Split('/', '\\').Select(Regex.Escape));
        return $"{(ignoreCase ? "(?i)" : string.Empty)}^{escaped}$";
    }

    /// <summary>A remote value as the Debug window shows it: a string quoted as C# writes it, a number or truth value as it
    /// reads, null as null, any other object by what the proxy says of it.</summary>
    public static string Shown(JsonElement value)
    {
        string? type = JsonMembers.Text(value, "type");
        JsonElement? raw = JsonMembers.Value(value, "value");
        return type switch
        {
            "string" => raw is { ValueKind: JsonValueKind.String } text ? Quoted(text.GetString()!) : JsonMembers.Text(value, "description") ?? "null",
            "undefined" => "null",
            _ when JsonMembers.Text(value, "subtype") == "null" => "null",
            "object" when raw is { ValueKind: JsonValueKind.Null } && JsonMembers.Text(value, "objectId") is null => "null",
            _ => JsonMembers.Text(value, "description") ?? raw?.GetRawText() ?? string.Empty,
        };
    }

    /// <summary>A remote value read for a tracepoint's expression, as every debugger tells one to its specifiers
    /// (<see cref="DisplayFormat.Shown"/>): a string with its own text, a number holding a whole one with its value and the
    /// bytes its C# type holds it in (an int's 4 where the proxy names no type and it fits one, else a long's 8), anything
    /// else as the Debug window shows it.</summary>
    public static DisplayValue Displayed(JsonElement value)
    {
        JsonElement? raw = JsonMembers.Value(value, "value");
        return JsonMembers.Text(value, "type") switch
        {
            "string" when raw is { ValueKind: JsonValueKind.String } text => DisplayValue.OfText(text.GetString()!, Shown(value)),
            "number" when raw is { ValueKind: JsonValueKind.Number } number && WholeOf(number) is { } whole && BytesOf(value, whole) is { } bytes =>
                DisplayValue.OfWhole(whole, bytes),
            _ => DisplayValue.Said(Shown(value)),
        };
    }

    /// <summary>A JSON number's value where it is whole; null for one with a fraction or an exponent.</summary>
    private static Int128? WholeOf(JsonElement number) =>
        number.TryGetInt64(out long signed) ? signed : number.TryGetUInt64(out ulong unsigned) ? unsigned : null;

    /// <summary>The bytes a whole number's C# type holds it in, by the type the proxy names, else by its size; null for a
    /// type of no whole numbers (a double holding one).</summary>
    private static int? BytesOf(JsonElement value, Int128 whole) =>
        TypeOf(value) is not { } named ? (whole >= int.MinValue && whole <= int.MaxValue ? sizeof(int) : sizeof(long))
        : PrimitiveTypes.OfKeyword(named)?.Code switch
        {
            PrimitiveTypeCode.SByte or PrimitiveTypeCode.Byte => sizeof(byte),
            PrimitiveTypeCode.Int16 or PrimitiveTypeCode.UInt16 => sizeof(short),
            PrimitiveTypeCode.Int32 or PrimitiveTypeCode.UInt32 => sizeof(int),
            PrimitiveTypeCode.Int64 or PrimitiveTypeCode.UInt64 => sizeof(long),
            _ => null,
        };

    /// <summary>A remote value's type as C# names it ("int", "Bwa.Client.Pages.Counter"); null where the proxy names none.</summary>
    public static string? TypeOf(JsonElement value)
    {
        string? named = JsonMembers.Text(value, "className");
        if (named is null)
        {
            return JsonMembers.Text(value, "type") == "string" ? "string" : null;
        }
        // A number the proxy computed is said to be an Object: its JavaScript kind is all there is.
        if (named == "Object" && JsonMembers.Text(value, "type") == "number")
        {
            return null;
        }
        return (PrimitiveTypes.Named(named) ?? PrimitiveTypes.Named($"System.{named}"))?.Keyword ?? named;
    }

    /// <summary>The object a remote value holds whose members open beneath its row; null for a string, a null, or a value with none.</summary>
    public static string? Inside(JsonElement value) =>
        JsonMembers.Text(value, "type") == "object" && JsonMembers.Text(value, "subtype") != "null"
            && JsonMembers.Text(value, "objectId") is { } id && id.StartsWith(DotnetId, StringComparison.Ordinal) ? id : null;

    /// <summary>Whether an object the proxy names is an array, whose members it reads are its elements, all of them at once.</summary>
    public static bool IsArray(string objectId) => objectId.StartsWith(ArrayId, StringComparison.Ordinal);

    /// <summary>How the proxy's id of an array begins.</summary>
    private const string ArrayId = "dotnet:array:";

    /// <summary>An array's elements in order as the proxy read them (<see cref="IsArray"/>), each by its index as C# writes
    /// it between brackets ("4", or "1, 2" in an array of two dimensions) and its value.</summary>
    public static IReadOnlyList<(string Index, JsonElement Value)> Elements(JsonElement read) =>
        [.. JsonMembers.Items(read, "result").Select(element => (Index: JsonMembers.Text(element, "name"), Value: JsonMembers.Object(element, "value")))
            .Where(element => element.Index is not null && element.Value is not null).Select(element => (element.Index!, element.Value!.Value))];

    /// <summary>An object's members as the proxy reads them (its result, then its private and internal properties), each
    /// that has a value or a getter once by its name, in order; the elements it lifted from a RootHidden array or collection
    /// (<see cref="Lifted"/>) gathered, each member's, into one run in the place of its first.</summary>
    public static IReadOnlyList<WebAssemblyMember> Members(JsonElement read)
    {
        List<WebAssemblyMember> members = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        Dictionary<string, List<WebAssemblyElement>> runs = new(StringComparer.Ordinal);
        foreach (JsonElement property in JsonMembers.Items(read, "result").Concat(JsonMembers.Items(read, "privateProperties")).Concat(JsonMembers.Items(read, "internalProperties")))
        {
            JsonElement? value = JsonMembers.Object(property, "value");
            if (JsonMembers.Text(property, "name") is not { } name || value is null && JsonMembers.Object(property, "get") is null || !seen.Add(name))
            {
                continue;
            }
            if (value is { } held && Lifted(name) is ({ } of, { } index))
            {
                if (!runs.TryGetValue(of, out List<WebAssemblyElement>? run))
                {
                    runs[of] = run = [];
                    members.Add(new WebAssemblyMember(of, property, run));
                }
                run.Add(new WebAssemblyElement(index, name, held));
                continue;
            }
            members.Add(new WebAssemblyMember(name, property));
        }
        return members;
    }

    /// <summary>The member and the index of an element the proxy lifted from a RootHidden array or collection into an
    /// object's members, which it names by both ("Items[4]", "Grid (Base)[1, 2]"); null for the object's own member, whose
    /// name holds no index.</summary>
    public static (string Of, string Index)? Lifted(string member)
    {
        int open = member.IndexOf('[', StringComparison.Ordinal);
        if (open <= 0 || !member.EndsWith(']') || open + 2 > member.Length - 1)
        {
            return null;
        }
        string index = member[(open + 1)..^1];
        return char.IsAsciiDigit(index[0]) && index.All(c => char.IsAsciiDigit(c) || c is ',' or ' ') ? (member[..open], index) : null;
    }

    /// <summary>How the browser names an exception of .NET's before its message.</summary>
    private const string ManagedError = "ManagedError: ";

    /// <summary>How an exception that holds another begins its message, the other's in brackets after it: in English, or by its
    /// resource's name, as a page's .NET carries no messages of its own by default.</summary>
    private static readonly string[] Holding = ["AggregateException_ctor_DefaultMessage (", "One or more errors occurred. ("];

    /// <summary>Whether what a page wrote as an error says it failed: an exception of .NET's none took, or a log's critical entry.</summary>
    public static bool Fails(string written) => written.StartsWith(ManagedError, StringComparison.Ordinal) || written.StartsWith("crit: ", StringComparison.Ordinal);

    /// <summary>A failure's words begun with what happened: the browser's name for it and each exception that only holds
    /// another left out, what follows them (its stack) kept.</summary>
    public static string Plain(string failure)
    {
        string said = failure.StartsWith(ManagedError, StringComparison.Ordinal) ? failure[ManagedError.Length..] : failure;
        while (Holding.FirstOrDefault(begins => said.StartsWith(begins, StringComparison.Ordinal)) is { } held)
        {
            int depth = 1;
            int end = held.Length;
            for (; end < said.Length && depth > 0; end++)
            {
                depth += said[end] == '(' ? 1 : said[end] == ')' ? -1 : 0;
            }
            if (depth > 0)
            {
                break;
            }
            said = said[held.Length..(end - 1)] + said[end..];
        }
        return said;
    }

    /// <summary>The words of an evaluation the proxy refused, or of an exception the program threw.</summary>
    public static Words Failure(JsonElement details) =>
        (JsonMembers.Text(JsonMembers.Object(details, "exception"), "description") ?? JsonMembers.Text(details, "text")) is { } said ? Words.Verbatim(Plain(said))
        : DebuggerWords.ExpressionNotEvaluated;

    private static string Quoted(string text) => $"\"{text.Replace("\\", @"\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)
        .Replace("\n", @"\n", StringComparison.Ordinal).Replace("\r", @"\r", StringComparison.Ordinal).Replace("\t", @"\t", StringComparison.Ordinal)}\"";
}
