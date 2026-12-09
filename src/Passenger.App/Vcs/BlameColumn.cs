using System.ComponentModel;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.App.Workspace;
using Passenger.Editor;

namespace Passenger.App.Vcs;

/// <summary>The gutter's annotations column at its left edge (Git blame): each line's commit muted, on a ground of its own
/// with a rule after it, as wide as the widest label of the file's commits drawn in the editor's font
/// (<see cref="BlameLabels.Distinct"/>), each label held to its ground; none while the file shows none. Read from the file
/// shown as it changes them, a row's label as it is drawn. A click on a line is <see cref="Pressed"/>'s.</summary>
public sealed class BlameColumn : IGutterColumn
{
    /// <summary>The room on a label's ground before it and after it, and the room left bare after the ground.</summary>
    private const double Before = Gaps.Normal;
    private const double After = Gaps.Tight;
    private const double Bare = Gaps.Small;

    /// <summary>How many widths are kept beside those of the labels shown before all are let go.</summary>
    private const int MostKeptBeside = 256;

    private readonly FollowedDocument file;

    /// <summary>How wide each label draws in <see cref="measuredFont"/>, so a label is laid out once for a font.</summary>
    private readonly Dictionary<string, double> widths = new(StringComparer.Ordinal);
    private IReadOnlyList<string>? measured;
    private GutterFont measuredFont;
    private double width;

    public BlameColumn() => file = FollowedDocument.OfProperties(OnFileChanged);

    public event EventHandler? Changed;

    /// <summary>A click on a line's annotation (from zero).</summary>
    public event EventHandler<int>? Pressed;

    /// <summary>Text per line, null for a line with none; empty for no column.</summary>
    public BlameLabels Labels => file.Document?.GutterAnnotations ?? BlameLabels.None;

    /// <summary>Shows a file's annotations, followed as it changes them; none for no file.</summary>
    public void Show(OpenDocument? document)
    {
        if (file.Show(document))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnFileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenDocument.GutterAnnotations))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>As wide as the widest label of the commits shown, each measured once for a font: the labels are measured
    /// again only as the commits the file's lines hold change, and only those not measured yet.</summary>
    public double Width(GutterFont font)
    {
        IReadOnlyList<string> distinct = Labels.Distinct;
        if (distinct.Count == 0)
        {
            return 0;
        }
        if (!ReferenceEquals(distinct, measured) || font != measuredFont)
        {
            // Another font's widths, or those of labels long gone (another file's), are let go.
            if (font != measuredFont || widths.Count > distinct.Count + MostKeptBeside)
            {
                widths.Clear();
            }
            double widest = 0;
            foreach (string label in distinct)
            {
                if (!widths.TryGetValue(label, out double wide))
                {
                    widths[label] = wide = font.Measure(label);
                }
                widest = Math.Max(widest, wide);
            }
            measured = distinct;
            measuredFont = font;
            width = Before + Math.Ceiling(widest) + After + Bare;
        }
        return width;
    }

    public void Draw(GutterFrame frame)
    {
        if (frame.Width <= 0)
        {
            return;
        }
        Rect strip = new(frame.Left, 0, Math.Max(0, frame.Width - Bare), frame.Height);
        frame.Context.FillRectangle(frame.Brush(TokenKeys.Editor_CurrentLine), strip);
        using DrawingContext.PushedState clip = frame.Context.PushClip(strip);
        BlameLabels labels = Labels;
        foreach (GutterLine shown in frame.Lines)
        {
            if (shown.Line >= labels.Count || labels[shown.Line] is not { Length: > 0 } label)
            {
                continue;
            }
            TextLine text = frame.Label(label, TokenKeys.Editor_LineNumber);
            text.Draw(frame.Context, new Point(frame.Left + Before, shown.Top + (frame.LineHeight - text.Height) / 2));
        }
    }

    public GutterAnswer Press(GutterPress press)
    {
        if (press.Click.Context || !press.OnStrip || Pressed is null)
        {
            return GutterAnswer.Passed;
        }
        Pressed(this, press.Click.Line);
        return GutterAnswer.Taken;
    }
}
