using Passenger.Core;

namespace Passenger.App.Godot;

/// <summary>Places in Godot's editor a message sends a person to, each step in the words Godot's editor shows.</summary>
public static class GodotEditorPlaces
{
    /// <summary>Where Godot's editor makes and edits export presets: Project | Export.</summary>
    public static Words Export => PlacePath.Of(GodotWording.ProjectMenu, GodotWording.ExportItem);

    /// <summary>Godot's editor's own settings: Editor | Editor Settings.</summary>
    public static Words EditorSettings => PlacePath.Of(GodotWording.EditorMenu, GodotWording.EditorSettingsItem);

    /// <summary>The scene a game starts in: Project Settings | Application | Run | Main Scene.</summary>
    public static Words MainScene => PlacePath.Of(GodotWording.ProjectSettingsItem, GodotWording.ApplicationSection, GodotWording.RunSection, GodotWording.MainSceneSetting);
}
