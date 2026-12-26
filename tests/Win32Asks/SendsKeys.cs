using System.Runtime.InteropServices;
using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What a program types into its own windows (SendKeys): what the control with the keys hears, and what comes of it, by letters, keys with names, and those held with
/// others.</summary>
internal static unsafe partial class SendsKeys
{
    [LibraryImport("user32", SetLastError = true)] private static partial nint SetWindowsHookExW(int kind, nint procedure, nint module, uint thread);

    [LibraryImport("user32")] private static partial nint CallNextHookEx(nint hook, int code, nint w, nint l);

    [LibraryImport("user32")] private static partial int UnhookWindowsHookEx(nint hook);

    [LibraryImport("kernel32")] private static partial nint GetModuleHandleW(nint name);

    [LibraryImport("user32")] private static partial uint OemKeyScan(ushort letter);

    [UnmanagedCallersOnly]
    private static nint Plays(int code, nint w, nint l) => CallNextHookEx(0, code, w, l);

    public static void Ask()
    {
        foreach (int kind in new[] { 0, 1 })
        {
            nint hook = SetWindowsHookExW(kind, (nint)(delegate* unmanaged<int, nint, nint, nint>)&Plays, GetModuleHandleW(0), 0);
            int error = Marshal.GetLastPInvokeError();
            Program.Tell($"a hook of kind {kind}, which SendKeys tries first", hook == 0 ? $"refused, {error}" : "taken");
            _ = hook == 0 ? 0 : UnhookWindowsHookEx(hook);
        }
        Program.Tell("the places of the keys that type each letter", string.Join(' ', Enumerable.Range(1, 126).Select(letter => $"{OemKeyScan((ushort)letter):X}")));
        using Form form = new() { Text = "Sends", StartPosition = FormStartPosition.Manual, Location = new Point(200, 120), ClientSize = new Size(400, 260), TopMost = true };
        MenuStrip menu = new() { Name = "menu" };
        ToolStripMenuItem file = new("&File"), open = new("&Open");
        file.DropDownItems.Add(open);
        menu.Items.Add(file);
        TextBox text = new() { Name = "text", Bounds = new Rectangle(10, 40, 150, 23) }, lines = new() { Name = "lines", Multiline = true, AcceptsReturn = true, Bounds = new Rectangle(10, 80, 150, 80) };
        Ears ears = new() { Name = "ears", Bounds = new Rectangle(200, 40, 80, 40) };
        Button agrees = new() { Name = "agrees", Text = "OK", Bounds = new Rectangle(10, 200, 75, 25) };
        ContextMenuStrip more = new();
        more.Items.Add("&More");
        text.ContextMenuStrip = more;
        form.Controls.AddRange([text, lines, ears, agrees, menu]);
        (form.AcceptButton, form.MainMenuStrip) = (agrees, menu);
        foreach (Control each in new Control[] { text, lines, ears, agrees })
        {
            Hears(each);
        }
        text.TextChanged += (_, _) => Log.Add($"text:{text.Text}");
        more.Opened += (_, _) => Log.Add("opens:more");
        more.Closed += (_, _) => Log.Add("closes:more");
        open.Click += (_, _) => Log.Add("does:open");
        form.FormClosing += (_, told) => Log.Add($"closing:{told.CloseReason}");
        form.Show();
        form.Activate();
        On(text, () => $"'{text.Text}' {text.SelectionStart}+{text.SelectionLength} '{lines.Text.ReplaceLineEndings("|")}' keys {form.ActiveControl?.Name}");
        Sent("letters", "ab");
        Sent("a capital, and one with Shift", "C+d");
        Sent("letters no key has", "\u00E9\u20AC");
        Sent("signs that mean something", "{+}{%}{(}{{}");
        Sent("Home, and Right twice", "{HOME}{RIGHT 2}");
        Sent("Shift held over two", "+({RIGHT}{RIGHT})");
        Sent("Backspace thrice", "{BS 3}");
        Sent("Control with a letter", "^a");
        Sent("Delete", "{DEL}");
        Sent("Shift and F10", "+{F10}");
        Sent("Escape", "{ESC}");
        Sent("Enter", "{ENTER}");
        text.Focus();
        Sent("Tab", "{TAB}");
        Sent("letters and Enter in lines", "one~two");
        ears.Focus();
        Sent("Control with C", "^c");
        Sent("Control, Shift and a key with a name", "^+{END}");
        Sent("F5", "{F5}");
        Sent("the menu by Alt", "%f");
        Sent("its letter", "o");
        text.Focus();
        InLoop(form, text);
    }

    private static void Sent(string asked, string keys) => Step($"{asked} ({keys})", () => SendKeys.SendWait(keys));

    /// <summary>Keys sent and not waited for, which only a program in its loop may. The last of all: as the loop ends Windows Forms takes the thread's windows with it.</summary>
    private static void InLoop(Form form, TextBox text)
    {
        using System.Windows.Forms.Timer ends = new() { Interval = 1000 };
        ends.Tick += (_, _) =>
        {
            ends.Stop();
            Program.Tell("text: sent and not waited for (later)", $"'{text.Text}': {string.Join(' ', Log)}");
            Log.Clear();
            SendKeys.Send("%{F4}");
        };
        Log.Clear();
        text.BeginInvoke(() =>
        {
            SendKeys.Send("later");
            ends.Start();
        });
        Application.Run(form);
        Program.Tell("text: Alt and F4 sent (%{F4})", string.Join(' ', Log));
    }

    /// <summary>A control that takes the keys and does nothing with them, so nothing is put on the clipboard.</summary>
    private sealed class Ears : Control
    {
        public Ears() => SetStyle(ControlStyles.Selectable, true);

        protected override bool IsInputKey(System.Windows.Forms.Keys keyData) => true;
    }
}
