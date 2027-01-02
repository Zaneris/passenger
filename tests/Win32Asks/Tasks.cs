using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>Dialogs of tasks (TaskDialog): how large each kind comes, where its buttons, links and bar stand in it, how wide it grows by what is in it, what the program hears as a
/// person uses it, and what changes in it once it is there.</summary>
internal static unsafe class Tasks
{
    private const ushort Tab = 0x09, Enter = 0x0D, Escape = 0x1B, Space = 0x20, Up = 0x26, Down = 0x28, F1 = 0x70, Alt = 0x12, Shift = 0x10;

    private static readonly string Long = string.Join(' ', Enumerable.Repeat("words that go on", 60));

    private static readonly List<string> Heard = [];

    [DllImport("user32")]
    private static extern bool EnumChildWindows(nint window, delegate* unmanaged<nint, nint, int> each, nint with);

    [ThreadStatic]
    private static List<nint>? children;

    [UnmanagedCallersOnly]
    private static int Child(nint window, nint with)
    {
        children!.Add(window);
        return 1;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(nint window, char* into, int most);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(nint window, char* into, int most);

    private const int Most = 256;

    private static string ClassOf(nint window)
    {
        char* name = stackalloc char[Most];
        return new string(name, 0, GetClassNameW(window, name, Most));
    }

    private static string TextOf(nint window)
    {
        char* text = stackalloc char[Most];
        return new string(text, 0, GetWindowTextW(window, text, Most));
    }

    public static void Ask()
    {
        Widths();
        Much();
        Parts();
        Buttons();
        foreach ((string name, Func<TaskDialogPage> made) in Kinds)
        {
            Shown(name, made(), _ => { });
        }
        Hands();
        Changes();
    }

    /// <summary>Each kind as it draws itself, as for who uses the mouse and as for who uses the keys.</summary>
    public static void Pictures(string into)
    {
        // A mouse that rests on a link lights it.
        Cursor.Position = default;
        // And one that opens after a key shows where the keys are.
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), ClientSize = new Size(50, 50) };
        form.Show();
        form.Activate();
        Typing.Pump();
        Typing.Key(Shift);
        foreach ((string name, Func<TaskDialogPage> made) in Kinds)
        {
            Shown(name, made(), page =>
            {
                using Bitmap inside = Boxes.Inside(page.BoundDialog!.Handle);
                inside.Save(Path.Combine(into, $"task-{name.Replace(' ', '-')}.png"));
            }, isTold: false);
        }
        Keyed("links", Down, 4);
        Keyed("all of it", Tab, 8);
        Keyed("all of it with links", Tab, 8);
        foreach ((string name, TaskDialogPage page) in new[]
                 {
                     ("long-tick", new TaskDialogPage { Text = "Text", Verification = Long[..100] }), ("long-toggle", new TaskDialogPage { Text = "Text", Expander = new TaskDialogExpander("More") { CollapsedButtonText = Long[..60] } }),
                     ("long-word", new TaskDialogPage { Text = new string('w', 120) }), ("much", new TaskDialogPage { Text = Long[..900] }),
                 })
        {
            Shown(name, page, shown => Save(shown, name), isTold: false);
        }

        void Keyed(string kind, ushort key, int times) => Shown(kind, Kinds.First(each => each.Name == kind).Made(), page =>
        {
            for (int i = 1; i <= times; i++)
            {
                Typing.Key(key);
                Typing.Pump();
                Save(page, $"{kind.Replace(' ', '-')}-by-keys-{i}");
            }
        }, isTold: false);

        void Save(TaskDialogPage page, string name)
        {
            using Bitmap inside = Boxes.Inside(page.BoundDialog!.Handle);
            inside.Save(Path.Combine(into, $"task-{name}.png"));
        }
    }

    /// <summary>Its client area, and in it each button, link and bar.</summary>
    private static string Laid(TaskDialogPage page)
    {
        nint dialog = page.BoundDialog!.Handle;
        Native.RECT client, at;
        Native.GetClientRect(dialog, &client);
        Native.POINT corner = default;
        Native.ClientToScreen(dialog, &corner);
        children = [];
        EnumChildWindows(dialog, &Child, 0);
        List<(int Down, int Across, string Said)> parts = [];
        foreach (nint child in children)
        {
            string type = ClassOf(child);
            if (type is not ("Button" or "msctls_progress32") || Native.IsWindowVisible(child) == 0)
            {
                continue;
            }
            Native.GetWindowRect(child, &at);
            parts.Add((at.Top - corner.Y, at.Left - corner.X, $"'{TextOf(child)}' {at.Left - corner.X},{at.Top - corner.Y},{at.Right - at.Left},{at.Bottom - at.Top}{(Native.IsWindowEnabled(child) == 0 ? " off" : string.Empty)}{(Native.GetFocus() == child ? " keys" : string.Empty)} kind {(uint)Native.GetWindowLongPtrW(child, -16) & 0xF:X}"));
        }
        return $"{client.Right}x{client.Bottom} {string.Join("; ", parts.OrderBy(each => each.Down).ThenBy(each => each.Across).Select(each => each.Said))}";
    }

    /// <summary>Shows a page, says how it is laid out, has something done to it, and closes it.</summary>
    private static void Shown(string asked, TaskDialogPage page, Action<TaskDialogPage> does, bool tellsHeard = false, bool isTold = true)
    {
        Heard.Clear();
        page.Caption = "Tasks";
        page.Created += (_, _) =>
        {
            System.Windows.Forms.Timer after = new() { Interval = 60 };
            after.Tick += (_, _) =>
            {
                after.Dispose();
                if (!tellsHeard && isTold)
                {
                    Program.Tell(asked, Laid(page));
                }
                _ = isTold ? string.Empty : Laid(page);
                does(page);
                if (page.BoundDialog is { } open)
                {
                    open.Close();
                }
            };
            after.Start();
        };
        TaskDialogButton answer = TaskDialog.ShowDialog(page);
        if (tellsHeard)
        {
            Program.Tell(asked, $"{string.Join(", ", Heard)} = {answer.Text}");
        }
    }

    /// <summary>How wide one grows: by so much text, by a heading, by links with notes, and by its buttons.</summary>
    private static void Widths()
    {
        foreach (int letters in new[] { 1, 40, 60, 80, 120, 200, 300, 400, 500, 600, 700, 800, 900 })
        {
            Shown($"text of {letters}", new TaskDialogPage { Text = Long[..letters] }, _ => { });
            Shown($"text of {letters}, to its content", new TaskDialogPage { Text = Long[..letters], SizeToContent = true }, _ => { });
        }
        foreach (int letters in new[] { 20, 40, 60, 100, 160, 240 })
        {
            Shown($"heading of {letters}", new TaskDialogPage { Heading = Long[..letters], Icon = TaskDialogIcon.Information }, _ => { });
        }
        foreach (int letters in new[] { 10, 30, 50, 60, 70, 80, 90, 100, 120, 150, 200, 300 })
        {
            Shown($"a link's note of {letters}", new TaskDialogPage { Buttons = { new TaskDialogCommandLinkButton("Link", Long[..letters]), TaskDialogButton.Cancel } }, _ => { });
            Shown($"a link of {letters}", new TaskDialogPage { Buttons = { new TaskDialogCommandLinkButton(Long[..letters]), TaskDialogButton.Cancel } }, _ => { });
        }
        Shown("one long word", new TaskDialogPage { Text = new string('w', 120) }, _ => { });
        Shown("lines of its own", new TaskDialogPage { Text = "one\ntwo\n\nfour" }, _ => { });
        Shown("a long footnote", new TaskDialogPage { Text = "Text", Footnote = Long[..200] }, _ => { });
        Shown("a long box to tick", new TaskDialogPage { Text = "Text", Verification = Long[..100] }, _ => { });
        foreach (int letters in new[] { 5, 20, 40 })
        {
            Shown($"a box to tick of {letters} beside wide buttons", new TaskDialogPage { Text = "Text", Verification = Long[..letters], Buttons = { new TaskDialogButton(new string('n', 20)), new TaskDialogButton(new string('n', 20)) } }, _ => { });
        }
        Shown("a long word to see more", new TaskDialogPage { Text = "Text", Expander = new TaskDialogExpander("More") { CollapsedButtonText = Long[..60] } }, _ => { });
        Shown("a long choice", new TaskDialogPage { Text = "Text", RadioButtons = { new TaskDialogRadioButton(Long[..100]), new TaskDialogRadioButton("Two") } }, _ => { });
    }

    /// <summary>What makes one wider than its least: each part by itself, in so many lines.</summary>
    private static void Much()
    {
        foreach (int lines in new[] { 5, 10, 14, 18, 22 })
        {
            string high = string.Join('\n', Enumerable.Repeat("x", lines));
            Shown($"{lines} lines of text", new TaskDialogPage { Text = high }, _ => { });
            Shown($"{lines} lines of heading", new TaskDialogPage { Heading = high }, _ => { });
            Shown($"{lines} lines of text beside an icon", new TaskDialogPage { Text = high, Icon = TaskDialogIcon.Information }, _ => { });
            Shown($"{lines} lines behind", new TaskDialogPage { Text = "Text", Expander = new TaskDialogExpander(high) }, _ => { });
            Shown($"{lines} lines seen", new TaskDialogPage { Text = "Text", Expander = new TaskDialogExpander(high) { Expanded = true } }, _ => { });
            Shown($"{lines} lines of note", new TaskDialogPage { Text = "Text", Footnote = high }, _ => { });
            Shown($"{lines} lines and a box to tick", new TaskDialogPage { Text = high, Verification = "Tick" }, _ => { });
        }
        foreach (int letters in new[] { 850, 950, 1000, 1200, 1500, 2000, 3000 })
        {
            string words = string.Join(' ', Enumerable.Repeat("words that go on", letters / 16));
            Shown($"text of about {letters}", new TaskDialogPage { Text = words }, _ => { });
            Shown($"text of about {letters} beside an icon", new TaskDialogPage { Text = words, Icon = TaskDialogIcon.Information }, _ => { });
        }
        foreach (int many in new[] { 1, 2, 4, 6, 8 })
        {
            TaskDialogPage links = new() { Text = "Text" }, noted = new() { Text = "Text" }, choices = new() { Text = "Text" };
            for (int i = 0; i < many; i++)
            {
                links.Buttons.Add(new TaskDialogCommandLinkButton($"Link {i}"));
                noted.Buttons.Add(new TaskDialogCommandLinkButton($"Link {i}", "Note"));
                choices.RadioButtons.Add(new TaskDialogRadioButton($"Choice {i}"));
            }
            Shown($"{many} links", links, _ => { });
            Shown($"{many} links with notes", noted, _ => { });
            Shown($"{many} choices", choices, _ => { });
        }
        Shown("higher than the screen", new TaskDialogPage { Text = string.Join('\n', Enumerable.Repeat("x", 200)), Buttons = { new TaskDialogButton("First"), new TaskDialogButton("Second") } }, page =>
        {
            nint dialog = page.BoundDialog!.Handle, second = children!.First(child => TextOf(child) == "Second");
            Native.RECT whole;
            Native.GetWindowRect(dialog, &whole);
            Rectangle screen = Screen.FromHandle(dialog).WorkingArea;
            Program.Tell("higher than the screen: as high as it", $"{whole.Bottom - whole.Top == screen.Height}");
            Program.Tell("higher than the screen: its buttons in sight", $"{IsInSight()}");
            Typing.MoveOver(dialog, 100, 100);
            for (int i = 0; i < 80; i++)
            {
                Typing.Turn(-120);
            }
            Typing.Pump();
            Program.Tell("higher than the screen: its buttons in sight once the wheel turned", $"{IsInSight()}");

            bool IsInSight()
            {
                Native.RECT at, over;
                Native.GetWindowRect(second, &at);
                Native.GetWindowRect(dialog, &over);
                return at.Bottom <= over.Bottom && at.Top >= over.Top;
            }
        }, isTold: false);
        Shown("an endless bar", new TaskDialogPage { ProgressBar = new TaskDialogProgressBar(TaskDialogProgressBarState.Marquee) }, page =>
        {
            int before = Filled();
            Typing.Pump(20);
            Program.Tell("an endless bar runs by itself", $"{before > 0} {Filled() != before}");

            // How many dots of its row are green, and where.
            int Filled()
            {
                const int Middle = 37, Greener = 40;
                using Bitmap inside = Boxes.Inside(page.BoundDialog!.Handle);
                return Enumerable.Range(0, inside.Width).Where(x => inside.GetPixel(x, Middle) is var dot && dot.G > dot.R + Greener).Sum();
            }
        }, isTold: false);
        Shown("a bar alone", new TaskDialogPage { ProgressBar = new TaskDialogProgressBar() }, _ => { });
        Shown("a bar and a choice", new TaskDialogPage { ProgressBar = new TaskDialogProgressBar(), RadioButtons = { new TaskDialogRadioButton("One") } }, _ => { });
        Shown("a bar, a box to tick and more behind", new TaskDialogPage { ProgressBar = new TaskDialogProgressBar(), Verification = "Tick", Expander = new TaskDialogExpander("More") }, _ => { });
        Shown("a box to tick and more behind", new TaskDialogPage { Text = "Text", Verification = "Tick", Expander = new TaskDialogExpander("More") }, _ => { });
        Shown("a box to tick, more behind and a note", new TaskDialogPage { Text = "Text", Verification = "Tick", Expander = new TaskDialogExpander("More"), Footnote = "Note" }, _ => { });
    }

    /// <summary>How much each part counts for how wide one is, beside a text of so many lines that one line more is seen in its width.</summary>
    private static void Parts()
    {
        const int Lines = 14;
        string high = string.Join('\n', Enumerable.Repeat("x", Lines));
        foreach ((string name, Action<TaskDialogPage> adds) in new (string, Action<TaskDialogPage>)[]
                 {
                     ("a note", page => page.Footnote = "Note"), ("a note with an icon", page => page.Footnote = new TaskDialogFootnote("Note") { Icon = TaskDialogIcon.Warning }), ("a heading", page => page.Heading = "Heading"),
                     ("a bar", page => page.ProgressBar = new TaskDialogProgressBar()), ("two choices", page => Array.ForEach(["One", "Two"], each => page.RadioButtons.Add(new TaskDialogRadioButton(each)))),
                     ("three buttons", page => Array.ForEach(["Custom", "Second", "Third"], each => page.Buttons.Add(new TaskDialogButton(each)))), ("more behind", page => page.Expander = new TaskDialogExpander("More")),
                     ("more behind below", page => page.Expander = new TaskDialogExpander("More") { Position = TaskDialogExpanderPosition.AfterFootnote }), ("a box to tick", page => page.Verification = "Tick"),
                     ("a green bar", page => (page.Heading, page.Icon) = ("Done", TaskDialogIcon.ShieldSuccessGreenBar)), ("a link", page => page.Buttons.Add(new TaskDialogCommandLinkButton("Link"))),
                     ("three buttons, more behind and a box to tick", page =>
                     {
                         Array.ForEach(["Custom", "Second", "Third"], each => page.Buttons.Add(new TaskDialogButton(each)));
                         (page.Expander, page.Verification) = (new TaskDialogExpander("More"), "Tick");
                     }),
                     ("more behind, a box to tick and a note with an icon", page => (page.Expander, page.Verification, page.Footnote) = (new TaskDialogExpander("More"), "Tick", new TaskDialogFootnote("Note") { Icon = TaskDialogIcon.Warning })),
                 })
        {
            TaskDialogPage page = new() { Text = high };
            adds(page);
            Shown($"much text and {name}", page, _ => { });
        }
        Shown("a wide text to its content beside an icon", new TaskDialogPage { Text = Long[..60], Icon = TaskDialogIcon.Information, SizeToContent = true }, _ => { });
        Shown("a wide heading to its content", new TaskDialogPage { Heading = Long[..60], Text = "Text", SizeToContent = true }, _ => { });
        Shown("wide words behind to its content", new TaskDialogPage { Text = "Text", Expander = new TaskDialogExpander(Long[..80]) { Expanded = true }, SizeToContent = true }, _ => { });
        Shown("a wide footnote to its content", new TaskDialogPage { Text = "Text", Footnote = Long[..80], SizeToContent = true }, _ => { });
    }

    /// <summary>Buttons beside each other: which are made as wide as another.</summary>
    private static void Buttons()
    {
        foreach (int letters in new[] { 1, 4, 6, 8, 10, 12, 14, 16, 18, 20, 24, 30, 40, 60 })
        {
            Shown($"a button of {letters} beside Cancel", new TaskDialogPage { Text = "Text", Buttons = { new TaskDialogButton(new string('n', letters)), TaskDialogButton.Cancel } }, _ => { });
        }
        foreach (int[] of in new[] { new[] { 6, 8, 10, 12 }, [6, 9, 14, 20], [10, 16, 25], [20, 24, 30], [30, 6, 6], [12, 13, 30, 31], [8, 10, 12, 14, 16], [5, 7, 9, 11, 13, 15], [20, 23, 27, 32], [40, 47, 48], [7, 8], [7, 9], [14, 17], [14, 18] })
        {
            TaskDialogPage page = new() { Text = "Text" };
            Array.ForEach(of, letters => page.Buttons.Add(new TaskDialogButton(new string('n', letters))));
            Shown($"buttons of {string.Join(", ", of)}", page, _ => { });
        }
    }

    private static readonly (string Name, Func<TaskDialogPage> Made)[] Kinds =
    [
        ("bare", () => new() { Text = "There are two." }), ("headed", () => new() { Heading = "Which way?" }), ("nothing at all", () => new()),
        ("with an icon", () => new() { Heading = "Which way?", Text = "There are two.", Icon = TaskDialogIcon.Information, Buttons = { TaskDialogButton.OK, TaskDialogButton.Cancel } }),
        ("an icon alone", () => new() { Icon = TaskDialogIcon.Warning }), ("every button", () => new() { Text = "All", Buttons = { TaskDialogButton.Yes, TaskDialogButton.No, TaskDialogButton.OK, TaskDialogButton.Cancel, TaskDialogButton.Retry, TaskDialogButton.Close, TaskDialogButton.Help, TaskDialogButton.Continue, TaskDialogButton.TryAgain, TaskDialogButton.Abort, TaskDialogButton.Ignore } }),
        ("the second by default", () => new() { Text = "Two", Buttons = { TaskDialogButton.Yes, TaskDialogButton.No }, DefaultButton = TaskDialogButton.No }),
        ("links", () => new() { Heading = "Which way?", Text = "There are two.", Icon = TaskDialogIcon.Error, Buttons = { new TaskDialogCommandLinkButton("&Left", "The short one"), new TaskDialogCommandLinkButton("Right"), new TaskDialogCommandLinkButton("Shielded") { ShowShieldIcon = true }, TaskDialogButton.Cancel } }),
        ("choices", () => new() { Heading = "Which way?", Text = "There are three.", RadioButtons = { new TaskDialogRadioButton("&One"), new TaskDialogRadioButton("Two") { Checked = true }, new TaskDialogRadioButton("Three") { Enabled = false } } }),
        ("a box to tick", () => new() { Heading = "Which way?", Verification = new TaskDialogVerificationCheckBox("&Don't ask again", true), Buttons = { TaskDialogButton.OK, new TaskDialogButton("Off") { Enabled = false } } }),
        ("more to see", () => new() { Heading = "Which way?", Text = "There are two.", Expander = new TaskDialogExpander("Behind.\nIn two lines."), Verification = "Don't ask again" }),
        ("more seen", () => new() { Text = "There are two.", Expander = new TaskDialogExpander("Behind.\nIn two lines.") { Expanded = true } }),
        ("more seen below", () => new() { Text = "There are two.", Expander = new TaskDialogExpander("Behind.\nIn two lines.") { Expanded = true, Position = TaskDialogExpanderPosition.AfterFootnote }, Footnote = new TaskDialogFootnote("A note.") { Icon = TaskDialogIcon.Information } }),
        ("a bar", () => new() { Heading = "At work", Text = "A while.", ProgressBar = new TaskDialogProgressBar { Value = 40 }, Buttons = { TaskDialogButton.Cancel } }),
        ("green", () => new() { Heading = "Done", Text = "All of it.", Icon = TaskDialogIcon.ShieldSuccessGreenBar }), ("red with nothing", () => new() { Icon = TaskDialogIcon.ShieldErrorRedBar }),
        ("all of it", () => new() { Heading = "All of it", Text = "With everything.", Icon = TaskDialogIcon.Information, RadioButtons = { new TaskDialogRadioButton("One"), new TaskDialogRadioButton("Two") }, ProgressBar = new TaskDialogProgressBar { Value = 20 }, Buttons = { new TaskDialogButton("Custom"), TaskDialogButton.OK, TaskDialogButton.Help }, Expander = new TaskDialogExpander("Behind it."), Verification = "Don't ask again", Footnote = new TaskDialogFootnote("At the foot.") { Icon = TaskDialogIcon.Warning } }),
        ("all of it with links", () => new() { Heading = "All of it", Text = "With everything.", RadioButtons = { new TaskDialogRadioButton("One"), new TaskDialogRadioButton("Two") }, ProgressBar = new TaskDialogProgressBar { Value = 20 }, Buttons = { new TaskDialogCommandLinkButton("One", "A note"), new TaskDialogCommandLinkButton("Two"), TaskDialogButton.Close }, Expander = new TaskDialogExpander("Behind it.") { Expanded = true }, Verification = "Don't ask again" }),
    ];

    private static TaskDialogPage Hearing(TaskDialogPage page)
    {
        page.Created += (_, _) => Heard.Add("created");
        page.Destroyed += (_, _) => Heard.Add("destroyed");
        page.HelpRequest += (_, _) => Heard.Add("help");
        page.LinkClicked += (_, link) => Heard.Add($"link {link.LinkHref}");
        foreach (TaskDialogButton each in page.Buttons)
        {
            each.Click += (_, _) => Heard.Add($"clicked {each.Text}");
        }
        foreach (TaskDialogRadioButton each in page.RadioButtons)
        {
            each.CheckedChanged += (_, _) => Heard.Add($"{each.Text} {each.Checked}");
        }
        if (page.Verification is { } box)
        {
            box.CheckedChanged += (_, _) => Heard.Add($"ticked {box.Checked}");
        }
        if (page.Expander is { } more)
        {
            more.ExpandedChanged += (_, _) => Heard.Add($"expanded {more.Expanded}");
        }
        return page;
    }

    /// <summary>What a person's keys come to.</summary>
    private static void Hands()
    {
        Hand("Enter", new() { Text = "Two", Buttons = { TaskDialogButton.OK, TaskDialogButton.Cancel } }, Enter);
        Hand("Escape", new() { Text = "Two", Buttons = { TaskDialogButton.OK, TaskDialogButton.Cancel } }, Escape);
        Hand("Escape with no Cancel", new() { Text = "Two", Buttons = { TaskDialogButton.Yes, TaskDialogButton.No } }, Escape);
        Hand("Escape where it may be left", new() { Text = "Two", AllowCancel = true, Buttons = { TaskDialogButton.Yes, TaskDialogButton.No } }, Escape);
        Hand("Escape at OK alone", new() { Text = "One" }, Escape);
        TaskDialogPage All() => new() { Text = "All", RadioButtons = { new TaskDialogRadioButton("One"), new TaskDialogRadioButton("Two") }, Expander = new TaskDialogExpander("More"), Verification = "Tick", Buttons = { TaskDialogButton.Yes, TaskDialogButton.No } };
        for (int tabs = 0; tabs <= 7; tabs++)
        {
            Hand($"Space after {tabs} Tabs", All(), [.. Enumerable.Repeat(Tab, tabs), Space]);
        }
        foreach ((string name, ushort key) in new[] { ("Up", Up), ("Down", Down), ("Left", (ushort)0x25), ("Right", (ushort)0x27) })
        {
            for (int tabs = 0; tabs <= 5; tabs++)
            {
                Hand($"{name} after {tabs} Tabs, and Space", All(), [.. Enumerable.Repeat(Tab, tabs), key, Space]);
            }
        }
        Hand("Down from the last link", new() { Text = "Two", Buttons = { new TaskDialogCommandLinkButton("One"), new TaskDialogCommandLinkButton("Two"), TaskDialogButton.Cancel } }, Down, Down, Enter);
        Hand("Tab from a link", new() { Text = "Two", Buttons = { new TaskDialogCommandLinkButton("One"), new TaskDialogCommandLinkButton("Two"), TaskDialogButton.Cancel } }, Tab, Enter);
        Hand("two Tabs from a link", new() { Text = "Two", Buttons = { new TaskDialogCommandLinkButton("One"), new TaskDialogCommandLinkButton("Two"), TaskDialogButton.Cancel } }, Tab, Tab, Enter);
        Hand("Enter on what shows more", All(), Tab, Tab, Tab, Enter);
        Hand("the default button off at once", new() { Text = "Off", Buttons = { new TaskDialogButton("Off") { Enabled = false }, TaskDialogButton.No } }, Enter);
        Hand("Tab and Enter", new() { Text = "Two", Buttons = { TaskDialogButton.Yes, TaskDialogButton.No } }, Tab, Enter);
        Hand("Down between links and Enter", new() { Text = "Two", Buttons = { new TaskDialogCommandLinkButton("One"), new TaskDialogCommandLinkButton("Two"), TaskDialogButton.Cancel } }, Down, Enter);
        Hand("Up from the first link", new() { Text = "Two", Buttons = { new TaskDialogCommandLinkButton("One"), new TaskDialogCommandLinkButton("Two"), TaskDialogButton.Cancel } }, Up, Enter);
        Hand("Tab through all", new() { Text = "All", RadioButtons = { new TaskDialogRadioButton("One"), new TaskDialogRadioButton("Two") }, Expander = new TaskDialogExpander("More"), Verification = "Tick", Buttons = { TaskDialogButton.Yes, TaskDialogButton.No } }, Tab, Tab, Space, Tab, Space, Tab, Down, Tab, Enter);
        Hand("the choices by Down", new() { Text = "All", RadioButtons = { new TaskDialogRadioButton("One"), new TaskDialogRadioButton("Two") } }, Tab, Down, Up, Enter);
        Hand("Enter on the box to tick", new() { Text = "All", Verification = "Tick" }, Tab, Enter, Space, Tab, Enter);
        Hand("F1", new() { Text = "Help", Buttons = { TaskDialogButton.OK, TaskDialogButton.Help } }, F1, Tab, Enter, Shift, Escape);
        Hand("a link in its text", new() { Text = "See <a href=\"one\">the first</a> or <a href=\"two\">the second</a>.", EnableLinks = true }, Tab, Enter, Tab, Enter, Tab, Enter);
        Hand("a button's letter", new() { Text = "Letters", Buttons = { new TaskDialogButton("&First"), new TaskDialogButton("&Second") } }, 'S');
        TaskDialogButton stays = new("Stays", allowCloseDialog: false);
        Hand("a button that keeps it", new() { Text = "Stay", Buttons = { stays, TaskDialogButton.Close } }, Enter, Enter, Tab, Enter);

        static void Hand(string asked, TaskDialogPage page, params ushort[] keys) => Shown($"keys: {asked}", Hearing(page), _ =>
        {
            foreach (ushort key in keys)
            {
                Typing.Key(key);
                Typing.Pump(2);
            }
        }, tellsHeard: true);
    }

    /// <summary>What a program changes while it is there, and one that goes on to another page.</summary>
    private static void Changes()
    {
        TaskDialogButton first = new("First", allowCloseDialog: false), second = new("Second");
        TaskDialogPage page = new() { Heading = "Before", Text = "Short.", Icon = TaskDialogIcon.Information, ProgressBar = new TaskDialogProgressBar(), Buttons = { first, second }, Verification = "Tick", Expander = new TaskDialogExpander("More") };
        Shown("before it changes", page, _ =>
        {
            Step("a longer text", () => page.Text = Long[..200]);
            Step("a longer heading", () => page.Heading = Long[..80]);
            Step("another icon", () => page.Icon = TaskDialogIcon.Error);
            Step("a button off", () => second.Enabled = false);
            Step("one with a shield", () => first.ShowShieldIcon = true);
            Step("a bar that goes on by itself", () => page.ProgressBar!.State = TaskDialogProgressBarState.Marquee);
            Step("one that failed", () => (page.ProgressBar!.State, page.ProgressBar.Value) = (TaskDialogProgressBarState.Error, 50));
            Step("more to see, seen", () => page.Expander!.Text = "More\nthan\nbefore");
            Step("a title", () => page.Caption = "Another");
            second.Enabled = true;

            void Step(string what, Action does)
            {
                does();
                Typing.Pump();
                Program.Tell($"changed: {what}", $"{Laid(page)} titled '{TextOf(page.BoundDialog!.Handle)}'");
            }
        });
        TaskDialogButton next = new("Next", allowCloseDialog: false);
        TaskDialogPage two = Hearing(new() { Heading = "Two", Text = "The second page.", Buttons = { TaskDialogButton.Close } }), one = Hearing(new() { Text = "The first.", Buttons = { next } });
        next.Click += (_, _) => one.Navigate(two);
        Heard.Clear();
        one.Created += (_, _) => Later(() =>
        {
            next.PerformClick();
            Later(() =>
            {
                Program.Tell("on another page", Laid(two));
                two.Buttons[0].PerformClick();
            });
        });
        TaskDialogButton answer = TaskDialog.ShowDialog(one);
        Program.Tell("gone on to another page", $"{string.Join(", ", Heard)} = {answer.Text}");
    }

    private static void Later(Action does)
    {
        System.Windows.Forms.Timer after = new() { Interval = 80 };
        after.Tick += (_, _) =>
        {
            after.Dispose();
            does();
        };
        after.Start();
    }
}
