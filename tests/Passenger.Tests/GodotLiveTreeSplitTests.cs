using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Godot;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The Live Visual Tree's split with the Properties window under it for a small Godot game: the tree's place as
/// tall as its rows, the node's properties taking the rest, and a split the person dragged kept for Godot games when the
/// window opens again. Godot runs headless, its user folders the run's; without a Godot 4 .NET build each test skips saying
/// why. Its game runs and is stopped, so run alone.</summary>
[Collection(Alone.Name)]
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

    /// <summary>A three-node game's tree takes no more of its side than its rows' height, the Properties window under it
    /// showing the node chosen the rest; a split dragged lower stays where it was left, and is the split again once the window
    /// opens anew on the same state and runs the game.</summary>
    [AvaloniaFact]
    public void A_short_game_tree_takes_its_rows_height_the_properties_the_rest_and_a_dragged_split_comes_back()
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

    /// <summary>A window keeping its state in a folder of the test's, the game run, its Main node chosen in the Live Visual Tree
    /// with its properties shown in the Properties window.</summary>
    private MainWindow Started(string settings)
    {
        MainWindow window = game.Open(null, languageServer: false, state: settings, keepsLayout: true, godot: game.Homes);
        RunConfiguration generated = Generated(window, "Spinner");
        window.SetConfigurations([generated with { Name = "Spinner on Godot", Generated = false, Arguments = "--headless", Environment = new(game.Homes) }], "Spinner on Godot");
        Ui.Launched(window, window.RunAsync(), "the game's build and start", TimeSpan.FromMinutes(3));
        LiveTreeView tree = window.LiveTree;
        Ui.WaitFor(() => tree.Rows.Any(r => r.Element.Name == "Main") && tree.TreePart.IsEffectivelyVisible,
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
        return window;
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
