using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A button that runs one of the window's actions (the toolbar's Build, Run, Debug, Stop): a click asks for the
/// action as its keys do, it greys as its action does, its tip saying why (<see cref="Follow"/>), and from the moment its
/// work begins until it is done the button shows it, a ring turning round its icon and its tip saying the stage. One call
/// per button, so a new button gets it all.</summary>
public static class ActionButtons
{
    /// <summary>How far the ring stands out from the icon it surrounds on every side.</summary>
    private const double RingOutset = 5;

    /// <summary>The id of the action a button runs, as <see cref="Bind"/> set it.</summary>
    public static readonly AttachedProperty<string?> ActionProperty =
        AvaloniaProperty.RegisterAttached<Button, string?>("Action", typeof(ActionButtons));

    public static string? GetAction(Button button) => button.GetValue(ActionProperty);

    /// <summary>Set on a button from the moment its action's work begins until it is done.</summary>
    private static readonly AttachedProperty<bool> WorkingProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Working", typeof(ActionButtons));

    /// <summary>Whether the button shows its action's work under way.</summary>
    public static bool IsWorking(Control button) => button.GetValue(WorkingProperty);

    /// <summary>The buttons bound to each window's actions (<see cref="Bind"/>), which <see cref="Follow"/> greys.</summary>
    private static readonly ConditionalWeakTable<ActionRegistry, List<(Button Button, string Id)>> Bound = [];

    /// <summary>Makes the button run the action through <paramref name="request"/> (the window's, which says why one cannot
    /// run) and show its work, its tip naming the action's keys (<see cref="ActionTips"/>) after the words it was given,
    /// else the action's title.</summary>
    public static void Bind(Button button, string id, ActionRegistry actions, Func<string, bool> request)
    {
        button.Click += (_, _) => request(id);
        Words? own = ShownWords.Of(button, ToolTip.TipProperty);
        Words? given = own ?? (Words?)(ToolTip.GetTip(button) as string);
        if (own is not null)
        {
            // ActionTips says them from here, with the action's keys, again as the language changes.
            ShownWords.Set(button, ToolTip.TipProperty, null);
        }
        ActionTips.Set(button, id, given ?? actions[id]?.Title ?? id);
        Greys(button, id, actions);
    }

    /// <summary>Has a button that asks for its action its own way (a tool window's, made by ToolButtons.Of over the action,
    /// its tip naming the action's keys already) grey as the action does and show its work, as a bound one does: as it
    /// comes into the window too, since a view first shown may come after the window's buttons were last greyed.</summary>
    public static void Greys(Button button, string id, ActionRegistry actions)
    {
        Show(button, id, actions);
        Bound.GetOrCreateValue(actions).Add((button, id));
        button.AttachedToVisualTree += (_, _) =>
        {
            if (!IsUnderWay(button, id, actions))
            {
                Grey(button, id, actions, actions.Context());
            }
        };
    }

    /// <summary>Each button bound to the window's actions greyed as its action is now, in the window's context, its tip
    /// saying why after its name and keys (<see cref="ToolButtons.Grey"/>), set only where that changed: the one way a
    /// bound button greys, asked again as what greys an action changes. One whose action's work is under way keeps its
    /// ring and stage until the work ends.</summary>
    public static void Follow(ActionRegistry actions)
    {
        if (!Bound.TryGetValue(actions, out List<(Button Button, string Id)>? bound))
        {
            return;
        }
        ActionContext context = actions.Context();
        foreach ((Button button, string id) in bound)
        {
            if (!IsUnderWay(button, id, actions))
            {
                Grey(button, id, actions, context);
            }
        }
    }

    /// <summary>Whether a button's action's work is under way, as its ring shows or is about to: a button bound after what
    /// greys the rest hears of the work later than that does, and greyed by it would take no second asking (a Stop's).</summary>
    private static bool IsUnderWay(Button button, string id, ActionRegistry actions) => IsWorking(button) || actions.Work.Of(actions[id]?.WorkId ?? id) is not null;

    /// <summary>One bound button greyed as its action is now in <paramref name="context"/>, set only where that changed.</summary>
    private static void Grey(Button button, string id, ActionRegistry actions, ActionContext context)
    {
        Words? why = actions.WhyNot(id, context);
        if (button.IsEnabled != (why is null) || !Equals(ToolButtons.WhyGreyed(button), why))
        {
            ToolButtons.Grey(button, why, ActionTips.Said(button));
        }
    }

    /// <summary>Marks a tool window's button as running an action it asks for its own way, so the window shows that
    /// action's work on it (<see cref="ShowMarked"/>).</summary>
    public static void Mark(Button button, string id) => button.SetValue(ActionProperty, id);

    /// <summary>Shows each marked button's action's work on it, in what a window hosts.</summary>
    public static void ShowMarked(Avalonia.LogicalTree.ILogical within, ActionRegistry actions)
    {
        foreach (Button button in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(within).OfType<Button>().ToList())
        {
            if (GetAction(button) is { } id)
            {
                Show(button, id, actions);
            }
        }
    }

    /// <summary>Has the button show its action's work: a ring round its icon and the stage in its tip while it works.</summary>
    private static void Show(Button button, string id, ActionRegistry actions)
    {
        button.SetValue(ActionProperty, id);
        Words? tip = ShownWords.Of(button, ToolTip.TipProperty) ?? ToolTip.GetTip(button) as string;
        void Show()
        {
            Working? under = actions.Work.Of(actions[id]?.WorkId ?? id);
            button.SetValue(WorkingProperty, under is not null);
            // A tip naming the action's keys names those of the keymap in force now.
            Words? words = ActionTips.Said(button) ?? tip;
            ShownWords.Set(button, ToolTip.TipProperty, under is null ? ToolButtons.Refusing(button, words) : WindowWords.WorkingTip(words ?? Words.Verbatim(string.Empty), under.Stage));
            Ring(button, under is not null);
            // A bound button's work ended: greyed as its action is now, whichever heard the work's end first.
            if (under is null && Bound.TryGetValue(actions, out List<(Button Button, string Id)>? bound) && bound.Contains((button, id)))
            {
                Grey(button, id, actions, actions.Context());
            }
        }
        actions.Work.Changed += (_, change) =>
        {
            if (change.Work.Id == (actions[id]?.WorkId ?? id))
            {
                Show();
            }
        };
    }

    /// <summary>Shows a ring turning round a button's icon, or takes it away: over the icon, standing out past it without
    /// growing the button, so nothing beside it moves. A working action's button shows it (<see cref="Bind"/>), as does a
    /// toggle while what it turns on works.</summary>
    public static void Ring(Button button, bool on)
    {
        Control? mark = button.Content is WordedIcon worded ? worded.Icon : button.Content as Control;
        if (on && mark is not null and not Panel { Children: [_, WorkingRing] })
        {
            WorkingRing ring = new() { Margin = new Thickness(-RingOutset), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            Put(null);
            Put(new Panel { Children = { mark, ring } });
        }
        else if (!on && mark is Panel { Children: [Control own, WorkingRing] } shown)
        {
            shown.Children.Clear();
            Put(own);
        }

        // Round the icon alone where a word stands beside it.
        void Put(Control? shown)
        {
            if (button.Content is WordedIcon held)
            {
                held.Icon = shown;
            }
            else
            {
                button.Content = shown;
            }
        }
    }
}
