using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text.Json;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Terminal;

namespace Passenger.Tests;

/// <summary>Passenger's main window on Windows as a screen reader meets it through UI Automation itself
/// (<see cref="UiaReader"/>): this build started as a person starts it, its window on a desktop of its own that nobody
/// sees, a startup hook opening files and running actions in it as the test asks.</summary>
[Collection(Beside.Name)]
public sealed class UiaTreeTests : IDisposable
{
    /// <summary>The variable naming the pipe the startup hook (<see cref="Hook"/>) takes what to do from.</summary>
    private const string PipeVariable = "UIA_TREE_PIPE";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("uia-tree-"));
    private readonly string state = TestFolders.Create("uia-tree-state-");
    private readonly string hooks = TestFolders.Create("uia-tree-hook-");

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(state);
        TestFolders.Delete(hooks);
    }

    /// <summary>A reader going on through the main window meets each element Avalonia's own tree holds, once and in its
    /// order, and comes to an end, forward and backward: with no file open, one, two side by side, a diff, the terminal, a
    /// program's console and the files closed again; and it is told a banner's words though it read nothing of the window
    /// yet. What has the keys is the editor, terminal or console the person is in, the caret's line its value.</summary>
    [Fact]
    public async Task A_screen_reader_on_Windows_meets_each_element_of_the_main_window_once_and_the_editor_the_person_works_in_has_the_keys()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Only Windows has UI Automation to ask");
            return;
        }
        await ReadsWindowAsync();
    }

    [SupportedOSPlatform("windows")]
    private async Task ReadsWindowAsync()
    {
        string one = Path.Combine(folder, "one.txt");
        string two = Path.Combine(folder, "two.txt");
        File.WriteAllText(one, "as it was\n");
        File.WriteAllText(two, "another file\n");
        File.WriteAllText(Path.Combine(folder, "Say.csproj"), TestProjects.Console());
        File.WriteAllText(Path.Combine(folder, "Program.cs"), "System.Console.WriteLine(\"said\");\n");
        await TestGit.InitAsync(folder);
        File.WriteAllText(one, "first line\nsecond line\n");
        await using Seen seen = await Seen.StartAsync(folder, state, hooks);

        await Flow.StepAsync("what stands as the window opens, no reader having read the window", async () =>
        {
            const string Said = "said as the window opens";
            string? told = await seen.HearAsync(() => seen.DoAsync("say", Said), words => words == Said);
            Assert.True(told is null, $"A banner's words said before a reader read the window were to be told to it, which was told {told}");
            await seen.DoAsync("say", string.Empty);
        });
        await Flow.StepAsync("with no file open", () => MeetsAsync(seen, texts: 0));
        await Flow.StepAsync("a file opened", async () =>
        {
            await seen.DoAsync("open", one);
            await MeetsAsync(seen, texts: 1, "CodeEditor 'one.txt'", "first line");
        });
        await Flow.StepAsync("another beside it", async () =>
        {
            await seen.DoAsync("run", AppActions.SplitRight);
            await seen.DoAsync("open", two);
            await MeetsAsync(seen, texts: 2, "CodeEditor 'two.txt'", "another file");
            await seen.DoAsync("run", AppActions.NextSplit);
            await MeetsAsync(seen, texts: 2, "CodeEditor 'one.txt'", "first line");
        });
        await Flow.StepAsync("a diff", async () =>
        {
            await seen.DoAsync("run", AppActions.ShowDiff);
            await MeetsAsync(seen, texts: 3);
        });
        await Flow.StepAsync("the terminal", async () =>
        {
            await seen.DoAsync("run", AppActions.ShowTerminal);
            await MeetsAsync(seen, texts: 4, nameof(TerminalView));
        });
        await Flow.StepAsync("a program's console", async () =>
        {
            string[] before = [.. (await seen.ShownAsync()).Texts];
            await seen.DoAsync("run", AppActions.RunProgram);
            string console = string.Empty;
            Assert.True(await Waiting.UntilAsync(async () =>
            {
                console = (await seen.ShownAsync()).Texts.Except(before).FirstOrDefault(string.Empty);
                return console.Length > 0;
            }, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken), "Running the program showed no console");
            Assert.True(await seen.AskAsync((reader, window) => reader.Focus(window, met => met.ToString() == console)), $"A reader met no {console} to give the keys to");
            await MeetsAsync(seen, texts: 4, console);
        });
        await Flow.StepAsync("the files closed again", async () =>
        {
            await seen.DoAsync("run", AppActions.CloseAllTabs);
            await seen.DoAsync("run", AppActions.CloseAllTabs);
            await MeetsAsync(seen, texts: 1);
        });
    }

    /// <summary>Holds that a reader meets the elements of the window's own tree, each once and in its order, forward and
    /// backward, once the window shows as many <paramref name="texts"/> (editors, terminals) and has the keys where asked,
    /// read again until it stood the same throughout, as it changes while it works; and that the one with the keys, named by
    /// how it starts, is what a reader is told has them, its value <paramref name="line"/>.</summary>
    [SupportedOSPlatform("windows")]
    private static async Task MeetsAsync(Seen seen, int texts, string keys = "", string? line = null)
    {
        Shown shown = new([], string.Empty);
        (IReadOnlyList<UiaReader.Met> Met, UiaReader.Met? Again) on = ([], null);
        (IReadOnlyList<UiaReader.Met> Met, UiaReader.Met? Again) back = ([], null);
        bool still = false;
        await Waiting.UntilAsync(async () =>
        {
            still = false;
            shown = await seen.ShownAsync();
            if (shown.Texts.Count() != texts || !shown.Keys.StartsWith(keys, StringComparison.Ordinal))
            {
                return false;
            }
            (on, back) = await seen.AskAsync((reader, window) => (reader.Read(window, backward: false), reader.Read(window, backward: true)));
            Shown now = await seen.ShownAsync();
            still = now.Keys == shown.Keys && now.Elements.SequenceEqual(shown.Elements);
            // Words shown for a moment alone (a load's in the status bar) stand in neither: read again, a true fault stays one.
            return still && Differs(shown, on) is null && Differs(Backward(shown), back) is null;
        }, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken, every: TimeSpan.FromMilliseconds(200));
        Assert.True(still, $"The window was to show {texts} editors and terminals, the keys in {(keys.Length == 0 ? "any" : keys)}, and stand still while it was read; it shows {string.Join(", ", shown.Texts)}, the keys in {shown.Keys}");
        Assert.True(Differs(shown, on) is null, $"Reading on, {Differs(shown, on)}");
        Assert.True(Differs(Backward(shown), back) is null, $"Reading backward, {Differs(Backward(shown), back)}");
        string[] told = [.. on.Met.Where(m => m.Keys).Select(m => m.ToString())];
        Assert.True(keys.Length == 0 || told.SequenceEqual([shown.Keys]), $"With the keys in {shown.Keys}, a reader is told {(told.Length == 0 ? "nothing" : string.Join(", ", told))} has them");
        string? value = on.Met.FirstOrDefault(m => m.Keys)?.Value;
        Assert.True(line is null || value == line, $"With the caret on \"{line}\" of {shown.Keys}, a reader is told its value is \"{value}\"");
    }

    private static Shown Backward(Shown shown) => shown with { Elements = [.. shown.Elements.Reverse()] };

    /// <summary>How what a reader met one way differs from the window's own elements in that order, the title bar's Windows adds,
    /// which name no class, aside; null where it does not.</summary>
    [SupportedOSPlatform("windows")]
    private static string? Differs(Shown shown, (IReadOnlyList<UiaReader.Met> Met, UiaReader.Met? Again) read)
    {
        if (read.Again is not null)
        {
            return $"a reader met {read.Again} again after {read.Met.Count} elements, so it goes round and never ends";
        }
        string[] met = [.. read.Met.Where(m => m.Class.Length > 0).Select(m => m.ToString())];
        int same = met.Zip(shown.Elements).TakeWhile(pair => pair.First == pair.Second).Count();
        return same == met.Length && same == shown.Elements.Length ? null
            : $"a reader met {met.Length} elements of the window's {shown.Elements.Length}: after {same} alike it met {met.ElementAtOrDefault(same) ?? "the end"}, where the window has {shown.Elements.ElementAtOrDefault(same) ?? "its end"}";
    }

    /// <summary>What the window shows: its tree's elements a reader is to meet, in its order, and what has the keys, each by its
    /// class and name.</summary>
    internal sealed record Shown(string[] Elements, string Keys)
    {
        public IEnumerable<string> Texts => Elements.Where(e => e.StartsWith(nameof(CodeEditor), StringComparison.Ordinal) || e.StartsWith(nameof(TerminalView), StringComparison.Ordinal));
    }

    /// <summary>A Passenger whose window stands on a desktop of its own, and the pipe to its startup hook.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class Seen(Process process, NamedPipeClientStream pipe) : IAsyncDisposable
    {
        private readonly StreamReader answers = new(pipe);
        private readonly StreamWriter asks = new(pipe) { AutoFlush = true };
        private nint window;

        public static async Task<Seen> StartAsync(string folder, string state, string hooks)
        {
            string hook = Path.Combine(hooks, "UiaTreeHook.dll");
            TestProjects.CompileLibrary(hook, Hook, "the startup hook working in Passenger's window",
                [.. ((string[])["Passenger.dll", "Passenger.Core.dll", "Passenger.Editor.dll", "Passenger.Text.dll", "Avalonia.Base.dll", "Avalonia.Controls.dll"]).Select(name => Path.Combine(AppContext.BaseDirectory, name))]);
            // What a person who has used this version keeps, so neither the first start nor What's New stands in the way.
            Keep(state, StateStore.SettingsFile, new { version = global::Passenger.App.Settings.AppSettings.Upgrades.Count, checkForUpdates = false });
            Keep(state, "updates.json", new { version = 2, notesShown = Product.Version });
            Keep(state, "trust.json", new { version = 1, trusted = (string[])[folder] });
            Keep(Directory.CreateDirectory(ProjectState.FolderOf(state, folder)).FullName, "firstTimeAnswers.json", new { version = 1, asked = (string[])["hotReload"] });
            string name = $"uia-tree-{Guid.NewGuid():N}";
            ProcessStartInfo start = ChildProcesses.Command(Product.Program, [folder], folder);
            start.Environment[StateStore.Variable] = state;
            start.Environment[RuntimeVariables.StartupHooks] = hook;
            start.Environment[PipeVariable] = name;
            start.Environment.Remove(McpProxy.StartVariable);
            Process process = ChildProcesses.Start(ChildProcesses.OnDesktopOfItsOwn(start, "a test reads its window as a screen reader does"));
            NamedPipeClientStream pipe = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync((int)TimeSpan.FromMinutes(2).Scaled().TotalMilliseconds, TestContext.Current.CancellationToken);
                Seen seen = new(process, pipe);
                seen.window = nint.Parse(await seen.DoAsync("window", string.Empty), System.Globalization.CultureInfo.InvariantCulture);
                return seen;
            }
            catch
            {
                await pipe.DisposeAsync();
                await EndAsync(process);
                throw;
            }
        }

        private static void Keep(string state, string file, object document) => File.WriteAllText(Path.Combine(state, file), JsonSerializer.Serialize(document));

        /// <summary>Has the hook do something in the window and answers what it said, once the window is done with it.</summary>
        public async Task<string> DoAsync(string what, string with)
        {
            await asks.WriteLineAsync($"{what} {with}");
            string answer = await answers.ReadLineAsync(TestContext.Current.CancellationToken) ?? throw new Xunit.Sdk.XunitException($"Passenger ended as it was asked to {what} {with}");
            return answer.StartsWith("refused: ", StringComparison.Ordinal) ? throw new Xunit.Sdk.XunitException($"Passenger asked to {what} {with} {answer}") : answer;
        }

        /// <summary>Has Windows' messages end the person's session, as they sign out, reach every window of Passenger's: it goes
        /// by itself, unless a window refuses the end.</summary>
        public async Task SessionEndsAsync()
        {
            await asks.WriteLineAsync("signout -");
            string? answer = await answers.ReadLineAsync(TestContext.Current.CancellationToken);
            Assert.True(answer is null or "done", $"Passenger refused the session's end: {answer}");
            using CancellationTokenSource late = new(TimeSpan.FromMinutes(1).Scaled());
            await process.WaitForExitAsync(late.Token);
        }

        public async Task<Shown> ShownAsync() => JsonSerializer.Deserialize<Shown>(await DoAsync("shown", string.Empty))!;

        public Task<T> AskAsync<T>(Func<UiaReader, nint, T> question) => UiaReader.AskAsync(process, reader => question(reader, window));

        /// <summary>What a reader is told in place of the words <paramref name="wanted"/> tells as <paramref name="act"/> has them
        /// said; null where it is told them.</summary>
        public Task<string?> HearAsync(Func<Task> act, Predicate<string> wanted) =>
            UiaReader.HearAsync(process, window, act, wanted, TimeSpan.FromSeconds(30).Scaled());

        public async ValueTask DisposeAsync()
        {
            await pipe.DisposeAsync();
            await EndAsync(process);
        }

        private static async Task EndAsync(Process process)
        {
            ChildProcesses.Kill(process);
            await process.WaitForExitAsync();
            process.Dispose();
        }
    }

    /// <summary>A startup hook that works in Passenger's window as each line of the pipe asks, on its UI thread, answering
    /// once what it did has settled; it takes itself out of the environment, so no program Passenger starts runs it.</summary>
    private const string Hook = """
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.IO.Pipes;
        using System.Linq;
        using System.Runtime.InteropServices;
        using System.Text.Json;
        using System.Threading;
        using Avalonia.Automation;
        using Avalonia.Automation.Peers;
        using Avalonia.Controls;
        using Avalonia.Threading;
        using Avalonia.VisualTree;
        using Passenger.App;

        internal static class StartupHook
        {
            public static void Initialize()
            {
                string name = Environment.GetEnvironmentVariable("UIA_TREE_PIPE");
                Environment.SetEnvironmentVariable("DOTNET_STARTUP_HOOKS", null);
                Environment.SetEnvironmentVariable("UIA_TREE_PIPE", null);
                new Thread(() => Serve(name)) { IsBackground = true, Name = "UIA tree" }.Start();
            }

            private static void Serve(string name)
            {
                // The UI thread is the application's to make: nothing asks for it before the window is up.
                while (Avalonia.Application.Current == null || PassengerApp.Front == null)
                {
                    Thread.Sleep(50);
                }
                using NamedPipeServerStream pipe = new NamedPipeServerStream(name, PipeDirection.InOut);
                pipe.WaitForConnection();
                using StreamReader asks = new StreamReader(pipe);
                using StreamWriter answers = new StreamWriter(pipe) { AutoFlush = true };
                while (asks.ReadLine() is { } asked)
                {
                    if (asked.StartsWith("signout "))
                    {
                        answers.WriteLine(SignOut(Dispatcher.UIThread.InvokeAsync(() => PassengerApp.Front.TryGetPlatformHandle().Handle).GetTask().Result));
                        continue;
                    }
                    string answer = Dispatcher.UIThread.InvokeAsync(() => Act(asked)).GetTask().Result;
                    Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).GetTask().Wait();
                    answers.WriteLine(answer);
                }
            }

            private delegate bool Each(nint window, nint _);

            [DllImport("user32.dll")]
            private static extern uint GetWindowThreadProcessId(nint window, out uint process);

            [DllImport("user32.dll")]
            private static extern bool EnumThreadWindows(uint thread, Each each, nint _);

            [DllImport("user32.dll", EntryPoint = "SendMessageW")]
            private static extern nint SendMessage(nint window, uint message, nint what, nint why);

            // As Windows asks each window whether the session may end, and tells each once all agreed.
            private static string SignOut(nint window)
            {
                const uint QueryEndSession = 0x11, EndSession = 0x16;
                nint signingOut = unchecked((nint)0x80000000);
                List<nint> windows = new List<nint>();
                EnumThreadWindows(GetWindowThreadProcessId(window, out _), (each, _) => { windows.Add(each); return true; }, 0);
                foreach (nint each in windows)
                {
                    if (SendMessage(each, QueryEndSession, 0, signingOut) == 0)
                    {
                        return "refused by a window";
                    }
                }
                foreach (nint each in windows)
                {
                    SendMessage(each, EndSession, 1, signingOut);
                }
                return "done";
            }

            private static string Act(string asked)
            {
                MainWindow window = PassengerApp.Front;
                string[] words = asked.Split(' ', 2);
                if (words[0] == "window")
                {
                    return window.TryGetPlatformHandle().Handle.ToString();
                }
                if (words[0] == "shown")
                {
                    List<string> elements = new List<string>();
                    List<Control> texts = window.GetVisualDescendants().OfType<Control>().Where(c => c.GetType().Name is "CodeEditor" or "TerminalView").ToList();
                    Tell(ControlAutomationPeer.CreatePeerForElement(window), texts, elements);
                    Control keys = window.FocusManager.GetFocusedElement() as Control;
                    return JsonSerializer.Serialize(new { Elements = elements, Keys = keys == null ? "" : Named(keys) });
                }
                if (words[0] == "say")
                {
                    window.FindControl<Banner>("SolutionBanner").Say(words[1].Length == 0 ? null : Passenger.Core.Words.Verbatim(words[1]));
                    return "done";
                }
                if (words[0] == "type")
                {
                    var editor = window.EditorArea.CodeEditor;
                    editor.RaiseEvent(new Avalonia.Input.TextInputEventArgs { RoutedEvent = Avalonia.Input.InputElement.TextInputEvent, Text = words[1], Source = editor });
                    return window.EditorArea.Active.IsModified ? "done" : "refused: nothing was typed";
                }
                var refused = words[0] == "open" ? window.OpenFile(words[1]) : window.RunAsChosen(words[1]);
                return refused == null ? "done" : "refused: " + refused.English;
            }

            // The control elements under a peer, in the order they are read, a view drawing its own text by its control.
            private static void Tell(AutomationPeer peer, List<Control> texts, List<string> elements)
            {
                foreach (AutomationPeer child in peer.GetChildren())
                {
                    if (texts.Find(t => ControlAutomationPeer.CreatePeerForElement(t) == child) is { } text)
                    {
                        elements.Add(Named(text));
                        continue;
                    }
                    if (child.IsControlElement())
                    {
                        elements.Add(child.GetClassName() + " '" + child.GetName() + "'");
                    }
                    Tell(child, texts, elements);
                }
            }

            private static string Named(Control control) => control.GetType().Name + " '" + AutomationProperties.GetName(control) + "'";
        }

        """;
}
