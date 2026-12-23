using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Workspace;
using Passenger.Workspace.GDScript;

namespace Passenger.App.Web;

/// <summary>A served web language's language server, every fact of it its entry's alone (<see cref="WebServers.All"/>):
/// the files it serves by their <see cref="Language"/>'s service, its name, where it is carried and how it starts, what it
/// is told and asked, how its pushes follow a change, and how its words and calls read as they are typed. A server with
/// no <see cref="Package"/> starts <see cref="Elsewhere"/> rather than from the carried archive.</summary>
public sealed record WebServer(WebServerKind Kind, LanguageService Service, string Name)
{
    /// <summary>The npm package it is in the carried archive, whose package.json says which Node.js it needs; null for one
    /// served elsewhere.</summary>
    public string? Package { get; init; }

    /// <summary>How one with no package starts for a project (null for the folder), read as its start begins: GDScript's in Godot's editor
    /// (<see cref="Godot.GodotScripts"/>), F#'s on the folder's .NET (<see cref="FSharpServer"/>); null for one on Node.js.</summary>
    internal Func<WebLanguages, string?, Func<CancellationToken, Task<LanguageSession>>>? Elsewhere { get; init; }

    /// <summary>Whether it runs code of the folder's own (a project's TypeScript, an F# project's build), so it starts again
    /// as the folder comes to be trusted and as its trust is taken back.</summary>
    public bool RunsFolders { get; init; }

    /// <summary>Whether what it names a module is a value's object, a data file having no modules.</summary>
    public bool NamesObjects { get; init; }

    /// <summary>Whether its files show the inlay hints it answers.</summary>
    public bool ShowsHints { get; init; }

    /// <summary>The script of its package that runs it, below the package's folder.</summary>
    public IReadOnlyList<string> Script { get; init; } = [];

    /// <summary>Passenger's preload it runs with, carried beside the app; null for none.</summary>
    public Func<string>? Preload { get; init; }

    /// <summary>The Node.js versions its preload needs, as a range; null where any runs it.</summary>
    public string? PreloadNeeds { get; init; }

    /// <summary>Why it cannot run on a runtime that runs its script; null where it can.</summary>
    public Func<NodeRuntime, Words?> Refuses { get; init; } = _ => null;

    /// <summary>Its initialization options, given the tsserver.js a TypeScript server runs; null for none.</summary>
    public Func<string, object?> Options { get; init; } = _ => null;

    /// <summary>What its <c>workspace/configuration</c> is answered for a section; null leaves it to its defaults.</summary>
    public Func<string?, object?> Section { get; init; } = _ => null;

    /// <summary>The settings it reads from notifications rather than asks for, sent once it has started; null for a server
    /// that reads none of the client's.</summary>
    public Func<LanguageServer, Task>? Configure { get; init; } = EmptySettings;

    /// <summary>Whether it asks Passenger for its schemas' files (<see cref="JsonSchemas.ContentAsync"/>).</summary>
    public bool AsksSchemas { get; init; }

    /// <summary>How its pushes follow a change, since none names the version a push answers.</summary>
    public PushPace Pushes { get; init; } = PushPace.Latest;

    /// <summary>Whether a file's checks wait for its push for the text as it stands (<see cref="WebDocument"/>).</summary>
    public bool AwaitsPush { get; init; }

    /// <summary>How long a push is waited for.</summary>
    public Func<TimeSpan> PushLimit { get; init; } = () => TimeSpan.FromSeconds(5);

    /// <summary>Whether a call typed shows its signature after its bracket or comma.</summary>
    public bool ShowsSignatures { get; init; }

    /// <summary>A character of its language's names beyond an identifier's: CSS's and HTML's '-' (background-color, data-id),
    /// JavaScript's '$', a Dockerfile's flags' '-', YAML's keys' '-' and '.', GDScript's by Godot's identifier rule, F#'s
    /// prime (x'), and in JSON the quotes a property's name is written in.</summary>
    public Func<char, bool> WordChar { get; init; } = _ => false;

    /// <summary>A character of its language's names by a rule of its own, in place of an identifier's or a word's; null
    /// where those make its names.</summary>
    public Func<char, bool>? NameChar { get; init; }

    /// <summary>Its script's path in the unpacked packages; null for one with no package.</summary>
    public string? ScriptPath => Package is { } package ? Path.Combine([WebLanguages.Modules, package, .. Script]) : null;

    private static Task EmptySettings(LanguageServer server) => server.NotifyAsync(LspMethods.DidChangeConfiguration, new { settings = new { } });
}

/// <summary>The web language servers Passenger runs, one entry each: a served language is its <see cref="Language"/>
/// entry, its <see cref="WebServerKind"/> and this entry, which WebLanguages, WebDocument and WebAssist read rather than
/// naming a kind (UiRulesTests refuses a kind's arm written elsewhere).</summary>
public static class WebServers
{
    /// <summary>Every server, one entry each.</summary>
    public static IReadOnlyList<WebServer> All { get; } =
    [
        new(WebServerKind.TypeScript, LanguageService.TypeScript, "TypeScript")
        {
            Package = "typescript-language-server",
            Script = ["lib", "cli.mjs"],
            // No type packages from npm behind the person's back; a rename reaches every use, from the project once loaded.
            Options = tsserver => new
            {
                hostInfo = "Passenger",
                disableAutomaticTypingAcquisition = true,
                tsserver = new { logVerbosity = "off", useSyntaxServer = "never", path = tsserver },
                preferences = new { includeCompletionsForModuleExports = true, includeCompletionsForImportStatements = true, providePrefixAndSuffixTextForRename = false },
            },
            Pushes = new PushPace(EachText: false, TimeSpan.FromMilliseconds(200), QuietWhenClean: true),
            AwaitsPush = true,
            RunsFolders = true,
            // It reads its project before its first push.
            PushLimit = () => Waits.Of(TimeSpan.FromSeconds(15)),
            ShowsSignatures = true,
            WordChar = c => c == '$',
        },
        new(WebServerKind.Html, LanguageService.Html, "HTML")
        {
            Package = "vscode-langservers-extracted",
            Script = ["lib", "html-language-server", "node", "htmlServerMain.js"],
            Options = _ => new { provideFormatter = true, embeddedLanguages = new { css = true, javascript = true } },
            Section = section => section switch
            {
                "html" => new { validate = new { scripts = true, styles = true }, format = new { enable = true } },
                "css" => new { validate = true },
                _ => null,
            },
            Configure = server => server.NotifyAsync(LspMethods.DidChangeConfiguration, new
            {
                settings = new { html = new { format = new { enable = true }, validate = new { scripts = true, styles = true } }, css = new { validate = true } },
            }),
            ShowsSignatures = true,
            WordChar = c => c == '-',
        },
        new(WebServerKind.Css, LanguageService.Css, "CSS")
        {
            Package = "vscode-langservers-extracted",
            Script = ["lib", "css-language-server", "node", "cssServerMain.js"],
            Options = _ => new { provideFormatter = true },
            Section = section => section is "css" or "scss" or "less" ? new { validate = true } : null,
            Configure = server => server.NotifyAsync(LspMethods.DidChangeConfiguration, new
            {
                settings = new { css = new { validate = true }, scss = new { validate = true }, less = new { validate = true } },
            }),
            WordChar = c => c == '-',
        },
        new(WebServerKind.Json, LanguageService.Json, "JSON")
        {
            Package = "vscode-langservers-extracted",
            Script = ["lib", "json-language-server", "node", "jsonServerMain.js"],
            // Every schema asked of Passenger, a file's too, so none is read from another machine.
            Options = _ => new { provideFormatter = true, handledSchemaProtocols = Array.Empty<string>() },
            Configure = async server =>
            {
                await server.NotifyAsync(LspMethods.DidChangeConfiguration, new
                {
                    settings = new { json = new { validate = new { enable = true }, format = new { enable = true }, schemas = Array.Empty<object>() }, http = new { } },
                });
                // Its one parameter, the list, as the protocol's positional parameters.
                await server.NotifyAsync("json/schemaAssociations", new[] { JsonSchemas.Notification });
            },
            AsksSchemas = true,
            NamesObjects = true,
            WordChar = c => c is '"' or '-' or '.' or '@' or '/',
        },
        new(WebServerKind.Dockerfile, LanguageService.Dockerfile, "Dockerfile")
        {
            Package = "dockerfile-language-server-nodejs",
            Script = ["lib", "server.js"],
            // Keeps it from Docker Hub unless Settings allows it (DockerHubTags).
            Preload = () => DockerHubTags.Preload,
            Pushes = new PushPace(EachText: true, TimeSpan.Zero),
            AwaitsPush = true,
            WordChar = c => c == '-',
        },
        new(WebServerKind.Yaml, LanguageService.Yaml, "YAML")
        {
            Package = "yaml-language-server",
            // Its module rather than its bin script, which has no extension for Node.js to read as a module by.
            Script = ["out", "src", "server.js"],
            // Has it ask Passenger for each schema's file rather than read it itself.
            Preload = () => JsonSchemas.YamlPreload,
            PreloadNeeds = JsonSchemas.YamlPreloadNode,
            // Its preload's imports resolve through module.registerHooks, which Bun lacks.
            Refuses = node => node.Kind == ScriptRuntime.Bun ? WebWords.YamlNeedsHooks(NodeRuntime.SettingsPlace) : null,
            Section = section => section == "yaml" ? YamlSettings : null,
            // Has it ask Passenger for a schema named over HTTP rather than download it.
            Configure = server => server.NotifyAsync("yaml/registerContentRequest", new { }),
            AsksSchemas = true,
            NamesObjects = true,
            Pushes = new PushPace(EachText: false, TimeSpan.FromMilliseconds(200)),
            AwaitsPush = true,
            WordChar = c => c is '-' or '.',
        },
        new(WebServerKind.GDScript, LanguageService.GDScript, "GDScript")
        {
            Elsewhere = (web, project) => web.GodotStart(project),
            Configure = null,
            AwaitsPush = true,
            ShowsSignatures = true,
            WordChar = GDScriptTokenizer.MayContinueIdentifier,
            NameChar = GDScriptTokenizer.MayContinueIdentifier,
        },
        new(WebServerKind.FSharp, LanguageService.FSharp, "F#")
        {
            Elsewhere = (web, _) => web.FSharpStart(),
            RunsFolders = true,
            // Told its settings as it starts.
            Configure = null,
            AwaitsPush = true,
            // It loads its projects through MSBuild, and checks what the file depends on, before its first push.
            PushLimit = () => Waits.Of(TimeSpan.FromSeconds(45)),
            ShowsSignatures = true,
            ShowsHints = true,
            WordChar = c => c == '\'',
        },
    ];

    /// <summary>The entries by their kinds' values, read as each key is typed.</summary>
    private static readonly WebServer[] ByKind = [.. All.OrderBy(server => server.Kind)];

    /// <summary>A kind's server.</summary>
    public static WebServer Of(WebServerKind kind) => ByKind[(int)kind];

    /// <summary>The server of a language's files; null for a language none serves.</summary>
    public static WebServer? Serving(Language language)
    {
        foreach (WebServer server in All)
        {
            if (server.Service == language.Service)
            {
                return server;
            }
        }
        return null;
    }

    /// <summary>The YAML server's settings: checks, completion, hover and formatting on; the Compose specification's schema,
    /// carried, for compose files; Compose's merge tags known; and nothing fetched by the server itself, neither
    /// SchemaStore's catalogue nor Kubernetes' schemas (a schema a file names over HTTP is asked of <see cref="JsonSchemas"/>,
    /// once <c>yaml/registerContentRequest</c> told it to, and a schema's file through its preload).</summary>
    private static readonly object YamlSettings = new
    {
        validate = true,
        completion = true,
        hover = true,
        format = new { enable = true },
        schemaStore = new { enable = false },
        kubernetesCRDStore = new { enable = false },
        customTags = new[] { "!reset scalar", "!reset sequence", "!reset mapping", "!override sequence", "!override mapping" },
        schemas = new Dictionary<string, string[]> { [JsonSchemas.ComposeUri] = JsonSchemas.ComposeFiles },
    };
}
