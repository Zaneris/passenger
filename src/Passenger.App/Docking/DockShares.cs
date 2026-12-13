namespace Passenger.App.Docking;

/// <summary>How the frame's places share its room, by what each holds at its least and what it has to show: across, the
/// sides beside the editors; down, a side's two places one over the other (<see cref="DockHost"/>).</summary>
public static class DockShares
{
    /// <summary>What a place holds, down a side: its least (its header and what its view keeps in reach), its header's alone,
    /// the most it has anything to show in (infinity for all it is given), and whether what it shows past its least comes
    /// whole or not at all (words a cut would halve).</summary>
    public readonly record struct Place(double Least, double Header, double Most, bool Whole = false);

    /// <summary>Two places' leasts within the room they share: where both don't fit, what each view keeps beyond its header
    /// gives way alike, down to its header's.</summary>
    public static (double One, double Other) Within(double room, (double Least, double Header) one, (double Least, double Header) other)
    {
        double over = one.Least + other.Least - room;
        double wanted = one.Least - one.Header + (other.Least - other.Header);
        if (over <= 0 || wanted <= 0)
        {
            return (one.Least, other.Least);
        }
        double kept = Math.Max(0, 1 - (over / wanted));
        return (one.Header + ((one.Least - one.Header) * kept), other.Header + ((other.Least - other.Header) * kept));
    }

    /// <summary>A side's height shared by its two places, one over the other: as the person split it (<paramref name="share"/>,
    /// the upper's part), else by need, a place with less to show than half the side (an empty state's words, a short tree)
    /// taking what it shows, the other the rest, else half each, a place showing it whole or not at all left at its least where
    /// it cannot have it whole; each held at its least (<see cref="Within"/>). The upper's height, in whole units where it is
    /// not held at its least, and each least as held.</summary>
    public static (double Top, double LeastTop, double LeastUnder) Halves(double room, Place top, Place under, double? share)
    {
        (double leastTop, double leastUnder) = Within(room, (top.Least, top.Header), (under.Least, under.Header));
        if (leastTop + leastUnder > room)
        {
            // Too short for even both headers: each gives way by its share of them.
            (leastTop, leastUnder) = (room * leastTop / (leastTop + leastUnder), room * leastUnder / (leastTop + leastUnder));
        }
        double half = room / 2;
        double wanted = share is double asked ? asked * room
            : Math.Min(top.Most, under.Most) >= half ? half
            : top.Most <= under.Most ? top.Most
            : room - under.Most;
        double high = Math.Clamp(Math.Floor(wanted), leastTop, Math.Max(leastTop, room - leastUnder));
        if (share is null && top.Whole && high > leastTop && high < top.Most - 0.5)
        {
            high = leastTop;
        }
        else if (share is null && under.Whole && room - high > leastUnder && room - high < under.Most - 0.5)
        {
            high = Math.Max(leastTop, room - leastUnder);
        }
        return (high, leastTop, leastUnder);
    }
}
