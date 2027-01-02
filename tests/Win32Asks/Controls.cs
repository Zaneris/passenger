using System.Drawing.Imaging;
using System.Reflection;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>The system's own controls, made as Windows Forms makes them: how large each part of one is and where it lies.</summary>
internal static unsafe class Controls
{
    private static readonly Font Body = new("Segoe UI", 9);

    public static void Ask()
    {
        using Form form = new() { ClientSize = new Size(900, 700), Font = Body, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), ShowInTaskbar = false };
        Lists(form);
        Combos(form);
        Tabs(form);
        Views(form);
        Trees(form);
        Others(form);
        Edits(form);
        SmallIcons(form);
        Groups(form);
        Fonts(form);
        Redraws(form);
        Written();
        form.Show();
        Painted(form);
        Upright(form);
    }

    private static T On<T>(Form form, T control, int width, int height) where T : Control
    {
        control.Bounds = new Rectangle(0, 0, width, height);
        form.Controls.Add(control);
        _ = control.Handle;
        return control;
    }

    private static string Children(Control control)
    {
        List<string> found = [];
        for (nint child = GetWindow(control.Handle, 5); child != 0; child = GetWindow(child, 2))
        {
            RECT area;
            GetWindowRect(child, &area);
            MapWindowPoints(0, control.Handle, (POINT*)&area, 2);
            found.Add($"{Windows.ClassOf(child)} {area} style {GetWindowLongPtrW(child, -16):X} {GetWindowLongPtrW(child, -20):X}");
        }
        return string.Join("; ", found);
    }

    private static void Lists(Form form)
    {
        ListBox list = On(form, new ListBox(), 120, 100);
        list.Items.AddRange(["One", "Two", "Three"]);
        Program.Tell("list", $"{list.Size} client {list.ClientSize} item {list.ItemHeight} {list.GetItemRectangle(1)}");
        for (int i = 0; i < 10; i++) { list.Items.Add($"Item {i}"); }
        Program.Tell("list with more than fits", $"client {list.ClientSize} last {list.GetItemRectangle(12)} top {list.TopIndex} preferred {list.PreferredHeight}");
        list.TopIndex = 9;
        Program.Tell("list scrolled past its end", $"top {list.TopIndex} {list.GetItemRectangle(9)}");
        ListBox columns = On(form, new ListBox { MultiColumn = true, ColumnWidth = 50 }, 180, 70);
        for (int i = 0; i < 12; i++) { columns.Items.Add($"{i}"); }
        Program.Tell("list of columns", $"{columns.Size} client {columns.ClientSize} {columns.GetItemRectangle(3)} {columns.GetItemRectangle(4)} {columns.GetItemRectangle(9)}");
        ListBox whole = On(form, new ListBox { IntegralHeight = false, ScrollAlwaysVisible = true, BorderStyle = BorderStyle.FixedSingle }, 120, 61);
        Program.Tell("list cut, its bar always there", $"{whole.Size} client {whole.ClientSize}");
        CheckedListBox check = On(form, new CheckedListBox(), 120, 94);
        check.Items.AddRange(["One", "Two"]);
        Program.Tell("checked list", $"{check.Size} client {check.ClientSize} item {check.ItemHeight} {check.GetItemRectangle(1)}");
        form.Controls.Clear();
    }

    private static void Combos(Form form)
    {
        foreach (ComboBoxStyle style in Enum.GetValues<ComboBoxStyle>())
        {
            ComboBox combo = On(form, new ComboBox { DropDownStyle = style }, 121, style == ComboBoxStyle.Simple ? 120 : 23);
            combo.Items.AddRange(["One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine"]);
            Program.Tell($"combo {style}", $"{combo.Size} client {combo.ClientSize} item {combo.ItemHeight} children {Children(combo)}");
            combo.SelectedIndex = 1;
            Program.Tell($"combo {style} chosen", $"{combo.Text} {combo.SelectedIndex}");
        }
        ComboBox drawn = On(form, new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 20 }, 121, 23);
        Program.Tell("combo drawn by its owner", $"{drawn.Size} item {drawn.ItemHeight}");
        ComboBox flat = On(form, new ComboBox { FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 14) }, 121, 23);
        Program.Tell("combo large and flat", $"{flat.Size} children {Children(flat)}");
        form.Controls.Clear();
    }

    private static void Tabs(Form form)
    {
        foreach ((string name, Action<TabControl> set) in new (string, Action<TabControl>)[]
        {
            ("plain", _ => { }), ("at the bottom", t => t.Alignment = TabAlignment.Bottom), ("at the left", t => t.Alignment = TabAlignment.Left), ("buttons", t => t.Appearance = TabAppearance.Buttons),
            ("flat buttons", t => t.Appearance = TabAppearance.FlatButtons), ("fixed", t => { t.SizeMode = TabSizeMode.Fixed; t.ItemSize = new Size(60, 30); }), ("padded", t => t.Padding = new Point(12, 6)),
            ("many lines", t => { t.Multiline = true; t.Width = 120; }), ("too narrow", t => t.Width = 100), ("pictured", t => { t.ImageList = Images(16); foreach (TabPage page in t.TabPages) { page.ImageIndex = 0; } }),
        })
        {
            TabControl tabs = On(form, new TabControl(), 240, 120);
            tabs.TabPages.AddRange([new TabPage("First"), new TabPage("The second"), new TabPage("Third")]);
            set(tabs);
            Program.Tell($"tabs {name}", $"{string.Join(" ", Enumerable.Range(0, 3).Select(tabs.GetTabRect))} shown {tabs.DisplayRectangle} rows {tabs.RowCount} page {tabs.TabPages[0].Bounds}");
        }
        TabControl none = On(form, new TabControl(), 200, 100);
        Program.Tell("tabs, none of them", $"shown {none.DisplayRectangle}");
        form.Controls.Clear();
    }

    internal static ImageList Images(int side)
    {
        ImageList images = new() { ImageSize = new Size(side, side), ColorDepth = ColorDepth.Depth32Bit };
        Bitmap picture = new(side, side);
        using (Graphics g = Graphics.FromImage(picture)) { g.Clear(Color.Crimson); }
        images.Images.Add("one", picture);
        return images;
    }

    private static void Views(Form form)
    {
        foreach (View view in Enum.GetValues<View>())
        {
            foreach (bool pictured in (bool[])[false, true])
            {
                ListView list = On(form, new ListView { View = view }, 260, 160);
                if (pictured) { (list.SmallImageList, list.LargeImageList) = (Images(16), Images(32)); }
                list.Columns.Add("Name", 90);
                list.Columns.Add("Size", 60, HorizontalAlignment.Right);
                for (int i = 0; i < 6; i++) { list.Items.Add(new ListViewItem([i == 1 ? "A longer name" : $"Item {i}", $"{i * 10}"], pictured ? 0 : -1)); }
                Program.Tell($"list view {view}{(pictured ? " pictured" : "")}", $"client {list.ClientSize} " + string.Join(" ", Enumerable.Range(0, 6).Select(i => $"[{list.GetItemRect(i)} icon {list.GetItemRect(i, ItemBoundsPortion.Icon)} label {list.GetItemRect(i, ItemBoundsPortion.Label)}]")));
            }
        }
        foreach (int high in new[] { 12, 16, 18, 20, 22, 24, 26, 28, 30, 32, 36, 45, 60 })
        {
            foreach (TickStyle ticks in Enum.GetValues<TickStyle>())
            {
                TrackBar slider = On(form, new TrackBar { AutoSize = false, TickStyle = ticks, Maximum = 10, Value = 3 }, 160, high);
                RECT thumb, channel;
                SendMessageW(slider.Handle, 0x419, 0, (nint)(&thumb));
                SendMessageW(slider.Handle, 0x41A, 0, (nint)(&channel));
                Program.Tell($"slider {high} high, ticks {ticks}", $"thumb {thumb.Left},{thumb.Top} {thumb.Right - thumb.Left}x{thumb.Bottom - thumb.Top} channel {channel.Left},{channel.Top} {channel.Right - channel.Left}x{channel.Bottom - channel.Top}");
            }
        }
        ListView grouped = On(form, new ListView { View = View.Details, CheckBoxes = true, GridLines = true, FullRowSelect = true }, 260, 160);
        grouped.Columns.Add("Name", 90);
        for (int i = 0; i < 3; i++) { grouped.Items.Add($"Item {i}"); }
        Program.Tell("list view with check boxes", $"{grouped.GetItemRect(0)} icon {grouped.GetItemRect(0, ItemBoundsPortion.Icon)} label {grouped.GetItemRect(0, ItemBoundsPortion.Label)}");
        form.Controls.Clear();
    }

    /// <summary>Small icons stand in cells whose width comes from their words: lists of different ones, made before and after their
    /// window is.</summary>
    private static void SmallIcons(Form form)
    {
        foreach (string[] words in new string[][] { ["a"], ["a", "b", "c"], ["Item 0", "Item 1"], ["Item 0", "A longer name", "Item 2"], ["A longer name", "Item 0", "Item 2"], ["A very much longer name than that", "a", "b"], ["Alpha", "Beta", "Gamma", "Delta", "Epsilon"] })
        {
            foreach (bool made in (bool[])[false, true])
            {
                foreach (int side in (int[])[0, 16, 32])
                {
                    ListView list = new() { View = View.SmallIcon, Bounds = new Rectangle(0, 0, 400, 160) };
                    list.SmallImageList = side > 0 ? Images(side) : null;
                    Fill(made ? null : list);
                    On(form, list, 400, 160);
                    Fill(made ? list : null);
                    Program.Tell($"small icons {string.Join("|", words)} {(made ? "after" : "before")} {side}", string.Join(" ", Enumerable.Range(0, words.Length).Select(i => list.GetItemRect(i))));
                }
            }

            void Fill(ListView? list)
            {
                foreach (string word in words) { list?.Items.Add(new ListViewItem(word, 0)); }
            }
        }
        form.Controls.Clear();
    }

    private static void Groups(Form form)
    {
        foreach (View view in (View[])[View.Details, View.LargeIcon, View.Tile])
        {
            ListView list = On(form, new ListView { View = view }, 260, 260);
            list.Columns.Add("Name", 90);
            list.Groups.Add(new ListViewGroup("First group"));
            list.Groups.Add(new ListViewGroup("Second"));
            for (int i = 0; i < 5; i++) { list.Items.Add(new ListViewItem($"Item {i}", list.Groups[i % 2])); }
            list.Items.Add("Alone");
            Program.Tell($"groups {view}", string.Join(" ", Enumerable.Range(0, 6).Select(i => list.GetItemRect(i))) + $" client {list.ClientSize}");
        }
        form.Controls.Clear();
    }

    /// <summary>The sizes other fonts give.</summary>
    private static void Fonts(Form form)
    {
        foreach (Font font in new Font[] { new("Microsoft Sans Serif", 8.25f), new("Segoe UI", 12), new("Tahoma", 8.25f), new("Arial", 16, FontStyle.Bold) })
        {
            MonthCalendar month = On(form, new MonthCalendar { Font = font }, 227, 162);
            TabControl tabs = On(form, new TabControl { Font = font }, 240, 120);
            tabs.TabPages.AddRange([new TabPage("First"), new TabPage("The second"), new TabPage("i")]);
            ListView list = On(form, new ListView { Font = font, View = View.Details }, 260, 160);
            list.Columns.Add("Name", 90);
            list.Items.Add("Item");
            ListView icons = On(form, new ListView { Font = font }, 260, 160);
            icons.Items.Add("Item");
            icons.Items.Add("Item two");
            ListView cells = On(form, new ListView { Font = font, View = View.List }, 260, 160);
            cells.Items.Add("Item");
            ListView tiles = On(form, new ListView { Font = font, View = View.Tile }, 260, 160);
            tiles.Items.Add("Item");
            TreeView tree = On(form, new TreeView { Font = font }, 160, 120);
            tree.Nodes.Add("Root");
            ComboBox combo = On(form, new ComboBox { Font = font }, 121, 23);
            ComboBox chosen = On(form, new ComboBox { Font = font, DropDownStyle = ComboBoxStyle.DropDownList }, 121, 23);
            TrackBar track = On(form, new TrackBar { Font = font }, 121, 45);
            Program.Tell($"font {font.Name} {font.Size}", $"height {font.Height} month {month.SingleMonthSize} {month.Size} tabs {tabs.GetTabRect(0)} {tabs.GetTabRect(1)} {tabs.GetTabRect(2)} details {list.GetItemRect(0)} icons {icons.GetItemRect(0)} {icons.GetItemRect(1)} list {cells.GetItemRect(0)} tile {tiles.GetItemRect(0)} tree {tree.ItemHeight} {tree.Nodes[0].Bounds} combo {combo.Height} {combo.ItemHeight} {Children(combo)} {chosen.Height} {chosen.ItemHeight} track {track.Size}");
            form.Controls.Clear();
        }
        foreach (int side in (int[])[16, 24, 32])
        {
            TabControl tabs = On(form, new TabControl { ImageList = Images(side) }, 240, 120);
            tabs.TabPages.Add(new TabPage("First") { ImageIndex = 0 });
            TreeView tree = On(form, new TreeView { ImageList = Images(side) }, 160, 120);
            tree.Nodes.Add("Root");
            ListView list = On(form, new ListView { SmallImageList = Images(side), View = View.Details }, 260, 160);
            list.Columns.Add("Name", 90);
            list.Items.Add("Item", 0);
            Program.Tell($"pictures of {side}", $"tab {tabs.GetTabRect(0)} tree {tree.ItemHeight} {tree.Nodes[0].Bounds} details {list.GetItemRect(0)} {list.GetItemRect(0, ItemBoundsPortion.Label)}");
            form.Controls.Clear();
        }
    }

    /// <summary>What WM_SETREDRAW makes of each class's style.</summary>
    private static void Redraws(Form form)
    {
        foreach (Control control in new Control[] { new ListBox(), new ComboBox(), new TextBox(), new RichTextBox(), new TreeView(), new ListView(), new TabControl(), new Panel(), new ProgressBar(), new MonthCalendar(), new Button { FlatStyle = FlatStyle.System } })
        {
            On(form, control, 120, 60);
            nint before = GetWindowLongPtrW(control.Handle, -16);
            SendMessageW(control.Handle, 0xB, 0, 0);
            nint off = GetWindowLongPtrW(control.Handle, -16);
            SendMessageW(control.Handle, 0xB, 1, 0);
            Program.Tell($"redraw {control.GetType().Name}", $"{before:X} {off:X} {GetWindowLongPtrW(control.Handle, -16):X}");
        }
        form.Controls.Clear();
    }

    /// <summary>Where a list view's items stand once it has drawn itself, which moves some.</summary>
    private static void Painted(Form form)
    {
        foreach ((string face, float size) in ((string, float)[])[("Segoe UI", 9), ("Microsoft Sans Serif", 8.25f), ("Segoe UI", 12), ("Arial", 16)])
        {
            foreach (View view in (View[])[View.SmallIcon, View.List, View.Tile, View.LargeIcon])
            {
                foreach (int side in (int[])[0, 16, 32])
                {
                    foreach (string words in (string[])["a|b|c", "Item 0|A longer name|Item 2|Item 3", "A very much longer name than that|a|b"])
                    {
                        using Font font = new(face, size);
                        using ListView list = new() { View = view, Font = font, Bounds = new Rectangle(0, 0, 400, 160) };
                        (list.SmallImageList, list.LargeImageList) = side > 0 ? (Images(side), Images(side)) : (null, null);
                        list.Items.AddRange([.. words.Split('|').Select(word => new ListViewItem(word) { ImageIndex = side > 0 ? 0 : -1 })]);
                        form.Controls.Add(list);
                        for (int i = 0; i < 3; i++) { Application.DoEvents(); }
                        Program.Tell($"painted {face} {size} {view} {side} {words}", string.Join(" ", list.Items.Cast<ListViewItem>().Select(item => $"{item.Bounds.X},{item.Bounds.Y},{item.Bounds.Width},{item.Bounds.Height}")));
                        form.Controls.Clear();
                    }
                }
            }
        }
    }

    /// <summary>How long upright tabs are for their words.</summary>
    private static void Upright(Form form)
    {
        using TabControl tabs = new() { Alignment = TabAlignment.Left, Multiline = true, Bounds = new Rectangle(0, 0, 300, 900) };
        using TabControl across = new() { Bounds = new Rectangle(0, 0, 900, 100) };
        string[] words = ["First", "Second", "Third", "General", "Settings", "Display", "Advanced options", "About", "WWWW", "iiii", "Connection", "Users"];
        tabs.TabPages.AddRange([.. words.Select(word => new TabPage(word))]);
        across.TabPages.AddRange([.. words.Select(word => new TabPage(word))]);
        form.Controls.AddRange([tabs, across]);
        Program.Tell("upright tabs", string.Join(" ", words.Select((word, i) => $"{word}:{tabs.GetTabRect(i).Height}/{across.GetTabRect(i).Width}")));
        form.Controls.Clear();
    }

    /// <summary>An image list's pictures as the system writes them for a form's resources.</summary>
    private static void Written()
    {
        foreach (ColorDepth depth in (ColorDepth[])[ColorDepth.Depth32Bit, ColorDepth.Depth24Bit, ColorDepth.Depth16Bit, ColorDepth.Depth8Bit, ColorDepth.Depth4Bit])
        {
            using ImageList images = new() { ImageSize = new Size(4, 3), ColorDepth = depth, TransparentColor = Color.Magenta };
            using Bitmap picture = new(4, 3);
            picture.SetPixel(0, 0, Color.Red);
            picture.SetPixel(1, 0, Color.Lime);
            picture.SetPixel(2, 1, Color.Blue);
            picture.SetPixel(3, 2, Color.FromArgb(128, 10, 20, 30));
            images.Images.Add(picture);
            using Bitmap white = new(4, 3);
            using (Graphics g = Graphics.FromImage(white)) { g.Clear(Color.White); }
            images.Images.Add(white);
            byte[] data = (byte[])typeof(ImageListStreamer).GetMethod("Serialize", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(images.ImageStream, null)!;
            Program.Tell($"image list {depth}", Convert.ToHexString(data));
            using ImageList read = new() { ImageStream = (ImageListStreamer)Activator.CreateInstance(typeof(ImageListStreamer), BindingFlags.NonPublic | BindingFlags.Instance, null, [data], null)! };
            Program.Tell($"image list read {depth}", $"{read.ImageSize} {read.ColorDepth} {string.Join(" ", read.Images.Cast<Bitmap>().Select(image => string.Concat(Enumerable.Range(0, 12).Select(at => image.GetPixel(at % 4, at / 4).ToArgb().ToString("X8")))))}");
        }
    }

    private static void Trees(Form form)
    {
        foreach (bool pictured in (bool[])[false, true])
        {
            TreeView tree = On(form, new TreeView { ImageList = pictured ? Images(16) : null }, 160, 120);
            TreeNode root = new("Root", [new TreeNode("Child"), new TreeNode("Another child", [new TreeNode("Grandchild")])]);
            tree.Nodes.AddRange([root, new TreeNode("Second")]);
            root.Expand();
            Program.Tell($"tree{(pictured ? " pictured" : "")}", $"item {tree.ItemHeight} indent {tree.Indent} {root.Bounds} {root.Nodes[0].Bounds} {root.Nodes[1].Bounds} {tree.Nodes[1].Bounds} seen {tree.VisibleCount}");
        }
        form.Controls.Clear();
    }

    private static void Others(Form form)
    {
        MonthCalendar month = On(form, new MonthCalendar { SelectionStart = new DateTime(2024, 2, 14), TodayDate = new DateTime(2024, 2, 10) }, 227, 162);
        Program.Tell("month", $"{month.Size} one {month.SingleMonthSize}");
        DateTimePicker date = On(form, new DateTimePicker { Value = new DateTime(2024, 2, 14) }, 200, 23);
        Program.Tell("date", $"{date.Size} preferred {date.PreferredHeight}");
        foreach (Orientation way in Enum.GetValues<Orientation>())
        {
            TrackBar track = On(form, new TrackBar { Orientation = way, Maximum = 10, Value = 3 }, 200, 45);
            RECT thumb, channel;
            SendMessageW(track.Handle, 0x419, 0, (nint)(&thumb));
            SendMessageW(track.Handle, 0x41A, 0, (nint)(&channel));
            Program.Tell($"track {way}", $"{track.Size} thumb {thumb} channel {channel} ticks {SendMessageW(track.Handle, 0x410, 0, 0)} " + string.Join(" ", Enumerable.Range(0, 9).Select(i => SendMessageW(track.Handle, 0x40F, i, 0))));
        }
        NumericUpDown number = On(form, new NumericUpDown(), 120, 23);
        Program.Tell("number", $"{number.Size} {string.Join(" ", number.Controls.Cast<Control>().Select(c => c.Bounds))}");
        Button button = On(form, new Button { Text = "System", FlatStyle = FlatStyle.System }, 75, 23);
        Program.Tell("button of the system's", $"{Windows.ClassOf(button.Handle).Split('.')[1]} {GetWindowLongPtrW(button.Handle, -16):X} preferred {button.GetPreferredSize(Size.Empty)}");
        CheckBox check = On(form, new CheckBox { Text = "System", FlatStyle = FlatStyle.System, AutoSize = true }, 75, 23);
        Program.Tell("check box of the system's", $"{Windows.ClassOf(check.Handle).Split('.')[1]} {GetWindowLongPtrW(check.Handle, -16):X} {check.Size}");
        HScrollBar bar = On(form, new HScrollBar(), 120, 17);
        Program.Tell("scroll bar", $"{Windows.ClassOf(bar.Handle).Split('.')[1]} {GetWindowLongPtrW(bar.Handle, -16):X} {bar.Size}");
        form.Controls.Clear();
    }

    private static void Edits(Form form)
    {
        TextBox one = On(form, new TextBox { Text = "The quick brown fox" }, 100, 23);
        Program.Tell("text box", $"{one.Size} client {one.ClientSize} places {string.Join(" ", new[] { 0, 1, 4, 10 }.Select(one.GetPositionFromCharIndex))} margins {SendMessageW(one.Handle, 0xD4, 0, 0):X} lines {SendMessageW(one.Handle, 0xBA, 0, 0)}");
        TextBox many = On(form, new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Text = "The quick brown fox jumps over the lazy dog\r\nand back" }, 120, 60);
        Program.Tell("text box of lines", $"client {many.ClientSize} lines {SendMessageW(many.Handle, 0xBA, 0, 0)} " + string.Join(" ", Enumerable.Range(0, 5).Select(i => $"{SendMessageW(many.Handle, 0xBB, i, 0)}:{many.GetPositionFromCharIndex((int)SendMessageW(many.Handle, 0xBB, i, 0))}")));
        Program.Tell("text box of lines, its lines from its characters", string.Join(" ", new[] { 0, 10, 20, 30, 44, 50 }.Select(i => many.GetLineFromCharIndex(i))));
        many.Select(4, 5);
        Program.Tell("text box's choice", $"{many.SelectionStart} {many.SelectionLength} '{many.SelectedText}'");
        many.SelectedText = "slow";
        Program.Tell("text box's choice replaced", $"'{many.Text}' {many.SelectionStart} {many.SelectionLength} undo {many.CanUndo} changed {many.Modified}");
        RichTextBox rich = On(form, new RichTextBox { Text = "One\nTwo lines" }, 120, 60);
        Program.Tell("rich text box", $"client {rich.ClientSize} '{rich.Text.Replace("\n", "|")}' lines {rich.Lines.Length} {rich.GetPositionFromCharIndex(0)} {rich.GetPositionFromCharIndex(4)} length {rich.TextLength}");
        form.Controls.Clear();
    }

    /// <summary>Each control drawn at rest, a picture each in the folder named, or only those whose names begin as asked.</summary>
    public static void Pictures(string into, string only, string before = "")
    {
        Directory.CreateDirectory(into);
        using Form form = new() { ClientSize = new Size(900, 700), Font = Body, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), ShowInTaskbar = false };
        form.Show();
        form.Activate();
        foreach ((string name, Func<Control> make) in Shown.All.Concat(Shown.WithKeys).Concat(Sentences.Pictured).Concat(only.Length > 0 ? Sentences.ForTheEye : []).Where(each => each.Name.StartsWith(only, StringComparison.Ordinal)))
        {
            // As for who uses the keys, whatever the control asked before left (UIS_CLEAR): the first of Windows Forms' own buttons hides what marks where the keys are.
            const uint ChangeState = 0x127;
            const nint AllMarked = 0x30002;
            Control control = make();
            form.Controls.Add(control);
            control.Location = new Point(20, 20);
            SendMessageW(form.Handle, ChangeState, AllMarked, 0);
            if (name.StartsWith(Shown.Keys, StringComparison.Ordinal))
            {
                control.Focus();
            }
            // A calendar goes over to another view, and a bar fills, in its time.
            for (int i = 0; i < (name.StartsWith("month-", StringComparison.Ordinal) || name.StartsWith("progress", StringComparison.Ordinal) ? 60 : 6); i++) { Application.DoEvents(); Thread.Sleep(15); }
            nint taken = name.Contains("combo-open", StringComparison.Ordinal) ? Dropped((ComboBox)control) : name == "date-open" ? Opened(control) : control.Handle;
            RECT place;
            GetWindowRect(taken, &place);
            using Bitmap picture = new(place.Right - place.Left, place.Bottom - place.Top, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(picture))
            {
                nint hdc = g.GetHdc();
                PrintWindow(taken, hdc, 2);
                g.ReleaseHdc(hdc);
            }
            picture.Save(Path.Combine(into, before + name + ".png"), ImageFormat.Png);
            form.Controls.Clear();
            control.Dispose();
        }
    }

    /// <summary>A date box's calendar opened by its key, given to the box itself: the window it is in.</summary>
    private static nint Opened(Control date)
    {
        const uint KeyDown = 0x100, KeyUp = 0x101, CalendarOf = 0x1008, SetToday = 0x100C, Root = 2;
        const int F4 = 0x73;
        SendMessageW(date.Handle, KeyDown, F4, 1);
        SendMessageW(date.Handle, KeyUp, F4, 1);
        // A day of the program's own as today (SYSTEMTIME), as a picture kept must not tell when it was taken.
        ushort* today = stackalloc ushort[8] { 2024, 2, 6, 10, 0, 0, 0, 0 };
        SendMessageW(SendMessageW(date.Handle, CalendarOf, 0, 0), SetToday, 0, (nint)today);
        for (int i = 0; i < 40; i++) { Application.DoEvents(); Thread.Sleep(15); }
        return GetAncestor(SendMessageW(date.Handle, CalendarOf, 0, 0), Root);
    }

    /// <summary>A combo box's list opened by its program: the window it is in.</summary>
    private static nint Dropped(ComboBox combo)
    {
        combo.DroppedDown = true;
        for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(15); }
        return Win32Asks.Combos.ListOf(combo);
    }
}

/// <summary>The controls whose pictures are compared.</summary>
internal static class Shown
{
    private static T Filled<T>(T control, Action<T> fill) where T : Control
    {
        fill(control);
        return control;
    }

    private static ListView Listed(View view) => Filled(new ListView { View = view, Size = new Size(260, 150) }, list =>
    {
        list.Columns.Add("Name", 90);
        list.Columns.Add("Size", 60, HorizontalAlignment.Right);
        for (int i = 0; i < 5; i++) { list.Items.Add(new ListViewItem([i == 1 ? "A longer name" : $"Item {i}", $"{i * 10}"])); }
    });

    private static TabControl Tabbed(TabAlignment side, TabAppearance look = TabAppearance.Normal) => Filled(new TabControl { Size = new Size(220, 110), Alignment = side, Appearance = look }, tabs => tabs.TabPages.AddRange([new TabPage("First"), new TabPage("Second"), new TabPage("Third")]));

    /// <summary>A progress bar in an error (2) or paused (3), as an app tells it by a message.</summary>
    private static ProgressBar InState(int state)
    {
        const uint SetState = 0x410;
        ProgressBar made = new() { Value = 40, Size = new Size(160, 23) };
        made.HandleCreated += (_, _) => made.BeginInvoke(() => Native.SendMessageW(made.Handle, SetState, state, 0));
        return made;
    }

    /// <summary>A grid with buttons in its cells: as they are, in a color of the app's own and flat, the first with the keys.</summary>
    private static DataGridView Buttoned()
    {
        DataGridView grid = new() { Size = new Size(340, 110), RowHeadersVisible = false, AllowUserToAddRows = false };
        foreach ((string name, Color back, FlatStyle style) in new[] { ("Plain", Color.Empty, FlatStyle.Standard), ("Dark", Color.FromArgb(44, 62, 80), FlatStyle.Standard), ("Flat", Color.FromArgb(44, 62, 80), FlatStyle.Flat) })
        {
            DataGridViewButtonColumn column = new() { HeaderText = name, Text = "Open", UseColumnTextForButtonValue = true, FlatStyle = style };
            (column.DefaultCellStyle.BackColor, column.DefaultCellStyle.ForeColor) = (back, back.IsEmpty ? Color.Empty : Color.White);
            grid.Columns.Add(column);
        }
        grid.HandleCreated += (_, _) => grid.BeginInvoke(() => grid.Rows.Add(2));
        return grid;
    }

    /// <summary>How the name begins of a control's picture with the keys in it.</summary>
    public const string Keys = "keys-";

    /// <summary>Those a person types and chooses in, each with the keys.</summary>
    public static IEnumerable<(string Name, Func<Control> Make)> WithKeys =>
        new[]
            {
                "text", "text-lines", "text-single", "text-read-only", "number", "combo", "combo-list", "combo-open", "date", "list", "track", "button", "button-system", "check-system", "radio-system",
                "tabs", "tabs-buttons", "tabs-left", "tree", "view-details", "view-large", "view-tile",
            }
            .SelectMany(name => All.Where(each => each.Name == name).Select(each => (Keys + name, each.Make)));

    /// <summary>A calendar gone out to a year (1), ten years (2) or a hundred (3).</summary>
    private static MonthCalendar Viewed(int view)
    {
        const uint SetView = 0x1020;
        MonthCalendar made = new() { SelectionStart = new DateTime(2024, 2, 14), SelectionEnd = new DateTime(2024, 2, 14), TodayDate = new DateTime(2024, 2, 10) };
        // Once it has its days, which it is given after its handle.
        made.HandleCreated += (_, _) => made.BeginInvoke(() => Native.SendMessageW(made.Handle, SetView, 0, view));
        return made;
    }

    public static readonly (string Name, Func<Control> Make)[] All =
    [
        ("button-system", () => new Button { Text = "System", FlatStyle = FlatStyle.System, Size = new Size(90, 25) }),
        ("button-system-off", () => new Button { Text = "System", FlatStyle = FlatStyle.System, Size = new Size(90, 25), Enabled = false }),
        ("check-system", () => new CheckBox { Text = "System", FlatStyle = FlatStyle.System, Checked = true, Size = new Size(90, 25) }),
        ("radio-system", () => new RadioButton { Text = "System", FlatStyle = FlatStyle.System, Checked = true, Size = new Size(90, 25) }),
        ("group-system", () => new GroupBox { Text = "System", FlatStyle = FlatStyle.System, Size = new Size(120, 60) }),
        ("label-system", () => new Label { Text = "System", FlatStyle = FlatStyle.System, Size = new Size(90, 25) }),
        ("button", () => new Button { Text = "Standard", Size = new Size(90, 25) }),
        ("button-flat", () => new Button { Text = "Flat", FlatStyle = FlatStyle.Flat, Size = new Size(90, 25) }),
        ("button-popup", () => new Button { Text = "Popup", FlatStyle = FlatStyle.Popup, Size = new Size(90, 25) }),
        ("text", () => new TextBox { Text = "Some text", Width = 120 }),
        ("text-off", () => new TextBox { Text = "Some text", Width = 120, Enabled = false }),
        ("text-read-only", () => new TextBox { Text = "Some text", Width = 120, ReadOnly = true }),
        ("text-single", () => new TextBox { Text = "Some text", Width = 120, BorderStyle = BorderStyle.FixedSingle }),
        ("text-lines", () => new TextBox { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Text = "The quick brown fox\r\njumps over the lazy dog\r\nand back\r\nagain\r\nand again", Size = new Size(120, 70) }),
        ("text-hint", () => new TextBox { PlaceholderText = "Search", Width = 120 }),
        ("rich", () => new RichTextBox { Text = "Some rich text\nin two lines", Size = new Size(120, 60) }),
        ("masked", () => new MaskedTextBox { Mask = "00/00/0000", Width = 120 }),
        ("list", () => Filled(new ListBox { Size = new Size(120, 95) }, list => { list.Items.AddRange(["One", "Two", "Three", "Four", "Five", "Six", "Seven"]); list.SelectedIndex = 1; })),
        ("list-columns", () => Filled(new ListBox { MultiColumn = true, ColumnWidth = 50, Size = new Size(160, 60) }, list => { for (int i = 0; i < 14; i++) { list.Items.Add($"{i}"); } })),
        ("checked-list", () => Filled(new CheckedListBox { Size = new Size(120, 94) }, list => { list.Items.Add("One", true); list.Items.Add("Two"); })),
        ("combo", () => Filled(new ComboBox { Width = 120 }, combo => { combo.Items.Add("One"); combo.SelectedIndex = 0; })),
        ("combo-list", () => Filled(new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList }, combo => { combo.Items.Add("One"); combo.SelectedIndex = 0; })),
        ("combo-simple", () => Filled(new ComboBox { Size = new Size(120, 110), DropDownStyle = ComboBoxStyle.Simple }, combo => { combo.Items.AddRange(["One", "Two", "Three", "Four", "Five", "Six", "Seven"]); combo.SelectedIndex = 1; })),
        ("combo-off", () => Filled(new ComboBox { Width = 120, Enabled = false }, combo => { combo.Items.Add("One"); combo.SelectedIndex = 0; })),
        ("combo-open", () => Filled(new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList }, combo => { combo.Items.AddRange(["One", "Two", "Three", "Four"]); combo.SelectedIndex = 1; })),
        ("combo-open-colored", () => Filled(new ComboBox { Width = 120, BackColor = Color.LightYellow, ForeColor = Color.DarkGreen }, combo => { combo.Items.AddRange(["One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight"]); combo.SelectedIndex = 1; })),
        ("combo-open-long", () => Filled(new ComboBox { Width = 120, IntegralHeight = false, DropDownHeight = 90 }, combo => { combo.Items.AddRange([.. Enumerable.Range(1, 40).Select(row => $"Row {row}")]); combo.SelectedIndex = 6; })),
        ("number", () => new NumericUpDown { Width = 100, Value = 42 }),
        ("domain", () => Filled(new DomainUpDown { Width = 100 }, d => { d.Items.Add("One"); d.SelectedIndex = 0; })),
        ("date", () => new DateTimePicker { Value = new DateTime(2024, 2, 14), Width = 200 }),
        ("date-open", () => new DateTimePicker { Value = new DateTime(2024, 2, 14), Width = 200 }),
        ("date-short", () => new DateTimePicker { Value = new DateTime(2024, 2, 14), Width = 120, Format = DateTimePickerFormat.Short, ShowCheckBox = true }),
        ("time", () => new DateTimePicker { Value = new DateTime(2024, 2, 14, 9, 30, 0), Width = 120, Format = DateTimePickerFormat.Time, ShowUpDown = true }),
        ("time-drops", () => new DateTimePicker { Value = new DateTime(2024, 2, 14, 9, 30, 0), Width = 160, Format = DateTimePickerFormat.Time }),
        ("month", () => new MonthCalendar { SelectionStart = new DateTime(2024, 2, 14), SelectionEnd = new DateTime(2024, 2, 14), TodayDate = new DateTime(2024, 2, 10) }),
        ("track", () => new TrackBar { Maximum = 10, Value = 3, Width = 160 }),
        ("track-upright", () => new TrackBar { Maximum = 10, Value = 3, Orientation = Orientation.Vertical, Height = 120 }),
        ("track-both", () => new TrackBar { Maximum = 10, Value = 3, TickStyle = TickStyle.Both, Width = 160 }),
        ("progress", () => new ProgressBar { Value = 40, Size = new Size(160, 23) }),
        ("progress-marquee", () => new ProgressBar { Style = ProgressBarStyle.Blocks, Value = 100, Size = new Size(160, 23) }),
        ("scroll-across", () => new HScrollBar { Size = new Size(160, 17), Value = 20 }),
        ("scroll-down", () => new VScrollBar { Size = new Size(17, 120), Value = 20 }),
        ("scroll-off", () => new HScrollBar { Size = new Size(160, 17), Enabled = false }),
        ("tabs", () => Tabbed(TabAlignment.Top)),
        ("tabs-bottom", () => Tabbed(TabAlignment.Bottom)),
        ("tabs-left", () => Tabbed(TabAlignment.Left)),
        ("tabs-buttons", () => Tabbed(TabAlignment.Top, TabAppearance.Buttons)),
        ("view-large", () => Listed(View.LargeIcon)),
        ("view-details", () => Listed(View.Details)),
        ("view-small", () => Listed(View.SmallIcon)),
        ("view-list", () => Listed(View.List)),
        ("view-tile", () => Listed(View.Tile)),
        ("view-grid", () => Filled(Listed(View.Details), list => { list.GridLines = true; list.CheckBoxes = true; list.Items[0].Checked = true; })),
        ("tree", () => Filled(new TreeView { Size = new Size(160, 110) }, tree => { tree.Nodes.Add(new TreeNode("Root", [new TreeNode("Child"), new TreeNode("Another", [new TreeNode("Grandchild")])])); tree.Nodes.Add("Second"); tree.Nodes[0].Expand(); })),
        ("tree-checks", () => Filled(new TreeView { Size = new Size(160, 80), CheckBoxes = true, ShowLines = false }, tree => { tree.Nodes.Add(new TreeNode("Root", [new TreeNode("Child")]) { Checked = true }); tree.Nodes[0].Expand(); })),
        ("panel-scrolled", () => Filled(new Panel { Size = new Size(150, 100), AutoScroll = true, BorderStyle = BorderStyle.Fixed3D }, panel => panel.Controls.Add(new Button { Text = "Far", Location = new Point(140, 120) }))),
        ("group", () => new GroupBox { Text = "Group", Size = new Size(120, 60) }),
        ("link", () => new LinkLabel { Text = "A link", Size = new Size(90, 23) }),
        ("split", () => new SplitContainer { Size = new Size(150, 80), BorderStyle = BorderStyle.FixedSingle }),
        ("text-lines-empty", () => new TextBox { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Size = new Size(120, 70) }),
        ("text-lines-wrapped", () => new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Text = "The quick brown fox jumps over the lazy dog and back again and again", Size = new Size(120, 70) }),
        ("text-centered", () => new TextBox { Text = "Centered", TextAlign = HorizontalAlignment.Center, Width = 120 }),
        ("text-right", () => new TextBox { Text = "Right", TextAlign = HorizontalAlignment.Right, Width = 120 }),
        ("text-password", () => new TextBox { Text = "secret", UseSystemPasswordChar = true, Width = 120 }),
        ("text-large", () => new TextBox { Text = "Large", Font = new Font("Segoe UI", 16), Width = 120 }),
        ("rich-marked", () => new RichTextBox { Rtf = @"{\rtf1\ansi{\fonttbl{\f0 Segoe UI;}}{\colortbl;\red255\green0\blue0;}\f0\fs18 Plain \b bold\b0  \i slanted\i0\par\cf1 red \ul under\ul0\fs28  big}", Size = new Size(150, 70) }),
        ("list-kept-bar", () => Filled(new ListBox { Size = new Size(120, 64), ScrollAlwaysVisible = true }, list => list.Items.Add("One"))),
        ("list-off", () => Filled(new ListBox { Size = new Size(120, 64), Enabled = false }, list => list.Items.AddRange(["One", "Two"]))),
        ("tabs-narrow", () => Filled(Tabbed(TabAlignment.Top), tabs => tabs.Width = 110)),
        ("tabs-lines", () => Filled(Tabbed(TabAlignment.Top), tabs => { tabs.Multiline = true; tabs.Width = 110; })),
        ("tabs-pictured", () => Filled(Tabbed(TabAlignment.Top), tabs => { tabs.ImageList = Controls.Images(16); tabs.TabPages[0].ImageIndex = 0; tabs.TabPages[1].ImageIndex = 0; })),
        ("tabs-off", () => Filled(Tabbed(TabAlignment.Top), tabs => tabs.Enabled = false)),
        ("tabs-right", () => Tabbed(TabAlignment.Right)),
        ("tabs-flat", () => Tabbed(TabAlignment.Top, TabAppearance.FlatButtons)),
        ("tabs-page", () => Filled(Tabbed(TabAlignment.Top), tabs => tabs.TabPages[0].UseVisualStyleBackColor = true)),
        ("view-groups", () => Filled(Listed(View.Details), list => { list.Height = 190; list.Groups.AddRange([new ListViewGroup("First group"), new ListViewGroup("Second")]); foreach (ListViewItem item in list.Items) { item.Group = list.Groups[item.Index % 2]; } })),
        ("view-pictured", () => Filled(Listed(View.Details), list => { list.SmallImageList = Controls.Images(16); foreach (ListViewItem item in list.Items) { item.ImageIndex = 0; } })),
        ("view-large-pictured", () => Filled(Listed(View.LargeIcon), list => { list.LargeImageList = Controls.Images(32); foreach (ListViewItem item in list.Items) { item.ImageIndex = 0; } })),
        ("view-small-pictured", () => Filled(Listed(View.SmallIcon), list => { list.SmallImageList = Controls.Images(16); foreach (ListViewItem item in list.Items) { item.ImageIndex = 0; } })),
        ("view-wide", () => Filled(Listed(View.Details), list => list.Columns[0].Width = 300)),
        ("view-translucent", () => Filled(Listed(View.Details), list => { Bitmap faint = new(16, 16); using (Graphics g = Graphics.FromImage(faint)) { g.Clear(Color.FromArgb(128, 255, 0, 0)); g.FillRectangle(Brushes.Blue, 0, 0, 8, 8); } list.SmallImageList = new ImageList { ColorDepth = ColorDepth.Depth32Bit }; list.SmallImageList.Images.Add(faint); list.BackColor = Color.White; foreach (ListViewItem item in list.Items) { item.ImageIndex = 0; } })),
        ("view-off", () => Filled(Listed(View.Details), list => list.Enabled = false)),
        ("view-colored", () => Filled(Listed(View.Details), list => { list.Items[0].ForeColor = Color.Red; list.Items[1].BackColor = Color.Yellow; list.Items[2].Font = new Font("Segoe UI", 9, FontStyle.Bold); list.BackColor = Color.AliceBlue; })),
        ("view-chosen", () => Filled(Listed(View.Details), list => { list.HideSelection = false; list.FullRowSelect = true; list.Items[1].Selected = true; })),
        ("tree-pictured", () => Filled(new TreeView { Size = new Size(160, 80), ImageList = Controls.Images(16) }, tree => { tree.Nodes.Add(new TreeNode("Root", [new TreeNode("Child")])); tree.Nodes[0].Expand(); })),
        ("tree-plain", () => Filled(new TreeView { Size = new Size(160, 80), ShowLines = false, ShowRootLines = false, ShowPlusMinus = false }, tree => { tree.Nodes.Add(new TreeNode("Root", [new TreeNode("Child")])); tree.Nodes[0].Expand(); })),
        ("tree-colored", () => Filled(new TreeView { Size = new Size(160, 80), BackColor = Color.AliceBlue, LineColor = Color.Red, FullRowSelect = true }, tree => { tree.Nodes.Add(new TreeNode("Root", [new TreeNode("Child") { ForeColor = Color.Blue }]) { BackColor = Color.Yellow }); tree.Nodes[0].Expand(); })),
        ("tree-off", () => Filled(new TreeView { Size = new Size(160, 80), Enabled = false }, tree => tree.Nodes.Add("Root"))),
        ("month-two", () => new MonthCalendar { CalendarDimensions = new Size(2, 2), SelectionStart = new DateTime(2024, 2, 14), SelectionEnd = new DateTime(2024, 2, 14), TodayDate = new DateTime(2024, 3, 10) }),
        ("progress-error", () => InState(2)),
        ("progress-paused", () => InState(3)),
        ("month-year", () => Viewed(1)),
        ("month-years", () => Viewed(2)),
        ("month-decades", () => Viewed(3)),
        ("tabs-more", () => Filled(new TabControl { Size = new Size(180, 80) }, tabs => tabs.TabPages.AddRange([.. new[] { "First", "Second", "Third", "Fourth", "Fifth" }.Select(title => new TabPage(title))]))),
        ("tabs-more-buttons", () => Filled(new TabControl { Size = new Size(180, 80), Appearance = TabAppearance.Buttons }, tabs => tabs.TabPages.AddRange([.. new[] { "First", "Second", "Third", "Fourth", "Fifth" }.Select(title => new TabPage(title))]))),
        ("scroll-long", () => new VScrollBar { Size = new Size(17, 120), Maximum = 1000, LargeChange = 1, Value = 500 }),
        ("month-weeks", () => new MonthCalendar { ShowWeekNumbers = true, SelectionStart = new DateTime(2024, 2, 14), SelectionEnd = new DateTime(2024, 2, 16), TodayDate = new DateTime(2024, 2, 10) }),
        ("month-bold", () => new MonthCalendar { ShowWeekNumbers = true, BoldedDates = [new(2026, 3, 5), new(2026, 2, 26), new(2026, 4, 3), new(2026, 3, 17)], MonthlyBoldedDates = [new(2020, 1, 9)], AnnuallyBoldedDates = [new(2020, 3, 24), new(2020, 5, 25)], SelectionStart = new DateTime(2026, 3, 17), SelectionEnd = new DateTime(2026, 3, 17), TodayDate = new DateTime(2026, 3, 17) }),
        ("month-bold-two", () => new MonthCalendar { CalendarDimensions = new Size(2, 1), BoldedDates = [new(2026, 3, 5), new(2026, 4, 3), new(2026, 4, 30)], SelectionStart = new DateTime(2026, 3, 11), SelectionEnd = new DateTime(2026, 3, 13), TodayDate = new DateTime(2026, 3, 12) }),
        ("month-weeks-monday", () => new MonthCalendar { ShowWeekNumbers = true, FirstDayOfWeek = Day.Monday, SelectionStart = new DateTime(2026, 6, 10), SelectionEnd = new DateTime(2026, 6, 10), TodayDate = new DateTime(2026, 6, 14) }),
        ("date-custom", () => new DateTimePicker { Value = new DateTime(2024, 2, 14), Width = 160, Format = DateTimePickerFormat.Custom, CustomFormat = "dd MMM yyyy" }),
        ("date-off", () => new DateTimePicker { Value = new DateTime(2024, 2, 14), Width = 200, Enabled = false }),
        ("number-off", () => new NumericUpDown { Width = 100, Value = 42, Enabled = false }),
        ("combo-large", () => Filled(new ComboBox { Width = 140, Font = new Font("Segoe UI", 14), DropDownStyle = ComboBoxStyle.DropDownList }, combo => { combo.Items.Add("One"); combo.SelectedIndex = 0; })),
        ("combo-flat", () => Filled(new ComboBox { Width = 120, FlatStyle = FlatStyle.Flat }, combo => { combo.Items.Add("One"); combo.SelectedIndex = 0; })),
        ("track-none", () => new TrackBar { Maximum = 10, Value = 3, TickStyle = TickStyle.None, Width = 160 }),
        ("track-top", () => new TrackBar { Maximum = 10, Value = 3, TickStyle = TickStyle.TopLeft, Width = 160 }),
        ("track-off", () => new TrackBar { Maximum = 10, Value = 3, Width = 160, Enabled = false }),
        ("button-system-long", () => new Button { Text = "&System words on two lines", FlatStyle = FlatStyle.System, Size = new Size(90, 45) }),
        ("check-three", () => new CheckBox { Text = "Three", ThreeState = true, CheckState = CheckState.Indeterminate, Size = new Size(90, 25) }),
        ("check-off", () => new CheckBox { Text = "Off", Checked = true, Enabled = false, Size = new Size(90, 25) }),
        ("group-off", () => new GroupBox { Text = "Group", Enabled = false, Size = new Size(120, 60) }),
        ("sans-serif", () => new Label { Text = "Select Exit Game", Font = new Font("Microsoft Sans Serif", 8.25f), Size = new Size(110, 20) }),
        ("sans-serif-large", () => new Label { Text = "Select Exit Game", Font = new Font("Microsoft Sans Serif", 14), Size = new Size(180, 30) }),
        ("sans-serif-bold", () => new Label { Text = "Select Exit Game", Font = new Font("Microsoft Sans Serif", 12, FontStyle.Bold), Size = new Size(180, 30) }),
        ("weight-semibold", () => new Label { Text = "Select Exit Game", Font = new Font("Segoe UI Semibold", 14), Size = new Size(180, 30) }),
        ("weight-semibold-bold", () => new Label { Text = "Select Exit Game", Font = new Font("Segoe UI Semibold", 14, FontStyle.Bold), Size = new Size(180, 30) }),
        ("label-edges", () => new Label { Text = "Sunken", BorderStyle = BorderStyle.Fixed3D, Size = new Size(90, 25) }),
        ("panel-single", () => new Panel { BorderStyle = BorderStyle.FixedSingle, Size = new Size(90, 40) }),
        ("tools", () => Filled(new ToolStrip { Dock = DockStyle.None, AutoSize = false, Size = new Size(260, 27) }, tools => tools.Items.AddRange([new ToolStripButton("One") { Checked = true }, new ToolStripSeparator(), new ToolStripDropDownButton("Two"), new ToolStripSplitButton("Three"), new ToolStripTextBox { Text = "Four" }]))),
        ("tools-system", () => Filled(new ToolStrip { Dock = DockStyle.None, AutoSize = false, Size = new Size(260, 27), RenderMode = ToolStripRenderMode.System }, tools => tools.Items.AddRange([new ToolStripButton("One") { Checked = true }, new ToolStripSeparator(), new ToolStripDropDownButton("Two"), new ToolStripSplitButton("Three"), new ToolStripComboBox()]))),
        ("menu", () => Filled(new MenuStrip { Dock = DockStyle.None, AutoSize = false, Size = new Size(200, 24) }, menu => menu.Items.AddRange([new ToolStripMenuItem("&File"), new ToolStripMenuItem("&Edit")]))),
        ("status", () => Filled(new StatusStrip { Dock = DockStyle.None, AutoSize = false, Size = new Size(200, 22) }, status => status.Items.AddRange([new ToolStripStatusLabel("Ready"), new ToolStripProgressBar { Value = 50 }]))),
        ("data-grid", () => Filled(new DataGridView { Size = new Size(260, 110) }, grid => { grid.Columns.Add("Name", "Name"); grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "On" }); grid.Rows.Add("One", true); grid.Rows.Add("Two", false); })),
        ("grid-buttons", () => Buttoned()),
        ("property-grid", () => new PropertyGrid { Size = new Size(220, 200), SelectedObject = new Point(1, 2) }),
    ];
}
