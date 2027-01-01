using System.Globalization;
using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What a person does in a date's box: which part the keys are at, stepped by the arrows and typed in digits, its check box and its two arrows.
/// Its holder is told of each change.</summary>
internal sealed unsafe partial class DateBox
{
    /// <summary>NMDATETIMECHANGE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Change
    {
        public Notice Told;
        public int Has;
        public fixed ushort Time[8];
    }

    private const int Changed = -759;

    /// <summary>The check box, where the keys may be as at a part; and none yet.</summary>
    private const int Check = -1, Nowhere = -2;

    /// <summary>The part the keys are at, by its place among all of them, and what was typed in it that is no value yet.</summary>
    private int part = Nowhere;
    private string typed = string.Empty;
    private DateTime least = DateTime.MinValue;
    private DateTime most = DateTime.MaxValue;
    private Window? arrows;

    private bool HasKeys => Desk.Focus == Window.Handle;

    private nint? Used(uint message, nint w, nint l)
    {
        const int WantsArrows = 0x1, WantsCharacters = 0x80;
        switch (message)
        {
            case Wm.GetDialogCode:
                return WantsArrows | WantsCharacters;
            case Wm.SetFocus or Wm.KillFocus:
                part = part == Nowhere ? Stops()[0] : part;
                Settle();
                if (message == Wm.KillFocus)
                {
                    drop?.Close();
                }
                Repaint();
                return 0;
            case Wm.Create or Wm.Size:
                if (Window.Has(Spins))
                {
                    arrows ??= Builtin.Part(Window, "msctls_updown32", 1, 0);
                    Builtin.Of<UpDown>(arrows)!.Steps ??= by => Step(by);
                    int left = Client.Width - SpinWidth - 2;
                    WindowKeeper.Put(arrows!, 0, new Rect(left, 2, left + SpinWidth, Client.Height - 2), Place.NoZOrder | Place.NoActivate);
                }
                return message == Wm.Create ? 0 : null;
            case Wm.KeyDown when (int)w == VirtualKey.F4:
            case Wm.SystemKeyDown when (int)w == VirtualKey.Down:
                Drop();
                return 0;
            case Wm.KeyDown when Pressed((int)w):
                return 0;
            case Wm.Char:
                Type((char)w);
                return 0;
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick:
                Press((short)l);
                return 0;
            default:
                return null;
        }
    }

    /// <summary>Where the keys can be, one after the other: the check box and each part that is a value's.</summary>
    private List<int> Stops()
    {
        List<int> stops = Window.Has(ShowsNone) ? [Check] : [];
        stops.AddRange(Fields().Index().Where(field => IsValue(field.Item.Form)).Select(field => field.Index));
        return stops.Count == 0 ? [Nowhere] : stops;
    }

    /// <summary>A day's name is only told, never chosen.</summary>
    private static bool IsValue(string? form) => form is not null && form[0] is 'y' or 'M' or 'd' or 'h' or 'H' or 'm' or 's' or 't' && !(form[0] == 'd' && form.Length > 2);

    private string? FormAt => part >= 0 && Fields() is var fields && part < fields.Count ? fields[part].Form : null;

    private bool Pressed(int key)
    {
        switch (key)
        {
            case VirtualKey.Left or VirtualKey.Right:
                Settle();
                List<int> stops = Stops();
                part = stops[(Math.Max(0, stops.IndexOf(part)) + (key == VirtualKey.Right ? 1 : stops.Count - 1)) % stops.Count];
                Repaint();
                return true;
            case VirtualKey.Up or VirtualKey.Down:
                Step(key == VirtualKey.Up ? 1 : -1);
                return true;
            case VirtualKey.Add or VirtualKey.Subtract:
                Step(key == VirtualKey.Add ? 1 : -1);
                // It is no sign typed: nobody hears of the character it would be.
                Message sign;
                MessageCalls.PeekMessageW(&sign, Window.Handle, Wm.Char, Wm.Char, 1);
                return true;
            case VirtualKey.Home or VirtualKey.End:
                ToEnd(last: key == VirtualKey.End);
                return true;
            default:
                return false;
        }
    }

    private void Step(int by)
    {
        typed = string.Empty;
        if (isSet && FormAt is { } form)
        {
            Take(form[0] switch
            {
                'y' => YearsOn(by), 'M' => InMonth(Wrapped(Days.GetMonth(value) - 1 + by, MonthsNow) + 1), 'd' => OnDay(Wrapped(Days.GetDayOfMonth(value) - 1 + by, DaysNow) + 1),
                'h' or 'H' => AtHour(Wrapped(value.Hour + by, 24)), 'm' => value.AddMinutes(Wrapped(value.Minute + by, 60) - value.Minute), 's' => value.AddSeconds(Wrapped(value.Second + by, 60) - value.Second), _ => AtHour(Wrapped(value.Hour + 12, 24)),
            });
        }

        static int Wrapped(int number, int count) => ((number % count) + count) % count;
    }

    private void ToEnd(bool last)
    {
        typed = string.Empty;
        if (isSet && FormAt is { } form && form[0] != 'y')
        {
            Take(form[0] switch
            {
                'M' => InMonth(last ? MonthsNow : 1), 'd' => OnDay(last ? DaysNow : 1), 'm' => value.AddMinutes((last ? 59 : 0) - value.Minute), 's' => value.AddSeconds((last ? 59 : 0) - value.Second), _ => AtHour(last ? 23 : 0),
            });
        }
    }

    private DateTime AtHour(int hour) => value.AddHours(hour - value.Hour);

    /// <summary>The same day of another month, or that month's last.</summary>
    private DateTime InMonth(int month) => Days.AddMonths(value, month - Days.GetMonth(value));

    private DateTime OnDay(int day) => value.AddDays(day - Days.GetDayOfMonth(value));

    /// <summary>The same day some years on or back; as it is where there is none, past the years it can be or the calendar knows.</summary>
    private DateTime YearsOn(int by)
    {
        try
        {
            DateTime there = Days.AddYears(value, by);
            return there.Year < MonthView.Earliest.Year || there.Year > MonthView.Latest.Year ? value : there;
        }
        catch (ArgumentOutOfRangeException)
        {
            return value;
        }
    }

    /// <summary>The calendar its parts are told by, whose years and months needn't be the Gregorian ones.</summary>
    private static Calendar Days => Names.Calendar;

    private int MonthsNow => Days.GetMonthsInYear(Days.GetYear(value), Days.GetEra(value));

    private int DaysNow => Days.GetDaysInMonth(Days.GetYear(value), Days.GetMonth(value), Days.GetEra(value));

    /// <summary>A digit is put to those typed before it until the part is full; one that would make too much begins anew.</summary>
    private void Type(char given)
    {
        if (given == ' ' && part == Check)
        {
            Turn();
            return;
        }
        if (!isSet || FormAt is not { } form)
        {
            return;
        }
        if (form[0] == 't')
        {
            bool isLate = Begins(Names.PMDesignator, 'P'), isEarly = Begins(Names.AMDesignator, 'A');
            if (isLate || isEarly)
            {
                Take(AtHour((value.Hour % 12) + (isLate ? 12 : 0)));
            }
            return;
        }
        if (!char.IsAsciiDigit(given) || (form[0] == 'M' && form.Length > 2))
        {
            return;
        }
        (int from, int to, int room) = RangeOf(form);
        typed += given;
        typed = int.Parse(typed, CultureInfo.InvariantCulture) > to ? given.ToString() : typed;
        if (typed.Length == room && int.Parse(typed, CultureInfo.InvariantCulture) >= from)
        {
            Settle();
        }
        Repaint();

        bool Begins(string half, char otherwise) => char.ToUpperInvariant(given) == char.ToUpperInvariant(half.FirstOrDefault(otherwise));
    }

    private (int Least, int Most, int Room) RangeOf(string form) => form[0] switch
    {
        'y' => form.Length > 2 ? (0, 9999, 4) : (0, 99, 2), 'M' => (1, MonthsNow, 2), 'd' => (1, DaysNow, 2), 'h' => (1, 12, 2), 'H' => (0, 23, 2), _ => (0, 59, 2),
    };

    /// <summary>What was typed is the part's value from now on, where it can be one.</summary>
    private void Settle()
    {
        if (typed.Length == 0 || FormAt is not { } form)
        {
            return;
        }
        int number = int.Parse(typed, CultureInfo.InvariantCulture);
        typed = string.Empty;
        // A year of up to two digits is one of the hundred round now; there is none before the first or after the last it can be.
        number = form[0] == 'y' && number < 100 ? Days.ToFourDigitYear(number) : number;
        if (number < RangeOf(form).Least)
        {
            return;
        }
        Take(form[0] switch
        {
            'y' => YearsOn(number - Days.GetYear(value)), 'M' => InMonth(number), 'd' => OnDay(number), 'h' => AtHour((number % 12) + (value.Hour >= 12 ? 12 : 0)), 'H' => AtHour(number),
            'm' => value.AddMinutes(number - value.Minute), _ => value.AddSeconds(number - value.Second),
        });
    }

    private void Take(DateTime chosen)
    {
        chosen = chosen < least ? least : chosen > most ? most : chosen;
        if (chosen != value)
        {
            value = chosen;
            Say();
        }
        Repaint();
    }

    private void Turn()
    {
        isSet = !isSet;
        Say();
        Repaint();
    }

    private void Say()
    {
        Change told = new() { Told = new Notice { From = Window.Handle, Id = Window.Id, What = Changed }, Has = isSet ? HasDate : None };
        MonthView.Write(value, told.Time);
        Desk.Tell(Window, Wm.Notify, Window.Id, (nint)(&told));
    }

    /// <summary>A press takes the keys to the part under it, or to the one before where it is on what stands between two; on the check box it turns that.</summary>
    private void Press(int x)
    {
        Settle();
        if (!Window.Has(Spins) && x >= Client.Width - EndRoom)
        {
            Drop();
            return;
        }
        int left = Pad;
        if (Window.Has(ShowsNone))
        {
            left += CheckRoom + CheckLeft;
            if (x < left)
            {
                part = Check;
                Turn();
                return;
            }
        }
        if (!isSet)
        {
            // Its parts are nobody's while it is off.
            part = Check;
            Repaint();
            return;
        }
        part = Nowhere;
        foreach ((int index, (string Text, int Width, uint Stands, string? Form) field) in Fields().Index())
        {
            if (IsValue(field.Form) && (x >= left || part < 0))
            {
                part = index;
            }
            left += field.Width;
        }
        Repaint();
    }
}
