using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Inspector;
using Debuggees = Passenger.Tests.Debugging.Helpers.Debuggees;

namespace Passenger.Tests;

/// <summary>XAML Hot Reload in a WPF app, as a person uses it: tests/Debuggees/WpfTreeApp built and launched by Debug or Run,
/// its MainWindow.xaml edited in the editor (a colour, a text, a button added that names the window's own handler) and
/// saved, and the app's own window, the same object, showing the edit; a click on the button added runs the handler, which
/// writes to the counter through its x:Name field; an element WPF has not is refused with its line, the window left as it
/// was, its name scope too; a resource dictionary App.xaml merges, saved, reaching what uses it; what the app added in code
/// kept through both; two files of one name told apart; and a control in a folder named C#. WPF's window shows on the
/// screen, and WPF runs on Windows alone, so elsewhere the tests skip; run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class WpfXamlHotReloadTests : IClassFixture<RestoredFolders>, IDisposable
{
    private const string OnlyOnWindows = "WPF runs on Windows alone";

    /// <summary>The counter's element, whole, before which the tests add elements.</summary>
    private const string Counter = "<TextBlock x:Name=\"Counter\" Text=\"Not clicked yet\" />";

    private readonly RestoredFolders folders;

    private readonly string folder = string.Empty;

    public WpfXamlHotReloadTests(RestoredFolders folders) : this(folders, onFramework: false)
    {
    }

    private WpfXamlHotReloadTests(RestoredFolders folders, bool onFramework)
    {
        this.folders = folders;
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        folder = PathNames.Canonical(folders.Take(onFramework ? "wpfreload48-" : "wpfreload-", made =>
        {
            foreach (string file in Directory.GetFiles(Debuggees.Source("WpfTreeApp")))
            {
                File.Copy(file, Path.Combine(made, Path.GetFileName(file)));
            }
            return onFramework ? WpfApp.FrameworkProject(made, "WpfTreeApp") : WpfApp.Project(made, "WpfTreeApp");
        }));
    }

    public void Dispose()
    {
        if (folder.Length > 0)
        {
            TestFolders.Delete(folder);
        }
    }

    private string Xaml => Path.Combine(folder, "MainWindow.xaml");

    /// <summary>XAML Hot Reload of a WPF app, debugged or running: its saved XAML shows in its window, an element WPF
    /// lacks refused at its line, a new button running the window's handler, a resource dictionary reaching what uses
    /// it, what the app added in code staying through an edit and a refused one, a refusal partway leaving what the
    /// window holds found by name, and an element asked of at a place being that file's. On Windows only.</summary>
    [AvaloniaFact]
    public void A_wpf_apps_saved_xaml_applies_running_or_debugged_keeping_what_it_added_and_its_own_elements()
    {
        Flow.StepApart("a debugged WPF app's saved XAML shows in its window, and an element WPF has not is refused at its line", () => new WpfXamlHotReloadTests(folders), t => t.A_debugged_wpf_apps_saved_xaml_shows_in_its_window_and_an_element_wpf_has_not_is_refused_at_its_line());
        Flow.StepApart("so does a WPF app's debugged on .NET Framework", () => new WpfXamlHotReloadTests(folders, onFramework: true), t => t.A_debugged_wpf_apps_saved_xaml_shows_in_its_window_and_an_element_wpf_has_not_is_refused_at_its_line());
        foreach ((string app, bool framework, bool debugged) in ((string, bool, bool)[])[("debugged", false, true), ("running", false, false), ("debugged .NET Framework", true, true)])
        {
            Flow.StepApart($"a control a {app} WPF app adds shows in the tree, and one it makes after its XAML was saved is as saved",
                () => new WpfXamlHotReloadTests(folders, framework), t => t.A_control_a_wpf_app_adds_shows_in_the_tree_and_one_made_after_its_xaml_was_saved_is_as_saved(debugged));
        }
        Flow.StepApart("a running WPF app's saved XAML shows in its window, and its new button runs the window's handler", () => new WpfXamlHotReloadTests(folders), t => t.A_running_wpf_apps_saved_xaml_shows_in_its_window_and_its_new_button_runs_the_windows_handler());
        Flow.StepApart("a running WPF app's saved resource dictionary reaches what uses its resources", () => new WpfXamlHotReloadTests(folders), t => t.A_running_wpf_apps_saved_resource_dictionary_reaches_what_uses_its_resources());
        Flow.StepApart("what a running WPF app added in code stays through a saved edit and a refused one", () => new WpfXamlHotReloadTests(folders), t => t.What_a_running_wpf_app_added_in_code_stays_through_a_saved_edit_and_a_refused_one());
        Flow.StepApart("an edit WPF refuses partway through its load leaves what the window holds found by name", () => new WpfXamlHotReloadTests(folders), t => t.An_edit_wpf_refuses_part_way_through_its_load_leaves_what_the_window_holds_found_by_name());
        Flow.StepApart("an element asked of at a place in a XAML file is that file's, not one of a file of its name in another folder", () => new WpfXamlHotReloadTests(folders), t => t.An_element_asked_of_at_a_place_in_a_xaml_file_is_that_files_and_not_one_of_a_file_of_its_name_in_another_folder());
    }

    /// <summary>Under Debug, a save of the window's XAML puts its edits into the window as it runs, the button added runs
    /// the window's own handler, and an element WPF has not is refused at its line in Problems' Hot Reload tab.</summary>
    private void A_debugged_wpf_apps_saved_xaml_shows_in_its_window_and_an_element_wpf_has_not_is_refused_at_its_line()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        MainWindow window = Ui.OpenFolder(folder, 1400, 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.DebugAsync(), "the app to build and start under the debugger", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.LiveApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.LiveApp!;
            long shell = Ui.Await(app.TreeAsync(), "the app's tree").Roots.Single(r => r.Type == "MainWindow").Id;

            Edit(window);
            HotReloadOutcome? before = window.Debugger.LastApplied;
            Ui.Run(window, AppActions.SaveAll);
            HotReloadOutcome applied = Said(window, before);
            Assert.True(applied.Result == HotReloadResult.Applied, $"The saved XAML did not apply: {applied.Said}");
            Assert.Contains("MainWindow.xaml (MainWindow)", applied.Said.English, StringComparison.Ordinal);
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element is { Type: "Button", Name: "Added" }), "the Live Visual Tree to show the button added");
            Shows(app, shell);

            Typing.Replace(window, Counter, $"<TextBlok Text=\"typo\" />\n{Counter}");
            before = window.Debugger.LastApplied;
            Ui.Run(window, AppActions.SaveAll);
            HotReloadOutcome refused = Said(window, before);
            Assert.True(refused.Result == HotReloadResult.Errors, $"The misspelt element was not refused as an error: {refused.Said}");
            int line = Array.FindIndex(File.ReadAllLines(Xaml), l => l.Contains("TextBlok", StringComparison.Ordinal));
            Problem problem = Assert.Single(window.BottomPanel.Problems.HotReloadProblems ?? [], p => p.Severity == ProblemSeverity.Error);
            Assert.Equal((Xaml, line), (problem.Path, problem.Position.Line));
            Assert.Contains("TextBlok", problem.Message, StringComparison.Ordinal);
            Assert.Equal("Caption", Find(Ui.Await(app.TreeAsync(), "the app's tree").Roots, "Caption")?.Name);
        }
        finally
        {
            if (window.Debugger.IsDebugging)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
            }
            window.Close();
        }
    }

    /// <summary>A UserControl the app adds in code, shown by the tree with nothing asked of it; its XAML saved with another text
    /// reaches it, and the next one the app makes from its build's XAML too.</summary>
    private void A_control_a_wpf_app_adds_shows_in_the_tree_and_one_made_after_its_xaml_was_saved_is_as_saved(bool debugged)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string badge = Path.Combine(folder, "Badge.xaml");
        File.WriteAllText(badge, """
            <UserControl x:Class="WpfTreeApp.Badge" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <TextBlock Text="as built" />
            </UserControl>

            """);
        File.WriteAllText(badge + ".cs", "namespace WpfTreeApp;\n\npublic partial class Badge : System.Windows.Controls.UserControl\n{\n    public Badge() => InitializeComponent();\n}\n");
        string code = Path.Combine(folder, "App.xaml.cs");
        const string Commands = "        if (words is [\"rebind\"])";
        string app = File.ReadAllText(code);
        Assert.Contains(Commands, app, StringComparison.Ordinal);
        File.WriteAllText(code, app.Replace(Commands, "        if (words is [\"badge\"])\n        {\n            ((System.Windows.Controls.Panel)window.Content).Children.Add(new Badge());\n            return;\n        }\n" + Commands,
            StringComparison.Ordinal));
        MainWindow window = Ui.OpenFolder(folder, 1400, 900, languageServer: false);
        try
        {
            Ui.Launched(window, debugged ? window.DebugAsync() : window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Assert.True(window.Perform(AppActions.ShowLiveTree), $"The Live Visual Tree did not show: {Ui.Said(window)}");
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Counter"), $"the Live Visual Tree to show the app ({window.Status})", TimeSpan.FromMinutes(2));
            Add();
            Shown("as built");
            Assert.Null(window.OpenFile(badge));
            Typing.Replace(window, "as built", "as saved");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => Texts().SequenceEqual(["as saved"]), () => $"the saved text to reach the control, not {string.Join(", ", Texts())} ({window.Status})");
            Add();
            Shown("as saved", "as saved");
        }
        finally
        {
            if (window.Debugger.IsDebugging || window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Debugger.IsDebugging && !window.Runner.IsRunning, "the app to end");
            }
            window.Close();
        }

        void Add()
        {
            if (debugged)
            {
                Ui.TypeToDebugged(window, "badge");
            }
            else
            {
                Ui.TypeToRun(window, "badge");
            }
        }

        // The rows first, as asking the app for its tree is what a change it told of leads to.
        void Shown(params string[] texts)
        {
            Ui.WaitFor(() => window.LiveTree.Rows.Count(r => r.Element.Type == "Badge") == texts.Length,
                () => $"the tree to show {texts.Length} of the controls among {string.Join(", ", window.LiveTree.Rows.Select(r => $"{r.Element.Type}#{r.Element.Name}"))} ({window.Status})");
            Ui.WaitFor(() => Texts().SequenceEqual(texts), () => $"the controls to say {string.Join(", ", texts)}, not {string.Join(", ", Texts())}");
        }

        IEnumerable<string?> Texts() =>
            AppTree.Walk(Ui.Await((window.LiveApp ?? window.Session.RunApp)!.AgentTreeAsync([]), "the app's tree").Roots)
                .Where(w => w.Element is { Type: "TextBlock", Text: "as built" or "as saved" }).Select(w => w.Element.Text);
    }

    /// <summary>Under Run, with no debugger, a save of the window's XAML puts its edits into the running window, said in the
    /// Run window, and the button added runs the window's own handler.</summary>
    private void A_running_wpf_apps_saved_xaml_shows_in_its_window_and_its_new_button_runs_the_windows_handler()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        MainWindow window = Ui.OpenFolder(folder, 1400, 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.Session.RunApp!;
            long shell = Ui.Await(app.TreeAsync(), "the app's tree").Roots.Single(r => r.Type == "MainWindow").Id;

            Edit(window);
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() =>
            {
                OutputView run = window.BottomPanel.Run;
                run.Flush();
                return run.Document.Snapshot.ToString().Contains("Hot Reload: XAML changes applied: MainWindow.xaml (MainWindow)", StringComparison.Ordinal);
            }, () => $"the Run window to say the XAML applied ({window.Status})");
            Shows(app, shell);
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>Under Run, a resource dictionary App.xaml merges, edited and saved, reaches the running app: the caption's
    /// colour, a dynamic resource of the dictionary's, takes the new brush.</summary>
    private void A_running_wpf_apps_saved_resource_dictionary_reaches_what_uses_its_resources()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string app = Path.Combine(folder, "App.xaml");
        string palette = Path.Combine(folder, "Palette.xaml");
        File.WriteAllText(palette, """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <SolidColorBrush x:Key="Accent" Color="SteelBlue" />
            </ResourceDictionary>

            """);
        string resources = File.ReadAllText(app);
        int start = resources.IndexOf("<Application.Resources>", StringComparison.Ordinal) + "<Application.Resources>".Length;
        int end = resources.IndexOf("</Application.Resources>", StringComparison.Ordinal);
        File.WriteAllText(app, resources[..start] + "\n        <ResourceDictionary>\n            <ResourceDictionary.MergedDictionaries>\n"
            + "                <ResourceDictionary Source=\"Palette.xaml\" />\n            </ResourceDictionary.MergedDictionaries>"
            + resources[start..end] + "    </ResourceDictionary>\n    " + resources[end..]);
        File.WriteAllText(Xaml, File.ReadAllText(Xaml).Replace("Foreground=\"SteelBlue\"", "Foreground=\"{DynamicResource Accent}\"", StringComparison.Ordinal));
        MainWindow window = Ui.OpenFolder(folder, 1400, 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp running = window.Session.RunApp!;
            Assert.Contains("4682B4", Caption(running), StringComparison.OrdinalIgnoreCase);

            window.OpenFile(palette);
            Typing.Replace(window, "Color=\"SteelBlue\"", "Color=\"SeaGreen\"");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() =>
            {
                OutputView run = window.BottomPanel.Run;
                run.Flush();
                return run.Document.Snapshot.ToString().Contains("Hot Reload: XAML changes applied: Palette.xaml (ResourceDictionary)", StringComparison.Ordinal);
            }, () => $"the Run window to say the dictionary applied ({window.Status})");
            Ui.WaitFor(() => Caption(running).Contains("2E8B57", StringComparison.OrdinalIgnoreCase), () => $"the caption to take the dictionary's new brush ({Caption(running)})");
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>What the app added itself, in code, stays through a saved edit and through an edit WPF refuses part way through
    /// its load: the resources added before and after the window's XAML loaded, with the XAML's look-ups of them, a merged
    /// dictionary, a trigger, an input and a command binding, and the one handler the root's XAML names.</summary>
    private void What_a_running_wpf_app_added_in_code_stays_through_a_saved_edit_and_a_refused_one()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string code = Path.Combine(folder, "MainWindow.xaml.cs");
        File.WriteAllText(code, File.ReadAllText(code).Replace("using System.Windows.Input;\n", "using System.Windows.Input;\nusing System.Windows.Threading;\n", StringComparison.Ordinal)
            .Replace("using System.Windows.Input;\r\n", "using System.Windows.Input;\r\nusing System.Windows.Threading;\r\n", StringComparison.Ordinal)
            .Replace("private int clicks;", "private int clicks;\n    private int told;\n    private int beats;", StringComparison.Ordinal)
            .Replace("InitializeComponent();", "Resources[\"Early\"] = \"Early resource\";\n        InitializeComponent();", StringComparison.Ordinal)
            .Replace("DataContext = new MainViewModel();", Adding, StringComparison.Ordinal)
            .Replace("private void OnCount(", "private void OnTold(object sender, RoutedEventArgs e) => told++;\n\n    private void OnCount(", StringComparison.Ordinal));
        File.WriteAllText(Xaml, File.ReadAllText(Xaml).Replace("Title=\"WPF Tree App\"", "Title=\"WPF Tree App\" GotFocus=\"OnTold\"", StringComparison.Ordinal)
            .Replace(Counter, $"<TextBlock x:Name=\"Early\" Text=\"{{StaticResource Early}}\" />\n<TextBlock x:Name=\"Coded\" Text=\"{{DynamicResource Coded}}\" />\n"
                + $"<TextBlock x:Name=\"Merged\" Text=\"{{DynamicResource Merged}}\" />\n<TextBlock x:Name=\"Counts\" />\n{Counter}", StringComparison.Ordinal));
        MainWindow window = Ui.OpenFolder(folder, 1400, 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.Session.RunApp!;
            HoldsWhatItAdded(app);

            Edit(window);
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() =>
            {
                OutputView run = window.BottomPanel.Run;
                run.Flush();
                return run.Document.Snapshot.ToString().Contains("Hot Reload: XAML changes applied: MainWindow.xaml (MainWindow)", StringComparison.Ordinal);
            }, () => $"the Run window to say the XAML applied ({window.Status})");
            HoldsWhatItAdded(app);

            Typing.Replace(window, Counter, $"<TextBlok Text=\"typo\" />\n{Counter}");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => window.HotReloadWaits?.English.Contains("TextBlok", StringComparison.Ordinal) == true, () => $"the flame to say why the edit waits ({window.HotReloadWaits})");
            Assert.DoesNotContain("TextBlok", window.Status ?? string.Empty, StringComparison.Ordinal);
            HoldsWhatItAdded(app);
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>What <see cref="What_a_running_wpf_app_added_in_code_stays_through_a_saved_edit_and_a_refused_one"/>'s window adds,
    /// and how much of each it holds, said at each beat as the app runs.</summary>
    private const string Adding = """
        DataContext = new MainViewModel();
                Resources["Coded"] = "Coded resource";
                Resources.MergedDictionaries.Add(new ResourceDictionary { ["Merged"] = "Merged resource" });
                Triggers.Add(new EventTrigger(LoadedEvent));
                InputBindings.Add(new KeyBinding(ApplicationCommands.Help, Key.F9, ModifierKeys.None));
                CommandBindings.Add(new CommandBinding(ApplicationCommands.Help));
                DispatcherTimer beat = new() { Interval = TimeSpan.FromMilliseconds(50) };
                beat.Tick += (_, _) =>
                {
                    int before = told;
                    RaiseEvent(new RoutedEventArgs(GotFocusEvent, this));
                    Counts.Text = $"{Resources.Keys.Count} resources, {Resources.MergedDictionaries.Count} merged, {Triggers.Count} triggers, {InputBindings.Count} keys, "
                        + $"{CommandBindings.Count} commands, {told - before} handlers, beat {++beats}";
                };
                beat.Start();
        """;

    /// <summary>The app, at its next beat, holds all it added and no more than it should.</summary>
    private static void HoldsWhatItAdded(LiveApp app)
    {
        Beats(app, "Counts", "2 resources, 1 merged, 1 triggers, 1 keys, 1 commands, 1 handlers, beat ");
        Assert.Equal("Early resource", Text(app, "Early"));
        Assert.Equal("Coded resource", Text(app, "Coded"));
        Assert.Equal("Merged resource", Text(app, "Merged"));
    }

    /// <summary>What a text the app writes at each beat says at its next one.</summary>
    private static void Beats(LiveApp app, string name, string words)
    {
        string? seen = Text(app, name);
        Ui.WaitFor(() => Text(app, name) is { } said && said != seen && said.StartsWith(words, StringComparison.Ordinal),
            () => $"the app, at its next beat, to say {words} ({Text(app, name)})");
    }

    private static string? Text(LiveApp app, string name) => Find(Ui.Await(app.AgentTreeAsync([]), "the app's tree").Roots, name)?.Text;

    /// <summary>An edit WPF refuses part way through its load leaves the window's name scope as it was: the window still finds
    /// by name what it holds, what the load never reached among it.</summary>
    private void An_edit_wpf_refuses_part_way_through_its_load_leaves_what_the_window_holds_found_by_name()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string code = Path.Combine(folder, "MainWindow.xaml.cs");
        File.WriteAllText(code, File.ReadAllText(code).Replace("using System.Windows.Input;\n", "using System.Windows.Input;\nusing System.Windows.Threading;\n", StringComparison.Ordinal)
            .Replace("using System.Windows.Input;\r\n", "using System.Windows.Input;\r\nusing System.Windows.Threading;\r\n", StringComparison.Ordinal)
            .Replace("private int clicks;", "private int clicks;\n    private int beats;", StringComparison.Ordinal)
            .Replace("DataContext = new MainViewModel();", Finding, StringComparison.Ordinal));
        File.WriteAllText(Xaml, File.ReadAllText(Xaml).Replace(Counter, $"<TextBlock x:Name=\"Found\" />\n{Counter}", StringComparison.Ordinal));
        MainWindow window = Ui.OpenFolder(folder, 1400, 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.Session.RunApp!;
            Beats(app, "Found", "finds True, beat ");

            window.OpenFile(Xaml);
            Typing.Replace(window, Counter, $"<TextBlok Text=\"typo\" />\n{Counter}");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => window.HotReloadWaits?.English.Contains("TextBlok", StringComparison.Ordinal) == true, () => $"the flame to say why the edit waits ({window.HotReloadWaits})");
            Assert.DoesNotContain("TextBlok", window.Status ?? string.Empty, StringComparison.Ordinal);
            Beats(app, "Found", "finds True, beat ");
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>What <see cref="An_edit_wpf_refuses_part_way_through_its_load_leaves_what_the_window_holds_found_by_name"/>'s
    /// window says at each beat: whether it finds by name the text the refused edit's load never reaches.</summary>
    private const string Finding = """
        DataContext = new MainViewModel();
                DispatcherTimer beat = new() { Interval = TimeSpan.FromMilliseconds(50) };
                beat.Tick += (_, _) => Found.Text = $"finds {FindName("Counter") is not null}, beat {++beats}";
                beat.Start();
        """;

    /// <summary>Two files of one name in two folders, whose elements stand at the same lines and columns: asked what it made at
    /// a place in one, the app answers that file's element and not the other's.</summary>
    private void An_element_asked_of_at_a_place_in_a_xaml_file_is_that_files_and_not_one_of_a_file_of_its_name_in_another_folder()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        foreach (string inside in (string[])["A", "B"])
        {
            Directory.CreateDirectory(Path.Combine(folder, inside));
            File.WriteAllText(Path.Combine(folder, inside, "Card.xaml"), $"""
                <UserControl x:Class="WpfTreeApp.{inside}.Card"
                             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                    <TextBlock Text="In {inside}" x:Name="In{inside}" />
                </UserControl>

                """);
            File.WriteAllText(Path.Combine(folder, inside, "Card.xaml.cs"), $$"""
                using System.Windows.Controls;

                namespace WpfTreeApp.{{inside}};

                public partial class Card : UserControl
                {
                    public Card() => InitializeComponent();
                }

                """);
        }
        File.WriteAllText(Xaml, File.ReadAllText(Xaml).Replace("x:Class=\"WpfTreeApp.MainWindow\"",
            "x:Class=\"WpfTreeApp.MainWindow\" xmlns:a=\"clr-namespace:WpfTreeApp.A\" xmlns:b=\"clr-namespace:WpfTreeApp.B\"", StringComparison.Ordinal)
            .Replace(Counter, $"<a:Card />\n<b:Card />\n{Counter}", StringComparison.Ordinal));
        MainWindow window = Ui.OpenFolder(folder, 1400, 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.Session.RunApp!;
            Element shown = Find(Ui.Await(app.TreeAsync(), "the app's tree").Roots, "InB") ?? throw new InvalidOperationException("The app shows no second card");
            XamlSpot spot = new(4, 6, null, []);
            ElementValues made = Assert.Single(Ui.Await(app.MadeAsync(new XamlRead(Path.Combine(folder, "B", "Card.xaml"), [spot], null)), "what the app made in the second card").Elements);
            Assert.Equal(shown.Id, made.Id);
            Assert.Equal(1, made.Instances);
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>The caption's colour as the running app has it.</summary>
    private static string Caption(LiveApp app) =>
        Find(Ui.Await(app.AgentTreeAsync(["Foreground"]), "the app's tree").Roots, "Caption")?.Values?.GetValueOrDefault("Foreground") ?? string.Empty;

    /// <summary>The window's XAML edited as a person types: the caption's colour, Delete's words, and a button added that
    /// names the window's own handler.</summary>
    private void Edit(MainWindow window)
    {
        window.OpenFile(Xaml);
        Typing.Replace(window, "Foreground=\"SteelBlue\"", "Foreground=\"SeaGreen\"");
        Typing.Replace(window, "Content=\"Delete\"", "Content=\"Remove\"");
        Typing.Replace(window, Counter, $"<Button x:Name=\"Added\" Content=\"Added\" Click=\"OnCount\" />\n{Counter}");
    }

    /// <summary>The app shows the edits in the window it had, and a click on the button added counts through the window's
    /// handler into the counter the XAML made again.</summary>
    private static void Shows(LiveApp app, long shell)
    {
        Element root = Ui.Await(app.AgentTreeAsync(["Foreground"]), "the app's tree").Roots.Single(r => r.Type == "MainWindow");
        Assert.True(root.Id == shell, "The app's window is another than the one it had: the XAML made a new window rather than the one shown again");
        Assert.Contains("2E8B57", Find([root], "Caption")?.Values?.GetValueOrDefault("Foreground") ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Remove", Find([root], "Delete")?.Text);
        Element added = Find([root], "Added") ?? throw new InvalidOperationException("The app has no button Added");
        Ui.Await(app.InputAsync(new InputAction(InputKinds.Click) { Element = added.Id }), "the click on the button added");
        Ui.WaitFor(() => Find(Ui.Await(app.AgentTreeAsync([]), "the app's tree").Roots, "Counter")?.Text == "Clicked once",
            "the click to count through the window's handler into the counter the XAML made again");
    }

    private static HotReloadOutcome Said(MainWindow window, HotReloadOutcome? before)
    {
        Ui.WaitFor(() => window.Debugger.LastApplied is { } now && now != before, () => $"Hot Reload to say what the XAML came to ({window.Status})");
        return window.Debugger.LastApplied!;
    }

    private static Element? Find(IEnumerable<Element> elements, string name) =>
        elements.Select(e => e.Name == name ? e : Find(e.Children, name)).FirstOrDefault(e => e is not null);
}
