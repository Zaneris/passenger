using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>F1: which of a form's controls hear that a person asks for help, in what order, and with which keys held; and the small window with a control's own help in it
/// (HelpProvider), and what takes it away.</summary>
internal static unsafe class Helps
{
    [DllImport("user32")]
    private static extern int EnumWindows(delegate* unmanaged<nint, nint, int> each, nint with);

    [DllImport("user32")]
    private static extern uint GetWindowThreadProcessId(nint window, uint* process);

    private static readonly List<nint> Shown = [];

    [UnmanagedCallersOnly]
    private static int Each(nint window, nint form)
    {
        uint process;
        GetWindowThreadProcessId(window, &process);
        if (process == Environment.ProcessId && window != form && Native.IsWindowVisible(window) != 0)
        {
            Shown.Add(window);
        }
        return 1;
    }

    private const ushort F1 = 0x70, Shift = 0x10, Control = 0x11, Alt = 0x12;

    private static readonly List<string> Heard = [];

    public static void Ask()
    {
        using Form form = new() { Name = "form", Text = "Helps", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(260, 200) };
        Panel panel = new() { Name = "panel", Bounds = new Rectangle(10, 10, 240, 90) };
        TextBox words = new() { Name = "words", Bounds = new Rectangle(5, 5, 100, 23) };
        Button push = new() { Name = "push", Text = "Push", Bounds = new Rectangle(110, 5, 80, 23) };
        ComboBox combo = new() { Name = "combo", Bounds = new Rectangle(5, 40, 100, 23) };
        Button ends = new() { Name = "ends", Text = "Ends it", Bounds = new Rectangle(10, 110, 80, 23) };
        panel.Controls.AddRange([words, push, combo]);
        form.Controls.AddRange([panel, ends]);
        foreach (Control each in new Control[] { form, panel, words, push, combo, ends })
        {
            each.HelpRequested += (_, asked) =>
            {
                asked.Handled = each == ends;
                Heard.Add(each.Name);
            };
            each.KeyDown += (_, key) => Heard.Add($"{each.Name} down {key.KeyCode}");
        }
        form.Show();
        form.Activate();
        Typing.Pump();
        foreach (Control each in new Control[] { words, push, combo, ends })
        {
            Key($"F1 in {each.Name}", each);
            Key($"Shift and F1 in {each.Name}", each, Shift);
            Key($"Control and F1 in {each.Name}", each, Control);
        }
        form.KeyPreview = true;
        Key("F1 with the form first", words);
        words.Enabled = push.Enabled = combo.Enabled = ends.Enabled = false;
        Key("F1 in a form with nothing on", null);

        void Key(string asked, Control? on, params ushort[] held)
        {
            on?.Focus();
            Typing.Pump();
            Heard.Clear();
            Typing.Key(F1, held);
            Typing.Pump();
            Program.Tell(asked, string.Join(", ", Heard));
        }
    }

    private static readonly (string Name, string Words)[] Texts =
    [
        ("short", "Saves it."), ("long", string.Join(' ', Enumerable.Repeat("words that go on", 20))), ("lines", "One\r\nTwo\r\nThree and more"),
    ];

    /// <summary>The small window with a control's help, for each text: whether it takes the front, and what a key and a press leave of it.</summary>
    public static void AskWindows() => Windows((name, form, on, popup) =>
    {
        Program.Tell($"{name}: shown", $"{popup != 0}, the form in front {Form.ActiveForm == form}");
        Typing.Key(name == "short" ? Shift : (ushort)'A');
        Typing.Pump();
        Program.Tell($"{name}: after a key", $"{Find(form).Count} there, typed '{on.Text}'");
        Typing.MoveOver(form.Handle, 200, 150);
        Clicks.Press();
        Typing.Pump();
        Program.Tell($"{name}: after a press", $"{Find(form).Count} there");
    });

    public static void Pictures(string into) => Windows((name, _, _, popup) =>
    {
        using Bitmap inside = Boxes.Inside(popup);
        inside.Save(Path.Combine(into, $"help-{name}.png"));
    });

    private static List<nint> Find(Form form)
    {
        Shown.Clear();
        EnumWindows(&Each, form.Handle);
        return Shown;
    }

    private static void Windows(Action<string, Form, Control, nint> does)
    {
        using Form form = new() { Text = "Helps", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(260, 200) };
        TextBox on = new() { Bounds = new Rectangle(30, 20, 100, 23) };
        form.Controls.Add(on);
        using HelpProvider help = new();
        form.Show();
        form.Activate();
        Typing.Pump();
        foreach ((string name, string words) in Texts)
        {
            on.Text = string.Empty;
            help.SetHelpString(on, words);
            on.Focus();
            Typing.Key(F1);
            Typing.Pump(20);
            if (Find(form) is [var popup, ..])
            {
                does(name, form, on, popup);
            }
            else
            {
                Program.Tell($"{name}: shown", "none");
            }
            Typing.Key(0x1B);
            Typing.Pump(10);
        }
    }
}
