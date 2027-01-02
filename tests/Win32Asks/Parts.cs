using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What the system itself says of a control's parts (CreateStdAccessibleObject), by their numbers from 1: the arrows and the thumb of a scroll bar or a track bar, and what it has of the others.
/// Windows Forms takes the names, places and deeds of those parts from it.</summary>
internal static unsafe partial class Parts
{
    /// <summary>The calls of IAccessible by their places in its table.</summary>
    private const int ChildCount = 8, Child = 9, Name = 10, Value = 11, Description = 12, Role = 13, State = 14, Help = 15, Shortcut = 17, Focus = 18, Selection = 19, Deed = 20, Location = 22, Navigate = 23, HitTest = 24, Does = 25;

    private const uint Client = 0xFFFFFFFC, Whole = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct Which
    {
        public ushort Kind, First, Second, Third;
        public nint Value, More;
    }

    [LibraryImport("oleacc")] private static partial int CreateStdAccessibleObject(nint window, uint which, Guid* face, nint* made);

    private static readonly Guid Accessible = new("618736E0-3C3D-11CF-810C-00AA00389B71");

    public static void Ask()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(60, 40), ClientSize = new Size(700, 500), Text = "Parts" };
        form.Show();
        foreach ((string name, Func<Control> make) in new (string, Func<Control>)[]
        {
            ("scroll across", () => new HScrollBar { Size = new Size(200, 50), LargeChange = 2, Value = 50 }),
            ("scroll across from the right", () => new HScrollBar { Size = new Size(200, 50), LargeChange = 2, Value = 50, RightToLeft = RightToLeft.Yes }),
            ("scroll across at its start", () => new HScrollBar { Size = new Size(200, 17) }),
            ("scroll across at its end", () => new HScrollBar { Size = new Size(200, 17), Value = 100, LargeChange = 1 }),
            ("scroll across nowhere", () => new HScrollBar { Size = new Size(200, 17), Maximum = 0 }),
            ("scroll across, off", () => new HScrollBar { Size = new Size(200, 17), Value = 50, Enabled = false }),
            ("scroll down", () => new VScrollBar { Size = new Size(50, 200), LargeChange = 2, Value = 50 }),
            ("scroll down at its start", () => new VScrollBar { Size = new Size(17, 200) }),
            ("track", () => new TrackBar { Size = new Size(200, 45), Maximum = 10, Value = 5 }),
            ("track at its start", () => new TrackBar { Size = new Size(200, 45), Maximum = 10 }),
            ("track at its end", () => new TrackBar { Size = new Size(200, 45), Maximum = 10, Value = 10 }),
            ("track from the right", () => new TrackBar { Size = new Size(200, 45), Maximum = 10, Value = 3, RightToLeft = RightToLeft.Yes, RightToLeftLayout = true }),
            ("track upright", () => new TrackBar { Size = new Size(45, 200), Maximum = 10, Value = 3, Orientation = Orientation.Vertical }),
            ("progress", () => new ProgressBar { Size = new Size(200, 23), Value = 40 }),
            ("label", () => new Label { Text = "&Words", Size = new Size(80, 20) }),
            ("button", () => new Button { Text = "&Save", Size = new Size(80, 25) }),
            ("edit box", () => new TextBox { Text = "words", Width = 100 }),
            ("list box", () => Filled(new ListBox { Size = new Size(100, 60) }, list => { list.Items.AddRange(["One", "Two"]); list.SelectedIndex = 1; })),
            ("combo box", () => Filled(new ComboBox { Width = 100 }, combo => { combo.Items.AddRange(["One", "Two"]); combo.SelectedIndex = 1; })),
            ("tabs", () => Filled(new TabControl { Size = new Size(160, 80) }, tabs => { tabs.TabPages.Add("First"); tabs.TabPages.Add("Second"); })),
            ("panel with two in it", () => Filled(new Panel { Size = new Size(160, 80) }, panel => { panel.Controls.Add(new Button { Text = "Inside" }); panel.Controls.Add(new Label { Text = "Beside", Top = 40 }); })),
        })
        {
            Control control = make();
            control.Location = new Point(20, 20);
            form.Controls.Add(control);
            Application.DoEvents();
            Of(name, control);
            form.Controls.Clear();
            control.Dispose();
        }
    }

    private static T Filled<T>(T control, Action<T> fill) where T : Control
    {
        fill(control);
        return control;
    }

    private static void Of(string name, Control control)
    {
        const int MostParts = 7;
        nint made, whole;
        Guid face = Accessible;
        if (CreateStdAccessibleObject(control.Handle, Client, &face, &made) != 0)
        {
            Program.Tell(name, "no object");
            return;
        }
        nint said = made;
        int count;
        int asked = ((delegate* unmanaged<nint, int*, int>)At(said, ChildCount))(said, &count);
        Program.Tell($"{name}: parts", asked == 0 ? $"{count}" : "none");
        for (int part = 0; part <= Math.Min(count + 1, MostParts); part++)
        {
            Program.Tell($"{name}: {(part == 0 ? "itself" : $"part {part}")}", Told(said, control, part));
        }
        Program.Tell($"{name}: found at points", string.Join(", ", new[] { 0.03f, 0.25f, 0.5f, 0.75f, 0.97f }.Select(far => Under(said, control, far))));
        if (CreateStdAccessibleObject(control.Handle, Whole, &face, &whole) == 0)
        {
            Program.Tell($"{name}: as a window", $"{Text(whole, Name, 0)}, role {Number(whole, Role, 0)}, state {Number(whole, State, 0)}, value {Text(whole, Value, 0)}");
            Marshal.Release(whole);
        }
        foreach (int part in control is ScrollBar or TrackBar ? new[] { 1, 2, 3, 4, 5 } : [])
        {
            int before = ValueOf(control), came = ((delegate* unmanaged<nint, Which, int>)At(said, Does))(said, Numbered(part));
            Application.DoEvents();
            Program.Tell($"{name}: part {part} does its deed", $"{came:X8}, from {before} to {ValueOf(control)}");
        }
        Marshal.Release(said);
    }

    private static int ValueOf(Control control) => control switch { ScrollBar bar => bar.Value, TrackBar track => track.Value, _ => 0 };

    private static nint At(nint said, int which) => (*(nint**)said)[which];

    private static Which Numbered(int part) => new() { Kind = 3, Value = part };

    private static string Told(nint said, Control control, int part)
    {
        int left, top, width, height;
        int placed = ((delegate* unmanaged<nint, int*, int*, int*, int*, Which, int>)At(said, Location))(said, &left, &top, &width, &height, Numbered(part));
        Point corner = control.PointToScreen(Point.Empty);
        nint child;
        int held = ((delegate* unmanaged<nint, Which, nint*, int>)At(said, Child))(said, Numbered(part), &child);
        if (held == 0 && child != 0)
        {
            Marshal.Release(child);
        }
        return $"{Text(said, Name, part)}, role {Number(said, Role, part)}, state {Number(said, State, part)}, value {Text(said, Value, part)}, described {Text(said, Description, part)}, help {Text(said, Help, part)}, "
            + $"key {Text(said, Shortcut, part)}, does {Text(said, Deed, part)}, {(placed == 0 ? $"at {left - corner.X},{top - corner.Y} {width}x{height}" : "nowhere")}, an object {held == 0 && child != 0}, "
            + $"beside {string.Join(' ', Enumerable.Range(1, 8).Select(way => Way(said, way, part)))}{(part == 0 ? $", keys {Alone(said, Focus)}, chosen {Alone(said, Selection)}" : string.Empty)}";
    }

    private static string Text(nint said, int which, int part)
    {
        nint text = 0;
        int came = ((delegate* unmanaged<nint, Which, nint*, int>)At(said, which))(said, Numbered(part), &text);
        string told = came != 0 || text == 0 ? "none" : $"'{Marshal.PtrToStringBSTR(text)}'";
        Marshal.FreeBSTR(text);
        return told;
    }

    private static string Number(nint said, int which, int part)
    {
        Which told = default;
        int came = ((delegate* unmanaged<nint, Which, Which*, int>)At(said, which))(said, Numbered(part), &told);
        return came == 0 ? Shown(told) : "none";
    }

    private static string Alone(nint said, int which)
    {
        Which told = default;
        int came = ((delegate* unmanaged<nint, Which*, int>)At(said, which))(said, &told);
        return came == 0 ? Shown(told) : "none";
    }

    private static string Way(nint said, int way, int part)
    {
        Which told = default;
        int came = ((delegate* unmanaged<nint, int, Which, Which*, int>)At(said, Navigate))(said, way, Numbered(part), &told);
        return came == 0 ? Shown(told) : "-";
    }

    /// <summary>A number as it is, an object by that it is one.</summary>
    private static string Shown(Which told)
    {
        const ushort Nothing = 0, Whole = 3, Object = 9;
        if (told.Kind == Object && told.Value != 0)
        {
            Marshal.Release(told.Value);
        }
        return told.Kind switch { Nothing => "none", Whole => $"{(int)told.Value:X}", Object => "object", _ => $"kind {told.Kind}" };
    }

    private static string Under(nint said, Control control, float far)
    {
        bool isUpright = control.Height > control.Width;
        Point at = control.PointToScreen(isUpright ? new Point(control.Width / 2, (int)(control.Height * far)) : new Point((int)(control.Width * far), control.Height / 2));
        Which told = default;
        int came = ((delegate* unmanaged<nint, int, int, Which*, int>)At(said, HitTest))(said, at.X, at.Y, &told);
        return came == 0 ? Shown(told) : "none";
    }
}
