using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Godot;
using Passenger.App.ToolWindows;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A scene's node running a GDScript, its properties as its outline shows them from Passenger's own reading: those
/// the script exports and those it inherits, as Godot's inspector lists them. Godot's server is never started; the engine's
/// classes are dumped from a Godot where one is found, so run in ProcessAlone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class GDScriptScenePropertiesTests
{
    /// <summary>A node's script extending another lists its own export, then its base's under the base's file: a value the
    /// scene sets, and an enum written as an expression by the values Godot folds it to, its default among them.</summary>
    [AvaloniaFact]
    public void A_nodes_properties_list_the_exports_its_script_inherits_and_an_enums_folded_values()
    {
        string folder = TestFolders.Create("gdscript-properties-");
        TestFolders.Write(folder, "project.godot", "; Engine configuration file.\nconfig_version=5\n\n[application]\n\nconfig/name=\"Properties\"\n");
        TestFolders.Write(folder, "base.gd", "extends Node2D\n\nenum Mood { LOW = 1 << 3, MID }\n\n@export var speed := 3.5\n@export var mood: Mood = Mood.MID\n");
        TestFolders.Write(folder, "main.gd", "extends \"res://base.gd\"\n\n@export var own := 7\n");
        TestFolders.Write(folder, "main.tscn", "[gd_scene load_steps=2 format=3]\n\n[ext_resource type=\"Script\" path=\"res://main.gd\" id=\"1\"]\n\n"
            + "[node name=\"Main\" type=\"Node2D\"]\nscript = ExtResource(\"1\")\nspeed = 5.0\n");
        MainWindow window = new()
        {
            Width = 1200,
            Height = 800,
            StartsLanguageServer = false,
            GodotEnvironment = GodotTests.Game.Home(folder + "-home"),
        };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        try
        {
            window.OpenFile(Path.Combine(folder, "main.tscn"));
            window.ShowToolWindow(ToolWindowIds.Structure);
            Ui.WaitFor(() => window.StructureView.Rows.Any(r => r.Name == "Main"), () => $"the scene's outline ({window.StructureView.Said})", TimeSpan.FromMinutes(1));
            window.EditorArea.CodeEditor.GoTo(new TextPosition(4, 2));
            Ui.WaitFor(() => window.SceneProperties?.Shown?.Name == "Main" && window.SceneProperties.Rows.Any(r => r.Property.Name == "mood"),
                () => $"Main's properties with its base's mood ({string.Join(", ", window.SceneProperties?.Rows.Take(6).Select(r => r.Property.Name) ?? [])}; {window.Status})", TimeSpan.FromMinutes(2));
            GodotSceneProperties shown = window.SceneProperties!;
            Assert.Equal(["own", "speed", "mood"], shown.Rows.Take(3).Select(r => r.Property.Name));
            Assert.Contains(shown.Rows, r => r is { Property.Name: "own", Property.Category: "main.gd", Set: false, Text: "7" });
            Assert.Contains(shown.Rows, r => r is { Property.Name: "speed", Property.Category: "base.gd", Set: true, Text: "5.0" });
            Assert.Contains(shown.Rows, r => r is { Property.Name: "mood", Property.Category: "base.gd", Property.HintString: "LOW:8,MID:9", Set: false, Text: "9" });

            // The one list of the Properties window: filter, Defaults, the row's menu, and F4 to the line setting the value.
            Passenger.App.LiveTree.PropertyList<GodotSceneProperty> list = shown.List;
            list.Filter.Text = "oo";
            Ui.WaitFor(() => shown.Rows.Select(r => r.Property.Name).SequenceEqual(["mood"]), () => $"the filter to leave mood alone, not {string.Join(", ", shown.Rows.Take(6).Select(r => r.Property.Name))}");
            Assert.Equal(["Reset", "Copy Value"], Menu(list, shown.Rows[0]).Select(m => (string?)m.Header));
            Assert.True(Menu(list, shown.Rows[0]).First() is { IsEnabled: false } reset && ToolTip.GetTip(reset) is string why && why.Contains("nothing to reset", StringComparison.Ordinal),
                "Reset of a value the scene does not set is not greyed saying why");
            list.Filter.Text = string.Empty;
            list.ShowsDefaults = false;
            Ui.WaitFor(() => shown.Rows.Select(r => r.Property.Name).SequenceEqual(["speed"]), () => $"Defaults off to leave what the scene sets, not {string.Join(", ", shown.Rows.Take(6).Select(r => r.Property.Name))}");
            Assert.Equal(["Go to Source", "Reset", "Copy Value"], Menu(list, shown.Rows[0]).Select(m => (string?)m.Header));
            Assert.True(Menu(list, shown.Rows[0]).ElementAt(1).IsEnabled, "Reset of a value the scene sets is greyed");
            Passenger.App.ListKeys.Hold(list.List);
            Ui.Press(window, "F4");
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
            Assert.Equal(6, editor.Document.Snapshot.GetLineFromOffset(editor.Selections.Primary.Caret));

            // A value typed stays in its box as the rows round it come, and is written whole.
            list.List.SelectedItem = shown.Rows[0];
            shown.EditText();
            Ui.WaitFor(() => shown.Typing is { IsKeyboardFocusWithin: true }, "the speed's value to be typed over in its row");
            TextBox typing = shown.Typing!;
            window.KeyTextInput("6");
            list.ShowsDefaults = true;
            Ui.Settle();
            Assert.True(shown.Rows.Count > 1 && shown.Typing == typing && typing is { IsKeyboardFocusWithin: true, Text: "6" },
                $"As the other properties' rows came, the speed being typed is {(shown.Typing is null ? "closed" : $"'{shown.Typing.Text}'")}, not 6 with the keys in it");
            window.KeyTextInput(".5");
            Ui.Press(window, "Enter");
            Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("speed = 6.5", StringComparison.Ordinal), () => $"the speed entered whole in the scene, which is now:\n{editor.Document.Snapshot}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A row's menu, as it opens on the row chosen.</summary>
    private static MenuItem[] Menu<T>(Passenger.App.LiveTree.PropertyList<T> list, T row) where T : class
    {
        list.List.SelectedItem = row;
        Ui.Settle();
        return Ui.MenuOf(list.List);
    }
}
