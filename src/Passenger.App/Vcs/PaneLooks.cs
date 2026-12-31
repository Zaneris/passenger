using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Editor;

namespace Passenger.App.Vcs;

/// <summary>How a diff's or a merge's lines are shown: whether those wider than their pane wrap, and whether whitespace is.</summary>
public readonly record struct PaneLook(bool SoftWrap, bool ShowWhitespaces);

/// <summary>The look the panes of a diff or a merge share, in that one alone: as Settings starts it, until its Settings menu or
/// the actions' keys turn it.</summary>
public sealed class PaneLooks(params CodeEditor[] panes)
{
    private PaneLook now;

    /// <summary>The look, put on every pane as it is set.</summary>
    public PaneLook Now
    {
        get => now;
        set
        {
            if (value == now)
            {
                return;
            }
            now = value;
            foreach (CodeEditor pane in panes)
            {
                pane.SoftWrap = value.SoftWrap;
                pane.ShowWhitespaces = value.ShowWhitespaces;
            }
            Changed?.Invoke(this, value);
        }
    }

    public bool SoftWrap
    {
        get => now.SoftWrap;
        set => Now = now with { SoftWrap = value };
    }

    public bool ShowWhitespaces
    {
        get => now.ShowWhitespaces;
        set => Now = now with { ShowWhitespaces = value };
    }

    /// <summary>The look was turned, which whoever shows the diff keeps for the views it makes after.</summary>
    public event EventHandler<PaneLook>? Changed;

    /// <summary>Soft-Wrap and Show Whitespaces in the Settings menu, each ticked while it is on, with its action's keys.</summary>
    public IEnumerable<MenuItem> Items() =>
    [
        ListMenus.Toggle(ActionTitles.SoftWrap, SoftWrap, on => SoftWrap = on, action: AppActions.SoftWrap),
        ListMenus.Toggle(ActionTitles.ShowWhitespaces, ShowWhitespaces, on => ShowWhitespaces = on, action: AppActions.ShowWhitespaces),
    ];
}
