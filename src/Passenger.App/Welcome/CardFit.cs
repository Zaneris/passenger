namespace Passenger.App.Welcome;

/// <summary>How tall a picture card stands for its width: its picture's height for the picture's width, the card's width less
/// <see cref="Inset"/>, and <see cref="Chrome"/> above and below it (its frame, name and words).</summary>
public readonly record struct CardShape(double Aspect, double Inset, double Chrome)
{
    public double HeightAt(double width) => (Aspect * Math.Max(0, width - Inset)) + Chrome;

    /// <summary>The widest a card stands within a height.</summary>
    public double WidthWithin(double height) => Aspect > 0 ? ((height - Chrome) / Aspect) + Inset : double.PositiveInfinity;
}

/// <summary>Picture cards laid out: how many a row holds and how wide each card is.</summary>
public readonly record struct CardRowsFit(int Across, double Width)
{
    /// <summary>A full row's width, cards and gaps.</summary>
    public double RowWidth(double gap) => (Across * Width) + ((Across - 1) * gap);
}

/// <summary>The one way the first start lays out the cards of its questions of pictures, every question at one size: a row
/// holds as many cards as the question of fewest shows, so each question's first row is the next's, or fewer where that
/// gives a larger card; each card as wide as keeps every question's rows within the room, never wider than its picture
/// holds sharp. Where no card fits at the least width a picture reads at, as many across as the width holds at it, and
/// the page scrolls.</summary>
public static class CardFit
{
    /// <summary>The fit for questions of so many cards, each with what stands beside its cards in the room's height (a small
    /// choice under them), in a room, rows and cards a gap apart; on a tie, the most across.</summary>
    public static CardRowsFit Of(IReadOnlyList<(int Cards, double Beside)> questions, double roomWidth, double roomHeight, double gap,
        CardShape shape, double widest, double least)
    {
        int most = questions.Min(q => q.Cards);
        CardRowsFit best = new(1, 0);
        for (int across = 1; across <= most; across++)
        {
            double width = Math.Min(Math.Min(Across(across), widest), questions.Min(q => Within(q.Cards, q.Beside, across)));
            if (width >= best.Width)
            {
                best = new CardRowsFit(across, width);
            }
        }
        if (best.Width >= least)
        {
            return best;
        }
        int held = Enumerable.Range(1, most).LastOrDefault(across => Across(across) >= least, 1);
        return new CardRowsFit(held, Math.Max(0, Math.Min(Across(held), widest)));

        double Across(int across) => (roomWidth - ((across - 1) * gap)) / across;

        double Within(int cards, double beside, int across)
        {
            int rows = (cards + across - 1) / across;
            return shape.WidthWithin((roomHeight - beside - ((rows - 1) * gap)) / rows);
        }
    }
}
