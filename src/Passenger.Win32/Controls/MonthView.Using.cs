using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What a person does with a calendar: its keys, a day pressed or several dragged over, and its arrows from month to month. Its holder is told of
/// each change of the days chosen, and once more as they are settled on.</summary>
internal sealed unsafe partial class MonthView
{
    /// <summary>What its holder is told (NMSELCHANGE): the first day chosen and the last.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Choice
    {
        public Notice Told;
        public fixed ushort From[8];
        public fixed ushort To[8];
    }

    /// <summary>What its holder is told as it goes to another view (NMVIEWCHANGE): the one there was and the one there is.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Views
    {
        public Notice Told;
        public int Before, Now;
    }

    public const int Changed = -749, Settled = -746;

    private const int ViewChanged = -750, LetGo = -16;

    /// <summary>The day chosen.</summary>
    public DateTime Chosen => at.Date;

    /// <summary>What Enter and Escape, and Alt with Up or Down, are told to where it is open under a date's box, which has no change told of as it goes to another view.</summary>
    public Action<int>? Typed { get; set; }

    /// <summary>Begins with a day chosen and between which others may be.</summary>
    public void Begin(DateTime day, DateTime from, DateTime to)
    {
        (least, most) = (from < Earliest ? Earliest : from.Date, to > Latest ? Latest : to.Date);
        Put(day, day);
    }

    /// <summary>MCHITTESTINFO: a point, what is under it (MCHT_), and the day there.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Asked
    {
        public uint Size;
        public Point At;
        public uint Hit;
        public fixed ushort Day[8];
    }

    /// <summary>Its first style: several days can be chosen.</summary>
    private const uint Several = 0x2;

    /// <summary>The first month shown.</summary>
    private DateTime shown = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    /// <summary>The day the choice began at, and the one the keys are at.</summary>
    private DateTime anchor = DateTime.Today;
    private DateTime at = DateTime.Today;
    private int mostDays = Days;

    /// <summary>Whether the person last stretched the choice on from its first day, and not back from its last: that end is held from then on.</summary>
    private bool isFromFirst;

    /// <summary>The days that can be chosen: all there are, or as the program says.</summary>
    internal static readonly DateTime Earliest = new(1753, 1, 1);
    internal static readonly DateTime Latest = new(9998, 12, 31);
    private DateTime least = Earliest;
    private DateTime most = Latest;

    private bool isHeld;

    /// <summary>How many months, or years of its year, the program has an arrow, the wheel and a page's key go; 0 for its own way.</summary>
    private int step;

    /// <summary>One where the program said nothing, however many stand side by side.</summary>
    private int StepBy => Math.Max(1, step);

    /// <summary>Its views beyond the month (MCMV_), and how many cells those have.</summary>
    private const int Year = 1, Century = 3, CellsAcross = 4, CellsDown = 3, Cells = CellsAcross * CellsDown;

    private int view;

    private nint? Used(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.GetDialogCode:
                // One open under a date box takes Enter and Escape itself, as a program goes through a dialog's keys for every window that is none of its own.
                return Typed is null ? DialogCode.Arrows : DialogCode.Arrows | DialogCode.All;
            case Wm.SetFocus or Wm.KillFocus:
                Repaint();
                return 0;
            case Wm.KeyDown when (int)w == VirtualKey.Enter && view > 0 && Typed is null:
                Look(view - 1, chooses: false);
                return 0;
            case Wm.Char when (int)w is VirtualKey.Enter or VirtualKey.Escape && Typed is { } typed:
                typed((int)w);
                return 0;
            case Wm.SystemKeyDown when (int)w is VirtualKey.Up or VirtualKey.Down && Typed is { } closes:
                closes((int)w);
                return 0;
            case Wm.KeyDown when (int)w == VirtualKey.Enter:
                Say(Settled);
                return 0;
            case Wm.KeyDown when (int)w is VirtualKey.Up or VirtualKey.Down && InputCalls.GetKeyState(VirtualKey.Control) < 0:
                Look(view + ((int)w == VirtualKey.Up ? 1 : -1), chooses: true);
                return 0;
            case Wm.MouseWheel:
                Turn((short)(w >> 16) > 0 ? -StepBy : StepBy);
                return 0;
            case Wm.Size:
                Show(shown);
                return null;
            case Common.MonthHitTest:
                return Under((Asked*)l);
            case Common.MonthGetView:
                return view;
            case Common.MonthSetView:
                Look((int)l, chooses: true);
                return 1;
            case Wm.KeyDown when view > 0 && Gone((int)w) is { } there:
                ChooseCell(there);
                return 0;
            case Wm.KeyDown when Gone((int)w) is { } to:
                Choose(to, InputCalls.GetKeyState(VirtualKey.Shift) < 0);
                return 0;
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick:
                Press(new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.MouseMove when isHeld:
                if (DayAt(new Point((short)l, (short)(l >> 16))) is { } over)
                {
                    Choose(over, extends: true);
                }
                return 0;
            case Wm.LeftButtonUp when isHeld:
                Desk.CaptureBy(0);
                Say(Settled);
                return 0;
            case Wm.CaptureChanged:
                isHeld = false;
                return 0;
            default:
                return null;
        }
    }

    /// <summary>Where a key goes from the day the keys are at, a month or a year of it where those are shown; none for one that goes nowhere.</summary>
    private DateTime? Gone(int key)
    {
        bool control = InputCalls.GetKeyState(VirtualKey.Control) < 0;
        DateTime month = new(at.Year, at.Month, 1);
        if (view > 0)
        {
            return key switch
            {
                VirtualKey.Left => Moved(-1), VirtualKey.Right => Moved(1), VirtualKey.Up when !control => Moved(-CellsAcross), VirtualKey.Down when !control => Moved(CellsAcross), VirtualKey.PageUp => Moved(-Cells),
                VirtualKey.PageDown => Moved(Cells), _ => null,
            };
        }
        return key switch
        {
            VirtualKey.Left => at.AddDays(-1), VirtualKey.Right => at.AddDays(1), VirtualKey.Up when !control => at.AddDays(-Days), VirtualKey.Down when !control => at.AddDays(Days), VirtualKey.PageUp => Paged(-1), VirtualKey.PageDown => Paged(1),
            VirtualKey.Home => control ? First : month, VirtualKey.End => control ? First.AddDays((Weeks * Days) - 1) : month.AddMonths(1).AddDays(-1), _ => null,
        };
    }

    /// <summary>A month on or back; out of a month only some of whose days can be chosen, the first day.</summary>
    private DateTime Paged(int by)
    {
        int to = NumberOf(at) + (by * StepBy);
        if (to < NumberOf(Earliest) || to > NumberOf(Latest))
        {
            return by < 0 ? Earliest : Latest;
        }
        DateTime there = at.AddMonths(by * StepBy);
        bool isOutOfPart = by < 0 ? NumberOf(at) == NumberOf(most) && most.AddDays(1).Day != 1 : NumberOf(at) == NumberOf(least) && least.Day != 1;
        return isOutOfPart && IsWithin(there) ? Within(MonthOf(NumberOf(there))) : there;
    }

    /// <summary>What is chosen, some cells of this view on. One on or a row, where not all of that cell can be, stays in the cell it is in; a page goes to
    /// the nearest there is.</summary>
    private DateTime Moved(int cells)
    {
        int many = view == Year ? 1 : YearsIn(view) * MonthsAYear, month = NumberOf(at) + (cells * many);
        if (Math.Abs(cells) < Cells && StandsFor(month) is var there && (there < least || there > most))
        {
            month = NumberOf(at);
        }
        return Within(StandsFor(Math.Clamp(month, NumberOf(least), NumberOf(most))));
    }

    /// <summary>The day a cell stands for as it is chosen, by a month in it: its last, or under a date's box the day of the month there was.</summary>
    private DateTime StandsFor(int month)
    {
        int many = view == Year ? 1 : YearsIn(view) * MonthsAYear;
        if (Typed is null)
        {
            return EndOf((month / many * many) + many - 1);
        }
        DateTime first = MonthOf(Math.Clamp(month, NumberOf(Earliest), NumberOf(Latest)));
        return first.AddDays(Math.Min(at.Day, DateTime.DaysInMonth(first.Year, first.Month)) - 1);
    }

    /// <summary>How many years a cell of a view stands for.</summary>
    private static int YearsIn(int view) => view switch { Century => 10, _ => 1 };

    private const int MonthsAYear = 12;

    /// <summary>A month by its number, as there are cells past the last year a date has.</summary>
    private static int NumberOf(DateTime day) => (day.Year * MonthsAYear) + day.Month - 1;

    private static DateTime MonthOf(int number) => new(number / MonthsAYear, (number % MonthsAYear) + 1, 1);

    /// <summary>A month's last day, as far as there are any.</summary>
    private static DateTime EndOf(int number) => MonthOf(Math.Clamp(number, NumberOf(Earliest), NumberOf(Latest))).AddMonths(1).AddDays(-1);

    private bool IsWithin(DateTime day) => day.Date >= least && day.Date <= most;

    private DateTime Within(DateTime day) => day < least ? least : day > most ? most : day;

    /// <summary>The last month shown.</summary>
    private DateTime LastMonth => shown.AddMonths(MonthsShown - 1);

    /// <summary>Shows a month first, or as near to it as there are days to choose: none of only such as can't be.</summary>
    private void Show(DateTime month) =>
        shown = MonthOf(Math.Max(NumberOf(least), Math.Min(NumberOf(month), NumberOf(most) - MonthsShown + 1)));

    /// <summary>Goes out to a wider view, or in again, what is chosen shown in it.</summary>
    private void Look(int other, bool chooses)
    {
        if (other is < 0 or > Century || other == view)
        {
            return;
        }
        bool isOut = other > view;
        Views told = new() { Told = new Notice { From = Window.Handle, Id = Window.Id, What = ViewChanged }, Before = view, Now = other };
        view = other;
        if (Typed is null)
        {
            Desk.Tell(Window, Wm.Notify, Window.Id, (nint)(&told));
        }
        if (chooses && isOut && Typed is null)
        {
            // Where not all of it can be chosen, what is stays.
            DateTime last = new DateTime(at.Year, view == Year ? at.Month : MonthsAYear, 1).AddMonths(1).AddDays(-1);
            ChooseCell(last > most ? at : last);
        }
        else if (view == 0 && NumberOf(from) != NumberOf(to))
        {
            ChooseCell(EndOf(NumberOf(from)));
        }
        Show(at);
        Repaint();
    }

    private void Press(Point point)
    {
        if (ArrowAt(point) is int by and not 0)
        {
            Turn(by * StepBy);
        }
        else if (IsOnTitle(point.Y) && IsOnMonth(point.X))
        {
            if (view == 0 && NumberOf(shown) + MonthAt(point) is var pressed && pressed != NumberOf(at))
            {
                at = Within(EndOf(pressed));
            }
            Say(LetGo);
            Look(view + 1, chooses: true);
        }
        else if (view > 0)
        {
            if (CellAt(point) is { } cell)
            {
                Take(Within(StandsFor(CellOf(cell).First)));
                Say(Changed);
                Say(LetGo);
                Look(view - 1, chooses: false);
            }
        }
        else if (DayAt(point) is { } day)
        {
            isHeld = true;
            Desk.CaptureBy(Window.Handle);
            Choose(day, InputCalls.GetKeyState(VirtualKey.Shift) < 0);
        }
        else if (IsToday(point))
        {
            Choose(IsWithin(today) ? today.Date : at, extends: false);
            Say(Settled);
        }
    }

    private nint Under(Asked* asked)
    {
        const uint Title = 0x10000, Arrow = 0x10003, OfDays = 0x20001, Names = 0x20002, Today = 0x30000, Beside = 0x20000, Next = 0x01000000, Before = 0x02000000;
        Point point = asked->At;
        DateTime? day = view == 0 ? DayAt(point) : null;
        asked->Hit = ArrowAt(point) switch { 1 => Arrow | Next, -1 => Arrow | Before, _ => 0 };
        if (day is { } there)
        {
            asked->Hit = OfDays | (there < shown ? Before : there >= shown.AddMonths(MonthsShown) ? Next : 0);
            Write(there, asked->Day);
        }
        else if (asked->Hit == 0)
        {
            asked->Hit = point.Y < 0 || point.X < Origin.Left + Margin || point.X >= Origin.Left + Margin + (Origin.Across * Step) - Between || point.Y >= Client.Height ? 0 : !IsOnMonth(point.X) ? Beside : IsOnTitle(point.Y) ? Title : point.Y < Origin.Top + WeeksTop ? Names : IsToday(point) ? Today : 0;
        }
        return (nint)asked->Hit;
    }

    /// <summary>Whether a place across is on what a month shows, and not between two or at the side.</summary>
    private bool IsOnMonth(int x) => x - Origin.Left - Margin is >= 0 and int across && across < (Origin.Across * Step) - Between && across % Step < Step - Between;

    private bool IsToday(Point point)
    {
        (_, int down, int left, int top) = Origin;
        int from = top + ((down - 1) * StepDown) + WeeksTop + (Weeks * Week);
        return !Window.Has(NoToday) && point.Y >= from && point.Y < from + Week && point.X >= left + TodayAt.From && point.X < left + TodayAt.To;
    }

    /// <summary>Whether a point is on the row of a month's title.</summary>
    private bool IsOnTitle(int y) => y - Origin.Top is >= 0 and int down && down < Origin.Down * StepDown && down % StepDown < NamesTop;

    /// <summary>Which way the arrow at a point goes: -1, 1, or 0 for none.</summary>
    private int ArrowAt(Point point)
    {
        const int Wide = 16;
        (int across, _, int left, int top) = Origin;
        int from = left + Margin, to = from + (across * Step) - Between;
        return point.Y < top || point.Y >= top + NamesTop || point.X < from || point.X >= to ? 0 : point.X < from + Wide ? -1 : point.X >= to - Wide ? 1 : 0;
    }

    /// <summary>A month, a year or more on or back, where there is a day to choose: its first is chosen, or the last of its first cell where cells are
    /// shown, unless what is stays in sight.</summary>
    private void Turn(int by)
    {
        DateTime before = shown;
        if (view == 0)
        {
            Show(MonthOf(Math.Clamp(NumberOf(shown) + by, NumberOf(Earliest), NumberOf(Latest))));
            if (shown != before && (NumberOf(from) < NumberOf(shown) || NumberOf(to) > NumberOf(LastMonth)))
            {
                // As many days as were chosen: the month's first, or its last.
                int more = (to.Date - from.Date).Days;
                DateTime begins = isFromFirst ? EndOf(NumberOf(shown)).AddDays(-more) : shown;
                (anchor, from) = (Within(begins), Within(begins));
                (at, to) = (Within(begins.AddDays(more)), Within(begins.AddDays(more)));
                Say(Changed);
            }
            Repaint();
            return;
        }
        int first = view == Year ? 0 : 1, last = view == Year ? Cells : Cells - 1, years = view == Year ? 1 : YearsIn(view) * 10;
        if (shown.Year + (by * years) is var year && (year < 1 || year > DateTime.MaxValue.Year))
        {
            return;
        }
        shown = new DateTime(year, 1, 1);
        for (int cell = first; cell < last; cell++)
        {
            if (IsWithin(cell))
            {
                ChooseCell(StandsFor(CellOf(cell).First));
                Repaint();
                return;
            }
        }
        shown = before;
    }

    /// <summary>What a cell of the view stands for, from month to month by their numbers: a month of the year, or a year of the ten, with one before and one
    /// after them.</summary>
    private (int First, int Last) CellOf(int cell)
    {
        int ten = YearsIn(view) * 10, first = view == Year ? (shown.Year * MonthsAYear) + cell : ((shown.Year / ten * ten) + ((cell - 1) * YearsIn(view))) * MonthsAYear;
        return (first, view == Year ? first : first + (YearsIn(view) * MonthsAYear) - 1);
    }

    /// <summary>Whether a cell has a day that can be chosen: one that hasn't isn't there.</summary>
    private bool IsWithin(int cell) => CellOf(cell) is var (first, last) && last >= NumberOf(least) && first <= NumberOf(most);

    private int? CellAt(Point point)
    {
        for (int cell = 0; cell < Cells; cell++)
        {
            if (PlaceOf(cell).Holds(point) && IsWithin(cell))
            {
                return cell;
            }
        }
        return null;
    }

    private DateTime? DayAt(Point point)
    {
        (int across, _, int left, int top) = Origin;
        int month = MonthAt(point);
        (int x, int y) = (point.X - left - (month % across * Step) - Margin - (NumbersWeeks ? WeekRoom : 0), point.Y - top - (month / across * StepDown) - WeeksTop);
        return x < 0 || y < 0 || x >= Days * Column || y >= Weeks * Week || FirstIn(month).AddDays((y / Week * Days) + (x / Column)) is var day && !IsWithin(day) ? null : day;
    }

    /// <summary>Which of the months shown a point is on, or nearest to.</summary>
    private int MonthAt(Point point) => Origin is var (across, down, left, top) ? Math.Clamp((point.X - left) / Step, 0, across - 1) + (Math.Clamp((point.Y - top) / StepDown, 0, down - 1) * across) : 0;

    /// <summary>Has a month or a year chosen by its last day, with as many of its other days as may be chosen: the last, or its first.</summary>
    private void Take(DateTime last)
    {
        int most = Window.Has(Several) ? mostDays : 1;
        DateTime first = Within(view > 1 ? new DateTime(last.Year, 1, 1) : new DateTime(last.Year, last.Month, 1));
        if (most > 1 && (last - first).Days >= most)
        {
            (first, last) = isFromFirst ? (first, first.AddDays(most - 1)) : (last.AddDays(1 - most), last);
        }
        (from, to) = (most > 1 ? first : last, last);
        (anchor, at) = isFromFirst ? (from, to) : (to, to);
    }

    /// <summary>The same as the person's choice, brought in sight and told.</summary>
    private void ChooseCell(DateTime last)
    {
        (DateTime, DateTime) before = (from, to);
        Take(Within(last));
        if (before != (from, to))
        {
            BringInSight(at);
            Repaint();
            Say(Changed);
        }
    }

    /// <summary>Chooses a day alone, or all from where the choice began to it, no more of them than may be.</summary>
    private void Choose(DateTime day, bool extends)
    {
        day = Within(day);
        if (extends && Window.Has(Several))
        {
            isFromFirst = day >= anchor;
            int reach = Math.Clamp((day - anchor).Days, 1 - mostDays, mostDays - 1);
            at = anchor.AddDays(reach);
        }
        else
        {
            (anchor, at) = (day, day);
        }
        (DateTime first, DateTime last) = at < anchor ? (at, anchor) : (anchor, at);
        if ((first, last) == (from, to))
        {
            return;
        }
        (from, to) = (first, last);
        BringInSight(at);
        Repaint();
        Say(Changed);
    }

    /// <summary>Shows the month of a day, no further on or back than that takes.</summary>
    private void BringInSight(DateTime day)
    {
        if (NumberOf(day) < NumberOf(shown) || NumberOf(day) > NumberOf(LastMonth))
        {
            Show(day < shown ? day : MonthOf(NumberOf(day) + 1 - MonthsShown));
        }
    }

    private void Say(int what)
    {
        Choice told = new() { Told = new Notice { From = Window.Handle, Id = Window.Id, What = what } };
        Write(from, told.From);
        Write(to, told.To);
        Desk.Tell(Window, Wm.Notify, Window.Id, (nint)(&told));
    }
}
