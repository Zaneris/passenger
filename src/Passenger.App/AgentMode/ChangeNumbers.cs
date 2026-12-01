using Avalonia;
using Avalonia.Media.TextFormatting;
using Passenger.Editor;

namespace Passenger.App.AgentMode;

/// <summary>The line numbers of a change shown in one column (<see cref="ChangeDiff.Of"/>): each row's number in the
/// file as it is now, none beside a removed line, which the file no longer has. Each row's own number gives way to it
/// (<see cref="GutterFrame.Cover"/>), drawn where and as the editor draws its numbers, so they read as the file's lines.</summary>
public sealed class ChangeNumbers(IReadOnlyList<int?> numbers) : IGutterColumn
{
    /// <summary>Never raised: a change shown is never shown again otherwise.</summary>
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <summary>None of its own: it draws in the numbers' room.</summary>
    public double Width(GutterFont font) => 0;

    public void Draw(GutterFrame frame)
    {
        foreach (GutterLine line in frame.Lines)
        {
            frame.Cover(line.Line);
            if (line.Line >= numbers.Count || numbers[line.Line] is not { } number)
            {
                continue;
            }
            TextLine said = frame.Label(number.ToString(System.Globalization.CultureInfo.InvariantCulture), TokenKeys.Editor_LineNumber);
            said.Draw(frame.Context, new Point(frame.NumbersRight - said.WidthIncludingTrailingWhitespace, line.Top + ((frame.LineHeight - said.Height) / 2)));
        }
    }

    public GutterAnswer Press(GutterPress press) => GutterAnswer.Passed;
}
