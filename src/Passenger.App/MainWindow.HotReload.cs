using System.Diagnostics;
using System.Globalization;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Unity;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Hot Reload while debugging in the window: what an Apply Changes came to in the status bar and Problems' Hot
/// Reload tab, and the restart an edit the runtime cannot take needs: at once (Settings' Always restart, on by
/// default), or asked: Yes, No, Always or Never. XAML edits reach an Avalonia or WPF app through its inspector, Run's on
/// a save or Apply Changes, a debugged one's with its C#.</summary>
public partial class MainWindow
{
    /// <summary>The debugging session the person said Never to restarting for, which is not asked again.</summary>
    private DebugSession? neverRestart;

    /// <summary>How long the last restart for an edit Hot Reload could not apply took, from the program stopped to the
    /// new one launched, said with it.</summary>
    public TimeSpan? LastHotReloadRestart { get; private set; }

    /// <summary>dotnet watch's question, and its answers, in the order the dialog shows them (the last its default).</summary>
    public static Words RestartQuestion => DebuggingWords.RestartAppAsked;

    public static IReadOnlyList<Words> RestartAnswers => [DebuggingWords.RestartNever, DebuggingWords.RestartAlways, DebuggingWords.RestartNo, DebuggingWords.RestartYes];

    /// <summary>Apply Hot Reload Changes (Alt+F10 in both of Rider's Visual Studio keymaps): the program debugged takes
    /// the edits through Edit and Continue; one Run runs under dotnet watch takes them as the files are saved, which
    /// dotnet watch applies.</summary>
    private void AddHotReload()
    {
        Add(AppActions.ApplyHotReloadChanges, ActionTitles.ApplyHotReloadChanges, ActionGroups.Run, context =>
        {
            // A Unity Editor Passenger debugs or played compiles and loads the project's code again by its own reload.
            if (UnityEditorReloaded() is { } unity)
            {
                IdeErrors.Observe(WorkingAsync(AppActions.ApplyHotReloadChanges, UnityWording.Reloading(Path.GetFileName(unity.Project)), async () =>
                {
                    (bool reloaded, Words said) = await ReloadInUnityAsync(unity);
                    if (reloaded)
                    {
                        status.Text = said;
                    }
                    else
                    {
                        Refuse(said);
                    }
                    return (reloaded, said);
                }));
            }
            // A game whose GDScript Godot reloads as each file is saved takes its edits as they are saved.
            else if (UnsavedGameScripts() is { Count: > 0 } unsaved)
            {
                IdeErrors.Observe(WorkingAsync(AppActions.ApplyHotReloadChanges, DebuggingWords.SavingGameScripts, async () =>
                {
                    Words saved = await SaveGameScriptsAsync(unsaved);
                    status.Text = saved;
                    return (true, saved);
                }));
            }
            // A container run's services take the edits through their debuggers, Run's app without dotnet watch its XAML.
            else if (session.Debug.HotReload is not null || session.Debug.Running.Count > 0 || session.Debug.IsDebugging || RunXamlEdited)
            {
                IdeErrors.Observe(ApplyHotReloadAsync(session.Debug.SettingsRestart));
            }
            else
            {
                // Done once dotnet watch has said what it made of the save; the status bar follows its later words.
                IdeErrors.Observe(WorkingAsync(AppActions.ApplyHotReloadChanges, DebuggingWords.ApplyingHotReload, async () =>
                    await SaveForWatchAsync(TimeSpan.Zero) is { } outcome
                        ? (outcome.Result is HotReloadResult.Applied or HotReloadResult.NothingToApply, outcome.Said)
                        : (true, savedForWatch ?? DebuggingWords.SavedForWatch)));
            }
        }, _ => Untrusted() is { } untrusted ? untrusted
            : session.Debug.Running.Count > 0 || UnsavedGameScripts().Count > 0 || UnityEditorReloaded() is not null ? null
            : session.Debug.HotReload is not null || session.Debug.IsDebugging ? session.Debug.WhyNotApply()
            : buildRun.WatchesHotReload ? null
            : RunXamlEdited ? null
            : buildRun.IsRunning && session.RunPlan is { GodotEditor: true } editor ? GodotEditorRunsWithout(editor.Name)
            : ScriptsReloadAsSaved() is { } saved ? saved
            : Configuration?.ReloadedDebugged(session.Projects) is { } netFramework ? netFramework
            : buildRun.IsRunning ? DebuggingWords.RunsWithoutHotReload(SettingsDialog.PlaceOf(SettingsDialog.HotReloadPage))
            : DebuggingWords.NothingRunsForHotReload(SettingsDialog.PlaceOf(SettingsDialog.HotReloadPage)), ("Run", 0, 16));
        // What dotnet watch says from now is of the save, not of the one followed.
        Editors.Opened += (_, document) => document.Saved += (_, _) => UnfollowWatch();
        // A GDScript file saved reaches the Godot game that runs it with Hot Reload.
        Editors.Opened += (_, document) => document.Saved += (_, _) => IdeErrors.Observe(buildRun.ReloadScriptAsync(document.Path));
        // A XAML file's edits, and a Windows Forms form's designer code's, are followed for each app run or debugged, and reach Run's on its save as Settings say.
        Editors.Opened += (_, document) =>
        {
            if (!Passenger.App.LiveTree.XamlHotReload.Reaches(document.Path))
            {
                return;
            }
            document.Text.Changed += (_, change) =>
            {
                if (change.Edits.Count > 0)
                {
                    foreach (InspectedApp inspected in session.Inspecting)
                    {
                        inspected.App.Xaml?.Edited(document.Path, change.Before);
                    }
                    FollowXamlWaiting();
                }
            };
            // An agent's file is written whole; the person's go in as they save (SavedByPerson), an autosave's not at all.
            document.Saved += (_, _) =>
            {
                if (AgentActs)
                {
                    XamlSaved(HotReloadAsk.Written);
                }
            };
        };
    }

    /// <summary>XAML files written on disk while not open (another editor's save, a checkout, a change of files Passenger
    /// made): each inspected app takes the text written as an edit from the text it holds, applied as a save of it applies
    /// it, to Run's app, an AppHost's services and the apps debugged; an open file's text is the editor's, which follows the
    /// disk itself.</summary>
    private async Task XamlWrittenAsync(IEnumerable<string> paths)
    {
        ProjectSession current = session;
        List<string> closed = [.. paths.Where(p => Passenger.App.LiveTree.XamlHotReload.Reaches(p) && Editors.Find(p) is null).Distinct(PathNames.Comparer)];
        if (closed.Count == 0 || !current.Inspecting.Any(a => a.App.Xaml is not null))
        {
            return;
        }
        List<(string Path, string? Text)> written = await BackgroundWork.Run(() => closed.Select(p => (p, EditorArea.Read(p)?.ToString())).ToList());
        if (session != current || current.IsEnded)
        {
            return;
        }
        bool edited = false;
        foreach (InspectedApp inspected in current.Inspecting)
        {
            foreach ((string path, string? text) in written)
            {
                edited |= inspected.App.Xaml?.Written(path, text) == true;
            }
        }
        if (edited)
        {
            FollowXamlWaiting();
            XamlSaved(HotReloadAsk.Written);
            current.Debug.XamlWritten();
        }
    }

    /// <summary>Whether the app Run runs without dotnet watch has XAML edits it has not taken.</summary>
    private bool RunXamlEdited => !buildRun.WatchesHotReload && session.RunApp is { Xaml.Changed: true, State: not Passenger.App.LiveTree.LiveAppState.Ended };

    /// <summary>The apps a XAML file's save applies its edits to, beside the debugger's: Run's, and each service an AppHost
    /// runs undebugged, those with edits they have not taken; one run with Hot Reload through the debugger takes them there, after its C#.</summary>
    private IReadOnlyList<InspectedApp> XamlSaveTakers => [.. session.Inspecting.Where(a => a.Kind is RunningKind.Run or RunningKind.Service
        && a.App is { Xaml.Changed: true, State: not Passenger.App.LiveTree.LiveAppState.Ended } && !session.Debug.Running.Any(r => r.App == a.App))];

    /// <summary>How many files of Run's app and an AppHost's services hold XAML edits, and why they wait, as the flame last showed.</summary>
    private (int Files, Words? Why) xamlWaiting;

    private (int Files, Words? Why) XamlWaiting => (XamlSaveTakers.SelectMany(a => a.App.Xaml!.Files).Distinct(PathNames.Comparer).Count(),
        XamlSaveTakers.Select(a => a.App.Xaml!.WhyWaiting).FirstOrDefault(w => w is not null));

    /// <summary>The flame's dot follows XAML edited or taken, as it follows C#.</summary>
    private void FollowXamlWaiting()
    {
        session.Debug.FollowWaiting();
        if (XamlWaiting != xamlWaiting)
        {
            ShowHotReloadButtons();
        }
    }

    /// <summary>Whether a file's edits may reach a running program: C#, Razor and Visual Basic, XAML and a form's design.</summary>
    private static bool ReachesPrograms(string path) => Passenger.App.LiveTree.XamlHotReload.Reaches(path)
        || Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".vb" or RazorFiles.Component or RazorFiles.Page;

    /// <summary>Whether Save has edits to bring into a running program from a file already saved, an autosave's say; of Save
    /// All's, <paramref name="shown"/> null.</summary>
    private bool SaveApplies(OpenDocument? shown, bool all = false) => settings.HotReloadOnSave && (all || shown?.Saves is { } file && ReachesPrograms(file.Path))
        && (session.Debug.TakesSave || XamlSaveTakers.Any(a => a.App.Xaml!.AsksAtSave));

    /// <summary>The person saved: what is run and debugged takes the edits that wait, as Settings say.</summary>
    private void SavedByPerson()
    {
        if (settings.HotReloadOnSave)
        {
            XamlSaved(HotReloadAsk.Saved);
            session.Debug.SavedByPerson();
        }
    }

    /// <summary>An apply asked of Run's app, run once the saves of one Save All are done.</summary>
    private bool xamlOnSave;

    private void XamlSaved(HotReloadAsk asked)
    {
        if (xamlOnSave || !settings.HotReloadOnSave || !XamlSaveTakers.Any(a => a.App.Xaml!.AsksAtSave))
        {
            return;
        }
        xamlOnSave = true;
        ProjectSession saved = session;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            xamlOnSave = false;
            if (session == saved && !saved.IsEnded)
            {
                IdeErrors.Observe(ApplyRunXamlAsync(asked));
            }
        });
    }

    /// <summary>The XAML edits applied to the app Run runs and to an AppHost's services run undebugged (<see cref="XamlSaveTakers"/>),
    /// each said where Hot Reload says what it applied: the status bar, Run's in the Run window, and Problems' Hot Reload
    /// tab. Run's outcome; null when it had none to take.</summary>
    private async Task<HotReloadOutcome?> ApplyRunXamlAsync(HotReloadAsk asked = HotReloadAsk.Pressed)
    {
        HotReloadOutcome? run = null;
        foreach (InspectedApp taker in XamlSaveTakers)
        {
            HotReloadOutcome? outcome = await ApplyXamlAsync(taker, asked);
            run = taker.Kind == RunningKind.Run ? outcome : run;
        }
        return run;
    }

    /// <summary>One app's XAML edits applied, said as <see cref="ApplyRunXamlAsync"/> says it.</summary>
    private async Task<HotReloadOutcome?> ApplyXamlAsync(InspectedApp taker, HotReloadAsk asked)
    {
        if (taker.App.Xaml is not { } xaml)
        {
            return null;
        }
        ProjectSession current = session;
        HotReloadOutcome? outcome = await xaml.ApplyAsync(paused: false);
        if (outcome is null || session != current || current.IsEnded)
        {
            return outcome;
        }
        FollowXamlWaiting();
        outcome = outcome with { Asked = asked };
        if (!outcome.IsSaid)
        {
            ShowHotReload(outcome);
            return outcome;
        }
        if (taker.Kind == RunningKind.Run)
        {
            Bottom.Run.Say(Debugging.DebuggingWords.HotReloadSaid(outcome.Said), outcome.Result is not (HotReloadResult.Applied or HotReloadResult.NothingToApply));
        }
        else
        {
            outcome = outcome with { Said = Debugging.DebuggingWords.HotReloadOf(taker.Name, outcome.Said) };
        }
        ShowHotReload(outcome);
        Say(outcome.Said, outcome.Problems.Count > 0 ? HotReloadPlace : null);
        return outcome;
    }

    /// <summary>Why Godot's editor Run started takes no Hot Reload (<see cref="GodotLaunch.EditorReloads"/>).</summary>
    public static Words GodotEditorRunsWithout(string name) => LaunchWords.RunsUnreloaded(name, GodotLaunch.EditorReloads);

    /// <summary>The words dotnet watch says an apply came to with, on a line of its own that begins "dotnet watch" (as Run
    /// starts it, its emojis suppressed), what each means, and what it came to.</summary>
    private static readonly (string Words, Words Said, HotReloadResult Result)[] WatchSays =
    [
        ("changes applied", DebuggingWords.WatchApplied, HotReloadResult.Applied),
        ("No managed code changes to apply", DebuggingWords.WatchNothingToApply, HotReloadResult.NothingToApply),
        ("Restart is needed to apply the changes", DebuggingWords.WatchRestarting, HotReloadResult.RestartNeeded),
        ("Attempted to invoke a deleted method implementation", DebuggingWords.WatchDeletedMethodCalled, HotReloadResult.RestartNeeded),
        ("Restarting application", DebuggingWords.WatchRestarting, HotReloadResult.RestartNeeded),
        ("Unable to apply changes due to compilation errors", DebuggingWords.WatchDoesNotCompile, HotReloadResult.Errors),
        // The compiler's word for a source generator that failed, after which dotnet watch finds no change to apply.
        ("warning CS8785:", DebuggingWords.WatchGeneratorFailed, HotReloadResult.Errors),
    ];

    /// <summary>The variable that gives <see cref="WatchSaysLater"/> in milliseconds.</summary>
    [IdentifierHome]
    public const string WatchSaysLaterVariable = "PASSENGER_WATCH_LATER_MS";

    /// <summary>How long an agent's answer waits, once dotnet watch has applied the changes, for the restart they can
    /// still end in when the program next calls a method the update deleted (one whose signature changed); the status
    /// bar follows on whatever the answer. 10 s, or what <see cref="WatchSaysLaterVariable"/> gives; a value there that
    /// is no whole number of milliseconds above 0 is fatal.</summary>
    internal static TimeSpan WatchSaysLater => EnvironmentValues.Milliseconds(WatchSaysLaterVariable, TimeSpan.FromSeconds(10));

    /// <summary>How soon after finding nothing to apply dotnet watch has said that a source generator failed.</summary>
    private static readonly TimeSpan GeneratorSaidWithin = TimeSpan.FromSeconds(0.5);

    /// <summary>Ends following what dotnet watch says of the last save made for it; null when none is followed.</summary>
    private Action? unfollowWatch;

    /// <summary>What the status bar said as the last save for dotnet watch was made, before dotnet watch said anything of it.</summary>
    private Words? savedForWatch;

    private void UnfollowWatch()
    {
        Action? unfollow = unfollowWatch;
        unfollowWatch = null;
        unfollow?.Invoke();
    }

    /// <summary>A program under dotnet watch takes edits as their files are saved: they are saved, and what dotnet watch says
    /// of them, a line at a time in the Run window, is said in the status bar however late (its last word, or a restart,
    /// standing) until the next save, the run's end or the program's, as a changed signature restarts the program only at its
    /// next call. The answer is what dotnet watch said of them, or of the program's end, failed build or start again,
    /// <paramref name="later"/> after an apply unless a restart or an end comes sooner; null if nothing in 30 s or before the following ended.</summary>
    internal async Task<HotReloadOutcome?> SaveForWatchAsync(TimeSpan later)
    {
        UnfollowWatch();
        // Before the following begins, which this save would end.
        if (await Editors.SaveAllLandedAsync(null, CancellationToken.None) is { } unsaved)
        {
            savedForWatch = DebuggingWords.HotReloadUnsaved(unsaved);
            status.Text = savedForWatch;
            return null;
        }
        savedForWatch = DebuggingWords.SavedForWatch;
        status.Text = savedForWatch;
        ProjectSession current = session;
        ProcessRunner run = current.Runner;
        TaskCompletionSource said = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource settled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        HotReloadOutcome? last = null;
        EventHandler<string> heard = (_, line) =>
        {
            // A restart said stands: dotnet watch can tell of the apply after it, the deleted method called first.
            if (session != current || WatchMeant(line) is not { } meant
                || (last?.Result == HotReloadResult.RestartNeeded && meant.Result == HotReloadResult.Applied))
            {
                return;
            }
            // Words meaning what the last meant keep its words: "Restarting application" after the reason for it.
            Words words = last?.Result == meant.Result ? last.Said : meant.Said;
            // dotnet watch writes the compiler's errors in the Run window.
            Say(words, meant.Result == HotReloadResult.Errors ? StatusPlace.Window(Dock, ToolWindowIds.Run) : null);
            last = new HotReloadOutcome(meant.Result, words);
            said.TrySetResult();
            if (meant.Result is not (HotReloadResult.Applied or HotReloadResult.NothingToApply))
            {
                settled.TrySetResult();
            }
        };
        EventHandler<int> ended = (_, _) => UnfollowWatch();
        // The program's end before or after the apply, its build failed, or its start again: what the save came to, said already.
        BuildRunController watched = buildRun;
        EventHandler<HotReloadOutcome> told = (_, outcome) =>
        {
            last = outcome;
            UnfollowWatch();
        };
        run.Line += heard;
        run.Exited += ended;
        watched.WatchSaid += told;
        unfollowWatch = () =>
        {
            run.Line -= heard;
            run.Exited -= ended;
            watched.WatchSaid -= told;
            // An answer still waiting is what dotnet watch had said by then.
            said.TrySetResult();
            settled.TrySetResult();
        };
        if (await Task.WhenAny(said.Task, Task.Delay(TimeSpan.FromSeconds(30))) == said.Task && later > TimeSpan.Zero)
        {
            // Nothing to apply is said just before why, where a source generator failed.
            await Task.WhenAny(settled.Task, Task.Delay(last is { Result: HotReloadResult.NothingToApply } && later > GeneratorSaidWithin ? GeneratorSaidWithin : later));
        }
        return last;
    }

    /// <summary>What a line of dotnet watch's says an apply came to, or null: the program's own lines are never its.</summary>
    private static (Words Said, HotReloadResult Result)? WatchMeant(string line)
    {
        if (!line.StartsWith("dotnet watch", StringComparison.Ordinal))
        {
            return null;
        }
        foreach ((string words, Words meaning, HotReloadResult result) in WatchSays)
        {
            if (line.Contains(words, StringComparison.Ordinal))
            {
                return (meaning, result);
            }
        }
        return null;
    }

    /// <summary>Whether Apply Hot Reload Changes goes to dotnet watch: what Run runs with Hot Reload, nothing being debugged.</summary>
    internal bool HotReloadWatched => session.Debug.HotReload is null && !session.Debug.IsDebugging && session.Debug.Running.Count == 0 && buildRun.WatchesHotReload;

    /// <summary>Apply Hot Reload Changes to what is debugged or run with Hot Reload through the debugger, under the action's
    /// work, as the window's action and an agent's run_hot_reload run it (<see cref="DebugController.ApplyAllAsync"/>), each
    /// restart made as <paramref name="restart"/> says; null when one is under way already.</summary>
    internal async Task<HotReloadApplied?> ApplyHotReloadAsync(HotReloadRestart restart)
    {
        if (work.Begin(AppActions.ApplyHotReloadChanges, DebuggingWords.ApplyingHotReload, stoppable: false) is not { } working)
        {
            return null;
        }
        using (working)
        {
            ProjectSession current = session;
            if (!current.Debug.IsDebugging && current.Debug.Running.Count == 0 && await ApplyRunXamlAsync() is { } run)
            {
                return new HotReloadApplied(run, false);
            }
            return await current.Debug.ApplyAllAsync((outcome, running) => session == current && !current.IsEnded
                ? restart(outcome, running) : Task.FromResult(false));
        }
    }

    /// <summary>Why Apply Hot Reload Changes cannot run, as the action says it, or null.</summary>
    internal Words? WhyNoHotReload() => actions!.WhyNot(AppActions.ApplyHotReloadChanges, actions.Context());

    /// <summary>What Apply Hot Reload Changes says where Godot reloads a game's GDScript as each file is saved, there being
    /// nothing else to apply: the chosen debugged game's GDScript session (<see cref="DebugController.ReloadedAsSaved"/>), or a
    /// game of GDScript alone Run runs with Hot Reload. Null for anything else.</summary>
    internal Words? ScriptsReloadAsSaved() => session.Debug.Running.Count > 0 ? null
        : session.Debug.HotReload is not null || session.Debug.IsDebugging ? session.Debug.ReloadedAsSaved
        : buildRun.IsRunning && session.RunPlan is { ScriptsAlone: true, GodotEditor: false } scripts && session.Games.Any(g => g.Name == scripts.Name && g.ReloadsScripts)
            ? DebugController.ScriptsReloadAsSaved(scripts.Name) : null;

    /// <summary>The open scripts with unsaved edits of the game whose GDScript Godot reloads as each file is saved
    /// (<see cref="ScriptsReloadAsSaved"/>), which only a save brings into it; none for any other run.</summary>
    internal IReadOnlyList<OpenDocument> UnsavedGameScripts()
    {
        if (ScriptsReloadAsSaved() is null)
        {
            return [];
        }
        List<string> folders = [.. session.Games.Where(g => g.ReloadsScripts).Select(g => g.Folder)];
        return [.. Editors.Documents.Where(d => d.IsModified && GodotFileKinds.IsScript(d.Path) && folders.Any(f => PathNames.IsUnder(d.Path, f)))];
    }

    /// <summary>Saves a game's unsaved scripts, their writes landed, as Save All saves: Godot reloads each in the game as it
    /// is saved. What came of it, in words.</summary>
    internal async Task<Words> SaveGameScriptsAsync(IReadOnlyList<OpenDocument> scripts)
    {
        UiThread.Check();
        Words game = session.Games.FirstOrDefault(g => g.ReloadsScripts)?.Name is { } name ? Words.Verbatim(name) : DebuggingWords.TheGame;
        List<string> refused = [.. scripts.Where(script => !Editors.Save(script)).Select(script => script.Name)];
        Words? unlanded = await EditorArea.LandedAsync(null, CancellationToken.None);
        List<string> saved = [.. scripts.Select(script => script.Name).Except(refused)];
        return refused.Count > 0 || unlanded is not null
            ? DebuggingWords.ScriptsNotAllSaved(game, unlanded ?? DebuggingWords.CouldNotBeSaved(Plural.Listed(Words.Names(refused))))
            : DebuggingWords.ScriptsSaved(Plural.Listed(Words.Names(saved)), saved.Count, game);
    }

    /// <summary>The restart for edits Hot Reload could not apply, as an agent asks it: never the question, which is the
    /// person's; <paramref name="running"/> for the services of a container run with Hot Reload, else the program debugged.</summary>
    internal Task<bool> RestartForAgentAsync(HotReloadOutcome outcome, bool running) => running
        ? RestartOwnedServicesAsync(session, outcome, outcome.Restart)
        : RestartForAgentAsync(outcome, session.Debug.Chosen, session.Debug.Session);

    private async Task<bool> RestartForAgentAsync(HotReloadOutcome outcome, DebugTab? tab, DebugSession? debugged, CancellationToken cancel = default)
    {
        ProjectSession next = session;
        DebugController debugger = next.Debug;
        if (cancel.IsCancellationRequested || next.IsEnded)
        {
            return false;
        }
        if (tab is null || debugged is null || !tab.IsLive || tab.Session != debugged || debugger.TabOf(debugged) != tab)
        {
            return false;
        }
        if (tab.RestartFor is { } restart)
        {
            bool restarted = await restart(outcome);
            return restarted && session == next && !next.IsEnded && !cancel.IsCancellationRequested;
        }
        return debugger.Chosen == tab && await RestartForEditAsync(next, outcome, ask: false)
            && !cancel.IsCancellationRequested;
    }

    /// <summary>What the flame's tip says waits, and why after an apply that took none of it; null while nothing does.</summary>
    public Words? HotReloadWaits { get; private set; }

    /// <summary>Apply Hot Reload Changes on the toolbar, and in the Debug and Run windows, while a program runs with Hot
    /// Reload: debugged with it, or run under dotnet watch; each with its dot while edits wait for it, saying how many files.</summary>
    private void ShowHotReloadButtons()
    {
        bool debugged = session.Debug.HotReload is not null;
        bool watched = buildRun.WatchesHotReload || session.Debug.Running.Count > 0;
        List<Words> waits = [];
        xamlWaiting = XamlWaiting;
        if (session.Debug.FilesWaiting + xamlWaiting.Files is int files and > 0)
        {
            waits.Add(DebuggingWords.FilesWaitForHotReload(files));
        }
        if (session.Debug.KeptInBrowser.Count is int kept and > 0)
        {
            waits.Add(DebuggingWords.FilesOldInBrowser(kept));
        }
        Words? waiting = waits.Count == 0 ? null : waits.Aggregate(Clauses.Then);
        if (waiting is not null && (session.Debug.WhyWaiting ?? xamlWaiting.Why) is { } why)
        {
            waiting = Clauses.Below(waiting, why);
        }
        HotReloadWaits = waiting;
        HotReloadButton.IsVisible = debugged || watched || xamlWaiting.Files > 0;
        FollowActionButtons();
        ToolButtons.Waiting(HotReloadButton, waiting);
        Bottom.Debug.ShowHotReload(debugged, debugged && session.Debug.WhyNotApply() is null, waiting);
        Bottom.Run.ShowHotReload(watched, waiting);
    }

    /// <summary>What an update came to shown in Problems and the Live Visual Tree, Problems opened where one the person pressed
    /// for could not apply.</summary>
    private void ShowHotReload(HotReloadOutcome outcome)
    {
        Bottom.Problems.ShowHotReload(outcome.Said, outcome.Problems);
        liveTree!.ShowHotReload(outcome.Problems);
        if (outcome.Asked == HotReloadAsk.Pressed && outcome.Problems.Any(p => p.Severity == Run.ProblemSeverity.Error))
        {
            Dock.Show(ToolWindowIds.Problems);
        }
    }

    private void BindHotReload(ProjectSession next)
    {
        UnfollowWatch();
        DebugController debugger = next.Debug;
        debugger.WaitingChanged += (_, _) => WhileBound(next, ShowHotReloadButtons);
        debugger.Applied += (_, outcome) =>
        {
            if (session == next && next.Debug == debugger)
            {
                ShowHotReload(outcome);
                // The debugger has said it; code left old in the browser is a restart away, its edits that could not apply, or warned, are where to see more.
                if (!outcome.IsSaid)
                {
                    return;
                }
                if (outcome.KeptInBrowser.Count > 0)
                {
                    Say(outcome.Said, new StatusPlace(DebuggingWords.RestartForBrowser, RestartForBrowser));
                }
                else if (outcome is { Asked: HotReloadAsk.Saved, Result: HotReloadResult.RestartNeeded })
                {
                    Say(outcome.Said, new StatusPlace(DebuggingWords.RestartForEdits, () => IdeErrors.Observe(ApplyHotReloadAsync(RestartForAgentAsync))));
                }
                else if (outcome.Problems.Count > 0)
                {
                    Say(outcome.Said, HotReloadPlace);
                }
            }
        };
        debugger.RestartFor = outcome => session == next && !next.IsEnded
            ? RestartForEditAsync(next, outcome) : Task.FromResult(false);
        // A container run's services, under Run with Hot Reload: built again and restarted, as dotnet watch restarts its program.
        debugger.RestartRunningFor = outcome => session == next && !next.IsEnded && settings.RestartOnRudeEdit
            ? RestartOwnedServicesAsync(next, outcome, outcome.Restart)
            : Task.FromResult(false);
    }

    private async Task<bool> RestartOwnedServicesAsync(ProjectSession current, HotReloadOutcome outcome, IReadOnlyList<string> names)
    {
        if (session != current || current.IsEnded)
        {
            return false;
        }
        bool restarted = names.Count > 0;
        // A Godot game Run runs with Hot Reload is built and started again, as dotnet watch restarts its program.
        foreach (string game in names.Where(buildRun.RunsGameWithHotReload).ToList())
        {
            restarted &= await buildRun.RestartGameForEditAsync(game);
            if (session != current || current.IsEnded)
            {
                return false;
            }
        }
        // Each run of services restarts its own, a container run's and an Aspire AppHost's the same way.
        foreach (ServiceRun run in session.ServiceRuns.ToList())
        {
            string[] its = [.. names.Where(name => run.Services.Any(service => run.SessionName(service) == name))];
            if (its.Length > 0)
            {
                restarted &= await buildRun.RestartServicesForEditAsync(outcome, its);
            }
            if (session != current || current.IsEnded)
            {
                return false;
            }
        }
        return restarted;
    }

    /// <summary>The programs whose pages keep old code in the browser restarted, as the person asks by a click on what Hot
    /// Reload said of it.</summary>
    private void RestartForBrowser()
    {
        if (session.Debug.KeptInBrowser.Count > 0)
        {
            IdeErrors.Observe(session.Debug.RestartForBrowserAsync(RestartForAgentAsync));
        }
    }

    /// <summary>Restarts the program Debug launched so the edits Hot Reload could not apply run: stopped, built and launched
    /// again with its configuration and the breakpoints, asked first as Settings says unless <paramref name="ask"/> is false.
    /// True once the new session is open.</summary>
    private async Task<bool> RestartForEditAsync(ProjectSession next, HotReloadOutcome outcome, bool ask = true)
    {
        DebugController debugger = next.Debug;
        DebugTab? tab = debugger.Chosen;
        DebugSession? debugged = tab?.Session;
        if (session != next || next.IsEnded || tab is null || !tab.IsLive || debugged is null)
        {
            return false;
        }
        // A container run's services are built again and restarted, each attached to again as it starts held.
        if (tab.RestartFor is null && tab.Group is not null && debugged.Attached)
        {
            bool restarted = (!ask || settings.RestartOnRudeEdit)
                && await buildRun.RestartServicesForEditAsync(outcome, outcome.Restart.Count > 0 ? outcome.Restart : [tab.Name]);
            return restarted && session == next && !next.IsEnded;
        }
        if (debugged.Attached)
        {
            return false;
        }
        if (ask && !settings.RestartOnRudeEdit)
        {
            if (neverRestart == debugged)
            {
                return false;
            }
            Words? answer = await new ChoiceDialog(DebuggingWords.HotReloadTitle, DebuggingWords.RestartAskedAfter(outcome.Said, RestartQuestion), RestartAnswers,
                DebuggingWords.RestartYes).ShowDialog<Words?>(this);
            if (session != next || next.IsEnded || debugger.Chosen != tab || tab.Session != debugged || !tab.IsLive)
            {
                return false;
            }
            if (answer == DebuggingWords.RestartAlways)
            {
                ApplySettings(settings with { RestartOnRudeEdit = true });
            }
            else if (answer == DebuggingWords.RestartNever)
            {
                neverRestart = debugged;
                return false;
            }
            else if (answer != DebuggingWords.RestartYes)
            {
                return false;
            }
            if (session != next || next.IsEnded || debugger.Chosen != tab || tab.Session != debugged || !tab.IsLive)
            {
                return false;
            }
        }
        status.Text = DebuggingWords.RestartingToApply;
        tab.Console.Say(DebuggingWords.RestartingToApplyLine);
        if (tab.RestartFor is { } restart)
        {
            bool restarted = await restart(outcome);
            return restarted && session == next && !next.IsEnded;
        }
        Stopwatch took = Stopwatch.StartNew();
        Words? refused = await buildRun.RestartDebugAsync(tab.Name);
        if (session != next || next.IsEnded)
        {
            return false;
        }
        LastHotReloadRestart = took.Elapsed;
        if (refused is not null)
        {
            status.Text = DebuggingWords.NotRestartedToApply(refused);
            return false;
        }
        // The restart's build took Problems to its own tab; the edits that needed the restart are what to see.
        Bottom.Problems.Shown = ProblemsTab.HotReload;
        Words said = Debugging.DebuggingWords.RestartedToApply(Durations.Words(took.Elapsed), outcome.Said);
        IdeLog.Write(IdeLog.Debugger, said.English);
        tab.Console.Say(Debugging.DebuggingWords.HotReloadSaid(said));
        // Each edit that needed it, in a compiler message's shape, at the compiler's line, which the console links to its line.
        foreach (Run.Problem rude in outcome.Problems.Where(p => p.Path is not null))
        {
            Lsp.LspPosition at = CSharp.ServerPlaces.ServerPositionOf(CSharp.ServerPlaces.TextOf(Editors, rude.Path!), rude.Position);
            tab.Console.Append(string.Create(CultureInfo.InvariantCulture, $"{rude.Path}({at.Line + 1},{at.Character + 1}): {(rude.Severity == Run.ProblemSeverity.Error ? "error" : "warning")} {rude.Code}: {rude.Message}\n"));
        }
        Say(said, outcome.Problems.Count > 0 ? HotReloadPlace : null);
        return true;
    }

    /// <summary>Problems' Hot Reload tab, the first edit it lists chosen.</summary>
    private StatusPlace HotReloadPlace => StatusPlace.Problems(Dock, Bottom.Problems, ProblemsTab.HotReload, _ => true);
}
