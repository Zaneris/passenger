using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Whether the work in this flow is an attached agent's beside the person, flowing into what it starts on the
/// window's thread and off it: an agent's tool call (<see cref="Beside"/>) shows a tool window or a file behind, never
/// bringing a window forward or taking the keys; an action an agent runs (ide_action, <see cref="Act"/>) opens no popup,
/// menu or modal dialog and moves no keys from where the person has them, as it runs or in the work it starts (the one
/// check of each, <see cref="Install"/>); a window that asks, opened by that work later, comes without the keys; and its
/// input into Passenger's own windows (<see cref="Input"/>) does nothing only the person does (<see cref="PersonsAlone"/>).</summary>
public static class AgentAsks
{
    private static readonly AsyncLocal<bool> beside = new();
    private static readonly AsyncLocal<Acting?> acting = new();
    private static readonly AsyncLocal<Acting?> inputting = new();

    /// <summary>Whether this flow is an attached agent's tool call, or work it started.</summary>
    public static bool Beside => beside.Value;

    /// <summary>Marks the rest of an async method's flow (a tool call's) as an attached agent's; its caller's is left as it was.</summary>
    public static void Call() => Go(true);

    /// <summary>Marks the rest of an async method's flow as an attached agent's or as the person's, for what is heard later in
    /// the flow of whoever started it: a program's stop, which is theirs who last set it going.</summary>
    public static void Go(bool agents) => beside.Value = agents;

    /// <summary>Whether this is an attached agent's doing, which then leaves what has the person's keys as it stands, the agent
    /// told so where its action is still running.</summary>
    public static bool LeavesKeys(bool held)
    {
        if (!beside.Value || !held)
        {
            return false;
        }
        if (acting.Value is { Running: true } act)
        {
            act.Refused = Refusals.PersonsKeys.English;
        }
        return true;
    }

    /// <summary>The process's checks of what an agent's action opens or focuses, wherever the IDE opens it: a focus move
    /// away from the person's keys is cancelled, a popup of Avalonia's (a menu, a flyout) closes as it opens, refused, and
    /// a modal dialog, which would hold the person's window until answered, is refused before it shows. Added once.</summary>
    public static void Install()
    {
        InputElement.LosingFocusEvent.AddClassHandler<TopLevel>((_, e) => KeepKeys(e), handledEventsToo: true);
        Avalonia.Controls.Primitives.Popup.IsOpenProperty.Changed.AddClassHandler<Avalonia.Controls.Primitives.Popup>(Opened);
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => Modal(window), handledEventsToo: true);
    }

    /// <summary>Runs an action an attached agent asks for, its flow and what it starts marked so; null once it has run, else
    /// why it was refused as it ran (a popup, menu or dialog asked for at once). On the window's thread.</summary>
    public static string? Act(Action run)
    {
        Acting? was = acting.Value;
        bool wasBeside = beside.Value;
        Acting act = new();
        acting.Value = act;
        beside.Value = true;
        try
        {
            run();
            return act.Refused;
        }
        catch (AgentRefusedException refused)
        {
            return refused.Message;
        }
        finally
        {
            act.Running = false;
            acting.Value = was;
            beside.Value = wasBeside;
        }
    }

    /// <summary>Delivers an attached agent's input into Passenger's own windows (app_click, app_key, app_type and app_scroll
    /// on app ide, <see cref="LiveTree.LiveApp.Own"/>), its flow and the work it starts marked so; null once delivered, else
    /// why something only the person does was refused as it was (<see cref="PersonsAlone"/>). On the window's thread.</summary>
    public static string? Input(Action deliver)
    {
        Acting? was = inputting.Value;
        Acting input = new();
        inputting.Value = input;
        try
        {
            deliver();
            return input.Refused;
        }
        finally
        {
            input.Running = false;
            inputting.Value = was;
        }
    }

    /// <summary>Whether this flow is an attached agent's input into Passenger's own windows, or work it started
    /// (<see cref="Input"/>).</summary>
    public static bool Inputting => inputting.Value is not null;

    /// <summary>Whether what only the person does (trusting a folder) is refused here: in an attached agent's input into
    /// Passenger's own windows or the work it started (<see cref="Input"/>), the agent told <paramref name="why"/> where its
    /// input is still being delivered; false in any other flow.</summary>
    public static bool PersonsAlone(Words why)
    {
        if (inputting.Value is not { } input)
        {
            return false;
        }
        if (input.Running)
        {
            input.Refused ??= why.English;
        }
        return true;
    }

    /// <summary>Refuses a popup in an agent's action's flow, the action ending there as one canceled, the agent told why
    /// (<see cref="Said"/>).</summary>
    public static void Popup()
    {
        if (acting.Value is { } act)
        {
            Said(act);
            throw new AgentRefusedException(Refusals.AsksThePerson.English);
        }
    }

    /// <summary>Whether a popup is refused, being asked for in an agent's action's flow, the agent told why (<see cref="Said"/>):
    /// its host then answers it as the person's Escape would, without showing it.</summary>
    public static bool Refused()
    {
        if (acting.Value is not { } act)
        {
            return false;
        }
        Said(act);
        return true;
    }

    /// <summary>Tells the agent its action asked the person: as its refusal while the action still runs, else to the work it
    /// holds, which its ide_action waits for (<see cref="ActionWork.Tell"/>).</summary>
    private static void Said(Acting act)
    {
        if (act.Running)
        {
            act.Refused = Refusals.AsksThePerson.English;
        }
        else
        {
            ActionWork.Tell(false, Refusals.AsksThePerson);
        }
    }

    /// <summary>For a dialog or window that asks the person: refused as an agent's action runs, the agent told why; asked
    /// later by work an agent's action started, whether it comes without the keys.</summary>
    public static bool Dialog()
    {
        if (acting.Value is { Running: true } act)
        {
            // Said too, as the action may ask in a task of its own, which no one hears end.
            Said(act);
            throw new AgentRefusedException(Refusals.AsksThePerson.English);
        }
        return acting.Value is not null;
    }

    /// <summary>Leaves the keys where the person has them as an agent's tool call or action moves them: what would take them (a
    /// find bar's box, a tool window's) shows without them. Keys gone with what held them may go elsewhere, and its input
    /// into Passenger's own windows, which the person allowed by itself, moves them as a press does.</summary>
    private static void KeepKeys(FocusChangingEventArgs e)
    {
        if ((acting.Value is not null || beside.Value && inputting.Value is null) && e.OldFocusedElement is Visual { IsEffectivelyVisible: true } had && TopLevel.GetTopLevel(had) is not null)
        {
            e.TryCancel();
        }
    }

    /// <summary>Closes a popup of Avalonia's an agent's action opened (a context menu, a menu flyout) as it opens, before it
    /// is drawn: the agent told it was refused where the action was still running.</summary>
    private static void Opened(Avalonia.Controls.Primitives.Popup popup, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && Refused())
        {
            popup.IsOpen = false;
        }
    }

    /// <summary>Refuses a modal dialog an agent's action would show, as it runs or later, before it shows, the agent told why
    /// (<see cref="Said"/>).</summary>
    private static void Modal(Window window)
    {
        if (acting.Value is { } act && window.IsDialog)
        {
            Said(act);
            throw new AgentRefusedException(Refusals.AsksThePerson.English);
        }
    }

    /// <summary>One agent's action or input: whether it is still running on the window's thread, and what it was refused
    /// meanwhile.</summary>
    private sealed class Acting
    {
        public bool Running { get; set; } = true;

        public string? Refused { get; set; }
    }
}

/// <summary>A popup or dialog an attached agent's action would have opened, refused: a cancellation, so work awaiting it
/// ends as the person's Cancel ends it, and nothing reports it as the IDE's error.</summary>
public sealed class AgentRefusedException(string why) : OperationCanceledException(why);
