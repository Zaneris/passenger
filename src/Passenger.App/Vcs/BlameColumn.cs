using System.ComponentModel;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.App.Workspace;
using Passenger.Editor;

namespace Passenger.App.Vcs;

/// <summary>The gutter's annotations column at its left edge (Git blame): each line's commit muted, on a ground of its own
/// with a rule after it, as wide as the widest rendered label (<see cref="BlameLabels.Distinct"/>); none while the file
/// shows none. Read from the file shown as it changes them, a row's label as it is drawn. A click on a line is
/// <see cref="Pressed"/>'s.</summary>
public sealed class BlameColumn : IGutterColumn
{
    private const double TextPad = Gaps.Normal;
    private const double StripGap = Gaps.Small;

    private readonly FollowedDocument file;
    private readonly Dictionary<string, double> measuredLabels = new(StringComparer.Ordinal);
    private BlameLabels? cachedFor;
    private GutterFont cachedFont;
    private double cachedWidth;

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
            Measure();
        }
    }

    private void OnFileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenDocument.GutterAnnotations))
        {
            Measure();
        }
    }

    /// <summary>Invalidates the cached column width and has the editor measure and draw again.</summary>
    private void Measure()
    {
        cachedFor = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public double Width(GutterFont font)
    {
        BlameLabels labels = Labels;
        if (labels.Count == 0 || labels.Distinct.Count == 0)
        {
            cachedFor = labels;
            cachedFont = font;
            cachedWidth = 0;
            return 0;
        }
        if (ReferenceEquals(labels, cachedFor) && font == cachedFont)
        {
            return cachedWidth;
        }
        if (font != cachedFont || measuredLabels.Count > 512)
        {
            measuredLabels.Clear();
            cachedFont = font;
        }
        double widest = 0;
        foreach (string text in labels.Distinct)
        {
            if (!measuredLabels.TryGetValue(text, out double width))
            {
                width = font.Measure(text);
                measuredLabels[text] = width;
            }
            if (width > widest)
            {
                widest = width;
            }
        }
        cachedFor = labels;
        cachedWidth = widest > 0 ? Math.Ceiling(widest) + (TextPad * 2) + StripGap : 0;
        return cachedWidth;
    }

    public void Draw(GutterFrame frame)
    {
        if (frame.Width <= 0)
        {
            return;
        }
        Rect strip = new(frame.Left, 0, Math.Max(0, frame.Width - StripGap), frame.Height);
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
            text.Draw(frame.Context, new Point(frame.Left + TextPad, shown.Top + (frame.LineHeight - text.Height) / 2));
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
