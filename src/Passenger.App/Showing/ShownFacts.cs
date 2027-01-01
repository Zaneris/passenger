using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Showing;

/// <summary>What there is to look at in a picture, worked out from how each part of it is drawn (<see cref="ElementLook"/>),
/// the same for every framework: what is cut off, whose words lack room, what lies over what, and what reads too faintly.
/// Pure.</summary>
public static class ShownFacts
{
    /// <summary>How much of two parts must lie over each other, across and down, before it is said: borders often touch.</summary>
    private const double Touching = 2;

    /// <summary>The facts of a picture, by its parts' order. <paramref name="inks"/> reads the colour of words and of what is
    /// behind them from the picture, at a place and of a size; null where it can't tell.</summary>
    public static IReadOnlyList<ShownFact> Of(IReadOnlyList<ShownPart> parts, Func<LookBox, double, (uint Words, uint Ground)?> inks)
    {
        List<ShownFact> facts = [];
        HashSet<int> holders = [.. parts.Select(p => p.Holder).OfType<int>()];
        for (int i = 0; i < parts.Count; i++)
        {
            ShownPart part = parts[i];
            // What a holder loses its own parts say, each of itself.
            if (part.Look.Seen is { } seen && (part.Look.Used == true || !holders.Contains(i)))
            {
                facts.Add(CutOff(parts, i, seen));
            }
            foreach (LookWords words in part.Look.Words ?? [])
            {
                if (words.AsksWidth is not null || words.AsksHeight is not null)
                {
                    string asks = Numbered(words.AsksWidth, words.AsksHeight);
                    facts.Add(new ShownFact(ShownFault.WordsCut, i, $"{part.Called}: its words {Quoted(words)} are cut, asking for {asks} where they have {Number(words.Box.Width)}x{Number(words.Box.Height)}"));
                }
                if (Faint(parts, i, words, inks) is { } faint)
                {
                    facts.Add(faint);
                }
            }
        }
        facts.AddRange(Overlaps(parts));
        return [.. facts.OrderBy(f => f.Part)];
    }

    /// <summary>Whether a part's words stand out too little from what is behind them, or not at all; null where they stand out
    /// enough, can't be judged, as where another lies over them, or are disabled, which may be faint on purpose.</summary>
    private static ShownFact? Faint(IReadOnlyList<ShownPart> parts, int at, LookWords words, Func<LookBox, double, (uint Words, uint Ground)?> inks)
    {
        ShownPart part = parts[at];
        LookBox place = part.Look.InView is { } view ? words.Box.Shared(view) : words.Box;
        if (part.Look.Disabled == true || inks(place, words.Size) is not var (ink, ground))
        {
            return null;
        }
        double ratio = ThemeColours.Ratio(ink, ground);
        // The colours found may be those of what lies there too, which is told by itself.
        if (ratio >= Asked(words) || Enumerable.Range(0, parts.Count).Any(other => other != at && parts[other].Look.Used == true && Meet(parts, at, other, place, Drawn(parts[other])) is not null))
        {
            return null;
        }
        if (ink != ground)
        {
            return new ShownFact(ShownFault.Faint, at, string.Create(CultureInfo.InvariantCulture,
                $"{part.Called}: its words {Quoted(words)} read faintly, {Hex(ink)} on {Hex(ground)}, a contrast of {Math.Floor(ratio * 10) / 10:0.0}:1 where {Asked(words):0.#}:1 is asked"));
        }
        // A sliver of them in view may be the ground above or beside their letters.
        return place.Width * place.Height * 2 < words.Box.Width * words.Box.Height ? null
            : new ShownFact(ShownFault.Faint, at, $"{part.Called}: its words {Quoted(words)} can't be seen, all of their place being {Hex(ground)}");
    }

    /// <summary>The contrast WCAG AA asks of words: less of large ones, 24 units high or 18.66 bold.</summary>
    public static double Asked(LookWords words) => words.Size >= 24 || (words.Bold == true && words.Size >= 18.66) ? 3 : 4.5;

    private static ShownFact CutOff(IReadOnlyList<ShownPart> parts, int at, LookBox seen)
    {
        ShownPart part = parts[at];
        LookBox box = part.Box;
        // The outermost holder whose edge it ends at, as those within that fill it end there too; else the root, cut by something no part tells of.
        int? by = null;
        int? root = null;
        for (int? holder = part.Holder; holder is { } around; holder = parts[around].Holder)
        {
            root = around;
            by = EndsAt(box, seen, parts[around].Box) ? around : by;
        }
        by ??= root;
        string whom = by is { } cuts ? parts[cuts].Called : "the picture's edge";
        if (seen.Width <= 0 || seen.Height <= 0)
        {
            return new ShownFact(ShownFault.CutOff, at, $"{part.Called} lies wholly outside {whom}, so nobody sees it") { Other = by };
        }
        (string Side, double By)[] cut = [("left", seen.X - box.X), ("top", seen.Y - box.Y), ("right", box.Right - seen.Right), ("bottom", box.Bottom - seen.Bottom)];
        string[] sides = [.. cut.Where(side => side.By >= 0.5).Select(side => $"{Number(side.By)} at the {side.Side}")];
        return new ShownFact(ShownFault.CutOff, at, $"{part.Called} is cut off by {whom}: {Plural.Listed([.. sides])}") { Other = by };
    }

    /// <summary>Whether what is seen of a box ends, where it is cut, at a holder's edge.</summary>
    private static bool EndsAt(LookBox box, LookBox seen, LookBox holder) =>
        (seen.X > box.X && Near(seen.X, holder.X)) || (seen.Y > box.Y && Near(seen.Y, holder.Y))
        || (seen.Right < box.Right && Near(seen.Right, holder.Right)) || (seen.Bottom < box.Bottom && Near(seen.Bottom, holder.Bottom));

    /// <summary>Whether two edges are one, a border's width aside.</summary>
    private static bool Near(double one, double other) => Math.Abs(one - other) <= 2;

    /// <summary>The pairs of parts a person uses or reads that lie over each other, neither holding the other.</summary>
    private static IEnumerable<ShownFact> Overlaps(IReadOnlyList<ShownPart> parts)
    {
        int[] used = [.. Enumerable.Range(0, parts.Count).Where(i => parts[i].Look.Used == true)];
        for (int a = 0; a < used.Length; a++)
        {
            for (int b = a + 1; b < used.Length; b++)
            {
                (int first, int second) = (used[a], used[b]);
                if (Meet(parts, first, second, Drawn(parts[first]), Drawn(parts[second])) is { } shared)
                {
                    yield return new ShownFact(ShownFault.Overlaps, first, $"{parts[first].Called} and {parts[second].Called} lie over each other, {Number(shared.Width)}x{Number(shared.Height)}") { Other = second };
                }
            }
        }
    }

    /// <summary>Where two parts, neither holding the other, lie over each other by more than their borders; null where they don't.</summary>
    private static LookBox? Meet(IReadOnlyList<ShownPart> parts, int one, int other, LookBox of, LookBox with) =>
        of.Shared(with) is { Width: >= Touching, Height: >= Touching } shared && !Holds(parts, one, other) && !Holds(parts, other, one) ? shared : null;

    /// <summary>Where a part is drawn: a text where its words are, as its box may take a whole row; anything else its box; of
    /// either what is in view.</summary>
    private static LookBox Drawn(ShownPart part)
    {
        LookBox box = part is { Type: "TextBlock", Look.Words: [{ } words] } ? words.Box : part.Box;
        return part.Look.InView is { } view ? box.Shared(view) : box;
    }

    private static bool Holds(IReadOnlyList<ShownPart> parts, int holder, int part)
    {
        for (int? at = parts[part].Holder; at is { } above; at = parts[above].Holder)
        {
            if (above == holder)
            {
                return true;
            }
        }
        return false;
    }

    private static string Quoted(LookWords words) => $"\"{TextCuts.To(words.Text.ReplaceLineEndings(" "), 40)}\"";

    private static string Numbered(double? width, double? height) => (width, height) switch
    {
        ({ } wide, { } high) => $"{Number(wide)}x{Number(high)}",
        ({ } wide, null) => $"{Number(wide)} across",
        (_, var high) => $"{Number(high ?? 0)} down",
    };

    private static string Hex(uint argb) => string.Create(CultureInfo.InvariantCulture, $"#{argb & 0xFFFFFF:x6}");

    /// <summary>A place or size as the words give it, to a tenth.</summary>
    internal static string Number(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
}
