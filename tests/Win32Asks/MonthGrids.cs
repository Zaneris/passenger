using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What a calendar says of its parts (MCM_GETCALENDARGRIDINFO), of which Windows Forms tells who reads the screen: each month it shows, its header, its body, its rows and its days, by where they
/// are, their dates and their names, in each of its views.</summary>
internal static unsafe class MonthGrids
{
    private const uint GridInfo = 0x1018, SetView = 0x1020, GetCount = 0x1017, GetBorder = 0x101F;
    private const int OfDate = 1, OfPlace = 2, OfName = 4;

    private static readonly string[] Parts = ["whole", "next", "previous", "foot", "one month", "header", "body", "row", "cell"];

    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public uint Size, Part, Flags;
        public int Calendar, Row, Column, IsChosen;
        public fixed ushort From[8];
        public fixed ushort To[8];
        public RECT Place;
        public char* Name;
        public nint Room;
    }

    public static void Ask()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(60, 40), ClientSize = new Size(700, 500) };
        form.Show();
        foreach ((string name, Func<MonthCalendar> make) in new (string, Func<MonthCalendar>)[]
        {
            ("a month", () => new MonthCalendar()),
            ("with its weeks", () => new MonthCalendar { ShowWeekNumbers = true }),
            ("two beside each other", () => new MonthCalendar { CalendarDimensions = new Size(2, 1) }),
            ("with no foot, from Monday", () => new MonthCalendar { ShowToday = false, FirstDayOfWeek = Day.Monday }),
            ("held to some days", () => new MonthCalendar { MinDate = new DateTime(2021, 6, 10), MaxDate = new DateTime(2021, 6, 20) }),
        })
        {
            MonthCalendar calendar = make();
            (calendar.Location, calendar.TodayDate) = (new Point(10, 10), new DateTime(2021, 6, 15));
            calendar.SelectionRange = new SelectionRange(new DateTime(2021, 6, 16), new DateTime(2021, 6, 17));
            form.Controls.Add(calendar);
            Application.DoEvents();
            Of(name, calendar, view: 0);
            if (name == "a month")
            {
                foreach ((int view, string called) in new[] { (1, "a year"), (2, "ten years"), (3, "a hundred years") })
                {
                    SendMessageW(calendar.Handle, SetView, 0, view);
                    for (int i = 0; i < 40; i++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(15);
                    }
                    Of(called, calendar, view);
                }
            }
            form.Controls.Clear();
            calendar.Dispose();
        }
    }

    private static void Of(string name, MonthCalendar calendar, int view)
    {
        int months = (int)SendMessageW(calendar.Handle, GetCount, 0, 0), rows = view == 0 ? 6 : 3, columns = view == 0 ? 7 : 4;
        Program.Tell($"{name}: of it", $"{calendar.ClientSize.Width}x{calendar.ClientSize.Height}, months {months}, border {SendMessageW(calendar.Handle, GetBorder, 4, 0)}");
        for (int part = 0; part <= 3; part++)
        {
            Program.Tell($"{name}: {Parts[part]}", Told(calendar, part, 0, 0, 0));
        }
        for (int month = 0; month <= Math.Min(months, 2); month++)
        {
            for (int part = 4; part <= 6; part++)
            {
                Program.Tell($"{name}, {month}: {Parts[part]}", Told(calendar, part, month, 0, 0));
            }
            for (int row = -2; row <= rows; row++)
            {
                Program.Tell($"{name}, {month}: row {row}", Told(calendar, 7, month, row, 0));
                Program.Tell($"{name}, {month}: cells of row {row}", string.Join(" | ", Enumerable.Range(-1, columns + 2).Select(column => Told(calendar, 8, month, row, column))));
            }
        }
        Info small = new() { Size = 20, Flags = OfPlace };
        Program.Tell($"{name}: told a smaller size", $"{SendMessageW(calendar.Handle, GridInfo, 0, (nint)(&small))}");
    }

    /// <summary>Each kind of thing asked for by itself, as some parts have only some of them, and then all at once.</summary>
    private static string Told(MonthCalendar calendar, int part, int month, int row, int column)
    {
        const int Room = 64;
        char* name = stackalloc char[Room];
        List<string> told = [];
        foreach (int flags in new[] { OfDate, OfPlace, OfName, OfDate | OfPlace | OfName })
        {
            name[0] = '\0';
            Info info = new() { Size = (uint)sizeof(Info), Part = (uint)part, Flags = (uint)flags, Calendar = month, Row = row, Column = column, Name = name, Room = Room, IsChosen = -1 };
            bool came = SendMessageW(calendar.Handle, GridInfo, 0, (nint)(&info)) != 0;
            told.Add(!came ? "no" : flags switch
            {
                OfDate => $"{info.From[0]}-{info.From[1]}-{info.From[3]} to {info.To[0]}-{info.To[1]}-{info.To[3]}{(info.IsChosen == -1 ? string.Empty : $" chosen {info.IsChosen}")}", OfPlace => $"{info.Place}", OfName => $"'{new string(name).Replace("\n", "\\n", StringComparison.Ordinal)}'", _ => "all",
            });
        }
        return string.Join(", ", told);
    }
}
