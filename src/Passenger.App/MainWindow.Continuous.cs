using Avalonia.Controls;
using Passenger.App.Settings;
using Passenger.App.Testing;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>Continuous testing in the window: turned on and off for the folder's repository (its first-time question, asked at
/// the person's first run of tests there, its row in Settings, Tests › Continuous Testing and its toggle on the Unit Tests
/// window, which says how it stands), paused while the person's build, tests, debugging or profiling needs the machine, its
/// map kept in the folder's state, and each open file's lines marked with how the tests running them last ended, a press on
/// a mark, or Tests Running This Line at the caret, listing those tests.</summary>
public partial class MainWindow
{
    /// <summary>The open folder's continuous testing.</summary>
    public ContinuousTests Continuous => session.Continuous;

    private void AddContinuousTesting()
    {
        actions!.Add(new IdeAction(A.ContinuousTesting, ActionTitles.ContinuousTesting, ActionGroups.UnitTests,
            _ => Questions.Set(Declared.ContinuousTesting, !Questions.IsOn(Declared.ContinuousTesting)))
        {
            WhyNot = NeedsTestBuild,
            IsChecked = _ => Questions.IsOn(Declared.ContinuousTesting),
            Menus = [new MenuPlace("Tests", 1, 5)],
            Words = ["Test Continuously", "Rerun Tests on Save"],
        });
        actions!.Add(new IdeAction(A.TestsAtLine, ActionTitles.TestsAtLine, ActionGroups.UnitTests, ShowTestsAtCaret)
        {
            WhyNot = c => Refusals.NeedsFile(c) ?? (!session.Continuous.IsOn ? Refusals.ContinuousTestingOff
                : c.File?.Reach?.At(c.Caret.Line) is { Tests.Length: > 0 } ? null : Refusals.NoTestMappedToLine(LineNumber(c.Caret.Line))),
            Menus = [new MenuPlace("Tests", 1, 6)],
            Words = ["Covering Tests", "Show Covering Tests", "Tests Covering Line"],
        });
        Editors.Opened += (_, document) => MarkReach(session, document);
        Editors.ForEachGutter(gutter => gutter.Coverage.Asked = (line, mark) => ShowReachMenu(gutter.Editor, mark, line));
        // Work begun or ended (a build, a run of tests, a debugger's or profiler's start, a round's stage) may move its standing.
        work.Changed += (_, _) => session.Continuous.MachineChanged();
        Bottom.Tests.ContinuousRequested += (_, _) =>
        {
            Request(A.ContinuousTesting);
            ShowContinuousStanding();
        };
    }

    /// <summary>Continuous Testing's toggle on the Unit Tests window as the window's session's continuous testing stands.</summary>
    private void ShowContinuousStanding()
    {
        ContinuousTests continuous = session.Continuous;
        Bottom.Tests.ShowContinuous(continuous.IsOn, continuous.IsOn && continuous.ShowsRound, continuous.IsOn ? continuous.Standing : ActionTitles.ContinuousTesting);
    }

    /// <summary>A session's continuous testing: its folder's repository's answer read and followed, its map kept in the
    /// folder's state, the open files marked from it while it is the window's.</summary>
    private void BindContinuous(ProjectSession next)
    {
        next.Continuous.Paused = () => MachineTaken(next);
        next.Continuous.MapChanged += (_, _) =>
        {
            next.State?.TestReach.Set(next.Continuous.Map);
            if (session == next)
            {
                MarkReach(next);
            }
        };
        next.Continuous.Turned += (_, _) =>
        {
            if (session == next)
            {
                MarkReach(next);
                ShowContinuousStanding();
            }
        };
        next.Continuous.StandingChanged += (_, _) =>
        {
            if (session == next)
            {
                ShowContinuousStanding();
            }
        };
        next.Tests.BusyChanged += (_, _) => next.Continuous.MachineChanged();
        next.Debug.StateChanged += (_, _) => next.Continuous.MachineChanged();
        next.ProfiledChanged += (_, _) => next.Continuous.MachineChanged();
        buildRun.BuildFinished += (_, _) =>
        {
            if (session == next)
            {
                next.Continuous.MachineChanged();
            }
        };
        next.Continuous.Open(next.Folder, next.State?.TestReach.Value ?? new TestReachState());
        if (session == next)
        {
            ShowContinuousStanding();
        }
        IdeErrors.Observe(FollowRepositoryAsync(next));
    }

    /// <summary>The folder's repository's answers read, continuous testing turned as its answer stands.</summary>
    private async Task FollowRepositoryAsync(ProjectSession next)
    {
        await Questions.OpenAsync(next.Folder);
        if (session == next && !next.IsEnded)
        {
            next.Continuous.Turn(next.Folder is not null && Questions.IsOn(Declared.ContinuousTesting));
        }
    }

    /// <summary>Why the person's work has the machine now, which continuous testing waits out; null while it is free.</summary>
    private Words? MachineTaken(ProjectSession of) =>
        IsBuilding ? Refusals.Building
        : of.Tests.IsBusy ? TestingWords.TestsRunning
        : of.Debug.IsDebugging ? TestingWords.ProgramDebugged
        : of.Profiled is not null || of.ProfileStarting is not null ? TestingWords.ProgramProfiled
        : null;

    /// <summary>A line's number as a person reads it, from one, as written in every language.</summary>
    private static Words LineNumber(int line) => Words.Verbatim((line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    private void MarkReach(ProjectSession of)
    {
        foreach (OpenDocument document in Editors.Documents)
        {
            MarkReach(of, document);
        }
    }

    /// <summary>A file's lines marked with how the tests running them last ended, as the session's map has them where continuous
    /// testing is on; none where it is off or maps nothing of the file.</summary>
    private static void MarkReach(ProjectSession of, OpenDocument document) =>
        document.Reach = of.Continuous.IsOn && document.HoldsText && of.Continuous.Map.Files.ContainsKey(document.Path)
            && of.Continuous.Map.Marks(document.Path, TestReachState.LinesOf(document.Text.Snapshot.ToString())) is { Count: > 0 } marks
            ? new ReachedLines(document.Text, marks) : null;

    /// <summary>The menu on a line's mark: the tests that run the line, each with how it last ended, going to its code, and
    /// Run These Tests.</summary>
    private bool ShowReachMenu(CodeEditor editor, ReachedLine mark, int line)
    {
        MenuFlyout menu = new();
        List<TestNode> nodes = [.. mark.Tests.Select(MethodOf).OfType<TestNode>()];
        if (mark.Tests.Length == 0)
        {
            menu.Items.Add(ToolWindows.ListMenus.Notice(TestingWords.NoTestRunsLine(LineNumber(line))));
        }
        else
        {
            menu.Items.Add(ToolWindows.ListMenus.Heading(TestingWords.LineRunBy(LineNumber(line), mark.Tests.Length)));
            foreach (string identity in mark.Tests)
            {
                (Words shown, _, TestNode? node) = ReachedTestOf(identity);
                menu.Items.Add(ToolWindows.ListMenus.Item(shown, () => GoToTestCode(node)));
            }
            menu.Items.Add(new Separator());
            menu.Items.Add(ToolWindows.ListMenus.Item(TestingWords.RunTheseTests(nodes.Count), () => RunTests(() => session.Tests.RunAsync(Folder!, nodes)), WhyNotRunReached(nodes)));
        }
        ReachMenu = menu;
        menu.Placement = PlacementMode.Pointer;
        menu.ShowAt(editor, showAtPointer: true);
        return true;
    }

    /// <summary>Tests Running This Line…: the tests continuous testing maps to the caret's line, offered at the caret as its
    /// mark's menu offers them, each with how it last ended going to its code, and Run These Tests.</summary>
    private void ShowTestsAtCaret(ActionContext context)
    {
        int line = context.Caret.Line;
        if (context.File?.Reach?.At(line) is not { Tests.Length: > 0 } mark)
        {
            return;
        }
        List<TestNode> nodes = [.. mark.Tests.Select(MethodOf).OfType<TestNode>()];
        List<CSharp.Choice> choices = [.. mark.Tests.Select(ReachedTestOf).Select(test => new CSharp.Choice(test.Shown, test.Class, (Action)(() => GoToTestCode(test.Node))))];
        choices.Add(new CSharp.Choice(TestingWords.RunTheseTests(nodes.Count), WhyNotRunReached(nodes) ?? Words.Verbatim(string.Empty), (Action)(() =>
        {
            if (WhyNotRunReached(nodes) is { } why)
            {
                Refuse(why);
                return;
            }
            RunTests(() => session.Tests.RunAsync(Folder!, nodes));
        })));
        Assist.OfferAtCaret(TestingWords.LineRunBy(LineNumber(line), mark.Tests.Length), choices, chosen =>
        {
            (chosen?.Value as Action)?.Invoke();
            return Task.CompletedTask;
        });
    }

    /// <summary>A test a line's mark names, in the words its mark's menu says it in (with how it last ended), its class, and
    /// the method the window's tree has of it, if any.</summary>
    private (Words Shown, Words Class, TestNode? Node) ReachedTestOf(string identity)
    {
        TestNode? node = MethodOf(identity);
        string[] named = ContinuousTests.Named(identity).Method.Split('.');
        string state = session.Continuous.Map.Tests.GetValueOrDefault(identity)?.State switch
        {
            TestState.Passed => "passed",
            TestState.Failed => "failed",
            TestState.Skipped => "skipped",
            _ => "other",
        };
        return (TestingWords.ReachedTest(state, node?.Name ?? named[^1]), Words.Verbatim(named.Length > 1 ? named[^2] : string.Empty), node);
    }

    /// <summary>Goes to a test method's code, where the tree knows its file.</summary>
    private void GoToTestCode(TestNode? node)
    {
        if (node?.Path is { } path && File.Exists(path))
        {
            NavigateTo(PathNames.Canonical(path), new TextPosition(Math.Max(0, node.Line - 1), 0));
        }
    }

    /// <summary>Why Run These Tests cannot run the tests a line's mark names; null while it can.</summary>
    private Words? WhyNotRunReached(List<TestNode> nodes) =>
        session.Tests.IsBusy ? TestingWords.AlreadyRunning : nodes.Count == 0 ? TestingWords.NoneInWindow : null;

    /// <summary>The tests menu of a line's mark last opened.</summary>
    public MenuFlyout? ReachMenu { get; private set; }

    /// <summary>A test method of the tree by the identity continuous testing maps it by.</summary>
    private TestNode? MethodOf(string identity)
    {
        (string project, string method) = ContinuousTests.Named(identity);
        return session.Tests.Tree.Methods.FirstOrDefault(m => m.FullName == method && m.ProjectPath is { } its && PathNames.Same(its, project));
    }
}
