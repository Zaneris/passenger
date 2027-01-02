using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The window's settings: those of the process's store it follows (<see cref="SettingsStore"/>), shared with every
/// window keeping its state in the same folder, or its own while it keeps none; each change, here or in another window,
/// is followed the moment it lands (every editor, the terminal, the consoles, the menus' shortcuts, agents, updates,
/// Discord). The theme, the keymap and the logs' switches the store puts in force once for the process.</summary>
public partial class MainWindow
{
    private SettingsStore settingsStore = SettingsStore.Unkept();
    private AppSettings settings = new();
    private bool keepsSettings;

    /// <summary>The settings of the repository the window's folder is in, put over the person's (<see cref="Follow"/>); null
    /// with no folder, or one not trusted.</summary>
    private RepositorySettings? repository;

    /// <summary>Reads of the repository's settings, the last asked alone taken.</summary>
    private int repositoryReads;

    /// <summary>The repository settings of the window's folder, read anew as it opens and as its trust changes, and let go as
    /// it is left: those of the folder before let go, and the window's settings put in force again over what this one sets.</summary>
    private async Task FollowRepositorySettingsAsync()
    {
        LetGoOfRepository();
        int read = repositoryReads;
        RepositorySettings? next = session.Folder is { } folder
            ? await RepositorySettings.OpenAsync(folder, writes: keepsWorkspace && State.StateStore.KeepsInFoldersAt(StateFolder)) : null;
        if (read != repositoryReads || Ended is not null)
        {
            next?.Dispose();
            return;
        }
        repository = next;
        if (next is not null)
        {
            next.Changed += (_, _) => Follow(settingsStore.Value);
        }
        Follow(settingsStore.Value);
    }

    /// <summary>The repository's settings let go, their file watched no more, and a read of them under way let go as it lands:
    /// that watch's handlers would otherwise keep the window for good once it closed.</summary>
    private void LetGoOfRepository()
    {
        repositoryReads++;
        repository?.Dispose();
        repository = null;
    }

    /// <summary>Why an action may not change a setting the repository the window's folder is in sets (a property's name);
    /// null where it sets none.</summary>
    private Words? SetByRepository(string property) =>
        repository is { } set && set.Values.ContainsKey(State.StateFile.Options.PropertyNamingPolicy!.ConvertName(property))
            ? Refusals.SetByRepository(State.StateFile.Options.PropertyNamingPolicy.ConvertName(property)) : null;

    /// <summary>The settings in force.</summary>
    public AppSettings Settings => settings;

    /// <summary>Whether the settings are the person's, kept in settings.json, rather than this window's own defaults.</summary>
    public bool SettingsKept => settingsStore.IsKept;

    private void AddSettings()
    {
        Editors.ForEachEditor(editor => TakeEditorSettings(editor, EditorSettingsTaken.Whole));
        settingsStore.Changed += OnSettingsChanged;
        settingsStore.PreviewChanged += OnPreviewChanged;
        Activated += (_, _) =>
        {
            settingsStore.LookAgain();
            repository?.LookAgain();
            session.State?.LookAgain();
            SystemMotion.LookAgain();
            SystemWheel.LookAgain();
            SystemContrast.LookAgain();
        };
        Themes.SaidChanged += OnThemesSaid;
        Themes.FontsChanged += OnThemeFonts;
        OnThemesSaid(null, EventArgs.Empty);
        Closed += (_, _) =>
        {
            Themes.SaidChanged -= OnThemesSaid;
            Themes.FontsChanged -= OnThemeFonts;
            settingsStore.Changed -= OnSettingsChanged;
            settingsStore.PreviewChanged -= OnPreviewChanged;
            LetGoOfRepository();
            if (!settingsStore.IsKept)
            {
                settingsStore.Dispose();
            }
        };
        // macOS has Settings in the application menu.
        actions!.Add(new IdeAction(AppActions.ShowSettings, ActionTitles.ShowSettings, ActionGroups.Ide, _ => ShowSettings())
        {
            Menus = OperatingSystem.IsMacOS() ? [] : [new MenuPlace("File", 3, 0)],
        });
    }

    /// <summary>The window a person uses follows the settings kept in its <see cref="StateFolder"/>, which every other
    /// window keeping its state there follows too, and opens on them; headless ones keep their own (<see cref="OpenOnSettings"/>).</summary>
    public void KeepSettings()
    {
        SettingsStore kept = Store().Settings;
        if (kept == settingsStore)
        {
            return;
        }
        keepsSettings = true;
        Take(kept);
    }

    /// <summary>A window nobody sees opens on the settings given (those kept where PASSENGER_SETTINGS names), its own from
    /// then on: kept nowhere, so its changes stay its own and no other Passenger's reach it.</summary>
    public void OpenOnSettings(AppSettings opening)
    {
        keepsSettings = false;
        Take(SettingsStore.Unkept(opening));
    }

    /// <summary>The window of a process nobody sees (an agent's <c>--mcp</c>, a screenshot) opens on the settings kept where
    /// PASSENGER_SETTINGS names, as the process read them (<see cref="SettingsStore.KeptWhereNamed"/>), as a person's window
    /// opens on theirs, keeping nothing; with none (no folder named, or no settings kept there) on the defaults, so the
    /// person's own reach no Passenger they don't see. The command line's theme stands.</summary>
    public void OpenOnNamedSettings(LaunchOptions launch, AppSettings? named)
    {
        listsOnNamedState = State.StateStore.NamedApart is not null;
        if (named is not null)
        {
            OpenOnSettings(named);
            Program.ApplyTheme(Avalonia.Application.Current!, launch);
        }
    }

    /// <summary>Whether the window lists itself for the engines' editors as it holds a folder, which Passenger's plugin in
    /// Godot's editor and in Unity's reads (<see cref="EditorLinks.EditorLink{TPeer}.Listings"/>): a person's window, and one
    /// nobody sees whose state folder PASSENGER_SETTINGS names (<see cref="OpenOnNamedSettings"/>), never the person's own
    /// (<see cref="State.StateStore.IsPersons"/>), so only an editor started on that state links to it and no person's
    /// editor, which looks in the person's folder, ever finds it.</summary>
    private bool ListsForEditors => keepsWorkspace || listsOnNamedState;

    private bool listsOnNamedState;

    /// <summary>The settings the window follows from now on, the process's share of them put in force; a store of the
    /// window's own it followed before is let go.</summary>
    private void Take(SettingsStore next)
    {
        settingsStore.Changed -= OnSettingsChanged;
        settingsStore.PreviewChanged -= OnPreviewChanged;
        if (!settingsStore.IsKept)
        {
            settingsStore.Dispose();
        }
        settingsStore = next;
        next.Changed += OnSettingsChanged;
        next.PreviewChanged += OnPreviewChanged;
        next.PutInForce();
        Follow(next.Value);
        OnPreviewChanged(this, EventArgs.Empty);
    }

    /// <summary>Puts settings in force: what they change from this window's is put over the settings every window
    /// following them has, and kept when they are kept. A change of what the repository sets is refused whole, said in the
    /// status bar, as it would do nothing here and hold in every other folder.</summary>
    public void ApplySettings(AppSettings next)
    {
        if (WhyNotSet(next) is { } why)
        {
            Refuse(why);
            return;
        }
        settingsStore.Apply(settings, next);
    }

    /// <summary>Why a change of this window's settings is refused: the repository the window's folder is in sets one it
    /// changes; null where it sets none of them.</summary>
    public Words? WhyNotSet(AppSettings next) => repository?.Held(settings, next) is [{ } held, ..] ? Refusals.SetByRepository(held) : null;

    /// <summary>What the repository's settings file says of a setting, by its name there; null where it sets none.</summary>
    public Words? RepositorySays(string setting) => repository is { } set && Folder is { } folder ? set.Said(setting, folder) : null;

    /// <summary>The settings as this window last showed them, a Settings dialog's preview too.</summary>
    private AppSettings visualSettings = new();

    /// <summary>The editors take the theme's code size where the person set none.</summary>
    private void OnThemeFonts(object? sender, EventArgs args) => FollowEditorSettings(settingsStore.Effective);

    /// <summary>The window's share of the look follows the settings shown: each editor's, the title bar's, the menu's, the
    /// terminal's.</summary>
    private void OnPreviewChanged(object? sender, EventArgs args)
    {
        AppSettings next = settingsStore.Effective;
        FollowEditorSettings(next);
        Editors.ZoomsMarkdown = next.WheelZoom;
        Editors.ShowsNavigationBar = next.ShowNavigationBar;
        FollowViewSettings(visualSettings, next);
        FollowArrangement(next);
        FollowTitleBar(next);
        if (terminal is { } panel)
        {
            FollowTerminalLook(panel, next, visualSettings);
        }
        session.CSharp?.Hints = (next.ParameterHints, next.TypeHints);
        session.CSharp?.Interceptors = next.InterceptorHints;
        signposts?.Follow(SignpostsSettings);
        session.Debug.ShowsElapsed = next.ShowElapsedAtStops;
        session.Debug.GreysAhead = next.GreyCodeAhead;
        visualSettings = next;
    }

    private void OnSettingsChanged(object? sender, SettingsChange change)
    {
        Follow(change.After);
        if (started && change.After.DisplayLanguage != change.Before.DisplayLanguage)
        {
            SayLanguageFellBack(change.After);
        }
    }

    /// <summary>The status bar says a chosen theme being fetched, or why it could not be, a click on it opening Appearance;
    /// words said for the themes before go once the theme came.</summary>
    private void OnThemesSaid(object? sender, EventArgs args)
    {
        if (Themes.Said is { } said)
        {
            themesSaid = said;
            status.Say(said, Themes.SaidProblem ? Run.ProblemSeverity.Warning : null,
                new StatusPlace(SettingsWords.ChooseThemeIn(SettingsDialog.PlaceOf(SettingsDialog.Appearance)), () => ShowSettings().Page = SettingsDialog.Appearance));
        }
        else if (themesSaid is not null && status.Text == themesSaid)
        {
            status.Text = null;
            themesSaid = null;
        }
    }

    /// <summary>What the status bar last said of the themes.</summary>
    private Core.Words? themesSaid;

    /// <summary>What the signposts show by: the look Settings previews, and over it the thresholds the repository sets.</summary>
    private AppSettings SignpostsSettings => repository?.Over(settingsStore.Effective) ?? settingsStore.Effective;

    /// <summary>The window's share of settings come into force: each editor's, the terminal's, the consoles', the menus'
    /// shortcuts and the rest that is this window's.</summary>
    private void Follow(AppSettings next)
    {
        next = repository?.Over(next) ?? next;
        AppSettings before = settings;
        settings = next;
        Keymap keymap = keys.Keymap;
        keys.Keymap = AppActions.Keymap();
        keys.Reset();
        if (!ReferenceEquals(keymap, keys.Keymap))
        {
            Dock.FollowKeys();
            foreach (Avalonia.Visual within in (Avalonia.Visual[])[this, .. OwnedWindows])
            {
                ActionTips.Follow(within);
            }
        }
        if (menuBar is not null)
        {
            BuildMenuBar();
        }
        if (next.OpenDiffsIn != before.OpenDiffsIn)
        {
            MoveDiffs(next.OpenDiffsIn);
        }
        chordWait.Interval = TimeSpan.FromSeconds(next.ChordWaitSeconds);
        Explorer.NestFiles = next.NestFiles;
        Explorer.OpensOnClick = next.OpenFilesWithSingleClick;
        Explorer.OpensProjectFiles = next.OpenProjectFileOnDoubleClick;
        if (next.AlwaysSelectOpenedFile && !before.AlwaysSelectOpenedFile && Editors.Active?.FilePath is { } shown)
        {
            Explorer.Reveal(shown);
        }
        FollowXamlWorkspace(before);
        FollowVimMappings(next.VimMode);
        assist.Templates = CSharp.TemplateSet.Of(next);
        assist.CompletionParentheses = next.CompletionParentheses;
        assist.FormatOnType = next.FormatOnType;
        assist.FullDocumentationOnHover = next.FullDocumentationOnHover;
        assist.MarksFixes = next.MarkFixes;
        assist.XamlFormat = next.XamlFormat;
        assist.GDScriptFormat = (next.GDScriptFormat, next.GDScriptFormatOnSave);
        assist.SqlKeywords = next.SqlKeywords;
        assist.ReformatsOnSave = next.ReformatOnSave;
        assist.OptimizesImportsOnSave = next.OptimizeImportsOnSave;
        assist.CSharpFormatter = next.CSharpFormatter;
        if (terminal is { } panel)
        {
            FollowTerminalSettings(panel, next, before);
        }
        signposts?.Follow(SignpostsSettings);
        ApplyAnalysis();
        if (!next.AnalyzeForAot)
        {
            session.AotReadiness.End();
        }
        godotValues?.On = next.GodotLiveValues;
        session.Web?.UseRuntime(next.WebRuntime, next.NodeInterpreter);
        session.Web?.UseTools();
        session.Web?.UseDockerHub(next.DockerHubTags);
        if (next.DownloadStylesheets != before.DownloadStylesheets)
        {
            session.Stylesheets.DownloadsChanged();
        }
        session.Web?.Checks.UseBuildKit(next.BuildKitChecks);
        if (next.ContainerEngine != before.ContainerEngine)
        {
            // The engine's CLI chosen anew (SettingsStore's): what the window says of it is read again through it.
            CheckEngineFor(session.Folder);
            containersView?.EngineChosen();
        }
        ListenForAgents(next.McpServer);
        FollowAgentFolders(before, next);
        if (next.OfferAgents && !before.OfferAgents)
        {
            OfferAgents();
        }
        WatchUpdates(next.CheckForUpdates);
        FollowPreviews(before, next);
        FollowLocalHistory(next.KeepLocalHistory);
        if (next.KeepRecentSolutions != before.KeepRecentSolutions)
        {
            FollowRecentKept();
        }
        FollowInDiscord();
        session.Debug.JustMyCode = next.JustMyCode;
        session.Debug.CallsASecond = next.RecordedCallsASecond;
        session.Debug.SetRecording(next.RecordCalls);
    }

    /// <summary>The language kept last said to be one no installed face draws, by its tag.</summary>
    private static string? fellBackFrom;

    /// <summary>The status bar and the log say, once in the process for each, that the language the settings keep is one no
    /// installed face draws, which language is in force in its place and what adds a font, a click opening Settings' Language:
    /// as the window starts, once what it opens is shown, and as the settings come to keep another.</summary>
    private void SayLanguageFellBack(AppSettings next)
    {
        if (next.DisplayLanguage is { } kept && LanguageSetting.FellBack(kept) is { } said && Interlocked.Exchange(ref fellBackFrom, kept) != kept)
        {
            IdeErrors.Write($"Settings: {said.English}");
            status.Say(said, Run.ProblemSeverity.Warning, new StatusPlace(SettingsWords.ChooseLanguageIn(SettingsDialog.PlaceOf(SettingsDialog.GeneralPage, SettingsWords.Language)),
                () => ShowSettings().Page = SettingsDialog.GeneralPage));
        }
    }

    /// <summary>Settings (Ctrl+Alt+S, Cmd+, on the Mac), over this window until OK or Cancel.</summary>
    public SettingsDialog ShowSettings()
    {
        SettingsDialog dialog = new(settingsStore.Value, actions!, (from, to) => settingsStore.Apply(from, to), Mcp.AgentSetup.Here(Folder, settings.TerminalShell), settingsStore.BeginPreview(),
            session.EditorConfigs, keepsWorkspace ? new TrustAnswers(Store().Trust.Value, ApplyTrust) : null, Questions, Connector, repository, session.Workspace?.Unity,
            (VimMappingsPath, () => IdeErrors.Observe(OpenVimrcAsync())), AllowedToolsForSettings(), GoToSetPlace,
            Folder is { } folder ? (Path.Combine(folder, Passenger.Text.EditorConfig.FileName),
                () => IdeErrors.Observe(AddRepositoryFileAsync(AppActions.NewEditorConfig, folder, Templates.RepositoryFile.EditorConfig))) : null);
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>Goes to where a file sets a value a dialog shows (<see cref="SaidOver"/>), the editor taking the keys where the
    /// dialog closed for it (<paramref name="keys"/>).</summary>
    private void GoToSetPlace(SetPlace place, bool keys)
    {
        int line = place.Member is { } member && TextNow(place.Path) is { } text ? Passenger.Workspace.JsonText.LineOf(text, member.Split('.')) : place.Line;
        NavigateTo(place.Path, new Passenger.Text.TextPosition(line - 1, 0));
        if (keys)
        {
            FocusEditor();
        }
    }

    /// <summary>Vim mode's mappings file in an editor tab, made empty first where there is none; Vim mode reads it again as
    /// it is saved.</summary>
    private async Task OpenVimrcAsync()
    {
        string path = VimMappingsPath;
        if (!File.Exists(path))
        {
            await BackgroundWork.Run(() => Passenger.Text.FileText.SaveNewOnly(path, string.Empty));
        }
        OpenFile(path, null);
    }

    /// <summary>The window's code editors in it now that take the editor's settings, each with how much of them it takes.</summary>
    private readonly Dictionary<CodeEditor, EditorSettingsTaken> settingsTakers = [];

    /// <summary>The one way a code editor of the window takes the editor's settings: now, again each time it comes into the
    /// window, and as they change while it is there; its Ctrl+wheel and its keys' zoom change them for every editor. A tab
    /// group's editor takes every one, a diff's or a merge's pane those of how its code looks and is read (its size,
    /// spacing, ligatures, brace colours and wrapped lines' indent, the wheel's zoom and the middle button's scroll), and a
    /// preview beside a list the indentation guides alone (<paramref name="taken"/>).</summary>
    internal void TakeEditorSettings(CodeEditor editor, EditorSettingsTaken taken)
    {
        Take(editor, taken, settingsStore.Effective);
        editor.AttachedToVisualTree += (_, _) =>
        {
            settingsTakers[editor] = taken;
            Take(editor, taken, settingsStore.Effective);
        };
        editor.DetachedFromVisualTree += (_, _) => settingsTakers.Remove(editor);
        if (editor.IsAttachedToVisualTree())
        {
            settingsTakers[editor] = taken;
        }
        if (taken != EditorSettingsTaken.Guides)
        {
            editor.ZoomRequested += (_, points) => Zoom(settings.CodeSize() + points);
            // A drag of the code map's edge sets the width for every editor, as Settings does.
            editor.CodeMapResized += (_, width) => ApplySettings(settings with { CodeMapWidth = width });
        }
    }

    /// <summary>Every editor taking the editor's settings takes them as they are now, and Vim mode's options the line
    /// numbers.</summary>
    private void FollowEditorSettings(AppSettings with)
    {
        foreach ((CodeEditor editor, EditorSettingsTaken taken) in settingsTakers)
        {
            Take(editor, taken, with);
        }
        vimRegisters.Options.Numbers = with.LineNumbers;
    }

    private static void Take(CodeEditor editor, EditorSettingsTaken taken, AppSettings with)
    {
        if (taken == EditorSettingsTaken.Guides)
        {
            // A preview shows a few lines around a place: no line length guide, whatever a file names.
            editor.SetGuides(with.IndentGuides, -1);
            return;
        }
        editor.FontSize = with.CodeSize();
        editor.LineSpacing = with.EditorLineSpacing;
        editor.Ligatures = with.Ligatures;
        editor.RainbowBraces = with.RainbowBraces;
        editor.SetGuides(with.IndentGuides, with.ShowRuler ? with.RulerColumn : -1);
        editor.ZoomsWithWheel = with.WheelZoom;
        editor.MiddleClickScrolls = with.MiddleClick == MiddleClick.Autoscroll;
        editor.WrapIndent = with.SoftWrapIndent;
        if (taken == EditorSettingsTaken.Whole)
        {
            editor.LineNumbers = with.LineNumbers;
            editor.StickyLineLimit = with.StickyLines ? with.StickyLineCount : 0;
            editor.ShowCodeMap = with.ShowCodeMap;
            editor.CodeMapWidth = with.CodeMapWidth;
            editor.ShowParameterHints = with.ParameterHints;
            editor.ShowTypeHints = with.TypeHints;
            editor.UsesVim = with.VimMode;
            editor.VimLeavesKeys = Declared.VimKeysToKeymap.Given(with);
            editor.ClosesTags = with.CloseTags;
            editor.TabStepsOverClosers = with.TabStepsOverClosers;
            editor.MovesPaste = with.IndentPasted;
        }
        editor.InvalidateVisual();
    }
}

/// <summary>How much of the editor's settings a code editor of the window takes (<see cref="MainWindow.TakeEditorSettings"/>).</summary>
internal enum EditorSettingsTaken
{
    /// <summary>Every one: a tab group's editor.</summary>
    Whole,

    /// <summary>Those of how its code looks and is read: a diff's or a merge's pane.</summary>
    Look,

    /// <summary>The indentation guides alone: a preview beside a list, its size and the rest of its look its own.</summary>
    Guides,
}
