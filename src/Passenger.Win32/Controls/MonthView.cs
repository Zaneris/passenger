using System.Globalization;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A month's calendar: its title, its days' names, six weeks, the days chosen and today.</summary>
internal sealed unsafe partial class MonthView(Window window) : SystemControl(window)
{
    /// <summary>Its styles (MCS_): several days chosen, week numbers, no ring round today, no line telling today.</summary>
    private const uint WeekNumbers = 0x4, NoRing = 0x8, NoToday = 0x10;

    private const int Weeks = 6, Days = 7, NameRoom = 6, TitleBelow = 7, NamesBelow = 1, DayRoom = 8, MostMonths = 12, WeekRoom = 19, WeekEnds = 3;

    /// <summary>How round the box about today is.</summary>
    private const float Corner = 1.5f;

    private const uint Line = 0xFFE5E5E5, Accent = 0xFF0067C0, ChosenEdge = 0xFF979797, ChosenFill = 0xFFD9D9D9, LitEdge = 0xFF0078D4, LitFill = 0xFFCCE8FF, Around = 0xFF979797, Faint = 0xFF7C7C7C;

    private DateTime from = DateTime.Today;
    private DateTime to = DateTime.Today;
    private DateTime today = DateTime.Today;
    private uint ground = 0xFFFFFF;
    private uint ink;
    private uint faint = 0xFF000000;
    private int? firstDay;

    /// <summary>Which ends of its range its program has said, and its colors by their numbers (MCSC_), of which those of its title are only kept.</summary>
    private int ends;
    private readonly uint[] colors = [0xFFFFFF, 0, 0xD1B499, 0, 0xFFFFFF, Contexts.ReferenceOf(SystemColors.Of(SystemColor.GrayText))];

    /// <summary>The theme's own font, whatever font it is given.</summary>
    protected override Face Face { get; } = Face.Of("Segoe UI", -12, 400, italic: false);

    private static CultureInfo Culture => CultureDates.OfMonths(CultureInfo.CurrentCulture);

    private static DateTimeFormatInfo Names => Culture.DateTimeFormat;

    private int FirstDay => firstDay ?? (int)Names.FirstDayOfWeek;

    private bool NumbersWeeks => Window.Has(WeekNumbers);

    /// <summary>A day's column: the widest of their names and its room.</summary>
    private int Column => Names.AbbreviatedDayNames.Max(name => Face.Width(name, kerned: true)) + NameRoom;

    private int Week => Face.Height;

    /// <summary>Whether it is open under a date's box: with no line of its own, and as much smaller as its room round it was.</summary>
    public bool IsBare { get; set; }

    /// <summary>The box it is open under keeps them.</summary>
    protected override bool TakesKeys => !IsBare;

    private int Side => IsBare ? 0 : 4;

    private int TitleAbove => IsBare ? 7 : 12;

    private int Foot => IsBare ? 2 : 5;

    /// <summary>How far right of its column a day's box stands.</summary>
    private int Aside => IsBare ? 0 : 1;

    private int NamesTop => TitleAbove + Face.Height + TitleBelow;

    private int WeeksTop => NamesTop + Face.Height + NamesBelow;

    /// <summary>The size one month needs, its line round it.</summary>
    public Size Least => new((Column * Days) + (2 * Side) + (NumbersWeeks ? WeekRoom + WeekEnds : 0), WeeksTop + (Weeks * Week) + (Window.Has(NoToday) ? 0 : Week) + Foot);

    /// <summary>The first day shown: the week the month begins in, or one more where it begins one.</summary>
    private DateTime First
    {
        get
        {
            int before = ((int)shown.DayOfWeek - FirstDay + Days) % Days;
            return shown.AddDays(before == 0 ? -Days : -before);
        }
    }

    private DateTime FirstIn(int month) => month == 0 ? First : FirstOf(shown.AddMonths(month));

    /// <summary>What a month has at each side within its size, and how far what is in one is from what is in the next, beside it and under it.</summary>
    private int Margin => Side + Aside;

    private const int Between = 3, BetweenRows = 7;

    /// <summary>How far one month is from the next beside it, and from the one under it.</summary>
    private int Step => Least.Width - (2 * Side) + Between;

    private int StepDown => WeeksTop - TitleAbove + (Weeks * Week) + BetweenRows;

    /// <summary>How many months stand beside and under each other, and where the first begins: they are in the middle together.</summary>
    private (int Across, int Down, int Left, int Top) Origin
    {
        get
        {
            (int across, int down) = (Math.Max(1, (Client.Width - (2 * Margin) + Between) / Step), Math.Max(1, ((Client.Height - Whole(1, 1).Height) / StepDown) + 1));
            return (across, down, (Client.Width - Whole(across, down).Width) / 2, (Client.Height - Whole(across, down).Height) / 2);
        }
    }

    /// <summary>The room so many months take, with what is round them.</summary>
    private Size Whole(int across, int down) => new((across * Step) - Between + (2 * Margin), ((down - 1) * StepDown) + Least.Height + (2 * Aside));

    private int MonthsShown => Origin is var (across, down, _, _) ? Math.Min(MostMonths, across * down) : 1;

    /// <summary>SYSTEMTIME: the year, month, weekday and day first.</summary>
    internal static DateTime Read(ushort* time) => new(Math.Max((ushort)1, time[0]), Math.Clamp(time[1], (ushort)1, (ushort)12), Math.Clamp(time[3], (ushort)1, (ushort)31), time[4], time[5], time[6], DateTimeKind.Unspecified);

    internal static void Write(DateTime time, ushort* into)
    {
        const int Fields = 8;
        new Span<ushort>(into, Fields).Clear();
        (into[0], into[1], into[2], into[3], into[4], into[5], into[6], into[7]) = ((ushort)time.Year, (ushort)time.Month, (ushort)time.DayOfWeek, (ushort)time.Day, (ushort)time.Hour, (ushort)time.Minute, (ushort)time.Second, (ushort)time.Millisecond);
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        const int Fields = 8;
        switch (message)
        {
            case Common.MonthGetLeastSize:
                *(Rect*)l = new Rect(0, 0, Least.Width, Least.Height);
                return 1;
            case Common.MonthGetTodayWidth:
                return Face.Width(TodayText, kerned: true) + Column + Side;
            case Common.MonthSetToday:
                today = l == 0 ? DateTime.Today : Read((ushort*)l);
                Repaint();
                return 0;
            case Common.MonthGetToday:
                Write(today, (ushort*)l);
                return 1;
            case Common.MonthSetSel:
                Put(Read((ushort*)l), Read((ushort*)l));
                return 1;
            case Common.MonthSetSelRange:
                Put(Read((ushort*)l), Read((ushort*)l + Fields));
                return 1;
            case Common.MonthGetSel:
                Write(from, (ushort*)l);
                return 1;
            case Common.MonthGetRangeShown:
                // Of ten years or a hundred, those before and after them only where it is asked for days beside a month's too.
                int beside = view > Year && w == 0 ? 1 : 0;
                (DateTime begins, DateTime finishes) = view > 0 ? (MonthOf(Math.Max(CellOf(beside).First, NumberOf(least))), EndOf(CellOf(Cells - 1 - beside).Last)) : w == 0 ? (shown, LastMonth.AddMonths(1).AddDays(-1)) : (First, FirstIn(MonthsShown - 1).AddDays((Weeks * Days) - 1));
                Write(Within(begins), (ushort*)l);
                Write(Within(finishes), (ushort*)l + Fields);
                return MonthsShown;
            case Common.MonthSetFirstDay:
                // Its week begins with Monday at 0.
                firstDay = ((int)l + 1) % Days;
                Repaint();
                return 0;
            case Common.MonthGetFirstDay:
                const int Said = 0x10000;
                return ((FirstDay + Days - 1) % Days) | (FirstDay == (int)Names.FirstDayOfWeek ? 0 : Said);
            case Common.MonthGetMostDays:
                return mostDays;
            case Common.MonthGetSelRange:
                Write(from, (ushort*)l);
                Write(to.Date.AddDays(1).AddMilliseconds(-1), (ushort*)l + Fields);
                return 1;
            case Common.MonthGetRange:
                Write(least, (ushort*)l);
                Write(most, (ushort*)l + Fields);
                return ends;
            case Common.MonthGetColor:
                return (nint)(w >= 0 && w < colors.Length ? colors[w] : uint.MaxValue);
            case Common.MonthSetColor:
                if (w < 0 || w >= colors.Length)
                {
                    return -1;
                }
                const int Text = 1, MonthBack = 4, Trailing = 5;
                (ink, ground, faint) = (w == Text ? (uint)l : ink, w == MonthBack ? (uint)l : ground, w == Trailing ? (uint)l : faint);
                (uint colorBefore, colors[w]) = (colors[w], (uint)l);
                Repaint();
                return (nint)colorBefore;
            case Common.MonthSetMostDays:
                mostDays = Math.Max(1, (int)w);
                return 1;
            case Common.MonthSetRange:
                const int HasLeast = 1, HasMost = 2;
                ends = (int)w & (HasLeast | HasMost);
                (least, most) = ((w & HasLeast) != 0 ? Read((ushort*)l).Date : Earliest, (w & HasMost) != 0 ? Read((ushort*)l + Fields).Date : Latest);
                Show(shown);
                return 1;
            case Common.MonthSetDays:
                return SetBold((int)w, (uint*)l);
            case Common.MonthSetStep:
                (int before, step) = (step, (int)w);
                return before;
            case Common.MonthGetStep:
                return StepBy;
            case Common.MonthGetCount:
                return MonthsShown;
            case Common.MonthGetBorder:
                return Side;
            case Common.MonthGetGridInfo:
                return Tell((Grid*)l);
            default:
                return Used(message, w, l);
        }
    }

    /// <summary>The program chooses days, which are brought in sight.</summary>
    private void Put(DateTime first, DateTime last)
    {
        (from, to, anchor, at) = (first, last, first.Date, last.Date);
        BringInSight(first);
        Repaint();
    }

    private string TodayText => BoxWords.Of(BoxWords.TodayIs).Replace("{date}", today.ToString(Names.ShortDatePattern, Culture), StringComparison.Ordinal);

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Contexts.ColorOf(ground));
        (int across, int down, int left, int top) = Origin;
        if (view > 0)
        {
            DrawCells(context, left, top);
        }
        else
        {
            AskBold();
        }
        for (int i = 0; view == 0 && i < MonthsShown; i++)
        {
            DrawMonth(context, i, left + (i % across * Step), top + (i / across * StepDown), (i == 0, i == across - 1));
        }
        DrawToday(context, left, top, Contexts.ColorOf(ink));
        if (Client.Width > 2 && !IsBare)
        {
            Size whole = Whole(across, down);
            context.Draw(canvas => Shapes.Box(canvas, new SKRect(left + 1, top + 1, left + whole.Width - 1, top + whole.Height - 1), 0, Around));
        }
    }

    private void DrawMonth(DeviceContext context, int months, int left, int top, (bool Back, bool On) arrows)
    {
        const uint InMiddle = TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.Center;
        DateTime month = shown.AddMonths(months);
        SKColor text = Contexts.ColorOf(ink);
        SKColor pale = faint == 0xFF000000 ? new SKColor(Faint) : Contexts.ColorOf(faint);
        int column = Column;
        CultureInfo named = CultureDates.For(month, Culture);
        DrawTitle(context, left, top, month.ToString(named.DateTimeFormat.YearMonthPattern, named), text, arrows);
        int start = left + Side + (NumbersWeeks ? WeekRoom : 0), beside = NumbersWeeks ? 1 : 0;
        context.Draw(canvas =>
        {
            Shapes.Box(canvas, new SKRect(start + 3 + (2 * beside), top + WeeksTop - 1, start + (Days * column) - 3 + (3 * beside), top + WeeksTop), Line);
            if (NumbersWeeks)
            {
                Shapes.Box(canvas, SKRect.Create(start, top + WeeksTop + 3, 1, (Weeks * Week) - 6), 0xFF000000);
            }
        });
        for (int day = 0; day < Days; day++)
        {
            int x = start + beside + (day * column);
            Write(context, Names.AbbreviatedDayNames[(FirstDay + day) % Days], new Rect(x, top + NamesTop, x + column, top + NamesTop + Face.Height), InMiddle, text);
        }
        DateTime first = FirstIn(months);
        // The week before the month's first, shown where it begins with one, goes without its number.
        for (int week = first.AddDays(Days) > month ? 0 : 1; NumbersWeeks && week < Weeks; week++)
        {
            int number = named.DateTimeFormat.Calendar.GetWeekOfYear(first.AddDays(week * Days), Names.CalendarWeekRule, (DayOfWeek)FirstDay);
            int y = top + WeeksTop + (week * Week);
            Write(context, number.ToString(CultureInfo.CurrentCulture), new Rect(left, y, start - 5, y + Week), TextFormat.SingleLine | TextFormat.Right | TextFormat.NoPrefix, text);
        }
        for (int i = 0; i < Weeks * Days; i++)
        {
            DateTime day = first.AddDays(i);
            bool own = day.Month == month.Month && day.Year == month.Year;
            // Days of the months beside them only the first month has before it, and the last after it.
            if (!IsWithin(day) || (!own && (day < month ? months > 0 : months < MonthsShown - 1)))
            {
                continue;
            }
            int x = start + (i % Days * column);
            int y = top + WeeksTop + (i / Days * Week);
            Rect cell = new(x + Aside, y, x + column + Aside, y + Week);
            bool chosen = own && day.Date >= from.Date && day.Date <= to.Date;
            bool now = own && day.Date == today.Date && !Window.Has(NoRing);
            if (chosen)
            {
                DrawChosen(context, cell, day.Date == at.Date);
            }
            if (now)
            {
                context.Draw(canvas => Shapes.Rounded(canvas, cell, Corner, 0, Accent, Accent));
            }
            WriteDay(context, day, new Rect(x, y, x + column - DayRoom - 1 + Aside, y + Week), TextFormat.SingleLine | TextFormat.Right | TextFormat.NoPrefix, now && !chosen ? new SKColor(Accent) : own ? text : pale);
        }
    }

    /// <summary>A cell's place where months or years are shown: four beside each other in the room the days have with their names.</summary>
    private Rect PlaceOf(int cell)
    {
        int inside = Side + 1;
        (int wide, int high) = (Days * Column / CellsAcross, (Weeks + 1) * Week / CellsDown);
        (int left, int top) = (Origin.Left + inside + (cell % CellsAcross * wide), Origin.Top + NamesTop + (cell / CellsAcross * high));
        return new Rect(left, top, left + wide, top + high);
    }

    /// <summary>A year's months, or ten years or a hundred with what lies before and after them pale.</summary>
    private void DrawCells(DeviceContext context, int left, int top)
    {
        const uint Plain = TextFormat.SingleLine | TextFormat.NoPrefix;
        const int Last = 11, Tens = 10;
        SKColor text = Contexts.ColorOf(ink), pale = faint == 0xFF000000 ? new SKColor(Faint) : Contexts.ColorOf(faint);
        DrawTitle(context, left, top, view == Year ? CultureDates.Year(shown.Year, Culture) : $"{CultureDates.Year(CellOf(1).First / MonthsAYear, Culture)}-{CultureDates.Year(CellOf(Tens).Last / MonthsAYear, Culture)}", text, (true, true));
        for (int cell = 0; cell <= Last; cell++)
        {
            if (!IsWithin(cell))
            {
                continue;
            }
            (int begins, int ends) = CellOf(cell);
            int year = begins / MonthsAYear;
            Rect place = PlaceOf(cell);
            if (NumberOf(at) >= begins && NumberOf(at) <= ends)
            {
                DrawChosen(context, place, isAt: true);
            }
            SKColor color = view != Year && cell is 0 or Last ? pale : text;
            if (view < Century)
            {
                Write(context, view == Year ? Names.AbbreviatedMonthNames[cell] : CultureDates.Year(year, Culture), place, Plain | TextFormat.Center | TextFormat.VerticalCenter, color);
                continue;
            }
            // The last of the ten stands under the first, both from where the first begins in the middle.
            string first = $"{CultureDates.Year(year, Culture)}-";
            int x = place.Left + ((place.Width - Face.Width(first, kerned: true)) / 2), y = place.Top + ((place.Height - (2 * Week)) / 2);
            Write(context, first, new Rect(x, y, place.Right, y + Week), Plain, color);
            Write(context, CultureDates.Year(ends / MonthsAYear, Culture), new Rect(x, y + Week, place.Right, y + (2 * Week)), Plain, color);
        }
    }

    private bool HasKeys => Desk.Focus == Window.Handle || Desk.Mine.Input.Dropped?.KeysTo == Window;

    /// <summary>What is chosen is grey, and blue while the calendar has the keys, with a dotted line in what they are at.</summary>
    private void DrawChosen(DeviceContext context, Rect place, bool isAt) => context.Draw(canvas =>
    {
        bool isLit = HasKeys;
        (uint fill, uint edge) = isLit ? (LitFill, LitEdge) : (ChosenFill, ChosenEdge);
        Shapes.Rounded(canvas, place, isLit ? Corner : 0, fill, edge, edge);
        if (isLit && isAt)
        {
            Shapes.Dotted(canvas, new SKRect(place.Left + 1, place.Top + 1, place.Right - 1, place.Bottom - 1));
        }
    });

    /// <summary>What is shown, in words, between the two arrows; of several months the first and the last beside it have one each.</summary>
    private void DrawTitle(DeviceContext context, int left, int top, string title, SKColor color, (bool Back, bool On) arrows)
    {
        int width = Least.Width, middle = top + TitleAbove + (Face.Height / 2);
        Write(context, title, new Rect(left, top + TitleAbove, left + width + (2 * Aside), top + TitleAbove + Face.Height), TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.Center, color);
        context.Draw(canvas =>
        {
            if (arrows.Back)
            {
                Triangle(canvas, left + Side + 6, middle, back: true);
            }
            if (arrows.On)
            {
                Triangle(canvas, left + width - Side - 9, middle, back: false);
            }
        });
    }

    /// <summary>Where the line that tells today begins and ends in a month's room, its box with it: a little right of the middle, and at the side under several.</summary>
    private (int From, int To) TodayAt
    {
        get
        {
            const int Gap = 4, RightOfMiddle = 7, FromSide = 5;
            int wide = Face.Width(TodayText, kerned: true) + Column + Gap, from = Origin.Across > 1 ? Margin + FromSide : ((Least.Width - wide) / 2) + RightOfMiddle + Aside;
            return (from, from + wide);
        }
    }

    /// <summary>The line that tells today.</summary>
    private void DrawToday(DeviceContext context, int left, int top, SKColor color)
    {
        const int Gap = 4, BoxRoom = 2, BoxHeight = 13;
        if (Window.Has(NoToday))
        {
            return;
        }
        (int y, int column, int width, int at) = (top + ((Origin.Down - 1) * StepDown) + WeeksTop + (Weeks * Week), Column, Least.Width, left + TodayAt.From);
        context.Draw(canvas => Shapes.Rounded(canvas, SKRect.Create(at, y + BoxRoom, column - BoxRoom, BoxHeight), Corner, 0, Accent, Accent));
        Write(context, TodayText, new Rect(at + column + Gap - BoxRoom + 1, y + 1, left + width, y + Week + 1), TextFormat.SingleLine | TextFormat.NoPrefix, color);
    }

    private DateTime FirstOf(DateTime month) => month.AddDays(-(((int)month.DayOfWeek - FirstDay + Days) % Days));

    private static void Triangle(SKCanvas canvas, float x, float y, bool back)
    {
        const float Deep = 4, Half = 3.5f;
        y -= 0.5f;
        using SKPaint paint = new() { IsAntialias = false, Color = new SKColor(0xFF333333) };
        using SKPathBuilder shape = new();
        shape.AddPoly(back ? [new(x + Deep, y - Half), new(x + Deep, y + Half), new(x, y)] : [new(x, y - Half), new(x, y + Half), new(x + Deep, y)], close: true);
        using SKPath path = shape.Detach();
        canvas.DrawPath(path, paint);
    }
}
