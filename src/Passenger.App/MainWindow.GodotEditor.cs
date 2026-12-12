using Avalonia.Controls;
using Passenger.App.Godot;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Passenger as Godot's script editor, in one step a person asks for: the Godot found (or chosen in Settings) is
/// told, in its version's editor settings file, to open its C# scripts and its other scripts in this Passenger at their
/// line, which a launch then hands to the window on the project (<see cref="LaunchHandOff"/>). It asks first, showing
/// what it writes and where, then says what it changed; where the file cannot be read or written, it shows the values to
/// set in Godot's Editor Settings instead. The first Godot project opened asks it once, a first-time question of
/// Passenger's state (<see cref="Declared.GodotScriptEditor"/>), never while Godot's editor is open on the project, whose
/// own settings it writes as it quits.</summary>
public partial class MainWindow
{
    /// <summary>The folder whether to ask was last looked at for, so a folder is looked at once a window.</summary>
    private string? godotOfferLooked;

    private void AddGodotEditor()
    {
        actions!.Add(new IdeAction(AppActions.GodotScriptEditor, ActionTitles.GodotScriptEditor, ActionGroups.Godot, context => IdeErrors.Observe(MakeGodotScriptEditorAsync(context: context)))
        {
            WhyNot = _ => Folder is null ? Refusals.NoFolder : GodotAtHand() is null ? Refusals.NoGodotProject : null,
            Menus = [new MenuPlace("Tools", 0, 11)],
            Words = ["Godot", "External Editor", "Exec Path"],
            Works = AppActions.GodotScriptEditor,
        });
        AddGodotAddon();
        AddGodotOpenInEditor();
        AddGodotTemplates();
    }

    /// <summary>Asks whether Passenger is to be Godot's script editor where the folder is a Godot project, the question not yet
    /// answered, and the Godot found can take it and does not open its scripts here already; looked at off the window's
    /// thread, once a folder.</summary>
    private void OfferGodotEditor()
    {
        UiThread.Check();
        if (Folder is not { } folder || godotOfferLooked == folder || GodotAtHand() is not { } project || !Questions.WouldAsk(Declared.GodotScriptEditor))
        {
            return;
        }
        godotOfferLooked = folder;
        IdeErrors.Observe(OfferGodotEditorAsync(folder, project));
    }

    private async Task OfferGodotEditorAsync(string folder, string project)
    {
        string? setting = settings.GodotExecutable;
        bool scripts = !Projects.Any(p => p.GodotFolder is not null);
        IReadOnlyDictionary<string, string>? folders = GodotFolders;
        IReadOnlyList<KeyValuePair<string, object>> values = GodotEditorSettings.ForPassenger(Product.Program);
        GodotSetUp found = await BackgroundWork.Run(() => GodotSetUp.Of(GodotLaunch.Found(setting), scripts, folders));
        if (Folder != folder || found.Problem is not null || found.Written is not { } written
            || found.Values is { } now && values.All(v => now.TryGetValue(v.Key, out object? had) && Equals(had, v.Value))
            || await session.GodotIde.IsOpenAsync(project))
        {
            return;
        }
        string listed = string.Join(Environment.NewLine, values.Select(v => $"{v.Key} = {GodotEditorSettings.Written(v.Value)}"));
        Questions.Ask(Declared.GodotScriptEditor, this, new QuestionMoment
        {
            Asked = GodotWording.ScriptEditorOffered(found.Version ?? string.Empty, PathNames.Shown(written, null), actions?[AppActions.GodotScriptEditor]?.Title ?? Words.Verbatim(AppActions.GodotScriptEditor)),
            Detail = Copyable(listed),
            Yes = () => MakeGodotScriptEditorAsync(asked: true),
        });
    }

    /// <summary>The open folder's Godot projects: those its projects build on Godot.NET.Sdk, those of GDScript alone, else the
    /// folder itself holding a project.godot.</summary>
    private IReadOnlyList<string> GodotProjectFolders()
    {
        List<string> found = [.. Projects.Select(p => p.GodotFolder).OfType<string>(), .. session.Workspace?.GodotGames ?? []];
        if (found.Count == 0 && Folder is { } folder && File.Exists(Path.Combine(folder, GodotProject.FileName)))
        {
            found.Add(folder);
        }
        return [.. found.Distinct(PathNames.Comparer)];
    }

    /// <summary>The Godot project a file is of: the innermost of the folder's that holds it, as a project nested in another's
    /// folder is its own, else its C# project's (<see cref="ProjectSession.GodotOf"/>) where that lies outside its folder.</summary>
    private string? GodotOfFile(string path) =>
        GodotProjectFolders().Where(g => PathNames.IsUnder(path, g)).MaxBy(g => g.Length) ?? session.GodotOf(path);

    /// <summary>The Godot project a window-wide Godot action acts on: the active file's, else the open folder's first.</summary>
    private string? GodotAtHand() =>
        Editors.Active?.Path is { } shown && GodotOfFile(shown) is { } game ? game : GodotProjectFolders().FirstOrDefault();

    /// <summary>Finds the Godot, reads its settings, asks unless <paramref name="asked"/> (its first-time question's Yes), and
    /// writes Passenger's values; says what it came to.</summary>
    private async Task MakeGodotScriptEditorAsync(bool asked = false, ActionContext? context = null)
    {
        if (await GodotScriptEditorRefusedAsync(asked) is { } refused && context is not null)
        {
            OfferInstall(refused, AppActions.GodotScriptEditor, context);
        }
    }

    /// <summary><see cref="MakeGodotScriptEditorAsync"/>'s work: null once it has run, else why no Godot's settings could be had.</summary>
    private async Task<Words?> GodotScriptEditorRefusedAsync(bool asked)
    {
        UiThread.Check();
        if (this.work.Begin(AppActions.GodotScriptEditor, GodotWording.FindingEditorSettings, stoppable: false) is not { } work)
        {
            return null;
        }
        using (work)
        {
            IReadOnlyList<KeyValuePair<string, object>> values = GodotEditorSettings.ForPassenger(Product.Program);
            string? setting = settings.GodotExecutable;
            // A Godot project of GDScript alone takes any Godot 4, .NET or not.
            bool scripts = !Projects.Any(p => p.GodotFolder is not null);
            IReadOnlyDictionary<string, string>? folders = GodotFolders;
            GodotSetUp found = await BackgroundWork.Run(() => GodotSetUp.Of(GodotLaunch.Found(setting), scripts, folders));
            if (found.Problem is { } problem)
            {
                Words refused = Refusals.MendedAs(GodotWording.NotScriptEditor(problem), problem);
                Told(work, false, refused);
                return refused;
            }
            if (found.Values is { } now && values.All(v => now.TryGetValue(v.Key, out object? had) && Equals(had, v.Value)))
            {
                Told(work, true, GodotWording.ScriptEditorAlready(found.Version ?? string.Empty, PathNames.Shown(found.Written!, null)));
                return null;
            }
            string listed = string.Join(Environment.NewLine, values.Select(v => $"{v.Key} = {GodotEditorSettings.Written(v.Value)}"));
            if (found.Unreadable is { } unreadable)
            {
                await SetByHandAsync(work, GodotWording.SettingsUnread(unreadable), values);
                return null;
            }
            if (asked && GodotAtHand() is { } project && await session.GodotIde.IsOpenAsync(project))
            {
                Told(work, false, GodotWording.EditorOpenOn(PathNames.Shown(project, Folder), actions?[AppActions.GodotScriptEditor]?.Title ?? Words.Verbatim(AppActions.GodotScriptEditor)));
                return null;
            }
            if (asked)
            {
                await WriteGodotScriptEditorAsync(work, found, values, addon: false);
                return null;
            }
            work.Say(GodotWording.AskingToWriteSettings);
            CheckBox addon = new()
            {
                [ShownWords.ContentProperty] = GodotWording.AlsoInstallAddon(GodotAddon.FolderName, GodotProject.FileName),
                IsChecked = false,
            };
            StackPanel detail = new() { Spacing = Gaps.Normal, Children = { Copyable(listed), addon } };
            if (!await ConfirmAsync(GodotWording.MakeScriptEditorAsked,
                GodotWording.MakeScriptEditorQuestion(found.Version ?? string.Empty, PathNames.Shown(found.Written!, null)),
                GodotWording.WriteSettings, detail))
            {
                Told(work, false, GodotWording.SettingsLeft);
                return null;
            }
            await WriteGodotScriptEditorAsync(work, found, values, addon.IsChecked == true);
            return null;
        }
    }

    /// <summary>Writes Passenger's values into the Godot's settings file, then Passenger's addon into the project where asked;
    /// says what it changed, or shows the values to set by hand where the file cannot be written.</summary>
    private async Task WriteGodotScriptEditorAsync(Working work, GodotSetUp found, IReadOnlyList<KeyValuePair<string, object>> values, bool addon)
    {
        string? failed = await BackgroundWork.Run(() => found.Write(values));
        if (failed is not null)
        {
            await SetByHandAsync(work, GodotWording.SettingsUnwritten(PathNames.Shown(found.Written!, null), failed), values);
            return;
        }
        string[] changed = [.. values.Where(v => found.Values?.TryGetValue(v.Key, out object? had) != true || !Equals(had, v.Value)).Select(v => v.Key)];
        Words said = GodotWording.ScriptEditorSet(found.Version ?? string.Empty, Plural.Listed(Words.Names(changed)), PathNames.Shown(found.Written!, null));
        if (addon && await InstallGodotAddonAsync(work, ask: false) is { } notInstalled)
        {
            Told(work, false, Clauses.Then(said, notInstalled));
            return;
        }
        Told(work, true, addon ? Clauses.Then(said, GodotWording.AddonInstalledHere) : said);
    }

    /// <summary>Where the file cannot be had: the values shown to set in Godot's own Editor Settings, copied on the person's word.</summary>
    private async Task SetByHandAsync(Working work, Words why, IReadOnlyList<KeyValuePair<string, object>> values)
    {
        string paste = string.Join(Environment.NewLine, values.Select(v => $"{v.Key}: {v.Value switch
        {
            string text => text,
            GodotEditorSettings.Custom => "Custom",
            object other => GodotEditorSettings.Written(other),
        }}"));
        work.Say(GodotWording.ShowingValues);
        bool copy = await ConfirmAsync(GodotWording.ByHandAsked, GodotWording.ByHandQuestion(why, GodotEditorPlaces.EditorSettings), GodotWording.CopyValues, Copyable(paste));
        if (copy)
        {
            await ClipboardText.CopyAsync(this, paste);
        }
        Told(work, false, GodotWording.SetByHand(why, copy ? "true" : "false"));
    }

    private void Told(Working work, bool succeeded, Words said)
    {
        Say(said);
        work.Tell(succeeded, said);
    }

    /// <summary>An action's work (<paramref name="run"/>) held from its first stage until what it came to is told
    /// (<see cref="Told"/>); nothing where it is under way already.</summary>
    private async Task RunToldAsync(string id, Words stage, Func<Working, Task<(bool Done, Words Said)>> run, ActionContext context)
    {
        UiThread.Check();
        if (work.Begin(id, stage, stoppable: false) is not { } working)
        {
            return;
        }
        (bool done, Words said) told;
        using (working)
        {
            told = await run(working);
            Told(working, told.done, told.said);
        }
        if (!told.done)
        {
            OfferInstall(told.said, id, context);
        }
    }

    /// <summary>Lines a person can select and copy, under a question.</summary>
    private static TextBox Copyable(string text) => new()
    {
        Classes = { StyleClasses.Code },
        Text = text,
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = Avalonia.Media.TextWrapping.NoWrap,
        MaxHeight = 220,
    };

    /// <summary>A Godot's editor settings as found off the window's thread, in the user folders the window's Godots keep:
    /// its version, the file it reads and the one it writes, the script editors' values the file read gives; or why there
    /// is none to write.</summary>
    private sealed record GodotSetUp(string? Version, string? Read, string? Written, IReadOnlyDictionary<string, object>? Values, string? Unreadable, Words? Problem)
    {
        public static GodotSetUp Of(GodotFound? found, bool scripts, IReadOnlyDictionary<string, string>? folders)
        {
            if (found is null)
            {
                return new(null, null, null, null, null, Refusals.Mended(GodotLaunch.NoGodot, AppActions.InstallGodot));
            }
            if ((scripts ? found.WhyNotScripts : found.WhyNot) is { } why)
            {
                return new(null, null, null, null, null, Refusals.Mended(why, AppActions.InstallGodot));
            }
            string[] numbers = (found.Version ?? string.Empty).Split('.');
            if (numbers.Length < 2 || !int.TryParse(numbers[0], System.Globalization.CultureInfo.InvariantCulture, out int major)
                || !int.TryParse(numbers[1], System.Globalization.CultureInfo.InvariantCulture, out int minor))
            {
                return new(null, null, null, null, null, GodotWording.VersionUnknown(found.Executable));
            }
            if (GodotEditorSettings.Folder(found.Executable, OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(), name => Godot.GodotUserFolders.Variable(folders, name),
                File.Exists) is not { } folder)
            {
                return new(found.Version, null, null, null, null, GodotWording.NoSettingsFolder);
            }
            (string? read, string written) = GodotEditorSettings.Files(folder, major, minor, File.Exists);
            try
            {
                IReadOnlyDictionary<string, object> values = read is null ? new Dictionary<string, object>()
                    : GodotEditorSettings.Read(File.ReadAllText(read), GodotEditorSettings.ForPassenger(string.Empty).Select(v => v.Key));
                return new(found.Version, read, written, values, null, null);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return new(found.Version, read, written, null, error.Message, null);
            }
        }

        /// <summary>Writes the values into the file Godot reads, as the one it writes; why not, or null once written.</summary>
        public string? Write(IReadOnlyList<KeyValuePair<string, object>> values)
        {
            try
            {
                string text = Read is null ? string.Empty : File.ReadAllText(Read);
                Directory.CreateDirectory(Path.GetDirectoryName(Written!)!);
                AtomicFile.Write(Written!, System.Text.Encoding.UTF8.GetBytes(GodotEditorSettings.With(text, values)));
                return null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return error.Message;
            }
        }
    }
}
