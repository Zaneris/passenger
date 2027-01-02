using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Xaml.Features;

namespace Passenger.App.CSharp;

/// <summary>A settings file's configuration, known from what the app reads (the extension's one reading of a project's
/// keys, through <see cref="Handlers.ConnectionReads"/>, of every project whose code the program runs): completion of a
/// section's keys and of a value's choices in appsettings*.json and the program's secrets.json, merged ahead of the JSON
/// server's items; the hover card's type of a key; and Go to Declaration from a key there to the options property or the
/// code that reads it.</summary>
internal sealed class SettingsAssist(AssistContext context, CodeCompletion completion, CodeNavigation navigation) : LanguageAssist
{
    /// <summary>The projects a settings file or a secrets.json configures (the session's <see cref="ProjectSession.ConfiguredBy"/>).</summary>
    public Func<string, IReadOnlyList<ConfigurationProject>>? ConfiguredBy { get; set; }

    /// <summary>The settings file shown, a JSON file that configures some of the folder's projects; null for any other.</summary>
    private (WebDocument Json, OpenDocument Document, IReadOnlyList<ConfigurationProject> Projects)? Shown =>
        context.Editors.Active is { } shown ? SettingsOf(shown) : null;

    /// <summary>A settings file, a JSON file that configures some of the folder's projects; null for any other.</summary>
    private (WebDocument Json, OpenDocument Document, IReadOnlyList<ConfigurationProject> Projects)? SettingsOf(OpenDocument document) =>
        context.WebOf(document) is { Kind: WebServerKind.Json } json && ConfiguredBy?.Invoke(document.Path) is { Count: > 0 } projects
            ? (json, document, projects) : null;

    /// <summary>The keys and values the code reads, ahead of the JSON server's items; alone where no JSON server runs.</summary>
    public override async Task<bool> CompleteAsync(string? trigger, bool incomplete)
    {
        if (Shown is not ({ } web, _, _))
        {
            return false;
        }
        if (web.Lsp is not { } lsp)
        {
            await StartSettingsCompletion(web);
            return true;
        }
        await completion.ServerListAsync(lsp, trigger, incomplete, web,
            async (text, caret, cancel) => await SettingsCompletionAsync(web, text, caret, cancel) is { } own ? new CodeCompletion.OwnItems(own.Start, own.Items, own.Tail) : null);
        return true;
    }

    /// <summary>The JSON server's card, then the type the code reads the key as and what declares it.</summary>
    public override async Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel)
    {
        if (SettingsOf(document) is not ({ } web, _, { } projects))
        {
            return false;
        }
        if (web.Lsp is { } lsp)
        {
            await QuickInfo.ServerHoverAsync(lsp, card, offset, cancel);
        }
        if (await SettingsHoverAsync(document, projects, offset, cancel) is { } configured)
        {
            cancel.ThrowIfCancellationRequested();
            card.AddText(configured);
        }
        return true;
    }

    /// <summary>Go to Declaration from a key in a settings file or a secrets.json; false where the caret is on no key, for
    /// the JSON server's.</summary>
    public override Task<Action?> DefinitionAsync(int offset) => GoToDeclarationAsync(context, navigation, offset);

    /// <summary>Where Go to Declaration goes from a key in a settings file or a secrets.json: the options property it sets,
    /// else the code that reads it or binds its section; null where the offset is on no key.</summary>
    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (SettingsOf(document) is not (_, _, { } projects) || await SettingsDeclaredAsync(document, projects, offset) is not (string key, IReadOnlyList<ConfigurationKey> declared))
        {
            return null;
        }
        return new Declared([.. declared.Select(k => new LspLocation(DocumentUris.FromPath(k.Path!), new LspRange(new LspPosition(k.At!.Line, k.At.Character), new LspPosition(k.End!.Line, k.End.Character))))],
            AssistWords.NoCodeReads(Plural.Either(Words.Names(projects.Select(p => p.Name))), Words.Verbatim(key))) { Names = [.. declared.Select(k => (Words?)Words.Verbatim(k.Owner ?? $"{k.Key} ({k.Kind})"))] };
    }

    /// <summary>What the hover card says of a key in a settings file: the type the code reads it as and what declares it.</summary>
    private async Task<Words?> SettingsHoverAsync(OpenDocument document, IReadOnlyList<ConfigurationProject> projects, int offset, CancellationToken cancel)
    {
        if (SettingsKeyAt(document.Text.Snapshot.ToString(), offset) is not { } key)
        {
            return null;
        }
        string[] segments = key.Split(':');
        ConfigurationKey? read = (await KeysOfAsync(context.CSharp, CodeOf(projects), cancel)).Where(k => k.Kind == ConfigurationKinds.Option ? ConfigurationFiles.Matches(k.Key, segments)
            : k.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).OrderBy(k => k.Kind == ConfigurationKinds.Option ? 0 : 1).FirstOrDefault();
        if (read is null)
        {
            return null;
        }
        Words typed = AssistWords.NameIs(Words.Verbatim(key), Words.Verbatim(read.TypeName));
        Words said = read.Owner is { } owner ? AssistWords.OwnedBy(typed, Words.Verbatim(owner)) : read.Kind == ConfigurationKinds.Read ? AssistWords.ReadByCode(typed) : typed;
        return read.Values is { Count: > 0 } names ? Clauses.Below(said, AssistWords.OneOf(Words.Verbatim(string.Join(", ", names)))) : said;
    }

    /// <summary>The projects whose code runs with the programs' configurations (<see cref="ConfigurationProject.Code"/>), each once.</summary>
    private static IReadOnlyList<string> CodeOf(IReadOnlyList<ConfigurationProject> programs) => [.. programs.SelectMany(p => p.Code).Distinct(PathNames.Comparer)];

    /// <summary>The kind a configuration key is listed as: a property's.</summary>
    private const CompletionItemKind KeyItemKind = CompletionItemKind.Property;

    /// <summary>Every configuration key the code of the projects named reads or binds (<see cref="ConfigurationOfAsync"/>).</summary>
    internal static async Task<IReadOnlyList<ConfigurationKey>> KeysOfAsync(CSharpService? csharp, IReadOnlyList<string> projects, CancellationToken cancel = default) =>
        (await ConfigurationOfAsync(csharp, projects, cancel))?.Keys ?? [];

    /// <summary>The JSON files the code of the projects named adds to its configuration by name, AddJsonFile's
    /// (<see cref="ConfigurationOfAsync"/>), each with its project, where <see cref="AppSettingsFiles.Loaded"/> places it.</summary>
    internal static async Task<IReadOnlyList<(string Project, string File)>> LoadedOfAsync(CSharpService? csharp, IReadOnlyList<string> projects,
        CancellationToken cancel = default) =>
        [.. ((await ConfigurationOfAsync(csharp, projects, cancel))?.Files ?? []).Select(f => (f.Project, File: AppSettingsFiles.Loaded(f.Project, f.Path)))
            .Where(loaded => loaded.File is not null).Select(loaded => (loaded.Project, loaded.File!)).Distinct()];

    /// <summary>What all the code that runs with some code's programs reads of its configuration and gives it
    /// (<see cref="ConfiguredCode.Code"/>); null without the server.</summary>
    internal static Task<ConnectionReadsFound?> WholeOfAsync(CSharpService? csharp, ConfiguredCode code, CancellationToken cancel = default) =>
        ConfigurationOfAsync(csharp, code.Code, cancel);

    /// <summary>A section as the code reads it, as JSON to be filled in: each name its options class or a read has under it, with
    /// the value it has without the configuration, else its type's empty one; those left out whose value the code works out, or
    /// that may go without one no text can stand for. Null where the code names nothing under it.</summary>
    internal static System.Text.Json.Nodes.JsonObject? SectionOf(IReadOnlyList<ConfigurationKey> keys, string section)
    {
        string[] path = section.Split(':');
        System.Text.Json.Nodes.JsonObject made = [];
        // The options class's own names over a read's.
        foreach (ConfigurationKey key in keys.Where(k => k.Kind is ConfigurationKinds.Option or ConfigurationKinds.Read).OrderBy(k => k.Kind == ConfigurationKinds.Option ? 0 : 1))
        {
            string[] segments = key.Key.Split(':');
            if (segments.Length <= path.Length || segments[path.Length] == "*" || !path.SequenceEqual(segments.Take(path.Length), StringComparer.OrdinalIgnoreCase)
                || made.Any(m => m.Key.Equals(segments[path.Length], StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            string name = segments[path.Length];
            if (segments.Length > path.Length + 1 || key.Type == ConfigurationTypes.Object)
            {
                if (SectionOf(keys, $"{section}:{name}") is { } nested)
                {
                    made[name] = nested;
                }
            }
            else if (Unfilled(key) is { } value)
            {
                made[name] = value;
            }
        }
        return made.Count == 0 ? null : made;
    }

    /// <summary>What stands for a key's value until the person gives it; null for one better left out.</summary>
    private static System.Text.Json.Nodes.JsonNode? Unfilled(ConfigurationKey key)
    {
        bool optional = key.TypeName.EndsWith('?');
        return key switch
        {
            { Initial: { Length: > 0 } initial } => System.Text.Json.Nodes.JsonNode.Parse(initial),
            { Initial: not null } => null,
            { Type: ConfigurationTypes.Boolean } when !optional => false,
            { Type: ConfigurationTypes.Number } when !optional => 0,
            { Type: ConfigurationTypes.Enum, Values: [{ } first, ..] } when !optional => first,
            { Type: ConfigurationTypes.Array } => new System.Text.Json.Nodes.JsonArray(),
            { Type: ConfigurationTypes.Dictionary } => new System.Text.Json.Nodes.JsonObject(),
            // A type read from a string of its own form (a TimeSpan, a Guid) takes no empty one.
            { Type: ConfigurationTypes.String } when key.TypeName.TrimEnd('?') is "string" || !key.Guarded => string.Empty,
            _ => null,
        };
    }

    /// <summary>What the code of the projects named reads of its configuration, asked of Passenger's extension for the code as
    /// the server holds it; null without the server.</summary>
    private static async Task<ConnectionReadsFound?> ConfigurationOfAsync(CSharpService? csharp, IReadOnlyList<string> projects, CancellationToken cancel)
    {
        if (csharp?.Session is not { } roslyn || projects.Count == 0)
        {
            return null;
        }
        try
        {
            return await roslyn.ExtensionAsync<ConnectionReadsFound>(Handlers.ConnectionReads, new ConnectionReadsRequest(projects, Keys: true), cancel);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>What completion offers in a settings file or a project's secrets.json where a key or a value is typed: the
    /// section's keys the code reads or binds (an options class's properties with their types), those the object has already
    /// left out, or a bool's and an enum's values; with where they go and the text after the caret they replace (a name's
    /// closing quote). Null in any other file, or where the code reads nothing there.</summary>
    private async Task<(int Start, IReadOnlyList<CompletionItem> Items, string Tail)?> SettingsCompletionAsync(WebDocument web, TextSnapshot text, int caret,
        CancellationToken cancel)
    {
        if (web.Kind != WebServerKind.Json || context.Editors.Active is not { } document || ConfiguredBy?.Invoke(document.Path) is not { Count: > 0 } projects)
        {
            return null;
        }
        string written = text.ToString();
        if (JsonSpot.At(written, caret) is not { } spot)
        {
            return null;
        }
        IReadOnlyList<ConfigurationKey> keys = await KeysOfAsync(context.CSharp, CodeOf(projects), cancel);
        string[] path = [.. spot.Path.SelectMany(name => name.Split(':'))];
        IReadOnlyList<CompletionItem> items = spot.AtName ? KeyItems(keys, path, spot, written) : ValueItems(keys, [.. path, .. (spot.Property ?? string.Empty).Split(':')]);
        return items.Count == 0 ? null : (spot.Start, items, caret < spot.End ? written[caret..spot.End] : string.Empty);
    }

    /// <summary>A settings file's keys and values listed with no JSON server to merge them with (none runs without Node.js).</summary>
    private async Task StartSettingsCompletion(WebDocument web)
    {
        CancellationTokenSource cancel = completion.Asking();
        int caret = context.Caret;
        TextSnapshot asked = context.Editor.Document.Snapshot;
        TextDocument document = context.Editor.Document;
        (int Start, IReadOnlyList<CompletionItem> Items, string Tail)? found = await SettingsCompletionAsync(web, asked, caret, cancel.Token);
        if (cancel.IsCancellationRequested || context.Editor.Document != document)
        {
            return;
        }
        if (document.Snapshot != asked)
        {
            // Typed on meanwhile: the list is made for the text as it stands now, as no later key asks for one.
            await StartSettingsCompletion(web);
            return;
        }
        if (found is not { } own)
        {
            return;
        }
        completion.Open(new CodeCompletion.Completion(own.Items, own.Start, [], false)
        {
            Settings = true,
            Tail = own.Tail,
            Lead = own.Start < caret ? asked.GetText(own.Start, caret - own.Start) : string.Empty,
        });
    }

    /// <summary>The keys the code reads or binds one level under a section, each once: its type and what declares it where the
    /// key holds a value, else a section; a name the object has already left out.</summary>
    private static IReadOnlyList<CompletionItem> KeyItems(IReadOnlyList<ConfigurationKey> keys, string[] path, JsonSpot spot, string written)
    {
        Dictionary<string, ConfigurationKey?> offered = new(StringComparer.OrdinalIgnoreCase);
        foreach (ConfigurationKey key in keys)
        {
            string[] segments = key.Key.Split(':');
            if (key.Key.Length == 0 || segments.Length <= path.Length || segments[path.Length] == "*"
                || !segments.Take(path.Length).Zip(path).All(p => p.First == "*" || p.First.Equals(p.Second, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            string name = segments[path.Length];
            bool leaf = segments.Length == path.Length + 1;
            // The options property's own words over a read's or a section's.
            if (!offered.TryGetValue(name, out ConfigurationKey? known) || leaf && (known is null || known.Kind != ConfigurationKinds.Option && key.Kind == ConfigurationKinds.Option))
            {
                offered[name] = leaf ? key : known;
            }
        }
        string typed = spot.Typed(written, Math.Min(spot.End, written.Length));
        int after = spot.End;
        while (after < written.Length && char.IsWhiteSpace(written[after]))
        {
            after++;
        }
        bool named = after < written.Length && written[after] == ':';
        bool more = after < written.Length && written[after] == '"';
        return [.. offered.Where(o => !spot.Names.Any(n => n.Equals(o.Key, StringComparison.OrdinalIgnoreCase) && !n.Equals(typed, StringComparison.Ordinal)))
            .OrderBy(o => o.Key, StringComparer.OrdinalIgnoreCase).Select(o => new CompletionItem
            {
                Label = o.Key,
                Kind = KeyItemKind,
                Said = o.Value is { } key ? key.Owner is { } owner ? Words.Code($"{key.TypeName} — {owner}") : AssistWords.SettingReadDetail(Words.Code(key.TypeName)) : AssistWords.SettingsSectionDetail,
                InsertText = named ? Quoted(o.Key) : $"{Quoted(o.Key)}: {Placeholder(o.Value)}{(more ? "," : string.Empty)}",
                InsertTextFormat = InsertTextFormat.Snippet,
                SortText = " " + o.Key,
            })];

        static string Quoted(string name) => System.Text.Json.JsonSerializer.Serialize(name, JsonText.Written).Replace("$", "\\$", StringComparison.Ordinal);

        static string Placeholder(ConfigurationKey? key) => key?.Type switch
        {
            ConfigurationTypes.Boolean => "${1:false}",
            ConfigurationTypes.Number => "${1:0}",
            ConfigurationTypes.Enum when key.Values is [{ } first, ..] => $"\"${{1:{first}}}\"",
            ConfigurationTypes.Array => "[$1]",
            ConfigurationTypes.Object or ConfigurationTypes.Dictionary or null => "{$1}",
            _ => "\"$1\"",
        };
    }

    /// <summary>A key's values where its type has few: a bool's true and false, an enum's names.</summary>
    private static IReadOnlyList<CompletionItem> ValueItems(IReadOnlyList<ConfigurationKey> keys, string[] key)
    {
        ConfigurationKey? typed = keys.Where(k => k.Type is ConfigurationTypes.Boolean or ConfigurationTypes.Enum && ConfigurationFiles.Matches(k.Key, key))
            .OrderBy(k => k.Kind == ConfigurationKinds.Option ? 0 : 1).FirstOrDefault();
        return typed switch
        {
            { Type: ConfigurationTypes.Boolean } => [.. new[] { "true", "false" }.Select(v => new CompletionItem { Label = v, Kind = CompletionItemKind.Value, Said = Words.Code(typed.TypeName), InsertText = v, SortText = " " + v })],
            { Type: ConfigurationTypes.Enum, Values: { } names } => [.. names.Select(v => new CompletionItem
            {
                Label = v,
                Kind = CompletionItemKind.EnumMember,
                Said = Words.Code(typed.TypeName),
                InsertText = System.Text.Json.JsonSerializer.Serialize(v, JsonText.Written),
                SortText = " " + v,
            })],
            _ => [],
        };
    }

    /// <summary>The key at an offset of a settings file and what declares it in the projects' code: the options properties it
    /// sets first, then the bindings of its section, then the reads; null where the offset is on no key.</summary>
    private async Task<(string Key, IReadOnlyList<ConfigurationKey> Declared)?> SettingsDeclaredAsync(OpenDocument document, IReadOnlyList<ConfigurationProject> projects, int offset)
    {
        if (SettingsKeyAt(document.Text.Snapshot.ToString(), offset) is not { } key)
        {
            return null;
        }
        IReadOnlyList<ConfigurationKey> found = await KeysOfAsync(context.CSharp, CodeOf(projects));
        string[] segments = key.Split(':');
        return (key, [.. found.Where(k => k.Path is not null && k.At is not null && k.End is not null && k.Key.Length > 0
                && (k.Kind == ConfigurationKinds.Option ? ConfigurationFiles.Matches(k.Key, segments) : k.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(k => k.Kind switch { ConfigurationKinds.Option => 0, ConfigurationKinds.Binding => 1, _ => 2 })
            .DistinctBy(k => (k.Path, k.At!.Line, k.At.Character))]);
    }

    /// <summary>The key whose name, or whose value, an offset of a configuration file is on, its sections joined by ':'.</summary>
    internal static string? SettingsKeyAt(string text, int offset)
    {
        if (JsonSpot.At(text, offset) is not { } spot)
        {
            return null;
        }
        string? name = spot.AtName
            ? spot.End > spot.Start && text[spot.Start] == '"' ? Unquoted(text[spot.Start..spot.End]) : null
            : spot.Property;
        return name is { Length: > 0 } ? string.Join(':', [.. spot.Path, name]) : null;

        static string Unquoted(string written)
        {
            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<string>(written.EndsWith('"') && written.Length > 1 ? written : written + "\"") ?? string.Empty;
            }
            catch (System.Text.Json.JsonException)
            {
                return written.Trim('"');
            }
        }
    }
}
