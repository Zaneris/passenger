namespace Passenger.Win32;

/// <summary>A date box's calendar, open under it: what is chosen in it is the box's value at once, a day pressed, Enter or Alt with Up closes it, and Escape puts back what
/// was there before.</summary>
internal sealed unsafe partial class DateBox
{
    private const int Opens = -754, Closes = -753;

    /// <summary>The room round the calendar in what it opens in, its line in that.</summary>
    private const int Around = 3;

    private DropWindow? drop;
    private MonthView? month;

    private void Drop()
    {
        if (drop is not null || Window.Has(Spins))
        {
            return;
        }
        Settle();
        DateTime before = value;
        if (DropWindow.Of(Window) is not { } under)
        {
            return;
        }
        (drop, month) = (under, Builtin.Of<MonthView>(Builtin.Part(under.Window, "SysMonthCal32", 1, 0))!);
        month.IsBare = true;
        Size least = month.Least;
        under.Fit(Window, least.Width, least.Height, Around);
        WindowKeeper.Put(month.Window, 0, new Rect(Around, Around, Around + least.Width, Around + least.Height), Place.NoZOrder | Place.NoActivate);
        month.Begin(value, this.least, most);
        month.Typed = key =>
        {
            if (key == VirtualKey.Escape)
            {
                Take(before);
            }
            // As the key itself says that Alt is held.
            const nint WithAlt = 0x20000001;
            bool isSign = key is VirtualKey.Enter or VirtualKey.Escape;
            Desk.Send(Window, isSign ? Wm.Char : Wm.SystemKeyDown, key, isSign ? 0 : WithAlt);
            drop?.Close();
        };
        under.Told = (message, _, told) =>
        {
            int what = message == Wm.Notify ? ((Notice*)told)->What : 0;
            if (what == MonthView.Changed)
            {
                Take(month.Chosen + value.TimeOfDay);
            }
            else if (what == MonthView.Settled && InputCalls.GetKeyState(VirtualKey.Enter) >= 0)
            {
                drop?.Close();
            }
            return 0;
        };
        under.Show(month.Window, () =>
        {
            (drop, month) = (null, null);
            Notice.Tell(Window, Closes);
        });
        // One that is off is on from here, whatever is done in the calendar.
        if (!isSet)
        {
            Turn();
        }
        Notice.Tell(Window, Opens);
    }
}
