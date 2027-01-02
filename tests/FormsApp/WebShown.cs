namespace FormsApp;

/// <summary>What a page's scripts may call, one of which looks into the page that waits for it.</summary>
[System.Runtime.InteropServices.ComVisible(true)]
public sealed class ForPages(WebBrowser browser)
{
    public int Till { get; set; } = 3;

    public string Greet(string name, int times) => string.Join(' ', Enumerable.Repeat($"Hello {name}", times));

    /// <summary>A text as it came, whose length and ends are said.</summary>
    public string Back(string text)
    {
        Program.Say($"came {text.Length} {Codes(text[..8])} {Codes(text[^8..])}");
        return text;

        static string Codes(string part) => string.Join('.', part.Select(letter => (int)letter));
    }

    public string Title() => $"{browser.Document!.InvokeScript("eval", ["document.title"])}";

    public void Fails() => throw new InvalidOperationException("no till is open");

    internal string Secret() => "not a page's";
}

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
        // What only the page itself can answer: the app waits for it meanwhile.
        text.Click += (_, _) => Program.Say($"the page is of '{browser.Document!.Domain}'");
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
        if (what == "called")
        {
            browser.ObjectForScripting = new ForPages(browser);
        }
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
        Label over = new() { Text = "Over", BackColor = Color.Lime, Location = new Point(50, 60), Size = new Size(100, 40), Visible = false };
        over.Click += (_, _) => Program.Say("over pressed");
        tabs.TabPages[0].Controls.Add(over);
        over.BringToFront();
        MenuStrip menu = new();
        ToolStripMenuItem file = new("File", null, new ToolStripMenuItem("New"), new ToolStripMenuItem("Open"), new ToolStripMenuItem("Save"), new ToolStripMenuItem("Close"));
        menu.Items.Add(file);
        form.Controls.AddRange([tabs, menu]);
        form.MainMenuStrip = menu;
        ContextMenuStrip context = new();
        context.Items.AddRange([new ToolStripMenuItem("Cut"), new ToolStripMenuItem("Copy"), new ToolStripMenuItem("Paste")]);
        ToolTip tip = new();
        WebBrowser? second = null;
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
                case ["over" or "over-off"]:
                    over.Visible = asked[0] == "over";
                    Program.Say($"over at {over.PointToScreen(default).X},{over.PointToScreen(default).Y},{over.Width},{over.Height}");
                    break;
                case ["field"]:
                    TextBox field = new() { Dock = DockStyle.Bottom };
                    field.TextChanged += (_, _) => Program.Say($"field '{field.Text}'");
                    field.MouseDown += (_, _) => Program.Say("field pressed");
                    form.Controls.Add(field);
                    Program.Say($"field at {field.PointToScreen(default).X},{field.PointToScreen(default).Y},{field.Width},{field.Height}");
                    break;
                case ["object"]:
                    browser.ObjectForScripting = new ForPages(browser);
                    break;
                case ["titles"]:
                    browser.DocumentTitleChanged += (_, _) => Program.Say($"titled '{browser.DocumentTitle}' and '{browser.Document?.Title}'");
                    break;
                case ["second", { } where]:
                    // Another page beside the first, in a view of its own.
                    second = new WebBrowser { Bounds = new Rectangle(200, 120, 200, 120), ScriptErrorsSuppressed = true };
                    second.DocumentTitleChanged += (_, _) => Program.Say($"second titled '{second.DocumentTitle}'");
                    tabs.TabPages[0].Controls.Add(second);
                    second.BringToFront();
                    second.Navigate(where);
                    break;
                case ["second-off"]:
                    second!.Dispose();
                    break;
                case ["elements"]:
                    // Gone through as apps do, by foreach and by their number, and counted again once the page has one more.
                    HtmlDocument whole = browser.Document!;
                    (int links, int named) = (0, 0);
                    foreach (HtmlElement each in whole.Links)
                    {
                        links += each is null ? 0 : 1;
                    }
                    for (int i = 0; i < whole.All.Count; i++)
                    {
                        named += whole.All[i]?.Id == "last" ? 1 : 0;
                        i += i > 20 && i < whole.All.Count - 20 ? 9 : 0;
                    }
                    whole.InvokeScript("more");
                    Program.Say($"elements {links} {named} {whole.Links.Count} {whole.Links[links]?.Id} through {whole.InvokeScript("asked")}");
                    break;
                case ["go", { } where]:
                    browser.Navigate(where);
                    break;
                case ["menu-heard"]:
                    // The page's menu is called off as it is about to come, which an app does where it has one of its own.
                    browser.Document!.ContextMenuShowing += (_, e) =>
                    {
                        Program.Say($"menu asked for on {browser.Document.GetElementFromPoint(e.ClientMousePosition)?.TagName}");
                        e.ReturnValue = browser.IsWebBrowserContextMenuEnabled is false;
                    };
                    break;
                case ["menu-own"]:
                    ContextMenuStrip own = new();
                    own.Items.Add("Of the app");
                    own.Opened += (_, _) => Program.Say("own menu");
                    (browser.IsWebBrowserContextMenuEnabled, browser.ContextMenuStrip) = (false, own);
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

    /// <summary>The form to be tried with a page of parts, which the app hears of and whose own menu it has in the place of the browser's.</summary>
    public static Form Heard()
    {
        Form form = Tries();
        WebBrowser browser = Last!;
        ContextMenuStrip own = new();
        own.Items.Add("Of the app");
        own.Opened += (_, _) => Program.Say($"own menu at {own.Left},{own.Top}");
        (browser.IsWebBrowserContextMenuEnabled, browser.ContextMenuStrip, browser.ScrollBarsEnabled) = (false, own, false);
        browser.DocumentCompleted += (_, _) =>
        {
            HtmlDocument page = browser.Document!;
            page.Click += (_, e) => Program.Say($"page click {e.MouseButtonsPressed} at {e.ClientMousePosition.X},{e.ClientMousePosition.Y} on {page.GetElementFromPoint(e.ClientMousePosition)?.Id}");
            if (page.GetElementById("go") is not { } go || page.GetElementById("name") is not { } name)
            {
                return;
            }
            go.Click += (_, e) => Program.Say($"go click {e.EventType} name '{name.GetAttribute("value")}'");
            name.KeyDown += (_, e) => Program.Say($"name key {e.KeyPressedCode} shift {e.ShiftKeyPressed}");
            name.AttachEventHandler("onchange", (_, _) => Program.Say($"name changed to '{name.GetAttribute("value")}'"));
            go.MouseEnter += (_, _) => Program.Say("go entered");
            Program.Say("heard");
        };
        browser.DocumentText = """
            <title>Heard</title><body style="margin:0;height:2000px"><div style="height:40px"></div><input id="name" value="old" style="position:absolute;left:20px;top:20px;width:160px;height:24px">
            <button id="go" style="position:absolute;left:20px;top:80px;width:160px;height:40px">Go</button></body>
            """;
        return form;
    }

    /// <summary>Does something with the form made to be tried.</summary>
    public static Action<string[]> Does { get; private set; } = _ => { };
}
