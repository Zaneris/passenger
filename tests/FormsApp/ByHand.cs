using System.Runtime.InteropServices;
using System.Text;

namespace FormsApp;

/// <summary>Functions of Windows' called by hand, declared as programs declare them: without the W, in whichever letters came to mind, with a structure of texts.</summary>
internal static class ByHand
{
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr window, int id, uint with, uint key);

    [StructLayout(LayoutKind.Sequential)]
    private struct Placed
    {
        public uint Size, Flags, Show;
        public Point Least, Most;
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPlacement(IntPtr window, ref Placed placed);

    /// <summary>Has a window be large, and come to stand there once it is itself again.</summary>
    public static bool PlaceLarge(IntPtr window, Rectangle normally)
    {
        const uint Large = 3;
        Placed placed = new() { Size = (uint)Marshal.SizeOf<Placed>(), Show = Large, Left = normally.Left, Top = normally.Top, Right = normally.Right, Bottom = normally.Bottom };
        return SetWindowPlacement(window, ref placed);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowPlacement(IntPtr window, ref Placed placed);

    /// <summary>Where a window comes to stand once it is neither large nor small.</summary>
    public static Rectangle NormallyAt(IntPtr window)
    {
        Placed placed = new() { Size = (uint)Marshal.SizeOf<Placed>() };
        GetWindowPlacement(window, ref placed);
        return Rectangle.FromLTRB(placed.Left, placed.Top, placed.Right, placed.Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Flashing
    {
        public uint Size;
        public IntPtr Window;
        public uint How, Times, Every;
    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref Flashing how);

    /// <summary>Until the window is in front, or no more.</summary>
    public static bool Flash(IntPtr window, bool does)
    {
        const uint Stop = 0, AllUntilInFront = 3 | 12;
        Flashing how = new() { Size = (uint)Marshal.SizeOf<Flashing>(), Window = window, How = does ? AllUntilInFront : Stop, Times = uint.MaxValue };
        return FlashWindowEx(ref how);
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(Keys key);

    /// <summary>Whether a key is held this moment, wherever the person is, as programs with keys of their own ask.</summary>
    public static bool IsHeld(Keys key) => GetAsyncKeyState(key) < 0;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr window);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    /// <summary>Types into its own window, and again once that is hidden, as a program does that means another's.</summary>
    public static void TypesAway()
    {
        using Form form = new();
        TextBox box = new();
        form.Controls.Add(box);
        form.Show();
        form.Activate();
        Application.DoEvents();
        SendKeys.SendWait("a");
        Program.Say($"typed {box.Text}");
        form.Hide();
        Application.DoEvents();
        SendKeys.SendWait("b{ENTER}");
        SendKeys.SendWait("c");
        form.Show();
        form.Activate();
        Application.DoEvents();
        Program.Say($"goes on with {box.Text}");
    }

    /// <summary>Asks twice each for something the system gives less of, and for something that is nothing here.</summary>
    public static void GetsLess()
    {
        using Form form = new();
        for (int i = 0; i < 2; i++)
        {
            AddClipboardFormatListener(form.Handle);
            AllocConsole();
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll")]
    private static extern int GetWindowText(nint window, StringBuilder into, int most);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool SetWindowText(nint window, string text);

    [DllImport("user32.dll", EntryPoint = "SetWindowTextA")]
    private static extern bool SetByName(nint window, [MarshalAs(UnmanagedType.LPStr)] string text);

    [DllImport("user32.dll")]
    private static extern nint FindWindow(string? className, string title);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(nint window, int which);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int GetClassName(nint window, char[] into, int most);

    [DllImport("msvcrt.dll")]
    private static extern int memcmp(byte[] one, byte[] other, nint size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Auto)]
    private static extern int SetWindowTheme(nint window, string name, string? part);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(nint monitor, ref Screen into);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint otherwise);

    [StructLayout(LayoutKind.Sequential)]
    private struct Screen
    {
        public int Size;
        public int Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Shown
    {
        public IntPtr Icon;
        public int At;
        public uint How;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string Name;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string Kind;
    }

    [DllImport("shell32.dll")]
    private static extern IntPtr SHGetFileInfo(IntPtr path, uint attributes, ref Shown into, uint size, uint what);

    [DllImport("advapi32.dll")]
    private static extern int RegEnumKeyEx(IntPtr key, uint index, StringBuilder name, ref uint nameRoom, IntPtr reserved, IntPtr lpClass, IntPtr lpcbClass, out long written);

    [DllImport("advapi32.dll")]
    private static extern int RegEnumValue(IntPtr key, uint index, StringBuilder name, ref uint nameRoom, IntPtr reserved, IntPtr type, IntPtr data, ref uint dataRoom);

    /// <summary>Texts that .NET turns beside one at an address, which the program takes apart itself or has none for.</summary>
    private static void RunMixed()
    {
        const string Own = @"Software\FormsApp by hand", Word = "Grüße";
        const uint ByName = 0x210;
        using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Own))
        {
            key.CreateSubKey(Word).Dispose();
            key.SetValue("Größe", Word);
            // A name that fills its room but for the end.
            StringBuilder name = new(Word.Length + 1);
            uint room = (uint)name.Capacity, dataRoom = 20;
            int told = RegEnumKeyEx(key.Handle.DangerousGetHandle(), 0, name, ref room, 0, 0, 0, out _);
            Program.Say($"a key {told} {name} of {room}");
            IntPtr data = Marshal.AllocHGlobal((int)dataRoom);
            room = (uint)name.Capacity;
            told = RegEnumValue(key.Handle.DangerousGetHandle(), 0, name, ref room, 0, 0, data, ref dataRoom);
            byte[] bytes = new byte[dataRoom];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            Marshal.FreeHGlobal(data);
            Program.Say($"a value {told} {name} of {room}, in bytes {Encoding.Latin1.GetString(bytes).TrimEnd('\0')} of {dataRoom}");
        }
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Own);
        IntPtr path = Marshal.StringToHGlobalAnsi($"{Word}.zzz");
        Shown shown = default;
        SHGetFileInfo(path, 0, ref shown, (uint)Marshal.SizeOf<Shown>(), ByName);
        Marshal.FreeHGlobal(path);
        Program.Say($"a file {shown.Name}");
    }

    public static void Run()
    {
        using Form form = new() { Text = "Grüße 你好" };
        nint window = form.Handle;
        StringBuilder text = new(50);
        Program.Say($"{GetWindowText(window, text, text.Capacity)} letters: {text}");
        SetWindowText(window, "Größe");
        Program.Say($"named {form.Text}, found {FindWindow(null, "Größe") == window}");
        SetByName(window, "Ärger");
        Program.Say($"named {form.Text}, style {GetWindowLong(window, -16) != 0}");
        int none = GetWindowLong(0x1234, -16), why = Marshal.GetLastWin32Error();
        bool isMessage = RegisterWindowMessage("FormsApp") >= 0xC000;
        Program.Say($"no window {none} as {why}, a message {isMessage} as {Marshal.GetLastWin32Error()}");
        Program.Say($"compared {memcmp([1, 2], [1, 3], 2) < 0} {memcmp([1, 2], [1, 3], 1)}");
        char[] kind = new char[100];
        int length = GetClassName(window, kind, kind.Length);
        Program.Say($"of a class {new string(kind, 0, length).StartsWith("WindowsForms", StringComparison.Ordinal)}, themed {SetWindowTheme(window, "Explorer", null)}");
        Screen screen = new() { Size = Marshal.SizeOf<Screen>() };
        Program.Say($"screen {GetMonitorInfo(MonitorFromWindow(window, 2), ref screen)} {screen.Device.StartsWith(@"\\.\", StringComparison.Ordinal)} {screen.Right > screen.Left}");
        RunMixed();
    }
}
