namespace Win32Asks;

/// <summary>What becomes of an open menu as something of the same program comes in front of it by itself, with no press and no key: a form shown as a dialog, a message box and
/// the system's dialog for a color, whose loop is the system's own.</summary>
internal static class MenusUnder
{
    private const int Every = 400;

    public static void Ask()
    {
        Under("a form", form =>
        {
            using Form over = new() { StartPosition = FormStartPosition.Manual, Location = new Point(300, 300), Size = new Size(200, 200) };
            over.ShowDialog(form);
        });
        Under("a message box", form => MessageBox.Show(form, "Something came in between.", "Between"));
        Under("a color dialog", form =>
        {
            using ColorDialog colors = new();
            colors.ShowDialog(form);
        });
        Under("a form of its own", form =>
        {
            using Form beside = new() { StartPosition = FormStartPosition.Manual, Location = new Point(300, 300), Size = new Size(200, 200) };
            beside.Show();
            Typing.Pump(3 * Every);
        });
    }

    private static void Under(string what, Action<Form> comes)
    {
        const uint Close = 0x10;
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(100, 100), Size = new Size(400, 300) };
        MenuStrip bar = new();
        ToolStripMenuItem item = new("&File");
        item.DropDownItems.Add("&Open");
        bar.Items.Add(item);
        form.Controls.Add(bar);
        form.MainMenuStrip = bar;
        string closed = "not closed";
        item.DropDown.Closed += (_, why) => closed = $"closed, {why.CloseReason}";
        int step = 0;
        // Its messages come in the system's own loops too.
        using System.Windows.Forms.Timer ticks = new() { Interval = Every };
        ticks.Tick += (_, _) =>
        {
            switch (step++)
            {
                case 0:
                    item.ShowDropDown();
                    break;
                case 1:
                    Program.Tell($"a menu before {what}", $"{item.DropDown.Visible}, {closed}");
                    comes(form);
                    Program.Tell($"the menu once {what} has gone", $"{item.DropDown.Visible}, {closed}");
                    form.Close();
                    break;
                case 2:
                    nint front = Native.GetActiveWindow();
                    Program.Tell($"the menu while {what} is in front", $"{item.DropDown.Visible}, {closed}, in front {(front == form.Handle ? "the menu's own form" : front == 0 ? "none" : "what came")}");
                    if (front != form.Handle)
                    {
                        Native.PostMessageW(front, Close, 0, 0);
                    }
                    break;
            }
        };
        form.Shown += (_, _) => ticks.Start();
        Application.Run(form);
    }
}
