using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>What a Godot project's project.godot says as Godot reads its ConfigFile: the project's name, the scene its game
/// starts in and the assembly its C# is loaded from, by section and key, past comments, escapes and values of other kinds
/// over several lines; and the solution Godot's editor takes the game's C# from.</summary>
public class GodotProjectTests
{
    /// <summary>A project's name, scene, assembly and window size are read as Godot reads them.</summary>
    [Fact]
    public void A_projects_settings_are_read_by_their_sections() => Cases.All(
        (nameof(The_name_main_scene_and_assembly_are_read_by_their_sections), The_name_main_scene_and_assembly_are_read_by_their_sections),
        (nameof(A_scene_uses_a_script_its_external_resources_name_by_its_res_path),
            A_scene_uses_a_script_its_external_resources_name_by_its_res_path),
        (nameof(A_games_window_size_is_its_override_else_its_viewports_else_Godots_default),
            A_games_window_size_is_its_override_else_its_viewports_else_Godots_default),
        (nameof(A_games_csharp_is_named_and_its_solution_found_as_godots_editor_finds_them),
            A_games_csharp_is_named_and_its_solution_found_as_godots_editor_finds_them));

    private void The_name_main_scene_and_assembly_are_read_by_their_sections()
    {
        const string Text = """
            ; Engine configuration file.
            ; It's best edited using the editor UI and not directly,
            ; since the parameters that go here are not all obvious.

            config_version=5

            [application]

            config/name="Space \"Shooter\""
            config/description="Two lines
            of words; not a comment"
            run/main_scene="uid://b8k2m3n4p5q6"
            config/features=PackedStringArray("4.7", "C#", "Forward Plus")
            config/icon="res://icon.svg"

            [display]

            window/size/viewport_width=1280

            [dotnet]

            project/assembly_name="SpaceShooter"

            [input]

            fire={
            "deadzone": 0.5,
            "events": [Object(InputEventKey,"resource_local_to_scene":false,"keycode":0,"unicode":32)]
            }

            """;
        GodotProject project = GodotProject.Parse("/games/space", Text);
        Assert.Equal(new GodotProject("/games/space", "Space \"Shooter\"", "uid://b8k2m3n4p5q6", "SpaceShooter") { WindowSize = (1280, 648) }, project);
    }

    private void A_scene_uses_a_script_its_external_resources_name_by_its_res_path()
    {
        const string Scene = """
            [gd_scene load_steps=2 format=3 uid="uid://c1"]

            [ext_resource type="Script" uid="uid://b2" path="res://Scripts/Player.cs" id="1_ab"]

            [node name="Main" type="Node2D"]
            script = ExtResource("1_ab")
            description = "path=\"res://Scripts/Enemy.cs\""

            """;

        Assert.True(GodotProject.Uses(Scene, "res://Scripts/Player.cs") && !GodotProject.Uses(Scene, "res://Scripts/Enemy.cs") && !GodotProject.Uses(Scene, "res://Player.cs"),
            "A scene was taken to use a script none of its external resources names, or not the one it names, so Godot's editor would open the wrong scene");
        Assert.True(GodotFileKinds.IsScene("res://main.tscn") && GodotFileKinds.IsScene("Level.SCN") && !GodotFileKinds.IsScene("Main.cs"),
            "A scene was not told from a script by its extension");
    }

    private void A_games_window_size_is_its_override_else_its_viewports_else_Godots_default()
    {
        Assert.Equal((1152, 648), GodotProject.Parse("/game", "config_version=5\n\n[application]\n\nconfig/name=\"Game\"\n").WindowSize);
        Assert.False(GodotProject.Parse("/game", "[display]\n\nwindow/size/viewport_width=640\n").Stretches);
        Assert.False(GodotProject.Parse("/game", "[display]\n\nwindow/stretch/mode=\"disabled\"\n").Stretches);
        Assert.True(GodotProject.Parse("/game", "[display]\n\nwindow/stretch/mode=\"canvas_items\"\n").Stretches);
        Assert.Equal((640, 360), GodotProject.Parse("/game", "[display]\n\nwindow/size/viewport_width=640\nwindow/size/viewport_height=360\n").WindowSize);
        Assert.Equal((1280, 360), GodotProject.Parse("/game", "[display]\n\nwindow/size/viewport_width=640\nwindow/size/viewport_height=360\nwindow/size/window_width_override=1280\n").WindowSize);
    }

    private void A_games_csharp_is_named_and_its_solution_found_as_godots_editor_finds_them()
    {
        Assert.Equal(["My-Game- 2", "Spinner", "UnnamedProject", "GodotSharp_"], [
            GodotProject.Parse("/game", "[application]\n\nconfig/name=\" My:Game/ 2 \"\n").CSharpName,
            GodotProject.Parse("/game", "[application]\n\nconfig/name=\"Space\"\n\n[dotnet]\n\nproject/assembly_name=\"Spinner\"\n").CSharpName,
            GodotProject.Parse("/game", "config_version=5\n").CSharpName,
            GodotProject.Parse("/game", "[application]\n\nconfig/name=\"GodotSharp\"\n").CSharpName]);
        string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);
        try
        {
            string game = Directory.CreateDirectory(Path.Combine(root, "game")).FullName;
            string Write(string folder, string name, string text)
            {
                File.WriteAllText(Path.Combine(folder, name), text);
                return Path.Combine(folder, name);
            }
            string Sln(string project) => "Microsoft Visual Studio Solution File, Format Version 12.00\n"
                + $"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"Spinner\", \"{project}\", \"{{5C3A3F7E-7D1B-4F7C-9E3B-2A6D8C4E1F09}}\"\nEndProject\n";
            Write(game, "Spinner.csproj", "<Project Sdk=\"Godot.NET.Sdk/4.7.2\" />\n");
            GodotProject project = GodotProject.Parse(game, "[application]\n\nconfig/name=\"Spinner\"\n");
            Assert.True(project.SolutionTaken(byProject: true) is null && project.SolutionTaken(byProject: false) is null, "A game with no solution was taken to have one Godot builds its C# from");
            string any = Write(game, "Any.slnx", "<Solution>\n  <Project Path=\"Spinner.csproj\" />\n</Solution>\n");
            Assert.True(project.SolutionTaken(byProject: true) == any && project.SolutionTaken(byProject: false) is null,
                "A solution of another name naming the game's project was not Godot 4.6's alone, which finds it by the project it names");
            Write(game, "Other.sln", Sln("Spinner.csproj"));
            Assert.Null(project.SolutionTaken(byProject: true));
            string named = Write(game, "Spinner.sln", Sln("Elsewhere.csproj"));
            Assert.True(project.SolutionTaken(byProject: true) == named && project.SolutionTaken(byProject: false) == named,
                "Where two solutions name the game's project, the one of its C# name was not the one Godot takes, whatever it names");
            GodotProject above = GodotProject.Parse(game, "[application]\n\nconfig/name=\"Spinner\"\n\n[dotnet]\n\nproject/solution_directory=\"../\"\n");
            string outside = Write(root, "Games.slnx", "<Solution>\n  <Project Path=\"game/Spinner.csproj\" />\n</Solution>\n");
            Assert.True(PathNames.Same(above.SolutionFolder, root) && above.SolutionTaken(byProject: true) == outside,
                "A solution in the folder project.godot's dotnet/project/solution_directory names was not the one Godot takes");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
