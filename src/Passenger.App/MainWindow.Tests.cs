using System.Diagnostics;
using Avalonia.Controls;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

/// <summary>Unit testing in the window: the Unit Tests window's tree from the moment a folder opens (the test projects'
/// code read for their tests, open files as they are typed, files changed on disk), its runs, the gutter's run icons and
/// their menu, and a test debugged under the IDE's own debugger.</summary>
public partial class MainWindow
{
    /// <summary>The unit test runner, its tree and its runs.</summary>
    public Testing.TestController Tests => session.Tests;

    /// <summary>The run icons beside the tests of each open file.</summary>
    public Testing.TestGutter TestGutter => testGutter;

    /// <summary>Wires the Unit Tests window, the gutter's icons and the tests found from code to the window.</summary>
    private void AddUnitTests()
    {
        // The gutter reads each open file's tests from its parse; the tree takes the same read.
        testGutter.Read += (_, read) => session.Tests.Finder.OpenRead(read.Document.Path, read.Tests);
        testGutter.OwnAttributes = path => session.Tests.Finder.AttributesOf(path);
        testGutter.ProjectsOf = path => session.Tests.Finder.ProjectsOf(path);
        testGutter.ComponentPlaces = path => session.Tests.Finder.ComponentPlaces(path);
        Editors.Opened += (_, document) =>
        {
            testGutter.Watch(document);
            // A component typed: what Razor's generator makes of it, which its tests are read from, is asked for as typing pauses.
            if (document.Path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase))
            {
                document.Text.Changed += (_, _) => session.Tests.Finder.ComponentsMayHaveMoved();
            }
        };
        Editors.Closed += (_, document) =>
        {
            testGutter.Forget(document);
            session.Tests.Finder.Closed(document.Path);
        };
        // The grouping, outcomes and sessions chosen are the folder's.
        Bottom.TestTree.ViewChanged += (_, _) => session.State?.UnitTests.Set(new Testing.UnitTestsState
        {
            Grouping = [.. Bottom.TestTree.Grouping],
            Outcomes = [.. Bottom.TestTree.Outcomes.Order()],
            Sessions = [.. Bottom.TestTree.Sessions.Select(s => new Testing.KeptTestSession { Name = s.Name, Tests = [.. s.Tests], Left = [.. s.Left] })],
            Session = Bottom.TestTree.Shown?.Name,
        });
        Bottom.Tests.ActionRequested += (_, action) => Request(action, TestsContext());
        Bottom.Tests.ActionItem = id => RowMenuItem(id, TestsContext);
        Bottom.Tests.GoToRequested += (_, node) => IdeErrors.Observe(GoToWrittenAsync(node.Written));
    }

    /// <summary>Goes to where a test is written (<see cref="Testing.TestNode.Written"/>), its line read as it was counted.</summary>
    private Task GoToWrittenAsync(Testing.TestLine? written) =>
        written is { } at ? GoToReportedAsync(at.Path, at.Line, at.Compiled) : Task.CompletedTask;

    /// <summary>Goes to a line (from one) of a file a runner or a report named (a test's, a member's a run with coverage
    /// measured), at its start: the file asked of the disk only where it may be (<see cref="FoundPaths.FileAsync"/>), and
    /// nothing where it is not there. A <paramref name="compiled"/> line, a report's, is its compiler's, read as the
    /// editor's in the file's text.</summary>
    private async Task GoToReportedAsync(string? path, int line, bool compiled = false)
    {
        if (path is not null && await FoundPaths.FileAsync(path) is { } file)
        {
            NavigateTo(file, compiled ? CSharp.ServerPlaces.PositionOfCompiled(file, CSharp.ServerPlaces.TextOf(Editors, file), new Lsp.LspPosition(Math.Max(0, line - 1), 0))
                : new TextPosition(Math.Max(0, line - 1), 0));
        }
    }

    /// <summary>Where the Unit Tests window's buttons and row menu run their actions: on the rows chosen, as with the keys there.</summary>
    private ActionContext TestsContext() => ToolContext(ToolWindowIds.Tests, Bottom.Tests);

    /// <summary>A session's test runner says what it does in the status bar and the Unit Tests window while it is the
    /// window's, debugs a test under the window's debugger, and labels its runs in the folder's Local History.</summary>
    private void BindTests(ProjectSession next)
    {
        Testing.TestController tests = next.Tests;
        tests.Message += (_, message) => WhileBound(next, () =>
        {
            // Said in the Unit Tests window too, over the run's results, which is where to see more.
            Say(message, StatusPlace.Window(Dock, ToolWindowIds.Tests));
            Bottom.Tests.Tell(message);
        });
        // A build lists the tests of the projects whose runner alone finds them, as they were built.
        buildRun.BuildFinished += (_, built) => WhileBound(next, () =>
        {
            if (built.Succeeded)
            {
                tests.ListByRunner();
            }
        });
        // The Unit Tests window's Stop has something to end only while a run (or a look for the tests) goes on.
        tests.BusyChanged += (_, _) => WhileBound(next, () => Bottom.Tests.IsRunning = tests.IsBusy);
        Bottom.Tests.IsRunning = tests.IsBusy;
        // An open GDScript file read before its Godot project was known to carry GUT is read again once the projects are listed.
        tests.Finder.Changed += (_, _) => WhileBound(next, () => testGutter.ReadUnplaced());
        // The open files' tests are read again by the test attributes their projects derive, once those are known.
        tests.Finder.AttributesChanged += (_, _) => WhileBound(next, () => testGutter.ReadAgain());
        HashSet<DebugTab> testHosts = [];
        tests.BeginAspireTest = (project, debug, cancel) => next.Aspire.BeginTestAsync(project, debug, cancel);
        tests.LaunchUnderDebugger = start => LaunchTestHost(next, start, testHosts);
        tests.AttachDebugger = (processId, reload, recorder) => AttachTestHost(next, processId, reload, recorder, testHosts);
        tests.RecorderFor = environment => next.Debug.RecorderFor(environment);
        // A debugged test host takes Hot Reload, with its update handlers, as Settings has it while debugging.
        tests.ReloadFor = (assembly, environment) => next.Debug.HotReloadOn()
            && Debugging.UpdateHandlerHook.ForTestHost(assembly, environment) is ({ } hook, { } variables) ? new Testing.TestHostReload(variables, hook) : null;
        tests.DebugGame = (start, folder, leading, csharp, heard) => DebugTestGame(next, start, folder, leading, csharp, testHosts, heard);
        tests.DebugOnDevice = (plan, heard) => DebugTestsOnDevice(next, plan, testHosts, heard);
        tests.EndDebugging = () => Task.WhenAll(testHosts.ToArray().Select(EndTestHost));
        async Task EndTestHost(DebugTab tab)
        {
            try
            {
                await next.Debug.StopAsync(tab);
            }
            finally
            {
                testHosts.Remove(tab);
            }
        }
        // The results a run told, kept in the folder's state for its next opening.
        tests.ResultsToKeep += (_, runs) =>
        {
            if (next.State is { } state)
            {
                state.UnitTestResults.Set(state.UnitTestResults.Value.With(runs));
            }
        };
        // The tests a runner found by convention, kept there with their builds, so its next opening lists them at once.
        tests.FoundToKeep += (_, found) => next.State?.RunnerFound.Set(new Testing.RunnerFoundState { Assemblies = new(found, StringComparer.Ordinal) });
        // A test run's end, a label in Local History: passed, failed, or broken off (its test host ended mid-run).
        tests.Ran += (_, ended) =>
        {
            if (session == next && !next.IsEnded)
            {
                string label = ended.Aborted ? "Tests Broken Off" : ended.Outcomes.Any(o => o.State == Testing.TestState.Failed) ? "Tests Failed" : "Tests Passed";
                next.LocalHistory?.Label(label, system: true);
                Bottom.Tests.ShowOutcome(tests.RunMethods, tests.RanAlone);
            }
        };
    }

    /// <summary>The Unit Tests window's sessions, grouping and outcomes as the folder kept them, or the defaults.</summary>
    private void RestoreUnitTests(Testing.UnitTestsState kept)
    {
        session.Tests.Tree.Restore(kept.Sessions.Select(s => new Testing.TestSession(s.Name, s.Tests, s.Left)), kept.Session);
        session.Tests.Tree.Group(kept.Grouping);
        session.Tests.Tree.ShowOutcomes(kept.Outcomes);
    }

    /// <summary>The Unit Tests window follows the folder's projects: their tests are found from code once the folder's
    /// projects are known, which for a folder without a solution is once the walk for them has landed.</summary>
    private void FindTests()
    {
        Task read = WorkspaceRead;
        session.Tests.Open(Folder, projectsRead: read.IsCompleted);
        // A walk's landing asks too, before it ends, and one look once it has ended answers both.
        if (!read.IsCompleted && !ReferenceEquals(read, testsAwaitRead))
        {
            testsAwaitRead = read;
            IdeErrors.Observe(FindTestsOnceRead(read, session));
        }
    }

    /// <summary>The read of the folder's projects a look for tests waits for.</summary>
    private Task? testsAwaitRead;

    private async Task FindTestsOnceRead(Task read, ProjectSession opening)
    {
        // Held from the walk's end to the look it starts, so a screenshot or a test never finds the window between them.
        using IDisposable held = BackgroundWork.Scope();
        await read;
        if (session == opening && !opening.IsEnded)
        {
            session.Tests.Open(Folder);
        }
    }

    /// <summary>A run of tests shown in the Unit Tests window; what stopped it, if anything, in the status bar.</summary>
    private void RunTests(Func<Task<Words?>> run, bool covering = false)
    {
        if (Folder is null)
        {
            return;
        }
        ShowToolWindow(ToolWindowIds.Tests);
        ProjectSession running = session;
        IdeErrors.Observe(Go());

        async Task Go()
        {
            Words? problem;
            try
            {
                problem = await run();
            }
            catch (Exception error)
            {
                // Nobody awaits the run: a failure no runner foresaw is an IDE error, said now rather than at a collection.
                IdeErrors.Report(error);
                problem = Testing.TestingWords.CouldNotRun(RefusedException.Of(error));
            }
            if (session != running || running.IsEnded)
            {
                return;
            }
            if (problem is not null)
            {
                Say(problem, StatusPlace.Window(Dock, ToolWindowIds.Tests));
                Bottom.Tests.Tell(problem);
                return;
            }
            AskContinuousTesting();
            ShowMeasured(covering && problem is null, running);
        }
    }

    /// <summary>Runs tests in a way, given it and how a controller's runs take it (debugged, covered): until one fails, the failed
    /// one's output is shown; with coverage, what was measured.</summary>
    private void RunTests(Testing.TestWay way, Func<Testing.TestController, string, Task<Words?>> run)
    {
        if (Folder is not { } workspace)
        {
            return;
        }
        ProjectSession running = session;
        RunTests(async () =>
        {
            Words? problem = await run(running.Tests, workspace);
            if (way == Testing.TestWay.UntilFailure && session == running && !running.IsEnded && running.Tests.FirstFailed(running.Tests.RunMethods) is { } failed)
            {
                Bottom.Tests.Choose(failed);
            }
            return problem;
        }, covering: way == Testing.TestWay.Cover);
    }

    /// <summary>The menu on a test's run icon: every way to run that test, or all of its class's; on an outline's example row,
    /// that row alone.</summary>
    private void ShowTestMenu(CodeEditor editor, OpenDocument document, int line)
    {
        if (testGutter.RowAt(document, line) is ({ } outline, { } row))
        {
            IReadOnlyList<Passenger.Workspace.Gherkin.ExampleRow> rows = testGutter.RowsOf(document);
            Show($"{outline.Method} [{row.Shown}]", way => RunRowAt(outline, row, rows, document.Path, way));
        }
        else if (testGutter.At(document, line) is { } chosen)
        {
            Show(chosen.Method ?? TypeNames.Short(chosen.Type), way => RunTestsAt(chosen, document.Path, way));
        }

        void Show(string name, Action<Testing.TestWay> run)
        {
            MenuFlyout menu = new() { Placement = Avalonia.Controls.PlacementMode.Pointer };
            foreach (MenuItem item in Testing.TestActs.Items(name, run, NeedsTestBuild(actions!.Context())))
            {
                menu.Items.Add(item);
            }
            TestMarkMenu = menu;
            menu.ShowAt(editor, showAtPointer: true);
        }
    }

    /// <summary>The ways to run the test a line of a file holds, as the code's own menu offers them: an example row alone, a
    /// method, or its class's; none where it holds no test.</summary>
    private IEnumerable<Control> TestItemsAt(OpenDocument document, int line)
    {
        if (testGutter.RowAt(document, line) is ({ } outline, { } row))
        {
            IReadOnlyList<Passenger.Workspace.Gherkin.ExampleRow> rows = testGutter.RowsOf(document);
            return Testing.TestActs.Items($"{outline.Method} [{row.Shown}]", way => RunRowAt(outline, row, rows, document.Path, way), NeedsTestBuild(actions!.Context()));
        }
        return TestAt(document, line) is not { } test ? []
            : Testing.TestActs.Items(test.Method ?? TypeNames.Short(test.Type), way => RunTestsAt(test, document.Path, way), NeedsTestBuild(actions!.Context()));
    }

    /// <summary>A test's run icon's menu last opened.</summary>
    public MenuFlyout? TestMarkMenu { get; private set; }

    /// <summary>Run (or Debug) Unit Tests in context: the Unit Tests window's chosen rows when it has the keys, the
    /// projects chosen in the Explorer (a solution folder's, those under it) when it has them, else the test method or
    /// class at the editor's caret, an outline's example row alone where the caret is on it, as its mark's menu runs it.</summary>
    private void RunTestsInContext(ActionContext context, Testing.TestWay way)
    {
        if (ChosenProjects(context) is { } projects)
        {
            RunProjectTests(projects, Explorer.Selected is { } named ? Words.Verbatim(named is { Kind: Passenger.App.Explorer.NodeKind.Project, Path: { } of } ? session.ProjectShown(of) : named.Name) : Testing.TestingWords.ProjectsChosen, way);
            return;
        }
        if (ChosenTests(context) is { } chosen)
        {
            RunTests(way, (tests, workspace) => way == Testing.TestWay.UntilFailure ? tests.RunUntilFailureAsync(workspace, chosen)
                : tests.RunAsync(workspace, chosen, debug: way == Testing.TestWay.Debug, cover: way == Testing.TestWay.Cover));
            return;
        }
        if (context.File is { } feature && testGutter.RowAt(feature, context.Caret.Line) is ({ } outline, { } row))
        {
            RunRowAt(outline, row, testGutter.RowsOf(feature), feature.Path, way);
            return;
        }
        if (TestAtCaret(context) is { } test && context.File is { } file)
        {
            RunTestsAt(test, file.Path, way);
        }
    }

    /// <summary>Runs, in a way, a test method, or every test of a type, of the projects the file is in, as the tree has
    /// them once the run's build has ended and its tests are found: a test only a runner finds (an attribute of the
    /// project's own) runs with them, and a base type's tests as every derived type's, which the runner says are on its
    /// lines of the file.</summary>
    private void RunTestsAt(Testing.DeclaredPlace place, string path, Testing.TestWay way)
    {
        (string type, string? method) = (place.Type, place.Method);
        ProjectSession running = session;
        IReadOnlySet<string>? projects = null;
        // A runner's lines, and a feature's code-behind's, are its compiler's: taken to the editor's, as its marks are.
        Passenger.Lsp.ServerLines? compiled = CSharp.ServerPlaces.Compiled(path, CSharp.ServerPlaces.TextOf(Editors, path));
        // A method at the caret names its tests, a type's are its group.
        Func<Testing.TestNode, bool>? named = method is null ? null : _ => true;
        RunMatching(way, Matches, None, named);

        bool Matches(Testing.TestNode test) =>
            (test.FullName is { } name && Testing.TestsAtCaret.Matches(name, type, method)
                && Testing.TestFinder.IsOf(test, projects ??= running.Tests.Finder.ProjectsOf(path)))
            || test.Places.Any(at => PathNames.Same(at.Path, path) && place.Holds(at.EditorLine(compiled)));

        Words None(Words? unfound) => Refusals.NoTestOf(method ?? type, unfound);
    }

    /// <summary>Runs, in a way, the tests a match takes once the run's build has ended and its tests are found.</summary>
    private void RunMatching(Testing.TestWay way, Func<Testing.TestNode, bool> match, Func<Words?, Words> none, Func<Testing.TestNode, bool>? named = null) =>
        RunTests(way, (tests, workspace) => way == Testing.TestWay.UntilFailure ? tests.RunUntilFailureAsync(workspace, match, none, named)
            : tests.RunMatchingAsync(workspace, match, none, debug: way == Testing.TestWay.Debug, cover: way == Testing.TestWay.Cover, named));

    /// <summary>Runs, in a way, one example row of an outline: the row of the outline's test, as the tree has it once the
    /// run's build has ended and its tests are found, whose arguments are the row's.</summary>
    private void RunRowAt(Testing.DeclaredPlace outline, Passenger.Workspace.Gherkin.ExampleRow row, IReadOnlyList<Passenger.Workspace.Gherkin.ExampleRow> rows,
        string path, Testing.TestWay way)
    {
        Passenger.Lsp.ServerLines? compiled = CSharp.ServerPlaces.Compiled(path, CSharp.ServerPlaces.TextOf(Editors, path));
        RunTests(way, (tests, workspace) => way == Testing.TestWay.UntilFailure ? tests.RunPickedUntilFailureAsync(workspace, Row, None)
            : tests.RunPickedAsync(workspace, Row, None, named: true, debug: way == Testing.TestWay.Debug, cover: way == Testing.TestWay.Cover));

        List<Testing.TestNode> Row(IReadOnlyList<Testing.TestNode> methods) => [.. methods
            .Where(test => test.Places.Any(at => PathNames.Same(at.Path, path) && outline.Holds(at.EditorLine(compiled))))
            .SelectMany(test => test.Children.Where(c => c.Item is not null && Testing.TestGutter.Ran(c, row, rows)))];

        Words None(Words? unfound) => Refusals.NoTestOf($"{outline.Method} [{row.Shown}]", unfound);
    }

    /// <summary>A test host a runner would start, started under the debugger as a plan of its own (the runner built it, and
    /// its environment has the test project's launch profile's), on the framework the runner names, which Hot Reload's update
    /// handlers' hook asks; its process for the runner to talk to.</summary>
    private async Task<int> LaunchTestHost(ProjectSession running, Testing.TestHostStart start, HashSet<DebugTab> testHosts)
    {
        CheckTestSession(running);
        CancellationToken cancel = running.Tests.RunCancellation;
        LaunchPlan plan = new()
        {
            Name = "Tests",
            Program = start.FileName,
            Arguments = start.Arguments,
            WorkingDirectory = start.WorkingDirectory ?? running.Folder ?? Environment.CurrentDirectory,
            Environment = new Dictionary<string, string>(start.Environment),
            RunsOn = start.Framework,
            Tests = true,
        };
        ShowToolWindow(ToolWindowIds.Debug);
        Debugging.DebugLaunch launched = await running.Debug.StartAdditionalAsync(plan, cancel, tab => testHosts.Add(tab), work.Of(AppActions.RunTests));
        try
        {
            CheckTestSession(running);
            cancel.ThrowIfCancellationRequested();
            return launched.ProcessId;
        }
        catch
        {
            await running.Debug.StopAsync(launched.Tab);
            throw;
        }
    }

    /// <summary>A test host a runner started itself, attached to: true once the debugger has hold of it; a 32-bit one once
    /// the debugger's 32-bit host is had, the run's work saying each stage of its download, refused saying why where it could
    /// not be.</summary>
    private async Task<bool> AttachTestHost(ProjectSession running, int processId, Testing.TestHostReload? reload, RecorderRegion? recorder, HashSet<DebugTab> testHosts)
    {
        CheckTestSession(running);
        CancellationToken cancel = running.Tests.RunCancellation;
        Words? unattached;
        try
        {
            (_, unattached) = await running.Debug.HostAsync(DotnetProcesses.ProcessorOf(processId), work.Of(AppActions.RunTests), cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            reload?.Hook.Dispose();
            recorder?.Dispose();
            return false;
        }
        if (unattached is not null)
        {
            reload?.Hook.Dispose();
            recorder?.Dispose();
            Refuse(Refusals.Unattached(Testing.TestingWords.TestsProgram, unattached));
            return false;
        }
        CheckTestSession(running);
        ShowToolWindow(ToolWindowIds.Debug);
        Debugging.DebugLaunch? attached = null;
        try
        {
            attached = await running.Debug.AttachAdditionalAsync(processId, "Tests", cancel, tab => testHosts.Add(tab), reload?.Hook, recorder);
            CheckTestSession(running);
            cancel.ThrowIfCancellationRequested();
            return attached.ProcessId == processId;
        }
        catch (Exception error) when (error is TimeoutException or InvalidOperationException)
        {
            if (attached is not null)
            {
                await running.Debug.StopAsync(attached.Tab);
            }
            return false;
        }
    }

    /// <summary>A device test project's app started under the debugger as Debug starts an app on its device, in a Debug tab
    /// ended with the test run; done once its session is open, with the session's end.</summary>
    private Task<Task> DebugTestsOnDevice(ProjectSession running, LaunchPlan plan, HashSet<DebugTab> testHosts, Action<string>? heard)
    {
        CheckTestSession(running);
        ShowToolWindow(ToolWindowIds.Debug);
        return buildRun.DebugTestsOnDeviceAsync(plan, tab => testHosts.Add(tab), heard, running.Tests.RunCancellation);
    }

    /// <summary>A Godot run of a project's tests (GUT's, GoDotTest's) started under the debugger as Debug starts its game,
    /// Passenger listening for it as its remote debugger, the breakpoints in its scripts set from its start: a game of
    /// GDScript alone under the GDScript debugger, which launches it; a C# game (<paramref name="csharp"/>) under .NET's,
    /// its GDScript debugged beside it. In Debug tabs ended with the test run; done once its session is open, with the run's
    /// end.</summary>
    private async Task<Task> DebugTestGame(ProjectSession running, Testing.TestHostStart start, string folder, int leading, bool csharp, HashSet<DebugTab> testHosts,
        Action<string>? heard)
    {
        CheckTestSession(running);
        string? game = Passenger.Workspace.GodotProject.Read(folder)?.Name;
        LaunchPlan plan = new()
        {
            Name = csharp && game is not null ? $"{game} Tests" : "GUT",
            Program = start.FileName,
            Arguments = start.Arguments,
            Leading = leading,
            WorkingDirectory = folder,
            Environment = new Dictionary<string, string>(start.Environment),
            Godot = folder,
            GodotUnseen = Unseen,
            ScriptsAlone = !csharp,
            GameName = game,
        };
        ShowToolWindow(ToolWindowIds.Debug);
        (LaunchPlan listened, Godot.GodotGame? listening) = running.Listened(plan, running.Debug.ScriptStart(folder));
        if (listening is null)
        {
            throw new UnreachableException("The tests' run is not a Godot game the debugger can listen for");
        }
        Debugging.DebugSession? debugged;
        if (csharp)
        {
            Debugging.DebugLaunch launched;
            try
            {
                launched = await running.Debug.StartAdditionalAsync(listened, running.Tests.RunCancellation, tab => testHosts.Add(tab));
            }
            catch
            {
                listening.LetScriptsGo();
                listening.Dispose();
                throw;
            }
            debugged = launched.Tab.Session;
            if (heard is not null && debugged is not null)
            {
                debugged.Heard += Debugging.DebugSession.Lines(heard);
            }
            listening.Debugged = debugged;
            Run.BuildRunController.EndsWithGame(listening);
            if (await running.Debug.DebugScriptsAsync(listening, listened.Name) is null
                && running.Debug.SessionNamed(Debugging.DebugController.ScriptsTab(listened.Name)) is { } scripts && running.Debug.TabOf(scripts) is { } scriptsTab)
            {
                testHosts.Add(scriptsTab);
            }
            else
            {
                listening.LetScriptsGo();
            }
        }
        else
        {
            if (await running.Debug.LaunchScriptsAsync(listened, listening) is { } refused)
            {
                listening.Dispose();
                throw new RefusedException(refused);
            }
            debugged = running.Debug.SessionNamed(listened.Name);
            listening.Debugged = debugged;
            if (debugged is not null && running.Debug.TabOf(debugged) is { } tab)
            {
                testHosts.Add(tab);
            }
        }
        Task ended = SessionEnd(debugged);
        IdeErrors.Observe(DisposedOnceAsync(listening, ended));
        return ended;

        static async Task DisposedOnceAsync(Godot.GodotGame game, Task ended)
        {
            await ended;
            game.Dispose();
        }
    }

    /// <summary>A debug session's end; done at once for none, or one ended.</summary>
    private static Task SessionEnd(Debugging.DebugSession? session)
    {
        if (session is not { State: not Debugging.DebugState.Ended } running)
        {
            return Task.CompletedTask;
        }
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        running.StateChanged += (_, _) =>
        {
            if (running.State == Debugging.DebugState.Ended)
            {
                ended.TrySetResult();
            }
        };
        return ended.Task;
    }

    private void CheckTestSession(ProjectSession running)
    {
        if (session != running || running.IsEnded)
        {
            throw new RefusedException(Refusals.SolutionClosed);
        }
    }
}
