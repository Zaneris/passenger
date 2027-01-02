using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>What the classes that debug from the window share (<see cref="DebuggerBreakpointTests"/>, <see
/// cref="DebuggerStepTests"/> and their like, one a ground, so a run deals them to processes of their own). The tests
/// on Sum as written share it (<see cref="Sum"/>): restored once a class, and the build the last test left, so each
/// one's Debug finds nothing to compile; those that end a program that would run for ever share <see cref="Sleeper"/>
/// likewise; a test that changes the program takes a folder of its own (<see cref="Fresh"/>). A window starts no C#
/// language server unless the test's edits go into the program debugged (Hot Reload works them out in the server), the
/// debugger and the file's own parse answering the rest.</summary>
public abstract class DebuggerRig : IAsyncLifetime
{
    /// <summary>What of macOS's own each of them is about, for its mark.</summary>
    internal const string OnMacOS = "debugs programs through macOS's own debugging interfaces, their processes and signals its own";

    private readonly Sum sum;
    private readonly Sleeper sleeper;
    private readonly Scratch scratch;
    private readonly Cases cases;

    /// <summary>The test's own folder, once it has taken one.</summary>
    private string? fresh;

    private string? scratchFolder;

    private protected DebuggerRig(Fixtures shared, RestoredFolders restored)
    {
        Shared = shared;
        Restored = restored;
        sum = shared.Sum;
        sleeper = shared.Sleeper;
        scratch = shared.Scratch;
        cases = shared.Cases;
    }

    /// <summary>The projects the class's tests share, and the folders of a test's own (<see cref="Fresh"/>).</summary>
    private protected Fixtures Shared { get; }

    private protected RestoredFolders Restored { get; }

    /// <summary>The shared projects as written for the test, on whichever thread it runs (a window test's, or one of its own).</summary>
    public async ValueTask InitializeAsync()
    {
        await sum.ResetIfUsedAsync();
        await sleeper.ResetIfUsedAsync();
        await cases.ResetIfUsedAsync();
    }

    public ValueTask DisposeAsync()
    {
        if (fresh is not null)
        {
            TestFolders.Delete(fresh);
        }
        return ValueTask.CompletedTask;
    }

    /// <summary>The folder the test debugs: its own once it has taken one, else the shared scratch or Sum.</summary>
    private protected string Folder => fresh ?? scratchFolder ?? sum.Folder;

    /// <summary>The folder's Program.cs, as the breakpoints name it.</summary>
    private protected string Program => Path.Combine(PathNames.Canonical(Folder), "Program.cs");

    /// <summary>A folder of the test's own, Sum as written and restored, for a test that changes Sum.csproj: taken the
    /// first time it is asked for, and removed as the test ends.</summary>
    private protected string Fresh() => fresh ??= Restored.Take("debug-", made =>
    {
        Sum.WriteTo(made);
        return made;
    });

    /// <summary>Runs a step on a fresh instance of the class sharing its fixtures, closing any open windows after.</summary>
    private protected static Task StepApartAsync<TTest>(string name, Func<TTest> make, Action<TTest> step)
        where TTest : DebuggerRig =>
        Flow.StepApartLivedAsync(name, make, t =>
        {
            step(t);
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });

    /// <summary>Holds the Debugger tab with nothing debugged to saying so once, across its panes, offering Debug: no second
    /// empty state, Timeline, thread drop-down or greyed Evaluate field round it.</summary>
    private protected static void SaysNothingDebuggedOnce(MainWindow window, string when)
    {
        Passenger.App.ToolWindows.DebugView view = window.DebugWindow;
        bool Shown(Control control) => control.GetSelfAndVisualAncestors().TakeWhile(a => a != view).All(a => a.IsVisible);
        EmptyState[] Said() => [.. view.GetVisualDescendants().OfType<EmptyState>().Where(Shown)];
        string[] Round() => [.. view.GetVisualDescendants().OfType<Control>().Where(c => c is ComboBox or TextBox && Shown(c)).Select(c => c.GetType().Name)];
        Ui.WaitFor(() => Said() is [{ } once] && once.Text == Refusals.NothingDebugged.Shown && once.Offered?.StartsWith("Debug", StringComparison.Ordinal) == true
            && Round().Length == 0 && !view.ShowsTimeline,
            () => $"the Debug window {when} to say once that nothing is debugged, offering Debug, where it says {string.Join(" and ", Said().Select(s => $"\"{s.Text}\" offering {s.Offered ?? "nothing"}"))}"
                + $" with {(Round() is { Length: > 0 } round ? string.Join(", ", round) : "nothing")} round it{(view.ShowsTimeline ? " and its Timeline beside" : "")}");
    }

    private protected static void RightClick(MainWindow window, Point at)
    {
        window.MouseDown(at, MouseButton.Right);
        window.MouseUp(at, MouseButton.Right);
        Ui.Settle();
    }

    /// <summary>The window a person uses, keeping its folders' state in a store of its own, over Sum, on the server the last
    /// window on it left.</summary>
    private protected MainWindow Keeping(string settings)
    {
        sum.MarkUsed();
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(sum.Folder);
        Ui.Settle();
        window.OpenFile(Program);
        Ui.Settle();
        return window;
    }

    private protected static BreakpointsWindow OpenBreakpoints(MainWindow window)
    {
        Ui.Run(window, AppActions.ViewBreakpoints);
        return Assert.IsType<BreakpointsWindow>(window.Popup);
    }

    /// <summary>Adds an exception breakpoint as a person does: + in the Breakpoints window, part of the type's name typed, and
    /// Enter on the type it offers first, which is then the one chosen.</summary>
    private protected static ExceptionBreakpoint AddException(MainWindow window, BreakpointsWindow breakpoints, string typed, string type)
    {
        Ui.Click(breakpoints.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Add Breakpoint"));
        Ui.Choose(breakpoints.AddMenu, BreakpointsWindow.AddExceptions.English);
        window.KeyTextInput(typed);
        Ui.WaitFor(() => breakpoints.Offered.FirstOrDefault() == type, $"{type} offered first for \"{typed}\", not [{string.Join(", ", breakpoints.Offered.Take(5))}]");
        Ui.Press(window, "Enter");
        ExceptionBreakpoint added = Assert.IsType<ExceptionBreakpoint>(breakpoints.Chosen);
        Assert.Equal(type, added.Type);
        return added;
    }

    /// <summary>A breakpoint's row in the Breakpoints window, by how it is named there.</summary>
    private protected static ListBoxItem Row(BreakpointsWindow breakpoints, string location) =>
        breakpoints.GetVisualDescendants().OfType<ListBoxItem>().First(i => (i.Tag as Breakpoint)?.Location == location);

    private protected static Button Button(Control within, string content) =>
        within.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string) == content && b.IsEffectivelyVisible);

    /// <summary>Waits for a top-level row of Variables to show a value; a failure says what the rows showed instead.</summary>
    private protected static void Shows(Passenger.App.ToolWindows.DebugModel view, string name, string value, string what)
    {
        try
        {
            Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Depth == 0 && r.Name == name && r.Value == value), what, TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException)
        {
            string shown = string.Join("; ", view.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value}"));
            throw new TimeoutException($"{name} never showed {value}: the rows were {(shown.Length == 0 ? "none" : shown)}");
        }
    }

    /// <summary>Waits for a watch to show a value; a failure says what the watches showed instead.</summary>
    private protected static void Watched(Passenger.App.ToolWindows.DebugModel view, string expression, string value, string what)
    {
        try
        {
            Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == expression && r.Value == value), what, TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException)
        {
            string shown = string.Join("; ", view.Tree.Rows.Where(r => r.Role == VariableRole.Watch).Select(r => $"{r.Name} = {r.Value}"));
            throw new TimeoutException($"{expression} never showed {value} as a watch: the watches were {(shown.Length == 0 ? "none" : shown)}");
        }
    }

    /// <summary>Whether the stop is at an InvalidOperationException of this message that the program's own top-level code
    /// catches, as its line says, naming them as top-level statements in the person's language too, never by the compiler's
    /// &lt;Main&gt;$.</summary>
    private protected static bool Caught(MainWindow window, string message) =>
        window.EditorArea.CodeEditor.LineAnnotations.FirstOrDefault(a => a.Look == LineAnnotationLook.ErrorOnGround) is { Text: { } said }
        && said.English == "InvalidOperationException (thrown, caught in Program (top-level statements))"
        && said.In(UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!) is { } pseudo
        && pseudo.Contains("Program", StringComparison.Ordinal) && !pseudo.Contains("top-level statements", StringComparison.Ordinal)
        && window.Debugger.Stop?.Exception == $"InvalidOperationException: {message}";

    /// <summary>The exception the stop shown names, and the line it shows it at.</summary>
    private protected static (int Line, string Text)? Thrown(CodeEditor editor) =>
        editor.LineAnnotations.FirstOrDefault(a => a.Look == LineAnnotationLook.ErrorOnGround) is { Text: not null } thrown ? (thrown.Line, thrown.Text.English) : null;

    /// <summary>The row reached by opening the frame's value named first, then each row named after it under the one before.</summary>
    private protected static VariableNode Opened(MainWindow window, params string[] path)
    {
        VariableNode row = Row(window, path[0]) ?? throw new InvalidOperationException($"The frame lists no {path[0]}");
        foreach (string name in path.Skip(1))
        {
            Task opened = window.BottomPanel.Debug.Tree.Expand(row);
            Ui.WaitFor(() => opened.IsCompleted, $"{row.Name}'s rows");
            row = row.Children?.FirstOrDefault(c => c.Name == name)
                ?? throw new InvalidOperationException($"{row.Name} lists {string.Join(", ", (row.Children ?? []).Select(c => c.Name))}, without {name}");
        }
        return row;
    }

    /// <summary>The middle of a line's number in the gutter, in the window's coordinates.</summary>
    private protected static Point Gutter(MainWindow window, CodeEditor editor, int line)
    {
        Point bottom = editor.GutterPoint(line);
        return editor.TranslatePoint(new Point(bottom.X / 2, bottom.Y - 8), window)!.Value;
    }

    /// <summary>A top-level row of the Variables view, by name.</summary>
    internal static string? Value(MainWindow window, string name) => Row(window, name)?.Value;

    private protected static VariableNode? Row(MainWindow window, string name) =>
        window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Depth == 0 && r.Name == name);

    /// <summary>The words a list's row for an item draws, each of its texts in turn.</summary>
    private protected static string Drawn(ListBox list, object item) => string.Join(" ", Ui.Row(list, item).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

    /// <summary>A window on the folder with its Program.cs open: on Sum, the server the last window on it left, never saving
    /// what the test types, so the build stays the one the files were built into; on the test's own folder, with no C#
    /// language server unless the test applies its edits to the program (<paramref name="hotReload"/>), which the server
    /// works out, or goes on through code (<paramref name="languageServer"/>), since the debugger and the file's own parse
    /// answer the rest.</summary>
    private protected MainWindow Open(bool hotReload = false, bool languageServer = false)
    {
        if (fresh is null && scratchFolder is null)
        {
            sum.MarkUsed();
            return sum.Open(Program, languageServer: hotReload || languageServer);
        }
        MainWindow window = Ui.OpenFolder(Folder, languageServer: hotReload || languageServer);
        window.OpenFile(Program);
        Ui.Settle();
        return window;
    }

    /// <summary>A window on the shared multi-case project, never saving edits so UpToDate skips rebuilding across cases.</summary>
    private protected MainWindow OpenCases()
    {
        cases.MarkUsed();
        return Ui.OpenFolder(cases.Folder, languageServer: false, autosaves: false);
    }

    /// <summary>Selects a case of <see cref="Cases"/> as the window's "Sum" configuration and opens its source file.</summary>
    private protected string SelectCase(MainWindow window, string name, string fileName, string extraArgs = "", bool callsAlone = false) =>
        SelectCase(cases, window, name, fileName, extraArgs, callsAlone);

    /// <summary>Selects a case of <paramref name="project"/> as the window's "Sum" configuration and opens its source file, where
    /// <paramref name="callsAlone"/> its calls alone recorded (<see cref="CallsAlone"/>).</summary>
    internal static string SelectCase(Cases project, MainWindow window, string name, string fileName, string extraArgs = "", bool callsAlone = false)
    {
        string file = project.FilePath(fileName);
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration
        {
            Name = "Sum",
            Project = project.ProjectPath,
            Arguments = extraArgs.Length == 0 ? name : $"{name} {extraArgs}",
            Environment = callsAlone ? new Dictionary<string, string> { [RecorderLayout.ReadsVariable] = RecorderLayout.ReadsNone } : [],
        }], "Sum");
        window.OpenFile(file);
        Ui.Settle();
        return file;
    }

    /// <summary>Zero-based index of the first line in <paramref name="file"/> containing <paramref name="marker"/>.</summary>
    internal static int LineIn(string file, string marker)
    {
        int line = Array.FindIndex(File.ReadAllLines(file), text => text.Contains(marker, StringComparison.Ordinal));
        Assert.True(line >= 0, $"No line in {Path.GetFileName(file)} holds \"{marker}\"");
        return line;
    }

    /// <summary>Zero-based column of <paramref name="marker"/> on zero-based <paramref name="line"/> of <paramref name="file"/>.</summary>
    internal static int ColumnIn(string file, int line, string marker)
    {
        int column = File.ReadAllLines(file)[line].IndexOf(marker, StringComparison.Ordinal);
        Assert.True(column >= 0, $"Line {line + 1} of {Path.GetFileName(file)} does not hold \"{marker}\"");
        return column;
    }

    /// <summary>Removes each named watch row currently shown in the Debug window's variables list.</summary>
    private protected static void RemoveWatches(MainWindow window, params string[] names)
    {
        foreach (string name in names)
        {
            if (window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Role == VariableRole.Watch && r.Name == name) is { } row)
            {
                window.DebugWindow.VariablesList.SelectedItem = row;
                Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Remove Watch");
                Ui.WaitFor(() => !window.BottomPanel.Debug.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == name), $"the watch {name} removed");
            }
        }
    }

    /// <summary>Leaves a shared window with no session, popup, watch, breakpoint, snapshot, or unsaved edit.</summary>
    private protected static void ResetWindow(MainWindow window)
    {
        RemoveWatches(window, [.. window.BottomPanel.Debug.Tree.Rows.Where(r => r.Role == VariableRole.Watch).Select(r => r.Name).Distinct(StringComparer.Ordinal)]);
        if (window.Debugger.IsDebugging)
        {
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        if (window.IsPopupOpen || window.ExceptionCardShown is not null)
        {
            Ui.Press(window, "Escape");
        }
        window.Debugger.Breakpoints.Clear();
        window.BottomPanel.Debug.Snapshots.Clear();
        window.BottomPanel.Debug.ShowSnapshot(null);
        foreach (Passenger.App.Workspace.OpenDocument document in window.EditorArea.Documents.ToList())
        {
            if (document.IsModified)
            {
                document.Reload(overUnsaved: true);
            }
        }
        window.BottomPanel.Debug.ShowTab(console: false);
        window.EditorArea.CodeEditor.Focus();
        Ui.Settle();
    }

    /// <summary>Debug, as Alt+F5 starts it, its build and the debugger's start landed: one that was refused fails here with
    /// the status bar's words, not in a wait for a program that never ran.</summary>
    internal static void StartDebugging(MainWindow window)
    {
        Ui.Run(window, AppActions.Debug);
        Assert.True(window.Debugger.Session is not null, $"Debug did not start the program: {Ui.Said(window)}");
    }

    /// <summary>Waits as <see cref="Ui.WaitFor"/> does for what a program being debugged does; one that never comes says
    /// how the debugging stood.</summary>
    internal static void WaitDebugging(MainWindow window, Func<bool> condition, string what, TimeSpan? limit = null)
    {
        try
        {
            Ui.WaitFor(condition, what, limit);
        }
        catch (TimeoutException waited)
        {
            throw new TimeoutException($"{waited.Message}. {Debugged(window)}", waited);
        }
    }

    /// <summary>The id a program being debugged wrote to a file as it began, saying how the debugging stood when none came.</summary>
    private protected static int Running(MainWindow window, string file)
    {
        try
        {
            return Processes.WrittenId(file, "the program to run under the debugger");
        }
        catch (TimeoutException waited)
        {
            throw new TimeoutException($"{waited.Message}. {Debugged(window)}", waited);
        }
    }

    /// <summary>The debugging as the window shows it: the session's state, the status bar and the end of the Debug console.</summary>
    private protected static string Debugged(MainWindow window)
    {
        string console = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
        Passenger.App.ToolWindows.DebugModel debug = window.BottomPanel.Debug;
        return $"The session is {window.Debugger.Session?.State.ToString() ?? "not started"}, its debugger {(window.Debugger.Session is { } session && DotnetProcesses.Runs(session.AdapterProcessId) ? "running" : "gone")}, "
            + $"the Debug window {(window.DockHost.IsShown(ToolWindowIds.Debug) ? "shown" : "hidden")} on its {(debug.IsConsoleShown ? "Console" : debug.IsMemoryShown ? "Memory" : "Debugger")} page, "
            + $"its rows {string.Join(", ", debug.Tree.Rows.Take(12).Select(r => $"{r.Name} = {r.Value}"))}, the status bar says \"{window.Status}\" "
            + $"and the console ends \"{console[Math.Max(0, console.Length - 400)..]}\"";
    }

    /// <summary>A file written into the shared scratch folder, or a fresh folder when changing Sum.csproj.</summary>
    private protected string Write(string relative, string text)
    {
        if (fresh is null && relative.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return TestFolders.Write(PathNames.Canonical(Fresh()), relative, text);
        }
        return TestFolders.Write(PathNames.Canonical(fresh ?? (scratchFolder ??= scratch.Take())), relative, text);
    }

    /// <summary>What a program's launch profile says so that its calls alone are recorded, as those of a .NET before 9 are: each step
    /// back goes to the call before.</summary>
    internal static string CallsAlone { get; } = $$"""
        { "profiles": { "Calls": { "commandName": "Project", "environmentVariables": { "{{RecorderLayout.ReadsVariable}}": "{{RecorderLayout.ReadsNone}}" } } } }
        """;

    /// <summary>A window on <see cref="Sleeper"/> with its Program.cs open, which never saves what the test types, a
    /// configuration of its own (named apart from the project's generated one) giving the program the file to write its id
    /// to; with a C# language server of its own that ends with the window (<paramref name="languageServer"/>), or none.</summary>
    private protected MainWindow OpenSleeper(string started, bool languageServer)
    {
        sleeper.MarkUsed();
        string project = PathNames.Canonical(sleeper.Folder);
        MainWindow window = Ui.OpenFolder(sleeper.Folder, autosaves: false, languageServer: languageServer);
        window.OpenFile(Path.Combine(project, "Program.cs"));
        Ui.Settle();
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration { Name = "Sleeper writing its id", Project = Path.Combine(project, "Sleeper.csproj"), Arguments = $"\"{started}\"" }], "Sleeper writing its id");
        return window;
    }

    /// <summary>A program that writes its id to the file its argument names, says so on its second line, where a breakpoint
    /// stops it, and sleeps for ever: the tests that end such a program share it, built once.</summary>
    public sealed class Sleeper : SharedProject
    {
        private bool used;

        public Sleeper()
            : base("debug-sleeper-")
        {
            File.WriteAllText(PathOf("Sleeper.csproj"),
                TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
            File.WriteAllText(PathOf("Program.cs"), "File.WriteAllText(args[0], Environment.ProcessId.ToString());\nConsole.WriteLine(\"stopped here\");\nThread.Sleep(Timeout.Infinite);\n");
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public void MarkUsed() => used = true;

        public async Task ResetIfUsedAsync()
        {
            if (!used)
            {
                return;
            }
            used = false;
            await ResetAsync();
        }
    }

    /// <summary>Sum as written, a loop adding one to three and the total printed, which the tests that leave it so share.</summary>
    public sealed class Sum : SharedProject
    {
        private bool used;

        public Sum()
            : base("debug-")
        {
            WriteTo(Folder);
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public void MarkUsed() => used = true;

        public async Task ResetIfUsedAsync()
        {
            if (!used)
            {
                return;
            }
            used = false;
            await ResetAsync();
        }

        public static void WriteTo(string folder)
        {
            File.WriteAllText(Path.Combine(folder, "Sum.csproj"),
                TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
            WriteProgramTo(folder);
        }

        public static void WriteProgramTo(string folder) =>
            File.WriteAllText(Path.Combine(folder, "Program.cs"),
                "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    total += i;\n}\nConsole.WriteLine($\"total {total}\");\n");
    }

    /// <summary>One restored Sum project whose build stays warm across tests that rewrite Program.cs or add source files
    /// without changing Sum.csproj.</summary>
    public sealed class Scratch : IAsyncLifetime
    {
        private string? folder;

        public string Folder => folder ?? throw new InvalidOperationException("The scratch Sum fixture was not initialized");

        public async ValueTask InitializeAsync()
        {
            string made = TestFolders.Unowned("debug-scratch-");
            await TestFolders.PrepareAsync(() =>
            {
                Sum.WriteTo(made);
                return Restore.RunAsync(made);
            }, made);
            folder = made;
        }

        public ValueTask DisposeAsync()
        {
            if (folder is not null)
            {
                TestFolders.Delete(folder);
            }
            return ValueTask.CompletedTask;
        }

        /// <summary>Resets the scratch folder back to Sum as written while keeping its restore and runtime outputs intact,
        /// clearing compiled outputs so MSBuild always recompiles the test's sources.</summary>
        public string Take()
        {
            string root = Folder;
            foreach (string file in Directory.EnumerateFiles(root))
            {
                if (!Path.GetFileName(file).Equals("Sum.csproj", StringComparison.Ordinal))
                {
                    DeleteFile(file);
                }
            }
            foreach (string directory in Directory.EnumerateDirectories(root))
            {
                string name = Path.GetFileName(directory);
                if (!name.Equals("bin", StringComparison.Ordinal) && !name.Equals("obj", StringComparison.Ordinal))
                {
                    TestFolders.Delete(directory);
                }
            }
            string objTfm = Path.Combine(root, "obj", "Debug", TestProjects.Framework);
            string binTfm = Path.Combine(root, "bin", "Debug", TestProjects.Framework);
            foreach (string stale in (string[])[
                Path.Combine(objTfm, "Sum.dll"),
                Path.Combine(objTfm, "Sum.pdb"),
                Path.Combine(objTfm, "ref", "Sum.dll"),
                Path.Combine(objTfm, "refint", "Sum.dll"),
                Path.Combine(objTfm, "Sum.csproj.CoreCompileInputs.cache"),
                Path.Combine(objTfm, "Sum.csproj.FileListAbsolute.txt"),
                Path.Combine(binTfm, "Sum.dll"),
                Path.Combine(binTfm, "Sum.pdb"),
            ])
            {
                DeleteFile(stale);
            }
            Sum.WriteProgramTo(root);
            return root;
        }

        private static void DeleteFile(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }
            bool deleted = Waiting.Until(() =>
            {
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                    return true;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    return false;
                }
            }, TimeSpan.FromSeconds(5));
            if (!deleted && File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>One restored console project holding all non-mutating debugger test cases, dispatched by args[0] so
    /// Passenger's UpToDate check skips rebuilding after the first build.</summary>
    public sealed class Cases : SharedProject
    {
        private bool used;

        public Cases()
            : base("debug-cases-")
        {
            File.WriteAllText(PathOf("Cases.csproj"),
                TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>", "<AllowUnsafeBlocks>true</AllowUnsafeBlocks>"));
            File.WriteAllText(PathOf("Program.cs"), """
                switch (args[0])
                {
                    case "auditor": CaseAuditor.Runner.Run(); break;
                    case "silent": CaseSilent.Runner.Run(); break;
                    case "branches": CaseBranches.Runner.Run(); break;
                    case "hover": CaseHover.Runner.Run(); break;
                    case "held-start": CaseHeldStart.Runner.Run(); break;
                    case "changed": CaseChanged.Runner.Run(); break;
                    case "renderer-race": Microsoft.AspNetCore.Components.RenderTree.Renderer.Run(); break;
                    case "bad-ex-cond":
                        for (int turn = 1; turn <= 2; turn++)
                        {
                            try
                            {
                                throw new InvalidOperationException($"operation {turn}");
                            }
                            catch (InvalidOperationException)
                            {
                            }
                        }
                        Console.WriteLine("done");
                        break;
                    case "mute":
                        for (int turn = 1; turn <= 2; turn++)
                        {
                            Console.WriteLine($"turn {turn}");
                            try
                            {
                                throw new InvalidOperationException($"turn {turn}");
                            }
                            catch (InvalidOperationException)
                            {
                            }
                            Console.WriteLine($"passed {turn}");
                            Console.ReadLine();
                        }
                        break;
                    case "temporary-bp": CaseTemporaryBp.Runner.Run(); break;
                    case "method-bp": CaseMethodBp.Run(); break;
                    case "snapshot-point": CaseSnapshotPoint.Runner.Run(); break;
                    case "unplaced-catch": CaseUnplacedCatch.Runner.RunAsync().GetAwaiter().GetResult(); break;
                    case "cond-recorded": CaseCondRecorded.Runner.Run(); break;
                    case "long-recording": CaseLongRecording.Runner.Run(); break;
                    case "no-recorder": CaseNoRecorder.Runner.Run(); break;
                    case "smart-if": CaseSmartIf.Runner.Run(); break;
                    case "long-ex-card": CaseLongExceptionCard.Runner.Run(); break;
                    case "scroll-view": CaseScrollView.Runner.Run(); break;
                    case "range-set": CaseRangeSet.Runner.Run(); break;
                    case "hidden-base": CaseHiddenBase.Runner.Run(); break;
                    case "interface-struct": CaseInterfaceStruct.Runner.Run(); break;
                    case "watch-members": CaseWatchMembers.Runner.Run(); break;
                    case "nullable-watch": CaseNullableWatch.Runner.Run(); break;
                    case "pointer-memory": CasePointerMemory.Pointing.Run(); break;
                    case "big-string": CaseBigString.Runner.Run(); break;
                    case "stale-value": CaseStaleValue.Runner.Run(); break;
                    case "marked-object": CaseMarkedObject.Runner.Run(); break;
                    case "locked-watch": CaseLockedWatch.Runner.Run(); break;
                    case "unstoppable-eval": CaseUnstoppableEval.Runner.Run(); break;
                    case "continue-reading": CaseContinueWhileReading.Runner.Run(args[1], args[2]); break;
                    case "hook-thread": CaseHookThread.Runner.Run(); break;
                    case "console-input-pause": CaseConsoleInputPause.Runner.Run(); break;
                    case "coloured-lines": CaseColouredLines.Runner.Run(); break;
                    case "debug-trace-burst": CaseDebugTraceBurst.Runner.Run(); break;
                    case "needs-terminal": CaseNeedsTerminal.Runner.Run(); break;
                    case "child-process": CaseChildProcess.Runner.Run(); break;
                }

                """);
            WriteCase("Silent.cs", """
                namespace CaseSilent;

                public static class Runner
                {
                    public static void Run()
                    {
                        long turns = 0;
                        while (true)
                        {
                            Thread.Sleep(10);
                            turns++;
                        }
                    }
                }

                """);
            WriteCase("Auditor.cs", """
                namespace CaseAuditor;

                public static class Runner
                {
                    public static void Run()
                    {
                        Thread auditor = new(Audit) { Name = "Auditor" };
                        auditor.Start();
                        auditor.Join();

                        static void Audit()
                        {
                            int audited = 1;
                            Console.WriteLine(audited);
                        }
                    }
                }

                """);
            WriteCase("Branches.cs", """
                namespace CaseBranches;

                public static class Runner
                {
                    public static void Run()
                    {
                        int mode = 2;
                        string name = "tea"; Base hidden = new Derived();
                        if (hidden.Status > 0)
                        {
                            name += " shown";
                        }
                        else
                        {
                            name += " hidden";
                        }
                        if (mode > 1)
                        {
                            name = "coffee";
                        }
                        else
                        {
                            name = "water";
                        }
                        switch (mode)
                        {
                            case 1:
                                name += " one";
                                break;
                            case 2:
                                name += " two";
                                break;
                            default:
                                name += " many";
                                break;
                        }
                        float x = 16777216f;
                        if (x + 1f == 16777216f)
                        {
                            name += " rounded";
                        }
                        else
                        {
                            name += " exact";
                        }
                        uint u = uint.MaxValue;
                        if ((double)u > 1e10)
                        {
                            name += " huge";
                        }
                        int doubled = mode * 2;
                        if (Count(mode) > 5)
                        {
                            name += " big";
                        }
                        else
                        {
                            name += " small";
                        }
                        if (Check(mode))
                        {
                            Console.WriteLine("checked");
                        }
                        else
                        {
                            Console.WriteLine("not");
                        }
                        Console.WriteLine($"{name} {doubled} {PricedAsync(mode + 1).GetAwaiter().GetResult()}");

                        static bool Check(int value) => value > 0;
                        static int Count(int value) => value * 3;
                        static async Task<decimal> PricedAsync(int count)
                        {
                            decimal unit = 2.50m;
                            decimal total = unit * count;
                            Level level = count > 2 ? Level.High : Level.Low;
                            int? spare = count;
                            await Task.Yield();
                            return total + spare.Value + (int)level;
                        }
                    }
                }

                class Base
                {
                    public int Status = 1;
                }

                class Derived : Base
                {
                    public new int Status = -1;
                }

                enum Level
                {
                    Low,
                    High,
                }

                """);
            WriteCase("Hover.cs", """
                namespace CaseHover;

                public static class Runner
                {
                    public static void Run()
                    {
                        int total = 0;
                        for (int i = 1; i <= 3; i++)
                        {
                            total += i;
                        }

                        Console.WriteLine($"total {total}");
                    }
                }

                static class Notes
                {
                    // Nothing runs here.
                }

                """);
            WriteCase("HeldStart.cs", """
                namespace CaseHeldStart;

                public static class Runner
                {
                    public static void Run()
                    {
                        Console.ReadLine();
                        Other.Run();
                    }
                }

                """);
            WriteCase("HeldStartOther.cs", """
                namespace CaseHeldStart;

                static class Other
                {
                    public static void Run()
                    {
                        Console.WriteLine("other ran");
                    }
                }

                """);
            WriteCase("RendererRace.cs", """
                namespace Microsoft.AspNetCore.Components.RenderTree;

                [System.Diagnostics.DebuggerNonUserCode]
                public class Renderer
                {
                    public static void Run()
                    {
                        new Renderer().RenderRootComponentsOnHotReload();
                        Console.ReadLine();
                    }

                    private async void RenderRootComponentsOnHotReload()
                    {
                        await Task.Yield();
                        await InvokeAsync(() => GetRequiredComponentState(0));
                    }

                    private static Task InvokeAsync(Action work)
                    {
                        work();
                        return Task.CompletedTask;
                    }

                    private void GetRequiredComponentState(int componentId) =>
                        throw new ArgumentException($"The renderer does not have a component with ID {componentId}.");
                }

                """);
            WriteCase("Changed.cs", """
                namespace CaseChanged;

                public static class Runner
                {
                    public static void Run()
                    {
                        Console.ReadLine();
                        ChangedFollowed.Say(21);
                        ChangedUnseen.Say(21);
                    }
                }

                """);
            WriteCase("ChangedFollowed.cs", """
                namespace CaseChanged;

                static class ChangedFollowed
                {
                    public static void Say(int half)
                    {
                        int whole = half * 2;
                        Console.WriteLine($"followed {whole}");
                    }
                }

                """);
            WriteCase("ChangedUnseen.cs", """
                namespace CaseChanged;

                static class ChangedUnseen
                {
                    public static void Say(int half)
                    {
                        int whole = half * 2;
                        Console.WriteLine($"unseen {whole}");
                    }
                }

                """);
            WriteCase("TemporaryBp.cs", """
                namespace CaseTemporaryBp;

                public static class Runner
                {
                    public static void Run()
                    {
                        int total = 0;
                        for (int i = 1; i <= 4; i++)
                        {
                            total += i;
                            Console.WriteLine($"at {i}");
                            total -= 0;
                        }
                        Console.WriteLine($"total {total}");
                    }
                }

                """);
            WriteCase("MethodBp.cs", """
                static class CaseMethodBp
                {
                    public static void Run()
                    {
                        int total = Sum.Add(1, 2) + Sum.Add(3, 4);
                        Console.WriteLine($"total {total}");
                        Tally tally = new(total);
                        string? note = "kept";
                        tally.Note(note);
                        tally.Note(ref note);
                        Console.WriteLine($"{tally.Count} {note}");
                    }
                }

                static class Sum
                {
                    public static int Add(int a, int b)
                    {
                        return a + b;
                    }
                }

                sealed class Tally
                {
                    public Tally(int start)
                    {
                        Count = start;
                    }

                    public int Count { get; private set; }

                    public void Note(string text)
                    {
                        Count += text.Length;
                    }

                    public void Note(ref string? text)
                    {
                        text += "!";
                        Count++;
                    }
                }

                static class Slowly
                {
                    public static int Value()
                    {
                        Thread.Sleep(400);
                        return 0;
                    }
                }

                """);
            WriteCase("SnapshotPoint.cs", """
                namespace CaseSnapshotPoint
                {
                    public static class Runner
                    {
                        public static void Run()
                        {
                            int total = 0; List<int> seen = []; int[] big = new int[1_000_000];
                            for (int i = 1; i <= 3; i++)
                            {
                                total += i; seen.Add(i); Shop.Turn turn = new($"turn {i}", total);
                                Console.WriteLine($"at {i}");
                            }
                            Console.WriteLine($"total {total}");
                        }
                    }
                }

                namespace Shop
                {
                    record Turn(string Name, int Total);
                }

                """);
            WriteCase("UnplacedCatch.cs", """
                namespace CaseUnplacedCatch;

                public static class Runner
                {
                    public static async Task RunAsync()
                    {
                        int caught = 0;
                        for (int i = 0; i < 3; i++)
                        {
                            try { Fail(i); } catch (InvalidOperationException) { caught++; }
                        }
                        try { await FailLaterAsync(); } catch (InvalidOperationException) { caught++; }
                        Console.WriteLine($"caught {caught}");
                        void Fail(int i) => throw new InvalidOperationException($"no {i}");
                        async Task FailLaterAsync() { await Task.Yield(); Fail(9); }
                    }
                }

                """);
            WriteCase("CondRecorded.cs", """
                namespace CaseCondRecorded;

                public static class Runner
                {
                    public static void Run()
                    {
                        for (int i = 1; i <= 8; i++)
                        {
                            Order order = new(i, i * 2);
                            Cost(order);
                            Price(order);
                        }
                        decimal Price(Order order)
                        {
                            decimal price = order.Quantity * 1.5m;
                            if (order.Quantity > 30 || order.Is(0))
                            {
                                price *= 0.9m;
                            }
                            return price;
                        }
                        decimal Cost(Order order)
                        {
                            decimal price = order.Quantity * 1.5m;
                            if (order.Quantity > 30 || order.Is(0))
                            {
                                price *= 0.9m;
                            }
                            return price;
                        }
                    }
                }

                record Order(int Id, int Quantity)
                {
                    public bool Is(int id) => Id == id;
                    public bool After(int milliseconds) { Thread.Sleep(milliseconds); return true; }
                }

                """);
            WriteCase("LongRecording.cs", """
                namespace CaseLongRecording;

                public static class Runner
                {
                    public static void Run()
                    {
                        int total = 0;
                        for (int i = 0; i < 3; i++) { total += Tick(i); }
                        Console.WriteLine(total);
                        for (int i = 0; i < 6000; i++) { total += Tick(i); } Thread.Sleep(2200); total += Tick(-1);
                        Console.WriteLine(total);
                        int Tick(int i) => i % 7;
                    }
                }

                """);
            WriteCase("NoRecorder.cs", """
                namespace CaseNoRecorder;

                public static class Runner
                {
                    public static void Run()
                    {
                        int sum = Add(2, 3);
                        Console.WriteLine($"sum {sum}");
                        int Add(int a, int b) => a + b;
                    }
                }

                """);
            WriteCase("SmartIf.cs", """
                namespace CaseSmartIf;

                public static class Runner
                {
                    public static void Run()
                    {
                        int nested = 0;
                #if NET8_0_OR_GREATER
                        nested = Outer(Inner());
                #endif
                        Console.WriteLine(nested);

                        static int Inner() => 20;
                        static int Outer(int value)
                        {
                            return value + 1;
                        }
                    }
                }

                """);
            WriteCase("LongExceptionCard.cs", """
                namespace CaseLongExceptionCard;

                public static class Runner
                {
                    public static void Run()
                    {
                        Console.WriteLine("starting");
                        ValidateEveryServiceDescriptorTheContainerWasGivenBeforeItBuildsTheProvider();

                        static void ValidateEveryServiceDescriptorTheContainerWasGivenBeforeItBuildsTheProvider()
                        {
                            string message = string.Join('\n', Enumerable.Range(1, 400).Select(n => $"Error {n} while validating the service descriptor 'ServiceType: Service{n}'"));
                            throw new InvalidOperationException(message);
                        }
                    }
                }

                """);
            WriteCase("LongExceptionCardOther.cs", """
                namespace CaseLongExceptionCard;

                internal static class Other
                {
                }

                """);
            WriteCase("ScrollView.cs", "namespace CaseScrollView; public static class Runner { public static void Run() {"
                + new string('\n', 50) + "int total = 1;\ntotal += 2;\ntotal += 3;\nConsole.WriteLine($\"total {total}\");\n"
                + new string('\n', 200 - 50 - 4) + "Console.WriteLine($\"twice {total * 2}\");\n} }\n");
            WriteCase("RangeSet.cs", """
                namespace CaseRangeSet;

                public static class Runner
                {
                    public static void Run()
                    {
                        int[] numbers = new int[250];
                        int[,] grid = new int[2, 2];
                        int[] huge = new int[10_000_000];
                        Console.WriteLine($"set {numbers[150]} {grid[1, 0]} {huge[1_234_567]}");
                    }
                }

                """);
            WriteCase("HiddenBase.cs", """
                namespace CaseHiddenBase;

                public static class Runner
                {
                    public static void Run()
                    {
                        Derived item = new();
                        Console.WriteLine($"counts {((Base)item).count} {item.count}");
                    }
                }

                class Base
                {
                    public int count = 1;
                }

                class Derived : Base
                {
                    public new int count = 2;
                    private int total = 3;

                    public int Total => total;
                }

                """);
            WriteCase("InterfaceStruct.cs", """
                namespace CaseInterfaceStruct;

                public static class Runner
                {
                    public static void Run()
                    {
                        IShape item = new Square();
                        Console.WriteLine($"side {item.Side}");
                    }
                }

                interface IShape
                {
                    int Side { get; set; }
                }

                struct Square : IShape
                {
                    public int Side { get; set; }
                }

                """);
            WriteCase("WatchMembers.cs", """
                namespace CaseWatchMembers;

                public static class Runner
                {
                    public static void Run()
                    {
                        HashSet<int> set = [7, 9];
                        Dictionary<string, int> ages = new() { ["Ada"] = 36 };
                        List<string> names = ["Ada", "Grace"];
                        Console.WriteLine($"rows {set.Count} {ages.Count} {names.Count}");
                    }
                }

                """);
            WriteCase("NullableWatch.cs", """
                namespace CaseNullableWatch;

                public static class Runner
                {
                    public static void Run()
                    {
                        HashSet<int> set = [7, 9];
                        Spot? place = new Spot(3, 4);
                        Console.WriteLine($"place {set.Count} {place?.X}");
                    }
                }

                record struct Spot(int X, int Y);

                """);
            WriteCase("PointerMemory.cs", """
                namespace CasePointerMemory;

                static class Pointing
                {
                    public static unsafe void Run()
                    {
                        int* pointer = stackalloc int[128];
                        new Span<int>(pointer, 128).Clear();
                        pointer[0] = 42;
                        pointer[1] = 0x44434241;
                        pointer[64] = 0x55667788;
                        byte[]? managed = [0xd1, 0xe2, 0xf3, 0xa4];
                        *pointer = 17;
                        pointer += 64;
                        managed = null;
                        GC.KeepAlive(managed);
                        Console.WriteLine($"pointed {*pointer} {pointer[0]}");
                        Console.ReadLine();
                    }
                }

                """);
            WriteCase("BigString.cs", """
                namespace CaseBigString;

                public static class Runner
                {
                    public static void Run()
                    {
                        string big = new string('x', 4_000_000);
                        int n = big.Length;
                        Console.WriteLine(n);
                    }
                }

                """);
            WriteCase("StaleValue.cs", """
                namespace CaseStaleValue;

                public static class Runner
                {
                    public static void Run()
                    {
                        Inner inner = new();
                        Visited visited = new();
                        Visit(visited);
                        Console.WriteLine(Console.ReadLine());
                    }

                    static void Visit(Visited visited)
                    {
                        Console.WriteLine(visited.VisitedField);
                    }
                }

                sealed class Inner
                {
                    public int InnerField = 1;
                }

                sealed class Visited
                {
                    public string VisitedField = "v";
                }

                """);
            WriteCase("MarkedObject.cs", """
                namespace CaseMarkedObject;

                public static class Runner
                {
                    public static void Run()
                    {
                        List<int> first = [1, 2];
                        List<int> second = [3];
                        Count(first);
                        Count(second);
                        Console.WriteLine(first.Count);
                        static int Count(List<int> items)
                        {
                            return items.Count;
                        }
                    }
                }

                """);
            WriteCase("LockedWatch.cs", """
                namespace CaseLockedWatch;

                public static class Runner
                {
                    public static void Run()
                    {
                        Locked locked = new();
                        Locked.Hold();
                        Console.WriteLine("locked");
                        Console.WriteLine(locked.Value);
                    }
                }

                sealed class Locked
                {
                    private static readonly object Gate = new();
                    public static bool LetGo;

                    public string Value
                    {
                        get
                        {
                            lock (Gate)
                            {
                                return "read under the lock";
                            }
                        }
                    }

                    public static void Hold()
                    {
                        using ManualResetEventSlim held = new();
                        Thread holder = new(() =>
                        {
                            lock (Gate)
                            {
                                held.Set();
                                Thread.Sleep(1000);
                                LetGo = true;
                            }
                        }) { IsBackground = true };
                        holder.Start();
                        held.Wait();
                    }
                }

                """);
            WriteCase("UnstoppableEval.cs", """
                namespace CaseUnstoppableEval;

                public static class Runner
                {
                    public static void Run()
                    {
                        Counted counted = new();
                        int total = 0;
                        for (int i = 1; i <= 3; i++)
                        {
                            total += i;
                        }
                        Console.WriteLine($"total {total} {counted.Count}");
                    }
                }

                static class Waits
                {
                    public static string Input => Console.ReadLine() ?? "none";
                }

                sealed class Counted
                {
                    public int Count => 1;
                }

                """);
            WriteCase("ContinueWhileReading.cs", """
                namespace CaseContinueWhileReading;

                public static class Runner
                {
                    public static void Run(string ticks, string spins)
                    {
                        Slow.SpinsPath = spins;
                        Slow slow = new();
                        new Thread(() =>
                        {
                            for (long n = 1; ; n++)
                            {
                                try
                                {
                                    File.WriteAllText(ticks, n.ToString());
                                }
                                catch (IOException)
                                {
                                }
                                Interlocked.Exchange(ref Slow.Ticks, n); Thread.Sleep(5);
                            }
                        }) { IsBackground = true }.Start();
                        while (Interlocked.Read(ref Slow.Ticks) < 2)
                        {
                            Thread.Sleep(1);
                        }
                        int total = 0;
                        for (int i = 1; i <= 3; i++)
                        {
                            total += i;
                        }
                        Console.WriteLine($"total {total}");
                    }
                }

                sealed class Slow
                {
                    public static string SpinsPath = "";
                    public static long Ticks;

                    public int Getter => Spin(1500);

                    public override string ToString() => $"slow {Spin(1500)}";

                    static int Spin(int ms)
                    {
                        long from = Interlocked.Read(ref Ticks);
                        // Asked to, one spin goes on until the other thread ticks, which it does only once the program runs.
                        bool held = File.Exists(SpinsPath + ".hold");
                        File.Delete(SpinsPath + ".hold");
                        File.AppendAllText(SpinsPath, "began\n");
                        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                        while (clock.ElapsedMilliseconds < ms || held && Interlocked.Read(ref Ticks) == from && clock.ElapsedMilliseconds < 60_000)
                        {
                        }
                        File.AppendAllText(SpinsPath, $"ended {from} {Interlocked.Read(ref Ticks)}\n");
                        return ms;
                    }
                }

                """);
            WriteCase("HookThread.cs", """
                namespace CaseHookThread;

                public static class Runner
                {
                    public static void Run()
                    {
                        Probe probe = new();
                        Console.WriteLine(probe);
                        Thread.Sleep(500);
                        Console.WriteLine("slept");
                    }
                }

                sealed class Probe
                {
                    public override string ToString() => $"probe {DateTime.MinValue.Year}";
                }

                """);
            WriteCase("ConsoleInputPause.cs", """
                namespace CaseConsoleInputPause;

                public static class Runner
                {
                    public static void Run()
                    {
                        Console.Write("Name? ");
                        string? name = Console.ReadLine();
                        Console.WriteLine($"read: {name}");
                        long turns = 0;
                        Turned turned = new();
                        new Thread(() => { while (!turned.Yes) { Thread.Sleep(1); } Console.WriteLine("looping"); }).Start();
                        while (true)
                        {
                            turns++;
                            turned.Yes = true;
                        }
                    }
                }

                class Turned
                {
                    public volatile bool Yes;
                }

                """);
            WriteCase("ColouredLines.cs", """
                namespace CaseColouredLines;

                public static class Runner
                {
                    public static void Run()
                    {
                        Environment.SetEnvironmentVariable("TERM", "xterm-256color");
                        for (int i = 0; i < 100_000; i++)
                        {
                            Console.WriteLine($"\u001b[3{i % 7 + 1}mline {i}\u001b[0m");
                        }
                        Console.ForegroundColor = ConsoleColor.DarkCyan;
                        Console.Write("printed");
                        Console.ResetColor();
                        Console.WriteLine();
                    }
                }

                """);
            WriteCase("DebugTraceBurst.cs", """
                using System.Diagnostics;

                namespace CaseDebugTraceBurst;

                public static class Runner
                {
                    public static void Run()
                    {
                        Debug.WriteLine("to its debugger", "Debug");
                        Trace.WriteLine("traced");
                        Debugger.Log(0, "Switch", "logged\r\nin two lines\r\n");
                        for (int i = 0; i < 10_000; i++)
                        {
                            Debug.WriteLine($"burst {i}");
                        }
                        Console.WriteLine("done");
                    }
                }

                """);
            WriteCase("NeedsTerminal.cs", """
                namespace CaseNeedsTerminal;

                public static class Runner
                {
                    public static void Run()
                    {
                        Console.WriteLine("key?");
                        ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                        Console.WriteLine($"key {key.KeyChar}");
                    }
                }

                """);
            WriteCase("ChildProcess.cs", """
                namespace CaseChildProcess;

                public static class Runner
                {
                    public static void Run()
                    {
                        System.Diagnostics.Process child = System.Diagnostics.Process.Start(OperatingSystem.IsWindows()
                            ? new System.Diagnostics.ProcessStartInfo("ping", ["-n", "600", "127.0.0.1"]) { RedirectStandardOutput = true }
                            : new System.Diagnostics.ProcessStartInfo("/bin/sleep", ["600"]))!;
                        Console.WriteLine($"child {child.Id}");
                        Console.ReadLine();
                    }
                }

                """);
            // The first build makes bin, which a reset would take for a folder the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public string ProjectPath => Path.Combine(PathNames.Canonical(Folder), "Cases.csproj");

        public string FilePath(string name) => Path.Combine(PathNames.Canonical(Folder), name);

        public void MarkUsed() => used = true;

        public async Task ResetIfUsedAsync()
        {
            if (!used)
            {
                return;
            }
            used = false;
            await ResetAsync();
        }

        private void WriteCase(string fileName, string content) => File.WriteAllText(PathOf(fileName), content);
    }

    /// <summary>Restores the shared projects, and those a class of its own adds (<see cref="Further"/>), in parallel with bounded
    /// concurrency.</summary>
    public class Fixtures : IAsyncLifetime
    {
        private readonly List<string> owned = [];

        public Sum Sum { get; } = new();

        public Sleeper Sleeper { get; } = new();

        public Scratch Scratch { get; } = new();

        public Cases Cases { get; } = new();

        public async ValueTask InitializeAsync()
        {
            using SemaphoreSlim gate = new(4, 4);
            async Task Run(Func<Task> work)
            {
                await gate.WaitAsync();
                try
                {
                    await work();
                }
                finally
                {
                    gate.Release();
                }
            }

            List<Task> tasks =
            [
                Run(() => Sum.InitializeAsync().AsTask()),
                Run(() => Sleeper.InitializeAsync().AsTask()),
                Run(() => Scratch.InitializeAsync().AsTask()),
                Run(() => Cases.InitializeAsync().AsTask()),
                .. Further().Select(Run),
            ];
            await Task.WhenAll(tasks);
        }

        public async ValueTask DisposeAsync()
        {
            await Task.WhenAll(
                Sum.DisposeAsync().AsTask(),
                Sleeper.DisposeAsync().AsTask(),
                Scratch.DisposeAsync().AsTask(),
                Cases.DisposeAsync().AsTask());
            foreach (string path in owned)
            {
                TestFolders.Delete(path);
            }
        }

        /// <summary>What a class of its own restores beside these.</summary>
        private protected virtual IEnumerable<Func<Task>> Further() => [];

        private protected string Track(string path)
        {
            lock (owned)
            {
                owned.Add(path);
            }
            return path;
        }
    }
}
