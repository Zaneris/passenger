using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Navigation;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A Godot project's .godot folder (its imports, its editor's state, Godot.NET.Sdk's build) is build output,
/// as bin and obj are: the Explorer dims it, Go to File and Find in Files pass over it, and a file made in it later is
/// heard as nothing of the person's, watched each folder on its own as on Linux or as a whole tree.</summary>
public sealed class GodotFolderTests
{
    /// <summary>A Godot folder is build output, dimmed and passed over by Go to File and Find in Files.</summary>
    [AvaloniaFact]
    public void A_godot_folder_is_build_output()
    {
        Flow.Step("A_godot_folder_is_dimmed_as_build_output_and_passed_over_by_go_to_file_and_find_in_files(false)",
            () => A_godot_folder_is_dimmed_as_build_output_and_passed_over_by_go_to_file_and_find_in_files(false));
        OpenWindows.CloseAll();
        Flow.Step("A_godot_folder_is_dimmed_as_build_output_and_passed_over_by_go_to_file_and_find_in_files(true)",
            () => A_godot_folder_is_dimmed_as_build_output_and_passed_over_by_go_to_file_and_find_in_files(true));
    }

    /// <summary>A scene moved with no C# server there to ask takes along the strings of the game's C# that name it, plain and verbatim
    /// (#4256), what an export preset says of it (#4257) and the run configuration that starts it (#4258), a comment and a longer name
    /// left; Undo takes it all back.</summary>
    [AvaloniaFact]
    public void A_scene_moved_with_no_csharp_server_is_followed_by_the_code_the_export_presets_and_the_configuration_starting_it()
    {
        const string Code = "public static class Scenes\n{\n    // res://levels/start.tscn\n    public const string Start = \"res://levels/start.tscn\";\n"
            + "    public const string Again = @\"res://levels/start.tscn\";\n    public const string Other = \"res://levels/start.tscn2\";\n}\n";
        const string Presets = "[preset.0]\n\nname=\"Linux\"\nplatform=\"Linux\"\nexport_filter=\"scenes\"\nexport_files=PackedStringArray(\"res://levels/start.tscn\", \"res://other.tscn\")\n"
            + "include_filter=\"levels/*.json, levels/start.tscn\"\nexport_path=\"levels/start.tscn\"\n";
        const string Moved = "res://stages/start.tscn";
        string folder = PathNames.Canonical(TestFolders.Create("godot-moved-"));
        TestFolders.Write(folder, GodotProject.FileName, "config_version=5\n\n[application]\n\nconfig/name=\"Moves\"\nrun/main_scene=\"res://levels/start.tscn\"\n");
        string code = TestFolders.Write(folder, "Scenes.cs", Code);
        string presets = TestFolders.Write(folder, GodotExports.FileName, Presets);
        string scene = TestFolders.Write(folder, Path.Combine("levels", "start.tscn"), "[gd_scene format=3]\n\n[node name=\"Start\" type=\"Node\"]\n");
        string stages = Directory.CreateDirectory(Path.Combine(folder, "stages")).FullName;
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.Confirm = (_, _, _) => Task.FromResult(true);
            Passenger.App.Run.RunConfiguration game = window.Configurations.First(c => PathNames.Same(c.Project, Path.Combine(folder, GodotProject.FileName)) && !c.GodotEditor);
            const string Own = "Start alone";
            window.SetConfigurations([.. window.Configurations, game with { Name = Own, Generated = false, GodotScene = "res://levels/start.tscn" }], Own);
            string? Starts() => window.Configurations.First(c => c.Name == Own).GodotScene;
            Assert.Equal("res://levels/start.tscn", Starts());

            GodotSceneTests.Choose(window, scene);
            Ui.Run(window, Passenger.Editor.EditorActions.Cut);
            GodotSceneTests.Choose(window, stages);
            Ui.Run(window, Passenger.Editor.EditorActions.Paste);
            Ui.WaitFor(() => File.Exists(Path.Combine(stages, "start.tscn")), () => $"the scene to move ({window.Status})");
            Ui.Settle();
            (string What, string? Is, string Wanted)[] followed =
            [
                ("the configuration's scene", Starts(), Moved),
                ("the code", File.ReadAllText(code), Code.Replace("\"res://levels/start.tscn\"", $"\"{Moved}\"", StringComparison.Ordinal)),
                ("the export presets", File.ReadAllText(presets), Presets.Replace("\"res://levels/start.tscn\"", $"\"{Moved}\"", StringComparison.Ordinal).Replace("json, levels/start.tscn", "json, stages/start.tscn", StringComparison.Ordinal)),
            ];
            Assert.True(followed.All(f => f.Is == f.Wanted), $"The scene moved ({window.Status}) was not followed by {string.Join("; ", followed.Where(f => f.Is != f.Wanted).Select(f => $"{f.What}: {f.Is}"))}");

            GodotSceneTests.Choose(window, stages);
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => File.Exists(scene) && Starts() == "res://levels/start.tscn", () => $"Undo to move the scene and its configuration back ({window.Status}; it starts {Starts()})");
            Ui.Settle();
            Assert.Equal(Code, File.ReadAllText(code));
            Assert.Equal(Presets, File.ReadAllText(presets));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_godot_folder_is_dimmed_as_build_output_and_passed_over_by_go_to_file_and_find_in_files(bool eachFolder)
    {
        string folder = TestFolders.Create("godot-cache-");
        TestFolders.Write(folder, GodotProject.FileName, "config_version=5\n");
        string source = TestFolders.Write(folder, Path.Combine("Scripts", "Needle.cs"), "// needle\n");
        TestFolders.Write(folder, Path.Combine(IgnoredFolders.GodotCache, "mono", "temp", "obj", "NeedleGenerated.cs"), "// needle\n");
        TestFolders.Write(folder, Path.Combine(IgnoredFolders.GodotCache, "editor", "needle.cfg"), "needle\n");
        MainWindow window = new() { Width = 1200, Height = 800, Watching = eachFolder ? FolderWatching.Inotify : FolderWatching.WholeTree, StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        string root = PathNames.Canonical(folder);
        string expected = Path.Combine("Scripts", "Needle.cs");

        ExplorerNode cache = window.ExplorerView.Tree.Rows.Single(r => r.Path == Path.Combine(root, IgnoredFolders.GodotCache));
        Assert.True(cache.IsDimmed, "The Explorer shows the Godot project's .godot as the person's code, though it is Godot's cache and build output");

        Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
        window.KeyTextInput("needle");
        Ui.Settle();
        string[] offered = [.. Assert.IsType<GoToFilePopup>(window.Popup).Rows.Select(hit => Path.Combine(hit.Folder, hit.Name))];
        Assert.True(offered.SequenceEqual([expected]), $"Go to File offers [{string.Join(", ", offered)}] for needle, where only {expected} is the person's");
        Ui.Press(window, "ESCAPE");

        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        Ui.Search(popup, "needle");
        string[] found = [.. popup.Matches.Select(m => Path.GetRelativePath(root, m.Path)).Distinct()];
        Assert.True(found.SequenceEqual([expected]), $"Find in Files found needle in [{string.Join(", ", found)}], where only {expected} is the person's");
        Ui.Press(window, "ESCAPE");

        TestFolders.Write(folder, Path.Combine(IgnoredFolders.GodotCache, "imported", "later.cs"), "// later\n");
        TestFolders.Write(folder, Path.Combine("Scripts", "Later.cs"), "// later\n");
        Ui.WaitFor(() => window.FileIndex.Files.Contains(Path.Combine("Scripts", "Later.cs")), "the script made later in Go to File");
        Assert.True(!window.FileIndex.Files.Any(f => f.StartsWith(IgnoredFolders.GodotCache, StringComparison.Ordinal)),
            $"Go to File took in what Godot wrote under .godot: {string.Join(", ", window.FileIndex.Files.Where(f => f.StartsWith(IgnoredFolders.GodotCache, StringComparison.Ordinal)))}");
        Assert.True(File.Exists(source), "The project's own script went");
        window.Close();
    }
}
