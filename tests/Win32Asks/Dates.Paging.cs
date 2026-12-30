namespace Win32Asks;

/// <summary>Which days are chosen as a person pages through a calendar and goes out to its year, from days early and late in their month, one and several, and by
/// how many may be chosen at once: whoever reads the calendar takes them for what the person meant.</summary>
internal static partial class Dates
{
    public static void AskPaging()
    {
        using Form form = new() { Text = "Paging", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(560, 420), TopMost = true };
        form.Show();
        form.Activate();
        foreach (int days in new[] { 1, 7, 40 })
        {
            MonthCalendar shown = Shown(form, $"{days} at most", days, 1, Today);
            foreach ((DateTime from, DateTime to) in Chosen)
            {
                if ((to - from).Days >= days)
                {
                    continue;
                }
                string named = $"from {Day(from)}..{Day(to)}";
                From(shown, from, to, $"back {named}", () => Press(shown, 16, 16));
                From(shown, from, to, $"on {named}", () => Press(shown, shown.Width - 16, 16));
                From(shown, from, to, $"out {named}", () => Press(shown, shown.Width / 2, 16));
                Step("and in at the month in the middle", () => Press(shown, shown.Width / 2, shown.Height / 2));
            }
            Typing.MoveOver(shown.Handle, 100, 80);
            From(shown, Late, Late, "the wheel up from late", () => Typing.Turn(120));
            Step("the wheel up again", () => Typing.Turn(120));
            Step("the wheel down", () => Typing.Turn(-120));
            Several(shown);
        }
        After(Shown(form, "after", 7, 1, Today));
        MonthCalendar two = Shown(form, "two months", 7, 2, Today);
        From(two, Late, Late, "back from late", () => Press(two, 16, 16));
        Step("back again", () => Press(two, 16, 16));
        From(two, Late, Late, "on from late", () => Press(two, two.Width - 16, 16));
        From(two, Late, Late, "out from late", () => Press(two, two.Width / 4, 16));
    }

    private static readonly DateTime Late = new(2024, 4, 19);

    private static readonly (DateTime From, DateTime To)[] Chosen =
    [
        (new(2024, 4, 1), new(2024, 4, 1)), (new(2024, 4, 6), new(2024, 4, 6)), (new(2024, 4, 7), new(2024, 4, 7)), (Late, Late), (new(2024, 4, 28), new(2024, 4, 28)), (new(2024, 4, 30), new(2024, 4, 30)),
        (new(2024, 4, 3), new(2024, 4, 5)), (new(2024, 4, 5), new(2024, 4, 8)), (new(2024, 4, 11), new(2024, 4, 19)), (new(2024, 3, 30), new(2024, 4, 2)), (new(2024, 4, 27), new(2024, 5, 2)), (new(2024, 4, 1), new(2024, 5, 5)),
    ];

    private static void From(MonthCalendar shown, DateTime from, DateTime to, string asked, Action does)
    {
        // In sight as its month, whatever was shown before.
        const uint SetView = 0x1020;
        Native.SendMessageW(shown.Handle, SetView, 0, 0);
        shown.SetDate(new DateTime(2023, 1, 1));
        shown.SetSelectionRange(from, to);
        Step(asked, does);
    }

    /// <summary>Paging by the arrows and the wheel once a key or a press has chosen the day, and not the program.</summary>
    private static void After(MonthCalendar shown)
    {
        (string Name, Action Does)[] ways =
        [
            ("nothing", () => { }), ("Right", () => Typing.Key(Right)), ("Left", () => Typing.Key(Left)), ("Down", () => Typing.Key(Down)), ("PageDown", () => Typing.Key(PageDown)), ("PageUp", () => Typing.Key(PageUp)),
            ("Home", () => Typing.Key(Home)), ("End", () => Typing.Key(End)), ("Right with Shift", () => Typing.Key(Right, Shift)), ("a day pressed", () => { Point at = Of(shown, new DateTime(2024, 4, 9)); Press(shown, at.X, at.Y); }),
            ("a day of the next month pressed", () => { Point at = Of(shown, new DateTime(2024, 5, 3)); Press(shown, at.X, at.Y); }), ("the arrow on", () => Press(shown, shown.Width - 16, 16)),
            ("PageDown and a second", () => { Typing.Key(PageDown); Typing.Pump(60); }), ("the year and back", () => { Typing.Key(Up, Control); Typing.Key(Down, Control); }),
        ];
        foreach ((string name, Action does) in ways)
        {
            From(shown, Late, Late, name, does);
            Step($"back after {name}", () => Press(shown, 16, 16));
            Step($"back again after {name}", () => Press(shown, 16, 16));
            From(shown, Late, Late, $"{name} again", does);
            Step($"on after {name}", () => Press(shown, shown.Width - 16, 16));
            Step($"back after that and {name}", () => Press(shown, 16, 16));
            From(shown, Late, Late, $"{name} once more", does);
            Step($"the wheel up after {name}", () => { Typing.MoveOver(shown.Handle, 100, 80); Typing.Turn(120); });
        }
    }

    /// <summary>What the keys do in the year once several days may be chosen, and paging after days chosen with Shift.</summary>
    private static void Several(MonthCalendar shown)
    {
        From(shown, Late, Late, "Control+Up", () => Typing.Key(Up, Control));
        Step("Right in the year", Right);
        Step("PageUp in the year", PageUp);
        Step("the arrow on in the year", () => Press(shown, shown.Width - 16, 16));
        Step("the title of the year", () => Press(shown, shown.Width / 2, 16));
        Step("Left in the ten years", Left);
        Step("Enter there", Enter);
        Step("Control+Down there", () => Typing.Key(Down, Control));
        From(shown, new DateTime(2024, 3, 11), new DateTime(2024, 3, 11), "Down twice with Shift", () => { Typing.Key(Down, Shift); Typing.Key(Down, Shift); });
        Step("PageDown then", PageDown);
        Step("the arrow back then", () => Press(shown, 16, 16));
        Step("PageUp with Shift", () => Typing.Key(PageUp, Shift));
        Step("the arrow back after that", () => Press(shown, 16, 16));
    }
}
