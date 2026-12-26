using System.ComponentModel;
using Avalonia;
using Avalonia.Media.TextFormatting;
using Passenger.App.Testing;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Profiling;

/// <summary>A line's share of a recording's time (from 0 to 1), by its number (from one): the time it was on the stack, in
/// itself or in what it called.</summary>
public readonly record struct LineTime(int Line, double Share);

/// <summary>An open file's lines with their shares of the recording shown, carried with its text as it is edited.</summary>
public sealed class TimedLines(TextDocument text, IReadOnlyList<LineTime> timed) : MarkedLines<LineTime>(text, timed.Select(l => (l.Line, l)));

/// <summary>The gutter's column of a recording's time, left of the line numbers: each line's share of it while the
/// recording is open in the profiler window, the heavy ones strong. It takes no room in a file with none, and draws from
/// the file's lines on screen alone.</summary>
public sealed class TimeColumn : IGutterColumn
{
    /// <summary>The widest share there is, as every share is written.</summary>
    private const string Widest = "100.0%";

    /// <summary>A share's size beside the code's, and the share from which it is strong.</summary>
    private const double Scale = 0.85;
    private const double Heavy = 0.1;

    private readonly FollowedDocument file;
    private GutterFont font;
    private double width;

    public TimeColumn() => file = FollowedDocument.OfProperties(OnFileChanged);

    public event EventHandler? Changed;

    /// <summary>The shares of the file shown, none while no recording open holds any of its lines.</summary>
    public TimedLines? Lines => file.Document?.Times;

    public void Show(OpenDocument? document)
    {
        if (file.Show(document))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnFileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenDocument.Times))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public double Width(GutterFont drawn)
    {
        if (Lines is not { Count: > 0 })
        {
            return 0;
        }
        if (drawn != font)
        {
            font = drawn;
            width = Math.Ceiling(drawn.Measure(Widest) * Scale) + Gaps.Small + Gaps.Normal;
        }
        return width;
    }

    public void Draw(GutterFrame frame)
    {
        if (Lines is not { Count: > 0 } lines)
        {
            return;
        }
        for (int at = lines.From(frame.First); at < lines.Count; at++)
        {
            int line = lines.LineOf(at);
            if (line > frame.Last)
            {
                break;
            }
            if (lines.Stands(at) && !frame.IsHidden(line))
            {
                bool heavy = lines[at].Share >= Heavy;
                TextLine text = frame.Label(Numbers.Percent(100 * lines[at].Share, 1).Shown, heavy ? TokenKeys.Editor_LineNumberCurrent : TokenKeys.Editor_LineNumber, Scale, heavy);
                text.Draw(frame.Context, new Point(frame.Left + frame.Width - Gaps.Normal - text.Width, frame.TopOf(line) + ((frame.LineHeight - text.Height) / 2)));
            }
        }
    }

    public GutterAnswer Press(GutterPress press) => GutterAnswer.Passed;
}
