using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.TextFormatting.Unicode;

namespace Passenger.Terminal;

/// <summary>Arabic made as wide as the cells a program gave it. Where the face it falls to draws a kashida joined to
/// its letters, a word is shaped a run of joined letters at a time (<see cref="Kashidas.Run"/>), each over its own
/// cells; a run narrower than its cells is shaped again with kashidas at its joins (<see cref="Kashidas"/>), as many
/// as cover the room but <see cref="Kashidas.Longest"/> at a place, the last cut short by what they overshoot, so it
/// ends where its cells do. The room its runs still leave, a letter's that joins nothing, a ligature's (a lam and
/// alef, the name of God), stands evenly between them, at most <see cref="Kashidas.Apart"/> of a cell, the rest at the
/// word's ends (<see cref="Spread"/>). It is drawing alone: the cells keep the program's text. A run under
/// <see cref="Kashidas.LeastRoom"/> of a cell of room stays as shaped, and where the face joins no kashida a word is
/// shaped whole from its first cell.</summary>
public sealed partial class TerminalView
{
    /// <summary>Beh, a kashida and beh: what a face is asked to shape, to see that it joins a letter to a kashida.</summary>
    private const string Joined = "بـب";

    /// <summary>How far the two parts of a word drawn around a cut reach over each other, so no seam shows between them.</summary>
    private const double Overlap = 0.5;

    /// <summary>How wide each face draws a kashida between two letters at the terminal's size: 0 for one that draws none joined.</summary>
    private readonly Dictionary<GlyphTypeface, double> kashidas = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether the face the terminal's Arabic falls to draws a kashida joined to its letters: null until asked.</summary>
    private bool? widensArabic;

    /// <summary>A slice left out of a shaped word where a kashida runs, from so far along it and so wide, which shortens
    /// that kashida: what lies before the slice is drawn in place and what lies after it that much sooner.</summary>
    private readonly record struct Cut(double At, double By);

    /// <summary>An Arabic word shaped with kashidas so it is as wide as its cells (<paramref name="across"/>), or as near as
    /// <see cref="Kashidas.Covering"/> lets it, and the cut that takes off what they overshoot; null for a word left as shaped.</summary>
    private (TextLine Text, Cut Cut)? Widened(ReadOnlyMemory<char> text, TextLine shaped, double across, Typeface face, IBrush brush, bool back)
    {
        double room = across - shaped.WidthIncludingTrailingWhitespace;
        if (room < cellWidth * Kashidas.LeastRoom || !IsArabic(text.Span) || Kashidas.Places(text.Span) is not (> 0 and int places)
            || KashidaOf(shaped) is not (> 0 and double each))
        {
            return null;
        }
        int count = Kashidas.Covering(room / cellWidth, each / cellWidth, places);
        for (int tries = 0; tries < 3 && count > 0; tries++)
        {
            string wider = Kashidas.Widened(text.Span, count, out int trimmed);
            if (Shape(wider.AsMemory(), face, FontSize, brush, back) is not { } made)
            {
                return null;
            }
            double over = made.WidthIncludingTrailingWhitespace - across;
            if (over <= 0.5)
            {
                return (made, default);
            }
            if (over <= each && CutOf(made, trimmed, over) is { } cut)
            {
                return (made, cut);
            }
            // Its letters took other shapes beside a kashida, or the kashida no room to cut: fewer are tried.
            made.Dispose();
            count -= Math.Max(1, (int)(over / each));
        }
        return null;
    }

    /// <summary>Whether Arabic is widened by kashidas in the terminal's font, asked once for a look of a beh, a kashida
    /// and a beh shaped in it.</summary>
    private bool WidensArabic()
    {
        if (widensArabic is not { } widens)
        {
            using TextLine? probe = Shape(Joined.AsMemory(), new Typeface(FontFamily), FontSize, foreground, back: true);
            widensArabic = widens = probe is not null && KashidaOf(probe) > 0;
        }
        return widens;
    }

    /// <summary>Whether a word's first letter is of the Arabic script, as every letter of a word shaped whole then is.</summary>
    private static bool IsArabic(ReadOnlySpan<char> word) =>
        System.Text.Rune.DecodeFromUtf16(word, out System.Text.Rune first, out _) == System.Buffers.OperationStatus.Done
        && (first.Value == Kashidas.Kashida || new Codepoint((uint)first.Value).Script == Script.Arabic);

    /// <summary>The slice that shortens a shaped word by so much, taken from the middle of the kashida at a place of its
    /// text; null where that kashida is drawn narrower than the slice.</summary>
    private static Cut? CutOf(TextLine shaped, int kashida, double by)
    {
        IReadOnlyList<TextBounds> strokes = shaped.GetTextBounds(kashida, 1);
        if (strokes is not [{ Rectangle: { } stroke }] || stroke.Width < by)
        {
            return null;
        }
        return new Cut(stroke.X + ((stroke.Width - by) / 2), by);
    }

    /// <summary>How wide the face a word is shaped in draws a kashida (<see cref="kashidas"/>): 0 where more than one face
    /// draws the word, or its face draws none joined.</summary>
    private double KashidaOf(TextLine shaped)
    {
        GlyphTypeface? face = null;
        foreach (TextRun run in shaped.TextRuns)
        {
            if (run is not ShapedTextRun drawn)
            {
                continue;
            }
            if (face is not null && !ReferenceEquals(face, drawn.GlyphRun.GlyphTypeface))
            {
                return 0;
            }
            face = drawn.GlyphRun.GlyphTypeface;
        }
        if (face is null)
        {
            return 0;
        }
        if (!kashidas.TryGetValue(face, out double width))
        {
            kashidas[face] = width = KashidaIn(face);
        }
        return width;
    }

    /// <summary>How wide a face draws a kashida between two behs at the terminal's size: 0 where it has no kashida, or
    /// leaves the behs in the form each has alone, so nothing would join it.</summary>
    private double KashidaIn(GlyphTypeface face)
    {
        if (!face.CharacterToGlyphMap.TryGetGlyph(Joined[0], out ushort alone) || !face.CharacterToGlyphMap.TryGetGlyph(Kashidas.Kashida, out ushort kashida) || kashida == 0)
        {
            return 0;
        }
        using ShapedBuffer shaped = TextShaper.Current.ShapeText(Joined.AsMemory(), new TextShaperOptions(face, FontSize, bidiLevel: 1));
        return shaped.Length == 3 && shaped[0].GlyphIndex != alone && shaped[2].GlyphIndex != alone && shaped[1].GlyphIndex != 0 ? shaped[1].GlyphAdvance : 0;
    }

    /// <summary>Shaped text drawn at a point with a slice of it left out: its part before the slice in place, its part
    /// after it sooner by the slice's width, each clipped where they meet.</summary>
    private static void DrawCut(DrawingContext context, TextLine text, Point at, Cut cut)
    {
        double seam = at.X + cut.At;
        double height = text.Height;
        Rect before = new(at.X - height, at.Y - height, cut.At + height + Overlap, height * 3);
        Rect after = new(seam - Overlap, at.Y - height, text.WidthIncludingTrailingWhitespace - cut.At - cut.By + height + Overlap, height * 3);
        using (context.PushClip(before))
        {
            text.Draw(context, at);
        }
        using (context.PushClip(after))
        {
            text.Draw(context, new Point(at.X - cut.By, at.Y));
        }
    }
}
