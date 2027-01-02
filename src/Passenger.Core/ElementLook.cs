using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Passenger.Core;

/// <summary>How an element of a page or a form is drawn, told by the program that draws it for whoever can't see the
/// picture: what it says, what of it is cut off and its words as drawn. Every place in the picture's units, from its top
/// left. Linked into each previewer, the Windows Forms designer and the inspectors.</summary>
public sealed record ElementLook
{
    /// <summary>What is left of its box where something it lies in cuts it off for good, not one that scrolls to it; null
    /// where nothing does. An empty one is cut off whole.</summary>
    public LookBox? Seen { get; init; }

    /// <summary>What of its box is in view as it stands, a scroll viewer around it showing some of it alone; null where all is.
    /// An empty one is scrolled away.</summary>
    public LookBox? InView { get; init; }

    /// <summary>The words drawn in it, its template's parts' too, but those of the elements of the file it holds.</summary>
    public IReadOnlyList<LookWords>? Words { get; init; }

    /// <summary>Whether it takes no input, as its look then may be faint on purpose.</summary>
    public bool? Disabled { get; init; }

    /// <summary>Whether it is something a person uses or reads (a control, a text), which nothing should cover; not a panel,
    /// a shape or a picture.</summary>
    public bool? Used { get; init; }
}

/// <summary>A place in a picture, in its units.</summary>
public sealed record LookBox(double X, double Y, double Width, double Height)
{
    [JsonIgnore]
    public double Right => X + Width;

    [JsonIgnore]
    public double Bottom => Y + Height;

    /// <summary>What two places share, none of it where they are apart.</summary>
    public LookBox Shared(LookBox other)
    {
        double x = Math.Max(X, other.X);
        double y = Math.Max(Y, other.Y);
        return new LookBox(x, y, Math.Max(0, Math.Min(Right, other.Right) - x), Math.Max(0, Math.Min(Bottom, other.Bottom) - y));
    }
}

/// <summary>Words as they are drawn: what they say, the box they are drawn in, their font's height in the picture's units and
/// whether it is bold, and the width and height they ask for where they are given less.</summary>
public sealed record LookWords(string Text, LookBox Box, double Size)
{
    public bool? Bold { get; init; }

    public double? AsksWidth { get; init; }

    public double? AsksHeight { get; init; }
}

/// <summary>Something an element lies in: its box, whether it clips what it holds to it, and which ways it scrolls.</summary>
public sealed record LookHolder(LookBox Box, bool Clips, bool Across = false, bool Along = false);

/// <summary>What is left of an element by everything it lies in, worked out once for every framework.</summary>
public static class LookRoom
{
    /// <summary>How little more than its room a thing may ask before it is said: a rounded pixel is nothing cut off.</summary>
    public const double Least = 1;

    /// <summary>What of a box is seen for good, and what is in view as it stands, by what is around it (<paramref name="around"/>,
    /// from the nearest out to the picture's edge); null for either where all of it is. What scrolls can bring the box into
    /// view, so from there out its own part counts in the box's place.</summary>
    public static (LookBox? Seen, LookBox? InView) Of(LookBox box, IEnumerable<LookHolder> around)
    {
        double left = 0;
        double up = 0;
        double right = 0;
        double down = 0;
        LookBox part = box;
        LookBox inView = box;
        foreach (LookHolder holder in around)
        {
            LookBox clip = holder.Box;
            if (holder.Across)
            {
                part = part with { X = clip.X, Width = Math.Min(part.Width, clip.Width) };
            }
            if (holder.Along)
            {
                part = part with { Y = clip.Y, Height = Math.Min(part.Height, clip.Height) };
            }
            if (!holder.Clips)
            {
                continue;
            }
            inView = inView.Shared(clip);
            double cutLeft = Cut(clip.X - part.X);
            double cutUp = Cut(clip.Y - part.Y);
            double cutRight = Cut(part.Right - clip.Right);
            double cutDown = Cut(part.Bottom - clip.Bottom);
            left += cutLeft;
            up += cutUp;
            right += cutRight;
            down += cutDown;
            part = new LookBox(part.X + cutLeft, part.Y + cutUp, Math.Max(0, part.Width - cutLeft - cutRight), Math.Max(0, part.Height - cutUp - cutDown));
        }
        LookBox? seen = left + up + right + down == 0 ? null
            : new LookBox(box.X + left, box.Y + up, Math.Max(0, box.Width - left - right), Math.Max(0, box.Height - up - down));
        return (seen, inView == box ? null : inView);
    }

    private static double Cut(double past) => past >= Least ? past : 0;
}
