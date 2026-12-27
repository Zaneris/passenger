using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>How many lines a change adds and removes ("+12 −3"), as every list of changed files, every folder of one and
/// every diff says it: muted, the side of none left out, nothing for a change of no lines, its tip and what a screen reader
/// hears in whole words; shown while Settings says so, in every window at once.</summary>
public sealed class LinesText : TextBlock
{
    /// <summary>The application's resource that hides them all, there only while Settings does.</summary>
    private static readonly object Hidden = new();

    private static readonly AttachedProperty<bool> ShownProperty = AvaloniaProperty.RegisterAttached<LinesText, Control, bool>("Shown");

    private LinesChanged? lines;

    public LinesText()
    {
        Classes.Add(StyleClasses.Muted);
        Classes.Add(StyleClasses.Caption);
        VerticalAlignment = VerticalAlignment.Center;
        Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        IsVisible = false;
        ShrinkingRow.SetKeepsWidth(this, true);
        ShrinkingRow.SetGoesWhole(this, true);
        Follow(this, Lay);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    /// <summary>The lines said, null for none.</summary>
    public LinesChanged? Lines
    {
        get => lines;
        set
        {
            if (value == lines)
            {
                return;
            }
            lines = value;
            Words? said = value is { IsNone: false } some ? Written(some) : null;
            ShownWords.Set(this, TextProperty, said);
            Words? spoken = value is { IsNone: false } heard ? Spoken(heard) : null;
            this[ShownWords.TipProperty] = spoken;
            this[ShownWords.NameProperty] = spoken;
            Lay();
        }
    }

    private void Lay() => IsVisible = lines is { IsNone: false } && AreShown(this);

    /// <summary>The lines as they are written: "+12 −3", "+12" or "−3".</summary>
    private static Words Written(LinesChanged lines)
    {
        List<Words> sides = [];
        if (lines.Added > 0)
        {
            sides.Add(Words.Joined(string.Empty, Words.Verbatim("+"), Numbers.Words(lines.Added)));
        }
        if (lines.Removed > 0)
        {
            sides.Add(Words.Joined(string.Empty, Words.Verbatim("−"), Numbers.Words(lines.Removed)));
        }
        return Words.Joined(" ", sides);
    }

    /// <summary>The lines in whole words: "12 lines added, 3 removed".</summary>
    public static Words Spoken(LinesChanged lines) => lines switch
    {
        { Removed: 0 } => VcsWords.ChangeAddsLines(lines.Added),
        { Added: 0 } => VcsWords.ChangeRemovesLines(lines.Removed),
        _ => VcsWords.ChangeAddsAndRemovesLines(added: lines.Added, removed: lines.Removed),
    };

    /// <summary>Whether they are shown where a control finds its resources, so a list counts none for nothing.</summary>
    public static bool AreShown(IResourceHost host) => !host.TryFindResource(Hidden, out _);

    /// <summary>Shows them in every window, or hides them.</summary>
    public static void Show(Application app, bool shown)
    {
        if (shown)
        {
            app.Resources.Remove(Hidden);
        }
        else
        {
            app.Resources[Hidden] = true;
        }
    }

    /// <summary>Runs <paramref name="turned"/> as Settings shows or hides them, while <paramref name="control"/> is in a window.</summary>
    public static void Follow(Control control, Action turned)
    {
        control.Bind(ShownProperty, control.GetResourceObservable(Hidden, found => found is not true), BindingPriority.Style);
        control.PropertyChanged += (_, e) =>
        {
            if (e.Property == ShownProperty)
            {
                turned();
            }
        };
    }
}
