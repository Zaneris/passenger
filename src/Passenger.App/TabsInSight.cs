namespace Passenger.App;

/// <summary>Which tabs of a row short of room stand whole, one rule wherever a row of tabs overflows (a place's titled tabs
/// at its foot and along the frame's edge, a tool window header's tabs): those in sight stay where they are as the person
/// chooses among them, the open one always among them; one opened from out of sight comes into its place in their order,
/// the one opened longest ago going for it where the room is short; and a row that fills its room brings those out of
/// sight in, in their order, while each fits whole, the next standing cut at its end against Hidden Tabs where its icon
/// shows whole, else going whole behind them too (<see cref="Fit"/>). A tab new to the row comes in its order as one
/// opened never. What stood is kept by key (<see cref="Saw"/>), so a place's foot and its edge share it.</summary>
public sealed class TabsInSight
{
    private readonly HashSet<object> seen = [];
    private readonly HashSet<object> met = [];
    private readonly Dictionary<object, long> opened = [];
    private object? lastOpen;
    private long count;

    /// <summary>Whether a tab stood in sight as its row was last laid out, or was brought in since.</summary>
    public bool Has(object key) => seen.Contains(key);

    /// <summary>A tab the person brought to the row (a window moved to its place): in sight, as if opened last.</summary>
    public void Bring(object key)
    {
        seen.Add(key);
        opened[key] = ++count;
    }

    /// <summary>A row's tabs as it was laid out, and those of them standing whole, kept for its next layout; a row of no
    /// tabs keeps what was.</summary>
    public void Saw(IReadOnlyCollection<object> all, IEnumerable<object> standing)
    {
        if (all.Count == 0)
        {
            return;
        }
        met.Clear();
        met.UnionWith(all);
        seen.Clear();
        seen.UnionWith(standing);
    }

    /// <summary>Forgets what stood and what was opened when: a layout laid anew.</summary>
    public void Forget()
    {
        seen.Clear();
        met.Clear();
        opened.Clear();
        lastOpen = null;
    }

    /// <summary>Which of a row's tabs (each by its key, its room and its room to its icon's end) stand whole in
    /// <paramref name="room"/>, Hidden Tabs' (<paramref name="lister"/>) taken where any must go; the open one
    /// (<paramref name="open"/>, -1 for none) always among them. A row that fills its room (<paramref name="fills"/>) brings
    /// those out of sight in, in their order, while each fits whole, the next cut at its end (<see cref="Fitted.Cut"/>)
    /// where the room left holds its icon (<paramref name="leads"/>); none is cut in a row that fills no room.</summary>
    public Fitted Fit(IReadOnlyList<object> keys, IReadOnlyList<double> widths, IReadOnlyList<double> leads, int open, double room, double lister, bool fills)
    {
        if (open >= 0 && !Equals(keys[open], lastOpen))
        {
            lastOpen = keys[open];
            opened[lastOpen] = ++count;
        }
        int n = keys.Count;
        bool[] standing = new bool[n];
        double total = 0;
        bool all = true;
        for (int i = 0; i < n; i++)
        {
            standing[i] = i == open || seen.Contains(keys[i]) || !met.Contains(keys[i]);
            total += widths[i];
            all &= standing[i];
        }
        if (total <= room && (fills || all))
        {
            Array.Fill(standing, true);
            return new Fitted(standing, -1);
        }
        double left = room - lister;
        double used = 0;
        for (int i = 0; i < n; i++)
        {
            used += standing[i] ? widths[i] : 0;
        }
        while (used > left && Going(keys, standing, open) is int going and >= 0)
        {
            standing[going] = false;
            used -= widths[going];
        }
        if (!fills)
        {
            return new Fitted(standing, -1);
        }
        for (int i = 0; i < n; i++)
        {
            if (standing[i])
            {
                continue;
            }
            if (used + widths[i] > left)
            {
                return new Fitted(standing, left - used >= leads[i] ? i : -1);
            }
            standing[i] = true;
            used += widths[i];
        }
        return new Fitted(standing, -1);
    }

    /// <summary>The tab that goes first for want of room: of those standing but the open one, the one opened longest ago,
    /// the last in their order of those never opened; -1 for none.</summary>
    private int Going(IReadOnlyList<object> keys, bool[] standing, int open)
    {
        int going = -1;
        for (int i = 0; i < keys.Count; i++)
        {
            if (standing[i] && i != open && (going < 0 || opened.GetValueOrDefault(keys[i]) <= opened.GetValueOrDefault(keys[going])))
            {
                going = i;
            }
        }
        return going;
    }

    /// <summary>A row's tabs fitted: whether each stands whole, and the one cut at the row's end, -1 for none.</summary>
    public readonly record struct Fitted(bool[] Standing, int Cut);
}
