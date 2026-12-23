using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>The mark beside what is chosen, the one way every list, tree, drop-down, tab strip, stripe and toolbar toggle
/// shows its choice: a bar in the chosen mark's colour (Passenger.ChosenMark) along its host's start, or under it in a strip
/// of tabs (a place's at its foot too) or on a toolbar, on the host's straight edge clear of its rounded corners and beside
/// its words, so the choice reads at 3:1 on the page and on its ground whatever
/// that ground does. It spans its host whole; Shell.axaml shows it while the host is chosen and says which side it takes. A
/// row, tab or toggle is given it by its template (<see cref="Rows"/>, <see cref="Choices"/>, <see cref="Template"/>) or,
/// laid out by hand as a Border, by <see cref="Hold"/>.</summary>
public sealed class ChosenMark : Control
{
    /// <summary>How broad the bar is.</summary>
    public const double Breadth = 3;

    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<ChosenMark, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<Dock> SideProperty = AvaloniaProperty.Register<ChosenMark, Dock>(nameof(Side), Dock.Left);

    /// <summary>The host's corners, which the bar keeps clear of.</summary>
    public static readonly StyledProperty<CornerRadius> CornersProperty = AvaloniaProperty.Register<ChosenMark, CornerRadius>(nameof(Corners));

    static ChosenMark()
    {
        AffectsRender<ChosenMark>(FillProperty, SideProperty, CornersProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<ChosenMark>(false);
        // A screen reader hears the choice from its host's own state, never from a mark.
        AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<ChosenMark>(AccessibilityView.Raw);
    }

    /// <summary>A list's or a tree's row: the theme's template, its one presenter (PART_ContentPresenter, which each state
    /// restyles) beside the mark.</summary>
    public static IControlTemplate Rows { get; } = Template(null, foreground: false);

    /// <summary>A drop-down's choice, a stripe's button, a strip's tab or a toolbar's toggle: as <see cref="Rows"/>, the
    /// presenter taking its host's foreground as the theme's does.</summary>
    public static IControlTemplate Choices { get; } = Template(null, foreground: true);

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Dock Side
    {
        get => GetValue(SideProperty);
        set => SetValue(SideProperty, value);
    }

    public CornerRadius Corners
    {
        get => GetValue(CornersProperty);
        set => SetValue(CornersProperty, value);
    }

    /// <summary>The bar, in the mark's own coordinates (its host's): along its side between the corners there.</summary>
    public Rect Bar => BarIn(Bounds.Size, Corners, Side);

    /// <summary>The bar along a host of <paramref name="size"/> with <paramref name="corners"/>, on its <paramref name="side"/>
    /// between the corners there; none where they leave it no room.</summary>
    private static Rect BarIn(Size size, CornerRadius corners, Dock side)
    {
        Rect bar = side switch
        {
            Dock.Top => new Rect(corners.TopLeft, 0, size.Width - corners.TopLeft - corners.TopRight, Breadth),
            Dock.Bottom => new Rect(corners.BottomLeft, size.Height - Breadth, size.Width - corners.BottomLeft - corners.BottomRight, Breadth),
            Dock.Right => new Rect(size.Width - Breadth, corners.TopRight, Breadth, size.Height - corners.TopRight - corners.BottomRight),
            _ => new Rect(0, corners.TopLeft, Breadth, size.Height - corners.TopLeft - corners.BottomLeft),
        };
        return bar.Width >= Breadth && bar.Height >= Breadth ? bar : default;
    }

    /// <summary>A container's template with the mark beside its presenter: the presenter shows its host's content, or is
    /// one <paramref name="holding"/> makes, holding a row made once (ReusedRows); <paramref name="foreground"/> where the
    /// theme's presenter takes its host's foreground.</summary>
    public static IControlTemplate Template(Func<ContentPresenter>? holding, bool foreground) => new FuncControlTemplate<ContentControl>((_, _) =>
    {
        ContentPresenter presenter = holding?.Invoke() ?? new ContentPresenter();
        presenter.Name = "PART_ContentPresenter";
        presenter[!ContentPresenter.BackgroundProperty] = new TemplateBinding(TemplatedControl.BackgroundProperty);
        presenter[!ContentPresenter.BorderBrushProperty] = new TemplateBinding(TemplatedControl.BorderBrushProperty);
        presenter[!ContentPresenter.BorderThicknessProperty] = new TemplateBinding(TemplatedControl.BorderThicknessProperty);
        presenter[!ContentPresenter.CornerRadiusProperty] = new TemplateBinding(TemplatedControl.CornerRadiusProperty);
        presenter[!ContentPresenter.PaddingProperty] = new TemplateBinding(TemplatedControl.PaddingProperty);
        presenter[!ContentPresenter.VerticalContentAlignmentProperty] = new TemplateBinding(ContentControl.VerticalContentAlignmentProperty);
        presenter[!ContentPresenter.HorizontalContentAlignmentProperty] = new TemplateBinding(ContentControl.HorizontalContentAlignmentProperty);
        if (holding is null)
        {
            presenter[!ContentPresenter.ContentProperty] = new TemplateBinding(ContentControl.ContentProperty);
            presenter[!ContentPresenter.ContentTemplateProperty] = new TemplateBinding(ContentControl.ContentTemplateProperty);
        }
        if (foreground)
        {
            presenter[!ContentPresenter.ForegroundProperty] = new TemplateBinding(TemplatedControl.ForegroundProperty);
        }
        return new Panel { Children = { presenter, new ChosenMark { [!CornersProperty] = new TemplateBinding(TemplatedControl.CornerRadiusProperty) } } };
    });

    /// <summary>Gives a Border laid out by hand (an editor's tab, a table's row) its content beside the mark, which spans the
    /// Border whole, past its padding; Shell.axaml shows it while the Border is an open tab or a chosen row.</summary>
    public static void Hold(Border host, Control content)
    {
        ChosenMark mark = new() { [!CornersProperty] = host[!Border.CornerRadiusProperty] };
        mark.Bind(MarginProperty, host.GetObservable(Decorator.PaddingProperty, padding => new Thickness(-padding.Left, -padding.Top, -padding.Right, -padding.Bottom)));
        host.Child = new Panel { Children = { content, mark } };
    }

    /// <summary>A chosen row a control draws itself (a grid's), as a list's chosen row stands: the chosen row's ground within
    /// its corners and the mark beside it (<see cref="RowBar"/>), in the theme's colours as the control reads them while it
    /// draws (<paramref name="brush"/>, by their tokens).</summary>
    public static void DrawRow(DrawingContext context, Rect row, CornerRadius corners, Func<string, IBrush> brush, double markAt = 0)
    {
        context.DrawRectangle(brush(TokenKeys.RowSelected), null, new RoundedRect(row, corners));
        if (RowBar(row, corners, markAt) is { Width: > 0 } bar)
        {
            context.DrawRectangle(brush(TokenKeys.ChosenMark), null, bar, Breadth / 2, Breadth / 2);
        }
    }

    /// <summary>Where the mark of a chosen row a control draws itself stands: at its start, or <paramref name="markAt"/>
    /// further in where the row is scrolled sideways past its first column held in place; empty where the row is too small.</summary>
    public static Rect RowBar(Rect row, CornerRadius corners, double markAt = 0) =>
        BarIn(row.Size, corners, Dock.Left) is { Width: > 0 } bar ? bar.Translate(row.Position + new Vector(markAt, 0)) : default;

    protected override Size MeasureOverride(Size availableSize) => default;

    public override void Render(DrawingContext context)
    {
        if (Fill is { } fill && Bar is { Width: > 0 } bar)
        {
            context.DrawRectangle(fill, null, bar, Breadth / 2, Breadth / 2);
        }
    }
}
