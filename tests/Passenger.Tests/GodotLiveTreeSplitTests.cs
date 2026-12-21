using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Godot;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The Live Visual Tree's split with the Properties window under it for a small Godot game: the tree's place as
/// tall as its rows, the node's properties taking the rest, and a split the person dragged kept for Godot games when the
/// window opens again; and with the Game window open where a drawn game takes the right side, the tree, the Game window and
/// the node's properties each in view. Godot runs headless, its user folders the run's; without a Godot 4 .NET build each
/// test skips saying why. Its game runs and is stopped, so run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class GodotLiveTreeSplitTests : IClassFixture<GodotLiveTreeSplitTests.Game>
{
    private readonly Game game;

    public GodotLiveTreeSplitTests(Game game)
    {
        this.game = game;
        Assert.SkipWhen(game.Godot is null || game.Godot.WhyNot is not null, game.Skipped);
        game.Reset();
    }

    private const string Script = """
        using Godot;

        public partial class Main : Node
        {
            [Export]
            public float Speed { get; set; } = 1;

            public override void _Process(double delta)
            {
            }
        }

        """;

    /// <summary>Three nodes: Main, and a player and its label under it.</summary>
    private const string Scene = """
        [gd_scene load_steps=2 format=3]

        [ext_resource type="Script" path="res://Main.cs" id="1"]

        [node name="Main" type="Node"]
        script = ExtResource("1")

        [node name="Player" type="Node2D" parent="."]

        [node name="Tag" type="Label" parent="Player"]
        text = "P1"

        """;

    /// <summary>A game's tree shares its side with the node's properties, or stands beside them under the Game window.</summary>
    [AvaloniaFact]
    public void A_game_tree_stands_with_the_nodes_properties_and_the_game_window_each_in_view()
    {
        Flow.Step(nameof(A_short_game_tree_takes_its_rows_height_the_properties_the_rest_and_a_dragged_split_comes_back),
            A_short_game_tree_takes_its_rows_height_the_properties_the_rest_and_a_dragged_split_comes_back);
        Flow.Step(nameof(With_the_game_window_open_the_tree_comes_under_it_and_the_properties_beside_them_hiding_neither),
            With_the_game_window_open_the_tree_comes_under_it_and_the_properties_beside_them_hiding_neither);
    }

    /// <summary>A three-node game's tree takes no more of its side than its rows' height, the Properties window under it
    /// showing the node chosen the rest; a split dragged lower stays where it was left, and is the split again once the window
    /// opens anew on the same state and runs the game.</summary>
    private void A_short_game_tree_takes_its_rows_height_the_properties_the_rest_and_a_dragged_split_comes_back()
    {
        string settings = TestFolders.Create("live-tree-split-state-");
        try
        {
            double kept;
            MainWindow window = Started(settings);
            try
            {
                LiveTreeView tree = window.LiveTree;
                double rows = tree.Rows.Count * ListRow.Height;
                double room = tree.Bounds.Height + window.PropertiesWindow.Bounds.Height;
                Assert.True(tree.TreePart.Bounds.Height <= rows + 24,
                    $"The tree of {tree.Rows.Count} rows ({rows:0} px) takes {tree.TreePart.Bounds.Height:0} of {room:0} px, leaving the properties cramped under rows of nothing");
                Assert.True(Share(window) < 0.45 && window.LiveDetails.PropertyList.Bounds.Height >= ListRow.Height * 3,
                    $"The Properties window takes {window.PropertiesWindow.Bounds.Height:0} of {room:0} px, its list {window.LiveDetails.PropertyList.Bounds.Height:0}, where it takes what the tree's rows leave");

                double before = tree.Bounds.Height;
                Point from = Centre(window, Splitter(window));
                Ui.Drag(window, from, from + new Point(0, 140));
                Ui.Settle();
                kept = Share(window);
                Assert.True(tree.Bounds.Height >= before + 100,
                    $"The split dragged 140 px lower stands with the tree's window {tree.Bounds.Height:0} px, {before:0} px before, not where it was left");
                Assert.True(window.Perform(AppActions.LiveTreeRefresh), "Refresh Live Visual Tree was refused with the game running");
                Ui.WaitFor(() => tree.Rows.Any(r => r.Element.Name == "Tag"), () => $"the game's nodes read again ({string.Join(", ", tree.Rows.Select(r => r.Element.Name))})");
                Assert.True(Math.Abs(Share(window) - kept) < 0.02, $"The split dragged to {kept:P0} of the side went to {Share(window):P0} ({tree.Bounds.Height:0} px) as the tree was read again");
            }
            finally
            {
                End(window);
            }

            MainWindow again = Started(settings);
            try
            {
                Assert.True(Math.Abs(Share(again) - kept) < 0.02,
                    $"The split dragged to {kept:P0} of the side is {Share(again):P0} once the window opens again and the game runs ({again.LiveTree.Bounds.Height:0} px)");
            }
            finally
            {
                End(again);
            }
        }
        finally
        {
            TestFolders.Delete(settings);
        }
    }

    /// <summary>With the Game window open at the right, as a game drawn there opens it, the game's tree comes under it and the
    /// Properties window, whose place that is, comes in the bottom area's half beside them with the node chosen, its rows
    /// given the room; hidden, the tree's Properties button brings it back there. Moved under the Game window and open there
    /// as the game starts again, it stays, and the tree comes beside it instead.</summary>
    private void With_the_game_window_open_the_tree_comes_under_it_and_the_properties_beside_them_hiding_neither()
    {
        MainWindow window = game.Open(null, languageServer: false, godot: game.Homes);
        try
        {
            DockHost dock = window.DockHost;
            // A headless window draws no game: the Game window is shown as a game drawn in it shows it.
            dock.ShowBehind(ToolWindowIds.Game);
            Run(window);
            InView(window, ToolAnchor.RightBottom, ToolAnchor.BottomRight, "as the game started with the Game window open");
            RowsTakeTheRoom(window);

            dock.Hide(ToolWindowIds.Properties);
            Ui.Click(window.LiveTree.GetLogicalDescendants().OfType<Button>().Single(b => ActionTips.ActionOf(b) == AppActions.ShowProperties));
            InView(window, ToolAnchor.RightBottom, ToolAnchor.BottomRight, "as the tree's Properties button brought the Properties window back");

            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "the game to end");
            dock.Move(dock[ToolWindowIds.Properties], ToolAnchor.RightBottom);
            Run(window);
            InView(window, ToolAnchor.BottomRight, ToolAnchor.RightBottom, "as the game started again with the Properties window open under the Game window");
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>Holds the Game window, the tree and the Properties window with Main's properties each in view, none in
    /// another's place, the tree and the Properties window where the step expects them.</summary>
    private static void InView(MainWindow window, ToolAnchor tree, ToolAnchor properties, string when)
    {
        DockHost dock = window.DockHost;
        string Standing() => string.Join(", ", dock.Windows.Where(w => w.IsShown).Select(w => $"{w.Id} at {w.Anchor}"));
        Ui.WaitFor(() => window.PropertiesWindow.Shown == window.LiveDetails && window.LiveDetails.PropertyRows.Any(p => p.Name == "Speed"),
            () => $"Main's properties in the Properties window {when} (it lists {window.PropertiesWindow.Shown?.GetType().Name}; {Standing()} shown)");
        Assert.True(window.GamePane.IsEffectivelyVisible && dock[ToolWindowIds.Game].Anchor == ToolAnchor.RightTop,
            $"The Game window, where the game is drawn, is out of view {when}: {Standing()} shown");
        Assert.True(window.LiveTree.TreePart.IsEffectivelyVisible && dock[ToolWindowIds.LiveTree].Anchor == tree,
            $"The game's tree is not in view at {tree} {when}, beside the Game window: {Standing()} shown");
        Assert.True(window.LiveDetails.IsEffectivelyVisible && dock[ToolWindowIds.Properties].Anchor == properties,
            $"Main's properties are not in view at {properties} {when}, where a person choosing its node looks for them: {Standing()} shown");
    }

    /// <summary>Holds the Properties window, low in the bottom area, to giving Main's rows its room: its one page shows no tab,
    /// the filter stands on the node's heading line, and each property takes one line, at least six showing whole, twice
    /// the three a heading of two lines, a strip of one tab and a filter line of its own left them.</summary>
    private static void RowsTakeTheRoom(MainWindow window)
    {
        LiveDetailsView details = window.LiveDetails;
        ListBox list = details.PropertyList;
        Ui.WaitFor(() => Whole(list) >= 6,
            () => $"Main's properties to show six rows whole in the Properties window {window.PropertiesWindow.Bounds.Height:0} px tall, its list {list.Bounds.Height:0} px "
                + $"from {list.TranslatePoint(default, window.PropertiesWindow)?.Y:0}, where {Whole(list)} show whole: the room goes to its heading, not the properties a person came for");
        Assert.False(details.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Any(t => t.Classes.Contains(StyleClasses.PanelTab) && t.IsEffectivelyVisible),
            "A Godot node's one page, Properties, shows its tab, which offers nothing to choose and takes a line from its rows");
        TextBox filter = details.PropertyFilter;
        TextBlock type = details.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == details.Details?.Type && t.IsEffectivelyVisible);
        double middle = type.TranslatePoint(new Point(0, type.Bounds.Height / 2), filter)!.Value.Y;
        Assert.True(middle > 0 && middle < filter.Bounds.Height,
            $"The properties' filter stands on a line of its own, {-middle:0} px under the middle of Main's heading, where the window is wide enough to give it the heading's line");

        static int Whole(ListBox list) => list.GetRealizedContainers().Count(row => row.IsEffectivelyVisible && row.TranslatePoint(default, list) is { } at
            && at.Y >= -0.5 && at.Y + row.Bounds.Height <= list.Bounds.Height + 0.5);
    }

    /// <summary>A window keeping its state in a folder of the test's, the game run, its Main node chosen in the Live Visual Tree
    /// with its properties shown in the Properties window.</summary>
    private MainWindow Started(string settings)
    {
        MainWindow window = game.Open(null, languageServer: false, state: settings, keepsLayout: true, godot: game.Homes);
        Run(window);
        return window;
    }

    /// <summary>The game run, its Main node chosen in the Live Visual Tree with its properties shown in the Properties window.</summary>
    private void Run(MainWindow window)
    {
        if (!window.Configurations.Any(c => c.Name == "Spinner on Godot"))
        {
            RunConfiguration generated = Generated(window, "Spinner");
            window.SetConfigurations([generated with { Name = "Spinner on Godot", Generated = false, Arguments = "--headless", Environment = new(game.Homes) }], "Spinner on Godot");
        }
        ILiveTreeSource? before = window.LiveSource;
        Ui.Launched(window, window.RunAsync(), "the game's build and start", TimeSpan.FromMinutes(3));
        LiveTreeView tree = window.LiveTree;
        Ui.WaitFor(() => window.LiveSource is { State: LiveAppState.Connected } now && now != before && tree.Rows.Any(r => r.Element.Name == "Main") && tree.TreePart.IsEffectivelyVisible,
            () => $"the Live Visual Tree to show the game's nodes ({window.LiveSource?.State}; {string.Join(", ", tree.Rows.Select(r => r.Element.Name))})", TimeSpan.FromMinutes(1));
        foreach (string name in (string[])["Main", "Player"])
        {
            if (tree.Rows.First(r => r.Element.Name == name) is { IsExpanded: false } closed)
            {
                tree.Toggle(closed);
            }
        }
        Ui.WaitFor(() => tree.Rows.Any(r => r.Element.Name == "Tag"), () => $"the game's three nodes opened ({string.Join(", ", tree.Rows.Select(r => r.Element.Name))})");
        tree.Tree.SelectedItem = tree.Rows.First(r => r.Element.Name == "Main");
        Ui.WaitFor(() => window.LiveDetails.PropertyRows.Any(p => p.Name == "Speed") && window.PropertiesWindow.Shown == window.LiveDetails && window.LiveDetails.IsEffectivelyVisible,
            () => $"Main's properties in the Properties window ({string.Join(", ", window.LiveDetails.PropertyRows.Select(p => p.Name))}; it lists {window.PropertiesWindow.Shown?.GetType().Name})");
    }

    /// <summary>The tree's window's share of the side it shares with the Properties window, as it stands.</summary>
    private static double Share(MainWindow window) => window.LiveTree.Bounds.Height / (window.LiveTree.Bounds.Height + window.PropertiesWindow.Bounds.Height);

    /// <summary>The splitter between the tree's window and the Properties window under it.</summary>
    private static GridSplitter Splitter(MainWindow window) =>
        window.LiveTree.GetVisualAncestors().OfType<Grid>().First(side => side.IsVisualAncestorOf(window.PropertiesWindow)).Children.OfType<HairlineDivider>().Single().Splitter;

    private static Point Centre(MainWindow window, Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static RunConfiguration Generated(MainWindow window, string name)
    {
        Ui.WaitFor(() => window.Configurations.Any(c => c.Generated && c.Name == name),
            () => $"the Godot project's configuration {name} ({string.Join(", ", window.Configurations.Select(c => c.Name))})", TimeSpan.FromMinutes(1));
        return window.Configurations.Single(c => c.Generated && c.Name == name);
    }

    private static void End(MainWindow window)
    {
        if (window.IsRunning)
        {
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "the game to end");
        }
        window.Close();
    }

    /// <summary>The Godot 4 C# project of three nodes, restored from the Godot's own packages alone.</summary>
    public sealed class Game : SharedProject
    {
        public Game()
            : base("godot-split-")
        {
            Godot = GodotExecutables.Find(null);
            Homes = GodotTests.Game.Home(Path.Combine(Folder, "..", Path.GetFileName(Folder) + "-home"));
            if (Godot is { WhyNot: null, Version: { } version, Packages: { } packages })
            {
                GodotTests.Game.Make(Folder, version, packages, Script, Scene);
            }
        }

        public GodotFound? Godot { get; }

        public string Skipped => Godot is null ? "No Godot was found (GODOT, the PATH, Applications): install Godot 4's .NET build to run these tests"
            : $"The Godot found cannot run a C# game: {Godot.WhyNot}";

        public IReadOnlyDictionary<string, string> Homes { get; }

        public override ValueTask InitializeAsync() => Godot is { WhyNot: null } ? base.InitializeAsync() : ValueTask.CompletedTask;
    }
}
