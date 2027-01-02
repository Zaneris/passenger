using System.Globalization;

namespace Win32Asks;

/// <summary>What a date box's words are to its program (DateTimePicker.Text), as an app stores them: in each format, with its check box off, as the words are set,
/// and as a person changes the date; and a box of the time that has no arrows of its own.</summary>
internal static partial class Dates
{
    public static void Words()
    {
        DateTime day = new(2024, 1, 31, 13, 5, 8);
        using Form form = new() { Text = "Words", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(420, 320), TopMost = true };
        form.Show();
        form.Activate();
        foreach (DateTimePickerFormat format in new[] { DateTimePickerFormat.Short, DateTimePickerFormat.Long, DateTimePickerFormat.Time })
        {
            foreach (bool arrows in new[] { false, true })
            {
                using DateTimePicker box = Worded(form, new DateTimePicker { Format = format, ShowUpDown = arrows, Value = day });
                Program.Tell($"words: {format}{(arrows ? " with arrows" : "")}", Words(box));
            }
        }
        foreach (string? custom in new[] { "yyyy-MM-dd HH:mm", "'Week of' d MMMM", "h 'o''clock'", "h tt", "ddd", "d", " ", "", null })
        {
            using DateTimePicker box = Worded(form, new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = custom, Value = day });
            Program.Tell($"words: as {(custom is null ? "none" : $"\"{custom}\"")}", Words(box));
        }
        Set(form, day);
        Changed(form, day);
        Timed(form, day);
        Agreed(form, day);
        None(form, day);
    }

    private static DateTimePicker Worded(Form form, DateTimePicker box)
    {
        box.Bounds = new Rectangle(10, 10, 220, 23);
        form.Controls.Add(box);
        return box;
    }

    /// <summary>Its words and how many, each sign no keyboard has by its number.</summary>
    private static string Words(DateTimePicker box) =>
        $"'{string.Concat(box.Text.Select(each => char.IsAscii(each) ? each.ToString() : $"<{(int)each:X4}>"))}' {Native.SendMessageW(box.Handle, 0xE, 0, 0)}";

    private static unsafe void Set(Form form, DateTime day)
    {
        const uint SetText = 0xC, GetText = 0xD;
        using DateTimePicker box = Worded(form, new DateTimePicker { Name = "set", Format = DateTimePickerFormat.Short, ShowCheckBox = true, Value = day });
        box.TextChanged += (_, _) => Log.Add($"text:{Words(box)}");
        box.ValueChanged += (_, _) => Log.Add($"value:{Whole(box.Value)}");
        On(box, () => $"{Words(box)} {(box.Checked ? "yes" : "no")}");
        Step("its check box off", () => box.Checked = false);
        Step("its value set while it is off", () => box.Value = new DateTime(2024, 3, 4));
        Step("its check box off again", () => box.Checked = false);
        Step("its check box on", () => box.Checked = true);
        Step("its words set", () => box.Text = new DateTime(2012, 3, 4).ToString("d", CultureInfo.CurrentCulture));
        Step("the window's own text set", () =>
        {
            fixed (char* other = "other")
            {
                Log.Add($"answers {Native.SendMessageW(box.Handle, SetText, 0, (nint)other)}");
            }
        });
        Step("asked for a few signs", () =>
        {
            const int Room = 5;
            char* into = stackalloc char[Room];
            Log.Add($"{Native.SendMessageW(box.Handle, GetText, Room, (nint)into)} '{new string(into)}'");
        });
        box.Text = "";
        Program.Tell("words: set to none", box.Value.Date == DateTime.Today && box.Text == DateTime.Today.ToString("d", CultureInfo.CurrentCulture) ? "today's" : "others");
    }

    private static void Changed(Form form, DateTime day)
    {
        using DateTimePicker box = Worded(form, new DateTimePicker { Name = "changed", Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", Value = day });
        box.TextChanged += (_, _) => Log.Add($"text:{Words(box)}");
        On(box, () => Words(box));
        Step("Up", Up);
        Step("half a year typed", () => Typing.Type("20"));
        Step("left so", Right);
        Step("one digit of a month", () => Typing.Type("1"));
        Step("the other", () => Typing.Type("1"));
    }

    /// <summary>What an app reads as its default button is pressed by Enter while a part of the date is half typed, the keys staying in the box.</summary>
    private static void Agreed(Form form, DateTime day)
    {
        using Button agrees = new() { Name = "agrees", Text = "Agree", Bounds = new Rectangle(10, 60, 90, 25) };
        form.Controls.Add(agrees);
        form.AcceptButton = agrees;
        foreach ((string typed, string what) in new[] { ("7", "a digit of the day"), ("1", "a digit that may be of two"), ("17", "both digits") })
        {
            using DateTimePicker box = Worded(form, new DateTimePicker { Name = "agreed", Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", Value = day });
            void Agree(object? sender, EventArgs e) => Log.Add($"agreed:{Words(box)} {Whole(box.Value)}");
            agrees.Click += Agree;
            On(box, () => $"{Words(box)} {Whole(box.Value)}");
            Step($"{what}, then Enter", () => { Typing.Key(Right); Typing.Key(Right); Typing.Type(typed); Typing.Key(Enter); });
            Step($"{what}, left after that", () => agrees.Focus());
            agrees.Click -= Agree;
        }
        form.AcceptButton = null;
    }

    /// <summary>A date not chosen yet whose value its app has set all the same, before it was ever shown and after.</summary>
    private static void None(Form form, DateTime day)
    {
        foreach (bool shown in new[] { false, true })
        {
            using DateTimePicker box = new() { Name = shown ? "none, set as it shows" : "none, set before", Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", ShowCheckBox = true, Bounds = new Rectangle(10, 10, 220, 23) };
            if (shown)
            {
                form.Controls.Add(box);
            }
            box.Value = day;
            box.Checked = false;
            if (!shown)
            {
                form.Controls.Add(box);
            }
            On(box, () => $"{Day(box)} {(box.Checked ? "yes" : "no")}");
            Step("as it stands", () => { });
            Step("chosen by Space", Space);
        }

        // Today differs from run to run.
        string Day(DateTimePicker box) => $"says {(box.Text == DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ? "today" : box.Text)} is {(box.Value.Date == DateTime.Today ? "today" : Whole(box.Value))}";
    }

    private static void Timed(Form form, DateTime day)
    {
        using DateTimePicker box = Worded(form, new DateTimePicker { Name = "timed", Format = DateTimePickerFormat.Time, Value = day });
        box.DropDown += (_, _) => Log.Add("opens");
        box.CloseUp += (_, _) => Log.Add("closes");
        On(box, () => $"{Words(box)} {Said(box.Value)}");
        Step("Up in the hour", Up);
        Step("Up in the minutes", Right, Up);
        Step("Up in the half of the day", Right, Right, Up);
        Step("F4", F4);
        Step("Left and Enter there", Left, Enter);
    }
}
