using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Settings;
using Passenger.App.State;

namespace Passenger.Tests;

/// <summary>A theme's default layout as a person meets it: a window on a fresh state opens with the tool windows where the
/// theme docks them, what the person arranged by hand stays at the next start and under any theme worn since, wherever a
/// default would put it, Restore Default Layout goes back to the theme's, and windows standing where a theme put them follow
/// the next theme chosen.</summary>
[SameOnEverySystem]
public sealed class ThemeDefaultLayoutTests : IDisposable
{
    private readonly string folder = TestFolders.Create("theme-layout-");
    private readonly string settings = TestFolders.Create("theme-layout-settings-");

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    [AvaloniaFact]
    public void A_themes_layout_opens_on_a_fresh_state_a_persons_own_wins_and_Restore_Default_Layout_goes_back_to_the_themes()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        string name = $"Layout {Guid.NewGuid():N}";
        string json = $$$"""
            {"format": 1, "name": "{{{name}}}", "layout": {"places": {"rightTop": ["explorer"], "bottomRight": ["problems", "build"] },
              "open": ["explorer", "problems"], "sizes": {"right": 260, "bottom": 200} } }
            """;
        Assert.Null(KeptThemes.Keep(ThemeSource.Added, false, name, Encoding.UTF8.GetBytes(json)));
        File.WriteAllText(Path.Combine(settings, StateStore.SettingsFile),
            $$"""{ "version": 5, "look": { "source": "{{ThemeSource.Added.Name}}", "name": "{{name}}" } }""");

        MainWindow window = Keeping();
        try
        {
            DockHost dock = window.DockHost;
            Assert.True(Placed(dock, ToolWindowIds.Explorer) == (ToolAnchor.RightTop, 0, true) && Placed(dock, ToolWindowIds.Problems) == (ToolAnchor.BottomRight, 0, true)
                && Placed(dock, ToolWindowIds.Build) == (ToolAnchor.BottomRight, 1, false),
                $"On a fresh state the theme docks the Explorer open at the right and Problems open with Build below, where the window shows {Shown(dock)}");
            Assert.True(Placed(dock, ToolWindowIds.Structure) == (ToolAnchor.LeftBottom, 0, false), $"Structure, which the theme leaves, is not where Passenger puts it: {Shown(dock)}");
            DockLayout sizes = dock.Capture();
            Assert.True((sizes.LeftWidth, sizes.RightWidth, sizes.BottomHeight) == (300, 260, 200),
                $"The areas are {sizes.LeftWidth}, {sizes.RightWidth} and {sizes.BottomHeight} wide and high, where the theme gives the right 260 and the bottom 200, the left Passenger's 300");
            Point explorer = window.ExplorerView.TranslatePoint(default, window) ?? default;
            Point editor = window.EditorArea.TranslatePoint(new Point(window.EditorArea.Bounds.Width, 0), window) ?? default;
            Assert.True(explorer.X >= editor.X, $"The Explorer is drawn at {explorer.X}, left of the editor's right edge at {editor.X}");

            dock.Move(dock[ToolWindowIds.Explorer], ToolAnchor.LeftTop);
            Ui.Settle();
        }
        finally
        {
            window.Close();
            Ui.Settle();
        }

        MainWindow again = Keeping();
        try
        {
            DockHost dock = again.DockHost;
            Assert.True(dock[ToolWindowIds.Explorer] is { Anchor: ToolAnchor.LeftTop, IsShown: true } && Placed(dock, ToolWindowIds.Problems) == (ToolAnchor.BottomRight, 0, true),
                $"The person moved the Explorer to the left, which the next start lost to the theme's layout: {Shown(dock)}");

            again.Actions.Run(AppActions.RestoreDefaultLayout);
            Ui.Settle();
            Assert.True(Placed(dock, ToolWindowIds.Explorer) == (ToolAnchor.RightTop, 0, true) && dock.Capture().RightWidth == 260,
                $"Restore Default Layout did not go back to the theme's, the Explorer at the right: {Shown(dock)}");

            again.ApplySettings(again.Settings with { Look = null });
            Ui.Settle();
            Assert.True(Placed(dock, ToolWindowIds.Explorer) == (ToolAnchor.LeftTop, 0, true) && Placed(dock, ToolWindowIds.Problems).Anchor == ToolAnchor.BottomLeft
                && !dock.IsShown(ToolWindowIds.Problems) && dock.Capture().RightWidth == 300,
                $"Tool windows standing where the theme put them did not follow Passenger's own theme, chosen after it: {Shown(dock)}");
        }
        finally
        {
            again.ApplySettings(new AppSettings());
            again.Close();
        }
    }

    /// <summary>Under each theme giving a layout that the tests can wear, every window moved by hand, those the theme moves
    /// put back where Passenger's own default has them, and what the theme opens hidden (#3149): the next start has it all so,
    /// and so has another theme worn and left again. Restore Default Layout then lets every window follow a theme again.</summary>
    [AvaloniaFact]
    public void What_a_person_arranged_by_hand_stays_at_the_next_start_and_through_another_theme_under_every_theme_giving_a_layout() =>
        Cases.Each(Giving(), look =>
        {
            string state = TestFolders.Create("theme-layout-hand-");
            Wears(state, look);
            MainWindow window = Started(state);
            try
            {
                DockHost dock = window.DockHost;
                Ui.WaitFor(() => Themes.LaysChosen, $"{look.Name} to be read from its source");
                Assert.True(Themes.Layout is not null, $"{look.Name} gives no layout as worn");
                Dictionary<string, DockedWindow> themes = dock.Default().Windows;
                window.ApplySettings(window.Settings with { Look = null });
                Dictionary<string, DockedWindow> own = dock.Default().Windows;
                window.ApplySettings(window.Settings with { Look = look });
                ToolAnchor[] places = Enum.GetValues<ToolAnchor>();
                int next = 0;
                foreach (ToolWindow each in dock.Windows.Where(w => w is { Unserved: null, Mode: ToolMode.Docked }).ToList())
                {
                    ToolAnchor there = themes[each.Id].Anchor;
                    dock.Move(each, own[each.Id].Anchor != there ? own[each.Id].Anchor : places.Where(p => p != there).ElementAt(next++ % (places.Length - 1)), 0);
                }
                foreach (ToolWindow shown in dock.Windows.Where(w => w.IsShown).ToList())
                {
                    dock.Hide(shown.Id);
                }
                dock.Show(ToolWindowIds.Bookmarks);
                Ui.Settle();
                string left = Arranged(dock);
                window.Close();

                window = Started(state);
                dock = window.DockHost;
                Ui.WaitFor(() => Themes.LaysChosen, $"{look.Name} to be read at the next start");
                Assert.True(Arranged(dock) == left, $"Under {look.Name}, arranged by hand as\n{left}\nthe next start stands as\n{Arranged(dock)}");
                window.ApplySettings(window.Settings with { Look = null });
                window.ApplySettings(window.Settings with { Look = look });
                Ui.Settle();
                Assert.True(Arranged(dock) == left, $"Arranged by hand under {look.Name} as\n{left}\nwith Passenger's own theme worn and left again it stands as\n{Arranged(dock)}");

                window.Actions.Run(AppActions.RestoreDefaultLayout);
                window.ApplySettings(window.Settings with { Look = null });
                Ui.Settle();
                Assert.True(dock.Windows.Where(w => w.Unserved is null).All(w => w.Anchor == own[w.Id].Anchor),
                    $"Restored to {look.Name}'s layout, the windows do not follow Passenger's own theme, chosen after it: {Arranged(dock)}");
            }
            finally
            {
                window.ApplySettings(new AppSettings());
                window.Close();
                TestFolders.Delete(state);
            }
        }, look => look.Name);

    /// <summary>A start whose theme is fetched, as its copy kept here is gone, stands as the person left it before the theme
    /// comes and after: the Explorer put by hand where Passenger's own default has it, Commit where the theme puts it. So
    /// does one on a layout kept by a version that said nothing of what was put by hand, whose windows the theme placed then
    /// follow the next theme chosen while the Explorer stays (#3149).</summary>
    [AvaloniaFact]
    public void A_start_stands_as_it_was_left_while_its_theme_is_fetched_and_on_a_layout_an_earlier_version_kept()
    {
        SourcedTheme look = SourcedTheme.Repository("Orbit");
        Wears(settings, look);
        MainWindow window = Started(settings);
        try
        {
            Ui.WaitFor(() => Themes.LaysChosen, "Orbit to be read from its source");
            Assert.True(Stands(window, ToolAnchor.RightTop, ToolAnchor.RightTop), $"Orbit docks the Explorer and Structure at the right top, where the window shows {Arranged(window.DockHost)}");
            window.DockHost.Move(window.DockHost[ToolWindowIds.Explorer], ToolAnchor.LeftTop, 0);
            string left = Arranged(window.DockHost);
            window.Close();

            Directory.Delete(Path.GetDirectoryName(KeptThemes.PathOf(ThemeSource.Repository, false, look.Name))!, recursive: true);
            window = Started(settings);
            Assert.False(Themes.LaysChosen, "Orbit was there as the window started, so nothing was fetched");
            Assert.True(Arranged(window.DockHost) == left, $"While Orbit is fetched the start stands as\n{Arranged(window.DockHost)}\nwhere it was left as\n{left}");
            Ui.WaitFor(() => Themes.LaysChosen, "Orbit to be fetched again");
            Ui.Settle();
            Assert.True(Arranged(window.DockHost) == left, $"Once Orbit came the window stands as\n{Arranged(window.DockHost)}\nwhere it was left as\n{left}");
            window.Close();

            string kept = Path.Combine(settings, "layout.json");
            JsonNode layout = JsonNode.Parse(File.ReadAllText(kept))!;
            int told = 0;
            foreach (JsonObject placed in layout["windows"]!.AsObject().Select(w => w.Value!.AsObject()))
            {
                told += ((string[])["placedByHand", "openedByHand", "closedByHand"]).Count(placed.Remove);
            }
            Assert.True(told > 0, $"The layout kept says nothing of what was put by hand:\n{layout}");
            File.WriteAllText(kept, layout.ToJsonString());
            window = Started(settings);
            Ui.Settle();
            Assert.True(Arranged(window.DockHost) == left, $"On a layout an earlier version kept the start stands as\n{Arranged(window.DockHost)}\nwhere it was left as\n{left}");
            window.ApplySettings(window.Settings with { Look = null });
            Ui.Settle();
            Assert.True(Stands(window, ToolAnchor.LeftTop, ToolAnchor.LeftBottom),
                $"With Passenger's own theme chosen after it, the Explorer put by hand at the left top stays and Structure, which Orbit placed, goes back to the left bottom, where the window shows {Arranged(window.DockHost)}");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }

        static bool Stands(MainWindow window, ToolAnchor explorer, ToolAnchor structure) =>
            window.DockHost[ToolWindowIds.Explorer].Anchor == explorer && window.DockHost[ToolWindowIds.Structure].Anchor == structure;
    }

    /// <summary>The looks giving a layout of their own that the tests can wear: the themes Passenger carries, and the
    /// repository's but those laid over a VS Code theme of Open VSX, which the tests do not reach.</summary>
    private static IEnumerable<SourcedTheme> Giving() =>
    [
        .. CarriedThemes.BuiltInNames.Where(n => CarriedThemes.ReadTheme(n).Read?.Layout is not null).Select(SourcedTheme.BuiltIn),
        .. CarriedThemes.ThemeNames.Where(n => CarriedThemes.ReadTheme(n).Read is { Layout: not null, Base.Id: null }).Select(SourcedTheme.Repository),
    ];

    /// <summary>The settings of a state as a person leaves them, wearing a theme.</summary>
    private static void Wears(string state, SourcedTheme look) =>
        File.WriteAllText(Path.Combine(state, StateStore.SettingsFile), $$"""{ "version": 5, "look": { "source": "{{look.Source}}", "name": "{{look.Name}}" } }""");

    /// <summary>The person's window of a process just started on a state, no theme worn before it.</summary>
    private static MainWindow Started(string state)
    {
        Themes.Apply(Application.Current!, null, null);
        Themes.Reload();
        MainWindow window = new() { Width = 1400, Height = 900, StateFolder = state };
        window.KeepState();
        window.Show();
        return window;
    }

    /// <summary>Every window's place, order, View Mode and whether it is open or closed off its stripe, a place a line, and the
    /// areas' sizes.</summary>
    private static string Arranged(DockHost dock)
    {
        DockLayout now = dock.Capture();
        return string.Join("\n", now.Windows.GroupBy(w => w.Value.Anchor).OrderBy(g => g.Key).Select(g =>
            $"{g.Key}: {string.Join(", ", g.OrderBy(w => w.Value.Order).Select(w => $"{w.Key}{(w.Value.Shown ? " open" : "")}{(w.Value.Closed ? " closed" : "")}{(w.Value.Mode == ToolMode.Docked ? "" : $" {w.Value.Mode}")}"))}"))
            + $"\n{now.LeftWidth} {now.RightWidth} {now.BottomHeight}";
    }

    /// <summary>A window that keeps its state, settings and layout in the test's folder, over the test's project.</summary>
    private MainWindow Keeping()
    {
        MainWindow window = new() { Width = 1400, Height = 900, StateFolder = settings };
        window.Show();
        window.KeepSettings();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    private static (ToolAnchor Anchor, int Order, bool Shown) Placed(DockHost dock, string id) => (dock[id].Anchor, dock[id].Order, dock[id].IsShown);

    private static string Shown(DockHost dock) =>
        string.Join(", ", dock.Windows.Where(w => w.IsShown || w.Id is ToolWindowIds.Explorer or ToolWindowIds.Problems or ToolWindowIds.Build)
            .Select(w => $"{w.Id} {w.Anchor} {w.Order}{(w.IsShown ? " open" : "")}"));
}
