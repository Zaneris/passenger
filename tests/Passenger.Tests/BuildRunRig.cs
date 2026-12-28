using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>What the classes that build and run from the window share: a test's own solution, restored once it is asked
/// for, a window on it, and what its Run window and dotnet watch say.</summary>
/// <typeparam name="TTests">The class itself, whose steps apart each run on an instance of their own.</typeparam>
public abstract class BuildRunRig<TTests> : IClassFixture<RestoredFolders>, IDisposable
    where TTests : BuildRunRig<TTests>
{
    private protected readonly RestoredFolders folders;

    /// <summary>The test's own solution, once it has taken one.</summary>
    private protected string? taken;

    private protected BuildRunRig(RestoredFolders folders) => this.folders = folders;

    private protected BuildRunRig(RestoredFolders folders, string preRestored)
    {
        this.folders = folders;
        taken = preRestored;
    }

    public void Dispose()
    {
        if (taken is not null)
        {
            TestFolders.Delete(taken);
        }
    }

    /// <summary>The test's own solution of one console project, Hello, restored: taken the first time it is asked for, so a
    /// test that needs none (one of its own, or an empty folder) restores none.</summary>
    private protected string Folder => taken ??= folders.Take("build-", WriteHelloSolution);

    private protected static string WriteHelloSolution(string made)
    {
        TestFolders.Write(made, "Sample.slnx", "<Solution>\n  <Folder Name=\"/src/\">\n    <Project Path=\"src/Hello/Hello.csproj\" />\n  </Folder>\n</Solution>\n");
        TestFolders.Write(made, "src/Hello/Hello.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(made, "src/Hello/Program.cs", "Console.WriteLine(\"Hello from the run\");\n");
        return Path.Combine(made, "Sample.slnx");
    }

    private protected static string WriteHelloAndSiteSolution(string made)
    {
        TestFolders.Write(made, "Sample.slnx", "<Solution>\n  <Project Path=\"src/Hello/Hello.csproj\" />\n  <Project Path=\"src/Site/Site.csproj\" />\n</Solution>\n");
        TestFolders.Write(made, "src/Hello/Hello.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(made, "src/Hello/Program.cs", "Console.WriteLine(\"Hello from the run\");\n");
        TestFolders.Write(made, "src/Site/Site.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(made, "src/Site/Program.cs", "WebApplication app = WebApplication.Create(args);\n");
        return Path.Combine(made, "Sample.slnx");
    }

    private protected static void RestoreParallel(params string[] targets)
    {
        if (targets.Length == 0)
        {
            return;
        }
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            using SemaphoreSlim limit = new(4, 4);
            await Task.WhenAll(targets.Select(async target =>
            {
                await limit.WaitAsync(cancel);
                try
                {
                    await Restore.RunAsync(target);
                }
                finally
                {
                    limit.Release();
                }
            }));
        }, cancel), "restoring the build-and-run test projects", Restore.Limit * Math.Max(1, (targets.Length + 3) / 4) + TestFolders.Spare);
    }

    /// <summary>One more of the test's class, for a step that keeps to itself, on a solution restored for it where given.</summary>
    private protected abstract TTests Another(string? preRestored = null);

    private protected void StepApart(string name, Action<TTests> step) =>
        Flow.StepApart(name, () => Another(), step);

    private protected void StepApart(string name, string preRestored, Action<TTests> step) =>
        Flow.StepApart(name, () => Another(preRestored), step);

    private protected static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    /// <summary>A test program's expression of the static delegates of the exception a body an update deleted throws (none
    /// before an update deletes one), one of which dotnet watch sets to hear of the call and restart the program.</summary>
    private protected const string DeletedBodyHooks = "(typeof(Talk).Assembly.GetType(\"System.Runtime.CompilerServices.HotReloadException\")"
        + "?.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) ?? [])"
        + ".Where(field => typeof(Delegate).IsAssignableFrom(field.FieldType))";

    /// <summary>Waits as <see cref="Ui.WaitFor"/> does for what the window says of a program it runs; one that
    /// never comes says what the status bar and the Run window said by the end of the wait, not as it began.</summary>
    private protected static void WaitWatched(MainWindow window, Func<bool> condition, string what, TimeSpan? limit = null) => WaitWatched(window, condition, () => what, limit);

    /// <inheritdoc cref="WaitWatched(MainWindow, Func{bool}, string, TimeSpan?)"/>
    private protected static void WaitWatched(MainWindow window, Func<bool> condition, Func<string> what, TimeSpan? limit = null)
    {
        try
        {
            Ui.WaitFor(condition, what, limit);
        }
        catch (TimeoutException waited)
        {
            throw new TimeoutException($"{waited.Message}; the status bar says \"{window.Status}\" and the Run window:\n{Output(window)}", waited);
        }
    }

    /// <summary>A click on a character of a console, as a person clicks a link there.</summary>
    private protected static void Click(MainWindow window, CodeEditor editor, int offset)
    {
        Point at = At(window, editor, offset);
        window.MouseMove(at);
        window.MouseDown(at, Avalonia.Input.MouseButton.Left);
        window.MouseUp(at, Avalonia.Input.MouseButton.Left);
        Ui.Settle();
    }

    /// <summary>Over a character's left half, in the window, its line scrolled into view first.</summary>
    private protected static Point At(MainWindow window, CodeEditor editor, int offset)
    {
        Point top = editor.PointOf(offset);
        if (top.Y < 0 || top.Y + editor.LineHeight > editor.Bounds.Height - 20)
        {
            editor.ScrollTo(new Vector(0, Math.Max(0, editor.ScrollOffset.Y + top.Y - (editor.Bounds.Height / 3))));
            Ui.Settle();
            top = editor.PointOf(offset);
        }
        return editor.TranslatePoint(top + new Vector(2, editor.LineHeight / 2), window)!.Value;
    }

    /// <summary>Waits for a process the window started to write its id to a file, closes the window, and checks that the
    /// process, and so whatever it holds (a port, its files, a watch on the sources), is gone, and that the IDE's process
    /// may end: the window's end finishes within its limit. Whatever a failure leaves running is ended.</summary>
    private protected static void AssertEndsWithTheWindow(MainWindow window, string idFile, string what)
    {
        OwnProcess process = default;
        try
        {
            process = OwnProcess.Of(Processes.WrittenId(idFile, $"{what} to start"));
            int command = window.Runner.IsRunning ? window.Runner.ProcessId ?? 0 : 0;
            window.Close();
            Assert.True(Ui.Ended(window), "The window closed without ending what it started within its limit, so the IDE's process would not end");
            Assert.True(Processes.Gone(process.Id), $"After the window closed, {what} went on running, holding what it held for the next run");
            Assert.True(Processes.Gone(command), $"After the window closed, the dotnet command that started {what} went on running (dotnet watch would start it again on a save)");
        }
        finally
        {
            process.Kill();
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning && !window.IsBuilding, "the window to hear the run and the build end");
        }
    }

    /// <summary>The Run console once the run already started has ended; never a run of its own, since a short program can end
    /// before a test looks, and a Run pressed then would run the configuration again without what the test gave it.</summary>
    private protected static string Ended(MainWindow window)
    {
        Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the run to end");
        return Output(window);
    }

    private protected MainWindow Open(bool languageServer = false) => Ui.OpenFolder(Folder, languageServer: languageServer);

    /// <summary>The solution with a second project, a library, which builds at the same time as the first.</summary>
    private protected void WriteTwoProjects()
    {
        Write("Sample.slnx", "<Solution>\n  <Folder Name=\"/src/\">\n    <Project Path=\"src/Hello/Hello.csproj\" />\n    <Project Path=\"src/Tools/Tools.csproj\" />\n  </Folder>\n</Solution>\n");
        Write("src/Tools/Tools.csproj", TestProjects.Library());
        Write("src/Tools/Tool.cs", "public static class Tool\n{\n    public static int Count => 3;\n}\n");
    }

    private protected void Write(string relative, string text) => TestFolders.Write(Folder, relative, text);

    /// <summary>MSBuild of a test's own, for what the IDE starts while it lasts (the IDE passes its environment on): a handshake
    /// salt no other build has, so no server or node another left is used and the test's builds start their own, as on a
    /// machine with none idle; and variables set as the test needs, put back at its end. What its builds leave ends with the
    /// tests' process, as with the IDE's.</summary>
    private protected sealed class OwnMSBuild : IDisposable
    {
        private readonly Dictionary<string, string?> before = [];

        public OwnMSBuild(params (string Name, string? Value)[] variables)
        {
            Set("MSBUILDNODEHANDSHAKESALT", Guid.NewGuid().ToString("N"));
            // A node it leaves waits two minutes to be reused, not fifteen.
            Set("MSBUILDNODECONNECTIONTIMEOUT", "120000");
            foreach ((string name, string? value) in variables)
            {
                Set(name, value);
            }
        }

        public void Dispose()
        {
            foreach ((string name, string? value) in before)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }

        private void Set(string name, string? value)
        {
            before.TryAdd(name, Environment.GetEnvironmentVariable(name));
            Environment.SetEnvironmentVariable(name, value);
        }
    }
}
