using System.Text;

namespace Win32Asks;

/// <summary>What a WebBrowser says in the very next line of the app, before a message is taken, and what it says of a page in the least asked of its members.</summary>
internal static partial class Pages
{
    private const string Words = "<html><head><title>Words</title></head><body>Hello</body></html>";

    private static string Bytes() => browser.DocumentStream is { } stream ? Convert.ToHexString(((MemoryStream)stream).ToArray()) : "none";

    /// <summary>What it did before it came back, a bar, and what came with the app's messages.</summary>
    private static void AtOnce(string asked, Action does) => Step(asked, () =>
    {
        does();
        Once("|");
    });

    /// <summary>Internet Explorer tells of its state up to eight times in a row, which is one thing to an app.</summary>
    private static void Once(string what)
    {
        if (Log is not [.., var last] || last != what)
        {
            Log.Add(what);
        }
    }

    private static void Begin(Form form)
    {
        browser = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
        browser.Navigated += (_, e) => Once($"navigated {Of(e.Url)}");
        browser.DocumentCompleted += (_, e) => Once($"completed {Of(e.Url)}");
        browser.DocumentTitleChanged += (_, _) => Once("title");
        browser.FileDownload += (_, _) => Once("download");
        browser.StatusTextChanged += (_, _) => Once($"status '{Shown(browser.StatusText)}'");
        browser.EncryptionLevelChanged += (_, _) => Once($"encryption {browser.EncryptionLevel}");
        browser.ProgressChanged += (_, e) => Once($"progress {e.CurrentProgress} of {e.MaximumProgress}");
        form.Controls.Add(browser);
    }

    private static string Shown(string text) => text.Replace(new Uri(folder).AbsoluteUri, "FOLDER", StringComparison.OrdinalIgnoreCase).Replace(folder, "FOLDER", StringComparison.OrdinalIgnoreCase);

    private static void AskNextLine(string when)
    {
        Tell($"{when}: text", () => browser.DocumentText);
        Tell($"{when}: address", () => Of(browser.Url));
        Tell($"{when}: state", () => $"{browser.ReadyState} {browser.IsBusy}");
        Tell($"{when}: title", () => browser.DocumentTitle);
        Tell($"{when}: document", () => browser.Document is { } there ? $"body {(there.Body is null ? "none" : there.Body.InnerHtml ?? "empty")}" : "none");
    }

    public static void AskStates()
    {
        folder = Directory.CreateTempSubdirectory("states-").FullName;
        using (Form alone = new() { ClientSize = new Size(400, 300) })
        {
            browser = new WebBrowser { DocumentText = Words };
            AskNextLine("a text given to one that nothing holds");
            browser.DocumentText = "second";
            AskNextLine("and another");
            browser.Dispose();
            browser = new WebBrowser { DocumentText = string.Empty };
            AskNextLine("no text given to one that nothing holds");
            browser.Dispose();
        }
        string first = Path.Combine(folder, "first.html");
        File.WriteAllText(first, Words);
        using (Form other = new() { ClientSize = new Size(400, 300) })
        {
            Begin(other);
            browser.Navigating += (_, e) => Once($"navigating {Of(e.Url)}");
            other.Show();
            AtOnce("the first place a file", () =>
            {
                browser.Navigate(first);
                Once($"and then {browser.DocumentText} {Of(browser.Url)} {browser.ReadyState}");
                browser.Navigate(first);
            });
        }
        using Form form = new() { ClientSize = new Size(400, 300) };
        Begin(form);
        browser.Navigating += (_, e) => Once($"navigating {Of(e.Url)}");
        Step("shown", form.Show);
        AtOnce("a text", () => browser.DocumentText = Words);
        AskNextLine("once it is there");
        browser.DocumentText = "<p>another</p>";
        AskNextLine("another in the next line");
        Settle();
        AtOnce("nothing", () => browser.DocumentText = string.Empty);
        AskNextLine("once nothing is there");
        AtOnce("the text again", () => browser.DocumentText = Words);
        AtOnce("made anew", browser.Refresh);
        AskNextLine("once made anew");
        AtOnce("made anew wholly", () => browser.Refresh(WebBrowserRefreshOption.Completely));
        browser.Document!.Body!.InnerHtml = "changed";
        Tell("the text once it was changed", () => browser.DocumentText);
        AtOnce("made anew once changed", browser.Refresh);
        Tell("the text then", () => browser.DocumentText);
        foreach (bool ofAFile in new[] { false, true })
        {
            const string Editable = "<html><head><script>function edits(){document.designMode='On';}</script></head><body>as given</body></html>";
            string edited = Path.Combine(folder, "edited.html");
            File.WriteAllText(edited, Editable);
            if (ofAFile)
            {
                browser.Navigate(edited);
            }
            else
            {
                browser.DocumentText = Editable;
            }
            Settle();
            browser.Document!.InvokeScript("edits");
            Settle();
            browser.Document!.Body!.InnerHtml = "edited";
            Tell($"{(ofAFile ? "a file" : "a text")} edited in its design", () => browser.DocumentText.Contains("edited", StringComparison.Ordinal));
        }
        browser.DocumentText = "gone";
        Settle();
        string file = Path.Combine(folder, "file.html"), marked = Path.Combine(folder, "marked.html");
        File.WriteAllBytes(file, Encoding.UTF8.GetBytes("<html><head>\r\n<title>File</title>\n</head></html>"));
        File.WriteAllBytes(marked, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("<!doctype html><title>\u00e9</title>")]);
        AtOnce("a file", () => browser.Navigate(file));
        Tell("its bytes", Bytes);
        AtOnce("it made anew", browser.Refresh);
        AtOnce("one with a mark", () => browser.Navigate(marked));
        Tell("its own bytes", Bytes);
        Tell("its kind", () => browser.DocumentType);
        browser.Document!.Body!.InnerHtml = "changed";
        Tell("its bytes once it was changed", Bytes);
        string held = Directory.CreateDirectory(Path.Combine(folder, "held")).FullName;
        AtOnce("a folder", () => browser.Navigate(held));
        Tell("its document", () => browser.Document is null ? "none" : "one");
        bool isAsked = false;
        browser.Navigating += (_, e) => (isAsked, e.Cancel) = (true, true);
        // Where the person's own begins is nobody's to tell, and nothing goes there.
        foreach ((string name, Action goes) in new (string, Action)[] { ("home", browser.GoHome), ("to search", browser.GoSearch) })
        {
            isAsked = false;
            string threw = "nothing";
            try
            {
                goes();
            }
            catch (Exception e) when (IsTold(e))
            {
                threw = e.GetType().Name;
            }
            Settle();
            Program.Tell($"gone {name}", $"asked {isAsked}, threw {threw}");
        }
        form.Close();
        Directory.Delete(folder, recursive: true);
    }

    private static HtmlElement Root(HtmlDocument page) => page.GetElementsByTagName("html")[0]!;

    private static HtmlDocument Given(string html)
    {
        browser.DocumentText = html;
        Settle();
        return browser.Document!;
    }

    /// <summary>The members of a page's document, elements and windows that apps ask least.</summary>
    public static void AskLeast()
    {
        folder = Directory.CreateTempSubdirectory("least-").FullName;
        using Form form = new() { ClientSize = new Size(400, 300) };
        Begin(form);
        form.Show();
        Settle();
        HtmlDocument page = Given("<html><body><p id='para1' name='called'>One</p><div id='empty'></div><div id='off' disabled='true'>Off</div><a id='link' href='#'>a</a><input id='box' tabindex='3'></body></html>");
        foreach (string id in new[] { "para1", "PARA1", "called", "none", string.Empty })
        {
            Tell($"by '{id}'", () => page.GetElementById(id) is { } found ? found.Id : null);
        }
        foreach (string tag in new[] { string.Empty, "TagName", "h1", "<b>", "<input name='field' type='hidden'>", "two words" })
        {
            Tell($"made of '{tag}'", () => page.CreateElement(tag) is { } made ? $"{made.TagName} body {(made.Document is null ? "no document" : made.Document.Body is null ? "none" : "one")} parent {made.Parent?.TagName ?? "none"} {made.OuterHtml}" : null);
        }
        foreach (string id in new[] { "para1", "empty", "off", "link", "box" })
        {
            HtmlElement each = page.GetElementById(id)!;
            Tell($"{id}: tab, enabled", () => $"{each.TabIndex} {each.Enabled}");
            Tell($"{id}: scrolled", () => $"{each.ScrollRectangle.Width > 0} {each.ScrollRectangle.Height > 0} {each.ScrollLeft} {each.ScrollTop}");
        }
        foreach (Point at in new Point[] { new(0, 0), new(5, 20), new(200, 280), new(-5, -5), new(5000, 5000) })
        {
            Tell($"at {at.X},{at.Y}", () => page.GetElementFromPoint(at)?.TagName);
        }
        Tell("the default letters", () => page.DefaultEncoding.Length > 0);
        Tell("the letters", () => page.Encoding);
        foreach (string letters in new[] { "utf-8", "UTF-8", "windows-1252", "none" })
        {
            Tell($"letters {letters}", () =>
            {
                page.Encoding = letters;
                return page.Encoding;
            });
        }
        Tell("from the right", () => page.RightToLeft);
        foreach (bool from in new[] { true, false })
        {
            Tell($"from the right {from}", () =>
            {
                page.RightToLeft = from;
                return $"{page.RightToLeft} '{Root(page).GetAttribute("dir")}' '{page.Body!.GetAttribute("dir")}'";
            });
        }
        foreach (string command in new[] { "SelectAll", "NoSuchCommand", string.Empty })
        {
            Tell($"command '{command}'", () =>
            {
                page.ExecCommand(command, false, null!);
                return "done";
            });
        }
        HtmlElement one = page.GetElementById("para1")!, box = page.GetElementById("box")!;
        foreach ((string name, Action does) in new (string, Action)[]
        {
            ("an attribute without a name", () => one.GetAttribute(null!)), ("an attribute with an empty one", () => one.GetAttribute(string.Empty)), ("set without a name", () => one.SetAttribute(null!, "a")), ("set with an empty one", () => one.SetAttribute(string.Empty, "a")),
            ("html in a box", () => box.InnerHtml = "a"), ("text in a box", () => box.InnerText = "a"), ("html of the root", () => Root(page).InnerHtml = "a"), ("text of the root", () => Root(page).InnerText = "a"),
            ("the root's outer html", () => Root(page).OuterHtml = "a"), ("the root's outer text", () => Root(page).OuterText = "a"), ("tags without a name", () => page.GetElementsByTagName(null!)),
            ("beside nowhere", () => one.InsertAdjacentElement((HtmlElementInsertionOrientation)9, page.CreateElement("b")!)), ("by no id", () => page.GetElementById(null!)), ("made of nothing", () => page.CreateElement(null!)), ("a domain", () => page.Domain = "example.org"),
        })
        {
            Tell(name, () =>
            {
                does();
                return "done";
            });
        }
        foreach (string style in new[] { "name: value", "color:red;name:value", "COLOR: Red", "value" })
        {
            Tell($"style {style}", () =>
            {
                one.Style = style;
                return one.Style;
            });
        }
        HtmlWindow window = page.Window!;
        Tell("who opened it", () => window.Opener is null ? "nobody" : "one");
        Tell("whose frame it is", () => window.WindowFrameElement is null ? "nobody's" : "one's");
        HtmlDocument opened = page.OpenNew(false)!;
        Tell("opened anew", () => $"same {opened == page} all {opened.All.Count} body {(opened.Body is null ? "none" : "one")} at {opened.Url} there {browser.Document == page} {browser.Document == opened}");
        Tell("the page after that", () => $"all {page.All.Count} body {page.Body?.InnerHtml ?? "none"} text {browser.DocumentText.Length > 0}");
        opened.Write("<p id='w'>written</p>");
        Tell("written into it", () => $"all {opened.All.Count} body {opened.Body?.InnerText ?? "none"} there {browser.Document!.Body?.InnerText ?? "none"} {browser.Document == page} {browser.Document == opened} {browser.ReadyState}");
        Settle();
        Tell("a moment later", () => $"body {opened.Body?.InnerText ?? "none"} there {browser.Document!.Body?.InnerText ?? "none"} found {browser.Document.GetElementById("w") is not null} {browser.Document == page} {browser.Document == opened} {browser.ReadyState} at {Of(browser.Url)}");
        Given("<html><frameset rows='1,1'><frame id='1' name='1'><frame id='2' name='2'></frameset></html>");
        Tell("frames", () => $"{browser.Document!.Window!.Frames!.Count} same {browser.Document.Window.Frames[0]!.Parent == browser.Document.Window} {browser.Document.Window.Frames[0] == browser.Document.Window.Frames[0]} "
            + $"{browser.Document.Window.Frames[0]!.WindowFrameElement?.Id} {browser.Document.Window.Frames[0]!.Name}");
        form.Close();
        Directory.Delete(folder, recursive: true);
    }
}
