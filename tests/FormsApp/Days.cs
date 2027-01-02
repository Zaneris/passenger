using System.Globalization;

namespace FormsApp;

/// <summary>A form with a date to choose, none of it after the tenth of March, tabs, a slider and a number, which says what each comes to.</summary>
internal sealed class Days : Form
{
    public Days()
    {
        (Text, StartPosition, Location, ClientSize) = ("Days", FormStartPosition.Manual, new Point(600, 200), new Size(300, 260));
        DateTimePicker date = new() { Name = "date", Bounds = new Rectangle(10, 10, 150, 23), Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", MaxDate = new DateTime(2024, 3, 10), Value = new DateTime(2024, 2, 14) };
        TabControl tabs = new() { Name = "tabs", Bounds = new Rectangle(10, 45, 200, 60) };
        tabs.TabPages.AddRange([new TabPage("One"), new TabPage("Two"), new TabPage("Three")]);
        TrackBar slider = new() { Name = "slider", Bounds = new Rectangle(10, 115, 200, 45), Maximum = 10, Value = 5 };
        NumericUpDown number = new() { Name = "number", Bounds = new Rectangle(10, 170, 80, 23), Value = 7 };
        Button other = new() { Name = "beside", Text = "Beside", Bounds = new Rectangle(220, 10, 70, 25) };
        Controls.AddRange([date, tabs, slider, number, other]);
        date.DropDown += (_, _) => Program.Say("date opens");
        date.CloseUp += (_, _) => Program.Say("date closes");
        date.ValueChanged += (_, _) => Program.Say(string.Create(CultureInfo.InvariantCulture, $"date is {date.Value:yyyy-MM-dd}"));
        tabs.SelectedIndexChanged += (_, _) => Program.Say($"tab {tabs.SelectedTab?.Text}");
        slider.ValueChanged += (_, _) => Program.Say($"slider at {slider.Value}");
        number.ValueChanged += (_, _) => Program.Say(string.Create(CultureInfo.InvariantCulture, $"number is {number.Value}"));
        other.Click += (_, _) => Program.Say("beside pressed");
        Deactivate += (_, _) => Program.Say("days behind");
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach (Control each in Controls)
        {
            Rectangle at = RectangleToScreen(each.Bounds);
            Program.Say($"{each.Name} at {at.X},{at.Y},{at.Width},{at.Height}");
        }
        Program.Say("days there");
    }
}
