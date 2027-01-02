namespace Win32Asks;

/// <summary>Sentences in Hebrew and Arabic with what stands in real ones: a full stop, a number, brackets, a date, a path, a word of English; and one of English. How each is
/// drawn, and where the caret stands in it and goes by the keys, in a text box and a rich one, read from the left and from the right.</summary>
internal static class Sentences
{
    public static readonly (string Name, string Text)[] All =
    [
        ("hebrew", "שלום, יש לך 12 ספרים."), ("hebrew path", @"הקובץ C:\Temp\a.txt נשמר (3 עותקים) ב-14/02/2024."), ("arabic", "السلام عليكم، لديك 12 رسالة."),
        ("arabic path", @"حفظ الملف C:\Temp\a.txt (نسخة 3) في 14/02/2024."), ("mixed", "Save \"שלום\" now?"), ("english", "Version 2.0 (beta)."), ("sum", "מחיר: 1,234.50 ₪ + 5% = ?"),
    ];

    private const ushort Left = 0x25, Right = 0x27, Home = 0x24, End = 0x23, Shift = 0x10;

    public static void Ask()
    {
        foreach (bool turned in new[] { false, true })
        {
            foreach (bool rich in new[] { false, true })
            {
                foreach ((string name, string text) in All)
                {
                    Asked($"{(rich ? "rich" : "text")}, {(turned ? "from the right" : "from the left")}, {name}", rich, turned, text);
                }
            }
        }
    }

    private static void Asked(string asked, bool rich, bool turned, string text)
    {
        // So large that no letter is as narrow as the steps beside its edges, whichever face has it.
        const int Size = 24, Beside = 2;
        using Form form = new() { Text = "Sentences", StartPosition = FormStartPosition.Manual, Location = new Point(10, 200), ClientSize = new Size(1100, 100), TopMost = true };
        TextBoxBase box = rich ? new RichTextBox { Multiline = false } : new TextBox();
        (box.Font, box.Bounds, box.RightToLeft) = (new Font("Segoe UI", Size), new Rectangle(10, 10, 1080, 60), turned ? RightToLeft.Yes : RightToLeft.No);
        form.Controls.Add(box);
        form.Show();
        form.Activate();
        box.Text = text;
        box.Focus();
        Typing.Pump();
        int[] places = [.. Enumerable.Range(0, text.Length).Select(at => box.GetPositionFromCharIndex(at).X)];
        Program.Tell($"{asked}: from the left", string.Join(' ', Enumerable.Range(0, text.Length).OrderBy(at => places[at]).ThenBy(at => at)));
        Program.Tell($"{asked}: a press left and right of each edge", string.Join(' ', places.Select(x => $"{Under(x - Beside)}/{Under(x + Beside)}")));
        Program.Tell($"{asked}: a press beside the line", $"{Under(3)} {Under(1070)}");
        foreach ((string key, ushort vk, int start) in new[] { ("Right", Right, 0), ("Left", Left, text.Length), ("Left from the start", Left, 0), ("Right from the end", Right, text.Length) })
        {
            box.Select(start, 0);
            List<int> gone = [];
            for (int i = 0; i < 12; i++)
            {
                Typing.Key(vk);
                Typing.Pump(1);
                gone.Add(box.SelectionStart);
            }
            Program.Tell($"{asked}: by {key}", string.Join(' ', gone));
        }
        box.Select(4, 0);
        Typing.Key(End, Shift);
        Typing.Pump(1);
        Program.Tell($"{asked}: End with Shift from 4", $"{box.SelectionStart}+{box.SelectionLength}");
        box.Select(4, 0);
        Typing.Key(Home);
        Typing.Pump(1);
        Program.Tell($"{asked}: Home from 4", box.SelectionStart);

        int Under(int x) => box.GetCharIndexFromPosition(new Point(x, 20));
    }

    /// <summary>Lines whose letters every face has alike, so a picture of them can be held: read from the right their last signs stand first.</summary>
    private static readonly string[] Latin = ["Version 2.0 (beta)???", @"C:\Temp\a.txt, 14/02/2024 [2]!!!", "\"Save\" 12 now...", "(a) + 5% = ???", "One, two: three;;;", "Four???", "<Five> six!!!"];

    /// <summary>What the controls are given now.</summary>
    private static string[] given = Latin;

    /// <summary>Each control that writes, with lines of Latin letters read from the right.</summary>
    public static IEnumerable<(string Name, Func<Control> Make)> Pictured => Pictures("latin", Latin, [true]);

    /// <summary>The same with the sentences, read either way: for the eye alone, as each system lends other letters.</summary>
    public static IEnumerable<(string Name, Func<Control> Make)> ForTheEye => Pictures("sentences", [.. All.Select(each => each.Text)], [false, true]);

    private static IEnumerable<(string Name, Func<Control> Make)> Pictures(string name, string[] lines, bool[] ways) =>
        from turned in ways
        from kind in Kinds
        select ($"{(turned ? "turned" : "plain")}-{name}-{kind.Name}", (Func<Control>)(() =>
        {
            given = lines;
            Control control = kind.Made();
            control.Font = new Font("Segoe UI", 9);
            control.RightToLeft = turned ? RightToLeft.Yes : RightToLeft.No;
            kind.After?.Invoke(control);
            return control;
        }));

    private static string Whole => string.Join("\r\n", given);

    private static readonly (string Name, Func<Control> Made, Action<Control>? After)[] Kinds =
    [
        ("text", () => new TextBox { Multiline = true, Size = new Size(330, 130) }, made => { made.Text = Whole; ((TextBox)made).Select(0, 0); }),
        ("chosen", () => new TextBox { Multiline = true, HideSelection = false, Size = new Size(330, 130) }, made => { made.Text = Whole; ((TextBox)made).Select(3, 45); }),
        ("wrapped", () => new TextBox { Multiline = true, Size = new Size(150, 130) }, made => { made.Text = Whole; ((TextBox)made).Select(0, 0); }),
        ("rich", () => new RichTextBox { Size = new Size(330, 140) }, made => made.Text = Whole),
        ("rich-chosen", () => new RichTextBox { HideSelection = false, Size = new Size(330, 140) }, made => { made.Text = Whole; ((RichTextBox)made).Select(3, 45); }),
        ("label", () => new Label { Size = new Size(330, 130) }, made => made.Text = Whole), ("label-gdiplus", () => new Label { UseCompatibleTextRendering = true, Size = new Size(330, 130) }, made => made.Text = Whole),
        ("button", () => new Button { Size = new Size(330, 30), Text = given[1] }, null), ("button-system", () => new Button { FlatStyle = FlatStyle.System, Size = new Size(330, 30), Text = given[1] }, null),
        ("check", () => new CheckBox { Size = new Size(330, 24), Text = given[3], Checked = true }, null), ("radio", () => new RadioButton { Size = new Size(330, 24), Text = given[0], Checked = true }, null),
        ("group", () => new GroupBox { Size = new Size(330, 60), Text = given[0] }, null), ("link", () => new LinkLabel { Size = new Size(330, 24), Text = given[0], LinkArea = new LinkArea(6, 5) }, null),
        ("list", () => new ListBox { Size = new Size(330, 120) }, made => { ((ListBox)made).Items.AddRange([.. given]); ((ListBox)made).SelectedIndex = 1; }),
        ("checked", () => new CheckedListBox { Size = new Size(330, 140) }, made => ((CheckedListBox)made).Items.AddRange([.. given])),
        ("combo", () => new ComboBox { Width = 330, DropDownStyle = ComboBoxStyle.DropDownList }, made => { ((ComboBox)made).Items.Add(given[1]); ((ComboBox)made).SelectedIndex = 0; }),
        ("tree", () => new TreeView { Size = new Size(330, 160) }, made => { foreach (string text in given) { ((TreeView)made).Nodes.Add(text); } }),
        ("view", () => new ListView { View = View.Details, Size = new Size(330, 180) }, made => { ListView view = (ListView)made; view.Columns.Add(given[0], 300); foreach (string text in given) { view.Items.Add(text); } }),
        ("icons", () => new ListView { View = View.LargeIcon, Size = new Size(330, 120) }, made => { foreach (string text in given) { ((ListView)made).Items.Add(text); } }),
        ("tabs", () => new TabControl { Size = new Size(330, 60) }, made => { ((TabControl)made).TabPages.Add(given[0]); ((TabControl)made).TabPages.Add(given[5]); }),
        ("grid", () => new DataGridView { Size = new Size(360, 190), RowHeadersWidth = 30 }, made => { DataGridView grid = (DataGridView)made; grid.Columns.Add("a", given[0]); grid.Columns[0].Width = 310; foreach (string text in given) { grid.Rows.Add(text); } grid.ClearSelection(); }),
        ("strip", () => new ToolStrip { Dock = DockStyle.None, AutoSize = false, Size = new Size(330, 25) }, made => { ((ToolStrip)made).Items.Add(given[0]); ((ToolStrip)made).Items.Add(given[5]); }),
        ("status", () => new StatusStrip { Dock = DockStyle.None, AutoSize = false, Size = new Size(330, 25) }, made => ((StatusStrip)made).Items.Add(given[1])),
    ];
}
