using Avalonia.Input;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The window's terminal: its tool window, the action that opens and leaves it, and the keys it takes ahead of
/// the IDE's.</summary>
public partial class MainWindow
{
    private ToolWindows.TerminalPanel? terminal;

    /// <summary>The Terminal tool window, built as it is first shown or asked for (a program run in it, Open In Terminal,
    /// an agent's command).</summary>
    public ToolWindows.TerminalPanel TerminalPanel => terminal ?? (ToolWindows.TerminalPanel)Dock[ToolWindowIds.Terminal].Content;

    /// <summary>The names the person gave the open folder's terminal tabs, kept with it (<see cref="WorkspaceState.TerminalNames"/>).</summary>
    private IReadOnlyList<string> terminalNames = [];

    /// <summary>Asks for the name of the terminal's tab shown.</summary>
    private void RenameTerminalTab()
    {
        if (terminal?.ActiveTab is { } tab)
        {
            // Left empty, it has its own name back, which the empty box says.
            popups.Show(new Vcs.NamePopup(ActionTitles.RenameTerminalTab.TrimmedEnd('…'), tab.Title.Shown, name =>
            {
                terminal.Rename(tab, name.Trim());
                return Task.FromResult<Words?>(null);
            }) { Blank = tab.Own }, _ => { });
        }
    }

    private void AddTerminal()
    {
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Terminal, ToolWindowTitles.Terminal, IconKeys.Terminal, MakeTerminal, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Terminal,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowTerminal,
            Tools = () => terminal?.HeaderTools,
            Menus = [new MenuPlace("Tools", 0, 2)],
            KeysLeave = () => terminal?.View.IsFocused == true,
            TakesKeysAsShown = true,
        });
        actions!.Add(new IdeAction(AppActions.NewTerminalSession, ActionTitles.NewTerminalSession, ActionGroups.Terminal, _ => IdeErrors.Observe(NewTerminalSessionAsync())) { FromTerminal = true });
        actions.Add(new IdeAction(AppActions.RenameTerminalTab, ActionTitles.RenameTerminalTab, ActionGroups.Terminal, _ => RenameTerminalTab())
        {
            WhyNot = _ => terminal?.ActiveTab is null ? Refusals.NoTerminalTab : null,
        });
    }

    /// <summary>A shell of its own in the open folder, its tab made before the window shows, so showing it starts no other.</summary>
    private Task<Terminal.TerminalSession> NewTerminalSessionAsync()
    {
        Task<Terminal.TerminalSession> starting = TerminalPanel.NewSessionAsync();
        ShowToolWindow(ToolWindowIds.Terminal);
        return starting;
    }

    /// <summary>The Terminal window's view, as it is first shown or asked for, with the settings in force then.</summary>
    private ToolWindows.TerminalPanel MakeTerminal()
    {
        ToolWindows.TerminalPanel panel = terminal = new ToolWindows.TerminalPanel(() => FolderHeld ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            () => session.Folder is null && FolderHeld is not null ? null : terminalNames);
        panel.ActionRequested += (_, action) => Request(action);
        panel.NamesChanged += (_, _) => terminalNames = [.. panel.GivenNames];
        panel.CommandFailed += (_, _) => Cue(SoundCue.TerminalCommandFailed);
        panel.Emptied += (_, _) =>
        {
            bool had = panel.IsKeyboardFocusWithin;
            Dock.Hide(ToolWindowIds.Terminal);
            if (had && Editors.Active is not null)
            {
                Editors.CodeEditor.Focus();
            }
        };
        // Going to the terminal is leaving the code, as going to another program is: what is not saved is (Autosave).
        panel.View.GotFocus += (_, _) => SaveOnLeaving();
        AddTerminalLinks(panel);
        FollowTerminalLook(panel, settingsStore.Effective, null);
        FollowTerminalSettings(panel, settings, null);
        if (!Unseen && !AgentsOwn)
        {
            panel.AskToEnd = running => ConfirmAsync(WindowWords.TerminalProgramsTitle(running.Count),
                WindowWords.TerminalProgramsAsked(running.Count, Plural.Listed(Words.Names(running))), WindowWords.EndPrograms(running.Count), null, lasting: true);
        }
        return panel;
    }

    /// <summary>The session the person agreed to leave though it ends what runs in the terminal, for the whole of the leaving it was asked
    /// of alone, however long a share takes to answer; null for none.</summary>
    private ProjectSession? terminalAgreed;

    /// <summary>Whether leaving the folder asks first about programs its terminals run, whose unsaved text or work would go
    /// with them, and a person is there to answer.</summary>
    private bool AsksOfTerminal => terminalAgreed != session && !Unseen && !AgentsOwn && terminal is { Programs.Count: > 0 };

    /// <summary>Asks whether leaving the folder as <paramref name="leaving"/> says (<see cref="LeavingSolution"/> and its kin,
    /// opening the folder <paramref name="opening"/>) may end what runs in the terminal, every tab's in one question: true to
    /// go on, false for Cancel, which is the default.</summary>
    private async Task<bool> TerminalAskedAsync(string leaving, string? opening = null, Mcp.AgentOpening? opener = null)
    {
        ProjectSession asked = session;
        IReadOnlyList<string> running = terminal?.Programs ?? [];
        Words yes = leaving switch { Quitting => WindowWords.EndAndQuit, Opening => WindowWords.EndAndOpen, _ => WindowWords.EndAndClose };
        bool agreed = running.Count == 0 || await ConfirmLeavingAsync(WindowWords.TerminalProgramsTitle(running.Count),
            WindowWords.TerminalProgramsEnd(running.Count, Plural.Listed(Words.Names(running)), leaving, opening ?? string.Empty), yes, opener) && session == asked;
        terminalAgreed = agreed ? asked : null;
        return agreed;
    }

    /// <summary>The leaving agreed to (<see cref="TerminalAskedAsync"/>) is done or was given up: the next one asks again.</summary>
    private void LeavingEnded(ProjectSession left)
    {
        if (terminalAgreed == left)
        {
            terminalAgreed = null;
        }
    }

    /// <summary>Close Solution once what runs in its terminals is answered for.</summary>
    private async Task CloseSolutionTerminalAsync()
    {
        ProjectSession left = session;
        if (!await TerminalAskedAsync(LeavingSolution))
        {
            return;
        }
        try
        {
            if (AskedOfVolume() is { } answers)
            {
                await OnceVolumeAskedAsync(answers, Close);
            }
            else
            {
                await Close();
            }
        }
        finally
        {
            LeavingEnded(left);
        }

        Task Close()
        {
            CloseSolution(asked: true);
            return Task.CompletedTask;
        }
    }

    /// <summary>Another folder opened here over programs running in the terminal: asked, it opens once agreed, else not at all.</summary>
    private async Task OpenTerminalAskedAsync(string path, string folder, Mcp.AgentOpening? opener, Action? opened)
    {
        ProjectSession left = session;
        bool agreed = await TerminalAskedAsync(Opening, Path.GetFileName(folder), opener);
        try
        {
            await OpenOnceAnsweredAsync(agreed, path, opener, opened);
        }
        finally
        {
            LeavingEnded(left);
        }
    }

    /// <summary>The terminal's look as the settings shown give it, a Settings dialog's preview too: the code font in force
    /// unless it has a font of its own.</summary>
    private static void FollowTerminalLook(ToolWindows.TerminalPanel panel, Passenger.App.Settings.AppSettings next, Passenger.App.Settings.AppSettings? before)
    {
        panel.View.FontSize = next.TerminalFontSize;
        if (before is null || before.TerminalFontFamily != next.TerminalFontFamily)
        {
            if (Editor.CodeFonts.Named(next.TerminalFontFamily) is { } own)
            {
                panel.View.FontFamily = own;
            }
            else
            {
                panel.View.ClearValue(Terminal.TerminalView.FontFamilyProperty);
            }
        }
        panel.View.CursorBlinking = next.TerminalCursorBlinking;
        panel.View.CursorStyle = next.TerminalCursorStyle;
    }

    /// <summary>The terminal's ways as the settings in force give them: a shell no longer set given back to the system's.</summary>
    private static void FollowTerminalSettings(ToolWindows.TerminalPanel panel, Passenger.App.Settings.AppSettings next, Passenger.App.Settings.AppSettings? before)
    {
        panel.View.CopyOnSelection = next.TerminalCopyOnSelection;
        if (next.TerminalShell is { } shell && Run.CommandLine.Split(shell) is { Count: > 0 } parts)
        {
            panel.Shell = (parts[0], [.. parts.Skip(1)]);
        }
        else if (before?.TerminalShell is not null)
        {
            panel.Shell = null;
        }
    }

    /// <summary>Open In, Terminal from the Explorer: a new tab of the Terminal window, its shell started in a
    /// folder.</summary>
    public Task<Terminal.TerminalSession> OpenTerminalAt(string at)
    {
        // The tab is made before the window shows, so showing it starts no shell of its own in the open folder.
        Task<Terminal.TerminalSession> starting = TerminalPanel.NewSessionAsync(at);
        ShowToolWindow(ToolWindowIds.Terminal);
        return starting;
    }

    /// <summary>The actions whose keys a program a run configuration runs in the terminal leaves the IDE: Run, Debug,
    /// Rerun, Stop and the debugger's, back and forward through its recording among them, so a person runs it again, steps and stops with them.</summary>
    private static readonly HashSet<string> ProgramLeaves =
    [
        AppActions.RunProgram, AppActions.Debug, AppActions.Rerun, AppActions.Stop,
        AppActions.Resume, AppActions.Pause, AppActions.StepOver, AppActions.StepInto, AppActions.StepOut,
        AppActions.SmartStepInto, AppActions.ForceStepOver, AppActions.ForceStepInto, AppActions.StepBack, AppActions.StepForward, AppActions.ShowExecutionPoint,
    ];

    /// <summary>Whether a key goes to the focused terminal alone rather than the IDE: everything but Cmd's keys on the Mac
    /// (save Cmd+K, its Clear Buffer), a begun chord's second key, a modifier alone (which types nothing, so the keymap hears
    /// it too, for a double tap's Run Anything), the shortcuts of the actions that run from the terminal (<see
    /// cref="IdeAction.FromTerminal"/>; never a Ctrl+letter or Ctrl+arrow, the shell's), and, in a program's tab, Stop's and
    /// the debugger's (<see cref="ProgramLeaves"/>).</summary>
    private bool TerminalTakes(object? focused, KeyEventArgs e)
    {
        if (focused is not Terminal.TerminalView || keys.IsPending || KeymapDispatcher.IsModifierOnly(e.Key))
        {
            return false;
        }
        if (OperatingSystem.IsMacOS() && e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            // Cmd's keys are the IDE's, but for Cmd+K, the terminal's Clear Buffer (the editor's chords begin with it).
            return e.KeyModifiers == KeyModifiers.Meta && e.Key == Key.K;
        }
        if (e.KeyModifiers == KeyModifiers.Control && e.Key is >= Key.A and <= Key.Z or Key.Left or Key.Right or Key.Up or Key.Down)
        {
            // A control character or word move the shell reads (^W, ^→), whatever a keymap gives it (Next Tab's Ctrl+Right).
            return true;
        }
        if (keys.Keymap.ActionFor(new Shortcut(Keystroke.From(e))) is not { } action)
        {
            return true;
        }
        if (action == AppActions.ShowContextMenu && OperatingSystem.IsMacOS() && !settings.OwnShortcuts().ContainsKey(action))
        {
            // No Mac program opens a menu by these keys, so they are the shell's until the person gives them to the action.
            return true;
        }
        return actions![action] is not { FromTerminal: true } && !(terminal?.ActiveTab?.Run is not null && ProgramLeaves.Contains(action));
    }
}
