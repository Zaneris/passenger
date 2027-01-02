using System.Globalization;
using System.Text.RegularExpressions;

namespace Passenger.Win32;

/// <summary>What a calendar says of its parts (MCM_GETCALENDARGRIDINFO), of which Windows Forms tells who reads the screen: where each month, its header, its rows and its days are, the days they stand for and what
/// they say. As Windows answers it (Win32Asks' month-grids).</summary>
internal sealed unsafe partial class MonthView
{
    /// <summary>The parts asked of (MCGIP_), and what of them (MCGIF_).</summary>
    private const int All = 0, NextArrow = 1, BackArrow = 2, Today = 3, OneMonth = 4, Header = 5, Body = 6, OneRow = 7, OneCell = 8, OfDate = 1, OfPlace = 2, OfName = 4;

    /// <summary>MCGRIDINFO.</summary>
    internal struct Grid
    {
        public uint Size;
        public int Part, Wants, Month, Row, Column, IsChosen;
        public fixed ushort From[8];
        public fixed ushort To[8];
        public Rect Place;
        public char* Name;
        public nint Room;
    }

    /// <summary>A mark the system puts before each word and number of a date, by which it reads from the left in any text.</summary>
    private const string FromLeft = "\u200E";

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordsOfDate();

    private static string Marked(string date) => WordsOfDate().Replace(date, FromLeft + "$0");

    private int CellsInRow => view == 0 ? Days : CellsAcross;

    private nint Tell(Grid* asked)
    {
        if (asked->Size != sizeof(Grid) || asked->Part is < All or > OneCell || (asked->Part >= OneMonth && (asked->Month < 0 || asked->Month >= MonthsShown)))
        {
            return 0;
        }
        bool came = false;
        if ((asked->Wants & OfDate) != 0 && DatesOf(asked->Part, asked->Month, asked->Row, asked->Column) is var (first, last))
        {
            Write(first.Date, asked->From);
            Write(last.Date, asked->To);
            if (asked->Part == OneCell)
            {
                asked->IsChosen = from.Date <= last && (view == 0 ? to.Date >= first : from.Date >= first) ? 1 : 0;
            }
            came = true;
        }
        if ((asked->Wants & OfPlace) != 0)
        {
            asked->Place = PlaceOf(asked->Part, asked->Month, asked->Row, asked->Column);
            came = true;
        }
        if ((asked->Wants & OfName) != 0 && asked->Name != null && NameOf(asked->Part, asked->Month, asked->Row, asked->Column) is { } name)
        {
            Strings.Put(name, asked->Name, (int)Math.Min(asked->Room, int.MaxValue));
            came = true;
        }
        return came ? 1 : 0;
    }

    private DateTime MonthAt(int month) => view == 0 ? shown.AddMonths(month) : MonthOf(CellOf(view == Year ? 0 : 1).First);

    private DateTime MonthEnd(int month) => view == 0 ? shown.AddMonths(month + 1).AddDays(-1) : EndOf(CellOf(view == Year ? Cells - 1 : Cells - 2).Last);

    /// <summary>The days of a cell by its row and its column, those past the last column on into the next row's; the names over the days count as the first row.</summary>
    private (DateTime First, DateTime Last) CellDays(int month, int row, int column)
    {
        int cell = (Math.Max(0, row) * CellsInRow) + column;
        if (view == 0)
        {
            DateTime day = FirstIn(month).AddDays(cell);
            return (day, day);
        }
        (int begins, int ends) = CellOf(cell);
        return (MonthOf(Math.Clamp(begins, NumberOf(Earliest), NumberOf(Latest))), EndOf(ends));
    }

    /// <summary>Whether a day is shown in a month's room: one of its own, or one before the first month or after the last, that may be chosen.</summary>
    private bool IsShown(int month, DateTime first, DateTime last) =>
        last >= least && first <= most && (view == 0 ? (first >= MonthAt(month) || month == 0) && (first <= MonthEnd(month) || month == MonthsShown - 1) : view != Year || first.Year == shown.Year);

    private (DateTime First, DateTime Last)? DatesOf(int part, int month, int row, int column)
    {
        switch (part)
        {
            case All:
                return (Within(CellDays(0, 0, 0).First), Within(view == 0 ? FirstIn(MonthsShown - 1).AddDays((Weeks * Days) - 1) : CellDays(0, 0, Cells - 1).Last));
            case Today:
                return (today.Date, today.Date);
            case OneMonth or Header or Body:
                return (Within(MonthAt(month)), Within(MonthEnd(month)));
            case OneCell when column >= 0:
                (DateTime first, DateTime last) = CellDays(month, row, column);
                return IsShown(month, first, last) ? (first, last) : null;
            case OneRow or OneCell:
                // A row is told from its month's first day on, and no shorter for that.
                (DateTime begins, DateTime ends) = CellDays(month, row, 0);
                DateTime own = row == 0 && MonthAt(month) is var of && begins < of ? of : begins;
                if (!IsShown(month, own, own) || own < least)
                {
                    return null;
                }
                return part == OneCell && view == 0 ? (own, own)
                    : part == OneCell ? (own, own == begins ? ends : CellDays(month, row, 1).Last)
                    : (own, Within(view == 0 ? own.AddDays(Days - 1) : own.AddMonths(CellsInRow * (((ends.Year - begins.Year) * MonthsAYear) + ends.Month - begins.Month + 1)).AddDays(-1)));
            default:
                return null;
        }
    }

    private Rect PlaceOf(int part, int month, int row, int column)
    {
        const int Arrow = 16, ArrowTop = 11, InFoot = 1, BesideNumber = 1, BesideBox = 2;
        (int across, int down, int left, int top) = Origin;
        int weeks = NumbersWeeks && view == 0 ? WeekRoom : 0, wide = (Days * Column) + (NumbersWeeks ? WeekRoom + WeekEnds : 0);
        int foot = top + ((down - 1) * StepDown) + WeeksTop + (Weeks * Week), under = Window.Has(NoToday) ? 0 : Week + 2;
        (int x, int y) = (left + Margin + (month % across * Step), top + (month / across * StepDown));
        (int across1, int high, int body) = view == 0 ? (Column, Week, WeeksTop) : (wide / CellsAcross, (Weeks + 1) * Week / CellsDown, NamesTop);
        int told = Face.Width(TodayText, kerned: true) + Week + BesideBox;
        // The names over the days are a row's height over the first, in every view.
        (int rowTop, int rowFoot) = row < 0 ? (y + body - Week, y + body) : (y + body + (row * high), y + body + ((row + 1) * high));
        return part switch
        {
            All => new Rect(left + Margin, top + Margin, left + Margin + ((across - 1) * Step) + wide, foot + under),
            NextArrow => new Rect(left + Margin + ((across - 1) * Step) + wide - Arrow, top + ArrowTop, left + Margin + ((across - 1) * Step) + wide, top + ArrowTop + Arrow),
            BackArrow => new Rect(left + Margin, top + ArrowTop, left + Margin + Arrow, top + ArrowTop + Arrow),
            Today when under == 0 => default,
            Today => across > 1 ? new Rect(left + Margin + InFoot, foot, left + Margin + ((across - 1) * Step) + wide - InFoot, foot + under) : new Rect((Client.Width - told) / 2, foot, ((Client.Width - told) / 2) + told, foot + under),
            OneMonth => new Rect(x, y + Margin, x + wide, y + WeeksTop + (Weeks * Week)),
            Header => new Rect(x, y + Margin, x + wide, y + NamesTop),
            Body => new Rect(x, y + NamesTop, x + wide, y + WeeksTop + (Weeks * Week)),
            OneRow => new Rect(x, rowTop, x + wide, rowFoot),
            _ when column < 0 => new Rect(x + (weeks > 0 ? BesideNumber : 0), rowTop, x + weeks, rowFoot),
            _ => new Rect(x + weeks + (column * across1), rowTop, x + weeks + ((column + 1) * across1), rowFoot),
        };
    }

    private string? NameOf(int part, int month, int row, int column)
    {
        CultureInfo named = CultureDates.For(shown.AddMonths(month), Culture);
        switch (part)
        {
            case OneMonth when view == 0:
                return Marked(from.ToString(named.DateTimeFormat.LongDatePattern, named));
            case OneMonth:
                return Enumerable.Range(0, Cells).Where(cell => NumberOf(from) >= CellOf(cell).First && NumberOf(from) <= CellOf(cell).Last).Select(CellName).FirstOrDefault();
            case Header when view == 0:
                return Marked(shown.AddMonths(month).ToString(named.DateTimeFormat.YearMonthPattern, named));
            case Header:
                return Marked(view == Year ? CultureDates.Year(shown.Year, Culture) : $"{CultureDates.Year(MonthAt(0).Year, Culture)}-{CultureDates.Year(MonthEnd(0).Year, Culture)}");
            case OneCell when row < 0:
                return view == 0 && column >= 0 ? Names.AbbreviatedDayNames[(FirstDay + column) % Days] : null;
            case OneCell when column < 0:
                return view == 0 && DatesOf(OneCell, month, row, column) is var (begins, _) ? named.DateTimeFormat.Calendar.GetWeekOfYear(CellDays(month, row, 0).First, Names.CalendarWeekRule, (DayOfWeek)FirstDay).ToString(CultureInfo.InvariantCulture) : null;
            case OneCell:
                return DatesOf(OneCell, month, row, column) is not var (day, _) ? null : view == 0 ? Marked(CultureDates.For(day, Culture).DateTimeFormat.Calendar.GetDayOfMonth(day).ToString(CultureInfo.InvariantCulture)) : CellName((row * CellsInRow) + column);
            default:
                return null;
        }
    }

    /// <summary>What a cell says where months or years are shown.</summary>
    private string CellName(int cell)
    {
        (int begins, int ends) = CellOf(cell);
        string year = CultureDates.Year(begins / MonthsAYear, Culture);
        return Marked(view == Year ? Names.AbbreviatedMonthNames[begins % MonthsAYear] : view == Century ? $"{year}-\n{CultureDates.Year(ends / MonthsAYear, Culture)}" : year);
    }
}
