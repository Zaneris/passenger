using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Charts;

/// <summary>A chart drawn on a <see cref="ValueScale"/>: the reading under the pointer named in its tip, which opens at the
/// pointer as every such tip does (<see cref="PointerTips"/>), and what the chart says of itself (its latest, least and most
/// values) read to a screen reader by its <see cref="ChartPeer"/>, told again as it changes; drawn again as the theme or
/// the language in force changes, its axis's words measured again with them. A tip following the pointer from reading to
/// reading opens again where the pointer is. Charts of one pane share one <see cref="AxisColumn"/>.</summary>
public abstract class ValueChart : Control
{
    /// <summary>The reading the tip names, or none (-1); <see cref="int.MinValue"/> once forgotten, so the next move names it.</summary>
    private int tipped = -1;

    /// <summary>Where the pointer stands over the chart, while it does.</summary>
    private Point? pointer;

    /// <summary>Each pen a frame draws with, by its colour token and thickness, with the brush it was made of.</summary>
    private readonly Dictionary<(string Token, double Thickness), (IBrush Brush, Pen Pen)> pens = [];

    protected ValueChart(bool fromZero)
    {
        Scale = new ValueScale { FromZero = fromZero };
        Tokens.Follow(this, Restyled);
    }

    /// <summary>The chart's one scale: its range, its values' words and its axis.</summary>
    public ValueScale Scale { get; }

    /// <summary>The column of axis words it shares with the other charts of its pane, so their plots line up; null for a
    /// column of its own.</summary>
    public AxisColumn? Column { get; init; }

    /// <summary>Where its plot's top and foot stand in it, which its axis's words stand level with.</summary>
    public virtual (double Top, double Foot) PlotEnds => (0, Bounds.Height);

    /// <summary>The control a screen reader meets in the chart's place, which gives its peer (<see cref="ChartPeer"/>); null
    /// for the chart itself.</summary>
    public Control? HeardAs { get; init; }

    /// <summary>What the chart says to a screen reader, in its peer's value; null while it has nothing to say.</summary>
    public abstract Words? Said { get; }

    /// <summary>The colour its axis is drawn in now (<see cref="ValueScale.Colour"/>).</summary>
    protected IBrush AxisColour => Tokens.Brush(this, ValueScale.Colour);

    /// <summary>The words its tip says now, or null while it says nothing.</summary>
    public string? Tip => ToolTip.GetTip(this) is { } tip ? tip.ToString() : null;

    /// <summary>The peer a reader was given for it, which hears its changes.</summary>
    internal ChartPeer? Peer { get; set; }

    /// <summary>The reading at a point of the chart, or -1 for none.</summary>
    public abstract int ReadingAt(Point point);

    /// <summary>A reading's words in its tip.</summary>
    protected abstract Words? TipOf(int reading);

    /// <summary>How wide its axis's words' column is, given its own words' width: its pane's column where it shares one.</summary>
    protected double AxisWidth(double own) => Column?.Of(this, own) ?? own;

    /// <summary>A pen of a colour token, made again only as the theme gives the token another brush, so a frame makes none.</summary>
    protected Pen PenOf(string token, double thickness)
    {
        IBrush brush = Tokens.Brush(this, token);
        if (!pens.TryGetValue((token, thickness), out (IBrush Brush, Pen Pen) kept) || !ReferenceEquals(kept.Brush, brush))
        {
            pens[(token, thickness)] = kept = (brush, new Pen(brush, thickness));
        }
        return kept.Pen;
    }

    /// <summary>Tells a reader what the chart says changed, while one was given its peer.</summary>
    protected void SaidChanged()
    {
        Peer?.Changed();
    }

    /// <summary>The readings moved under a resting pointer: the tip names the one under it now.</summary>
    protected void TipAgain()
    {
        if (pointer is Point at)
        {
            TipReading(ReadingAt(at), again: true);
        }
    }

    /// <summary>The readings are laid out anew: the pointer's next move names the one under it, even at the same place.</summary>
    protected void ForgetTip() => tipped = int.MinValue;

    /// <summary>The theme changed: drawn again in its colours.</summary>
    protected virtual void Restyled() => InvalidateVisual();

    /// <summary>The language in force changed: the axis's words, as wide as they now are, drawn again.</summary>
    protected virtual void FollowLanguage()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point at = e.GetPosition(this);
        pointer = at;
        TipReading(ReadingAt(at), again: false);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        pointer = null;
        TipReading(-1, again: false);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UiLanguage.Changed += LanguageChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UiLanguage.Changed -= LanguageChanged;
        Column?.Leave(this);
        base.OnDetachedFromVisualTree(e);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => HeardAs is null ? (Peer = new ChartPeer(this, this)) : base.OnCreateAutomationPeer();

    private void LanguageChanged(object? sender, EventArgs e)
    {
        Scale.Remeasure();
        FollowLanguage();
    }

    /// <summary>The tip names the reading, as words made only as the reading named changes (or the one named moved).</summary>
    private void TipReading(int reading, bool again)
    {
        if (reading == tipped && !again)
        {
            return;
        }
        tipped = reading;
        bool open = ToolTip.GetIsOpen(this);
        Words? words = reading < 0 ? null : TipOf(reading);
        ShownWords.Set(this, ToolTip.TipProperty, words);
        if (open && words is not null && !again)
        {
            // Opened again, so it stands at the pointer as it does for the reading it first named.
            ToolTip.SetIsOpen(this, false);
            ToolTip.SetIsOpen(this, true);
        }
    }
}

/// <summary>What a screen reader meets of a chart or a timeline: an image named as its host names it (the control in the
/// chart's place, <see cref="ValueChart.HeardAs"/>), whose read-only value is what it says of itself (a chart its latest,
/// least and most values, <see cref="ValueChart.Said"/>; a timeline what it spans and what is chosen), raised as changed as
/// that changes (<see cref="Changed"/>).</summary>
public sealed class ChartPeer : ControlAutomationPeer, IValueProvider
{
    private readonly Func<Words?> said;

    public ChartPeer(Control owner, ValueChart chart) : this(owner, () => chart.Said) => chart.Peer = this;

    /// <summary>The peer of a drawn control that says itself by <paramref name="said"/>, as a timeline does.</summary>
    public ChartPeer(Control owner, Func<Words?> said) : base(owner) => this.said = said;

    public bool IsReadOnly => true;

    public string? Value => said()?.Shown;

    /// <summary>Tells a reader what it says changed.</summary>
    public void Changed() => PeerChanges.Tell(this, ValuePatternIdentifiers.ValueProperty, null, Value);

    /// <summary>Refused: a chart's words are what it draws.</summary>
    [VerbatimWords("a screen reader's call refused, which UI Automation or AppKit carries to the reader as an error code, never as words")]
    public void SetValue(string? value) => throw new InvalidOperationException("A chart is read-only");

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    protected override bool IsContentElementCore() => true;

    protected override bool IsControlElementCore() => true;
}
