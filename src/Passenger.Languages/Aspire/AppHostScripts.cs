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
}

/// <summary>A resource an AppHost adds by a name written plainly: the name, the stretch of it between its quotes, the key of
/// the call (<see cref="AppHostScripts.Key"/>), and for a .NET project the path written plainly and its stretch.</summary>
public sealed record AppHostResource(string Name, TextRange At, string Call)
{
    public string? Project { get; init; }

    public TextRange ProjectAt { get; init; }
}

/// <summary>Where an AppHost names a resource, by a name written plainly in a call that takes one, and the stretch of it.</summary>
public readonly record struct AppHostUse(string Name, TextRange At);

/// <summary>An AppHost of another language as Passenger reads it (<see cref="AppHostScripts.Read"/>): its resources, where it
/// names one, whether every call that adds one names it plainly (<see cref="Whole"/>, so a name none has is surely none),
/// and whether it runs straight through, no branch or loop in it (<see cref="Straight"/>, so a name added twice is surely
/// added twice).</summary>
public sealed record AppHostCode(IReadOnlyList<AppHostResource> Resources, IReadOnlyList<AppHostUse> Uses, bool Whole, bool Straight)
{
    public static AppHostCode None { get; } = new([], [], false, false);
}

/// <summary>What is wrong with a name an AppHost writes: no resource has it (with those near it, nearest first), it is
/// added twice, or Aspire's rule refuses it (<see cref="AspireServices.ResourceNameProblem"/>).</summary>
public sealed record AppHostFinding(TextRange At, string Name, IReadOnlyList<string> Near, bool Twice, Wording? Refused);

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

    [GeneratedRegex(@"^func\s+\(\w+\s+\*?\w+\)\s+(?<m>[A-Z]\w*)\(", RegexOptions.CultureInvariant)]
    private static partial Regex GoDeclaration();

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
        foreach (string line in text.Split('\n'))
        {
            Match match = declaration.Match(line);
            if (!match.Success || Signature(language, line, match.Index + match.Length - 1) is not ({ } parameters, { } returned))
            {
                continue;
            }
            string key = Key(match.Groups["m"].Value);
            if (key.StartsWith("add", StringComparison.Ordinal) && parameters is [{ } first, ..] && Key(first.Name) == "name" && first.Place == 0
                && returned.Contains("Resource", StringComparison.Ordinal))
            {
                adders.TryAdd(key, first);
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
        return new AppHostSdk(adders, names, projects);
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

    /// <summary>An AppHost's text read by its SDK: the resources it adds by a name written plainly, the names it gives calls
    /// that take one, and the projects it adds by a path written plainly.</summary>
    public static AppHostCode Read(AppHostLanguage language, string text, AppHostSdk sdk)
    {
        List<Token> tokens = Tokens(language, text);
        List<AppHostResource> resources = [];
        List<AppHostUse> uses = [];
        bool whole = true;
        bool straight = !tokens.Any(t => t.Kind == TokenKind.Name && Branching.Contains(t.Value!) || t.Is('?') && language == AppHostLanguage.TypeScript);
        foreach (Call call in Calls(tokens))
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
                    resources.Add(resource);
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
        return new AppHostCode(resources, uses, whole, straight);
    }

    /// <summary>What is wrong with the names an AppHost writes, in the order of their places: a name given where a resource's
    /// is taken that no resource has (only where every resource is named plainly), a name added twice (only where the AppHost
    /// runs straight through) and a name Aspire's rule refuses.</summary>
    public static IReadOnlyList<AppHostFinding> Findings(AppHostCode code)
    {
        List<AppHostFinding> found = [];
        HashSet<string> added = new(StringComparer.OrdinalIgnoreCase);
        foreach (AppHostResource resource in code.Resources)
        {
            bool first = added.Add(resource.Name);
            if (AspireServices.ResourceNameProblem(resource.Name) is { } refused)
            {
                found.Add(new AppHostFinding(resource.At, resource.Name, [], false, refused));
            }
            else if (!first && code.Straight)
            {
                found.Add(new AppHostFinding(resource.At, resource.Name, [], true, null));
            }
        }
        if (code.Whole)
        {
            foreach (AppHostUse use in code.Uses.Where(u => !added.Contains(u.Name)))
            {
                found.Add(new AppHostFinding(use.At, use.Name, Spelling.Near(use.Name, code.Resources.Select(r => r.Name)), false, null));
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
