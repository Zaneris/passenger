using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.Languages.Aspire;

/// <summary>The language an AppHost the aspire CLI runs is written in beside C#, by its file's extension.</summary>
public enum AppHostLanguage
{
    TypeScript,
    Python,
    Go,
}

/// <summary>A parameter of a call an AppHost's SDK declares: its place among the arguments written by place (-1 where it is
/// given only by its name) and its name as the SDK writes it, by which a Python keyword argument gives it.</summary>
public readonly record struct SdkParameter(int Place, string Name);

/// <summary>What an AppHost's generated SDK declares of its calls, each by its method's name in every language's spelling
/// (<see cref="AppHostScripts.Key"/>): those that add a resource by its name, where each call takes a resource's name, and
/// where each call that adds a .NET project (<see cref="AspireServices.Calls"/>) takes its path.</summary>
public sealed record AppHostSdk(IReadOnlyDictionary<string, SdkParameter> Adders, IReadOnlyDictionary<string, SdkParameter> Names,
    IReadOnlyDictionary<string, SdkParameter> Projects)
{
    /// <summary>An SDK not generated yet: no call is known.</summary>
    public static AppHostSdk None { get; } = new(new Dictionary<string, SdkParameter>(), new Dictionary<string, SdkParameter>(), new Dictionary<string, SdkParameter>());

    /// <summary>The calls among <see cref="Adders"/> whose resource gives a connection string: its type has the SDK's
    /// connection properties.</summary>
    public IReadOnlySet<string> Connecting { get; init; } = new HashSet<string>(StringComparer.Ordinal);
}

/// <summary>A resource an AppHost adds by a name written plainly: the name, the stretch of it between its quotes, the key of
/// the call (<see cref="AppHostScripts.Key"/>), and for a .NET project the path written plainly and its stretch.</summary>
public sealed record AppHostResource(string Name, TextRange At, string Call)
{
    public string? Project { get; init; }

    public TextRange ProjectAt { get; init; }

    /// <summary>The name the AppHost keeps the resource in, where the statement that adds it binds it to one; null otherwise.</summary>
    public string? Variable { get; init; }

    /// <summary>Where the statement that binds it (<see cref="Variable"/>) begins and ends: its name, and its chain's last
    /// bracket or what ends the statement after it.</summary>
    public TextRange Bound { get; init; }
}

/// <summary>A resource an AppHost gives another by <c>withReference</c>: the one given it, by name, and the one given.</summary>
public readonly record struct AppHostReference(string Service, string Target);

/// <summary>A parameter an AppHost adds with no value of its own (only a name, and whether it is a secret), so it takes its
/// value from the AppHost's configuration, <c>Parameters:NAME</c>: its name, where its name is written, and whether it is one.</summary>
public readonly record struct AppHostParameter(string Name, TextRange At, bool Secret);

/// <summary>Where an AppHost names a resource, by a name written plainly in a call that takes one, and the stretch of it.</summary>
public readonly record struct AppHostUse(string Name, TextRange At);

/// <summary>An AppHost of another language as Passenger reads it (<see cref="AppHostScripts.Read"/>): its resources, where it
/// names one, whether every call that adds one names it plainly (<see cref="Whole"/>, so a name none has is surely none),
/// and whether it runs straight through, no branch or loop in it (<see cref="Straight"/>, so a name added twice is surely
/// added twice).</summary>
public sealed record AppHostCode(IReadOnlyList<AppHostResource> Resources, IReadOnlyList<AppHostUse> Uses, bool Whole, bool Straight)
{
    public static AppHostCode None { get; } = new([], [], false, false);

    /// <summary>The references it gives, each from the resource whose chain or name <c>withReference</c> is called on to the
    /// resource it is given by the name it is kept in.</summary>
    public IReadOnlyList<AppHostReference> References { get; init; } = [];

    /// <summary>The resources whose environment it sets by hand (<c>withEnvironment</c>), which may give a service a
    /// connection string by a name no resource has.</summary>
    public IReadOnlySet<string> Environed { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Whether its resources and references are read whole: it is <see cref="Whole"/> and <see cref="Straight"/>, no
    /// two resources share a name, every <c>withReference</c> gives a resource by the name it is kept in and is called on
    /// one, and no other call but a wait is given a resource's name, so a reference it lacks surely is lacking.</summary>
    public bool Graphed { get; init; }

    /// <summary>The parameters it adds with no value of their own (<see cref="AppHostParameter"/>), none made optional.</summary>
    public IReadOnlyList<AppHostParameter> Parameters { get; init; } = [];
}

/// <summary>What is wrong with a name an AppHost writes: no resource has it (with those near it, nearest first), or, as
/// <paramref name="Problem"/> says, Aspire's rule refuses it or it is added twice (<see cref="AspireServices.AddedNameProblems"/>).</summary>
public sealed record AppHostFinding(TextRange At, string Name, IReadOnlyList<string> Near, Wording? Problem);

/// <summary>Passenger's own reading of an AppHost the aspire CLI runs in TypeScript or JavaScript, Python or Go, where a C#
/// AppHost's is the compiler's: its text read as tokens (strings, names, brackets; comments passed over), each call written
/// <c>receiver.method(…)</c> known by its generated SDK (.aspire/modules, <see cref="Sdk"/>) as one that adds a resource,
/// names one or adds a .NET project, and its arguments placed as the SDK declares its parameters. A name or path is read
/// only where written plainly, one string with no escape or interpolation.</summary>
public static partial class AppHostScripts
{
    /// <summary>The language an AppHost's file is in, by its extension; null for none of these.</summary>
    public static AppHostLanguage? LanguageOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".ts" or ".mts" or ".cts" or ".js" or ".mjs" or ".cjs" => AppHostLanguage.TypeScript,
        ".py" => AppHostLanguage.Python,
        ".go" => AppHostLanguage.Go,
        _ => null,
    };

    /// <summary>The generated SDK an AppHost's calls are read by, in its folder's .aspire/modules as the aspire CLI writes it
    /// for each language; null where none is there yet.</summary>
    public static string? SdkOf(string appHost)
    {
        string folder = Path.GetDirectoryName(appHost)!;
        string[] candidates = LanguageOf(appHost) switch
        {
            AppHostLanguage.TypeScript => [".aspire/modules/aspire.mts", ".aspire/modules/aspire.ts", ".modules/aspire.ts"],
            AppHostLanguage.Python => [".aspire/modules/aspire_app.py"],
            AppHostLanguage.Go => [".aspire/modules/aspire.go"],
            _ => [],
        };
        return candidates.Select(c => Path.Combine(folder, c)).FirstOrDefault(File.Exists);
    }

    /// <summary>Whether a file is one the aspire CLI generates as an AppHost's SDK (<see cref="SdkOf"/>).</summary>
    public static bool IsSdk(string path) =>
        Path.GetFileName(path) is "aspire.mts" or "aspire.ts" or "aspire_app.py" or "aspire.go" && Path.GetFileName(Path.GetDirectoryName(path)) is "modules" or ".modules";

    /// <summary>A method's name as every language's SDK spells it alike: lower case, no underscores (addRedis, add_redis and
    /// AddRedis are addredis).</summary>
    public static string Key(string method) => method.Replace("_", string.Empty, StringComparison.Ordinal).ToLowerInvariant();

    private static readonly string ResourceName = Key("resourceName");

    /// <summary>How each language's SDK begins a method's declaration, up to its parameters' bracket.</summary>
    private static Regex Declaration(AppHostLanguage language) => language switch
    {
        AppHostLanguage.Python => PythonDeclaration(),
        AppHostLanguage.Go => GoDeclaration(),
        _ => TypeScriptDeclaration(),
    };

    [GeneratedRegex(@"^\s+def\s+(?<m>[A-Za-z]\w*)\(", RegexOptions.CultureInvariant)]
    private static partial Regex PythonDeclaration();

    [GeneratedRegex(@"^func\s+\(\w+\s+\*?(?<t>\w+)\)\s+(?<m>[A-Z]\w*)\(", RegexOptions.CultureInvariant)]
    private static partial Regex GoDeclaration();

    /// <summary>Where a TypeScript or Python SDK begins a type, whose methods follow; a Go SDK's method names its own.</summary>
    [GeneratedRegex(@"^(?:export\s+)?(?:interface|class)\s+(?<t>[A-Za-z_]\w*)", RegexOptions.CultureInvariant)]
    private static partial Regex TypeDeclaration();

    /// <summary>The methods an SDK declares on a resource that gives a connection string, by their keys.</summary>
    private static readonly IReadOnlySet<string> ConnectionMethods = new HashSet<string>(StringComparer.Ordinal) { Key("withConnectionProperty"), Key("getConnectionProperty") };

    /// <summary>A type's name as each SDK's declarations and returns name it alike: its key (<see cref="Key"/>) without the
    /// pointer, the promise or the implementation an SDK writes around it (<c>*containerResource</c>,
    /// <c>ContainerResourcePromiseImpl</c> and <c>ContainerResource</c> are one).</summary>
    private static string TypeKey(string written)
    {
        string key = Key(new string([.. written.TrimStart('*', ' ').TakeWhile(c => char.IsLetterOrDigit(c) || c == '_')]));
        foreach (string suffix in (string[])["impl", "promise"])
        {
            key = key.EndsWith(suffix, StringComparison.Ordinal) ? key[..^suffix.Length] : key;
        }
        return key;
    }

    [GeneratedRegex(@"^\s+(?<m>[A-Za-z][\w$]*)\(", RegexOptions.CultureInvariant)]
    private static partial Regex TypeScriptDeclaration();

    /// <summary>A parameter's name at the start of its declaration, TypeScript's rest (...) aside.</summary>
    [GeneratedRegex(@"^(?:\.\.\.)?(?<n>[A-Za-z_$][\w$]*)", RegexOptions.CultureInvariant)]
    private static partial Regex ParameterName();

    /// <summary>What a generated SDK's text declares of its calls (<see cref="AppHostSdk"/>), each method's declaration read
    /// line by line: its name, its parameters and the type it returns. A call adds a resource where its first parameter is
    /// its name and it returns a resource; it names one by its parameter resourceName.</summary>
    public static AppHostSdk Sdk(AppHostLanguage language, string text)
    {
        Regex declaration = Declaration(language);
        Dictionary<string, SdkParameter> adders = new(StringComparer.Ordinal);
        Dictionary<string, SdkParameter> names = new(StringComparer.Ordinal);
        Dictionary<string, SdkParameter> projects = new(StringComparer.Ordinal);
        Dictionary<string, string> projectParameters = AspireServices.Calls.ToDictionary(c => Key(c.Method), c => Key(c.PathParameter), StringComparer.Ordinal);
        Dictionary<string, string> returns = new(StringComparer.Ordinal);
        HashSet<string> connecting = new(StringComparer.Ordinal);
        string? type = null;
        foreach (string line in text.Split('\n'))
        {
            if (language != AppHostLanguage.Go && TypeDeclaration().Match(line) is { Success: true } begun)
            {
                type = TypeKey(begun.Groups["t"].Value);
            }
            Match match = declaration.Match(line);
            if (match.Success && ConnectionMethods.Contains(Key(match.Groups["m"].Value))
                && (language == AppHostLanguage.Go ? TypeKey(match.Groups["t"].Value) : type) is { } connects)
            {
                connecting.Add(connects);
            }
            if (!match.Success || Signature(language, line, match.Index + match.Length - 1) is not ({ } parameters, { } returned))
            {
                continue;
            }
            string key = Key(match.Groups["m"].Value);
            if (key.StartsWith("add", StringComparison.Ordinal) && parameters is [{ } first, ..] && Key(first.Name) == "name" && first.Place == 0
                && returned.Contains("Resource", StringComparison.Ordinal))
            {
                adders.TryAdd(key, first);
                returns.TryAdd(key, TypeKey(returned));
            }
            if (parameters.FirstOrDefault(p => Key(p.Name) == ResourceName) is { Name: not null } named)
            {
                names.TryAdd(key, named);
            }
            if (projectParameters.TryGetValue(key, out string? path) && parameters.FirstOrDefault(p => Key(p.Name) == path) is { Name: not null } project)
            {
                projects.TryAdd(key, project);
            }
        }
        return new AppHostSdk(adders, names, projects) { Connecting = new HashSet<string>(returns.Where(r => connecting.Contains(r.Value)).Select(r => r.Key), StringComparer.Ordinal) };
    }

    /// <summary>A declaration's parameters (a method's receiver, Python's self, left out) and the type it returns, from the
    /// bracket that opens its parameters; null where the line does not hold them whole.</summary>
    private static (IReadOnlyList<SdkParameter> Parameters, string Returned)? Signature(AppHostLanguage language, string line, int open)
    {
        int depth = 0;
        int close = -1;
        for (int i = open; i < line.Length && close < 0; i++)
        {
            depth += line[i] switch { '(' => 1, ')' => -1, _ => 0 };
            close = depth == 0 ? i : -1;
        }
        if (close < 0)
        {
            return null;
        }
        string after = line[(close + 1)..].Trim();
        string returned = language switch
        {
            AppHostLanguage.Python => after.StartsWith("->", StringComparison.Ordinal) ? after[2..].Split(':')[0].Trim() : string.Empty,
            AppHostLanguage.Go => after.TrimEnd('{').Trim(),
            _ => after.StartsWith(':') ? after[1..].TrimEnd(';', '{').Trim() : string.Empty,
        };
        List<SdkParameter> parameters = [];
        int place = 0;
        bool named = false;
        foreach (string written in Split(line[(open + 1)..close]))
        {
            string trimmed = written.Trim();
            if (trimmed.Length == 0 || language == AppHostLanguage.Python && trimmed == "self")
            {
                continue;
            }
            if (language == AppHostLanguage.Python && trimmed.StartsWith('*'))
            {
                // A bare * or *args: what follows is given by name alone.
                named = true;
                continue;
            }
            Match name = ParameterName().Match(trimmed);
            if (name.Success)
            {
                parameters.Add(new SdkParameter(named ? -1 : place++, name.Groups["n"].Value));
            }
        }
        return (parameters, returned);
    }

    /// <summary>A parameter list's parameters, split at its commas outside brackets; TypeScript's arrow (=>) is no bracket.</summary>
    private static IEnumerable<string> Split(string list)
    {
        int depth = 0;
        int start = 0;
        for (int i = 0; i < list.Length; i++)
        {
            char c = list[i];
            if (c == '>' && i > 0 && list[i - 1] == '=')
            {
                continue;
            }
            depth += c switch { '(' or '[' or '{' or '<' => 1, ')' or ']' or '}' or '>' => -1, _ => 0 };
            if (c == ',' && depth == 0)
            {
                yield return list[start..i];
                start = i + 1;
            }
        }
        yield return list[start..];
    }

    /// <summary>A token of an AppHost's text: a name, a string (its value where written plainly, null otherwise, and whether its
    /// closing quote is there), or one character of punctuation.</summary>
    private readonly record struct Token(TokenKind Kind, int Start, int End, string? Value, bool Closed, int ContentStart, int ContentEnd)
    {
        public bool Is(char punctuation) => Kind == TokenKind.Punctuation && Value![0] == punctuation;
    }

    private enum TokenKind
    {
        Name,
        Text,
        Punctuation,
    }

    /// <summary>The words of each language by which a program branches or loops.</summary>
    private static readonly IReadOnlySet<string> Branching = new HashSet<string>(StringComparer.Ordinal) { "if", "else", "elif", "for", "while", "switch", "match", "case", "do" };

    /// <summary>An AppHost's text read by its SDK: the resources it adds by a name written plainly (with the name each is
    /// kept in), the names it gives calls that take one, the projects it adds by a path written plainly, the references it
    /// gives, the resources whose environment it sets and the parameters it adds with no value.</summary>
    public static AppHostCode Read(AppHostLanguage language, string text, AppHostSdk sdk)
    {
        List<Token> tokens = Tokens(language, text);
        List<AppHostResource> resources = [];
        List<AppHostUse> uses = [];
        bool whole = true;
        bool straight = !tokens.Any(t => t.Kind == TokenKind.Name && Branching.Contains(t.Value!) || t.Is('?') && language == AppHostLanguage.TypeScript);
        List<Call> calls = [.. Calls(tokens)];
        Dictionary<int, Call> opening = calls.ToDictionary(c => c.Open);
        Dictionary<int, Call> closing = [];
        foreach (Call call in calls.Where(c => c.Close < tokens.Count && tokens[c.Close].Is(')')))
        {
            closing.TryAdd(call.Close, call);
        }
        Dictionary<int, AppHostResource> addedBy = [];
        Dictionary<string, AppHostResource> kept = new(StringComparer.Ordinal);
        Dictionary<AppHostResource, (bool Valued, bool Secret)> parameters = [];
        foreach (Call call in calls)
        {
            if (sdk.Adders.TryGetValue(call.Key, out SdkParameter name))
            {
                if (call.Argument(name, tokens) is { Value: { } value, Closed: true } named)
                {
                    AppHostResource resource = new(value, TextRange.FromBounds(named.ContentStart, named.ContentEnd), call.Key);
                    if (sdk.Projects.TryGetValue(call.Key, out SdkParameter path) && call.Argument(path, tokens) is { Value: { } project, Closed: true } projected)
                    {
                        resource = resource with { Project = project, ProjectAt = TextRange.FromBounds(projected.ContentStart, projected.ContentEnd) };
                    }
                    if (Binding(tokens, call, opening, closing, text.Length) is ({ } variable, var bound))
                    {
                        resource = resource with { Variable = variable, Bound = bound };
                        kept[variable] = resource;
                    }
                    addedBy[call.Open] = resource;
                    resources.Add(resource);
                    if (call.Key == ParameterAdder)
                    {
                        parameters[resource] = ValueGiven(tokens, call, call.ArgumentAt(name, tokens));
                    }
                }
                else
                {
                    whole = false;
                }
            }
            // An empty name is one still to be typed.
            if (sdk.Names.TryGetValue(call.Key, out SdkParameter used) && call.Argument(used, tokens) is { Value: { Length: > 0 } usedName, Closed: true } use)
            {
                uses.Add(new AppHostUse(usedName, TextRange.FromBounds(use.ContentStart, use.ContentEnd)));
            }
        }

        AppHostResource? Of(Call call) => addedBy.TryGetValue(call.Open, out AppHostResource? added) ? added
            : call.Open < 3 ? null
            : tokens[call.Open - 3].Is(')') ? closing.TryGetValue(call.Open - 3, out Call? before) ? Of(before) : null
            : tokens[call.Open - 3].Kind == TokenKind.Name ? kept.GetValueOrDefault(tokens[call.Open - 3].Value!) : null;

        AppHostResource? KeptIn(int start, int end) => end - start == 1 && tokens[start].Kind == TokenKind.Name ? kept.GetValueOrDefault(tokens[start].Value!) : null;

        List<AppHostReference> references = [];
        HashSet<string> environed = new(StringComparer.Ordinal);
        Dictionary<AppHostResource, bool> optional = [];
        bool graphed = whole && straight && resources.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).All(g => g.Count() == 1);
        foreach (Call call in calls)
        {
            if (call.Key == References)
            {
                if (Of(call) is { } service && call.Arguments is [{ } first, ..] && KeptIn(first.Start, first.End) is { } target)
                {
                    references.Add(new AppHostReference(service.Name, target.Name));
                }
                else
                {
                    graphed = false;
                }
                continue;
            }
            if (call.Key.StartsWith(Waits, StringComparison.Ordinal))
            {
                continue;
            }
            // A resource given any other call may reach a service in a way not read here.
            if (call.Arguments.Any(a => KeptIn(a.Start, a.End) is not null))
            {
                graphed = false;
            }
            else if (call.Key.StartsWith(Environs, StringComparison.Ordinal) && Of(call) is { } environment)
            {
                environed.Add(environment.Name);
            }
            if ((call.Key == Optional || call.Key == Required) && Of(call) is { } parameter)
            {
                optional[parameter] = call.Key == Optional;
            }
        }
        return new AppHostCode(resources, uses, whole, straight)
        {
            References = references,
            Environed = environed,
            Graphed = graphed,
            Parameters = [.. parameters.Where(p => !p.Value.Valued && !optional.GetValueOrDefault(p.Key)).Select(p => new AppHostParameter(p.Key.Name, p.Key.At, p.Value.Secret))],
        };
    }

    /// <summary>The keys of the calls Passenger reads beside an SDK's adders: one that adds a parameter, a reference given, a
    /// wait (any of them), the environment set (any way), and a parameter made optional or required.</summary>
    private static readonly string ParameterAdder = Key("addParameter");

    private static readonly string References = Key("withReference");

    private static readonly string Waits = Key("waitFor");

    private static readonly string Environs = Key("withEnvironment");

    private static readonly string Optional = Key("asOptional");

    private static readonly string Required = Key("asRequired");

    /// <summary>The name an adding call's resource is kept in and the stretch of the statement that keeps it, where the call's
    /// chain is what a name is set to (<c>const api = await builder.addProject(…)</c>, Python's <c>api = …</c>, Go's
    /// <c>api := …</c>); null otherwise.</summary>
    private static (string Variable, TextRange Bound)? Binding(List<Token> tokens, Call call, Dictionary<int, Call> opening, Dictionary<int, Call> closing, int length)
    {
        int head = call.Open - 3;
        while (head >= 0 && tokens[head].Is(')') && closing.TryGetValue(head, out Call? before))
        {
            head = before.Open - 3;
        }
        if (head < 0 || tokens[head].Kind != TokenKind.Name)
        {
            return null;
        }
        int set = head - 1;
        if (set >= 0 && tokens[set] is { Kind: TokenKind.Name, Value: "await" })
        {
            set--;
        }
        if (set < 1 || !tokens[set].Is('=') || tokens[set - 1].Kind == TokenKind.Punctuation && !tokens[set - 1].Is(':'))
        {
            return null;
        }
        int name = tokens[set - 1].Is(':') ? set - 2 : set - 1;
        if (name < 0 || tokens[name].Kind != TokenKind.Name || name > 0 && tokens[name - 1].Is('.'))
        {
            return null;
        }
        int end = call.Close;
        while (end + 3 < tokens.Count && tokens[end + 1].Is('.') && tokens[end + 2].Kind == TokenKind.Name && opening.TryGetValue(end + 3, out Call? next)
            && next.Close < tokens.Count)
        {
            end = next.Close;
        }
        int until = end >= tokens.Count ? length : end + 1 < tokens.Count && tokens[end + 1].Is(';') ? tokens[end + 1].End : tokens[end].End;
        return (tokens[name].Value!, TextRange.FromBounds(tokens[name].Start, until));
    }

    /// <summary>Whether a call that adds a parameter gives it a value of its own (a value written in its place, or a value
    /// member or keyword among its options), and whether it makes it a secret (<c>secret: true</c>, <c>secret=True</c>);
    /// the name's argument, at <paramref name="named"/>, passed over.</summary>
    private static (bool Valued, bool Secret) ValueGiven(List<Token> tokens, Call call, int named)
    {
        bool valued = false;
        bool secret = false;
        foreach ((int start, int end, string? keyword) in call.Arguments.Where(a => a.Start != named))
        {
            if (keyword is not null)
            {
                valued |= Key(keyword) == "value";
                secret |= Key(keyword) == "secret" && tokens[start].Value is "True" or "true";
                continue;
            }
            valued |= end - start == 1 && tokens[start].Kind == TokenKind.Text;
            for (int i = start; i + 1 < end; i++)
            {
                if (tokens[i].Kind == TokenKind.Name && tokens[i + 1].Is(':'))
                {
                    valued |= Key(tokens[i].Value!) == "value";
                    secret |= Key(tokens[i].Value!) == "secret" && i + 2 < end && tokens[i + 2].Value is "true";
                }
            }
        }
        return (valued, secret);
    }

    /// <summary>The line an AppHost takes to give <paramref name="service"/> a reference to <paramref name="target"/>, in its
    /// language, after the later of the statements that keep each (<see cref="AppHostResource.Variable"/>): where it goes and
    /// its text, a line break and the later statement's indentation first; null where either is not kept in a name.</summary>
    public static (int At, string Text)? ReferenceLine(AppHostLanguage language, string text, AppHostCode code, string service, string target)
    {
        if (code.Resources.FirstOrDefault(r => r.Name == service) is not { Variable: { } given } giving
            || code.Resources.FirstOrDefault(r => r.Name == target) is not { Variable: { } taken } referenced)
        {
            return null;
        }
        AppHostResource later = giving.Bound.End >= referenced.Bound.End ? giving : referenced;
        string call = language == AppHostLanguage.TypeScript ? $"await {given}.{ReferenceCall(language)}({taken});" : $"{given}.{ReferenceCall(language)}({taken})";
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return (TextNavigation.LineEnd(text, later.Bound.End), newline + TextNavigation.IndentOf(text, later.Bound.Start) + call);
    }

    /// <summary>The name a resource's reference is called by in an AppHost's language, as its fix and its warning write it.</summary>
    public static string ReferenceCall(AppHostLanguage? language) => language switch
    {
        AppHostLanguage.Python => "with_reference",
        AppHostLanguage.TypeScript => "withReference",
        _ => "WithReference",
    };

    /// <summary>The name a resource's reference is called by in an AppHost: in its language for one of another language, else
    /// C#'s, for a C# AppHost's file or none (<paramref name="appHost"/> null).</summary>
    public static string ReferenceCallOf(string? appHost) => ReferenceCall(appHost is null ? null : LanguageOf(appHost));

    /// <summary>Where an AppHost writes a resource's name, to rename it: where it adds it, and each name given a call that
    /// takes one that is it, letter case aside, in the order of their places.</summary>
    public static IReadOnlyList<TextRange> NamePlaces(AppHostCode code, string name) =>
        [.. code.Resources.Where(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)).Select(r => r.At)
            .Concat(code.Uses.Where(u => string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase)).Select(u => u.At)).OrderBy(r => r.Start)];

    /// <summary>What is wrong with the names an AppHost writes, in the order of their places: a name given where a resource's
    /// is taken that no resource has (only where every resource is named plainly), a name added twice (only where the AppHost
    /// runs straight through) and a name Aspire's rule refuses.</summary>
    public static IReadOnlyList<AppHostFinding> Findings(AppHostCode code)
    {
        IReadOnlyList<Wording?> problems = AspireServices.AddedNameProblems([.. code.Resources.Select(r => (r.Name, code.Straight))]);
        List<AppHostFinding> found = [.. code.Resources.Zip(problems).Where(added => added.Second is not null)
            .Select(added => new AppHostFinding(added.First.At, added.First.Name, [], added.Second))];
        if (code.Whole)
        {
            HashSet<string> added = new(code.Resources.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            foreach (AppHostUse use in code.Uses.Where(u => !added.Contains(u.Name)))
            {
                found.Add(new AppHostFinding(use.At, use.Name, Spelling.Near(use.Name, code.Resources.Select(r => r.Name)), null));
            }
        }
        return [.. found.OrderBy(f => f.At.Start)];
    }

    /// <summary>The stretch of a string an offset is in where that string is given a call that takes a resource's name, or
    /// one that adds a resource, from its opening quote's end to its closing quote (the line's end while it has none), and
    /// which; null elsewhere. Read as the caret stands, so a string still being typed counts.</summary>
    public static (TextRange Content, bool Adds)? NameAt(AppHostLanguage language, string text, AppHostSdk sdk, int offset)
    {
        List<Token> tokens = Tokens(language, text);
        int at = tokens.FindIndex(t => t.Kind == TokenKind.Text && t.ContentStart <= offset && offset <= t.ContentEnd);
        if (at < 0)
        {
            return null;
        }
        foreach (Call call in Calls(tokens))
        {
            if (call.Open < at && at < call.Close)
            {
                foreach ((IReadOnlyDictionary<string, SdkParameter> calls, bool adds) in new[] { (sdk.Names, false), (sdk.Adders, true) })
                {
                    if (calls.TryGetValue(call.Key, out SdkParameter parameter) && call.ArgumentAt(parameter, tokens) == at)
                    {
                        return (TextRange.FromBounds(tokens[at].ContentStart, tokens[at].ContentEnd), adds);
                    }
                }
            }
        }
        return null;
    }

    /// <summary>A call written <c>receiver.method(…)</c>: its key, its brackets' tokens (the closing one past the last token
    /// where it is not closed yet) and each argument's first token and the token past its end, with the name Python gives it by.</summary>
    private sealed record Call(string Key, int Open, int Close, IReadOnlyList<(int Start, int End, string? Keyword)> Arguments)
    {
        /// <summary>The string an argument is where it is that one token, the parameter given by its name or else its place.</summary>
        public Token? Argument(SdkParameter parameter, List<Token> tokens)
        {
            int at = ArgumentAt(parameter, tokens);
            return at >= 0 ? tokens[at] : null;
        }

        public int ArgumentAt(SdkParameter parameter, List<Token> tokens)
        {
            string wanted = AppHostScripts.Key(parameter.Name);
            (int Start, int End, string? Keyword)? given = null;
            if (Arguments.FirstOrDefault(a => a.Keyword is { } keyword && AppHostScripts.Key(keyword) == wanted) is { Keyword: not null } byName)
            {
                given = byName;
            }
            else if (parameter.Place >= 0 && parameter.Place < Arguments.Count && Arguments[parameter.Place].Keyword is null)
            {
                given = Arguments[parameter.Place];
            }
            // A string still being typed has no closing quote, so what follows it is read into its argument.
            return given is { } argument && tokens[argument.Start].Kind == TokenKind.Text && (argument.End == argument.Start + 1 || !tokens[argument.Start].Closed)
                ? argument.Start : -1;
        }
    }

    /// <summary>Every call of a text's tokens written <c>receiver.method(…)</c>, each argument split at its commas outside
    /// brackets; a Python argument <c>name=value</c> given by its name.</summary>
    private static IEnumerable<Call> Calls(List<Token> tokens)
    {
        for (int i = 2; i < tokens.Count; i++)
        {
            if (!tokens[i].Is('(') || tokens[i - 1].Kind != TokenKind.Name || !tokens[i - 2].Is('.'))
            {
                continue;
            }
            List<(int, int, string?)> arguments = [];
            int depth = 0;
            int start = i + 1;
            int close = tokens.Count;
            for (int j = i + 1; j < tokens.Count; j++)
            {
                Token token = tokens[j];
                if (token.Kind == TokenKind.Punctuation && depth == 0 && (token.Is(',') || token.Is(')')))
                {
                    if (j > start)
                    {
                        arguments.Add(Argument(tokens, start, j));
                    }
                    start = j + 1;
                    if (token.Is(')'))
                    {
                        close = j;
                        break;
                    }
                    continue;
                }
                depth += token.Kind != TokenKind.Punctuation ? 0 : token.Value![0] switch { '(' or '[' or '{' => 1, ')' or ']' or '}' => -1, _ => 0 };
                if (depth < 0)
                {
                    close = j;
                    break;
                }
            }
            if (close == tokens.Count && start < tokens.Count)
            {
                arguments.Add(Argument(tokens, start, tokens.Count));
            }
            yield return new Call(Key(tokens[i - 1].Value!), i, close, arguments);
        }
    }

    /// <summary>An argument's tokens, the name Python gives it by (<c>name=value</c>) taken off its value.</summary>
    private static (int, int, string?) Argument(List<Token> tokens, int start, int end) =>
        end - start >= 3 && tokens[start].Kind == TokenKind.Name && tokens[start + 1].Is('=') && !(start + 2 < end && tokens[start + 2].Is('='))
            ? (start + 2, end, tokens[start].Value)
            : (start, end, null);

    /// <summary>A text's tokens in its language: names, strings and punctuation, comments and white space passed over. A string
    /// with no closing quote ends with its line (a raw or template string with the text).</summary>
    private static List<Token> Tokens(AppHostLanguage language, string text)
    {
        List<Token> tokens = [];
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (language == AppHostLanguage.Python ? c == '#' : c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                i = TextNavigation.LineEnd(text, i);
            }
            else if (language != AppHostLanguage.Python && c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 2;
            }
            else if (StringAt(language, text, i) is { } quoted)
            {
                tokens.Add(quoted);
                i = quoted.End;
            }
            else if (char.IsLetter(c) || c is '_' or '$')
            {
                int start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or '$'))
                {
                    i++;
                }
                tokens.Add(new Token(TokenKind.Name, start, i, text[start..i], true, start, i));
            }
            else
            {
                tokens.Add(new Token(TokenKind.Punctuation, i, i + 1, text[i].ToString(), true, i, i + 1));
                i++;
            }
        }
        return tokens;
    }

    /// <summary>The string that begins at an offset, its prefix (Python's r, f, b) and quotes read as its language writes them;
    /// null where none begins there. Its value is null where it is not written plainly: an escape, an interpolation (a
    /// template's <c>${</c>, an f-string's brace), or a Go rune.</summary>
    private static Token? StringAt(AppHostLanguage language, string text, int at)
    {
        int quote = at;
        string prefix = string.Empty;
        if (language == AppHostLanguage.Python)
        {
            while (quote < text.Length && quote - at < 2 && char.IsLetter(text[quote]) && "rRbBfFuU".Contains(text[quote], StringComparison.Ordinal))
            {
                quote++;
            }
            prefix = text[at..quote].ToLowerInvariant();
            if (quote > at && (at > 0 && (char.IsLetterOrDigit(text[at - 1]) || text[at - 1] == '_')))
            {
                return null;
            }
        }
        if (quote >= text.Length || text[quote] is not ('"' or '\'' or '`'))
        {
            return null;
        }
        char mark = text[quote];
        if (mark == '`' && language == AppHostLanguage.Python)
        {
            return null;
        }
        int width = language == AppHostLanguage.Python && quote + 2 < text.Length && text[quote + 1] == mark && text[quote + 2] == mark ? 3 : 1;
        bool multiline = width == 3 || mark == '`';
        bool raw = prefix.Contains('r') || language == AppHostLanguage.Go && mark == '`';
        bool plain = !(language == AppHostLanguage.Go && mark == '\'') && !prefix.Contains('b');
        int content = quote + width;
        int i = content;
        while (i < text.Length)
        {
            char c = text[i];
            if (!multiline && c is '\n' or '\r')
            {
                return new Token(TokenKind.Text, at, i, null, false, content, i);
            }
            if (c == '\\' && !raw)
            {
                plain = false;
                i += 2;
                continue;
            }
            if (mark == '`' && language == AppHostLanguage.TypeScript && c == '$' && i + 1 < text.Length && text[i + 1] == '{'
                || prefix.Contains('f') && c is '{' or '}')
            {
                plain = false;
            }
            if (c == mark && (width == 1 || i + 2 < text.Length && text[i + 1] == mark && text[i + 2] == mark))
            {
                return new Token(TokenKind.Text, at, i + width, plain ? text[content..i] : null, true, content, i);
            }
            i++;
        }
        return new Token(TokenKind.Text, at, text.Length, null, false, content, text.Length);
    }
}
