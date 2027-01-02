using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.Text;
using Debuggees = Passenger.Tests.Debugging.Helpers.Debuggees;

namespace Passenger.Tests;

/// <summary>The Live Visual Tree of an Avalonia app debugged from the window: tests/Debuggees/LiveTreeApp, written into a
/// folder of its own with a project file on the tests' own Avalonia, built and launched by Debug as a person's app is. It
/// runs headless, so nothing shows on the screen, and its standard input stands in for the person's pointer in its window
/// ("click X,Y", typed into the Debug window's console). Debugged through the window, so run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class LiveTreeTests : IClassFixture<LiveTreeTests.LiveTreeProject>
{
    private readonly LiveTreeProject project;

    public LiveTreeTests(LiveTreeProject project)
    {
        this.project = project;
        project.Reset();
    }

    private string Folder => PathNames.Canonical(project.Folder);

    /// <summary>A debugged Avalonia app's live tree: its controls with where each value and style comes from and the
    /// control clicked in it, their places at the editor's line below line breaks only an XML reader counts, a password
    /// box's typed text shown as the box shows it, and an inspector socket too long for its address leaving the app
    /// running and the tree saying why.</summary>
    [AvaloniaFact]
    public void A_debugged_avalonia_apps_live_tree_shows_its_controls_values_and_places_as_the_app_and_its_xaml_have_them()
    {
        Flow.Step("a tree of thousands asks only for the words of the rows in sight, each cut in the window's width however deep",
            A_tree_of_thousands_asks_only_for_the_words_of_the_rows_in_sight_each_cut_in_the_windows_width);
        MainWindow window = Debugged();
        try
        {
            Flow.Step("a debugged Avalonia app shows its controls, where each value and style comes from, and the control clicked in it", () =>
                A_debugged_avalonia_app_shows_its_controls_where_each_value_and_style_comes_from_and_the_control_clicked_in_it(window));
            Flow.Step("a password box's typed text shows in its details as the box shows it", () =>
                A_password_boxs_typed_text_shows_in_its_details_as_the_box_shows_it(window));
        }
        finally
        {
            if (window.Debugger.IsDebugging)
            {
                Stop(window);
            }
            window.Close();
        }
        Flow.Step("an app started with Run shows its tree once the window is opened, asked nothing before, and Debug starts it again from there",
            An_app_started_with_run_shows_its_tree_once_the_window_is_opened_and_debug_starts_it_again_from_there);
        Flow.Step("an inspector socket past what a socket's address holds leaves the app running and the tree saying why",
            An_inspector_socket_past_what_a_sockets_address_holds_leaves_the_app_running_and_the_tree_saying_why);
        Flow.Step("below line breaks only an XML reader counts, the details name and go to each place at the editor's line",
            Below_line_breaks_only_an_xml_reader_counts_the_details_name_and_go_to_each_place_at_the_editors_line);
    }

    /// <summary>A tree of 5,000 elements, some forty levels down, in a narrow window: the words asked for are those of the rows
    /// in sight, once until the tree is read again; the tree scrolls sideways to none, and the deepest row's type has room.</summary>
    private static void A_tree_of_thousands_asks_only_for_the_words_of_the_rows_in_sight_each_cut_in_the_windows_width()
    {
        long next = 0;
        Element Made(string type, params Element[] held) => new(++next, type, null, [], false, true, true, held);
        Element deep = Made("Deepest");
        for (int level = 0; level < 40; level++)
        {
            deep = Made("Border", deep);
        }
        AppTree tree = new([Made("Window", [deep, .. Enumerable.Range(0, 5000).Select(_ => Made("TextBlock"))])]);
        LiveTreeView view = new();
        List<long> asked = [];
        view.TextsWanted += (_, elements) =>
        {
            asked.AddRange(elements);
            view.ShowTexts(elements, elements.ToDictionary(id => id, id => $"The words of {id}, which run on far past what so narrow a window has the room to show"));
        };
        Window window = new() { Width = 280, Height = 500, Content = view };
        window.Show();
        try
        {
            view.ShowTree(tree);
            Ui.Settle();
            Assert.True(asked.Count is > 0 and < 100 && asked.Distinct().Count() == asked.Count, $"{asked.Count} of the tree's 5,000 elements' words were asked for, {asked.Distinct().Count()} of them different");
            Assert.All(view.Rows.Where(row => row.Says is not null), row => Assert.Contains(row.Element.Id, asked));
            LiveTreeRow last = view.Rows.First(row => row.Element.Type == "Deepest");
            view.Tree.ScrollIntoView(last);
            Ui.Settle();
            Assert.StartsWith($"The words of {last.Element.Id},", last.Says, StringComparison.Ordinal);
            ScrollViewer scroller = view.Tree.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 0.5, $"The tree's rows run {scroller.Extent.Width:0} wide in {scroller.Viewport.Width:0}, so it scrolls sideways");
            TextBlock type = view.Tree.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Deepest");
            Assert.True(type.TranslatePoint(new Point(type.DesiredSize.Width, 0), view.Tree) is { } end && end.X < view.Tree.Bounds.Width,
                $"The type of a row 41 levels deep ends past a window {view.Tree.Bounds.Width:0} wide");
            int before = asked.Count;
            view.ShowTree(tree);
            Ui.Settle();
            Assert.True(asked.Count > before && asked.Count - before < 100, $"The tree read again asked for {asked.Count - before} elements' words anew");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The app's controls in the tree, the one chosen in the Properties window beside it (its button bringing it
    /// back, let go of as the app ends), where each value and style comes from (Fluent's theme by its selector, a style that
    /// does not apply and why, a local value and the setter it overrides, an application style's setter at its line); Go to
    /// Source on an element and a selector; the window's words in the pseudo-locale; the tree kept while the app is paused;
    /// and Select Element choosing the control clicked in the app.</summary>
    private void A_debugged_avalonia_app_shows_its_controls_where_each_value_and_style_comes_from_and_the_control_clicked_in_it(MainWindow window)
    {
        LiveTreeView tree = window.LiveTree;
        Assert.True(window.DockHost.IsShown(ToolWindowIds.LiveTree), "The Live Visual Tree did not open as the app's windows came up");
        Assert.Equal("MainWindow", tree.Rows[0].Element.Type);
        Assert.Contains(tree.Rows, r => r.Element is { Type: "StackPanel", Name: "Panel" });
        Assert.Contains(tree.Rows, r => r.Element is { Type: "TextBlock", Name: "Greeting" } && r.Element.Classes.Contains("title"));
        Assert.Contains(tree.Rows, r => r.Element is { Type: "Button", Name: "Save" });
        Ui.WaitFor(() => Says("Greeting") == "Hello" && Says("Delete") == "Delete" && tree.Rows[0].Says == "Live Tree App",
            () => $"the rows to say what their controls do, not {string.Join(", ", tree.Rows.Select(r => $"{r.Element.Type} {r.Says}"))}");
        Assert.Null(Says("Panel"));
        string? Says(string name) => tree.Rows.First(r => r.Element.Name == name).Says;
        TreeKeysCheck.Press(window, tree.Rows, tree.Rows.First(r => r.Element is { Type: "StackPanel", Name: "Panel" }), "the Live Visual Tree", enterOpens: false);
        Ui.Press(window, "Right");

        ElementDetails save = Choose(window, "Save");
        PropertyValue background = save.Properties.Single(p => p.Name == "Background");
        Assert.True(background.Source.Key == ValueSources.Theme && background.Detail?.English == "Button (FluentTheme)",
            $"Save's Background came from {background.Source.English} {background.Detail?.English}, not Fluent's theme for Button");
        Assert.Contains(window.LiveDetails.PropertyRows, p => p.Name == "Background" && p.Source.Key == ValueSources.Theme);
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Properties) && window.PropertiesWindow.Shown == window.LiveDetails && window.LiveDetails.IsEffectivelyVisible,
            $"Save's details are not in the Properties window beside the tree (shown: {window.DockHost.IsShown(ToolWindowIds.Properties)}, it lists {window.PropertiesWindow.Shown?.GetType().Name})");
        Assert.False(tree.IsVisualAncestorOf(window.LiveDetails), "The Live Visual Tree window still holds the chosen control's details under its tree");
        window.DockHost.Hide(ToolWindowIds.Properties);
        Ui.Click(tree.GetLogicalDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is string tip && tip.StartsWith("Properties", StringComparison.Ordinal)));
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Properties) && window.PropertiesWindow.Shown == window.LiveDetails,
            "The tree's Properties button did not bring the Properties window back with Save's details");

        StyleReport danger = save.Styles.Single(s => s.Selector == "Button.danger");
        Assert.False(danger.Applies, "Button.danger applied to a button without the class");
        Assert.Equal("`.danger` is not in its Classes", danger.WhyNot?.English);
        Assert.Equal(Line("MainWindow.axaml", "Selector=\"Button.danger\""), danger.Place?.Line);
        Assert.Contains(danger.Setters, s => s.Property == "Foreground" && s.State == SetterStates.Inactive);
        StyleReport pressed = save.Styles.Single(s => s.Selector == "Button:pressed");
        Assert.Equal("`:pressed` is not active on it", pressed.WhyNot?.English);

        ElementDetails delete = Choose(window, "Delete");
        Assert.Equal(ValueSources.Local, delete.Properties.Single(p => p.Name == "Background").Source.Key);
        SetterReport themes = delete.Styles.Single(s => s.Kind.Key == StyleKinds.Theme).Setters.Single(s => s.Property == "Background");
        Assert.True(themes is { State: SetterStates.Overridden, By.English: "its local value" }, $"The theme's Background setter was {themes.State} by {themes.By?.English}");

        ElementDetails greeting = Choose(window, "Greeting");
        PropertyValue size = greeting.Properties.Single(p => p.Name == "FontSize");
        Assert.Equal(ValueSources.Style, size.Source.Key);
        Assert.Equal("TextBlock.title (Application.Styles)", size.Detail?.English);
        Assert.Equal((Path.Combine(Folder, "App.axaml"), Line("App.axaml", "Property=\"FontSize\"")), (PathNames.Canonical(size.Place!.File), size.Place.Line));

        // Its link kept as the tree is asked again: a copy of it would lose the click.
        Choose(window, "Delete");
        Button link = window.LiveDetails.GoToSource!;
        Ui.Click(tree.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == AppActions.LiveTreeRefresh));
        Assert.True(window.LiveDetails.GoToSource == link, "Refresh swapped Delete's Go to Source link for a copy, so a click on it pressed as the app answered would do nothing");
        Ui.Click(link);
        string xaml = Path.Combine(Folder, "MainWindow.axaml");
        int deleteLine = Line("MainWindow.axaml", "x:Name=\"Delete\"") - 1;
        Assert.Equal(xaml, window.EditorArea.Active?.Path);
        Assert.Equal(deleteLine, window.EditorArea.CodeEditor.CaretPosition.Line);
        Assert.StartsWith("Button", File.ReadAllLines(xaml)[deleteLine][window.EditorArea.CodeEditor.CaretPosition.Column..], StringComparison.Ordinal);

        window.LiveDetails.ShowPage(LiveTreePage.Styles);
        Ui.Settle();
        Control block = window.LiveDetails.StyleBlocks.First(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == "Button.danger"));
        Ui.Click(block.GetLogicalDescendants().OfType<Button>().First());
        Assert.Equal(xaml, window.EditorArea.Active?.Path);
        Assert.Equal(Line("MainWindow.axaml", "Selector=\"Button.danger\"") - 1, window.EditorArea.CodeEditor.CaretPosition.Line);
        LiveTreeEnglish.SaysNone(window, name => Choose(window, name), "Save", "Delete");

        Ui.Run(window, AppActions.Pause);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, "the app to pause");
        Ui.WaitFor(() => tree.BannerText is not null, "the tree to say the app is paused");
        Assert.Contains("is paused", tree.BannerText, StringComparison.Ordinal);
        Assert.Contains(tree.Rows, r => r.Element.Name == "Delete");
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => tree.BannerText is null, "the tree to be live again once the app runs");

        Box saved = Choose(window, "Save").Layout.InWindow!;
        Box deleting = Choose(window, "Delete").Layout.InWindow!;
        Choose(window, "Greeting");
        Ui.Click(tree.SelectElement);
        Assert.True(tree.SelectElement.IsChecked, "Select Element did not stay on");
        // Inside Save's border, short of its text: the button's own presenter, a part of its template.
        Ui.TypeToDebugged(window, $"click {saved.X + 3},{saved.Y + 3}");
        Ui.WaitFor(() => tree.SelectElement.IsChecked == false && window.LiveDetails.Details?.TemplatedParent == "Button#Save",
            "the control clicked in the app to be chosen in the tree", TimeSpan.FromSeconds(30));
        Assert.Equal("ContentPresenter", window.LiveDetails.Details!.Type);
        Assert.Contains(window.LiveDetails.Details.Styles, s => s.Kind.Key == StyleKinds.TemplatedParentTheme && s.Selector.StartsWith("Button:pointerover", StringComparison.Ordinal));
        // The parts left out: the one chosen shows its way in all the same, and goes once a control of the app's own is chosen.
        long part = window.LiveDetails.Details.Id;
        Ui.Click(tree.Parts);
        Ui.Settle();
        Assert.True(tree.Parts.IsChecked == true && (tree.Tree.SelectedItem as LiveTreeRow)?.Element.Id == part && window.LiveDetails.Details?.Id == part,
            "Leaving out the template parts let go of the part chosen in the app");
        Choose(window, "Greeting");
        Ui.Click(tree.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == AppActions.LiveTreeRefresh));
        Ui.WaitFor(() => !tree.Rows.Any(r => r.Element.FromTemplate), () => $"no template part in the tree: {string.Join(", ", tree.Rows.Where(r => r.Element.FromTemplate).Select(r => r.Element.Type))}");
        Assert.Contains(tree.Rows, r => r.Element.Name == "Save");
        Ui.Click(tree.Parts);
        // The click that picked reached nothing in the app: one after it, on Delete, the app says it tapped, and never Save.
        Ui.TypeToDebugged(window, $"click {deleting.X + 3},{deleting.Y + 3}");
        Ui.WaitFor(() => Console(window).Contains("Tapped Delete", StringComparison.Ordinal), () => $"the app to say the click after the pick tapped Delete ({Console(window)})",
            TimeSpan.FromSeconds(30));
        Assert.False(Console(window).Contains("Tapped Save", StringComparison.Ordinal), $"The click that picked Save tapped it in the app too: {Console(window)}");
    }

    /// <summary>The app's XAML compiler counts lines as an XML reader does, ending one at a lone '\r' and at no U+0085, U+2028
    /// or U+2029, so below a lone '\r' in the window's tag and a comment holding all four before Delete on Delete's own line,
    /// the places the app reports run two lines ahead of the editor's at Delete and one at the danger style: the details name
    /// each at its own line, the theme's setter the style overrides on Delete names it there too, and Go to Source lands on
    /// it.</summary>
    private void Below_line_breaks_only_an_xml_reader_counts_the_details_name_and_go_to_each_place_at_the_editors_line()
    {
        string xaml = Path.Combine(Folder, "MainWindow.axaml");
        string text = File.ReadAllText(xaml)
            .Replace("Title=\"Live Tree App\" Width", "Title=\"Live Tree App\"\r        Width", StringComparison.Ordinal)
            .Replace("<Button x:Name=\"Delete\"", $"<!-- Pasted:{(char)0x2028}a{(char)0x2029}b{(char)0x85}c\rd --> <Button x:Name=\"Delete\" Classes=\"danger\"", StringComparison.Ordinal);
        File.WriteAllText(xaml, text);
        (int delete, int button) = EditorPlace(text, "Button x:Name=\"Delete\"");
        int danger = EditorPlace(text, "Selector=\"Button.danger\"").Line;

        MainWindow window = Debugged();
        LiveTreeView tree = window.LiveTree;
        ElementDetails details = Choose(window, "Delete");
        // The app reports XamlIl's place: past both lone '\r's, at the column after the comment's.
        SourcePlace reported = Ui.Await(window.LiveApp!.DetailsAsync(details.Id), "Delete's details as the app reports them").Source!;
        int named = text.IndexOf("Button x:Name=\"Delete\"", StringComparison.Ordinal);
        Assert.Equal((delete + 3, named - text.LastIndexOf('\r', named)), (reported.Line, reported.Column));
        Assert.Equal((delete + 1, button + 1), (details.Source?.Line, details.Source?.Column));
        Assert.Equal($"MainWindow.axaml:{delete + 1}", (window.LiveDetails.GoToSource?.Content as TextBlock)?.Text);
        Assert.Equal(danger + 1, details.Styles.Single(s => s.Selector == "Button.danger").Place?.Line);

        Ui.Click(window.LiveDetails.GoToSource!);
        Assert.Equal(xaml, window.EditorArea.Active?.Path);
        Assert.Equal(new TextPosition(delete, button), window.EditorArea.CodeEditor.CaretPosition);
        window.LiveDetails.ShowPage(LiveTreePage.Styles);
        Ui.Settle();
        Control block = window.LiveDetails.StyleBlocks.First(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == "Button.danger"));
        Button link = block.GetLogicalDescendants().OfType<Button>().First();
        Assert.Equal($"MainWindow.axaml:{danger + 1}", (link.Content as TextBlock)?.Text);
        // The button's theme's Foreground, which the danger style overrides, names that style where the editor has it.
        Assert.Contains(window.LiveDetails.StyleBlocks.SelectMany(b => b.GetLogicalDescendants().OfType<TextBlock>()),
            t => t.Text == $"overridden by Button.danger (MainWindow.axaml:{danger + 1})");
        Ui.Click(link);
        Assert.Equal(danger, window.EditorArea.CodeEditor.CaretPosition.Line);

        Stop(window);
        window.Close();
    }

    /// <summary>What a person types into a password box in the app shows in its details as the box shows it, a dot for
    /// each character, in its Text and in the Text of the presenter inside it, and nowhere in clear: the Live Visual Tree
    /// gives its properties to whoever looks, an agent among them.</summary>
    private static void A_password_boxs_typed_text_shows_in_its_details_as_the_box_shows_it(MainWindow window)
    {
        const string Typed = "hunter2";
        string dots = $"\"{new string('•', Typed.Length)}\"";
        LiveTreeView tree = window.LiveTree;
        Box pin = Choose(window, "Pin").Layout.InWindow!;
        Ui.TypeToDebugged(window, $"click {pin.X + 5},{pin.Y + 5}");
        Ui.TypeToDebugged(window, $"type {Typed}");
        // Chosen again, and again, until the details asked show what was typed.
        Ui.WaitFor(() =>
        {
            if (window.LiveDetails.Details is { Name: "Pin" } shown && shown.Properties.Single(p => p.Name == "Text").Value is not ("\"\"" or "(null)"))
            {
                return true;
            }
            tree.Tree.SelectedItem = tree.Rows.First(r => r.Element.Name == (window.LiveDetails.Details?.Name == "Pin" ? "Delete" : "Pin"));
            return false;
        }, () => $"Pin's details to show the text typed into it, not {window.LiveDetails.Details?.Properties.SingleOrDefault(p => p.Name == "Text")?.Value}");
        ElementDetails box = window.LiveDetails.Details!;
        Ui.Click(tree.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == AppActions.LiveTreeRefresh));
        Ui.Settle();
        Assert.True(tree.Rows.First(r => r.Element.Name == "Pin").Says is null, "The password box's row says something of what was typed into it");
        Assert.Equal(dots, box.Properties.Single(p => p.Name == "Text").Value);
        Assert.True(!box.Properties.Any(p => p.Value.Contains(Typed, StringComparison.Ordinal)),
            $"The password box's details show what was typed: {string.Join(", ", box.Properties.Where(p => p.Value.Contains(Typed, StringComparison.Ordinal)).Select(p => p.Name))}");

        Element presenter = Find(Ui.Await(window.LiveApp!.TreeAsync(), "the app's tree").Roots, "PART_TextPresenter")
            ?? throw new InvalidOperationException("The password box's template has no PART_TextPresenter");
        ElementDetails inside = Ui.Await(window.LiveApp!.DetailsAsync(presenter.Id), "the presenter's details");
        Assert.Equal(dots, inside.Properties.Single(p => p.Name == "Text").Value);
        Assert.True(!inside.Properties.Any(p => p.Value.Contains(Typed, StringComparison.Ordinal)), "The password box's presenter's details show what was typed");
        Stop(window);
        Assert.Empty(tree.Rows);
        Assert.True(window.PropertiesWindow.Shown is null, $"The Properties window still lists {window.PropertiesWindow.Shown?.GetType().Name} once the app ended");

        static Element? Find(IEnumerable<Element> elements, string name) =>
            elements.Select(e => e.Name == name ? e : Find(e.Children, name)).FirstOrDefault(e => e is not null);
    }

    /// <summary>An app Run started: the window does not come by itself, and the app is asked nothing till the person opens it;
    /// then it shows the app's controls and what they say, that Run started it, and Debug, Break When Value Changes greyed for
    /// want of the debugger. Hidden, it asks no more. Debug there ends the run and debugs the app, its tree followed under the
    /// debugger; a run of dotnet watch, whose app carries no inspector, is named in the tree's place, offered to Debug too.</summary>
    private void An_app_started_with_run_shows_its_tree_once_the_window_is_opened_and_debug_starts_it_again_from_there()
    {
        string trace = Path.Combine(TestFolders.Create("run-trace-"), "trace.txt");
        string? was = Environment.GetEnvironmentVariable(Wire.TraceVariable);
        MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
        try
        {
            Environment.SetEnvironmentVariable(Wire.TraceVariable, trace);
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, () => $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            Ui.Settle();
            Assert.False(window.DockHost.IsShown(ToolWindowIds.LiveTree), "The Live Visual Tree opened by itself for an app started with Run");
            Assert.Empty(Asked());

            window.DockHost.Show(ToolWindowIds.LiveTree);
            LiveTreeView tree = window.LiveTree;
            Ui.WaitFor(() => tree.Rows.FirstOrDefault(r => r.Element.Name == "Delete")?.Says == "Delete", () => $"the app's tree once the window is opened ({window.LiveApp?.State} {window.LiveApp?.Problem})");
            Assert.True(tree.BannerText == LiveTreeWords.StartedWithRun(window.LiveApp!.Name).Shown && tree.DebugLink is not null, $"Over the tree of an app started with Run it says {tree.BannerText}");
            Assert.Equal(window.LiveApp.Name, tree.StatusLine.Split(' ')[0]);
            Choose(window, "Save");
            Assert.Equal(LiveTreeWords.BreakNeedsDebugger.English, window.LiveDetails.WhyNotBreak!()?.English);

            window.DockHost.Hide(ToolWindowIds.LiveTree);
            Ui.Settle();
            int hidden = Asked().Length;
            Ui.Hold(TimeSpan.FromSeconds(1), "the app a moment in which a hidden window might ask it something");
            Assert.True(Asked().Length == hidden, $"The hidden window asked the app: {string.Join("; ", Asked()[hidden..])}");

            window.DockHost.Show(ToolWindowIds.LiveTree);
            LiveApp ran = window.Session.RunApp!;
            Ui.Click(tree.DebugLink!);
            Ui.WaitFor(() => window.Debugger.IsDebugging && window.LiveApp is { State: LiveAppState.Connected } debugged && debugged != ran && tree.Rows.Any(r => r.Element.Name == "Delete"),
                () => $"the app debugged from the tree ({window.Status})", TimeSpan.FromMinutes(4));
            Assert.True(ran.State == LiveAppState.Ended && !window.IsRunning, "The app Run started runs on beside the one debugged");
            Assert.True(tree.BannerText is null && tree.DebugLink is null, $"Over the debugged app's tree it still says {tree.BannerText}");
            Stop(window);

            window.Session.InspectedRun(window.Session.RunPlan!, hotReload: true);
            Ui.Settle();
            Assert.Equal(LiveTreeWords.RunsUnderWatch(window.Session.RunPlan!.Name).Shown, tree.PlaceholderText);
            window.Session.WatchedEnded();
            Ui.Settle();
            Assert.NotEqual(LiveTreeWords.RunsUnderWatch(window.Session.RunPlan.Name).Shown, tree.PlaceholderText);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Wire.TraceVariable, was);
            window.Close();
        }

        // Read while the app writes on in it, which Windows lets only a reader sharing it do.
        string Traced()
        {
            using StreamReader read = new(new FileStream(trace, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            return read.ReadToEnd();
        }

        // What the inspector was asked of the tree, a line each.
        string[] Asked() => !File.Exists(trace) ? [] : [.. Traced().Split('\n').Where(line => line.Contains($"] {Wire.Tree} ", StringComparison.Ordinal)
            || line.Contains($"] {Wire.Says} ", StringComparison.Ordinal) || line.Contains($"] {Wire.Details} ", StringComparison.Ordinal) || line.Contains($"] {Wire.Values} ", StringComparison.Ordinal))];
    }

    /// <summary>An inspector's socket whose path is past what a Unix socket's address holds leaves the app running without
    /// the inspector: the Live Visual Tree says why it has no tree, the app's own output says the inspector is not in it,
    /// and the app runs on.</summary>
    private void An_inspector_socket_past_what_a_sockets_address_holds_leaves_the_app_running_and_the_tree_saying_why()
    {
        string sockets = Directory.CreateDirectory(Path.Combine(TestFolders.Create("sockets-"), new string('s', 120))).FullName;
        LiveApp.SocketsIn = sockets;
        try
        {
            MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
            Ui.Launched(window, window.DebugAsync(), "the app to build and start under the debugger", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.LiveApp is { State: LiveAppState.Refused }, () => $"the app's inspector refused for its socket's path, not {window.LiveApp?.State}");
            Assert.Contains("a Unix socket's address holds", window.LiveApp!.Problem?.English, StringComparison.Ordinal);
            Ui.WaitFor(() => window.LiveTree.PlaceholderText?.Contains("runs uninspected", StringComparison.Ordinal) == true,
                () => $"the Live Visual Tree saying why it has no tree, where it says {window.LiveTree.PlaceholderText}");
            Ui.WaitFor(() => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("Passenger's inspector is not in this app", StringComparison.Ordinal),
                () => $"the app's own output saying the inspector is not in it: {window.BottomPanel.Debug.Console.Document.Snapshot}", TimeSpan.FromMinutes(1));
            Ui.Hold(TimeSpan.FromSeconds(2), "the app a moment to run on past its start");
            Assert.True(window.Debugger.Session is { State: DebugState.Running }, $"The app did not run on without its inspector: {window.Debugger.Session?.State} ({window.Status})");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugging to end");
            window.Close();
        }
        finally
        {
            LiveApp.SocketsIn = null;
            TestFolders.Delete(Path.GetDirectoryName(sockets)!);
        }
    }

    /// <summary>The folder opened in a window and its app launched by Debug, its tree shown.</summary>
    private MainWindow Debugged()
    {
        MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
        Ui.Launched(window, window.DebugAsync(), "the app to build and start under the debugger", TimeSpan.FromMinutes(4));
        Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Delete"),
            $"the Live Visual Tree to show the app's window ({window.LiveApp?.State} {window.LiveApp?.Problem})", TimeSpan.FromMinutes(2));
        return window;
    }

    /// <summary>Chooses the element of a name in the tree, as a click on its row does, and waits for its details.</summary>
    private static ElementDetails Choose(MainWindow window, string name)
    {
        LiveTreeView tree = window.LiveTree;
        tree.Tree.SelectedItem = tree.Rows.First(r => r.Element.Name == name);
        Ui.WaitFor(() => window.LiveDetails.Details?.Name == name, $"{name}'s details");
        return window.LiveDetails.Details!;
    }

    /// <summary>What the Debug window's console holds of the app's output, all it has heard written in.</summary>
    private static string Console(MainWindow window)
    {
        window.BottomPanel.Debug.Console.Flush();
        return window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
    }

    private static void Stop(MainWindow window)
    {
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugging to end");
        Ui.WaitFor(() => window.LiveApp?.State == LiveAppState.Ended, "the app's inspector to end with it");
    }

    /// <summary>Where (line and column from zero) some text begins in a text as the editor counts lines, at each '\n' alone.</summary>
    private static (int Line, int Column) EditorPlace(string text, string find)
    {
        int at = text.IndexOf(find, StringComparison.Ordinal);
        return (text.AsSpan(0, at).Count('\n'), at - text.LastIndexOf('\n', at) - 1);
    }

    /// <summary>The line (from one) of a file of the app holding some text, so a test names what it means rather than a number.</summary>
    private int Line(string file, string text) => Array.FindIndex(File.ReadAllLines(Path.Combine(Folder, file)), l => l.Contains(text, StringComparison.Ordinal)) + 1;

    /// <summary>tests/Debuggees/LiveTreeApp in a folder of its own, restored once for the class's tests.</summary>
    public sealed class LiveTreeProject : SharedProject
    {
        public LiveTreeProject()
            : base("livetree-")
        {
            AvaloniaApp.Debuggee(Folder, "LiveTreeApp");
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public override ValueTask InitializeAsync() => new(PrepareAsync(byRealPath: true));
    }
}
