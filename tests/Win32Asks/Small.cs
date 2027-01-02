using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Small things Windows Forms' own tests hold the system to, each asked by itself: what a control has until it is told otherwise, and what it keeps of what it is told.</summary>
internal static unsafe partial class Small
{
    [LibraryImport("uxtheme")] private static partial uint GetThemeAppProperties();
    [LibraryImport("uxtheme", StringMarshalling = StringMarshalling.Utf16)] private static partial nint OpenThemeData(nint window, string classes);
    [LibraryImport("uxtheme")] private static partial int GetThemeInt(nint theme, int part, int state, int property, int* value);
    [LibraryImport("user32", EntryPoint = "SystemParametersInfoW")] private static partial int SystemParameters(uint action, uint parameter, int* into, uint update);
    [LibraryImport("user32")] private static partial int GetScrollRange(nint window, int bar, int* least, int* most);
    [LibraryImport("dwmapi")] private static partial int DwmGetWindowAttribute(nint window, uint attribute, int* value, uint size);
    [LibraryImport("dwmapi")] private static partial int DwmSetWindowAttribute(nint window, uint attribute, int* value, uint size);

    private static Form form = null!;

    public static void Ask()
    {
        using Form holder = new() { StartPosition = FormStartPosition.Manual, Location = new Point(60, 40), ClientSize = new Size(500, 400) };
        form = holder;
        form.Show();
        Lists();
        Bars();
        Themed();
        Nodes();
        Titled();
        Fonts();
        LongTree();
        Spoken();
        Pointed();
        Helped();
    }

    [LibraryImport("user32")] private static partial int GetCursorPos(POINT* into);
    [LibraryImport("kernel32")] private static partial int SetThreadPreferredUILanguages(uint flags, char* languages, uint* count);

    /// <summary>The languages a thread wants the system's words in.</summary>
    private static void Spoken()
    {
        const uint ByName = 0x8;
        foreach ((string name, uint flags) in new (string, uint)[] { ("de-DE\0fr-FR\0", ByName), ("de-DE\0", ByName), ("no such one\0", ByName), ("\0", ByName), ("\0", 0) })
        {
            fixed (char* languages = name + "\0")
            {
                uint count = 77;
                int answer = SetThreadPreferredUILanguages(flags, languages, &count);
                Program.Tell($"a thread's languages {name.Replace("\0", ";", StringComparison.Ordinal)} by {flags}", $"{answer}, {count}");
            }
        }
        uint none = 77;
        int cleared = SetThreadPreferredUILanguages(0, null, &none);
        Program.Tell("a thread's languages, none", $"{cleared}, {none}");
    }

    /// <summary>The pointer put past each side of all screens.</summary>
    private static void Pointed()
    {
        Rectangle all = SystemInformation.VirtualScreen;
        Point before = Cursor.Position;
        foreach ((string side, int x, int y) in new[] { ("left", all.Left - 50, all.Top + 30), ("top", all.Left + 30, all.Top - 50), ("right", all.Right + 50, all.Top + 30), ("foot", all.Left + 30, all.Bottom + 50), ("both", all.Right + 50, all.Bottom + 50) })
        {
            int answer = SetCursorPos(x, y);
            POINT at;
            GetCursorPos(&at);
            Program.Tell($"the pointer past the {side}", $"{answer}, {(at.X == x ? "as asked" : at.X == all.Left ? "at the left" : at.X >= all.Right - 2 ? "at the right" : $"{at.X}")}, {(at.Y == y ? "as asked" : at.Y == all.Top ? "at the top" : at.Y >= all.Bottom - 2 ? "at the foot" : $"{at.Y}")}");
        }
        Cursor.Position = before;
    }

    /// <summary>The help a window's own accessible object tells of, where the program gave none.</summary>
    private static void Helped()
    {
        foreach (Control control in new Control[] { new Button(), new TextBox(), new Panel() })
        {
            On(control);
            int topic = control.AccessibilityObject.GetHelpTopic(out string? file);
            Program.Tell($"the help of a {control.GetType().Name}", $"{topic}, {(file is null ? "none" : $"'{file}'")}");
        }
    }

    /// <summary>LOGFONTW: nothing but its height and its name.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Described
    {
        public int Height;
        public fixed int Rest[3];
        public long More;
        public fixed char Name[32];
    }

    [LibraryImport("gdi32")] private static partial int GetObjectW(nint handle, int size, void* into);
    [LibraryImport("gdiplus")] private static partial int GdipCreateFontFromLogfontW(nint context, Described* described, nint* font);

    /// <summary>A font made of a description with a name and without: a tip has none of its own, and Windows Forms goes by what is answered then.</summary>
    private static void Fonts()
    {
        using Graphics graphics = form.CreateGraphics();
        nint context = graphics.GetHdc();
        foreach ((string name, int height) in new[] { ("", -12), ("", 12), ("", 0), ("Segoe UI", 0), ("Segoe UI", -12), ("Segoe UI", 12), ("No such face", 12), ("System", 0), ("System", -12), ("No such face", 0), ("No such face", -12) })
        {
            Described asked = new() { Height = height };
            name.AsSpan().CopyTo(new Span<char>(asked.Name, 32));
            nint font = 0;
            Program.Tell($"a font of the name \"{name}\" {height} high", $"{GdipCreateFontFromLogfontW(context, &asked, &font)}, {(font == 0 ? "none" : "one")}");
        }
        graphics.ReleaseHdc(context);
        Described kept = new();
        Program.Tell("the description of no handle", $"{GetObjectW(0, sizeof(Described), &kept)}");
        try
        {
            using Font made = Font.FromHfont(0);
            Program.Tell("a font of no handle", made.Name);
        }
        catch (ArgumentException e)
        {
            Program.Tell("a font of no handle", e.GetType().Name);
        }
    }

    /// <summary>Where a tree says that its nodes lie, scrolled past or not reached yet, and the walk from one that shows to the next.</summary>
    private static void LongTree()
    {
        TreeView tree = On(new TreeView { Size = new Size(200, 97) });
        for (int i = 0; i < 20; i++)
        {
            tree.Nodes.Add($"Node {i}");
        }
        tree.Nodes[3].Nodes.Add("Under it");
        foreach (int top in new[] { 0, 8 })
        {
            tree.TopNode = tree.Nodes[top];
            Program.Tell($"a tree from node {top}: where they lie", string.Join(" | ", tree.Nodes.Cast<TreeNode>().Select(each => $"{each.Index} {each.Bounds.Left},{each.Bounds.Top},{each.Bounds.Right},{each.Bounds.Bottom}")));
            Program.Tell($"a tree from node {top}: one that is folded away", $"{tree.Nodes[3].Nodes[0].Bounds}");
            List<string> gone = [];
            for (TreeNode? at = tree.Nodes[0]; at is not null && gone.Count < 30; at = at.NextVisibleNode)
            {
                gone.Add($"{at.Index}");
            }
            Program.Tell($"a tree from node {top}: the walk down", string.Join(' ', gone));
            gone.Clear();
            for (TreeNode? at = tree.Nodes[19]; at is not null && gone.Count < 30; at = at.PrevVisibleNode)
            {
                gone.Add($"{at.Index}");
            }
            Program.Tell($"a tree from node {top}: the walk up", string.Join(' ', gone));
        }
    }

    private static T On<T>(T control) where T : Control
    {
        form.Controls.Clear();
        form.Controls.Add(control);
        _ = control.Handle;
        return control;
    }

    private static void Lists()
    {
        const uint GetColumnWidth = 0x101D, SetColumnWidth = 0x101E, GetStringWidth = 0x1057, GetExtent = 0x193;
        ListView view = On(new ListView { View = View.Details });
        view.Columns.Add("Heading", 60);
        view.Columns.Add(string.Empty, 60);
        foreach (string filled in new[] { "empty", "with a row" })
        {
            if (filled != "empty")
            {
                view.Items.Add(new ListViewItem(["A cell of some width", "b"]));
            }
            for (int column = 0; column < 2; column++)
            {
                foreach (int asked in new[] { -1, -2, -3, 0, 5 })
                {
                    SendMessageW(view.Handle, SetColumnWidth, column, asked);
                    Program.Tell($"{filled}: column {column} {asked} wide", $"{SendMessageW(view.Handle, GetColumnWidth, column, 0)}");
                }
            }
        }
        foreach (string words in new[] { "A cell of some width", "WWWW", "A longer cell than the one before it" })
        {
            view.Items.Clear();
            view.Items.Add(new ListViewItem([words, words]));
            for (int column = 0; column < 2; column++)
            {
                SendMessageW(view.Handle, SetColumnWidth, column, -1);
                Program.Tell($"'{words}' in column {column}", $"{SendMessageW(view.Handle, GetColumnWidth, column, 0)}, its words {SendMessageW(view.Handle, GetStringWidth, 0, Marshal.StringToHGlobalUni(words))}");
            }
        }
        foreach (bool columns in new[] { false, true })
        {
            ListBox box = On(new ListBox { MultiColumn = columns, HorizontalScrollbar = true });
            string before = $"{SendMessageW(box.Handle, GetExtent, 0, 0)}";
            box.HorizontalExtent = 10;
            Program.Tell($"how far a list box scrolls{(columns ? ", in columns" : string.Empty)}", $"{before}, {SendMessageW(box.Handle, GetExtent, 0, 0)}");
        }
    }

    private static void Bars()
    {
        const int OfItself = 2, Down = 1;
        int least, most;
        nint bar = CreateWindowExW(0, "SCROLLBAR", string.Empty, 0x50000000, 0, 0, 100, 17, form.Handle, 0, 0, 0);
        GetScrollRange(bar, OfItself, &least, &most);
        Program.Tell("a scroll bar's range as it is made", $"{least} to {most}");
        nint window = CreateWindowExW(0, "STATIC", string.Empty, 0x50200000, 0, 0, 100, 100, form.Handle, 0, 0, 0);
        GetScrollRange(window, Down, &least, &most);
        Program.Tell("a window's own", $"{least} to {most}");
        DestroyWindow(bar);
        DestroyWindow(window);
    }

    private static void Themed()
    {
        const uint MouseSpeed = 0x70;
        int speed;
        SystemParameters(MouseSpeed, 0, &speed, 0);
        Program.Tell("what the theme is for", $"{GetThemeAppProperties()}");
        Program.Tell("the mouse has a speed", $"{speed is >= 1 and <= 20}");
        nint theme = OpenThemeData(0, "PROGRESS");
        foreach (int part in new[] { 1, 3, 4, 5 })
        {
            foreach (int property in new[] { 2411, 2412 })
            {
                int value = -1;
                Program.Tell($"a progress bar's part {part}, {property}", $"{GetThemeInt(theme, part, 1, property, &value):X8} {value}");
            }
        }
    }

    private static void Nodes()
    {
        const uint GetItem = 0x113E;
        TreeView tree = On(new TreeView());
        TreeNode node = tree.Nodes.Add("Node");
        (node.SelectedImageIndex, node.ImageIndex) = (2, 1);
        byte* item = stackalloc byte[56];
        foreach (uint mask in new uint[] { 0x10, 0x12, 0x30, 0x14, 0x50, 0x18 })
        {
            // TVITEMW: its mask, the node, its state and the mask of that, its text and the room for it, its two pictures, whether it has nodes, and the program's own.
            new Span<byte>(item, 56).Fill(0x11);
            (*(uint*)item, *(nint*)(item + 8)) = (mask, node.Handle);
            SendMessageW(tree.Handle, GetItem, 0, (nint)item);
            int kept = 0x11111111;
            Program.Tell($"a node asked for {mask:X}", $"picture {Said(*(int*)(item + 36))}, chosen {Said(*(int*)(item + 40))}, nodes {Said(*(int*)(item + 44))}, state {(*(int*)(item + 16) == kept ? "untouched" : "told")}, own {(*(long*)(item + 48) == 0x1111111111111111 ? "untouched" : "told")}");
        }

        static string Said(int value) => value == 0x11111111 ? "untouched" : $"{value}";
    }

    private static void Titled()
    {
        const uint DarkTitle = 20;
        int dark = 7;
        Program.Tell("a title bar dark as it is made", $"{DwmGetWindowAttribute(form.Handle, DarkTitle, &dark, 4) == 0} {dark}");
        int on = 1;
        DwmSetWindowAttribute(form.Handle, DarkTitle, &on, 4);
        Program.Tell("asked to be dark", $"{DwmGetWindowAttribute(form.Handle, DarkTitle, &dark, 4) == 0} {dark}");
    }
}
