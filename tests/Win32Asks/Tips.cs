using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>Every way a Windows Forms program gives tool tips, each on a form of its own that opens with it: whether it is taken, or what is thrown.</summary>
internal static class Tips
{
    private const int Settled = 20, Shown = 1000;

    public static void Ask()
    {
        Application.ThreadException += Threw;
        Use("a tip of a button", (form, tips) => tips.SetToolTip(Add(form, new Button()), "Saves"));
        foreach ((string name, Func<Control> make) in new (string, Func<Control>)[]
        {
            ("a text box", () => new TextBox()), ("a label", () => new Label { Text = "Label" }), ("a list", () => new ListBox()), ("a combo box", () => new ComboBox()), ("a list view", () => new ListView { ShowItemToolTips = true }),
            ("a tree", () => new TreeView { ShowNodeToolTips = true }), ("a tree that has none of its own", () => new TreeView()), ("tabs", () => new TabControl()), ("a number box", () => new NumericUpDown()), ("a panel", () => new Panel()),
        })
        {
            Use($"a tip of {name}", (form, tips) => tips.SetToolTip(Add(form, make()), "Says"));
        }
        Use("a tip of the form itself", (form, tips) => tips.SetToolTip(form, "Form"));
        Use("a tip given once the form is there", (_, _) => { }, (form, tips) => tips.SetToolTip(Add(form, new Button()), "Late"));
        Use("a tip given again, and taken away", (form, tips) => tips.SetToolTip(Add(form, new Button()), "One"), (form, tips) => { tips.SetToolTip(form.Controls[0], "Two"); tips.SetToolTip(form.Controls[0], null); tips.RemoveAll(); });
        Use("a tip shown and hidden by the program", (form, _) => Add(form, new Button()), (form, tips) => { tips.Show("Here", form.Controls[0], 4, 4, Shown); Typing.Pump(Settled); tips.Hide(form.Controls[0]); });
        Use("a tip shown on one that has a tip", (form, tips) => tips.SetToolTip(Add(form, new Button()), "One"), (form, tips) => { tips.Show("Here", form.Controls[0]); Typing.Pump(Settled); tips.Hide(form.Controls[0]); });
        Use("a balloon with a title and a picture", (form, tips) => { (tips.IsBalloon, tips.ToolTipTitle, tips.ToolTipIcon) = (true, "Title", ToolTipIcon.Warning); tips.SetToolTip(Add(form, new Button()), "Balloon"); });
        Use("one its program draws", (form, tips) =>
        {
            tips.OwnerDraw = true;
            tips.Popup += (_, told) => told.ToolTipSize = new Size(80, 30);
            tips.Draw += (_, told) => told.DrawBackground();
            tips.SetToolTip(Add(form, new Button()), "Drawn");
        }, (form, tips) => { tips.Show("Drawn", form.Controls[0], 4, 4, Shown); Typing.Pump(Settled); tips.Hide(form.Controls[0]); });
        Use("one of other colors and times", (form, tips) => { (tips.BackColor, tips.ForeColor, tips.AutoPopDelay, tips.InitialDelay, tips.ReshowDelay, tips.ShowAlways) = (Color.Yellow, Color.Red, 9000, 300, 50, true); tips.SetToolTip(Add(form, new Button()), "Timed"); },
            (_, tips) => Log.Add($"{tips.AutoPopDelay} {tips.InitialDelay} {tips.ReshowDelay}"));
        Use("the times nobody sets", (form, tips) => tips.SetToolTip(Add(form, new Button()), "Plain"), (_, tips) => Log.Add($"{tips.AutomaticDelay} {tips.AutoPopDelay} {tips.InitialDelay} {tips.ReshowDelay}"));
        Use("a sign that something is wrong", (form, _) => Add(form, new TextBox()), (form, _) => { using ErrorProvider wrong = new(form); wrong.SetError(form.Controls[0], "Missing"); Typing.Pump(Settled); wrong.SetError(form.Controls[0], "Still missing"); Typing.Pump(Settled); wrong.Clear(); });
        Use("tips of a strip's buttons", (form, _) =>
        {
            ToolStrip strip = new() { ShowItemToolTips = true };
            strip.Items.AddRange([new ToolStripButton("One") { ToolTipText = "First" }, new ToolStripButton("Two") { ToolTipText = "Second" }]);
            form.Controls.Add(strip);
        }, (form, _) => Rest(form.Controls[0], 10, 10));
        Use("tips of a menu's rows", (form, _) =>
        {
            MenuStrip menu = new() { ShowItemToolTips = true };
            menu.Items.Add(new ToolStripMenuItem("File") { ToolTipText = "Files" });
            form.Controls.Add(menu);
        }, (form, _) => Rest(form.Controls[0], 10, 10));
        Use("tips of a grid's cells", (form, _) =>
        {
            DataGridView grid = new() { ShowCellToolTips = true, Dock = DockStyle.Fill };
            grid.Columns.Add("a", "A");
            grid.Rows.Add("one");
            grid.Rows[0].Cells[0].ToolTipText = "Cell";
            form.Controls.Add(grid);
        }, (form, _) => Rest(form.Controls[0], 70, 34));
        Use("a property grid", (form, _) => form.Controls.Add(new PropertyGrid { Dock = DockStyle.Fill, SelectedObject = new Size(1, 2) }), (form, _) => Rest(form.Controls[0], 40, 40));
        Use("an icon by the clock with words", (_, _) => { }, (_, _) => { using NotifyIcon icon = new() { Icon = SystemIcons.Application, Text = "Says so" }; Log.Add(icon.Text); });
        Application.ThreadException -= Threw;
    }

    private static void Threw(object sender, ThreadExceptionEventArgs thrown) => Log.Add($"thrown:{thrown.Exception.GetType().Name}");

    private static T Add<T>(Form form, T control) where T : Control
    {
        control.Bounds = new Rectangle(20, 20, 120, 40);
        form.Controls.Add(control);
        return control;
    }

    /// <summary>The mouse on a place long enough for a tip to come up.</summary>
    private static void Rest(Control on, int x, int y)
    {
        Typing.MoveOver(on.Handle, x, y);
        Typing.Pump(3 * Settled);
        Typing.MoveOver(on.Handle, x + 200, y + 200);
    }

    private static void Use(string how, Action<Form, ToolTip> gives, Action<Form, ToolTip>? then = null)
    {
        Program.At = how;
        Log.Clear();
        using Form form = new() { Text = "Tips", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(260, 160), TopMost = true };
        using ToolTip tips = new();
        try
        {
            gives(form, tips);
            form.Show();
            Typing.Pump();
            then?.Invoke(form, tips);
            Typing.Pump();
        }
        catch (Exception e)
        {
            Threw(form, new ThreadExceptionEventArgs(e));
        }
        Program.Tell(how, Log.Count == 0 ? "taken" : string.Join(' ', Log));
    }
}
