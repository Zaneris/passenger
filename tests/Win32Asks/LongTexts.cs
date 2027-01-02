using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Which controls keep a text of more letters than a window of Windows' holds, given before their window is made and after: what they say it is, how long the window says it is, and whether it ends as it was given.</summary>
internal static unsafe class LongTexts
{
    private const uint GetLength = 0xE;

    private static readonly int[] Lengths = [1000, 32767, 32768, 65533, 65534, 65535, 65536, 65537, 131072, 300000];

    public static void Ask()
    {
        foreach ((string name, Func<Control> makes) in new (string, Func<Control>)[]
        {
            ("a control", () => new Control()), ("a panel", () => new Panel()), ("a user control", () => new UserControl()), ("a tab page", () => new TabPage()), ("a form", () => new Form()), ("a button", () => new Button()), ("a check box", () => new CheckBox()),
            ("a system's button", () => new Button { FlatStyle = FlatStyle.System }), ("a label", () => new Label()), ("a system's label", () => new Label { FlatStyle = FlatStyle.System }), ("a link", () => new LinkLabel()), ("a group", () => new GroupBox()), ("a list view", () => new ListView()),
            ("a text box", () => new TextBox()), ("a text box of lines", () => new TextBox { Multiline = true }), ("a rich text box", () => new RichTextBox()), ("a combo box", () => new ComboBox()), ("a masked box", () => new MaskedTextBox()),
        })
        {
            foreach (int length in Lengths)
            {
                string text = new string('a', length - 1) + "z";
                using (Control before = makes())
                {
                    before.Text = text;
                    Tell($"{name}, {length} given before", before, text);
                }
                using Control after = makes();
                after.Text = "short";
                _ = after.Handle;
                after.Text = text;
                Tell($"{name}, {length} given after", after, text);
            }
        }
        foreach (string kind in new[] { "STATIC", "BUTTON" })
        {
            foreach (int length in Lengths)
            {
                string text = new string('a', length - 1) + "z";
                nint window = CreateWindowExW(0, kind, "short", 0, 0, 0, 50, 50, 0, 0, 0, 0);
                int answered = SetWindowTextW(window, text);
                Program.Tell($"{kind} itself, {length}", $"{answered} {GetWindowTextLengthW(window)}");
                DestroyWindow(window);
            }
        }
    }

    private static void Tell(string asked, Control control, string text)
    {
        nint handle = control.Handle;
        string told = control.Text;
        Program.Tell(asked, $"{told.Length} {(told == text ? "as given" : told.Length == 0 ? "none" : told == "short" ? "as before" : "another")}, window {SendMessageW(handle, GetLength, 0, 0)} {GetWindowTextLengthW(handle)}");
    }
}
