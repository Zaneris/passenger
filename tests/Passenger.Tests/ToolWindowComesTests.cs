using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.State;
using Passenger.App.ToolWindows;

namespace Passenger.Tests;

/// <summary>The tool windows' bar has the icons used all day, and the others come when used (#3779): what a new person's
/// window has in a plain C# project; what brings each other window, hidden and without the keys, and has it stay until the
/// person closes it; and what a layout an earlier version kept becomes.</summary>
public sealed class ToolWindowComesTests
{
    /// <summary>The left stripe of a plain C# project from its top, and the right one's.</summary>
    private static readonly string[] Always =
    [
        ToolWindowIds.Explorer, ToolWindowIds.Commit, ToolWindowIds.Structure, ToolWindowIds.Run, ToolWindowIds.Debug, ToolWindowIds.Tests,
        ToolWindowIds.Build, ToolWindowIds.Problems, ToolWindowIds.Git, ToolWindowIds.Terminal, ToolWindowIds.NuGet,
    ];

    [AvaloniaFact]
    public void The_bar_has_the_windows_used_all_day_and_the_others_come_when_used()
    {
        Flow.StepApart<ToolWindowComesTests>("a new person's window has eleven icons on the left of a plain C# project and More below them", t => t.A_new_persons_window_has_eleven_icons_on_the_left_and_More_below_them());
        Flow.StepApart<ToolWindowComesTests>("a bookmark and a compose file bring their windows for their folder alone, and one closed stays off", t => t.A_bookmark_and_a_compose_file_bring_their_windows_for_their_folder_alone());
        Flow.StepApart<ToolWindowComesTests>("a window shown comes above the ones always there and stays through a restart until it is closed", t => t.A_window_shown_comes_above_the_ones_always_there_and_stays_through_a_restart_until_it_is_closed());
        Flow.StepApart<ToolWindowComesTests>("each tab of Code Quality is opened by its action, and the map has half the window", t => t.Each_tab_of_Code_Quality_is_opened_by_its_action());
        Flow.StepApart<ToolWindowComesTests>("More's tip points the others out once, in a window a person sees, until a key", t => t.Mores_tip_points_the_others_out_once());
    }

    /// <summary>Every list of the tool windows is <see cref="ToolWindowRows"/>', in one order, with one meaning of a tick.</summary>
    [Fact]
    public void No_list_of_the_tool_windows_is_made_apart_from_the_one_maker_of_their_rows()
    {
        List<string> apart = SourceFiles.Lines(@"(\.Windows|\bServed|OnStripes)\b.*OrderBy\(.*\.Title\b|(ListMenus\.(Item|Toggle|Keyed)|new ListedItem|new MenuItem)\((w|window|tool|toolWindow|shown)\.Title\b",
            ["src/Passenger.App/"], ["src/Passenger.App/Docking/ToolWindowRows.cs"]);
        Assert.True(apart.Count == 0, $"A list of the tool windows is made apart from ToolWindowRows, so it can differ from the others:\n{string.Join("\n", apart)}");
    }

    /// <summary>A layout 0.5.10 kept, as it wrote one: with nothing placed nor closed by hand the bar is this version's, what was
    /// open and every size as they were; with anything placed or closed, or from before the file said so, all of it stands,
    /// and What's New has the button that lays the default.</summary>
    [AvaloniaFact]
    public void A_layout_an_earlier_version_kept_has_the_new_bar_where_the_person_never_arranged_it_and_stands_whole_where_they_did() =>
        Cases.Each([
            new Kept("untouched", _ => { }, BarNow: true, []),
            new Kept("the Terminal left open", l => { Of(l, "terminal")["shown"] = true; Of(l, "terminal")["openedByHand"] = true; }, BarNow: true, [ToolWindowIds.Terminal]),
            new Kept("Bookmarks left open", l => { Of(l, "bookmarks")["shown"] = true; Of(l, "bookmarks")["openedByHand"] = true; }, BarNow: true, [ToolWindowIds.Bookmarks]),
            new Kept("a panel resized", l => l["leftWidth"] = 412.0, BarNow: true, []),
            new Kept("the Dependency Map left open among the editors", l => { Of(l, "dependencyMap")["shown"] = true; Of(l, "dependencyMap")["openedByHand"] = true; }, BarNow: true, [ToolWindowIds.CodeQuality]),
            new Kept("the Terminal moved to the right", l => { Of(l, "terminal")["anchor"] = "RightBottom"; Of(l, "terminal")["order"] = 1; Of(l, "terminal")["placedByHand"] = true; }, BarNow: false, []),
            new Kept("Bookmarks taken off the bar", l => { Of(l, "bookmarks")["closed"] = true; Of(l, "bookmarks")["closedByHand"] = true; }, BarNow: false, []),
            new Kept("from before a layout said what was done by hand", l =>
            {
                foreach (JsonObject each in l["windows"]!.AsObject().Select(w => w.Value!.AsObject()))
                {
                    each.Remove("placedByHand");
                    each.Remove("openedByHand");
                    each.Remove("closedByHand");
                }
            }, BarNow: false, []),
        ], kept =>
        {
            string state = TestFolders.Create("kept-0510-");
            JsonObject layout = Layout0510();
            kept.Change(layout);
            File.WriteAllText(Path.Combine(state, "layout.json"), layout.ToJsonString(new() { WriteIndented = true }));
            MainWindow window = Opened(state);
            try
            {
                DockHost dock = window.DockHost;
                string[] open = [.. dock.Windows.Where(w => dock.IsShown(w.Id)).Select(w => w.Id).Order(StringComparer.Ordinal)];
                DockLayout stands = dock.Capture();
                Assert.Equal(kept.Open.Append(ToolWindowIds.Explorer).Order(StringComparer.Ordinal), open);
                Assert.Equal(((double)layout["leftWidth"]!, 300, 280), (stands.LeftWidth, stands.RightWidth, stands.BottomHeight));
                string[] icons = Icons(window, right: false);
                if (kept.BarNow)
                {
                    string[] wanted = [.. Always.Concat(kept.Open.Where(id => !Always.Contains(id)))];
                    Assert.Equal(wanted.Order(StringComparer.Ordinal), icons.Order(StringComparer.Ordinal));
                    Assert.Equal(Always, icons.Where(Always.Contains));
                }
                else
                {
                    string[] whole = [ToolWindowIds.Modules, ToolWindowIds.Profiler, ToolWindowIds.Containers, ToolWindowIds.CodeQuality, ToolWindowIds.LocalHistory, ToolWindowIds.Find];
                    Assert.True(!whole.Except(icons).Any(), $"The bar of a layout {kept.Name} lost {string.Join(", ", whole.Except(icons))}");
                    Assert.Equal((string)Of(layout, "terminal")["anchor"]!, dock[ToolWindowIds.Terminal].Anchor.ToString());
                    Assert.Equal((bool)Of(layout, "bookmarks")["closed"]!, dock[ToolWindowIds.Bookmarks].IsClosed);
                    // Code Clones stood fourteenth of the bottom's, after Containers: Code Quality has its place.
                    Assert.Equal(ToolWindowIds.CodeQuality, icons[Array.IndexOf(icons, ToolWindowIds.Containers) + 1]);
                }
                Assert.Equal(!kept.BarNow, dock.KeepsEarlierBar);
                Assert.Null(window.ShowWhatsNew());
                Ui.Settle();
                Assert.Equal(kept.BarNow ? null : ActionTitles.RestoreDefaultLayout.Shown, window.EditorArea.ActiveGroup.BannerLink);
                if (!kept.BarNow)
                {
                    Ui.Click(window.EditorArea.ActiveGroup.BannerLinkControl);
                    Ui.Settle();
                    Assert.Equal(Always, Icons(window, right: false));
                    Assert.Null(window.EditorArea.ActiveGroup.BannerLink);
                }
                string[] left = Icons(window, right: false);
                window.Close();
                Ui.Settle();
                window = Opened(state);
                Assert.Equal(left, Icons(window, right: false));
                Assert.False(window.DockHost.KeepsEarlierBar, "The bar laid at the first start is an earlier version's again at the next");
            }
            finally
            {
                window.Close();
                TestFolders.Delete(state);
            }
        }, kept => kept.Name);

    private sealed record Kept(string Name, Action<JsonObject> Change, bool BarNow, string[] Open);

    private static JsonObject Of(JsonObject layout, string id) => layout["windows"]![id]!.AsObject();

    /// <summary>layout.json as 0.5.10 wrote it on closing a window nobody arranged.</summary>
    private static JsonObject Layout0510()
    {
        (string Anchor, string[] Ids)[] places =
        [
            ("LeftTop", ["explorer", "commit"]),
            ("LeftBottom", ["structure", "bookmarks", "toolbox"]),
            ("RightTop", ["liveTree", "game", "endpoints", "stepLibrary", "coverage", "database", "hierarchy", "syntaxTree", "ilViewer"]),
            ("RightBottom", ["properties"]),
            ("BottomLeft", ["run", "debug", "modules", "aspire", "tests", "build", "problems", "git", "terminal", "nuget", "profiler", "migrations", "containers",
                "clones", "codeMetrics", "dependencyMap", "localHistory", "find"]),
            ("BottomRight", ["requests"]),
        ];
        JsonObject windows = [];
        foreach ((string anchor, string[] ids) in places)
        {
            for (int order = 0; order < ids.Length; order++)
            {
                windows[ids[order]] = new JsonObject
                {
                    ["anchor"] = anchor,
                    ["order"] = order,
                    ["shown"] = ids[order] == "explorer",
                    ["mode"] = ids[order] == "dependencyMap" ? "Editor" : "Docked",
                    ["bounds"] = null,
                    ["closed"] = false,
                    ["offered"] = false,
                    ["placedByHand"] = false,
                    ["openedByHand"] = false,
                    ["closedByHand"] = false,
                };
            }
        }
        return new JsonObject { ["version"] = 1, ["windows"] = windows, ["leftWidth"] = 300.0, ["rightWidth"] = 300.0, ["bottomHeight"] = 280.0, ["wide"] = null };
    }

    private void A_new_persons_window_has_eleven_icons_on_the_left_and_More_below_them()
    {
        string folder = Project();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Assert.Equal(Always, Icons(window, right: false));
            Assert.Equal([ToolWindowIds.Database], Icons(window, right: true));
            ToggleButton more = More(window);
            double last = Ui.Centre(Icon(window, ToolWindowIds.NuGet)!, window).Y;
            Assert.True(Ui.Centre(more, window).Y > last, "More Tool Windows stands above NuGet, not at the bar's foot");

            // From the keyboard: its action opens it with the keys on its first row, each row heard by its window's name.
            Assert.True(window.Perform(AppActions.MoreToolWindows));
            Ui.Settle();
            MenuItem[] rows = [.. window.DockHost.WindowsMenu!.Items.OfType<MenuItem>()];
            Assert.True(rows[0].IsFocused, "More Tool Windows, opened by its action, left the keys elsewhere");
            MenuItem history = rows.Single(r => MenuChoice.NameOf(r) == ToolWindowTitles.LocalHistory.Shown);
            Assert.Equal((ToolWindowTitles.LocalHistory.Shown, ToolWindowPurposes.LocalHistory.Shown),
                (Avalonia.Automation.AutomationProperties.GetName(history), Avalonia.Automation.AutomationProperties.GetHelpText(history)));
            Ui.Choose(window.DockHost.WindowsMenu, ToolWindowTitles.LocalHistory.English);
            Assert.True(window.DockHost.IsShown(ToolWindowIds.LocalHistory) && Icon(window, ToolWindowIds.LocalHistory) is not null, "Local History, chosen in More Tool Windows, did not open with its icon");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    private void A_bookmark_and_a_compose_file_bring_their_windows_for_their_folder_alone()
    {
        string folder = Project();
        string other = Project();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            DockHost dock = window.DockHost;
            window.OpenFile(Path.Combine(folder, "Hello", "Program.cs"));
            window.EditorArea.CodeEditor.Focus();
            Ui.Settle();
            Assert.True(window.Perform(AppActions.ToggleBookmark));
            Ui.Settle();
            Assert.True(Icon(window, ToolWindowIds.Bookmarks) is not null && !dock.IsShown(ToolWindowIds.Bookmarks) && window.EditorArea.CodeEditor.IsKeyboardFocusWithin,
                $"A first bookmark brought Bookmarks' icon {Icon(window, ToolWindowIds.Bookmarks) is not null}, open {dock.IsShown(ToolWindowIds.Bookmarks)}, the keys in the editor {window.EditorArea.CodeEditor.IsKeyboardFocusWithin}");
            TestFolders.Write(folder, "compose.yaml", "services:\n  db:\n    image: postgres\n");
            Ui.WaitFor(() => Icon(window, ToolWindowIds.Containers) is not null, "Containers' icon once a compose file came");
            // Opened here, it is this folder's all the same.
            dock.Show(ToolWindowIds.Containers);
            Ui.Settle();
            Assert.True(dock.Capture().Windows[ToolWindowIds.Containers] is { Closed: true, Came: false }, "Containers, there for the folder's compose file, is kept in the person's layout as come");

            window.OpenFolder(other);
            Ui.Settle();
            Assert.Equal(Always, Icons(window, right: false));
            Assert.False(dock.IsShown(ToolWindowIds.Containers), "Containers, there for another folder's compose file, shows in one that has none");

            window.OpenFolder(folder);
            Ui.WaitFor(() => Icon(window, ToolWindowIds.Containers) is not null, "Containers' icon in the folder with the compose file again");
            dock.SetOnStripe(ToolWindowIds.Containers, false);
            File.Delete(Path.Combine(folder, "compose.yaml"));
            TestFolders.Write(folder, "Dockerfile", "FROM scratch\n");
            Ui.WaitFor(() => window.FileIndex.Files.Contains("Dockerfile"), "the Dockerfile in the folder's index");
            Ui.Settle();
            Assert.True(Icon(window, ToolWindowIds.Containers) is null, "Containers, closed by the person, came back by itself");
            Assert.True(window.Perform(AppActions.ShowContainers));
            Ui.Settle();
            Assert.True(Icon(window, ToolWindowIds.Containers) is not null && dock.IsShown(ToolWindowIds.Containers), "Containers' own action did not bring it back");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
            TestFolders.Delete(other);
        }
    }

    private void A_window_shown_comes_above_the_ones_always_there_and_stays_through_a_restart_until_it_is_closed()
    {
        string state = TestFolders.Create("comes-");
        MainWindow window = Opened(state);
        try
        {
            DockHost dock = window.DockHost;
            double[] stood = [.. Always.Select(id => Ui.Centre(Icon(window, id)!, window).Y)];
            dock.Show(ToolWindowIds.Find);
            dock.Hide(ToolWindowIds.Find);
            Ui.Settle();
            Assert.True(Icon(window, ToolWindowIds.Find) is { } find && Ui.Centre(find, window).Y < Ui.Centre(Icon(window, ToolWindowIds.Run)!, window).Y,
                $"Find, shown once and hidden, stands in [{string.Join(", ", Icons(window, right: false))}], not above Run");
            Assert.Equal(stood, Always.Select(id => Ui.Centre(Icon(window, id)!, window).Y));
            window.Close();
            Ui.Settle();

            window = Opened(state);
            dock = window.DockHost;
            Assert.True(Icon(window, ToolWindowIds.Find) is not null, "Find's icon, come before, was gone at the next start");
            dock.SetOnStripe(ToolWindowIds.Find, false);
            Ui.Settle();
            Assert.Equal(Always, Icons(window, right: false));
        }
        finally
        {
            window.Close();
            TestFolders.Delete(state);
        }
    }

    private void Each_tab_of_Code_Quality_is_opened_by_its_action()
    {
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        try
        {
            DockHost dock = window.DockHost;
            Assert.True(window.Perform(AppActions.ShowCodeMetrics));
            Ui.Settle();
            Assert.True(dock.IsShown(ToolWindowIds.CodeQuality) && window.CodeMetricsWindow.IsEffectivelyVisible && !window.ClonesWindow.IsEffectivelyVisible,
                "Code Metrics' action did not open its tab of Code Quality");
            double high = dock.RowDefinitions[2].ActualHeight;
            window.ShowCodeQuality(CodeQualityTab.Map);
            Ui.Settle();
            Assert.True(window.DependencyMapWindow.IsEffectivelyVisible && !window.CodeMetricsWindow.IsEffectivelyVisible && dock.RowDefinitions[2].ActualHeight > high,
                $"The Dependency Map has {dock.RowDefinitions[2].ActualHeight} of the window's height, where Code Metrics had {high}");
            dock.SetMode(dock[ToolWindowIds.CodeQuality], ToolMode.Editor);
            Ui.Settle();
            Assert.True(window.EditorArea.Active?.Tool?.Window.Id == ToolWindowIds.CodeQuality && window.DependencyMapWindow.IsEffectivelyVisible,
                "Code Quality put among the editors does not show the map there");
            window.ShowCodeQuality(CodeQualityTab.Clones);
            Ui.Settle();
            Assert.True(window.ClonesWindow.IsEffectivelyVisible && !window.DependencyMapWindow.IsEffectivelyVisible, "Clones is not the tab shown once asked for");
        }
        finally
        {
            window.Close();
        }
    }

    private void Mores_tip_points_the_others_out_once()
    {
        string state = TestFolders.Create("points-");
        string folder = Project();
        try
        {
            foreach ((bool unseen, bool points) in ((bool, bool)[])[(true, false), (false, true), (false, false)])
            {
                MainWindow window = Opened(state, unseen);
                try
                {
                    window.OpenFolder(folder);
                    Ui.Settle();
                    ToggleButton more = More(window);
                    Assert.True(ToolTip.GetIsOpen(more) == points && Equals(ToolTip.GetTip(more), points ? DockingWords.MoreAreHere.Shown : DockingWords.MoreToolWindows.Shown),
                        $"In a window {(unseen ? "nobody sees" : "a person sees")} More's tip is open {ToolTip.GetIsOpen(more)} saying {ToolTip.GetTip(more)}");
                    if (points)
                    {
                        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                        Ui.Settle();
                        Assert.True(!ToolTip.GetIsOpen(more) && Equals(ToolTip.GetTip(more), DockingWords.MoreToolWindows.Shown), "More's tip stayed open, or keeps its words, after a key");
                    }
                }
                finally
                {
                    window.Close();
                    Ui.Settle();
                }
            }
        }
        finally
        {
            TestFolders.Delete(state);
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A person's window on the state in a folder, no folder open in it.</summary>
    private static MainWindow Opened(string state, bool unseen = true)
    {
        MainWindow window = new() { Width = 1200, Height = 900, StateFolder = state, StartsLanguageServer = false, Unseen = unseen };
        window.Show();
        window.KeepLayout();
        Ui.Settle();
        return window;
    }

    private static string Project()
    {
        string folder = TestFolders.Create("plain-");
        TestFolders.Write(folder, "Hello/Hello.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Hello/Program.cs", "System.Console.WriteLine(\"Hello\");\n");
        return folder;
    }

    /// <summary>A stripe's icons a person sees, from its top.</summary>
    private static string[] Icons(MainWindow window, bool right) =>
        [.. window.DockHost.GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Tag is string && b.IsEffectivelyVisible)
            .Where(b => Ui.Centre(b, window).X > window.Bounds.Width / 2 == right).OrderBy(b => Ui.Centre(b, window).Y).Select(b => (string)b.Tag!)];

    private static ToggleButton? Icon(MainWindow window, string id) =>
        window.DockHost.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(b => Equals(b.Tag, id) && b.IsEffectivelyVisible);

    private static ToggleButton More(MainWindow window) =>
        window.DockHost.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Tag is null && b.Classes.Contains(StyleClasses.Stripe) && b.IsEffectivelyVisible);
}
