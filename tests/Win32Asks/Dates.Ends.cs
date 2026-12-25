using System.Globalization;

namespace Win32Asks;

/// <summary>Where the days that can be chosen end, as with no date in the future: a calendar's arrows, wheel and keys used on past there, a day pressed that
/// can't be chosen, the wider views, several months and several days, the calendar under a date box, and the last month there is.</summary>
internal static partial class Dates
{
    private const uint ViewAt = 0x1016, ShownRange = 0x1007;

    private static readonly DateTime Today = new(2024, 1, 31), Least = new(2023, 12, 20), Most = new(2024, 2, 10);

    private static void Ends()
    {
        using Form form = new() { Text = "Ends", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(560, 420), TopMost = true };
        form.Show();
        form.Activate();
        Within(form, "ends", 1, 1, Today, Least, Most);
        Within(form, "month's ends", 1, 1, Today, new DateTime(2024, 1, 1), Today);
        Within(form, "ends of several", 7, 1, Today, Least, new DateTime(2024, 2, 3));
        Within(form, "ends of two months", 1, 2, Today, Least, Most);
        Wider(form);
        Last(form);
        Boxed(form);
        Moves(form);
        Arrows(form);
        Off(form);
        Beyond(form);
    }

    private static MonthCalendar Shown(Form form, string name, int days, int months, DateTime day, DateTime? least = null, DateTime? most = null)
    {
        foreach (Control old in form.Controls.Cast<Control>().ToArray())
        {
            old.Dispose();
        }
        MonthCalendar shown = new() { Name = name, Location = new Point(10, 10), MaxSelectionCount = days, CalendarDimensions = new Size(months, 1), TodayDate = Today };
        (shown.MinDate, shown.MaxDate) = (least ?? shown.MinDate, most ?? shown.MaxDate);
        shown.SetDate(day);
        shown.DateChanged += (_, told) => Log.Add($"changed:{Whole(told.Start)}..{Whole(told.End)}");
        shown.DateSelected += (_, told) => Log.Add($"selected:{Whole(told.Start)}..{Whole(told.End)}");
        form.Controls.Add(shown);
        On(shown, () => $"{Whole(shown.SelectionStart)}..{Whole(shown.SelectionEnd)} shows {Shows(shown.Handle)}");
        return shown;
    }

    private static string Whole(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The days it shows, those of the months beside them too, and its view.</summary>
    private static unsafe string Shows(nint calendar)
    {
        const int Parts = 8;
        ushort* days = stackalloc ushort[2 * Parts];
        Native.SendMessageW(calendar, ShownRange, 1, (nint)days);
        return $"{days[0]:0000}-{days[1]:00}-{days[3]:00}..{days[Parts]:0000}-{days[Parts + 1]:00}-{days[Parts + 3]:00} view {Native.SendMessageW(calendar, ViewAt, 0, 0)}";
    }

    private static void Thrice(string asked, Action does)
    {
        for (int i = 1; i <= 3; i++)
        {
            Step($"{asked}, {i}", does);
        }
    }

    private static void Within(Form form, string name, int days, int months, DateTime day, DateTime least, DateTime most)
    {
        MonthCalendar shown = Shown(form, name, days, months, day, least, most);
        Step("as it begins", () => { });
        Thrice("the arrow on", () => Press(shown, shown.Width - 16, 16));
        Thrice("the arrow back", () => Press(shown, 16, 16));
        Step("the arrow back, 4", () => Press(shown, 16, 16));
        shown.SetDate(day);
        Typing.MoveOver(shown.Handle, 100, 80);
        Thrice("the wheel down", () => Typing.Turn(-120));
        Thrice("the wheel up", () => Typing.Turn(120));
        shown.SetDate(day);
        Thrice("PageDown", () => Typing.Key(PageDown));
        Step("Right there", Right);
        Step("End there", End);
        Step("Control+End there", () => Typing.Key(End, Control));
        Thrice("PageUp", () => Typing.Key(PageUp));
        Step("Left there", Left);
        Step("Home there", Home);
        shown.SetDate(most);
        Step("a day after the last pressed", () => Beside(shown, most, 1));
        Step("one a week after pressed", () => Beside(shown, most, 7));
        Step("whether they are drawn", () => Log.Add($"{Drawn(shown, most, 0)} {Drawn(shown, most, 1)} {Drawn(shown, most, 7)}"));
        shown.SetDate(least);
        Step("a day before the first pressed", () => Beside(shown, least, -1));
        Step("whether that is drawn", () => Log.Add($"{Drawn(shown, least, 0)} {Drawn(shown, least, -1)}"));
    }

    /// <summary>Out to a year and further where the days end, and what is pressed there.</summary>
    private static void Wider(Form form)
    {
        MonthCalendar shown = Shown(form, "ends out", 1, 1, Today, Least, Most);
        for (int view = 1; view <= 3; view++)
        {
            Step($"out to view {view}", () => Press(shown, shown.Width / 2, 16));
            Thrice($"the arrow on in view {view}", () => Press(shown, shown.Width - 16, 16));
            Thrice($"the arrow back in view {view}", () => Press(shown, 16, 16));
            Step($"whether its first and last cells are drawn, view {view}", () => Log.Add($"{Ink(shown, 30, 60)} {Ink(shown, shown.Width - 30, shown.Height - 45)}"));
        }
        Step("its last cell pressed", () => Press(shown, shown.Width - 30, shown.Height - 45));
        Step("and in the view it is in then", () => Press(shown, shown.Width - 30, shown.Height - 45));
        Step("and there", () => Press(shown, shown.Width - 30, shown.Height - 45));
        Step("Control+Up", () => Typing.Key(Up, Control));
        Step("Right in the year", Right, Right);
        Step("PageDown in the year", PageDown);
        Step("PageUp in the year", PageUp, PageUp);
    }

    /// <summary>The first month there is and the last, with nothing said of which days can be chosen.</summary>
    private static void Last(Form form)
    {
        MonthCalendar shown = Shown(form, "last month", 1, 1, new DateTime(9998, 12, 15));
        Step("as it begins", () => { });
        Thrice("the arrow on", () => Press(shown, shown.Width - 16, 16));
        Thrice("PageDown", () => Typing.Key(PageDown));
        Step("Right", Right);
        Step("Down", Down);
        Step("Control+End", () => Typing.Key(End, Control));
        Typing.MoveOver(shown.Handle, 100, 80);
        Thrice("the wheel down", () => Typing.Turn(-120));
        for (int view = 1; view <= 3; view++)
        {
            Step($"out to view {view}", () => Press(shown, shown.Width / 2, 16));
            Step($"the arrow on in view {view}", () => Press(shown, shown.Width - 16, 16));
            Step($"its last cell in view {view} drawn", () => Log.Add(Ink(shown, shown.Width - 30, shown.Height - 45)));
        }
        shown = Shown(form, "first month", 1, 1, new DateTime(1753, 1, 15));
        Step("as it begins", () => { });
        Thrice("the arrow back", () => Press(shown, 16, 16));
        Thrice("PageUp", () => Typing.Key(PageUp));
        Step("Left", Left);
        Step("Up", Up);
        Step("out to a year", () => Press(shown, shown.Width / 2, 16));
        Step("the arrow back there", () => Press(shown, 16, 16));
        Step("out to ten", () => Press(shown, shown.Width / 2, 16));
        Step("the arrow back there", () => Press(shown, 16, 16));
        shown = Shown(form, "last of several", 7, 2, new DateTime(9998, 12, 15));
        Step("as it begins", () => { });
        Thrice("the arrow on", () => Press(shown, shown.Width - 16, 16));
    }

    /// <summary>What a key or an arrow chooses from where, with days that end near and with none that do.</summary>
    private static void Moves(Form form)
    {
        MonthCalendar shown = Shown(form, "near ends", 1, 1, Today, Least, Most);
        foreach ((DateTime from, ushort key) in new[] { (Most, PageUp), (new DateTime(2024, 2, 5), PageUp), (new DateTime(2024, 1, 5), PageUp), (new DateTime(2024, 1, 25), PageUp), (Least, PageDown), (new DateTime(2024, 1, 5), PageDown), (new DateTime(2023, 12, 25), Home), (new DateTime(2024, 2, 5), End) })
        {
            shown.SetDate(from);
            Step($"key {key:X} from {Whole(from)}", key);
        }
        shown.SetDate(Most);
        Step("Right and PageUp from the last", Right, PageUp);
        shown.SetDate(new DateTime(2024, 2, 1));
        Step("Control+Up from the first of the last month", () => Typing.Key(Up, Control));
        Step("Left in the year", Left);
        Step("Right in the year", Right);
        Step("Right again", Right);
        Step("PageDown there", PageDown);
        Step("PageUp there", PageUp);
        Step("Left from there", Left);
        shown = Shown(form, "two without end", 1, 2, Today);
        Step("as it begins", () => { });
        Thrice("the arrow on", () => Press(shown, shown.Width - 16, 16));
        Thrice("the arrow back", () => Press(shown, 16, 16));
        Typing.MoveOver(shown.Handle, 100, 80);
        Thrice("the wheel down", () => Typing.Turn(-120));
        Thrice("PageDown", () => Typing.Key(PageDown));
        shown = Shown(form, "seven without end", 7, 1, Today);
        Thrice("the arrow on", () => Press(shown, shown.Width - 16, 16));
        shown.SelectionRange = new SelectionRange(new DateTime(2024, 1, 3), new DateTime(2024, 1, 5));
        Step("the arrow on from three days", () => Press(shown, shown.Width - 16, 16));
        Step("the arrow back", () => Press(shown, 16, 16));
    }

    /// <summary>A date box whose check box is off, as a form has it for no date yet: its calendar opened and what is done there, and its parts pressed and typed in.</summary>
    private static void Off(Form form)
    {
        Shown(form, "none", 1, 1, Today).Dispose();
        DateTimePicker box = new() { Name = "off", Bounds = new Rectangle(10, 10, 170, 23), Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", ShowCheckBox = true, Value = Today };
        box.ValueChanged += (_, _) => Log.Add($"value:{Whole(box.Value)} {IsOn()}");
        box.DropDown += (_, _) => Log.Add($"opens {IsOn()}");
        box.CloseUp += (_, _) => Log.Add($"closes {IsOn()}");
        form.Controls.Add(box);
        On(box, () => $"{Whole(box.Value)} {IsOn()} {(Native.SendMessageW(box.Handle, 0x1008, 0, 0) != 0 ? "open" : "closed")}");
        Again("opened by F4", F4);
        Step("a day pressed", () => At(box, size => new Point(size.Width / 2, size.Height / 2)));
        box.Checked = false;
        Step("opened by its arrow", () => Press(box, box.Width - 10, 11));
        Step("a day pressed there", () => At(box, size => new Point(size.Width / 2, size.Height / 2)));
        Again("opened to be left", F4);
        Step("Escape", Escape);
        Again("opened for the same day", F4);
        Step("Enter", Enter);
        Again("opened for a key", F4);
        Step("Left", Left);
        Step("Escape after that", Escape);
        box.Checked = false;
        Step("a press on its month", () => Press(box, 60, 11));
        Step("a digit typed then", () => Typing.Type("5"));
        Step("Up then", Up);
        box.Checked = false;
        Step("Space", Space);
        Step("Right and a digit", () => { Typing.Key(Right); Typing.Type("3"); Typing.Key(Right); });
        box.Checked = false;
        Step("Right and a digit while it is off", () => { Typing.Key(Right); Typing.Type("3"); Typing.Key(Right); });
        Step("a press beside its check box", () => Press(box, 10, 11));
        foreach (string year in new[] { "0", "7", "29", "30", "49", "50", "99", "100", "123", "1752", "1753", "9999" })
        {
            (box.Checked, box.Value) = (true, Today);
            Step($"a year of {year}", () => { Press(box, 30, 11); Typing.Type(year); Typing.Key(Right); });
        }
        box.Dispose();

        string IsOn() => box.Checked ? "on" : "off";

        void Again(string asked, ushort key)
        {
            box.Value = Today;
            box.Checked = false;
            Step(asked, key);
        }
    }

    /// <summary>Whether the line that tells today is drawn, and does anything, where today can't be chosen.</summary>
    private static void Beyond(Form form)
    {
        MonthCalendar shown = Shown(form, "before today", 1, 1, new DateTime(2024, 1, 5), Least, new DateTime(2024, 1, 20));
        Step("whether its line is drawn", () => Log.Add($"{Ink(shown, 75, shown.Height - 12)} {Ink(shown, shown.Width / 2, shown.Height - 12)}"));
        Step("a press on it", () => Press(shown, 75, shown.Height - 12));
        Step("whether its arrows are drawn", () => Log.Add($"{Ink(shown, 13, 18)} {Ink(shown, shown.Width - 13, 18)}"));
    }

    /// <summary>How far its arrows and its title reach, by what is under each place along its title.</summary>
    private static unsafe void Arrows(Form form)
    {
        const uint HitTest = 0x100E;
        MonthCalendar shown = Shown(form, "reach", 1, 1, Today);
        Program.Tell("reach: alone", Along(shown.Handle, shown.Width));
        shown = Shown(form, "reach", 1, 2, Today);
        Program.Tell("reach: of two", Along(shown.Handle, shown.Width));
        shown = Shown(form, "reach", 1, 1, Today, Least, Today);
        Program.Tell("reach: at the last month", Along(shown.Handle, shown.Width));
        Boxed(form, "a box without end", null, null, box =>
        {
            Step("opened", F4);
            nint calendar = Native.SendMessageW(box.Handle, 0x1008, 0, 0);
            Native.RECT at;
            Native.GetWindowRect(calendar, &at);
            Program.Tell("reach: under a box", Along(calendar, at.Right - at.Left));
            Step("Control+Up", () => Typing.Key(Up, Control));
            Step("Right in the year", Right);
            Step("Down in the year", Down);
            Step("PageDown in the year", PageDown);
            Step("Enter", Enter);
            Step("Enter again", Enter);
            Step("opened again", F4);
            Step("PageUp", PageUp);
            Step("Control+Up again", () => Typing.Key(Up, Control));
            Step("Left there", Left);
            Step("Control+Down there", () => Typing.Key(Down, Control));
            Step("Enter there", Enter);
        });

        static string Along(nint calendar, int width)
        {
            List<string> found = [];
            uint last = uint.MaxValue;
            uint* asked = stackalloc uint[16];
            for (int x = 0; x < width; x++)
            {
                new Span<uint>(asked, 16).Clear();
                (asked[0], asked[1], asked[2]) = (60, (uint)x, 16);
                uint under = (uint)Native.SendMessageW(calendar, HitTest, 0, (nint)asked);
                if (under != last)
                {
                    found.Add($"{x}:{under:X}");
                }
                last = under;
            }
            return $"{width} wide {string.Join(' ', found)}";
        }
    }

    private static void Boxed(Form form) => Boxed(form, "ends of a box", Least, Most, box =>
    {
        Step("opened", F4);
        Thrice("the arrow on", () => At(box, size => new Point(size.Width - 16, 16)));
        Thrice("the arrow back", () => At(box, size => new Point(12, 16)));
        Thrice("PageDown", () => Typing.Key(PageDown));
        Thrice("PageUp", () => Typing.Key(PageUp));
        Step("out to a year", () => At(box, size => new Point(size.Width / 2, 16)));
        Thrice("the arrow on there", () => At(box, size => new Point(size.Width - 16, 16)));
        Step("Escape", Escape);
        Step("opened again", F4);
        Step("Enter at the last day", End, PageDown, PageDown, Enter);
    });

    private static void Boxed(Form form, string name, DateTime? least, DateTime? most, Action<DateTimePicker> does)
    {
        Shown(form, "none", 1, 1, Today).Dispose();
        DateTimePicker box = new() { Name = name, Bounds = new Rectangle(10, 10, 150, 23), Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd" };
        (box.MinDate, box.MaxDate, box.Value) = (least ?? box.MinDate, most ?? box.MaxDate, Today);
        box.ValueChanged += (_, _) => Log.Add($"value:{Whole(box.Value)}");
        box.CloseUp += (_, _) => Log.Add("closes");
        form.Controls.Add(box);
        On(box, () => $"{Whole(box.Value)} {(Calendar() is not 0 and nint open ? Shows(open) : "closed")}");
        does(box);
        box.Dispose();

        nint Calendar() => Native.SendMessageW(box.Handle, 0x1008, 0, 0);
    }

    private static unsafe void At(DateTimePicker box, Func<Size, Point> where)
    {
        Native.RECT at;
        if (Native.SendMessageW(box.Handle, 0x1008, 0, 0) is not (not 0 and nint calendar) || Native.GetWindowRect(calendar, &at) == 0)
        {
            Log.Add("no calendar");
            return;
        }
        Point to = where(new Size(at.Right - at.Left, at.Bottom - at.Top));
        Typing.MoveOver(calendar, to.X, to.Y);
        Typing.Button(LeftDown);
        Typing.Button(LeftUp);
    }

    /// <summary>The middle of a day so many after one that can be chosen, as its month is laid out: that one is asked for, as another may answer nothing.</summary>
    private static Point PlaceOf(MonthCalendar shown, DateTime day, int after)
    {
        const int Across = 31, Down = 15;
        Point there = Of(shown, day);
        int from = (int)day.DayOfWeek, weeks = (int)Math.Floor((from + after) / 7.0);
        return new Point(there.X + (((from + after) - (weeks * 7) - from) * Across), there.Y + (weeks * Down));
    }

    private static void Beside(MonthCalendar shown, DateTime day, int after)
    {
        Point at = PlaceOf(shown, day, after);
        Press(shown, at.X, at.Y);
    }

    private static string Drawn(MonthCalendar shown, DateTime day, int after)
    {
        Point at = PlaceOf(shown, day, after);
        return Ink(shown, at.X + 8, at.Y + 2);
    }

    /// <summary>Whether anything is drawn round a place: more than one color in it.</summary>
    private static string Ink(MonthCalendar shown, int x, int y)
    {
        const int Beside = 12, Above = 5;
        using Bitmap picture = new(shown.Width, shown.Height);
        using (Graphics g = Graphics.FromImage(picture))
        {
            nint context = g.GetHdc();
            Native.PrintWindow(shown.Handle, context, 2);
            g.ReleaseHdc(context);
        }
        HashSet<int> colors = [];
        for (int across = Math.Max(0, x - Beside); across < Math.Min(picture.Width, x + Beside); across++)
        {
            for (int down = Math.Max(0, y - Above); down < Math.Min(picture.Height, y + Above); down++)
            {
                colors.Add(picture.GetPixel(across, down).ToArgb());
            }
        }
        return colors.Count > 1 ? "drawn" : "empty";
    }
}
