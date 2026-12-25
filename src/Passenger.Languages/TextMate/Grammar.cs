using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Passenger.Editor;
using Tint;
using Tint.Loading;

namespace Passenger.Languages.TextMate;

/// <summary>A language's TextMate grammar (VS Code's, or Razor's and C#'s from dotnet/roslyn, carried in this assembly
/// under <c>TextMate/Grammars</c>) with the grammars it embeds, in a registry of its own. Documents of this scope
/// share a tokenizer, whose mutable scratch buffers and scanners are protected by <see cref="Gate"/>, and one for long
/// lines behind <see cref="LongGate"/>. Different scopes use separate registries and tokenizers.</summary>
internal sealed class Grammar
{
    private static readonly Dictionary<string, Lazy<Grammar>> Loaded = [];

    /// <summary>The theme every registry shares: each rule's foreground is the kind it colours, as #0000NN.</summary>
    private static readonly string Theme = ThemeText();

    /// <summary>What the kinds of Mermaid diagram the carried grammar has no rules for share: the kind's word, a title, a
    /// section, strings, lines and numbers.</summary>
    private const string OtherMermaidDiagrams = """
        {
          "begin": "^\\s*((?:agentflow|cynefin|ishikawa|railroad(?:-(?:abnf|ebnf|peg))?|swimlane|treeView|usecase|venn|wardley)-beta|(?:block|packet|radar|sankey|treemap)(?:-beta)?|eventmodeling|info|kanban|timeline|zenuml)\\b",
          "beginCaptures": { "1": { "name": "keyword.control.mermaid" } },
          "end": "(^|\\G)(?=\\s*[:`~]{3,}\\s*$)",
          "patterns": [
            { "match": "%%.*", "name": "comment" },
            {
              "match": "^\\s*(title|accTitle|accDescr|section)\\b\\s*(:)?\\s*(.*)",
              "captures": { "1": { "name": "keyword.control.mermaid" }, "2": { "name": "keyword.control.mermaid" }, "3": { "name": "string" } }
            },
            { "match": "^\\s*(?:axis|classDef|class|columns|curve|end|set|style|union)\\b", "name": "keyword.control.mermaid" },
            { "match": "\"(?:\\\\.|[^\"\\\\])*\"", "name": "string.quoted.double.mermaid" },
            { "match": "<?(?:-{2,}|={2,}|-\\.{1,3}-)>?", "name": "keyword.control.mermaid" },
            { "match": "\\b\\d+(?:\\.\\d+)?\\b", "name": "constant.numeric.mermaid" }
          ]
        }
        """;

    private readonly Lazy<(GrammarRegistry Registry, Tint.Theme Theme)> compiled;
    private readonly Lazy<(Tokenizer Rules, StateStack FirstLineEnd)> rules;
    private readonly Lazy<Tokenizer> longRules;
    private TokenKind[] kinds = [];

    private Grammar(string scope, Tags tags, Members members)
    {
        Tags = tags;
        Members = members;
        compiled = new(() => Load(scope), LazyThreadSafetyMode.ExecutionAndPublication);
        rules = new(() =>
        {
            Tokenizer tokenizer = compiled.Value.Registry.CreateTokenizer(scope, compiled.Value.Theme);
            _ = tokenizer.TokenizeLineEncoded([], StateStack.Initial, out StateStack firstLineEnd);
            return (tokenizer, firstLineEnd);
        }, LazyThreadSafetyMode.ExecutionAndPublication);
        longRules = new(() => compiled.Value.Registry.CreateTokenizer(scope, compiled.Value.Theme), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>A language's grammar, made once and shared by every file of every language it colours.</summary>
    public static Grammar For(GrammarFile file)
    {
        lock (Loaded)
        {
            if (!Loaded.TryGetValue(file.Scope, out Lazy<Grammar>? grammar))
            {
                Loaded[file.Scope] = grammar = new Lazy<Grammar>(() => new Grammar(file.Scope, file.Tags, file.Members));
            }
            return grammar.Value;
        }
    }

    /// <summary>Held around everything done with <see cref="Rules"/>.</summary>
    public object Gate { get; } = new();

    public Tags Tags { get; }

    public Members Members { get; }

    /// <summary>The compiled rules, loaded on first use (off the UI thread: a grammar is read and its includes with it).</summary>
    public Tokenizer Rules => rules.Value.Rules;

    /// <summary>The state an empty first line ends in: the grammar's root rule open, and any rule it opens at a text's
    /// start (YAML's version), as a first line that leaves nothing of its own open ends; never <see cref="StateStack.Initial"/>,
    /// which reads the line after it as a text's first.</summary>
    public StateStack FirstLineEnd => rules.Value.FirstLineEnd;

    /// <summary>Held around everything done with <see cref="LongRules"/>.</summary>
    public object LongGate { get; } = new();

    /// <summary>The same rules in a tokenizer of their own, for lines too long to colour, so reading one holds no other
    /// file's lines behind <see cref="Gate"/>.</summary>
    public Tokenizer LongRules => longRules.Value;

    /// <summary>Whether <see cref="LongRules"/> has read a line's start, its first patterns parsed; set under <see cref="LongGate"/>.</summary>
    public bool LongRulesWarm { get; set; }

    /// <summary>The kind a token's foreground colour id stands for.</summary>
    public TokenKind KindOf(int foreground) => foreground < kinds.Length ? kinds[foreground] : TokenKind.Text;

    [VerbatimWords("a table or grammar the app carries gone, which only a broken build reaches and a bug report reads")]
    private (GrammarRegistry Registry, Tint.Theme Theme) Load(string scope)
    {
        GrammarRegistry registry = new();
        HashSet<string> loaded = new(StringComparer.Ordinal);
        Add(scope);
        using MemoryStream themeStream = new(Encoding.UTF8.GetBytes(Theme));
        Tint.Theme theme = Tint.Theme.FromSource(ThemeLoader.Load(themeStream));
        kinds = new TokenKind[theme.ColorMap.Count];
        for (int id = 1; id < kinds.Length; id++)
        {
            string colour = theme.ColorMap.GetColor(id);
            int value = int.Parse(colour.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            kinds[id] = Enum.IsDefined((TokenKind)value) ? (TokenKind)value : TokenKind.Text;
        }
        return (registry, theme);

        void Add(string name)
        {
            if (!loaded.Add(name) || Language.GrammarFileOf(name) is not { } file)
            {
                return;
            }
            using Stream resource = Resource(file);
            JsonNode node = JsonNode.Parse(resource) ?? throw new InvalidOperationException($"Empty grammar {file}");
            Tidy(node);
            // A grammar embedded under another scope than its own (Markdown's jsonc blocks read by JSON's) is registered as that scope.
            node["scopeName"] = name;
            if (name.StartsWith("source.yaml", StringComparison.Ordinal))
            {
                KeysAreKeys(node);
            }
            else if (name == "source.shell")
            {
                HeredocsEndAlone(node);
            }
            else if (name == "source.cs")
            {
                RawStringsEndAsOpened(node);
            }
            else if (name == "source.python")
            {
                StringsEndAsPythonEndsThem(node);
            }
            else if (name == "text.html.markdown")
            {
                EmbedMermaidInMarkdown(node);
            }
            else if (name == "source.mermaid")
            {
                MermaidDirectivesAndComments(node);
            }
            LoadedGrammar grammar = GrammarLoader.Load(Encoding.UTF8.GetBytes(node.ToJsonString()).AsSpan());
            registry.Add(grammar);
            foreach (string dependency in grammar.Info.Dependencies)
            {
                Add(dependency);
            }
        }
    }

    private static string ThemeText()
    {
        StringBuilder json = new("{\"name\":\"Passenger\",\"settings\":[{\"settings\":{\"foreground\":\"#000000\"}}");
        foreach ((string selector, TokenKind kind) in ScopeColours.Rules)
        {
            json.Append(CultureInfo.InvariantCulture, $",{{\"scope\":\"{selector}\",\"settings\":{{\"foreground\":\"#{(int)kind:X6}\"}}}}");
        }
        return json.Append("]}").ToString();
    }

    [VerbatimWords("a table or grammar the app carries gone, which only a broken build reaches and a bug report reads")]
    private static Stream Resource(string file) =>
        typeof(Grammar).Assembly.GetManifestResourceStream($"Grammars/{file}") ?? throw new InvalidOperationException($"No grammar {file} in {typeof(Grammar).Assembly.GetName().Name}");

    /// <summary>A plain key that reads as a typed scalar (on, true, null, 200) is a key, in a block mapping and a flow
    /// mapping (<c>{ on: 1 }</c>) alike, in each YAML version's grammar: a key's rule reads no implicit type.</summary>
    private static void KeysAreKeys(JsonNode? node)
    {
        if (node is JsonObject rule)
        {
            if (rule["name"]?.GetValue<string>() is { } scopes && scopes.Contains("entity.name.tag.yaml", StringComparison.Ordinal)
                && rule["patterns"] is JsonArray patterns)
            {
                for (int i = patterns.Count - 1; i >= 0; i--)
                {
                    if (patterns[i] is JsonObject include && include["include"]?.GetValue<string>() is { } named
                        && named[(named.IndexOf('#', StringComparison.Ordinal) + 1)..].StartsWith("tag-implicit-plain", StringComparison.Ordinal))
                    {
                        patterns.RemoveAt(i);
                    }
                }
            }
            foreach ((string _, JsonNode? value) in rule)
            {
                KeysAreKeys(value);
            }
        }
        else if (node is JsonArray list)
        {
            foreach (JsonNode? item in list)
            {
                KeysAreKeys(item);
            }
        }
    }

    /// <summary>A heredoc ends only at a line that is its delimiter alone (after tabs for <c>&lt;&lt;-</c>), as bash ends
    /// one: never at a line that starts with the delimiter and goes on (<c>END suffix</c>).</summary>
    private static void HeredocsEndAlone(JsonNode grammar)
    {
        if (grammar["repository"]?["heredoc"]?["patterns"] is not JsonArray rules)
        {
            return;
        }
        EndsReplaced(rules, @"(?=\s|;|&|$)", "$");
    }

    /// <summary>Each rule's end pattern in a list with a part of it written anew.</summary>
    private static void EndsReplaced(JsonArray rules, string part, string with)
    {
        foreach (JsonObject rule in rules.OfType<JsonObject>())
        {
            if (rule["end"]?.GetValue<string>() is { } end)
            {
                rule["end"] = end.Replace(part, with, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>A C# raw string opened with five or more quotes (three or more after three dollars) ends at a run of as
    /// many quotes as it opened with, as C# ends one, never at a shorter run inside it.</summary>
    private static void RawStringsEndAsOpened(JsonNode grammar)
    {
        if (grammar["repository"] is not JsonObject repository)
        {
            return;
        }
        foreach (JsonObject rule in repository.Select(entry => entry.Value).OfType<JsonObject>())
        {
            if (rule["begin"]?.GetValue<string>() is { } begin && rule["end"]?.GetValue<string>() is { Length: > 1 } end
                && end[^1] == '+' && end[..^1].All(c => c == '"') && begin.EndsWith(end, StringComparison.Ordinal))
            {
                rule["begin"] = $"{begin[..^end.Length]}({end})";
                rule["end"] = @"\1";
            }
        }
    }

    /// <summary>A Python string ends where Python ends it, whatever its text holds. An f-string field's format spec is text up
    /// to the field's closing brace, its quotes and brackets opening nothing; a comment in a field over lines of a triple-quoted
    /// f-string hides what it says; a statement's opening string runs on past a backslash ending its line, as any other does.</summary>
    private static void StringsEndAsPythonEndsThem(JsonNode grammar)
    {
        if (grammar["repository"] is not JsonObject repository)
        {
            return;
        }
        foreach (string spec in (string[])["fstring-terminator-single-tail", "fstring-terminator-multi-tail"])
        {
            if (repository[spec] is JsonObject rule && rule["begin"]?.GetValue<string>() is { } begin)
            {
                rule["begin"] = begin.Replace("(?=.*?{)", string.Empty, StringComparison.Ordinal);
            }
        }
        if (repository["fstring-multi-brace"]?["patterns"] is JsonArray field)
        {
            field.Add(new JsonObject { ["include"] = "#comments-base" });
        }
        if (repository["docstring"]?["patterns"] is JsonArray openings)
        {
            EndsReplaced(openings, @"|(\n)", @"|((?<!\\)\n)");
        }
    }

    /// <summary>Markdown's fenced <c>mermaid</c> and <c>mmd</c> blocks embed <c>source.mermaid</c> alongside its other
    /// embedded blocks.</summary>
    private static void EmbedMermaidInMarkdown(JsonNode grammar)
    {
        if (grammar["repository"] is not JsonObject repository
            || repository["fenced_code_block_yaml"]?.DeepClone() is not JsonObject rule
            || rule["begin"]?.GetValue<string>() is not { } begin
            || rule["patterns"]?[0] is not JsonObject body
            || repository["fenced_code_block"]?["patterns"] is not JsonArray blocks)
        {
            return;
        }
        rule["begin"] = begin.Replace("yaml|yml", "mermaid|mmd", StringComparison.Ordinal);
        body["contentName"] = "meta.embedded.block.mermaid";
        body["patterns"] = new JsonArray(new JsonObject { ["include"] = "source.mermaid" });
        repository["fenced_code_block_mermaid"] = rule;
        blocks.Insert(0, new JsonObject { ["include"] = "#fenced_code_block_mermaid" });
    }

    /// <summary>Mermaid starts directly in its diagram rules: <c>%%{...}%%</c> directives and <c>%%</c> comments before and
    /// inside every diagram, front matter before one read as YAML, and the kinds of diagram the grammar has no rules for
    /// read by the nearest it has (<c>C4Context</c>) or by what all share (<see cref="OtherMermaidDiagrams"/>).</summary>
    private static void MermaidDirectivesAndComments(JsonNode grammar)
    {
        grammar["patterns"] = new JsonArray(new JsonObject { ["include"] = "#mermaid" });
        if (grammar["repository"] is not JsonObject repository
            || repository["mermaid"]?["patterns"] is not JsonArray diagrams)
        {
            return;
        }
        repository["directive"] = JsonNode.Parse("""
        {
          "begin": "%%\\{",
          "end": "\\}%%",
          "name": "meta.preprocessor.mermaid",
          "patterns": [
            { "match": "\\b(init|wrap)\\b(?=\\s*:)", "name": "keyword.control.directive.mermaid" },
            { "match": "\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*'", "name": "string.quoted.mermaid" },
            { "match": "\\b(?:true|false|null)\\b", "name": "constant.language.mermaid" },
            { "match": "-?\\b\\d+(?:\\.\\d+)?\\b", "name": "constant.numeric.mermaid" }
          ]
        }
        """);
        foreach (JsonObject diagram in diagrams.OfType<JsonObject>())
        {
            if (diagram["begin"]?.GetValue<string>() is { } begin)
            {
                diagram["begin"] = begin.Replace("(C4Container)", "(C4Container|C4Context)", StringComparison.Ordinal);
            }
        }
        diagrams.Add(JsonNode.Parse(OtherMermaidDiagrams));
        foreach (JsonArray rules in diagrams.OfType<JsonObject>().Select(d => d["patterns"]).OfType<JsonArray>())
        {
            rules.Insert(0, new JsonObject { ["include"] = "#directive" });
        }
        diagrams.Insert(0, new JsonObject { ["match"] = "%%.*", ["name"] = "comment.line.percentage.mermaid" });
        diagrams.Insert(0, new JsonObject { ["include"] = "#directive" });
        diagrams.Insert(0, JsonNode.Parse("""
        {
          "begin": "^\\s*---\\s*$",
          "end": "^\\s*---\\s*$",
          "patterns": [{ "begin": "^(?!\\s*---\\s*$)", "while": "^(?!\\s*---\\s*$)", "patterns": [{ "include": "source.yaml" }] }]
        }
        """));
    }

    /// <summary>Preserves Passenger's handling of malformed captures and open-ended begins. The source assets stay unchanged.</summary>
    private static void Tidy(JsonNode? node)
    {
        if (node is JsonObject rule)
        {
            if (rule.ContainsKey("begin") && !rule.ContainsKey("end") && !rule.ContainsKey("while"))
            {
                rule["end"] = "\uFFFF";
            }
            foreach ((string key, JsonNode? value) in rule)
            {
                if (key is "captures" or "beginCaptures" or "endCaptures" or "whileCaptures" && value is JsonObject captures)
                {
                    foreach (string capture in captures.Where(c => c.Value is not JsonObject).Select(c => c.Key).ToList())
                    {
                        captures.Remove(capture);
                    }
                }
                Tidy(value);
            }
        }
        else if (node is JsonArray list)
        {
            foreach (JsonNode? item in list)
            {
                Tidy(item);
            }
        }
    }
}

/// <summary>A grammar carried here: the scope it names, its file under <c>TextMate/Grammars</c>, how its tags pair and what
/// tells its members.</summary>
internal sealed record GrammarFile(string Scope, string File, Tags Tags = Tags.None, Members Members = Members.Untold);

/// <summary>Whether a language's tags pair, and how: HTML's void elements (<c>br</c>, <c>img</c>) never close.</summary>
internal enum Tags
{
    None,
    Xml,
    Html,
}

/// <summary>What of a grammar's reading tells that a member's declaration begins on a line (<see cref="IMemberTeller"/>).</summary>
internal enum Members
{
    /// <summary>Nothing: the language's folds do, where they know.</summary>
    Untold,

    /// <summary>The scopes the line opens: a function's, a method's, a variable's or field's arrow function's (JavaScript's
    /// and TypeScript's).</summary>
    Scopes,

    /// <summary>The words it begins with: <c>def</c>, <c>async def</c>.</summary>
    Python,

    /// <summary>The words it begins with, after its annotations: <c>func</c>, <c>static func</c>, <c>var</c> (a property's
    /// with its accessors under it).</summary>
    GDScript,
}
