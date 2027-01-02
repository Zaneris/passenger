using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using Passenger.App.History;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Mcp;

/// <summary>The IDE's own windows for an agent: Settings through the settings store as the dialog's OK changes them, Find in
/// Files over the window's scopes and masks, Local History's versions and its revert, and what the Problems and Build windows
/// list beyond a file's diagnostics and a build's answer.</summary>
public sealed partial class PassengerTools
{
    /// <summary>How long a search waits for the folder's files to be walked, as the folder opens.</summary>
    private static readonly TimeSpan IndexLimit = TimeSpan.FromSeconds(60);

    /// <summary>How long a look at Local History waits for what has happened to be recorded.</summary>
    private static readonly TimeSpan HistoryLimit = TimeSpan.FromSeconds(20);

    // Settings

    /// <summary>Whether what Settings shows a setting by, its row's label, holds a word.</summary>
    private static bool LabelsSetting(string member, string word) =>
        Declared.All.Any(s => s.Member == member && s.Row?.Label.English.Contains(word, StringComparison.OrdinalIgnoreCase) == true);

    private Task<SettingsInfo> GetSettings(string? query, CancellationToken cancel) => OnUi(cancel, async () =>
    {
        // Looked at every 50 ms: the .editorconfig files are those the folder's walk lists.
        await Until(() => !Session.Index.IsWalking, IndexLimit, cancel);
        EditorConfigLines said = await Session.EditorConfigs.ReadAsync();
        Dictionary<string, IReadOnlyList<string>> over = Declared.All.Where(s => s.Row?.Over is not null).GroupBy(s => s.Member)
            .Select(g => (g.Key, Lines: g.SelectMany(s => said.Of(s.Row!.Over!)).Select(l => l.Said.English).Distinct(StringComparer.Ordinal).ToArray()))
            .Where(g => g.Lines.Length > 0).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Lines, StringComparer.Ordinal);
        JsonObject own = SettingsNode(window.Settings);
        JsonObject values = SettingsNode(Declared.InForce(window.Settings));
        // A font's own names alone: the families installed (hundreds) are said by their count, each taken by its name.
        Dictionary<string, (IReadOnlyList<string> Choices, string? Note)> fonts = [];
        foreach (FontSetting font in Declared.All.OfType<FontSetting>())
        {
            IReadOnlyList<string> installed = await font.InstalledAsync();
            fonts[font.Property] = (font.Offered, installed.Count == 0 ? null
                : AgentAnswers.More(installed.Count, "installed family", "ide_set takes any by its name, and refuses one not installed here", "installed families"));
        }
        return new SettingsInfo(window.SettingsKept, [.. SettingProperties.Where(p => string.IsNullOrWhiteSpace(query) || p.Key.Contains(query, StringComparison.OrdinalIgnoreCase) || LabelsSetting(p.Value.Name, query)).Select(p =>
        {
            Type type = Nullable.GetUnderlyingType(p.Value.PropertyType) ?? p.Value.PropertyType;
            (double Min, double Max)? range = SettingRange(p.Key, p.Value);
            (IReadOnlyList<string> Choices, string? Note)? font = fonts.TryGetValue(p.Value.Name, out (IReadOnlyList<string>, string?) offered) ? offered : null;
            bool vimKeys = p.Value.Name == Declared.VimKeysToKeymap.Property;
            bool language = p.Value.Name == nameof(AppSettings.DisplayLanguage);
            IReadOnlyList<string>? choices = type.IsEnum ? Enum.GetNames(type) : vimKeys ? VimKeysSetting.Keys
                : language ? [.. LanguageSetting.Values.OfType<string>()] : font?.Choices;
            return new SettingInfo(p.Key, JsonSerializer.SerializeToElement(values[p.Key]), SettingKind(p.Value), choices, range?.Min, range?.Max)
            {
                Note = font?.Note ?? ThemeNote(p.Value.Name) ?? (vimKeys ? VimKeysNote() : null) ?? (language ? LanguageNote : null) ?? UntilSet(p.Value.Name, own[p.Key], values[p.Key]),
                EditorConfig = over.GetValueOrDefault(p.Key),
                Repository = window.RepositorySays(p.Key)?.English,
            };
        })]);
    });

    [McpServerTool(Name = McpTools.IdeSet, Title = "Change settings", Destructive = true), Description(
        "Changes settings: changes maps each name ide_find of settings lists to a JSON value of its kind " +
        "({\"editorFontSize\": 15, \"theme\": \"Dark\"}): a number brought into its range, text (null for none), a choice by " +
        "name, an object's members to change. Anything Settings lacks or refuses is refused, changing nothing. On a person's window the " +
        "change is theirs, kept; Enable MCP server, agentFolders and each setting naming a program Passenger runs or a server it asks are theirs alone. Returns each as it was and is now.")]
    public Task<IReadOnlyList<SettingChange>> SetSettings(
        Dictionary<string, JsonElement> changes,
        CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        if (changes is not { Count: > 0 })
        {
            throw new ArgumentException("Name at least one setting to change, with its new value; ide_find of settings lists them");
        }
        // A theme is taken from its source first, as choosing it in Settings takes it, so the change below wears it at once.
        AppSettings first = window.Settings;
        AppSettings themed = Asked(first, changes, []);
        foreach ((SourcedTheme? theme, SourcedTheme? worn, bool code) in ((SourcedTheme?, SourcedTheme?, bool)[])[(themed.Look, first.Look, false), (themed.ColourScheme, first.ColourScheme, true)])
        {
            if (theme is not null && theme != worn && await ThemeListing.TakeAsync(theme, code) is { } unlisted)
            {
                throw new ArgumentException($"{unlisted.English}; nothing changed");
            }
        }
        AppSettings before = window.Settings;
        JsonObject was = SettingsNode(Declared.InForce(before));
        List<string> named = [];
        AppSettings asked = Asked(before, changes, named);
        if (Declared.All.Select(s => s.Refused(before, asked)).FirstOrDefault(r => r is not null) is { } refused)
        {
            throw new ArgumentException($"{refused}; Settings refuses it too, and nothing changed");
        }
        if (window.WhyNotSet(asked) is { } held)
        {
            throw new ArgumentException($"{held.English}; nothing changed");
        }
        window.ApplySettings(asked);
        JsonObject now = SettingsNode(window.Settings);
        JsonObject shown = SettingsNode(Declared.InForce(window.Settings));
        JsonObject wanted = SettingsNode(asked);
        return (IReadOnlyList<SettingChange>)[.. named.Distinct().Select(name =>
        {
            (double Min, double Max)? range = SettingRange(name, SettingProperties[name]);
            string? note = JsonNode.DeepEquals(now[name], wanted[name]) ? null
                : range is { } bounds ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"brought into its range, {bounds.Min} to {bounds.Max}") : "set back to what Settings allows";
            return new SettingChange(name, JsonSerializer.SerializeToElement(was[name]), JsonSerializer.SerializeToElement(shown[name]), note ?? UntilSet(SettingProperties[name].Name, now[name], shown[name]));
        })];
    });

    /// <summary>The settings an agent's changes make of <paramref name="before"/>, each setting changed added to
    /// <paramref name="named"/>; one Settings lacks, or the person's alone (<see cref="AppSettings.PersonsAlone"/>), refused.</summary>
    private static AppSettings Asked(AppSettings before, Dictionary<string, JsonElement> changes, List<string> named)
    {
        JsonObject next = SettingsNode(before);
        foreach ((string given, JsonElement value) in changes)
        {
            string name = SettingProperties.Keys.FirstOrDefault(k => k == given) ?? SettingProperties.Keys.FirstOrDefault(k => k.Equals(given, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Settings has no setting {given}; the settings tool lists those it has");
            PropertyInfo property = SettingProperties[name];
            if (AppSettings.PersonsAlone(property.Name, name) is { } persons)
            {
                throw new InvalidOperationException($"{persons.English}; nothing changed");
            }
            next[name] = SettingValue(name, property, next[name], value);
            named.Add(name);
        }
        return SettingsOf(next);
    }

    /// <summary>How the Ctrl keys Vim mode shares with the keymap are given, and what each does on either side.</summary>
    private string VimKeysNote() =>
        "the keys the keymap takes from Vim mode, any of choices with a space between each, the rest Vim mode's: "
        + VimKeysSetting.Described(stroke => SettingsDialog.KeymapDoes(window.Actions, stroke));

    /// <summary>How the language the window's words are in is given: a tag of its choices, as Settings lists them.</summary>
    private const string LanguageNote = "null follows the system's languages; a language no installed font draws is refused, as Settings greys it";

    /// <summary>What says where a value in force comes from while the person's own is unset: the theme, or this copy.</summary>
    private static string? UntilSet(string property, JsonNode? own, JsonNode? inForce) =>
        own is not null || inForce is null ? null
            : property == nameof(AppSettings.GetPreviewReleases) ? "follows this copy until set: on in a preview, off in a stable release"
            : "the theme's until set; null follows the theme again";

    /// <summary>How a theme or code colour scheme is named, with some of Passenger's themes repository's.</summary>
    private static string? ThemeNote(string property) => property switch
    {
        nameof(AppSettings.Look) => $"null for Passenger's own, or {{\"source\", \"name\"}}: {ThemeSource.BuiltIn.Name} holds {Plural.Listed(ThemeSource.Carried)}, "
            + $"carried with Passenger; {ThemeSource.RepositoryName} holds {string.Join(", ", ThemeSource.FormerlyCarried)} among others; themeSources lists the person's sources",
        nameof(AppSettings.ColourScheme) => $"null for the theme's own, or {{\"source\", \"name\"}}: {ThemeSource.RepositoryName} holds {ThemeSource.FormerScheme} among others",
        _ => null,
    };

    /// <summary>Every setting by its name in settings.json, as the settings store writes them.</summary>
    private static readonly IReadOnlyDictionary<string, PropertyInfo> SettingProperties = typeof(AppSettings)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
        .ToDictionary(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name), p => p, StringComparer.Ordinal);

    private static JsonObject SettingsNode(AppSettings settings) => (JsonObject)JsonSerializer.SerializeToNode(settings, StateFile.Options)!;

    private static AppSettings SettingsOf(JsonObject node) => node.Deserialize<AppSettings>(StateFile.Options) ?? new AppSettings();

    /// <summary>A setting's kind as an agent writes its value.</summary>
    private static string SettingKind(PropertyInfo property)
    {
        Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return type == typeof(bool) ? "boolean"
            : type == typeof(int) ? "integer"
            : type == typeof(double) ? "number"
            : type == typeof(string) ? "text"
            : type.IsEnum ? "choice"
            : "object";
    }

    /// <summary>The range Settings brings a number into, found by asking <see cref="AppSettings.Clamped"/> itself; null for a
    /// setting it leaves be.</summary>
    private static (double Min, double Max)? SettingRange(string name, PropertyInfo property)
    {
        Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (type != typeof(int) && type != typeof(double))
        {
            return null;
        }
        double low = Probe(int.MinValue);
        double high = Probe(int.MaxValue);
        return low == int.MinValue && high == int.MaxValue ? null : (low, high);

        double Probe(int value)
        {
            JsonObject node = SettingsNode(new AppSettings());
            node[name] = value;
            return Convert.ToDouble(property.GetValue(SettingsOf(node).Clamped()), System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>An agent's value for a setting as settings.json holds it: a choice by its name, an object's members over those
    /// it has; one of another kind refused, saying the kind.</summary>
    private static JsonNode? SettingValue(string name, PropertyInfo property, JsonNode? current, JsonElement value)
    {
        Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        JsonNode? given = JsonNode.Parse(value.GetRawText());
        if (type.IsEnum)
        {
            // An unknown name would read as no value, which Clamped puts back to the default without a word.
            return value.ValueKind == JsonValueKind.String && Enum.TryParse(type, value.GetString(), ignoreCase: true, out object? chosen) && Enum.IsDefined(type, chosen!)
                ? JsonValue.Create(Enum.GetName(type, chosen!))
                : throw new ArgumentException($"{name} is one of {string.Join(", ", Enum.GetNames(type))}, not {value.GetRawText()}");
        }
        if (current is JsonObject members && given is JsonObject changed)
        {
            JsonObject merged = (JsonObject)members.DeepClone();
            foreach ((string member, JsonNode? to) in changed)
            {
                merged[member] = to?.DeepClone();
            }
            given = merged;
        }
        try
        {
            if (given is null && property.PropertyType.IsValueType && Nullable.GetUnderlyingType(property.PropertyType) is null)
            {
                throw new JsonException();
            }
            _ = given.Deserialize(property.PropertyType, StateFile.Options);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or NotSupportedException)
        {
            throw new ArgumentException($"{name} takes {(SettingKind(property) is "integer" or "object" ? "an" : "a")} {SettingKind(property)}, not {value.GetRawText()}", error);
        }
        return given;
    }

    // Find in Files

    [McpServerTool(Name = McpTools.CodeFindText, Title = "Find in Files", ReadOnly = true), Description(
        "Every match of text in the folder's files: an open file as the editor has it, every " +
        "other text file on disk (binary and very large files left out, and build output, dependencies and version control " +
        "unless the directory scope is inside one), each with its line's text, at most limit (1000; capped says so); stopped names the files a regex ran too long in. scope: solution (the default; project or directory given alone takes its own), project (project, a .shproj too), " +
        "directory (directory, its subdirectories unless recursive is false), openFiles, currentFile or recentlyViewed. mask: " +
        "names by * and ?, comma-separated, ! leaving one out (\"*.cs, !*.g.cs\").")]
    public Task<FindInFilesResult> FindInFiles(string text, bool matchCase = false, bool wholeWords = false, bool regex = false,
        string? scope = null,
        string? project = null,
        string? directory = null,
        bool recursive = true,
        string? mask = null,
        int limit = 200, CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        (SearchQuery query, SearchScope chosen) = Search(text, matchCase, wholeWords, regex, scope, project, directory, recursive, mask);
        // Looked at every 50 ms: an index cleared as its folder closes, or another folder's, says nothing to this wait.
        await Until(() => !Session.Index.IsWalking, IndexLimit, cancel);
        (FilesFound searched, _) = Reached(await window.FindInFilesAsync(query, chosen, cancel), changes: false);
        IReadOnlyList<SearchMatch> found = searched.Matches;
        FindInFilesResult result = new(found.Count, found.Count >= FileSearch.MostMatches, [], searched.Stopped.Count == 0 ? null : [.. searched.Stopped.Select(Relative)]);
        List<Place> asked = [.. found.Take(Math.Clamp(limit, 1, FileSearch.MostMatches)).Select(m => new Place(Relative(m.Path), m.Line + 1, m.Column + 1, AgentAnswers.Line(m.LineText, m.Column + 1)))];
        int kept = AgentAnswers.Fitting(asked, Size, Room(result));
        return result with
        {
            Matches = kept == asked.Count ? asked : [.. asked.Take(kept)],
            More = kept == found.Count ? null : AgentAnswers.More(found.Count - kept, "match", kept < asked.Count ? "directory, mask or a narrower text lists fewer at once"
                : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"a larger limit lists them, at most {FileSearch.MostMatches:N0}"), "matches"),
        };
    });

    [McpServerTool(Name = McpTools.CodeEdit, Title = "Edit a file, or replace everywhere", Destructive = true), Description(
        "Replaces text in one file (path) as the editor does: oldText exactly as the file has it (case, spaces and indentation; lines " +
        "joined by \n), found once (every time with all), becomes newText (empty deletes it), kept by Local " +
        "History. Returns where it changed and those lines as they are now, numbered as code_read's. Text not " +
        "there, or there more than once without all, changes nothing and says so. A new file is written on disk; a symbol's " +
        "every use, renamed (code_rename).\n" +
        "With everywhere, and no path, every match of oldText code_find_text finds by the same matchCase, wholeWords, regex, scope, project, " +
        "directory, recursive and mask, as one Undo step: a closed file's in its own encoding (UTF-8 where that cannot hold newText, as the " +
        "answer says). A regex's newText takes its groups ($1, ${name}) and \\n, \\t, \\\\ for a line break, a tab, a backslash; every line " +
        "break is written as the file's own. Returns how many matches in which files, and each file left as it was with why.")]
    public Task<string> CodeEdit(string oldText, string newText, string? path = null, bool all = false, bool everywhere = false, bool matchCase = false, bool wholeWords = false,
        bool regex = false, string? scope = null, string? project = null, string? directory = null, bool recursive = true, string? mask = null, CancellationToken cancel = default)
    {
        string kind = Chosen(McpTools.CodeEdit, nameof(everywhere), everywhere ? "true" : "false", ["true", "false"],
            new Taken(nameof(path), path is not null, ["false"]), new Taken(nameof(all), all, ["false"]), new Taken(nameof(matchCase), matchCase, ["true"]),
            new Taken(nameof(wholeWords), wholeWords, ["true"]), new Taken(nameof(regex), regex, ["true"]), new Taken(nameof(scope), scope is not null, ["true"]),
            new Taken(nameof(project), project is not null, ["true"]), new Taken(nameof(directory), directory is not null, ["true"]), new Taken(nameof(recursive), !recursive, ["true"]),
            new Taken(nameof(mask), mask is not null, ["true"]));
        return kind == "true" ? ReplaceInFiles(oldText, newText, matchCase, wholeWords, regex, scope, project, directory, recursive, mask, cancel)
            : Edit(path ?? throw new ArgumentException($"{McpTools.CodeEdit} needs path, the file to change, or everywhere true"), oldText, newText, all, cancel);
    }

    /// <summary>Whether a call of code_edit replaces in files wherever its text is found.</summary>
    internal static bool ReplacesEverywhere(IEnumerable<(string Name, JsonElement Value)> arguments) => arguments.Any(a => a is { Name: "everywhere", Value.ValueKind: JsonValueKind.True });

    public Task<string> ReplaceInFiles(string text, string replacement, bool matchCase = false, bool wholeWords = false, bool regex = false,
        string? scope = null,
        string? project = null,
        string? directory = null,
        bool recursive = true,
        string? mask = null,
        CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        (SearchQuery query, SearchScope chosen) = Search(text, matchCase, wholeWords, regex, scope, project, directory, recursive, mask);
        // Looked at every 50 ms: an index cleared as its folder closes, or another folder's, says nothing to this wait.
        await Until(() => !Session.Index.IsWalking, IndexLimit, cancel);
        (FilesFound? every, Words? why) = await window.FindEveryMatchAsync(query, chosen, cancel);
        (FilesFound searched, IReadOnlyList<string> unreached) = Reached(every ?? throw new RefusedException(why!), changes: true);
        IReadOnlyList<SearchMatch> found = searched.Matches;
        string? outside = unreached.Count == 0 ? null : $"not replaced: {string.Join("; ", unreached.Select(p => Refusals.OutOfReach(p, Session.Folder, changes: true).English))}";
        if (found.Count == 0)
        {
            return searched.StoppedIn(Relative) is { } stopped ? $"Nothing was replaced: {stopped.English}"
                : outside is not null ? $"Nothing was replaced: {outside}" : "Nothing matches, so nothing was replaced";
        }
        List<string> files = [.. searched.Replaceable.Select(m => m.Path).Distinct()];
        if (await Editors.ClearAsync(files) is { } held)
        {
            throw new InvalidOperationException(held.English);
        }
        FilesReplaced done = await window.ReplaceInFilesAsync(query, replacement, searched);
        List<string> said = [.. done.Converted.Select(c => c.English), .. outside is null ? [] : new[] { outside }];
        // The open files' saves are the replace's, in its change set; what the person saves meanwhile stays theirs.
        using (done.Named?.Own())
        {
            foreach (OpenDocument open in Editors.Documents.Where(d => d.IsModified && files.Contains(d.Path)).ToList())
            {
                if (!Editors.Save(open))
                {
                    said.Add($"{Relative(open.Path)} is changed in the editor but could not be saved");
                }
            }
        }
        if (await Passenger.App.Editors.EditorArea.LandedAsync(null, cancel) is { } unlanded)
        {
            said.Add(unlanded.English);
        }
        if (done.NotReplaced(Relative) is { } refused)
        {
            said.Add(refused.English);
        }
        IReadOnlyList<SearchMatch> changed = done.Replaced(found);
        if (changed.Count == 0)
        {
            throw new InvalidOperationException($"Nothing was replaced; {string.Join("; ", said)}");
        }
        string replaced = $"Replaced {FilesReplaced.Said(changed).English}: {AgentAnswers.Named([.. changed.Select(m => m.Path).Distinct().Select(Relative)], "file", FilesOfTheChange)}";
        return said.Count == 0 ? replaced : $"{replaced}; {string.Join("; ", said)}";
    });

    public Task<string> Edit(
        string path,
        string oldText,
        string newText,
        bool all = false,
        CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        if (string.IsNullOrEmpty(oldText))
        {
            throw new ArgumentException("Give oldText, the text to replace as the file has it; to add text, give the line before it as oldText and that line with the new text after it as newText");
        }
        Resolve(path, changes: true);
        OpenDocument document = await TextualAsync(path, cancel);
        TextSnapshot text = document.Text.Snapshot;
        string eol = document.Text.LineEnding;
        // A file's breaks can differ, and editor_text shows them alike: a line is found whichever ends it.
        List<TextRange> found = [.. LineEndings.Occurrences(text, oldText)];
        string name = Relative(document.Path);
        if (document.IsReadOnly)
        {
            throw new InvalidOperationException($"{ReadOnlyHere(document.Path, name)}, so nothing changed");
        }
        if (await Editors.ClearAsync([document.Path]) is { } held)
        {
            throw new InvalidOperationException(held.English);
        }
        if (found.Count == 0)
        {
            throw new InvalidOperationException($"{name} has no \"{Shorter(oldText)}\" as written (case, spaces and line breaks included), so nothing changed; code_read shows the file as the editor has it");
        }
        if (found.Count > 1 && !all)
        {
            int[] lines = [.. found.Select(o => text.GetLineFromOffset(o.Start) + 1).Distinct()];
            throw new InvalidOperationException($"{name} has \"{Shorter(oldText)}\" {Numbers.Said(found.Count)} times (lines {string.Join(", ", lines.Take(10))}{(lines.Length > 10 ? ", …" : "")}), so nothing changed: give more of the text around the one to change, or all true for every one");
        }
        List<TextEdit> edits = [.. found.Select(o => new TextEdit(o.Start, o.Length, LineEndings.Through(text.GetText(o), newText ?? string.Empty, eol)))];
        document.Text.BreakUndoGroup();
        document.Text.Edit(edits, document.Selections, TextEditing.MapThrough(document.Selections, edits));
        document.Text.BreakUndoGroup();
        // A save its encoding could not hold is written as UTF-8, which the agent is told as the status bar tells the person.
        string? converted = null;
        void Converted(object? sender, Words said) => converted = said.English;
        document.Converted += Converted;
        string saved;
        try
        {
            saved = Editors.SaveSaying(document) is { } refused ? $"not saved: {refused.English}" : "saved";
        }
        finally
        {
            document.Converted -= Converted;
        }
        if (saved == "saved" && await Passenger.App.Editors.EditorArea.LandedAsync(null, cancel) is { } unlanded)
        {
            saved = $"not saved: {unlanded.English}";
        }
        else if (converted is not null)
        {
            saved = $"saved ({converted})";
        }
        await Editors.MadeOnSaveAsync(cancel);
        if (window.WhyNotMade(document.Path) is { } unmade)
        {
            saved = $"{saved}. {unmade.English}";
        }
        // Each edit's lines as they are now: offsets move by what the edits before it added.
        TextSnapshot after = document.Text.Snapshot;
        List<(int First, int Last)> spans = [];
        int moved = 0;
        foreach (TextEdit edit in edits)
        {
            int start = edit.Start + moved;
            moved += edit.Text.Length - edit.Length;
            int first = after.GetLineFromOffset(start);
            int last = after.GetLineFromOffset(Math.Min(after.Length, start + edit.Text.Length));
            spans.Add((first, last));
        }
        System.Text.StringBuilder said = new($"Changed {name} {(edits.Count == 1 ? string.Create(CultureInfo.InvariantCulture, $"at line {spans[0].First + 1}") : $"in {Numbers.Said(edits.Count)} places")}, {saved}:");
        int shown = 0;
        int lastShown = -1;
        foreach ((int first, int last) in spans)
        {
            for (int line = Math.Max(first, lastShown + 1); line <= last && shown < MostEditLines; line++, shown++)
            {
                said.Append('\n').Append(string.Create(CultureInfo.InvariantCulture, $"{line + 1,6}\t{after.GetLineText(line)}"));
                lastShown = line;
            }
        }
        if (shown >= MostEditLines)
        {
            said.Append("\n…");
        }
        return said.ToString();
    });

    /// <summary>How many changed lines edit shows back.</summary>
    private const int MostEditLines = 40;

    private static string Shorter(string text) => TextCuts.To(text, 121);

    /// <summary>A search's matches in the files the agent may read, or with <paramref name="changes"/> change (<see
    /// cref="AgentReach"/>), and the files left out: one the person has open outside the folder, or one a link
    /// in it leads out to, is none of the agent's. One it reads that is read-only by where it lies stays, for Replace in
    /// Files to leave as it is, saying why, as the window's does (<see cref="ReadOnlyFiles"/>).</summary>
    private (FilesFound Kept, IReadOnlyList<string> LeftOut) Reached(FilesFound searched, bool changes)
    {
        List<string> left = [.. searched.Matches.Select(m => m.Path).Concat(searched.Stopped).Distinct(StringComparer.Ordinal)
            .Where(p => !Reaches(p, changes && !ReadOnlyFiles.Holds(p)))];
        return left.Count == 0 ? (searched, left) : (searched with
        {
            Matches = [.. searched.Matches.Where(m => !left.Contains(m.Path))],
            Stopped = [.. searched.Stopped.Where(p => !left.Contains(p))],
            Outside = [.. searched.Outside.Where(p => !left.Contains(p))],
            Generated = [.. searched.Generated.Where(p => !left.Contains(p))],
        }, left);
    }

    /// <summary>Find in Files' query and scope as an agent names them, refused as the popup refuses them.</summary>
    private (SearchQuery Query, SearchScope Scope) Search(string text, bool matchCase, bool wholeWords, bool regex, string? scope, string? project, string? directory,
        bool recursive, string? mask)
    {
        if (Session.Folder is null)
        {
            throw new RefusedException(Refusals.NoFolder);
        }
        SearchQuery query = new(text ?? string.Empty, matchCase, wholeWords, regex);
        if (query.IsEmpty)
        {
            throw new ArgumentException("Give the text to find");
        }
        if (FileSearch.Problem(query) is { } wrong)
        {
            throw new ArgumentException(wrong);
        }
        // A project or directory given alone takes its scope; beside another scope, which searches without it, it is refused.
        scope ??= (project, directory) switch
        {
            ({ }, null) => "project",
            (null, { }) => "directory",
            _ => "solution",
        };
        SearchScope chosen = scope switch
        {
            "solution" => new SearchScope(SearchScopeKind.Solution, null, null, recursive, null, mask),
            "project" => new SearchScope(SearchScopeKind.Project, NamedProject(project ?? throw new ArgumentException("The project scope names its project"), searched: true), null, recursive, null, mask),
            "directory" => new SearchScope(SearchScopeKind.Directory, null, Resolve(directory ?? throw new ArgumentException("The directory scope names its directory")), recursive, null, mask),
            "openFiles" => new SearchScope(SearchScopeKind.Scope, null, null, recursive, MainWindow.OpenFilesScope, mask),
            "currentFile" => new SearchScope(SearchScopeKind.Scope, null, null, recursive, MainWindow.CurrentFileScope, mask),
            "recentlyViewed" => new SearchScope(SearchScopeKind.Scope, null, null, recursive, MainWindow.RecentlyViewedScope, mask),
            _ => throw new ArgumentException($"No scope '{scope}'; there are solution, project, directory, openFiles, currentFile and recentlyViewed"),
        };
        if (project is not null && scope != "project" || directory is not null && scope != "directory")
        {
            string named = project is not null && scope != "project" ? "project" : "directory";
            throw new ArgumentException($"{named} names what the {named} scope searches, not the {scope} scope: give scope {named}, or leave {named} out");
        }
        if (chosen.Problem() is { } problem)
        {
            throw new ArgumentException(problem.English);
        }
        if (chosen.Kind == SearchScopeKind.Project && window.SearchedProjects.FirstOrDefault(p => p.Path == chosen.Project) is { Detail: { } covers } partly && AgentCall.Current is { } call)
        {
            // What the window's list says beside its name: an unloaded project is searched by its folder.
            call.LeftOut = $"{partly.Model.Name} is {covers.English}";
        }
        return (query, chosen);
    }

    // Local History

    [McpServerTool(Name = McpTools.HistoryList, Title = "Local History", ReadOnly = true), Description(
        "The Local History of a file or folder (the open folder by default), 5 days of activity: each " +
        "change set that touched it, newest first (at most 100), with its number, time, title and files (at most 10). With set, what was there before it, which " +
        "history_revert puts back: a file's text (exists false where there was none), or the folder's files that differ " +
        "now; for Not saved, the unsaved text itself.")]
    public Task<LocalHistoryInfo> LocalHistoryOf(string? path = null, long? set = null, int? from = null, CancellationToken cancel = default) =>
        OnUi(cancel, async () =>
    {
        if (from is not null && set is null)
        {
            throw new ArgumentException("from reads on a file's text before a change set: give set too", nameof(from));
        }
        (History.LocalHistory history, string full) = HistoryOf(path);
        IdeErrors.Observe(history.LookAgainAsync());
        // Looked at every 50 ms: Local History's queue, drained off the UI thread, raises nothing as it empties.
        await Until(() => !history.IsRecording, HistoryLimit, cancel);
        (IReadOnlyList<HistoryEvent> events, IReadOnlyDictionary<string, string?> known) = history.Snapshot();
        bool isFolder = Directory.Exists(full);
        IReadOnlyList<HistoryRow> rows = await BackgroundWork.Run(() => isFolder ? HistoryRows.OfFolder(events, full) : HistoryRows.OfFile(events, known, full), cancel);
        if (rows.Count == 0 && !isFolder && !File.Exists(full))
        {
            throw new InvalidOperationException($"No file or folder is at {Relative(full)}, and Local History holds no change of one there");
        }
        string? off = history.KeepsNew ? null : MainWindow.LocalHistoryOff.English;
        if (set is not long chosen)
        {
            List<HistoryRowInfo> newest = [.. rows.Take(MostHistoryRows).Select(Row)];
            int kept = AgentAnswers.Fitting(newest, Size, Room(new LocalHistoryInfo(Relative(full), []) { Off = off }));
            return new LocalHistoryInfo(Relative(full), [.. newest.Take(kept)])
            {
                More = kept == rows.Count ? null : AgentAnswers.More(rows.Count - kept, "change set", "history_list of a file or folder within lists its own"),
                Off = off,
            };
        }
        HistoryRow row = rows.FirstOrDefault(r => r.Set == chosen)
            ?? throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"No change set {chosen} is in the history of {Relative(full)}; history_list lists those there are"));
        if (isFolder)
        {
            IReadOnlyList<HistoryDifference> since = await BackgroundWork.Run(() => HistoryRows.Since(events, known, chosen, full), cancel);
            (IReadOnlyList<HistoryDifference> differing, string? more) = AgentAnswers.Listed(since, AgentAnswers.MostFiles, "file",
                string.Create(CultureInfo.InvariantCulture, $"history_list of a folder within, with set {chosen}, lists its own"));
            return new LocalHistoryInfo(Relative(full), [Row(row)])
            {
                Files = [.. differing.Select(f => new VcsChange(Relative(f.Path), f.Kind.ToString().ToLowerInvariant(), null))],
                More = more,
            };
        }
        if (row.Version is not { } version)
        {
            return new LocalHistoryInfo(Relative(full), [Row(row)]) { Exists = false };
        }
        byte[] bytes = await BackgroundWork.Run(() => history.Content(version), cancel)
            ?? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"What {Relative(full)} held before change set {chosen} is no longer kept"));
        LocalHistoryInfo before = new(Relative(full), [Row(row)]) { Exists = true };
        string[] lines = (global::Passenger.Vcs.FileVersion.Kept(bytes, Editors.EncodingOf(full), full).Text ?? string.Empty).Split('\n');
        int first = (from ?? 1) - 1;
        if (first < 0 || first >= lines.Length)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"from {from} is not a line of the text {Relative(full)} held before change set {chosen}, which has {Plural.Of(lines.Length, "line")}"), nameof(from));
        }
        // A line takes its JSON's characters, its quotes standing for the escaped line break after it.
        int shown = Math.Max(1, AgentAnswers.Fitting(lines[first..], Size, Room(before)));
        return before with
        {
            Text = JsonWithin(string.Join('\n', lines[first..(first + shown)]), Room(before)),
            More = first + shown == lines.Length ? null : AgentAnswers.More(lines.Length - first - shown, "line", string.Create(CultureInfo.InvariantCulture, $"from {first + shown + 1} reads on")),
        };

        HistoryRowInfo Row(HistoryRow r)
        {
            (IReadOnlyList<string> files, string? more) = AgentAnswers.Listed(r.Files, MostRowFiles, "file", "history_list of a folder within names its own");
            return new(r.Set, Moments.Said(r.Time, MomentParts.DayAndClockSeconds),
                r.Title.English, r.IsLabel, [.. files.Select(Relative)]) { More = more };
        }
    });

    /// <summary>How many change sets history_list lists, the newest.</summary>
    private const int MostHistoryRows = 100;

    /// <summary>How many files history_list names for each change set.</summary>
    private const int MostRowFiles = 10;

    [McpServerTool(Name = McpTools.HistoryRevert, Title = "Revert to a Local History version", Destructive = true), Description(
        "Puts a file or folder back as it was before Local History's change set set: " +
        "an open file's text as one Undo step, saved; a closed one's bytes; a file that did not exist then deleted. The " +
        "revert is kept in the history too.")]
    public Task<string> LocalHistoryRevert(string path, long set, CancellationToken cancel = default) =>
        OnUi(cancel, async () =>
    {
        (History.LocalHistory history, string full) = HistoryOf(path);
        IdeErrors.Observe(history.LookAgainAsync());
        // Looked at every 50 ms: Local History's queue, drained off the UI thread, raises nothing as it empties.
        await Until(() => !history.IsRecording, HistoryLimit, cancel);
        if (await window.RevertLocalHistoryAsync(full, set) is { } problem)
        {
            throw new RefusedException(problem);
        }
        string reverted = string.Create(CultureInfo.InvariantCulture, $"{Relative(full)} is as it was before change set {set}");
        return history.KeepsNew ? reverted : $"{reverted}. {MainWindow.LocalHistoryOff.English}, the revert too";
    });

    [McpServerTool(Name = McpTools.HistoryLabel, Title = "Put a Local History label", Destructive = false), Description(
        "Puts a label across the folder's Local History now: a point history_list lists by its name, to go " +
        "back to with history_revert.")]
    public Task<string> LocalHistoryLabel(string name, CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        (History.LocalHistory history, _) = HistoryOf(null);
        string label = name.Trim();
        if (label.Length == 0)
        {
            throw new ArgumentException("A label needs a name");
        }
        if (!history.KeepsNew)
        {
            throw new RefusedException(MainWindow.LocalHistoryOff);
        }
        history.Label(label);
        // Looked at every 50 ms: Local History's queue, drained off the UI thread, raises nothing as it empties.
        await Until(() => !history.IsRecording, HistoryLimit, cancel);
        return !history.IsRecording ? $"Label {label} put"
            : history.WaitsForAnother ? $"Label {label} waits for another Passenger on the same state, which holds Local History: it is kept once that one lets go, and history_list lists it then"
            : $"Label {label} is still being kept: history_list lists it once it is";
    });

    /// <summary>The open folder's Local History and a path in the folder an agent named (the folder itself when none).</summary>
    private (History.LocalHistory History, string Path) HistoryOf(string? path)
    {
        if (Session.LocalHistory is not { } history || Session.Folder is not { } folder)
        {
            throw new RefusedException(Refusals.NoFolder);
        }
        string full = path is null ? folder : Resolve(path);
        return PathNames.Within(full, folder) ? (history, full) : throw new ArgumentException($"{full} is not in the open folder, whose Local History this is");
    }

    // Problems and the Build window

    /// <summary>What the Problems window lists beyond a file's diagnostics, as diagnostics with no path or a folder's answers
    /// it: within the folder, of the severity and project asked, severest first, by file and place, held to <see
    /// cref="AgentAnswers.MostFindings"/>, saying what it left out; with C#, once the server answers for the projects as they
    /// stand (<see cref="SettledServer"/>) and the solution is analysed as of every change it was told before (<see
    /// cref="CSharp.CSharpService.AnalysedSince"/>) within one wait, past which it says what is not (<see cref="Unanalysed"/>).</summary>
    private Task<ProblemsInfo> Problems(string? within, string? severity, string? project, CancellationToken cancel) => OnUi(cancel, async () =>
    {
        global::Passenger.Workspace.ProjectModel? named = project is null ? null : Project(project);
        string? without = null;
        if (Session.CSharp is not null)
        {
            // Toolset is what the server said of each project's load, solution what it found: of the projects loaded as they stand.
            await SettledServer(cancel);
            without = WentWithout(await UntakenAsync(cancel) ?? [])?.English;
        }
        string? unanalysed = null;
        // A worktree's solution is analysed whole only from when its problems are asked for (WorktreePassengers).
        if (AgentCall.Current is { NamesInFull: true } && !Beside && Session.CSharp is { SolutionWide: false } unasked)
        {
            unasked.SolutionWide = true;
        }
        if (Session.CSharp is { SolutionWide: true } wide)
        {
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            Deadline until = Deadline.In(ServerLimit);
            // Looked at every 50 ms: the analysis's pulls and the open files' own, whose problems it lists, raise nothing as they land.
            await Until(() => Session.CSharp is not ({ IsAnalysing: true } or { PullsFiles: true }), ServerLimit, cancel);
            // Every change the server was told before now analysed, where its word that the solution moved comes seconds later.
            long? told = wide.Session?.Server.Changes;
            if (told is long at && !wide.AnalysedSince(at))
            {
                wide.AskAgainSince(at);
                await When(() => Session.CSharp != wide || wide.AnalysedSince(at), until.Left, cancel, On(h => wide.PullAnalysed += h, h => wide.PullAnalysed -= h));
            }
            if (Session.CSharp == wide && told is long since && (wide.IsAnalysing || !wide.AnalysedSince(since)))
            {
                unanalysed = Unanalysed(wide.UnanalysedSince(since), System.Diagnostics.Stopwatch.GetElapsedTime(began));
            }
        }
        // Toolset lists the analyzer projects built older than their sources, and the packages with no native library here, as last looked at.
        await Task.WhenAll(Session.StaleAnalyzers.Looked, Session.MissingNatives.Looked, Session.UnstatedPackages.Looked, Session.MissingAotTools.Looked, Session.AotProblems.Looked, Session.PackagesFolders.Looked).WaitAsync(cancel);
        ToolWindows.ProblemsModel view = window.BottomPanel.Problems;
        List<Finding> toolset = Asked(view.ToolsetProblems.Where(p => Within(p.Path, p.Project)).Select(Found));
        List<Finding> build = Asked(view.Problems.Where(p => Within(p.Path, p.Project)).Select(Found));
        List<Finding>? solution = Session.CSharp?.SolutionProblems is { } all
            ? Asked(all.Where(p => p.Diagnostic.Severity is Lsp.DiagnosticSeverity.Error or Lsp.DiagnosticSeverity.Warning && Within(p.Path, null))
                .Select(p => new Finding(p.Diagnostic.Severity == Lsp.DiagnosticSeverity.Error ? "error" : "warning", p.Diagnostic.Code,
                p.Diagnostic.Message, Relative(p.Path), p.At.Line + 1, p.At.Column + 1)))
            : null;
        if (solution is not null && Session.CSharp?.Session is { } server)
        {
            // The server's messages in English, as every word reaches an agent.
            IReadOnlyList<string> english = await Lsp.RoslynExtension.EnglishAsync(server.Server, [.. solution.Select(f => f.Message)], cancel);
            solution = [.. solution.Select((f, i) => f with { Message = english[i] })];
        }
        List<Finding>? aot = view.AotProblems is { } aots ? Asked(aots.Where(p => Within(p.Path, p.Project)).Select(Found)) : null;
        // What the engine and a game wrote is another program's words, masked as its output is.
        List<Finding> containers = Asked(view.ContainerProblems.Where(p => Within(p.Path, p.Project)).Select(Found).Select(f => f with { Message = Masked(f.Message) }));
        List<Finding> godot = Asked(view.GodotProblems.Where(p => Within(p.Path, p.Project)).Select(Found).Select(f => f with { Message = Masked(f.Message) }));
        List<Finding> upgrade = Asked(view.UpgradeProblems.Where(p => Within(p.Path, p.Project)).Select(Found));
        (IReadOnlyList<Finding>[] kept, int[] left) = AgentAnswers.Severest<Finding>([toolset, build, aot ?? [], solution ?? [], containers, godot, upgrade],
            f => Rank(f.Severity) ?? 2, 4, AgentAnswers.MostFindings, Size, Room(Told([[], [], [], [], [], [], []])));
        int leftOut = left.Sum();
        string? more = leftOut == 0 ? null : AgentAnswers.More(leftOut, "finding",
            $"{LeftOut(left)}; code_problems with severity, project or a folder's path lists fewer at once, with a file's path that file's own");
        string? looking = Session.AotReadiness.IsSettled ? null : "The apps for native AOT are still being looked through since the last build, so nativeAot is as of the one before";
        string[] said = [.. new[] { more, without, unanalysed, looking }.OfType<string>()];
        return Told(kept) with { More = said.Length == 0 ? null : string.Join(". ", said) };

        ProblemsInfo Told(IReadOnlyList<Finding>[] lists) => new(lists[0], lists[1], solution is null ? null : lists[3])
        {
            NativeAot = aot is null ? null : lists[2],
            Containers = containers.Count == 0 ? null : lists[4],
            Godot = godot.Count == 0 ? null : lists[5],
            Upgrade = upgrade.Count == 0 ? null : lists[6],
        };

        // A problem of no file names its project as the Solution view shows it, or as a build does, by its file's name.
        bool Within(string? path, string? owner) =>
            (within is null || (path is not null && PathNames.Within(path, within)))
            && (named is null || (path is not null ? PathNames.Same(path, named.Path) || (Session.ProjectOf(path) is { } owning && PathNames.Same(owning.Path, named.Path))
                : owner == named.Name || owner == Path.GetFileNameWithoutExtension(named.Path)));

        // Of the severity asked, the severest first, then by file and place.
        List<Finding> Asked(IEnumerable<Finding> found) => [.. found.Where(f => severity is null || f.Severity == severity)
            .OrderBy(f => Rank(f.Severity) ?? 2).ThenBy(f => f.Path, StringComparer.Ordinal).ThenBy(f => f.Line).ThenBy(f => f.Column)];

        Finding Found(Problem p) => new(p.Severity switch { ProblemSeverity.Error => "error", ProblemSeverity.Warning => "warning", _ => "info" }, p.Code, p.Message,
            p.Path is { } at ? Relative(at) : p.Project, p.Position.Line + 1, p.Position.Column + 1);
    });

    /// <summary>Where an agent reads what each of Problems' tabs lists: a list of diagnostics' answer by its name, else the tool whose
    /// answer holds it; every tab has its place, so none is left out unsaid.</summary>
    public static readonly IReadOnlyDictionary<ToolWindows.ProblemsTab, (string Tool, string? List)> ProblemsTold = new Dictionary<ToolWindows.ProblemsTab, (string, string?)>
    {
        [ToolWindows.ProblemsTab.File] = (McpTools.CodeProblems, null),
        [ToolWindows.ProblemsTab.Inspection] = (McpTools.CodeProblems, null),
        [ToolWindows.ProblemsTab.Toolset] = (McpTools.CodeProblems, nameof(ProblemsInfo.Toolset)),
        [ToolWindows.ProblemsTab.Build] = (McpTools.CodeProblems, nameof(ProblemsInfo.Build)),
        [ToolWindows.ProblemsTab.Solution] = (McpTools.CodeProblems, nameof(ProblemsInfo.Solution)),
        [ToolWindows.ProblemsTab.Aot] = (McpTools.CodeProblems, nameof(ProblemsInfo.NativeAot)),
        [ToolWindows.ProblemsTab.Containers] = (McpTools.CodeProblems, nameof(ProblemsInfo.Containers)),
        [ToolWindows.ProblemsTab.Godot] = (McpTools.CodeProblems, nameof(ProblemsInfo.Godot)),
        [ToolWindows.ProblemsTab.Upgrade] = (McpTools.CodeProblems, nameof(ProblemsInfo.Upgrade)),
        [ToolWindows.ProblemsTab.Bindings] = (McpTools.CodeProblems, "bindings"),
        [ToolWindows.ProblemsTab.HotReload] = (McpTools.RunHotReload, null),
        [ToolWindows.ProblemsTab.Breakpoints] = (McpTools.DebugState, null),
    };

    /// <summary>What solution-wide analysis had yet to analyse as diagnostics' wait for it ran out, so the solution list is what
    /// it had found so far: the projects it has not analysed, those it analysed only before the latest changes (<see
    /// cref="CSharp.CSharpService.UnanalysedSince"/>), and how to ask again.</summary>
    private static string Unanalysed(IReadOnlyList<(global::Passenger.Workspace.ProjectModel Project, bool Earlier)> left, TimeSpan waited)
    {
        string[] none = [.. left.Where(p => !p.Earlier).Select(p => p.Project.Name)];
        string[] earlier = [.. left.Where(p => p.Earlier).Select(p => p.Project.Name)];
        List<string> lacks = [];
        if (none.Length > 0)
        {
            lacks.Add($"nothing yet of {Named(none)}, which it has not analyzed");
        }
        if (earlier.Length > 0)
        {
            lacks.Add($"{Named(earlier)}'s findings as of before the latest changes");
        }
        string held = lacks.Count == 0 ? "which may lack what the latest changes made" : string.Join(", and ", lacks);
        return $"Solution-wide analysis was still under way after a wait of {Durations.Said(waited)}: solution lists what it has found so far, {held}; "
            + "diagnostics asked again waits for the rest";

        // The first ten by name, and how many more.
        static string Named(string[] names) => names.Length > 10
            ? $"{string.Join(", ", names.Take(10))} and {Plural.Of(names.Length - 10, "more project")}" : Plural.Listed(names);
    }
}

/// <summary>The settings as an agent reads them: whether they are the person's, and each setting.</summary>
public sealed record SettingsInfo(bool Kept, IReadOnlyList<SettingInfo> Settings);

/// <summary>A setting by its name in settings.json: its value, its kind, the choices it takes or the range it is brought into.</summary>
public sealed record SettingInfo(string Name, JsonElement Value, string Kind, IReadOnlyList<string>? Choices, double? Min, double? Max)
{
    /// <summary>What its choices leave out and how to ask for it: a font's installed families, how a theme is named.</summary>
    public string? Note { get; init; }

    /// <summary>What the folder's .editorconfig files set over it, for the files each section's glob names, which take that
    /// rather than the setting: "./.editorconfig sets max_line_length = 120 for *.gd".</summary>
    public IReadOnlyList<string>? EditorConfig { get; init; }

    /// <summary>What the repository's own settings file sets it to, the value in force there, which ide_set doesn't
    /// change: "./.passenger/settings.json sets reformatOnSave = true".</summary>
    public string? Repository { get; init; }
}

/// <summary>A setting an agent changed: as it was, as it is now in force, and why that is not what was asked, when it is not.</summary>
public sealed record SettingChange(string Name, JsonElement Before, JsonElement After, string? Note);

/// <summary>Find in Files' matches: how many it found (at most 1000, capped then), those returned, and the files a regex
/// ran too long in, whose search stopped there.</summary>
public sealed record FindInFilesResult(int Count, bool Capped, IReadOnlyList<Place> Matches, IReadOnlyList<string>? Stopped)
{
    /// <summary>How many matches found were left out, and how to read them.</summary>
    public string? More { get; init; }
}

/// <summary>A file's or folder's Local History; with a change set chosen, what was there before it.</summary>
public sealed record LocalHistoryInfo(string Path, IReadOnlyList<HistoryRowInfo> Rows)
{
    /// <summary>A file's text before the set.</summary>
    public string? Text { get; init; }

    /// <summary>Whether the file existed before the set.</summary>
    public bool? Exists { get; init; }

    /// <summary>A folder's files that are not now what they were before the set: added, deleted or modified since.</summary>
    public IReadOnlyList<VcsChange>? Files { get; init; }

    /// <summary>How many more change sets, files before the set, or lines of its text were left out, and how to read them.</summary>
    public string? More { get; init; }

    /// <summary>Why Local History keeps nothing new, while it is off: what it lists is what it kept before.</summary>
    public string? Off { get; init; }
}

/// <summary>A change set of Local History as its window lists it.</summary>
public sealed record HistoryRowInfo(long Set, string Time, string Title, bool Label, IReadOnlyList<string> Files)
{
    /// <summary>How many more files the set changed there, left out, and how to read them.</summary>
    public string? More { get; init; }
}

/// <summary>What the Problems window lists beyond a file's diagnostics: the projects' load problems, the last build's, and the
/// solution's with solution-wide analysis on (null while it is off).</summary>
public sealed record ProblemsInfo(IReadOnlyList<Finding> Toolset, IReadOnlyList<Finding> Build, IReadOnlyList<Finding>? Solution)
{
    /// <summary>What won't work in the solution's apps once published with native AOT, as last built and looked through; null
    /// where none was.</summary>
    public IReadOnlyList<Finding>? NativeAot { get; init; }

    /// <summary>The container engine's problems and what it finds in the open Dockerfiles and compose files; null with none.</summary>
    public IReadOnlyList<Finding>? Containers { get; init; }

    /// <summary>What the Godot game launched last raised as it ran; null with none.</summary>
    public IReadOnlyList<Finding>? Godot { get; init; }

    /// <summary>What an upgrade from .NET Framework left for a person; null with none.</summary>
    public IReadOnlyList<Finding>? Upgrade { get; init; }

    /// <summary>How many findings past those listed were left out, of which severities, and how to read them; then the C#
    /// files and projects the language server had not taken in or loaded again yet, which the lists went without; then the
    /// projects solution-wide analysis had yet to analyse when the wait for it ran out.</summary>
    public string? More { get; init; }
}
