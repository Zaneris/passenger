using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A running Godot game's values in the code, with no breakpoint: a GDScript's vars carry their values at
/// their lines' ends, read again as the game runs, none of the game's code run to read them; a node chosen in the Live
/// Visual Tree is read once, saying what that ran. Godot runs headless, its user folders the run's; without a Godot 4
/// .NET build each test skips saying why. Its game runs and is stopped, so run alone.</summary>
[Collection(Alone.Name)]
public sealed class GodotLiveValuesTests : IClassFixture<GodotLiveValuesTests.Game>
{
    private readonly Game game;

    public GodotLiveValuesTests(Game game)
    {
        this.game = game;
        Assert.SkipWhen(game.Godot is null || game.Godot.WhyNot is not null, game.Skipped);
        game.Reset();
    }

    private const string Script = """
        using Godot;

        public partial class Main : Node
        {
            private int frames;

            private Vector2 drift = new(1.5f, -2);

            [Export]
            public NodePath Target { get; set; } = "Tag";

            public override void _Process(double delta)
            {
                frames++;
                drift.X += 0.5f;
            }
        }

        """;

    private const string Enemy = """
        using Godot;

        public partial class Enemy : Node
        {
            [Export]
            public int Strength { get; set; }

            private int hits;

            public override void _Process(double delta)
            {
                hits++;
            }
        }

        """;

    private const string Spark = """
        extends Node

        var sparks := 0


        func _process(_delta: float) -> void:
            sparks += 1

        """;

    /// <summary>A spark counting each time its code runs to be read: a member's getter, an item's <c>_to_string</c>.</summary>
    private const string Watched = """
        extends Node

        class Noted:
            var spark

            func _to_string() -> String:
                spark.reads += 1
                return "noted"

        var reads := 0
        var counted: int:
            get:
                reads += 1
                return reads
        var notes := [Noted.new()]
        var notes_by_name := {"first": Noted.new()}


        func _ready() -> void:
            notes[0].spark = self
            notes_by_name["first"].spark = self

        """;

    /// <summary>Main with a node its path names, two enemies of one script, the second stronger, and a spark of GDScript.</summary>
    private const string Scene = """
        [gd_scene load_steps=4 format=3]

        [ext_resource type="Script" path="res://Main.cs" id="1"]
        [ext_resource type="Script" path="res://Enemy.cs" id="2"]
        [ext_resource type="Script" path="res://spark.gd" id="3"]

        [node name="Main" type="Node"]
        script = ExtResource("1")

        [node name="Tag" type="Node2D" parent="."]

        [node name="Enemy1" type="Node" parent="."]
        script = ExtResource("2")

        [node name="Enemy2" type="Node" parent="."]
        script = ExtResource("2")
        Strength = 7

        [node name="Spark" type="Node" parent="."]
        script = ExtResource("3")

        """;

    /// <summary>A running game's member values show at their lines and climb as it runs, read without running a getter
    /// of the game's, a node chosen read once.</summary>
    [AvaloniaFact]
    public void A_games_values_show_at_their_lines_running_no_getter()
    {
        game.Reset();
        game.Reset();
        Flow.Step(nameof(A_gdscripts_var_shows_its_value_at_its_line_end_and_climbs_as_the_game_runs),
            A_gdscripts_var_shows_its_value_at_its_line_end_and_climbs_as_the_game_runs);
        OpenWindows.CloseAll();
        game.Reset();
        Flow.Step(nameof(Watching_a_gdscripts_values_runs_no_getter_of_its_and_no_to_string_so_the_game_stays_as_it_was),
            Watching_a_gdscripts_values_runs_no_getter_of_its_and_no_to_string_so_the_game_stays_as_it_was);
        OpenWindows.CloseAll();
        game.Reset();
        Flow.Step(nameof(A_node_chosen_in_the_Live_Visual_Tree_is_read_once_saying_its_getters_ran_and_never_again_as_the_games_nodes_come_and_go),
            A_node_chosen_in_the_Live_Visual_Tree_is_read_once_saying_its_getters_ran_and_never_again_as_the_games_nodes_come_and_go);
    }

    /// <summary>A GDScript's var shows its value at its line's end, read again as the game runs, as a C# member's does.</summary>
    private void A_gdscripts_var_shows_its_value_at_its_line_end_and_climbs_as_the_game_runs()
    {
        MainWindow window = Started("spark.gd");
        try
        {
            OpenDocument script = window.EditorArea.Active!;
            int sparks = LineOf("spark.gd", "var sparks");
            Ui.WaitFor(() => Hint(script, sparks)?.StartsWith("sparks: ", StringComparison.Ordinal) == true, () => $"the spark count's hint ({Unread(window, script)})", TimeSpan.FromMinutes(1));
            string first = Hint(script, sparks)!;
            Ui.WaitFor(() => Hint(script, sparks) is { } now && now != first, () => $"the spark count's hint to change from {first} as the game runs ({Hints(script)})", TimeSpan.FromSeconds(20));
            Assert.False(Run(window).Contains(GodotAgentFile, StringComparison.Ordinal), $"Passenger's helper raised errors in the game as it read its values:\n{Run(window)}");
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>The file of Passenger's helper in the game, which an error it raises names.</summary>
    private const string GodotAgentFile = "passenger_agent.gd";

    /// <summary>Watching a game never runs its code: a member with a getter of its own shows no value, the rest of its script's
    /// do, and an object in a container is said by what it is, so what they count stays at nothing however long it is watched.</summary>
    private void Watching_a_gdscripts_values_runs_no_getter_of_its_and_no_to_string_so_the_game_stays_as_it_was()
    {
        game.Rewrite("spark.gd", Watched);
        MainWindow window = Started("spark.gd");
        try
        {
            OpenDocument script = window.EditorArea.Active!;
            int reads = LineOf("spark.gd", "var reads");
            Ui.WaitFor(() => Hint(script, reads) is not null, () => $"the read count's hint ({Unread(window, script)})", TimeSpan.FromMinutes(1));
            Ui.Hold(TimeSpan.FromSeconds(2.5), "two of the game's beats, each reading the script's members");
            Ui.WaitFor(() => Hint(script, LineOf("spark.gd", "var notes :=")) is not null, () => $"the notes' hint ({Unread(window, script)})");
            Assert.True(Hint(script, reads) == "reads: 0", $"Reading the script's values ran its code: {Hints(script)}");
            Assert.True(Hint(script, LineOf("spark.gd", "var counted")) is null, $"A member with a getter of its own was read: {Hints(script)}");
            Assert.Equal("notes: [<RefCounted>]", Hint(script, LineOf("spark.gd", "var notes :=")));
            Assert.Equal("notes_by_name: { \"first\": <RefCounted> }", Hint(script, LineOf("spark.gd", "var notes_by_name")));
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>A spark whose getter counts its reads, among children coming and going every beat of the game's monitors.</summary>
    private const string Busy = """
        extends Node

        var reads := 0
        var counted: int:
            get:
                reads += 1
                return reads
        var clock := 0.0


        func _process(delta: float) -> void:
            clock += delta
            if clock > 0.3:
                clock = 0.0
                if get_child_count() > 0:
                    get_child(0).queue_free()
                else:
                    add_child(Node.new())

        """;

    /// <summary>Choosing a node reads it through Godot's own inspection, which runs its getters, so the pane says it did; the
    /// game's nodes then coming and going, its tree follows and the node is read no more, so what the getter counts stands
    /// still, until Refresh reads it again.</summary>
    private void A_node_chosen_in_the_Live_Visual_Tree_is_read_once_saying_its_getters_ran_and_never_again_as_the_games_nodes_come_and_go()
    {
        game.Rewrite("spark.gd", Busy);
        MainWindow window = Started("spark.gd");
        try
        {
            OpenDocument script = window.EditorArea.Active!;
            int reads = LineOf("spark.gd", "var reads");
            Ui.WaitFor(() => Hint(script, reads) == "reads: 0", () => $"the read count's hint ({Unread(window, script)})", TimeSpan.FromMinutes(1));
            LiveTreeView tree = window.LiveTree;
            Ui.WaitFor(() => tree.Rows.Any(r => r.Element.Name == "Main"), () => $"the game's nodes ({string.Join(", ", tree.Rows.Select(r => r.Element.Name))})", TimeSpan.FromMinutes(1));
            if (tree.Rows.First(r => r.Element.Name == "Main") is { IsExpanded: false } closed)
            {
                tree.Toggle(closed);
            }
            Ui.WaitFor(() => tree.Rows.Any(r => r.Element.Name == "Spark"), () => $"Main's nodes ({string.Join(", ", tree.Rows.Select(r => r.Element.Name))})");
            tree.Tree.SelectedItem = tree.Rows.First(r => r.Element.Name == "Spark");
            Ui.WaitFor(() => window.LiveDetails.ReadShown is not null, () => $"the pane to say what reading the node ran (it shows {window.LiveDetails.Details?.Name})", TimeSpan.FromSeconds(20));
            Assert.Contains("counted ran as this was read", window.LiveDetails.ReadShown, StringComparison.Ordinal);

            Ui.WaitFor(() => Hint(script, reads) != "reads: 0", () => $"the count of what choosing the node ran ({Hints(script)})", TimeSpan.FromSeconds(20));
            Ui.Hold(TimeSpan.FromSeconds(1.5), "the game's next beat, so the count read holds all choosing it ran");
            string chosen = Hint(script, reads)!;
            double nodes = window.Session.Game!.Monitors!.Nodes;
            Ui.WaitFor(() => window.Session.Game!.Monitors!.Nodes != nodes, () => $"the game's nodes to change from {nodes}", TimeSpan.FromSeconds(20));
            nodes = window.Session.Game!.Monitors!.Nodes;
            Ui.WaitFor(() => window.Session.Game!.Monitors!.Nodes != nodes, () => $"the game's nodes to change again from {nodes}", TimeSpan.FromSeconds(20));
            Ui.Hold(TimeSpan.FromSeconds(1.5), "one more beat, whose read of the script's members would show a read since");
            Assert.True(Hint(script, reads) == chosen, $"The game's nodes coming and going read the node chosen again, running its getter: {chosen} became {Hint(script, reads)}");

            Assert.True(window.Perform(AppActions.LiveTreeRefresh), window.Status);
            Ui.WaitFor(() => Hint(script, reads) != chosen, () => $"Refresh to read the node again, its getter with it ({Hints(script)})", TimeSpan.FromSeconds(20));
        }
        finally
        {
            End(window);
        }
    }

    private static string Run(MainWindow window)
    {
        window.BottomPanel.Run.Flush();
        return window.BottomPanel.Run.Document.Snapshot.ToString();
    }

    /// <summary>A window on the game's project with a file of its open, the game run headless.</summary>
    private MainWindow Started(string file)
    {
        MainWindow window = game.Open(Path.Combine(PathNames.Canonical(game.Folder), file), languageServer: false, godot: game.Homes);
        RunConfiguration generated = Generated(window, "Spinner");
        window.SetConfigurations([generated with { Name = "Spinner on Godot", Generated = false, Arguments = "--headless", Environment = new(game.Homes) }], "Spinner on Godot");
        Ui.Launched(window, window.RunAsync(), "the game's build and start", TimeSpan.FromMinutes(3));
        return window;
    }

    /// <summary>A line's (from zero) hint as the file shows it, or null.</summary>
    private static string? Hint(OpenDocument document, int line) => document.LiveValues.Where(a => a.Line == line).Select(a => a.Text.English).FirstOrDefault();

    private static string Hints(OpenDocument document) => string.Join("; ", document.LiveValues.Select(a => $"line {a.Line + 1}: {a.Text}"));

    /// <summary>What the file shows, why the game's values were last not read, and the end of the game's console.</summary>
    private static string Unread(MainWindow window, OpenDocument document) =>
        $"{Hints(document)}; the last read: {window.GodotValues.Unread ?? "answered"}; the game said: {string.Join(" | ", Run(window).Split('\n').TakeLast(12))}";

    /// <summary>The line (from zero) of a file of the game's that holds some code.</summary>
    private int LineOf(string file, string code) =>
        Array.FindIndex(File.ReadAllText(Path.Combine(game.Folder, file)).Split('\n'), l => l.Contains(code, StringComparison.Ordinal));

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

    /// <summary>The Godot 4 C# project of Main and two enemies, restored from the Godot's own packages alone.</summary>
    public sealed class Game : SharedProject
    {
        public Game()
            : base("godot-live-")
        {
            Godot = GodotExecutables.Find(null);
            Homes = GodotTests.Game.Home(Path.Combine(Folder, "..", Path.GetFileName(Folder) + "-home"));
            if (Godot is { WhyNot: null, Version: { } version, Packages: { } packages })
            {
                GodotTests.Game.Make(Folder, version, packages, Script, Scene);
                File.WriteAllText(Path.Combine(Folder, "Enemy.cs"), Enemy);
                File.WriteAllText(Path.Combine(Folder, "spark.gd"), Spark);
            }
        }

        public GodotFound? Godot { get; }

        public string Skipped => Godot is null ? "No Godot was found (GODOT, the PATH, Applications): install Godot 4's .NET build to run these tests"
            : $"The Godot found cannot run a C# game: {Godot.WhyNot}";

        public IReadOnlyDictionary<string, string> Homes { get; }

        public override ValueTask InitializeAsync() => Godot is { WhyNot: null } ? base.InitializeAsync() : ValueTask.CompletedTask;
    }
}
