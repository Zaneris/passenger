using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>A line of code as a row shows it with places in it bold (a search's matches, a usage), every list's one way:
/// cut around its first place as an agent is shown it (<see cref="TextCuts.Around"/>), its white space at either end left
/// out and an "…" where it was cut, in the code's font and ending in an ellipsis only where the row is short of room
/// (<see cref="FittingWords"/>). Its runs are kept from one line to the next as a reused row shows another, one more made
/// only for a line of more places.</summary>
public sealed class MarkedCode
{
    /// <summary>The most characters of a line a row holds.</summary>
    public const int Longest = 200;

    /// <summary>How many characters before its first place a line cut around it keeps, so the place stands in sight in a
    /// narrow row with some of what leads to it.</summary>
    public const int Before = 24;

    private readonly List<Avalonia.Controls.Documents.Run> runs = [];
    private int used;

    /// <param name="ligatures">Whether its code is drawn with the font's ligatures, as Settings' Enable ligatures has the
    /// editor draw it; off, as the editor draws code by default.</param>
    public MarkedCode(bool ligatures = false)
    {
        Words = new FittingWords
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Classes = { StyleClasses.Code },
            FontFeatures = CSharp.Fonts.Features(ligatures),
            Inlines = [],
        };
    }

    /// <summary>The words the row shows the line in.</summary>
    public TextBlock Words { get; }

    /// <summary>A line cut as a row shows it, around its first place (a column from 0).</summary>
    public static LineCut Cut(string line, int at) => TextCuts.Around(line, at, Longest, Before);

    /// <summary>Shows a line with each of its places (columns of the line, in its order) bold, those the cut leaves out
    /// unshown.</summary>
    public void Show(string line, IReadOnlyList<TextRange> places)
    {
        LineCut cut = Cut(line, places.Count > 0 ? places[0].Start : 0);
        used = 0;
        int at = 0;
        foreach (TextRange place in places)
        {
            int start = Math.Max(at, cut.Of(place.Start));
            int end = Math.Max(start, cut.Of(place.End));
            Piece(cut.Text[at..start], bold: false);
            Piece(cut.Text[start..end], bold: true);
            at = end;
        }
        Piece(cut.Text[at..], bold: false);
        // The words show the first of the runs, as many as the line uses.
        InlineCollection inlines = Words.Inlines!;
        while (inlines.Count > used)
        {
            inlines.RemoveAt(inlines.Count - 1);
        }
        while (inlines.Count < used)
        {
            inlines.Add(runs[inlines.Count]);
        }
    }

    private void Piece(string said, bool bold)
    {
        if (said.Length == 0)
        {
            return;
        }
        if (used == runs.Count)
        {
            runs.Add(new Avalonia.Controls.Documents.Run());
        }
        Avalonia.Controls.Documents.Run run = runs[used++];
        run.Text = said;
        if (bold)
        {
            run.FontWeight = FontWeight.Bold;
        }
        else
        {
            run.ClearValue(TextElement.FontWeightProperty);
        }
    }
}
