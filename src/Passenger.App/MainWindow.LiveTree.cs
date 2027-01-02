using Passenger.App.LiveTree;

namespace Passenger.App;

/// <summary>The window's Live Visual Tree (<see cref="LiveTreeController"/>), over its session.</summary>
public partial class MainWindow
{
    private LiveTreeController? liveTree;

    /// <summary>The Live Visual Tree tool window.</summary>
    public LiveTreeView LiveTree => liveTree!.View;

    /// <summary>The element chosen in the Live Visual Tree, as the Properties window shows it.</summary>
    public LiveDetailsView LiveDetails => liveTree!.DetailsView;

    /// <summary>The Avalonia or WPF app the Live Visual Tree follows, or null.</summary>
    public LiveApp? LiveApp => liveTree!.App as LiveApp;

    /// <summary>What the Live Visual Tree follows: an Avalonia or WPF app, or a Godot game; null for nothing.</summary>
    public ILiveTreeSource? LiveSource => liveTree!.App;

    /// <summary>What Keep of a running game's value will write, shown before it writes, while it is.</summary>
    public Godot.GodotKeepPreview? KeepPreview => liveTree!.Previewing;

    /// <summary>The values a Godot game that ended changed and did not keep, while the Live Visual Tree lists them.</summary>
    public Godot.GodotUnkeptPanel? Unkept => liveTree!.Unkept;

    /// <summary>The inspector in the debugged app told of the property breakpoints as they are now: what an agent's
    /// debug_breakpoint waits for.</summary>
    internal Task PropertyWatches => liveTree!.Watching;

    /// <summary>A debugged app's binding values in its .axaml files.</summary>
    private BindingValuesController? bindingValues;

    /// <summary>The binding values after the .axaml lines shown, which an agent's debug_state reads as the editor shows them.</summary>
    internal BindingValuesController BindingValues => bindingValues!;

    /// <summary>A running Godot game's values after its scripts' members in the code.</summary>
    private Godot.GodotLiveValues? godotValues;

    /// <summary>A running Godot game's values after the members of the scripts shown.</summary>
    public Godot.GodotLiveValues GodotValues => godotValues!;

    /// <summary>Avalonia's renderer debug overlays in the apps Run, Debug and Profile launch.</summary>
    private OverlaysCommands? overlays;

    private void AddLiveTree()
    {
        liveTree = new LiveTreeController(new LiveTreeParts(Dock, actions!, text => Say(text), why => Refuse(why), NavigateTo, Editors, async (name, changes) => await Assist.ApplyFileChangesAsync(name, changes),
            popups.ShowUnder, () => popups.Close(), list => ShowProperties(list, running: true), LetGoOfProperties, UnityMessengerPlay, name => IdeErrors.Observe(DebugRunAsync(name))));
        Bottom.RunWindow.PartShown += (_, _) => session.RunShownChanged();
        bindingValues = new BindingValuesController(Editors, liveTree);
        godotValues = new Godot.GodotLiveValues(Editors, liveTree) { On = settings.GodotLiveValues };
        overlays = new OverlaysCommands(new OverlaysParts(Bottom, actions!, text => Say(text), why => Refuse(why)));
        overlays.Bind(session);
        gameAudio = new Godot.GameAudioCommands(new Godot.GameAudioParts(Bottom.Debug.GameAudio, actions!, text => Say(text), why => Refuse(why), () => AgentsOwn));
        gameAudio.Bind(session);
    }

    /// <summary>The app the Live Visual Tree shows from a run debugged instead: what stopped it, if anything, goes to the
    /// status bar.</summary>
    private async Task DebugRunAsync(string name)
    {
        if (await buildRun.DebugRunAsync(name) is { } problem)
        {
            Say(problem);
        }
    }

    /// <summary>The audio of the Godot game a Debug tab debugs, muted from the Debug window.</summary>
    private Godot.GameAudioCommands? gameAudio;
}
