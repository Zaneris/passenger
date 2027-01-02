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
}
