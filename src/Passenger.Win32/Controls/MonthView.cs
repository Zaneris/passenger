using System.Globalization;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A month's calendar: its title, its days' names, six weeks, the days chosen and today.</summary>
internal sealed unsafe class MonthView(Window window) : SystemControl(window)
{
    /// <summary>Its styles (MCS_): several days chosen, week numbers, no ring round today, no line telling today.</summary>
    private const uint WeekNumbers = 0x4, NoRing = 0x8, NoToday = 0x10;

    private const int Weeks = 6, Days = 7, Side = 4, NameRoom = 6, TitleAbove = 12, TitleBelow = 7, NamesBelow = 1, Foot = 5, DayRoom = 8, PerCalendar = 6, WeekRoom = 19, WeekEnds = 3;

    /// <summary>How round the box about today is.</summary>
    private const float Corner = 1.5f;

    private const uint Line = 0xFFE5E5E5, Accent = 0xFF0067C0, ChosenEdge = 0xFF979797, ChosenFill = 0xFFD9D9D9, Around = 0xFF979797, Faint = 0xFF7C7C7C;

    private DateTime from = DateTime.Today;
    private DateTime to = DateTime.Today;
    private DateTime today = DateTime.Today;
    private uint ground = 0xFFFFFF;
    private uint ink;
    private uint faint = 0xFF000000;
    private int? firstDay;

    /// <summary>The theme's own font, whatever font it is given.</summary>
    protected override Face Face { get; } = Face.Of("Segoe UI", -12, 400, italic: false);

    private static DateTimeFormatInfo Names => CultureInfo.CurrentCulture.DateTimeFormat;

    private int FirstDay => firstDay ?? (int)Names.FirstDayOfWeek;

    private bool NumbersWeeks => Window.Has(WeekNumbers);

    /// <summary>A day's column: the widest of their names and its room.</summary>
    private int Column => Names.AbbreviatedDayNames.Max(name => Face.Width(name, kerned: true)) + NameRoom;

    private int Week => Face.Height;

    private int NamesTop => TitleAbove + Face.Height + TitleBelow;

    private int WeeksTop => NamesTop + Face.Height + NamesBelow;

    /// <summary>The size one month needs, its line round it.</summary>
    private Size Least => new((Column * Days) + (2 * Side) + (NumbersWeeks ? WeekRoom + WeekEnds : 0), WeeksTop + (Weeks * Week) + (Window.Has(NoToday) ? 0 : Week) + Foot);

    /// <summary>The first day shown: the week the month begins in, or one more where it begins one.</summary>
    private DateTime First
    {
        get
        {
            DateTime first = new(from.Year, from.Month, 1);
            int before = ((int)first.DayOfWeek - FirstDay + Days) % Days;
            return first.AddDays(before == 0 ? -Days : -before);
        }
    }

    /// <summary>SYSTEMTIME: the year, month, weekday and day first.</summary>
    internal static DateTime Read(ushort* time) => new(Math.Max((ushort)1, time[0]), Math.Clamp(time[1], (ushort)1, (ushort)12), Math.Clamp(time[3], (ushort)1, (ushort)31), time[4], time[5], time[6], DateTimeKind.Unspecified);

    internal static void Write(DateTime time, ushort* into)
    {
        const int Fields = 8;
        new Span<ushort>(into, Fields).Clear();
        (into[0], into[1], into[2], into[3], into[4], into[5], into[6]) = ((ushort)time.Year, (ushort)time.Month, (ushort)time.DayOfWeek, (ushort)time.Day, (ushort)time.Hour, (ushort)time.Minute, (ushort)time.Second);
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
                from = to = Read((ushort*)l);
                Repaint();
                return 1;
            case Common.MonthSetSelRange:
                (from, to) = (Read((ushort*)l), Read((ushort*)l + Fields));
                Repaint();
                return 1;
            case Common.MonthGetSel:
                Write(from, (ushort*)l);
                return 1;
            case Common.MonthGetRangeShown:
                Write(First, (ushort*)l);
                Write(First.AddDays((Weeks * Days) - 1), (ushort*)l + Fields);
                return 3;
            case Common.MonthSetFirstDay:
                // Its week begins with Monday at 0.
                firstDay = ((int)l + 1) % Days;
                Repaint();
                return 0;
            case Common.MonthSetColor:
                const int Text = 1, MonthBack = 4, Trailing = 5;
                (ink, ground, faint) = (w == Text ? (uint)l : ink, w == MonthBack ? (uint)l : ground, w == Trailing ? (uint)l : faint);
                Repaint();
                return 0;
            case Common.MonthSetMostDays or Common.MonthSetDays or Common.MonthSetRange or Common.MonthSetStep:
                return 1;
            case Common.MonthGetGridInfo:
                return 0;
            default:
                return null;
        }
    }

    private string TodayText => $"Today: {today.ToString(Names.ShortDatePattern, CultureInfo.CurrentCulture)}";

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Contexts.ColorOf(ground));
        (int across, int down) = (Math.Max(1, (Client.Width + PerCalendar) / (Least.Width + PerCalendar)), Math.Max(1, Client.Height / Least.Height));
        int left = (Client.Width - (across * Least.Width)) / 2 / 2;
        for (int i = 0; i < across * down && i < 12; i++)
        {
            DrawMonth(context, i, left + (i % across * Least.Width), i / across * Least.Height);
        }
        if (Client.Width > 2)
        {
            context.Draw(canvas => Shapes.Box(canvas, new SKRect(1, 1, Client.Width - 1, Client.Height - 1), 0, Around));
        }
    }

    private void DrawMonth(DeviceContext context, int months, int left, int top)
    {
        const uint InMiddle = TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.Center;
        // Today's line stands a little right of the middle, its box with it.
        const int Gap = 4, Aside = 8, BoxRoom = 2, BoxHeight = 13;
        DateTime month = new DateTime(from.Year, from.Month, 1).AddMonths(months);
        SKColor text = Contexts.ColorOf(ink);
        SKColor pale = faint == 0xFF000000 ? new SKColor(Faint) : Contexts.ColorOf(faint);
        int column = Column;
        int width = Least.Width;
        Write(context, month.ToString(Names.YearMonthPattern, CultureInfo.CurrentCulture), new Rect(left, top + TitleAbove, left + width + 2, top + TitleAbove + Face.Height), InMiddle, text);
        int start = left + Side + (NumbersWeeks ? WeekRoom : 0);
        int middle = top + TitleAbove + (Face.Height / 2);
        context.Draw(canvas =>
        {
            Triangle(canvas, left + 10, middle, back: true);
            Triangle(canvas, left + width - 13, middle, back: false);
            Shapes.Box(canvas, new SKRect(start + 3, top + WeeksTop - 1, start + (Days * column) - 3, top + WeeksTop), Line);
            if (NumbersWeeks)
            {
                Shapes.Box(canvas, SKRect.Create(start, top + WeeksTop + 3, 1, (Weeks * Week) - 6), 0xFF000000);
            }
        });
        for (int day = 0; day < Days; day++)
        {
            int x = start + (day * column);
            Write(context, Names.AbbreviatedDayNames[(FirstDay + day) % Days], new Rect(x, top + NamesTop, x + column, top + NamesTop + Face.Height), InMiddle, text);
        }
        DateTime first = months == 0 ? First : FirstOf(month);
        for (int week = 0; NumbersWeeks && week < Weeks; week++)
        {
            int number = CultureInfo.CurrentCulture.Calendar.GetWeekOfYear(first.AddDays(week * Days), Names.CalendarWeekRule, (DayOfWeek)FirstDay);
            int y = top + WeeksTop + (week * Week);
            Write(context, number.ToString(CultureInfo.CurrentCulture), new Rect(left, y, start - 5, y + Week), TextFormat.SingleLine | TextFormat.Right | TextFormat.NoPrefix, text);
        }
        for (int i = 0; i < Weeks * Days; i++)
        {
            DateTime day = first.AddDays(i);
            bool own = day.Month == month.Month && day.Year == month.Year;
            int x = start + (i % Days * column);
            int y = top + WeeksTop + (i / Days * Week);
            Rect cell = new(x + 1, y, x + column + 1, y + Week);
            bool chosen = own && day.Date >= from.Date && day.Date <= to.Date;
            bool now = own && day.Date == today.Date && !Window.Has(NoRing);
            if (chosen || now)
            {
                context.Draw(canvas => Shapes.Rounded(canvas, cell, now ? Corner : 0, chosen ? ChosenFill : 0, now ? Accent : ChosenEdge, now ? Accent : ChosenEdge));
            }
            Write(context, day.Day.ToString(CultureInfo.CurrentCulture), new Rect(x, y, x + column - DayRoom, y + Week), TextFormat.SingleLine | TextFormat.Right | TextFormat.NoPrefix, now ? new SKColor(Accent) : own ? text : pale);
        }
        if (!Window.Has(NoToday) && months == 0)
        {
            int y = top + WeeksTop + (Weeks * Week);
            int words = Face.Width(TodayText, kerned: true);
            int at = left + ((width - words - column - Gap) / 2) + Aside;
            context.Draw(canvas => Shapes.Rounded(canvas, SKRect.Create(at, y + BoxRoom, column - BoxRoom, BoxHeight), Corner, 0, Accent, Accent));
            Write(context, TodayText, new Rect(at + column + Gap - BoxRoom + 1, y + 1, left + width, y + Week + 1), TextFormat.SingleLine | TextFormat.NoPrefix, text);
        }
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
