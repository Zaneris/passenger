using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.Markup;
using Passenger.Languages.TextMate;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>What answers for a language's files beyond the editor: the C# language server (C#, Razor and Visual Basic),
/// Passenger's XAML, an MSBuild evaluation, one of the web languages' servers, Godot's for GDScript, FsAutoComplete for
/// F#, or nothing.</summary>
public enum LanguageService
{
    None,
    CSharp,
    Xaml,
    MSBuild,
    TypeScript,
    Html,
    Css,
    Json,
    Dockerfile,
    Yaml,
    GDScript,
    FSharp,
}

/// <summary>A file name a language claims, matched without regard to case: a name, or one <c>*</c> standing for any run
/// (<c>*.tsx</c>, <c>Dockerfile.*</c>, <c>tsconfig*.json</c>), after the folders the file must be in where it names
/// them (<c>.vscode/*.json</c>), with the language id a server is told for it where that is not the language's own
/// (<c>javascriptreact</c>).</summary>
public sealed record FilePattern(string Glob, string? Id = null)
{
    private readonly int slash = Glob.LastIndexOf('/');
    private readonly int star = Glob.IndexOf('*', Glob.LastIndexOf('/') + 1);

    public static implicit operator FilePattern(string glob) => new(glob);

    public bool Matches(ReadOnlySpan<char> path)
    {
        ReadOnlySpan<char> name = Path.GetFileName(path);
        ReadOnlySpan<char> glob = Glob.AsSpan(slash + 1);
        bool named = star < 0
            ? name.Equals(glob, StringComparison.OrdinalIgnoreCase)
            : name.Length >= glob.Length - 1 && name.StartsWith(Glob.AsSpan(slash + 1, star - slash - 1), StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(Glob.AsSpan(star + 1), StringComparison.OrdinalIgnoreCase);
        return named && (slash < 0 || In(Path.GetDirectoryName(path), Glob.AsSpan(0, slash)));
    }

    /// <summary>Whether a folder's path ends in the folders named, the innermost last.</summary>
    private static bool In(ReadOnlySpan<char> folder, ReadOnlySpan<char> folders)
    {
        while (folders.Length > 0)
        {
            int last = folders.LastIndexOf('/');
            if (!Path.GetFileName(folder).Equals(folders[(last + 1)..], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            folders = last < 0 ? [] : folders[..last];
            folder = Path.GetDirectoryName(folder);
        }
        return true;
    }
}

/// <summary>Every language a file can be in, and what each gives its files before any language server answers: its id
/// (VS Code's, which a server is told), the name the IDE says, the file names it claims, its comments, its default
/// indent, the grammar that colours it, how its folds are found and what serves it. A file is in the first language,
/// as they are declared here, whose pattern its name matches, so names (Dockerfile.dev, .env.local) come before
/// extensions; one matching none is plain text. A language is compared as itself, never by its name. A new TextMate
/// language is one entry here, its grammar under <c>TextMate/Grammars</c> and its notice.</summary>
public sealed class Language
{
    /// <summary>Every language in the order declared, each adding itself as it is made, so this comes before them.</summary>
    private static readonly List<Language> All = [];

    /// <summary>Scopes the grammars here embed for a language under another name than its own grammar's, each read by the
    /// grammar its files are coloured by: JSON with comments and JSON Lines by JSON's (which reads comments), and HTML
    /// inside another document (Markdown's) by HTML's.</summary>
    private static readonly (string Scope, string Carried)[] EmbeddedAs =
        [("source.json.comments", "source.json"), ("source.json.lines", "source.json"), ("text.html.derivative", "text.html.basic")];

    /// <summary>The grammars of what only a C# string holds, by the names <c>[StringSyntax]</c> and <c>lang=</c> give it: .NET's
    /// date and time formats, coloured by Passenger's own grammar.</summary>
    private static readonly (string[] Names, GrammarFile Grammar)[] StringsAlone =
    [
        (["Date", "Time", "DateTime", "DateTimeFormat", "DateOnlyFormat", "TimeOnlyFormat"], new GrammarFile("source.datetime-format", "datetime-format.tmLanguage.json")),
    ];

    /// <summary>Grammars carried only for another's includes, each by the scope it names: YAML's, a grammar for each version
    /// of YAML and one for YAML embedded in another document, which YAML's own grammar reads by.</summary>
    private static readonly (string Scope, string File)[] Included =
    [
        ("source.yaml.1.0", "yaml-1.0.tmLanguage.json"), ("source.yaml.1.1", "yaml-1.1.tmLanguage.json"),
        ("source.yaml.1.2", "yaml-1.2.tmLanguage.json"), ("source.yaml.1.3", "yaml-1.3.tmLanguage.json"),
        ("source.yaml.embedded", "yaml-embedded.tmLanguage.json"),
    ];

    /// <summary>Each grammar's file by the scope it names, every language's, every one of <see cref="Included"/>, for the
    /// grammars that embed others, and of <see cref="StringsAlone"/>, and by the scopes of <see cref="EmbeddedAs"/>.</summary>
    private static readonly Lazy<Dictionary<string, string>> GrammarFiles = new(() =>
    {
        Dictionary<string, string> files = All.SelectMany(l => (GrammarFile?[])[l.Grammar, l.BasicGrammar]).OfType<GrammarFile>()
            .DistinctBy(g => g.Scope).ToDictionary(g => g.Scope, g => g.File, StringComparer.Ordinal);
        foreach ((string scope, string file) in Included)
        {
            files[scope] = file;
        }
        foreach ((_, GrammarFile alone) in StringsAlone)
        {
            files[alone.Scope] = alone.File;
        }
        foreach ((string scope, string carried) in EmbeddedAs)
        {
            files[scope] = files[carried];
        }
        return files;
    });

    private readonly IReadOnlyList<FilePattern> patterns;

    /// <summary>What finds the lines of a file of the language whose indentation is no block's (a continued line, a docstring's),
    /// which its detected indentation passes over; null for a language with none.</summary>
    private readonly Func<ReadOnlySpan<char>, IReadOnlySet<int>>? blockless;

    private Language([IdentifierOf(typeof(LanguageIds))] string id, string name, IReadOnlyList<FilePattern> patterns, string? line = null,
        (string Start, string End)? block = null, int indent = 4, GrammarFile? grammar = null, Func<TextDocument, IHighlighter>? colours = null, Func<TextDocument, IFoldFinder>? folds = null, bool serverFolds = false,
        LanguageService service = LanguageService.None, MarkupKind markup = MarkupKind.None, bool reindentsPaste = true, bool parsed = false, bool tabs = false,
        bool spacesAlone = false, HashSet<string>? blockWords = null, Func<TextSnapshot, IReadOnlySet<int>>? literals = null,
        Func<TextSnapshot, IReadOnlySet<int>>? continued = null, Func<ReadOnlySpan<char>, IReadOnlySet<int>>? blockless = null,
        BlockReading blocks = BlockReading.Indentation, bool stops = false, GrammarFile? basic = null)
    {
        Id = id;
        Name = name;
        this.patterns = patterns;
        LineComment = line;
        BlockComment = block;
        Indent = new IndentOptions(indent, tabs, indent);
        Grammar = grammar;
        Colours = colours;
        Folds = folds;
        FoldsByServer = serverFolds;
        Service = service;
        Markup = markup;
        ReindentsPaste = reindentsPaste;
        Parsed = parsed;
        IndentsWithSpacesAlone = spacesAlone;
        BlockWords = blockWords;
        Literals = literals;
        Continued = continued;
        this.blockless = blockless;
        Blocks = blocks;
        HoldsBreakpoints = stops;
        BasicGrammar = basic;
        All.Add(this);
    }

    /// <summary>What a file matching no language is, claiming only the names of prose (<see cref="HoldsNoStrings"/>).</summary>
    public static readonly Language PlainText = new("plaintext", "Text", ["*.txt", "*.text", "*.log"], reindentsPaste: false, blocks: BlockReading.None);

    /// <summary>What an image's or a font's preview is, as the status bar and the tools name it: no text, so no comments.</summary>
    public static readonly Language Image = new("image", "Image", [], blocks: BlockReading.None);
    public static readonly Language Font = new("font", "Font", [], blocks: BlockReading.None);

    /// <summary>Ignore files, a Dockerfile's own (<c>Dockerfile.dockerignore</c>) among them, so before Dockerfile.</summary>
    public static readonly Language Ignore = new("ignore", "Ignore", ["*.dockerignore", "*.gitignore", ".*ignore"], line: "#", blocks: BlockReading.None);

    /// <summary>Git's attributes files, coloured by Passenger's own grammar: a pattern, then its attributes.</summary>
    public static readonly Language GitAttributes = new("gitattributes", "Git Attributes", [".gitattributes"], line: "#",
        grammar: new("source.gitattributes", "gitattributes.tmLanguage.json"), blocks: BlockReading.None);

    public static readonly Language Dockerfile = new("dockerfile", "Dockerfile",
        ["Dockerfile", "Dockerfile.*", "Containerfile", "Containerfile.*", "*.dockerfile"], line: "#",
        grammar: new("source.dockerfile", "docker.tmLanguage.json"), service: LanguageService.Dockerfile, literals: LiteralLines.Heredocs);

    public static readonly Language Dotenv = new("dotenv", "Dotenv", [".env", ".env.*", "*.env"], line: "#", blocks: BlockReading.None);

    /// <summary>An .editorconfig, coloured as VS Code colours it, by the INI grammar.</summary>
    public static readonly Language EditorConfig = new("properties", "EditorConfig", [".editorconfig"], line: "#",
        grammar: new("source.ini", "ini.tmLanguage.json"), blocks: BlockReading.None);

    /// <summary>C#, coloured and folded by its own parse; its grammar is only what Razor and Markdown's fences embed.</summary>
    public static readonly Language CSharp = new(LanguageIds.CSharp, "C#", ["*.cs", "*.csx"], line: "//", block: ("/*", "*/"),
        grammar: new("source.cs", "csharp.tmLanguage.json"), service: LanguageService.CSharp, parsed: true, blocks: BlockReading.Brackets, stops: true);

    /// <summary>A Razor component, page or view, folded as Razor's server answers (<see cref="ServerFolds"/>).</summary>
    public static readonly Language Razor = new(LanguageIds.Razor, "Razor", ["*" + RazorFiles.Component, "*" + RazorFiles.Page], block: ("@*", "*@"),
        grammar: new("text.aspnetcorerazor", "aspnetcorerazor.tmLanguage.json", Tags.Html), serverFolds: true, service: LanguageService.CSharp,
        literals: LiteralLines.Preformatted, blocks: BlockReading.Elements, stops: true);

    /// <summary>F#'s code, signature files and scripts, coloured by the Ionide project's grammar and folded as its server
    /// (<see cref="LanguageService.FSharp"/>) answers.</summary>
    public static readonly Language FSharp = new("fsharp", "F#", ["*.fs", "*.fsi", "*.fsx"], line: "//", block: ("(*", "*)"),
        grammar: new("source.fsharp", "fsharp.tmLanguage.json"), serverFolds: true, service: LanguageService.FSharp, stops: true);

    /// <summary>Visual Basic, answered by the C# language server, which carries Roslyn's Visual Basic: coloured by its grammar
    /// until the server's colours come, and folded as the server answers (<see cref="ServerFolds"/>).</summary>
    public static readonly Language VisualBasic = new(LanguageIds.VisualBasic, "Visual Basic", ["*.vb"], line: "'",
        grammar: new("source.asp.vb.net", "asp-vb-net.tmLanguage.json"), serverFolds: true, service: LanguageService.CSharp, stops: true);

    /// <summary>XAML, MSBuild's files and the rest of XML are one markup to the editor, each named and answered as its own.</summary>
    public static readonly Language Xaml = XmlKind("xaml", "XAML", ["*.axaml", "*.paml", "*.xaml"], LanguageService.Xaml, stops: true);

    public static readonly Language MSBuild = XmlKind("msbuild", "MSBuild", ["*.csproj", "*.fsproj", "*.vbproj", "*.sqlproj", "*.proj", "*.props", "*.targets", "*.dcproj", "*.shproj", "*.projitems"],
        LanguageService.MSBuild);

    public static readonly Language Xml = XmlKind("xml", "XML",
        ["*.xml", "*.slnx", "*.resx", "*.xlf", "*.xliff", "*.config", "*.nuspec", "*.manifest", "*.runsettings", "*.xsd", "*.xslt", "*.xsl", "*.svg", "*.plist", "*.storyboard", "*.cd"],
        LanguageService.None);

    /// <summary>The language id JSON's server is told a file whose reader takes comments is in.</summary>
    public const string JsonWithComments = "jsonc";

    /// <summary>JSON, told to its server as JSON with comments where the file's reader takes them: the files VS Code reads
    /// so (its json, configuration-editing and typescript-basics extensions' jsonc names, and every JSON file under
    /// .vscode), and .NET's (ASP.NET Core's settings and launch profiles, the SDK's global.json, a solution filter, a solution's
    /// multi-project launch profiles); and an .http file's private environments of Visual Studio's, JSON as their public file.</summary>
    public static readonly Language Json = new("json", "JSON",
        [.. ((string[])["*.jsonc", "*.eslintrc", "*.eslintrc.json", "*.jsfmtrc", "*.jshintrc", "*.swcrc", "*.hintrc", "*.babelrc", "*.toolset.jsonc",
            "babel.config.json", "bun.lock", ".babelrc.json", ".ember-cli", "typedoc.json", ".github/hooks/*.json",
            "*.code-workspace", "*language-configuration.json", "*icon-theme.json", "*color-theme.json", "settings.json", "launch.json", "tasks.json",
            "mcp.json", "keybindings.json", "extensions.json", "argv.json", "profiles.json", "devcontainer.json", ".devcontainer.json", ".vscode/*.json",
            "tsconfig*.json", "jsconfig*.json", "appsettings*.json", "launchSettings.json", "global.json", "*.slnf", "*.slnLaunch", "*.slnLaunch.user"])
            .Select(glob => new FilePattern(glob, JsonWithComments)),
            "*.json", "http-client.env.json.user"],
        line: "//", block: ("/*", "*/"), indent: 2, grammar: new("source.json", "JSON.tmLanguage.json"), folds: FoldScan.Json, service: LanguageService.Json,
        blocks: BlockReading.Brackets);

    /// <summary>YAML, and GraphQL Config's <c>.graphqlrc</c>, which its loader reads as YAML (JSON too, being YAML).</summary>
    public static readonly Language Yaml = new("yaml", "YAML", ["*.yml", "*.yaml", ".graphqlrc"], line: "#", indent: 2,
        grammar: new("source.yaml", "yaml.tmLanguage.json"), service: LanguageService.Yaml, spacesAlone: true, blocks: BlockReading.Yaml);

    public static readonly Language Protobuf = new("proto", "Protocol Buffers", ["*.proto"], line: "//", block: ("/*", "*/"), indent: 2,
        grammar: new("source.proto", "proto3.tmLanguage.json"), blocks: BlockReading.Brackets);

    /// <summary>GraphQL's operations and schemas, coloured by GraphQL's own grammar (graphql/graphiql's vscode-graphql-syntax);
    /// its descriptions are strings to GraphQL, so it has no block comment.</summary>
    public static readonly Language GraphQL = new("graphql", "GraphQL", ["*.graphql", "*.gql", "*.graphqls"], line: "#", indent: 2,
        grammar: new("source.graphql", "graphql.tmLanguage.json"), blocks: BlockReading.Brackets);

    public static readonly Language Markdown = new("markdown", "Markdown", ["*.md", "*.markdown", "README"], block: ("<!--", "-->"), indent: 2,
        grammar: new("text.html.markdown", "markdown.tmLanguage.json"), reindentsPaste: false, blocks: BlockReading.Fenced);

    /// <summary>Mermaid diagrams, coloured by the vscode-mermaid-syntax-highlight grammar and embedded in Markdown's
    /// fenced blocks; <c>%%</c> comments a line.</summary>
    public static readonly Language Mermaid = new("mermaid", "Mermaid", ["*.mmd", "*.mermaid"], line: "%%", indent: 2,
        grammar: new("source.mermaid", "mermaid.tmLanguage.json"));

    /// <summary>HTML, folded as its server answers (<see cref="ServerFolds"/>): its elements, and its style's and script's code.</summary>
    public static readonly Language Html = new("html", "HTML", ["*.html", "*.htm"], block: ("<!--", "-->"),
        grammar: new("text.html.basic", "html.tmLanguage.json", Tags.Html), serverFolds: true, service: LanguageService.Html, markup: MarkupKind.Html,
        literals: LiteralLines.Preformatted, blocks: BlockReading.Elements, stops: true);

    /// <summary>A Web Forms page, control, master page or Global.asax, told to HTML's server as HTML with its code blanked out
    /// (<see cref="PageCode"/>), which Passenger's own grammar colours: C#, or Visual Basic where its
    /// directive or a script says so.</summary>
    public static readonly Language WebForms = new("webforms", "Web Forms",
        [.. ((string[])["*.aspx", "*.ascx", "*.master", "*.asax"]).Select(glob => new FilePattern(glob, Html.Id))], block: ("<%--", "--%>"),
        grammar: new("text.html.webforms", "webforms.tmLanguage.json", Tags.Html), serverFolds: true, service: LanguageService.Html, markup: MarkupKind.WebForms,
        literals: LiteralLines.Preformatted, blocks: BlockReading.Elements, basic: new("text.html.webforms.vb", "webforms-vb.tmLanguage.json", Tags.Html), stops: true) { Told = PageCode.Blanked };

    /// <summary>A view of ASP.NET MVC 5 or a page of ASP.NET Web Pages, .NET Framework's Razor, which has the name of ASP.NET Core's
    /// (<see cref="FrameworkViews"/>) and nothing of its server's: HTML by its own, and its C# as <c>RazorView</c> in Passenger's
    /// extension reads it.</summary>
    public static readonly Language RazorView = new("razorview", "Razor (ASP.NET MVC 5)", [new FilePattern("*" + RazorFiles.Page, Html.Id)], block: ("@*", "*@"),
        grammar: new("text.aspnetcorerazor", "aspnetcorerazor.tmLanguage.json", Tags.Html), serverFolds: true, service: LanguageService.Html,
        literals: LiteralLines.Preformatted, blocks: BlockReading.Elements, stops: true) { Told = ViewCode.Blanked };

    /// <summary>The same in Visual Basic, whose code is neither coloured nor answered.</summary>
    public static readonly Language RazorViewBasic = new("razorview-vb", "Razor (Visual Basic)", [new FilePattern("*.vbhtml", Html.Id)], block: ("@*", "*@"),
        grammar: new("text.html.basic", "html.tmLanguage.json", Tags.Html), serverFolds: true, service: LanguageService.Html,
        literals: LiteralLines.Preformatted, blocks: BlockReading.Elements) { Told = ViewCode.Blanked };

    /// <summary>A handler or a service of .NET Framework's: a directive that names its class, and the class where it is written there.</summary>
    public static readonly Language WebHandler = new("webhandler", "ASP.NET Handler", ["*.ashx", "*.asmx", "*.svc"], line: "//", block: ("/*", "*/"),
        grammar: new("source.webforms-handler", "webforms-handler.tmLanguage.json"), blocks: BlockReading.Brackets);

    /// <summary>CSS, folded as its server answers (<see cref="ServerFolds"/>): its rules, comments and regions.</summary>
    public static readonly Language Css = new("css", "CSS", ["*.css"], block: ("/*", "*/"),
        grammar: new("source.css", "css.tmLanguage.json"), serverFolds: true, service: LanguageService.Css, blocks: BlockReading.Brackets);

    /// <summary>SCSS, folded as its server answers, its runs of line comments as its grammar reads them; its grammar includes
    /// SassDoc's (its <c>///</c> comments' tags), which is not carried, so those stay comments.</summary>
    public static readonly Language Scss = new("scss", "SCSS", ["*.scss"], line: "//", block: ("/*", "*/"),
        grammar: new("source.css.scss", "scss.tmLanguage.json"), serverFolds: true, service: LanguageService.Css, blocks: BlockReading.Brackets);

    public static readonly Language Less = new("less", "Less", ["*.less"], line: "//", block: ("/*", "*/"),
        grammar: new("source.css.less", "less.tmLanguage.json"), serverFolds: true, service: LanguageService.Css, blocks: BlockReading.Brackets);

    /// <summary>JavaScript, folded as its server answers (its blocks, literals, imports and regions), its runs of line comments
    /// as its grammar reads them.</summary>
    public static readonly Language JavaScript = new("javascript", "JavaScript", ["*.js", "*.mjs", "*.cjs", new("*.jsx", "javascriptreact")],
        line: "//", block: ("/*", "*/"), grammar: new("source.js", "JavaScript.tmLanguage.json", Members: Members.Scopes), serverFolds: true, service: LanguageService.TypeScript,
        blocks: BlockReading.Brackets, stops: true);

    public static readonly Language TypeScript = new("typescript", "TypeScript", ["*.ts", "*.mts", "*.cts"],
        line: "//", block: ("/*", "*/"), grammar: new("source.ts", "TypeScript.tmLanguage.json", Members: Members.Scopes), serverFolds: true, service: LanguageService.TypeScript,
        blocks: BlockReading.Brackets, stops: true);

    /// <summary>TypeScript with JSX (a .tsx file), coloured by a grammar that reads its elements as markup, and named
    /// TypeScript.</summary>
    public static readonly Language TypeScriptReact = new("typescriptreact", "TypeScript", ["*.tsx"],
        line: "//", block: ("/*", "*/"), grammar: new("source.tsx", "TypeScriptReact.tmLanguage.json", Members: Members.Scopes), serverFolds: true, service: LanguageService.TypeScript,
        blocks: BlockReading.Brackets, stops: true);

    public static readonly Language Shell = new("shellscript", "Shell", ["*.sh", "*.bash", "*.zsh"], line: "#",
        grammar: new("source.shell", "shell-unix-bash.tmLanguage.json"));

    /// <summary>HTTP requests, as the Endpoints window reads them, coloured by REST Client's grammar, which colours a JSON,
    /// XML or GraphQL body and a curl line by the grammars here.</summary>
    public static readonly Language Http = new("http", "HTTP", ["*.http", "*.rest"], line: "#",
        grammar: new("source.http", "http.tmLanguage.json"));

    /// <summary>GDScript, Godot's own language, indented with tabs as Godot's editor writes it, answered by the server in
    /// Godot's editor.</summary>
    public static readonly Language GDScript = new("gdscript", "GDScript", ["*.gd"], line: "#", tabs: true,
        grammar: new("source.gdscript", "GDScript.tmLanguage.json", Members: Members.GDScript), service: LanguageService.GDScript, blocks: BlockReading.Colons, stops: true);

    /// <summary>Godot's text resources: a scene (told to a server as <c>gdscene</c>), a resource, a project's settings and
    /// an import's, whose embedded scripts and shaders are coloured as their own files are.</summary>
    public static readonly Language GodotResource = new("gdresource", "Godot Resource",
        [new FilePattern("*.tscn", "gdscene"), "*.tres", "project.godot", "*.import", "*.gdextension"], line: ";",
        grammar: new("source.gdresource", "GDResource.tmLanguage.json"), literals: LiteralLines.GodotStrings);

    public static readonly Language GodotShader = new("gdshader", "Godot Shader", ["*.gdshader", "*.gdshaderinc"], line: "//", block: ("/*", "*/"),
        grammar: new("source.gdshader", "GDShader.tmLanguage.json"), blocks: BlockReading.Brackets);

    /// <summary>A Unity shader's ShaderLab, its HLSL and CG programs coloured by HLSL's grammar, folded by its blocks and programs.</summary>
    public static readonly Language ShaderLab = new("shaderlab", "ShaderLab", ["*.shader"], line: "//", block: ("/*", "*/"),
        grammar: new("source.shaderlab", "shaderlab.tmLanguage.json"), folds: FoldScan.ShaderLab, blocks: BlockReading.Brackets);

    /// <summary>HLSL: Unity's includes, compute and ray tracing shaders, and DirectX's, folded by their braces.</summary>
    public static readonly Language Hlsl = new("hlsl", "HLSL", ["*.hlsl", "*.hlsli", "*.hlslinc", "*.cginc", "*.compute", "*.raytrace"], line: "//",
        block: ("/*", "*/"), grammar: new("source.hlsl", "hlsl.tmLanguage.json"), folds: FoldScan.Braces, blocks: BlockReading.Brackets);

    public static readonly Language Python = new("python", "Python", ["*.py", "*.pyi", "*.pyw"], line: "#",
        grammar: new("source.python", "MagicPython.tmLanguage.json", Members: Members.Python),
        blockWords: ["async", "case", "class", "def", "elif", "else", "except", "finally", "for", "if", "match", "try", "while", "with"],
        continued: ContinuedLines.Python, blockless: ContinuedLines.PythonBlockless, blocks: BlockReading.Colons);

    /// <summary>Gherkin's .feature files, Reqnroll's and SpecFlow's tests, folded by Gherkin's own reading of them, their doc
    /// strings' whitespace kept.</summary>
    public static readonly Language Gherkin = new("gherkin", "Gherkin", ["*.feature"], line: "#", indent: 2,
        grammar: new("text.gherkin.feature", "feature.tmLanguage.json"), folds: FoldScan.Gherkin, literals: Passenger.Workspace.Gherkin.FeatureReading.DocStringLines,
        blocks: BlockReading.Gherkin, stops: true);

    /// <summary>SQL, coloured by the SQL grammar VS Code carries, whichever database a console of it runs against.</summary>
    public static readonly Language Sql = new("sql", "SQL", ["*.sql"], line: "--", block: ("/*", "*/"),
        grammar: new("source.sql", "sql.tmLanguage.json"));

    /// <summary>MongoDB's shell, as a console of a MongoDB connection is written (db.orders.find(…)), coloured by JavaScript's
    /// grammar, which its calls and values are, and served by no language server.</summary>
    public static readonly Language MongoDb = new("mongodb", "MongoDB", ["*.mongodb"], line: "//", block: ("/*", "*/"), indent: 2,
        grammar: new("source.js", "JavaScript.tmLanguage.json", Members: Members.Scopes), blocks: BlockReading.Brackets);

    /// <summary>Redis's commands, as a console of a Redis connection is written (a command a line, a line of # a comment),
    /// coloured by the shell's grammar, whose words, quotes and comments they are, and served by no language server.</summary>
    public static readonly Language Redis = new("redis", "Redis", ["*.redis"], line: "#", indent: 2,
        grammar: new("source.shell", "shell-unix-bash.tmLanguage.json"));

    /// <summary>Cassandra's CQL, as a console of a Cassandra connection is written, coloured by SQL's grammar, whose words,
    /// strings, names and comments it shares, and served by no language server.</summary>
    public static readonly Language Cql = new("cql", "CQL", ["*.cql"], line: "--", block: ("/*", "*/"),
        grammar: new("source.sql", "sql.tmLanguage.json"));

    /// <summary>Unity's text-serialized assets (a scene, a prefab, a ScriptableObject's .asset, an animation clip, a controller),
    /// YAML under Unity's tag, coloured a line at a time by Passenger's own reading (<see cref="UnityAssetColours"/>), as a scene
    /// may hold many megabytes, and served by no language server.</summary>
    public static readonly Language UnityAsset = new("unity-yaml", "Unity Asset",
        [.. Passenger.Workspace.UnityAssetFile.Extensions.Order(StringComparer.Ordinal).Select(extension => new FilePattern("*" + extension))], line: "#", indent: 2,
        colours: document => new UnityAssetColours(document), spacesAlone: true, blocks: BlockReading.Yaml);

    /// <summary>Languages with no grammar here, commented as C's are or as scripts are.</summary>
    public static readonly Language Code = new("code", "Code", ["*.rs", "*.go", "*.java", "*.kt", "*.swift", "*.c", "*.h", "*.cpp"],
        line: "//", block: ("/*", "*/"), blocks: BlockReading.Brackets);

    public static readonly Language Script = new("script", "Script", ["*.toml", "*.ps1", "*.rb", "justfile"], line: "#");

    /// <summary>VS Code's id for the language, which a language server is told unless a file's pattern names another.</summary>
    [IdentifierOf(typeof(LanguageIds))]
    public string Id { get; }

    /// <summary>The language as the status bar and the tools name it.</summary>
    public string Name { get; }

    public string? LineComment { get; }

    /// <summary>The block comment's two ends, or null for a language with none; a language with no line comment of its own
    /// comments a line with it.</summary>
    public (string Start, string End)? BlockComment { get; }

    /// <summary>How a file of the language indents when neither an .editorconfig nor its own lines say.</summary>
    public IndentOptions Indent { get; }

    /// <summary>What answers for its files beyond the editor.</summary>
    public LanguageService Service { get; }

    /// <summary>Which markup the language is, whose tags indentation follows: XML's (XAML, MSBuild) or HTML's.</summary>
    public MarkupKind Markup { get; }

    /// <summary>Whether a pasted block takes the file's indentation: not where indentation is the text's own (Markdown's
    /// code blocks, plain text).</summary>
    public bool ReindentsPaste { get; }

    /// <summary>Whether a tab can't indent the language's files: a reader takes the file for broken with one there.</summary>
    public bool IndentsWithSpacesAlone { get; }

    /// <summary>Whether a program debugged can stop in a file of the language: its code runs, or makes code that does (XAML, a
    /// feature's steps). In a file of any other a breakpoint would never be hit, so none is set.</summary>
    public bool HoldsBreakpoints { get; }

    /// <summary>The words a statement opening a block can begin with, where the language's blocks are its indentation and its
    /// reader refuses a block it can't tell from its parent's by tabs and spaces alike; null for any other language.</summary>
    public IReadOnlySet<string>? BlockWords { get; }

    /// <summary>What finds the lines of a file of the language whose whitespace its reader keeps though its grammar's strings
    /// don't show them; null for a language with none.</summary>
    public Func<TextSnapshot, IReadOnlySet<int>>? Literals { get; }

    /// <summary>What finds the lines of a file of the language its reader takes as going on from the line before, where it reads
    /// no block's indentation (<see cref="BlockWords"/>); null for a language with none.</summary>
    public Func<TextSnapshot, IReadOnlySet<int>>? Continued { get; }

    /// <summary>How the editor reads the language's blocks for its indentation guides; none for prose and flat lists.</summary>
    public BlockReading Blocks { get; }

    internal GrammarFile? Grammar { get; }

    /// <summary>What colours a file of it whose code is Visual Basic's where the file itself doesn't say (a page of a site whose
    /// configuration does); null for a language whose files hold no such code.</summary>
    internal GrammarFile? BasicGrammar { get; }

    /// <summary>Whether a file of it may hold Visual Basic without saying so (<see cref="Highlighters.For"/>).</summary>
    public bool MayHoldBasic => BasicGrammar is not null;

    /// <summary>What HTML's server is told a file of it holds, for one whose code stands within its markup: the file with its code blanked out.
    /// Null for one told as it is.</summary>
    public Func<TextSnapshot, string>? Told { get; private init; }

    /// <summary>Whether a place in a file of it touches code that stands within its markup, by what is blanked out there.</summary>
    public bool IsCodeInMarkup(TextSnapshot text, int offset)
    {
        if (Told is null || offset < 0 || offset > text.Length)
        {
            return false;
        }
        string markup = Told(text);
        return offset > 0 && markup[offset - 1] != text[offset - 1] || offset < text.Length && markup[offset] != text[offset];
    }

    /// <summary>What colours a file of the language a line at a time in place of a grammar; null for one coloured otherwise.</summary>
    internal Func<TextDocument, IHighlighter>? Colours { get; }

    /// <summary>What finds a file of the language's folds where its colours' parse does not: a scan of its text.</summary>
    internal Func<TextDocument, IFoldFinder>? Folds { get; }

    /// <summary>Whether a file of the language folds as its server answers (<see cref="ServerFolds"/>), its runs of line
    /// comments as its grammar reads them.</summary>
    internal bool FoldsByServer { get; }

    /// <summary>Whether the language is coloured and folded by its own parse in-process (C#'s) rather than by its grammar.</summary>
    internal bool Parsed { get; }

    /// <summary>The file names it claims, though a language declared before it may claim a file first.</summary>
    public IReadOnlyList<FilePattern> Patterns => patterns;

    /// <summary>The grammar a C# string marked by <c>[StringSyntax]</c> or a <c>lang=</c> comment is coloured by: its language's,
    /// by its name as either gives it (Sql, Xml) compared with a language's id without case, else that of what only a string
    /// holds (<see cref="StringsAlone"/>); null for one Passenger has none of.</summary>
    internal static GrammarFile? GrammarOfEmbedded(string name) =>
        All.FirstOrDefault(language => string.Equals(language.Id, name, StringComparison.OrdinalIgnoreCase))?.Grammar
        ?? StringsAlone.FirstOrDefault(alone => alone.Names.Contains(name, StringComparer.OrdinalIgnoreCase)).Grammar;

    /// <summary>Every language's id, in the order declared, as a theme names a language it colours.</summary>
    public static IEnumerable<string> Ids => All.Select(l => l.Id);

    /// <summary>The language a file is in, by its name (and its folders, where a pattern names them).</summary>
    public static Language ForPath(string path)
    {
        foreach (Language language in All)
        {
            if (language.PatternOf(path) is not null)
            {
                // Two Razors have the one extension.
                return language == Razor && FrameworkViews.Holds(path) ? RazorView : language;
            }
        }
        return PlainText;
    }

    /// <summary>The language whose names a file's name (and its folders, where a pattern names them) matches, or null where
    /// none claims it.</summary>
    public static Language? Claiming(string path) => All.FirstOrDefault(language => language.PatternOf(path) is not null);

    /// <summary>Whether a file's name is one of this language's, as <see cref="Claiming"/> reads it.</summary>
    public bool Claims(string path) => PatternOf(path) is not null;

    /// <summary>Whether a file can have no line that begins inside a string with nothing here to read it by: ignore patterns,
    /// and prose by its name, where a file matching no language may be any program's.</summary>
    public bool HoldsNoStrings(string path) => this == Ignore || (this == PlainText && PatternOf(path) is not null);

    /// <summary>The language id a server is told a file of this language is in: its pattern's, else the language's own.</summary>
    public string IdOf(string path) => PatternOf(path)?.Id ?? Id;

    /// <summary>The indentation a file's own lines show, read as tags where the language is markup, the lines whose indentation is
    /// no block's taking no step.</summary>
    public IndentOptions? Detect(ReadOnlySpan<char> text) =>
        Indentation.Detect(text, Indent.TabWidth, markup: Markup != MarkupKind.None, blockless: blockless?.Invoke(text));

    public override string ToString() => Name;

    /// <summary>The file a grammar a language's grammar embeds is carried in, by its scope; null for one not carried.</summary>
    internal static string? GrammarFileOf(string scope) => GrammarFiles.Value.GetValueOrDefault(scope);

    private static Language XmlKind(string id, string name, IReadOnlyList<FilePattern> patterns, LanguageService service, bool stops = false) =>
        new(id, name, patterns, block: ("<!--", "-->"), indent: 2, grammar: new("text.xml", "xml.tmLanguage.json", Tags.Xml), folds: FoldScan.Xml,
            service: service, markup: MarkupKind.Xml, literals: LiteralLines.XmlText, blocks: BlockReading.Elements, stops: stops);

    private FilePattern? PatternOf(string path)
    {
        foreach (FilePattern pattern in patterns)
        {
            if (pattern.Matches(path))
            {
                return pattern;
            }
        }
        return null;
    }
}
