using System.Globalization;

namespace Win32Asks;

/// <summary>What Windows Forms' date boxes and calendars come to and tell their program of as a person changes them, by the system's own keys and mouse
/// (SendInput): after each step the date, and the events in their order. The dates are written one way whatever the system's.</summary>
internal static partial class Dates
{
    private const ushort Tab = 0x09, Enter = 0x0D, Shift = 0x10, Control = 0x11, Alt = 0x12, Escape = 0x1B, Space = 0x20, PageUp = 0x21, PageDown = 0x22, End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, F4 = 0x73,
        Add = 0x6B, Subtract = 0x6D;
    private const uint LeftDown = 0x2, LeftUp = 0x4;

    private static readonly List<string> Log = [];

    private static string about = string.Empty;
    private static Func<string> stands = () => string.Empty;

    public static void Ask()
    {
        DateTime day = new(2024, 1, 31, 13, 45, 58);
        using Form form = new() { Text = "Dates", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(520, 420), TopMost = true };
        DateTimePicker date = new() { Name = "date", Bounds = new Rectangle(10, 10, 150, 23), Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", Value = day };
        DateTimePicker time = new() { Name = "time", Bounds = new Rectangle(170, 10, 150, 23), Format = DateTimePickerFormat.Custom, CustomFormat = "hh:mm:ss tt", ShowUpDown = true, Value = day };
        DateTimePicker words = new() { Name = "words", Bounds = new Rectangle(330, 10, 180, 23), Format = DateTimePickerFormat.Custom, CustomFormat = "ddd d MMM yy", ShowCheckBox = true, Value = day, MinDate = new DateTime(2024, 1, 10), MaxDate = new DateTime(2024, 3, 5) };
        MonthCalendar month = new() { Name = "month", Location = new Point(10, 50), MaxSelectionCount = 7, TodayDate = day, ShowToday = false, SelectionRange = new SelectionRange(day, day) };
        MonthCalendar single = new() { Name = "single", Location = new Point(260, 50), MaxSelectionCount = 1, TodayDate = day, ShowWeekNumbers = true };
        single.SetDate(day);
        form.Controls.AddRange([date, time, words, month, single]);
        foreach (Control each in form.Controls)
        {
            each.KeyDown += (_, key) => Log.Add($"down:{key.KeyData}");
            each.KeyPress += (_, key) => Log.Add($"press:{(int)key.KeyChar:X}");
            each.KeyUp += (_, key) => Log.Add($"up:{key.KeyCode}");
            each.Enter += (_, _) => Log.Add($"enter:{each.Name}");
            each.Leave += (_, _) => Log.Add($"leave:{each.Name}");
        }
        foreach (DateTimePicker each in new[] { date, time, words })
        {
            each.ValueChanged += (_, _) => Log.Add($"value:{Said(each.Value)}");
            each.DropDown += (_, _) => Log.Add("opens");
            each.CloseUp += (_, _) => Log.Add("closes");
        }
        foreach (MonthCalendar each in new[] { month, single })
        {
            each.DateChanged += (_, told) => Log.Add($"changed:{Day(told.Start)}-{Day(told.End)}");
            each.DateSelected += (_, told) => Log.Add($"selected:{Day(told.Start)}-{Day(told.End)}");
        }
        form.Show();
        form.Activate();
        Boxes(date, time, words);
        Drops(date, form);
        Month(month, day);
        Views(single);
        form.Hide();
        Ends();
    }

    private static string Said(DateTime time) => time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Day(DateTime time) => time.ToString("MM-dd", CultureInfo.InvariantCulture);

    private static void On(Control given, Func<string> say)
    {
        (about, stands) = (given.Name, say);
        given.Focus();
        Typing.Pump();
    }

    private static void Step(string asked, params ushort[] keys) => Step(asked, () => Array.ForEach(keys, key => Typing.Key(key)));

    private static void Step(string asked, Action does)
    {
        Typing.Pump();
        Log.Clear();
        does();
        Typing.Pump();
        Program.Tell($"{about}: {asked}", $"{stands()}: {string.Join(' ', Log)}");
    }

    private static void Press(Control on, int x, int y)
    {
        Typing.MoveOver(on.Handle, x, y);
        Typing.Button(LeftDown);
        Typing.Button(LeftUp);
    }

    private static void Boxes(DateTimePicker date, DateTimePicker time, DateTimePicker words)
    {
        On(date, () => Said(date.Value));
        Step("Up in the first part", Up);
        Step("Down twice", Down, Down);
        Step("Right and Up", Right, Up);
        Step("Up again", Up);
        Step("Right and Up in the last", Right, Up);
        Step("Right from the last, and Up", Right, Up);
        Step("Left and Down", Left, Down);
        Step("Home", Home);
        Step("End", End);
        Step("a year typed", () => { Typing.Key(Left); Typing.Key(Left); Typing.Type("2023"); });
        Step("a month typed", () => { Typing.Key(Right); Typing.Type("2"); });
        Step("a digit more", () => Typing.Type("9"));
        Step("the next part", Right);
        Step("a month of two digits", () => { Typing.Key(Left); Typing.Type("12"); });
        Step("a day there is none of", () => { Typing.Key(Right); Typing.Type("45"); });
        Step("left as it is typed", () => { Typing.Type("7"); Typing.Key(Tab); });
        Step("back", () => Typing.Key(Tab, Shift));
        Step("a press on its month", () => { Press(date, 45, 11); Typing.Key(Up); });
        Step("a press on its year", () => { Press(date, 15, 11); Typing.Key(Up); });
        Step("plus and minus", Add, Subtract);
        Step("the wheel", () => { Typing.MoveOver(date.Handle, 15, 11); Typing.Turn(120); });
        date.Value = new DateTime(2024, 1, 31, 13, 45, 58);
        Step("F4", F4);
        Step("Left in its calendar", Left);
        Step("Enter there", Enter);
        Step("Alt+Down", () => Typing.Key(Down, Alt));
        Step("Up in its calendar", Up);
        Step("Escape there", Escape);
        Step("a press on its arrow", () => Press(date, date.Width - 10, 11));
        Step("Tab while it is open", Tab);
        Step("Escape after that", Escape);
        On(time, () => Said(time.Value));
        Step("Up in the hour", Up);
        Step("Down in the minutes", Right, Down);
        Step("a minute typed", () => Typing.Type("5"));
        Step("Up in the seconds", Right, Up, Up, Up);
        Step("Up in the half of the day", Right, Up);
        Step("p typed", () => Typing.Type("p"));
        Step("an hour typed", () => { Typing.Key(Home); Array.ForEach([Left, Left, Left], key => Typing.Key(key)); Typing.Type("11"); Typing.Key(Right); });
        Step("its upper arrow", () => Press(time, time.Width - 9, 5));
        Step("its lower arrow", () => Press(time, time.Width - 9, time.Height - 6));
        On(words, () => $"{Said(words.Value)} {(words.Checked ? "yes" : "no")}");
        Step("Space", Space);
        Step("Up while it is off", Right, Up);
        Step("a press on its box", () => Press(words, 10, 11));
        Step("Right and Up", Right, Up);
        Step("past its least", Down, Down, Down);
        Step("a month on", Right, Up);
        Step("a month on again", Up);
        Step("a month typed", () => Typing.Type("f"));
    }

    /// <summary>A date box's calendar under the mouse: where it comes up, its days and arrows, and a press beside it, on a button that says whether it was
    /// pressed.</summary>
    private static void Drops(DateTimePicker date, Form form)
    {
        const uint CalendarOf = 0x1008;
        Button beside = new() { Name = "beside", Text = "Beside", Bounds = new Rectangle(330, 380, 80, 25) };
        beside.Click += (_, _) => Log.Add("beside pressed");
        beside.Enter += (_, _) => Log.Add("enter:beside");
        form.Controls.Add(beside);
        date.Value = new DateTime(2024, 1, 31, 13, 45, 58);
        On(date, () => Said(date.Value));
        Step("opened by the mouse", () => Press(date, date.Width - 10, 11));
        Step("where its calendar is", () => Log.Add(Place()));
        Step("the line round it", () => Log.Add(Line()));
        Step("the arrow on in it", () => Inside(size => new Point(size.Width - 16, 16)));
        Step("a press on its title", () => Inside(size => new Point(size.Width / 2, 16)));
        Step("Escape from there", Escape);
        Step("opened again", F4);
        Step("a press in its middle", () => Inside(size => new Point(size.Width / 2, size.Height / 2)));
        Step("opened once more", F4);
        Step("the wheel in it", () => { Inside(size => new Point(size.Width / 2, size.Height / 2), presses: false); Typing.Turn(-120); });
        Step("a press beside it", () => Press(beside, 10, 10));
        Step("another press there", () => Press(beside, 10, 10));
        On(date, () => Said(date.Value));
        Step("opened by F4", F4);
        Step("closed by F4", F4);
        Step("opened by the arrow", () => Press(date, date.Width - 10, 11));
        Step("closed by the arrow", () => Press(date, date.Width - 10, 11));
        Step("opened, and a letter typed", () => { Typing.Key(F4); Typing.Type("5"); });
        Step("closed", Escape);

        nint Calendar() => Native.SendMessageW(date.Handle, CalendarOf, 0, 0);

        unsafe string Place()
        {
            Native.RECT at;
            if (Calendar() is not (not 0 and nint calendar) || Native.GetWindowRect(calendar, &at) == 0)
            {
                return "none";
            }
            Point corner = date.PointToClient(new Point(at.Left, at.Top));
            return $"{corner.X},{corner.Y} {at.Right - at.Left}x{at.Bottom - at.Top}";
        }

        // The first pixels of the window it stands in, from the left and from above.
        unsafe string Line()
        {
            const uint Root = 2;
            const int Pixels = 5;
            Native.RECT at;
            nint frame = Native.GetAncestor(Calendar(), Root);
            if (frame == 0 || Native.GetWindowRect(frame, &at) == 0)
            {
                return "none";
            }
            using Bitmap picture = new(at.Right - at.Left, at.Bottom - at.Top);
            using (Graphics g = Graphics.FromImage(picture))
            {
                nint context = g.GetHdc();
                Native.PrintWindow(frame, context, 2);
                g.ReleaseHdc(context);
            }
            return $"{picture.Width}x{picture.Height} {string.Join(' ', Enumerable.Range(0, Pixels).Select(x => $"{picture.GetPixel(x, picture.Height / 2).ToArgb():X8}"))} down {string.Join(' ', Enumerable.Range(0, Pixels).Select(y => $"{picture.GetPixel(picture.Width / 2, y).ToArgb():X8}"))}";
        }

        unsafe void Inside(Func<Size, Point> where, bool presses = true)
        {
            Native.RECT at;
            if (Calendar() is not (not 0 and nint calendar) || Native.GetWindowRect(calendar, &at) == 0)
            {
                Log.Add("no calendar");
                return;
            }
            Point to = where(new Size(at.Right - at.Left, at.Bottom - at.Top));
            Typing.MoveOver(calendar, to.X, to.Y);
            if (presses)
            {
                Typing.Button(LeftDown);
                Typing.Button(LeftUp);
            }
        }
    }

    private static void Month(MonthCalendar month, DateTime day)
    {
        On(month, () => $"{Day(month.SelectionStart)}-{Day(month.SelectionEnd)} shows {Day(month.GetDisplayRange(true).Start)}");
        Step("Left", Left);
        Step("Right twice", Right, Right);
        Step("Up", Up);
        Step("Down twice", Down, Down);
        Step("PageUp", PageUp);
        Step("PageDown twice", PageDown, PageDown);
        Step("Home", Home);
        Step("End", End);
        Step("Control+Home", () => Typing.Key(Home, Control));
        Step("Control+End", () => Typing.Key(End, Control));
        Step("Control+PageDown", () => Typing.Key(PageDown, Control));
        Step("Control+PageUp", () => Typing.Key(PageUp, Control));
        Step("Right twice with Shift", () => { Typing.Key(Right, Shift); Typing.Key(Right, Shift); });
        Step("Down twice with Shift, more than it takes", () => { Typing.Key(Down, Shift); Typing.Key(Down, Shift); });
        Step("Left", Left);
        Step("Enter", Enter);
        month.SetDate(day);
        Step("a press on the ninth", () => Press(month, On9(month).X, On9(month).Y));
        Step("a press two on with Shift", () => { Point at = Of(month, new DateTime(2024, 1, 11)); Typing.MoveOver(month.Handle, at.X, at.Y); Held(Shift, () => { Typing.Button(LeftDown); Typing.Button(LeftUp); }); });
        Step("dragged over four", () =>
        {
            (Point from, Point to) = (Of(month, new DateTime(2024, 1, 15)), Of(month, new DateTime(2024, 1, 18)));
            Typing.MoveOver(month.Handle, from.X, from.Y);
            Typing.Button(LeftDown);
            Typing.MoveOver(month.Handle, to.X, to.Y);
            Typing.Button(LeftUp);
        });
        Step("a press on a day of the month before", () => Press(month, Before(month).X, Before(month).Y));
        month.SetDate(day);
    }

    /// <summary>One day chosen at a time: its arrows, its title, which goes out to a year, ten and a hundred, and what is pressed there.</summary>
    private static void Views(MonthCalendar single)
    {
        const uint ViewShown = 0x1016;
        On(single, () => $"{single.SelectionStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} shows {single.GetDisplayRange(true).Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} view {Native.SendMessageW(single.Handle, ViewShown, 0, 0)}");
        Point title = new(single.Width / 2, 16);
        Step("the arrow on", () => Press(single, single.Width - 16, 16));
        Step("the arrow on again", () => Press(single, single.Width - 16, 16));
        Step("the arrow back", () => Press(single, 16, 16));
        Step("the wheel down", () => { Typing.MoveOver(single.Handle, 100, 80); Typing.Turn(-120); });
        Step("the wheel up", () => Typing.Turn(120));
        Step("a press on the day of the week", () => Press(single, 100, 38));
        Step("a press on its title", () => Press(single, title.X, title.Y));
        Step("Right in the year", Right);
        Step("Down in the year", Down);
        Step("the arrow on in the year", () => Press(single, single.Width - 16, 16));
        Step("a press on its title again", () => Press(single, title.X, title.Y));
        Step("Left in the ten years", Left);
        Step("Enter there", Enter);
        Step("a press on a month", () => Press(single, single.Width / 2, single.Height / 2));
        Step("a press on today", () => Press(single, 60, single.Height - 12));
        Step("Control+Up", () => Typing.Key(Up, Control));
        Step("Control+Down", () => Typing.Key(Down, Control));
    }

    /// <summary>The day shown before the first of the month.</summary>
    private static Point Before(MonthCalendar month)
    {
        (Point first, Point next) = (Of(month, new DateTime(2024, 1, 1)), Of(month, new DateTime(2024, 1, 2)));
        return new Point(first.X - (next.X - first.X), first.Y);
    }

    private static Point On9(MonthCalendar month) => Of(month, new DateTime(2024, 1, 9));

    private static void Held(ushort key, Action does)
    {
        Typing.Send(key, up: false);
        does();
        Typing.Send(key, up: true);
        Typing.Pump(1);
    }

    /// <summary>Where a day stands, looked for as a person would: by asking the calendar what is under each place.</summary>
    private static Point Of(MonthCalendar month, DateTime day)
    {
        const int Every = 4;
        for (int y = 0; y < month.Height; y += Every)
        {
            for (int x = 0; x < month.Width; x += Every)
            {
                MonthCalendar.HitTestInfo under = month.HitTest(x, y);
                if (under.Time.Date == day.Date && under.HitArea is MonthCalendar.HitArea.Date or MonthCalendar.HitArea.PrevMonthDate or MonthCalendar.HitArea.NextMonthDate && under.Time.Date == day.Date)
                {
                    return new Point(x + Every, y + Every);
                }
            }
        }
        Log.Add($"no {Day(day)}");
        return Point.Empty;
    }
}
