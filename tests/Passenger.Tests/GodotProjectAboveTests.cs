using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A Godot project in a folder below its C# project (Game.csproj at the top, GodotProjectDir naming the folder): the
/// project's evaluation ties them together, so its row in the Solution view lists the Godot folder's own files, as one
/// beside its project.godot does in a solution, one beside or above its Godot folder does in a row of its own and a game
/// of GDScript alone at the solution's top; and a res:// path the code names follows a move made there as it does with
/// the project in the Godot folder. Its project is restored from the packages the Godot found carries, so without a Godot
/// 4 .NET build each test skips saying why; no Godot runs.</summary>
public sealed class GodotProjectAboveTests : IClassFixture<GodotProjectAboveTests.Game>
{
    private const string Script = """
        using Godot;

        public partial class Main : Node2D
        {
            public override void _Ready()
            {
                PackedScene player = GD.Load<PackedScene>("res://player.tscn");
                Node gone = GetNode("Gone");
            }
        }

        """;

    private const string Scene = """
        [gd_scene load_steps=2 format=3]

        [ext_resource type="Script" path="res://Main.cs" id="1_main"]

        [node name="Main" type="Node2D"]
        script = ExtResource("1_main")

        """;

    private const string Player = "[gd_scene format=3]\n\n[node name=\"Player\" type=\"Node2D\"]\n";

    private const string Hud = "extends Node2D\n\n\nfunc _ready() -> void:\n\tprint(\"hud\")\n";

    /// <summary>The .uid Godot keeps beside <see cref="Hud"/>'s script.</summary>
    private const string HudUid = "uid://chudscript01\n";

    private readonly Game game;

    public GodotProjectAboveTests(Game game)
    {
        this.game = game;
        Assert.SkipWhen(game.Godot is not { WhyNot: null, Version: not null, Packages: not null }, game.Skipped);
        game.Reset();
    }

    /// <summary>A Godot game's project row in the Solution view lists its Godot folder's files, and a C# project above its
    /// Godot folder follows a scene moved there.</summary>
    [AvaloniaFact]
    public void A_godot_games_project_row_lists_its_godot_files_and_follows_a_scene_moved_there()
    {
        Flow.Step(nameof(A_godot_games_scene_and_script_show_under_its_project_whether_it_stands_above_its_godot_folder_or_beside_its_project_godot),
            A_godot_games_scene_and_script_show_under_its_project_whether_it_stands_above_its_godot_folder_or_beside_its_project_godot);
        OpenWindows.CloseAll();
        game.Reset();
        Flow.Step(nameof(A_godot_folder_beside_or_around_its_project_and_a_gdscript_game_in_a_solution_show_once_in_the_solution_view),
            A_godot_folder_beside_or_around_its_project_and_a_gdscript_game_in_a_solution_show_once_in_the_solution_view);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_moved_scene_is_followed_by_the_code_of_a_project_above_the_godot_folder),
            A_moved_scene_is_followed_by_the_code_of_a_project_above_the_godot_folder);
        OpenWindows.CloseAll();
        game.Reset();
    }

    /// <summary>The Solution view lists a Godot game's scenes and scripts under its project's row: one above its Godot folder
    /// in that folder's row beside the C# it compiles there, a folder made there too with nothing written to the project,
    /// one beside its project.godot and solution, as Godot's editor makes them, at the project's top; Godot's own folder and
    /// the .uid kept beside a script left out, as the project's file and the solution are.</summary>
    private void A_godot_games_scene_and_script_show_under_its_project_whether_it_stands_above_its_godot_folder_or_beside_its_project_godot()
    {
        MainWindow above = game.Open(null, languageServer: false);
        try
        {
            ListedUnder(above, "Spinner/game", game.PathOf("game"));
            string project = File.ReadAllText(game.PathOf("Spinner.csproj"));
            Assert.Null(Ui.Await(above.CreateFolderAsync(game.PathOf("game"), "levels"), "New Folder levels"));
            string levels = PathNames.Canonical(game.PathOf(Path.Combine("game", "levels")));
            Ui.WaitFor(() => above.ExplorerView.Tree.Rows.Any(r => r.Path is { } row && PathNames.Same(row, levels)),
                () => $"the Solution view to list the new folder levels in game: it lists {string.Join(", ", above.ExplorerView.Tree.Rows.Select(r => r.Name))}");
            Assert.True(project == File.ReadAllText(game.PathOf("Spinner.csproj")),
                $"New Folder in the Godot folder wrote the game's project, which lists that folder's every folder as on disk:\n{File.ReadAllText(game.PathOf("Spinner.csproj"))}");
        }
        finally
        {
            above.Close();
        }
        string beside = TestFolders.Create("godot-solution-");
        try
        {
            GodotTests.Game.Make(beside, game.Godot!.Version!, game.Godot.Packages!, Script, Scene);
            File.WriteAllText(Path.Combine(beside, "hud.gd"), Hud);
            File.WriteAllText(Path.Combine(beside, "hud.gd.uid"), HudUid);
            File.WriteAllText(Path.Combine(beside, "Spinner.slnx"), "<Solution>\n  <Project Path=\"Spinner.csproj\" />\n</Solution>\n");
            MainWindow window = Ui.OpenFolder(beside, languageServer: false);
            try
            {
                ListedUnder(window, "Spinner", beside);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            TestFolders.Delete(beside);
        }
    }

    /// <summary>A solution's Godot folders, each in the one place a person looks for it in the Solution view: one beside its
    /// C# project (GodotProjectDir ../game) in a row of its name under the project's, with the C# the project compiles from
    /// it; one holding its C# project's folder (GodotProjectDir ..) in such a row too, that folder left to the project's own
    /// top; a game of GDScript alone, which no solution lists, in a row of its own at the solution's top; none at the top
    /// once the evaluations say whose each is.</summary>
    private void A_godot_folder_beside_or_around_its_project_and_a_gdscript_game_in_a_solution_show_once_in_the_solution_view()
    {
        string folder = TestFolders.Create("godot-beside-");
        try
        {
            string version = game.Godot!.Version!;
            string beside = Path.Combine(folder, "game");
            Directory.CreateDirectory(beside);
            GodotTests.Game.Make(beside, version, game.Godot.Packages!, Script, Scene);
            File.WriteAllText(Path.Combine(beside, "hud.gd"), Hud);
            File.WriteAllText(Path.Combine(beside, "hud.gd.uid"), HudUid);
            File.Move(Path.Combine(beside, "nuget.config"), Path.Combine(folder, "nuget.config"));
            File.Delete(Path.Combine(beside, "Spinner.csproj"));
            Directory.CreateDirectory(Path.Combine(folder, "Spinner"));
            File.WriteAllText(Path.Combine(folder, "Spinner", "Spinner.csproj"), Game.Project(version, "../game/", "../game/**/*.cs"));
            string around = Path.Combine(folder, "quest");
            Directory.CreateDirectory(Path.Combine(around, "code"));
            GodotTests.Game.Make(around, version, game.Godot.Packages!, Script, Scene);
            File.WriteAllText(Path.Combine(around, "hud.gd"), Hud);
            File.Delete(Path.Combine(around, "nuget.config"));
            File.Delete(Path.Combine(around, "Spinner.csproj"));
            File.Move(Path.Combine(around, "Main.cs"), Path.Combine(around, "code", "Main.cs"));
            File.WriteAllText(Path.Combine(around, "code", "Quest.csproj"), Game.Project(version, "../"));
            string arcade = Path.Combine(folder, "arcade");
            Directory.CreateDirectory(Path.Combine(arcade, IgnoredFolders.GodotCache));
            File.WriteAllText(Path.Combine(arcade, GodotProject.FileName), "config_version=5\n\n[application]\n\nconfig/name=\"Arcade\"\nrun/main_scene=\"res://main.tscn\"\n");
            File.WriteAllText(Path.Combine(arcade, "main.tscn"), Player);
            File.WriteAllText(Path.Combine(arcade, "hud.gd"), Hud);
            File.WriteAllText(Path.Combine(arcade, "hud.gd.uid"), HudUid);
            File.WriteAllText(Path.Combine(folder, "Games.slnx"),
                "<Solution>\n  <Project Path=\"Spinner/Spinner.csproj\" />\n  <Project Path=\"quest/code/Quest.csproj\" />\n</Solution>\n");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                ListedUnder(window, "Spinner/game", beside, "Main.cs");
                ListedUnder(window, "Quest/quest", around);
                ListedUnder(window, "arcade", arcade);
                string code = PathNames.Canonical(Path.Combine(around, "code"));
                Assert.False(window.ExplorerView.Tree.Rows.Any(r => r.Kind == NodeKind.Folder && r.Path is { } row && PathNames.Same(row, code)),
                    "The Solution view lists Quest's own folder in its Godot folder's row, where its files are the project's own");
                string[] top = [.. window.ExplorerView.Tree.Root!.Children!.Select(r => r.Name)];
                Assert.True(top.Order(StringComparer.Ordinal).SequenceEqual(["Quest", "Spinner", "arcade"], StringComparer.Ordinal),
                    $"The solution's top lists {string.Join(", ", top)}, not its two projects and the game of GDScript alone");
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Holds a window's Solution view, once its projects are evaluated, to showing the game's main.tscn, hud.gd and
    /// project.godot (and the files <paramref name="more"/> names) in its Godot folder at <paramref name="place"/> (the
    /// project's row, then the folders down to it), and neither Godot's own folder, the .uid beside hud.gd, a project's file
    /// nor a solution there.</summary>
    private static void ListedUnder(MainWindow window, string place, string folder, params string[] more)
    {
        Ui.WaitFor(() => window.Session.Models.IsComplete, "every project's evaluation");
        Ui.Settle();
        Assert.True(window.ExplorerView.ViewShown == ExplorerViewKind.Solution, $"The folder opened in the {window.ExplorerView.ViewShown} view, not its Solution view");
        foreach (string name in (string[])["main.tscn", "hud.gd", GodotProject.FileName, .. more])
        {
            string path = PathNames.Canonical(Path.Combine(folder, name));
            window.ExplorerView.Reveal(path);
            Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(r => r.Path is { } row && PathNames.Same(row, path)),
                () => $"the Solution view to list {name} under {place}: it lists {string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => r.Name))}");
            ExplorerNode row = window.ExplorerView.Tree.Rows.First(r => r.Path is { } shown && PathNames.Same(shown, path));
            Assert.True(Place(window, row) == place, $"The Solution view lists {name} at {Place(window, row)}, not under the game's project at {place}");
        }
        string[] beside = [.. window.ExplorerView.Tree.Rows.Where(r => r.Kind is NodeKind.File or NodeKind.Folder).Select(r => r.Path).OfType<string>()
            .Where(p => PathNames.Same(Path.GetDirectoryName(p)!, PathNames.Canonical(folder)))
            .Where(p => Path.GetFileName(p) == IgnoredFolders.GodotCache || p.EndsWith(".uid", StringComparison.Ordinal) || WorkspaceModel.IsProjectFile(p) || WorkspaceModel.IsSolution(p))];
        Assert.True(beside.Length == 0, $"The game's row lists {string.Join(", ", beside.Select(Path.GetFileName))} beside its scenes, Godot's own or files with rows of their own");
    }

    /// <summary>Where a row shows: its project's row, then the folders down to it, by name, '/' between them.</summary>
    private static string Place(MainWindow window, ExplorerNode row)
    {
        List<string> names = [];
        for (ExplorerNode? above = window.ExplorerView.Tree.Rows.Holder(row); above is not null && above.Kind != NodeKind.Solution; above = window.ExplorerView.Tree.Rows.Holder(above))
        {
            names.Insert(0, above.Name);
        }
        return string.Join('/', names);
    }

    /// <summary>The code of a project above the Godot folder names the moved scene: its string follows the move, made in
    /// the Solution view, where its project's row lists the Godot folder's files.</summary>
    private void A_moved_scene_is_followed_by_the_code_of_a_project_above_the_godot_folder()
    {
        MainWindow window = game.Open(game.PathOf(Path.Combine("game", "Main.cs")));
        try
        {
            Ui.WaitFor(() => GodotSceneTests.Marked(window).Count > 0, "the scene's checks to be read");
            CodeEditor code = window.EditorArea.CodeEditor;
            GodotSceneTests.Choose(window, game.PathOf(Path.Combine("game", "player.tscn")));
            Ui.Run(window, EditorActions.Cut);
            GodotSceneTests.Choose(window, game.PathOf(Path.Combine("game", "actors")));
            Ui.Run(window, EditorActions.Paste);
            Ui.WaitFor(() => code.Document.Snapshot.ToString().Contains("GD.Load<PackedScene>(\"res://actors/player.tscn\")", StringComparison.Ordinal),
                () => $"the code's string to follow the scene ({window.Status}):\n{code.Document.Snapshot}");
        }
        finally
        {
            window.Close();
        }
    }

    public sealed class Game : SharedProject
    {
        public Game()
            : base("godot-above-")
        {
            Godot = GodotExecutables.Find(null);
            if (Godot is not { WhyNot: null, Version: { } version, Packages: { } packages })
            {
                return;
            }
            string game = PathOf("game");
            Directory.CreateDirectory(Path.Combine(game, "actors"));
            GodotTests.Game.Make(game, version, packages, Script, Scene);
            File.WriteAllText(Path.Combine(game, "player.tscn"), Player);
            File.WriteAllText(Path.Combine(game, "hud.gd"), Hud);
            File.WriteAllText(Path.Combine(game, "hud.gd.uid"), HudUid);
            File.Move(Path.Combine(game, "nuget.config"), PathOf("nuget.config"));
            File.Delete(Path.Combine(game, "Spinner.csproj"));
            File.WriteAllText(PathOf("Spinner.csproj"), Project(version, "game/"));
        }

        /// <summary>A Godot game's project on the Godot's Godot.NET.Sdk whose Godot folder is <paramref name="godot"/> from its
        /// own, compiling the C# <paramref name="compiled"/> names too where given.</summary>
        internal static string Project(string version, string godot, string? compiled = null) =>
            $"<Project Sdk=\"Godot.NET.Sdk/{version}\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
            + $"    <EnableDynamicLoading>true</EnableDynamicLoading>\n    <GodotProjectDir>$(MSBuildProjectDirectory)/{godot}</GodotProjectDir>\n"
            + "    <GodotProjectDirBase64>$([MSBuild]::ConvertToBase64('$(GodotProjectDir)'))</GodotProjectDirBase64>\n  </PropertyGroup>\n"
            + (compiled is null ? string.Empty : $"  <ItemGroup>\n    <Compile Include=\"{compiled}\" />\n  </ItemGroup>\n")
            + "</Project>\n";

        public GodotFound? Godot { get; }

        public string Skipped => Godot is null ? "No Godot was found (GODOT, the PATH, Applications): install Godot 4's .NET build, whose packages its project restores from"
            : $"The Godot found carries no packages a C# project restores from: {Godot.WhyNot}";

        public override ValueTask InitializeAsync() => Godot is { WhyNot: null, Packages: not null } ? base.InitializeAsync() : ValueTask.CompletedTask;
    }
}
