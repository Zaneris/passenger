namespace FormsApp;

/// <summary>A form with a web page in it, saying each event of the page's as it comes.</summary>
internal static class WebShown
{
    /// <param name="what">"stays": a page to go on from, which leaves for nowhere but a file; "closes": a form that closes as its page is there.</param>
    public static void Run(string what)
    {
        using Form form = Made(what, "<title>Words</title>Hello");
        Application.Run(form);
        Program.Say("form ends");
    }

    /// <summary>The browser of the form made last.</summary>
    public static WebBrowser? Last { get; private set; }

    public static Form Made(string what, string page)
    {
        Form form = new() { Text = "Web", ClientSize = new Size(400, 300), StartPosition = FormStartPosition.Manual, Location = new Point(200, 150) };
        WebBrowser browser = Last = new() { Location = new Point(20, 30), Size = new Size(300, 200), ScriptErrorsSuppressed = true };
        Button text = new() { Text = "Text", Location = new Point(20, 250) };
        text.Click += (_, _) => Program.Say($"text of {browser.DocumentText.Length > 0} letters");
        browser.Navigating += (_, e) =>
        {
            e.Cancel = !(e.Url!.IsFile || e.Url.Scheme == "about");
            Program.Say($"leaving for {Name(e.Url)}{(e.Cancel ? ", refused" : "")}");
        };
        browser.Navigated += (_, e) => Program.Say($"at {Name(e.Url)}");
        browser.NewWindow += (_, e) =>
        {
            Program.Say("a window asked for");
            e.Cancel = true;
        };
        browser.DocumentCompleted += (_, e) =>
        {
            Program.Say($"there {Name(e.Url)} '{browser.DocumentTitle}' {browser.ReadyState} back {browser.CanGoBack} text {browser.DocumentText}");
            if (what == "closes")
            {
                form.Close();
            }
        };
        // What drops from it lies over the page.
        ComboBox choices = new() { Location = new Point(120, 4), DropDownStyle = ComboBoxStyle.DropDownList };
        choices.Items.AddRange(["one", "two", "three"]);
        form.Controls.AddRange([choices, browser, text]);
        browser.DocumentText = page;
        return form;

        static string Name(Uri? address) => address is { IsFile: true } ? Path.GetFileName(address.LocalPath) : $"{address}";
    }

    /// <summary>A form as apps have them, a menu above and the page in a tab, for what lies over a page and what becomes of it as the form changes.</summary>
    public static Form Tries()
    {
        Form form = new() { Text = "Tries", ClientSize = new Size(500, 360), StartPosition = FormStartPosition.Manual, Location = new Point(150, 100) };
        TabControl tabs = new() { Dock = DockStyle.Fill };
        tabs.TabPages.Add("Page");
        tabs.TabPages.Add("Other");
        WebBrowser browser = Last = new() { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
        browser.DocumentCompleted += (_, e) => Program.Say($"there {e.Url} '{browser.DocumentTitle}' {browser.Width}x{browser.Height}");
        tabs.TabPages[0].Controls.Add(browser);
        MenuStrip menu = new();
        ToolStripMenuItem file = new("File", null, new ToolStripMenuItem("New"), new ToolStripMenuItem("Open"), new ToolStripMenuItem("Save"), new ToolStripMenuItem("Close"));
        menu.Items.Add(file);
        form.Controls.AddRange([tabs, menu]);
        form.MainMenuStrip = menu;
        ContextMenuStrip context = new();
        context.Items.AddRange([new ToolStripMenuItem("Cut"), new ToolStripMenuItem("Copy"), new ToolStripMenuItem("Paste")]);
        ToolTip tip = new();
        Form asks = new() { Text = "Asks", ClientSize = new Size(220, 90), StartPosition = FormStartPosition.CenterParent };
        asks.Controls.Add(new Label { Text = "Over the page?", Location = new Point(20, 20), AutoSize = true });
        Does = asked =>
        {
            switch (asked)
            {
                case ["tip"]:
                    tip.Show("A tip over the page", browser, 60, 60, 20000);
                    break;
                case ["tip-off"]:
                    tip.Hide(browser);
                    break;
                case ["menu"]:
                    file.ShowDropDown();
                    break;
                case ["menu-off"]:
                    file.HideDropDown();
                    break;
                case ["context"]:
                    context.Show(browser, 80, 60);
                    break;
                case ["context-off"]:
                    context.Close();
                    break;
                case ["dialog"]:
                    form.BeginInvoke(() => Program.Say($"dialog {asks.ShowDialog(form)}"));
                    break;
                case ["dialog-off"]:
                    asks.DialogResult = DialogResult.OK;
                    break;
                case ["tab", { } which]:
                    tabs.SelectedIndex = int.Parse(which);
                    break;
                case ["size", { } wide, { } high]:
                    form.ClientSize = new Size(int.Parse(wide), int.Parse(high));
                    break;
                case ["go", { } where]:
                    browser.Navigate(where);
                    break;
                case ["close"]:
                    form.Close();
                    break;
            }
            Program.Say($"did {string.Join(' ', asked)}: page {browser.Width}x{browser.Height} {(form.IsDisposed ? "gone" : browser.Visible ? "shown" : "hidden")}");
        };
        browser.DocumentText = "<title>Tried</title><body style='margin:0;background:linear-gradient(#fc8,#8cf)'><h1>Under it all</h1></body>";
        return form;
    }

    /// <summary>Does something with the form made to be tried.</summary>
    public static Action<string[]> Does { get; private set; } = _ => { };
}
