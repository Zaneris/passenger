using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What of a window's client area waits to be painted, and whether its ground is to be erased then. Any thread may add to it while the window's own takes it, so a region
/// never leaves it but as the taker's own.</summary>
internal sealed class Unpainted
{
    private readonly Lock gate = new();
    private SKRegion? area;
    private bool erases;

    /// <summary>How often all of it was taken or let go of.</summary>
    private int emptied;

    public bool IsEmpty
    {
        get
        {
            lock (gate)
            {
                return area is null;
            }
        }
    }

    public int Emptied
    {
        get
        {
            lock (gate)
            {
                return emptied;
            }
        }
    }

    public void Add(SKRegion asked, bool erase)
    {
        lock (gate)
        {
            area ??= new SKRegion();
            area.Op(asked, SKRegionOperation.Union);
            erases |= erase;
        }
    }

    /// <summary>A part that is drawn already waits no more, or nothing does.</summary>
    public void Leave(Rect? part = null)
    {
        lock (gate)
        {
            if (part is { } drawn && area is not null)
            {
                area.Op(drawn, SKRegionOperation.Difference);
            }
            if (part is null || area is { IsEmpty: true })
            {
                Empty()?.Dispose();
            }
        }
    }

    /// <summary>All that waits, which waits no more; an empty region where nothing did.</summary>
    public SKRegion Take(out bool isErased)
    {
        lock (gate)
        {
            (isErased, erases) = (erases, false);
            return Empty() ?? new SKRegion();
        }
    }

    /// <summary>What waits, left waiting; null where nothing does.</summary>
    public SKRegion? Copy()
    {
        lock (gate)
        {
            return area is null ? null : new SKRegion(area);
        }
    }

    /// <summary>What is to be erased, which its taker does now: what it doesn't is asked for again (<see cref="EraseLater"/>). Null where nothing is.</summary>
    public SKRegion? TakeErased()
    {
        lock (gate)
        {
            if (!erases || area is null)
            {
                return null;
            }
            erases = false;
            return new SKRegion(area);
        }
    }

    public void EraseLater()
    {
        lock (gate)
        {
            erases = true;
        }
    }

    private SKRegion? Empty()
    {
        SKRegion? held = area;
        area = null;
        emptied++;
        return held;
    }
}
