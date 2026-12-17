using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Passenger.App.LiveTree;
using Passenger.Core;

namespace Passenger.App.ToolWindows;

/// <summary>The Properties window: the properties of what is chosen in the design the person works in (a form's component,
/// the XAML element at the caret, a Godot scene's node) or in a running app's Live Visual Tree, each one's own list shown
/// in it as that one takes it
/// (<see cref="Show"/>) and let go of as it leaves (<see cref="LetGo"/>); with none, what would show here. While it shows
/// only words (its own, or a list's saying nothing is chosen) its place asks no more height than they take.</summary>
public sealed class PropertiesView : Panel, Docking.IWantsWidth, Docking.IWantsHeight
{
    private readonly ContentControl shown = new();
    private readonly EmptyState placeholder = new(ToolWindowWords.PropertiesShowHere);

    public PropertiesView()
    {
        Children.Add(shown);
        Children.Add(placeholder);
        this.Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Panel));
        Show(null);
    }

    /// <summary>The list shown, or null.</summary>
    public Control? Shown => shown.Content as Control;

    /// <summary>What the window says in place of a list; null while one shows.</summary>
    public string? Said => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>The list of properties shown, whose widest name and words the window would stand no narrower than.</summary>
    private IPropertyList? listed;

    /// <summary>As wide as the list shown needs for every name whole (<see cref="PropertyColumns.Least"/>), and the words
    /// it or the window says in place of rows for none of their words cut, which the frame gives the window where it has the
    /// room, the names cut as the list cuts them where it has not.</summary>
    public double WidthWanted { get; private set; }

    public event EventHandler? WidthWantedChanged;

    /// <summary>Its words alone, read whole; else the list shown's own, where it says (the Live Visual Tree's with nothing
    /// chosen); else all its place has.</summary>
    public double HeightWanted { get; private set; } = double.PositiveInfinity;

    double Docking.IWantsHeight.HeightLeast => 0;

    /// <summary>Its words come whole or not at all, as do the list shown's where it says so.</summary>
    public bool WantedWhole => placeholder.IsVisible || Shown is Docking.IWantsHeight { WantedWhole: true };

    public event EventHandler? HeightWantedChanged;

    protected override Size MeasureOverride(Size availableSize)
    {
        // Its words read whole first, as a short place's own measure cuts them; a list's want once the list is measured.
        placeholder.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        double words = placeholder.IsVisible ? placeholder.DesiredSize.Height : 0;
        Size measured = base.MeasureOverride(availableSize);
        double wanted = placeholder.IsVisible ? words : Shown is Docking.IWantsHeight list ? list.HeightWanted : double.PositiveInfinity;
        if (wanted != HeightWanted && !(Math.Abs(wanted - HeightWanted) <= 0.5))
        {
            HeightWanted = wanted;
            HeightWantedChanged?.Invoke(this, EventArgs.Empty);
        }
        // What it says comes whole as its words change, which measures it again.
        FollowLeast();
        return measured;
    }

    /// <summary>The list shown wants another height: measured again, its want is read.</summary>
    private void OnListWanted(object? sender, EventArgs e) => InvalidateMeasure();

    /// <summary>Shows a design's list of properties, or none.</summary>
    public void Show(Control? list)
    {
        if (Shown is Docking.IWantsHeight was)
        {
            was.HeightWantedChanged -= OnListWanted;
        }
        if (list is Docking.IWantsHeight wants)
        {
            wants.HeightWantedChanged += OnListWanted;
        }
        shown.Content = list;
        shown.IsVisible = list is not null;
        placeholder.IsVisible = list is null;
        if (listed is not null)
        {
            listed.Columns.LeastChanged -= FollowLeast;
        }
        listed = list is null ? null : list as IPropertyList ?? list.GetLogicalDescendants().OfType<IPropertyList>().FirstOrDefault();
        if (listed is not null)
        {
            listed.Columns.LeastChanged += FollowLeast;
        }
        FollowLeast();
    }

    private void FollowLeast()
    {
        double wanted = Math.Max(listed?.Columns.Least ?? 0, placeholder.IsVisible ? placeholder.Least : listed?.WordsLeast ?? 0);
        if (wanted != WidthWanted)
        {
            WidthWanted = wanted;
            WidthWantedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A design's list let go of as what it lists is no longer the person's: none shows where it showed.</summary>
    public void LetGo(Control list)
    {
        if (Shown == list)
        {
            Show(null);
        }
    }
}
