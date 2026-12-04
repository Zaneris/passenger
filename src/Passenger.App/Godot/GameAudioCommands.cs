using Avalonia.Controls.Primitives;
using Passenger.App.Debugging;
using Passenger.App.LiveTree;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Godot;

/// <summary>What a window lends a game's audio: its Debug window's toolbar toggle, its actions, the status bar (its
/// refusals heard at once), and whether it is an agent's own.</summary>
public sealed record GameAudioParts(ToggleButton Toggle, ActionRegistry Actions, Action<Words> Say, Action<Words> Refuse, Func<bool> AgentsOwn);

/// <summary>The audio of the game a Debug tab debugs, a Godot game or the Unity Editor's Play mode, muted and let play again from
/// the Debug window's toolbar (the toggle there while the chosen tab's program is a game, pressed while it is muted) or Mute
/// Game Audio, through Godot's own debug mute or the Unity Editor's Mute Audio: the game plays on, silent. What the person
/// chooses for a Godot game is kept with the folder, and each debugging of a game there starts so (Unity keeps its own); a
/// game an agent starts starts muted, whatever the folder keeps, and an agent's choice is not kept. A UI-thread object.</summary>
public sealed class GameAudioCommands
{
    private readonly GameAudioParts parts;
    private ProjectSession? session;
    private ILiveGame? followed;

    public GameAudioCommands(GameAudioParts parts)
    {
        this.parts = parts;
        parts.Toggle.IsVisible = false;
        parts.Toggle.Click += (_, _) =>
        {
            if (parts.Actions.Run(AppActions.MuteGameAudio) is { } why)
            {
                parts.Refuse(why);
            }
            Show();
        };
        parts.Actions.Add(new IdeAction(AppActions.MuteGameAudio, ActionTitles.MuteGameAudio, ActionGroups.Debug, context => IdeErrors.Observe(ToggleAsync(context.ByAgent)))
        {
            TitleIn = _ => Game() is { AudioMuted: true } ? ActionTitles.UnmuteGameAudio : ActionTitles.MuteGameAudio,
            IsChecked = _ => Game() is { AudioMuted: true },
            WhyNot = _ => Game() is null ? GodotWording.NoGameDebugged : null,
        });
    }

    /// <summary>The window follows a session from now: its Debug tabs and the games its launches start.</summary>
    public void Bind(ProjectSession next)
    {
        UiThread.Check();
        if (session is { } previous)
        {
            previous.Debug.SelectionChanged -= OnChanged;
            previous.Debug.TabsChanged -= OnChanged;
            previous.LiveAppChanged -= OnChanged;
            previous.GameStarted -= OnGameStarted;
        }
        session = next;
        next.Debug.SelectionChanged += OnChanged;
        next.Debug.TabsChanged += OnChanged;
        next.LiveAppChanged += OnChanged;
        next.GameStarted += OnGameStarted;
        Show();
    }

    /// <summary>A game launched starts muted where an agent launched it (in its own window, or by a call it made), or where it
    /// is debugged and the folder keeps its games muted.</summary>
    private void OnGameStarted(object? sender, GodotGame game)
    {
        // Its session is given once its debugger has started, after it may have connected.
        game.DebuggedChanged += OnChanged;
        if (parts.AgentsOwn() || Mcp.AgentCall.Current is not null || (game.ScriptsDebugged && session?.State?.Godot.Value.AudioMuted == true))
        {
            game.StartMuted();
        }
    }

    private void OnChanged(object? sender, EventArgs e) => Show();

    /// <summary>The toggle shown while the chosen Debug tab's program is a game that runs, pressed while it is muted.</summary>
    private void Show()
    {
        ILiveGame? game = Game();
        if (followed != game)
        {
            if (followed is not null)
            {
                followed.StateChanged -= OnChanged;
                followed.AudioChanged -= OnChanged;
            }
            followed = game;
            if (game is not null)
            {
                game.StateChanged += OnChanged;
                game.AudioChanged += OnChanged;
            }
        }
        parts.Toggle.IsVisible = game is not null;
        parts.Toggle.IsChecked = game is { AudioMuted: true };
    }

    /// <summary>The game the chosen Debug tab debugs (its C#, or its GDScript beside), or the Unity Editor's Play mode where the
    /// tab debugs the editor, while it has not ended.</summary>
    private ILiveGame? Game()
    {
        if (session is not { Debug.Chosen: { } chosen } current)
        {
            return null;
        }
        return (ILiveGame?)current.Games.FirstOrDefault(g => g.State != LiveAppState.Ended && g.Debugged is { } debugged && current.Debug.TabOf(debugged) is { } tab
            && (tab == chosen || chosen.Companion == tab || tab.Companion == chosen))
            ?? (current.UnityPlay is { State: not LiveAppState.Ended } play && current.Debug.SessionOfProcess(play.ProcessId) is { } editor
                && current.Debug.TabOf(editor) == chosen ? play : null);
    }

    /// <summary>The chosen tab's game muted, or let play again; the person's choice kept with the folder for its later debugging.</summary>
    private async Task ToggleAsync(bool byAgent)
    {
        if (Game() is not { } game || session is not { } current)
        {
            return;
        }
        bool muted = !game.AudioMuted;
        using Working? work = parts.Actions.Work.Begin(AppActions.MuteGameAudio, muted ? GodotWording.MutingGame(game.Name) : GodotWording.UnmutingGame(game.Name), stoppable: false);
        try
        {
            await game.MuteAudioAsync(muted);
        }
        catch (LiveAppException failed)
        {
            work?.Tell(false, LiveTreeWords.Titled(ActionTitles.MuteGameAudio, failed.Why));
            parts.Refuse(LiveTreeWords.Titled(ActionTitles.MuteGameAudio, failed.Why));
            return;
        }
        bool kept = game is GodotGame && !byAgent && Mcp.AgentCall.Current is null && current.State is not null;
        if (kept)
        {
            current.State!.Godot.Set(current.State.Godot.Value with { AudioMuted = muted });
        }
        Words said = muted ? kept ? GodotWording.AudioMutedKept(game.Name) : GodotWording.AudioMuted(game.Name)
            : kept ? GodotWording.AudioPlaysKept(game.Name) : GodotWording.AudioPlays(game.Name);
        work?.Tell(true, said);
        parts.Say(said);
        Show();
    }
}
