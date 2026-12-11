using Avalonia;
using Avalonia.Media;

namespace Passenger.Editor;

/// <summary>Find's matches as every view draws them, an editor's text, a table's cells and the terminal's alike: each
/// filled behind its text in the match's colour, the one Find stands on filled in its own and outlined in the caret's, so
/// it stands out from the rest wherever it is drawn.</summary>
public static class FindMarks
{
    /// <summary>How round a match's corners are.</summary>
    public const double Radius = 2;

    /// <summary>A match drawn in <paramref name="box"/>: <paramref name="current"/>, the one Find stands on, in
    /// <paramref name="shown"/> outlined by <paramref name="caret"/>, any other in <paramref name="match"/>.</summary>
    public static void Draw(DrawingContext context, Rect box, bool current, IBrush match, IBrush shown, IPen caret)
    {
        if (current)
        {
            context.DrawRectangle(shown, caret, box, Radius, Radius);
            return;
        }
        context.FillRectangle(match, box, (float)Radius);
    }
}
