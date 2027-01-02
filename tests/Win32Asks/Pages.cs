using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>What Windows Forms' WebBrowser tells as it shows pages of the app's own, by text and by file: its events in their order with what its properties say at each,
/// what stops it, what the page's elements and scripts answer, and what a page may call of the app.</summary>
internal static partial class Pages
{
    private static readonly List<string> Log = [];
    private static WebBrowser browser = null!;
    private static string folder = string.Empty;

    /// <summary>What the control and the page's own objects throw.</summary>
    private static bool IsTold(Exception e) => e is ExternalException or InvalidOperationException or ArgumentException or FormatException or System.Reflection.TargetInvocationException or NullReferenceException or NotSupportedException
        or UnauthorizedAccessException or InvalidCastException or IOException or MissingMemberException or NotImplementedException;

    internal static void Heard(string what) => Log.Add(what);

    private static string Of(Uri? address) => address is null ? "none" : address.IsFile ? Path.GetFileName(address.LocalPath) + address.Fragment : address.ToString();

    private static string Stands() => $"{Of(browser.Url)} {browser.ReadyState} {(browser.IsBusy ? "busy" : "idle")} back {browser.CanGoBack} forward {browser.CanGoForward}";

    /// <summary>Whether a page has been gone to that isn't there yet: Windows Forms says the browser is idle until the first one is, however long a web view takes to start.</summary>
    private static bool isOnTheWay;

    private static void Settle(int most = 30000)
    {
        for (long until = Environment.TickCount64 + most, quiet = Environment.TickCount64 + 500; Environment.TickCount64 < until && Environment.TickCount64 < quiet;)
        {
            int before = Log.Count;
            Application.DoEvents();
            Thread.Sleep(10);
            quiet = Log.Count != before || browser.IsBusy || isOnTheWay ? Environment.TickCount64 + 500 : quiet;
        }
    }

    private static void Step(string asked, Action does)
    {
        Log.Clear();
        try
        {
            does();
        }
        catch (Exception e) when (IsTold(e))
        {
            Log.Add($"threw {e.GetType().Name}");
        }
        Settle();
        Program.Tell(asked, $"{string.Join("; ", Log)} => {Stands()}");
    }

    private static void Tell(string asked, Func<object?> asks)
    {
        object? told;
        try
        {
            told = asks();
        }
        catch (Exception e) when (IsTold(e))
        {
            told = $"threw {e.GetType().Name} {e.HResult:X}";
        }
        Program.Tell(asked, told is null ? "null" : $"{told.GetType().Name} {told}".Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal));
    }

    private static string Written(string name, string text)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    public static void Ask() => Ask(isOfParts: false);

    /// <summary>Of a page's elements and scripts, which only a real web view has.</summary>
    public static void AskParts() => Ask(isOfParts: true);

    private static void Ask(bool isOfParts)
    {
        folder = Directory.CreateTempSubdirectory("pages-").FullName;
        string one = Written("one.html", "<html><head><title>One</title></head><body><p id='first'>First</p><a id='link' href='two.html'>two</a> <a id='new' href='two.html' target='_blank'>new</a></body></html>");
        string two = Written("two.html", "<html><head><title>Two</title></head><body id='b'><h1 id='top'>Second</h1></body></html>");
        using Form form = new() { ClientSize = new Size(400, 300) };
        browser = new WebBrowser { Dock = DockStyle.Fill };
        Program.Tell("before it is shown", $"{browser.ScrollBarsEnabled} {browser.AllowNavigation} {browser.AllowWebBrowserDrop} {browser.IsWebBrowserContextMenuEnabled} {browser.ScriptErrorsSuppressed} {browser.WebBrowserShortcutsEnabled}");
        bool cancels = false, closes = false;
        browser.Navigating += (_, e) =>
        {
            Log.Add($"navigating {Of(e.Url)} frame '{e.TargetFrameName}' {browser.ReadyState}");
            e.Cancel = cancels;
            isOnTheWay = !cancels;
        };
        browser.Navigated += (_, e) => Log.Add($"navigated {Of(e.Url)} {Of(browser.Url)} {browser.ReadyState}");
        browser.DocumentCompleted += (_, e) =>
        {
            isOnTheWay = false;
            Log.Add($"completed {Of(e.Url)} {browser.ReadyState} '{browser.DocumentTitle}' text {browser.DocumentText.Length > 0}");
            if (closes)
            {
                form.Close();
            }
        };
        browser.DocumentTitleChanged += (_, _) => Log.Add($"title '{browser.DocumentTitle}'");
        browser.CanGoBackChanged += (_, _) => Log.Add($"back {browser.CanGoBack}");
        browser.CanGoForwardChanged += (_, _) => Log.Add($"forward {browser.CanGoForward}");
        browser.NewWindow += (_, e) =>
        {
            Log.Add("new window");
            e.Cancel = true;
        };
        browser.FileDownload += (_, _) => Log.Add("download");
        form.Controls.Add(browser);
        browser.ScriptErrorsSuppressed = true;
        Step("shown with nothing", form.Show);
        if (isOfParts)
        {
            Parts(one);
            Directory.Delete(folder, recursive: true);
            return;
        }
        Step("a text", () => browser.DocumentText = "<html><head><title>Words</title></head><body>Hello <b>there</b></body></html>");
        Tell("the text back", () => browser.DocumentText);
        Step("another text", () => browser.DocumentText = "just words");
        Tell("the other text back", () => browser.DocumentText);
        Step("two texts at once", () =>
        {
            browser.DocumentText = "first";
            browser.DocumentText = "<p>second</p>";
        });
        Tell("the last back", () => browser.DocumentText);
        Step("no text", () => browser.DocumentText = string.Empty);
        Step("nowhere", () => browser.Navigate("about:blank"));
        Step("a file", () => browser.Navigate(one));
        Tell("a file's text", () => browser.DocumentText.Length > 0);
        Step("a second file", () => browser.Url = new Uri(two));
        Step("back", () => Log.Add($"{browser.GoBack()}"));
        Step("forward", () => Log.Add($"{browser.GoForward()}"));
        Step("forward where there is no more", () => Log.Add($"{browser.GoForward()}"));
        Step("again", browser.Refresh);
        Step("a place in it", () => browser.Navigate(new Uri(new Uri(two), "#top")));
        Step("a file there isn't", () => browser.Navigate(Path.Combine(folder, "none.html")));
        cancels = true;
        Step("one refused", () => browser.Navigate(one));
        cancels = false;
        Step("the first file", () => browser.Navigate(one));
        browser.AllowNavigation = false;
        Step("navigation turned off", () => browser.Navigate(one));
        browser.AllowNavigation = true;
        Step("the first file again", () => browser.Navigate(one));
        closes = true;
        Log.Clear();
        browser.DocumentText = "last";
        for (long until = Environment.TickCount64 + 3000; !form.IsDisposed && Environment.TickCount64 < until;)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Program.Tell("the form closed as it completed", $"{string.Join("; ", Log)} => disposed {form.IsDisposed} {browser.IsDisposed}");
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>Addresses as people and programs write them; FOLDER is where the pages are, and what follows "url" is given as a Uri. Internet Explorer never comes back from "[::1]:5000/a".</summary>
    private static readonly string[] Addresses =
    [
        "www.example.org", "example.org", "example.org/page", "example.org/a page?q=b c#d", "example.org/a%20page", "example.org:8080/x", "HTTP://Example.org/Page", "https://example.org", "//example.org/x", "localhost", "localhost/a", "localhost:5000",
        "localhost:5000/a", "127.0.0.1", "127.0.0.1/a", "127.0.0.1:5000", "127.0.0.1:5000/a", "http://[::1]:5000/a", "name", "name/page", "name:80", "two words", "two words.org", " www.example.org ", "example.org.", ".org", "a@example.org",
        "mailto:a@example.org", "ftp.example.org", "ftp://example.org/f", "about:blank", "about:nothing", "?q=a", "#place", "http:example.org", "http:/example.org", "http:\\\\example.org\\a", "nothing://example.org/a", @"FOLDER\page.html", "FOLDER/page.html",
        "file:///FOLDER/page.html", @"file://FOLDER\page.html", @"FOLDER\with a blank.html", @"FOLDER\with a blank.html#place", @"FOLDER\none.html", "FOLDER", "page.html", @".\page.html", "with a blank.html", "beside-the-app.html", "none.html", "50% off", "ex\u00E4mple.org", "example.org/\u00E4",
        @"C:\app\help.html", @"C:\app\a #b\help.html", @"FOLDER\a #b\page.html", "FOLDER/a #b/page.html", "file:///FOLDER/a #b/page.html", "file:///FOLDER/a%20%23b/page.html", @"FOLDER\a #b\page.html#place", "url file:///FOLDER/page.html", "url FOLDER/page.html",
        "url FOLDER/a #b/page.html", "url file:///FOLDER/a%20%23b/page.html",
    ];

    /// <summary>Where the browser says it goes for each of them, refused before anything is asked of a network.</summary>
    public static void AskAddresses() => WithAddresses(() =>
    {
        for (int i = 0; i < Addresses.Length; i++)
        {
            AskAddress(i);
        }
    });

    /// <summary>One of them in a program of its own: after one Internet Explorer never comes back from, it answers no other.</summary>
    public static void AskAddressAlone(int which)
    {
        if (which < Addresses.Length)
        {
            WithAddresses(() => AskAddress(which));
        }
    }

    private static void WithAddresses(Action asks)
    {
        folder = Directory.CreateTempSubdirectory("addresses-").FullName;
        string beside = Path.Combine(AppContext.BaseDirectory, "beside-the-app.html");
        Written("page.html", "<title>Page</title>");
        Written("with a blank.html", "<title>Blank</title>");
        Directory.CreateDirectory(Path.Combine(folder, "a #b"));
        Written(Path.Combine("a #b", "page.html"), "<title>Number</title>");
        File.WriteAllText(beside, "<title>Beside</title>");
        Environment.CurrentDirectory = folder;
        using Form form = new() { ClientSize = new Size(300, 200) };
        browser = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
        browser.Navigating += (_, e) =>
        {
            Log.Add($"goes to {Shown(e.Url)}");
            e.Cancel = true;
        };
        form.Controls.Add(browser);
        form.Show();
        Settle();
        asks();
        File.Delete(beside);
        Environment.CurrentDirectory = AppContext.BaseDirectory;
        Directory.Delete(folder, recursive: true);
    }

    private static void AskAddress(int which)
    {
        const int Most = 1500;
        string address = Addresses[which], threw = string.Empty;
        Program.At = address;
        Log.Clear();
        try
        {
            const string AsUri = "url ";
            string whole = address.Replace("FOLDER", address.Contains('/', StringComparison.Ordinal) ? folder.Replace('\\', '/') : folder, StringComparison.Ordinal);
            if (whole.StartsWith(AsUri, StringComparison.Ordinal))
            {
                browser.Url = new Uri(whole[AsUri.Length..]);
            }
            else
            {
                browser.Navigate(whole);
            }
        }
        catch (Exception e) when (IsTold(e))
        {
            threw = $"threw {e.GetType().Name} {e.HResult:X}";
        }
        for (long until = Environment.TickCount64 + Most; Environment.TickCount64 < until && Log.Count == 0 && threw.Length == 0;)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Program.Tell($"address {address}", $"{string.Join("; ", Log)}{threw}");
    }

    /// <summary>A file's address with something for the page after a question mark, as help pages are opened: where the browser says it goes, and what the page has of it.</summary>
    public static void AskQueries()
    {
        folder = Directory.CreateTempSubdirectory("queries-").FullName;
        Directory.CreateDirectory(Path.Combine(folder, "a #b"));
        foreach (string page in new[] { "page.html", Path.Combine("a #b", "page.html") })
        {
            Written(page, "<html><head><title>-</title></head><body><script>document.title = '[' + location.search + '][' + location.hash + ']';</script></body></html>");
        }
        using Form form = new() { ClientSize = new Size(300, 200) };
        browser = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
        browser.Navigating += (_, e) => Log.Add($"goes to {Asked(e.Url)}");
        browser.DocumentCompleted += (_, e) => Log.Add($"there {Asked(e.Url)}");
        form.Controls.Add(browser);
        form.Show();
        Settle();
        foreach (string address in new[]
        {
            "file:///FOLDER/page.html?topic", "file:///FOLDER/page.html?topic=3&of=4", "file:///FOLDER/page.html?a%20b=c d", "file:///FOLDER/page.html?topic#place", "file:///FOLDER/page.html#place?topic", "file:///FOLDER/page.html?", "file:///FOLDER/a%20%23b/page.html?topic",
            @"FOLDER\page.html?topic", @"FOLDER\page.html?topic#place", "FOLDER/page.html?topic", @"FOLDER\a #b\page.html?topic", "url file:///FOLDER/page.html?topic=3#place", "file:///FOLDER/none.html?topic", "file:///FOLDER/page.html?file=C:/x/y.txt?z",
        })
        {
            Done("the empty page", () => browser.Navigate("about:blank"));
            string whole = address.Replace("FOLDER", address.Contains('/', StringComparison.Ordinal) ? folder.Replace('\\', '/') : folder, StringComparison.Ordinal);
            Done(address, () =>
            {
                if (whole.StartsWith("url ", StringComparison.Ordinal))
                {
                    browser.Url = new Uri(whole["url ".Length..]);
                }
                else
                {
                    browser.Navigate(whole);
                }
            });
            Tell($"title at {address}", () => browser.DocumentTitle);
            Tell($"url at {address}", () => Asked(browser.Url));
        }
        Directory.Delete(folder, recursive: true);

        static string Asked(Uri? address) => $"{Shown(address)} [{(address is { IsAbsoluteUri: true } ? address.Query : string.Empty)}][{(address is { IsAbsoluteUri: true } ? address.Fragment : string.Empty)}]";
    }

    /// <summary>What a script in an address's place does to the page that is there. Internet Explorer says after one that gives nothing that it is loading, and has no body to give, until the
    /// next page: that isn't asked, as no program can want it.</summary>
    public static void AskScripts()
    {
        folder = Directory.CreateTempSubdirectory("scripts-").FullName;
        string page = Written("page.html", "<html><head><title>Page</title></head><body><script>function named(what) { document.title = what; return 'gave ' + what; }</script></body></html>");
        using Form form = new() { ClientSize = new Size(300, 200) };
        browser = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
        browser.Navigating += (_, e) => Log.Add($"goes to {Shown(e.Url)}");
        browser.Navigated += (_, e) => Log.Add($"at {Shown(e.Url)}");
        browser.DocumentCompleted += (_, e) => Log.Add($"there {Shown(e.Url)}");
        form.Controls.Add(browser);
        form.Show();
        Settle();
        foreach (string script in new[]
        {
            "javascript:void(named('void'))", "JavaScript:document.title='set';void(0)", "javascript:named(%27escaped%27);void 0", "javascript:document.title='a b%20c';void 0", "javascript:nothing()", "javascript:named('called')", "javascript:'<title>written</title>text'",
            "vbscript:document.title=1",
        })
        {
            // Each on a fresh page: what a script gives may take the page's place.
            Done($"the page for {script}", () => browser.Navigate(page));
            Done(script, () => browser.Navigate(script));
            Tell($"title after {script}", () => browser.DocumentTitle);
            if (Log.Any(line => line.StartsWith("there ", StringComparison.Ordinal)))
            {
                Tell($"text after {script}", () => browser.Document?.Body?.InnerText);
            }
        }
        Done("the page for two at once", () => browser.Navigate(page));
        Done("two at once", () =>
        {
            browser.Navigate("javascript:document.title+=' first';void 0");
            browser.Navigate("javascript:document.title+=' second';void 0");
        });
        Tell("title after two at once", () => browser.DocumentTitle);
        Done("a page and a script at once", () =>
        {
            browser.Navigate(page);
            browser.Navigate("javascript:document.title+=' third';void 0");
        });
        Tell("title after a page and a script at once", () => browser.DocumentTitle);
        Done("a script while a page is told of", () =>
        {
            browser.DocumentCompleted += Asks;
            browser.Navigate(page);
        });
        browser.DocumentCompleted -= Asks;
        Tell("title after a script while a page is told of", () => browser.DocumentTitle);
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>What is told while something is done, and not how the browser stands after it.</summary>
    private static void Done(string asked, Action does)
    {
        Log.Clear();
        does();
        Settle();
        Program.Tell(asked, string.Join("; ", Log));
    }

    /// <summary>The boxes a page's own scripts bring up, and what each answer comes to in them.</summary>
    public static void AskSays()
    {
        const int Ok = 1, Cancel = 2;
        folder = Directory.CreateTempSubdirectory("says-").FullName;
        string page = Written("page.html", "<html><head><title>Page</title></head><body><script>function asks(text) { return String(confirm(text)); } function says(text) { alert(text); return 'said'; }</script></body></html>");
        foreach (bool isSilent in new[] { false, true })
        {
            using Form form = new() { Text = "Form", ClientSize = new Size(400, 300) };
            browser = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = isSilent };
            form.Controls.Add(browser);
            form.Show();
            Settle();
            browser.Navigate(page);
            Settle();
            foreach ((string script, string text, int answer) in new[] { ("says", "Words", Ok), ("says", "One\nTwo & three", Ok), ("asks", "Sure?", Ok), ("asks", "Sure?", Cancel), ("says", string.Empty, Ok) })
            {
                object? gave = null;
                List<string> told = Boxes.Of(form.Handle, () => gave = browser.Document!.InvokeScript(script, [text]), answer);
                string name = $"{(isSilent ? "silent: " : string.Empty)}{script} \"{text.Replace("\n", "\\n", StringComparison.Ordinal)}\" ended with {answer}";
                Program.Tell(name, $"{gave ?? "nothing"}, {told.Count} parts");
                for (int i = 0; i < told.Count; i++)
                {
                    Program.Tell($"{name}, {i}", told[i]);
                }
            }
        }
        Directory.Delete(folder, recursive: true);
    }

    private static void Asks(object? sender, WebBrowserDocumentCompletedEventArgs e) => browser.Navigate("javascript:named('told');void 0");

    private static string Shorter(string text) => text.Replace(folder.Replace('\\', '/'), "FOLDER", StringComparison.OrdinalIgnoreCase).Replace(folder, "FOLDER", StringComparison.OrdinalIgnoreCase);

    private static string Shown(Uri? address) => address is null ? "none" : address.IsFile ? $"file {Shorter(address.LocalPath)}".Replace('\\', '/') : Shorter(address.OriginalString);

    private static void Parts(string one)
    {
        Step("the first file", () => browser.Navigate(one));
        Step("a link pressed by the app", () => browser.Document!.GetElementById("link")!.InvokeMember("click"));
        Step("the first file again", () => browser.Navigate(one));
        Step("a link to a new window", () => browser.Document!.GetElementById("new")!.InvokeMember("click"));
        Elements();
        Scripts();
        Step("written anew", () =>
        {
            browser.Document!.OpenNew(true);
            browser.Document.Write("<html><body><i id='w'>written</i></body></html>");
        });
        Tell("what was written", () => browser.Document!.GetElementById("w")?.InnerText);
    }

    private static void Elements()
    {
        Step("a page of elements", () => browser.DocumentText = """
            <html><head><title>Parts</title></head><body>
            <form name="f" id="f" action="none"><input id="name" name="name" value="old"><input type="checkbox" id="on" checked><select id="s"><option>a</option><option selected>b</option></select><textarea id="area">long</textarea></form>
            <ul id="list" class="c"><li>one</li><li>two <b>bold</b></li></ul><img id="pic" alt="none"><button id="go" onclick="document.getElementById('name').value='pressed'">Go</button>
            <div id="box" style="color: red">box</div></body></html>
            """);
        HtmlDocument page = browser.Document!;
        Tell("title", () => page.Title);
        Tell("address", () => page.Url);
        Tell("forms, links, images", () => $"{page.Forms.Count} {page.Links.Count} {page.Images.Count}");
        Tell("an element there isn't", () => page.GetElementById("none"));
        Tell("by its tag", () => string.Join(' ', page.GetElementsByTagName("li").Cast<HtmlElement>().Select(each => each.InnerText)));
        Tell("a field's value", () => page.GetElementById("name")!.GetAttribute("value"));
        Tell("a value given", () =>
        {
            page.GetElementById("name")!.SetAttribute("value", "new");
            return page.GetElementById("name")!.GetAttribute("value");
        });
        Tell("a button pressed", () =>
        {
            page.GetElementById("go")!.InvokeMember("click");
            return page.GetElementById("name")!.GetAttribute("value");
        });
        Tell("a class", () => $"{page.GetElementById("list")!.GetAttribute("className")}|{page.GetElementById("list")!.GetAttribute("class")}|{page.GetElementById("list")!.GetAttribute("none")}|");
        Tell("a box ticked", () => page.GetElementById("on")!.GetAttribute("checked"));
        Tell("a choice", () => $"{page.GetElementById("s")!.GetAttribute("value")}|{page.GetElementById("s")!.GetAttribute("selectedIndex")}");
        Tell("inner html", () => page.GetElementById("list")!.InnerHtml);
        Tell("outer html", () => page.GetElementById("box")!.OuterHtml);
        Tell("inner text", () => page.GetElementById("list")!.InnerText);
        Tell("a style", () => page.GetElementById("box")!.Style);
        Tell("a tag, an id, a name", () => $"{page.GetElementById("name")!.TagName} {page.GetElementById("name")!.Id} {page.GetElementById("name")!.Name}");
        Tell("a parent and children", () => $"{page.GetElementById("name")!.Parent!.TagName} {page.GetElementById("list")!.Children.Count} {page.GetElementById("list")!.FirstChild!.TagName} {page.GetElementById("list")!.FirstChild!.NextSibling!.InnerText}");
        Tell("text put in", () =>
        {
            page.GetElementById("box")!.InnerText = "a < b";
            return page.GetElementById("box")!.InnerHtml;
        });
        Tell("html put in", () =>
        {
            page.GetElementById("box")!.InnerHtml = "<u>under</u>";
            return page.GetElementById("box")!.InnerText;
        });
        Tell("one made and put in", () =>
        {
            HtmlElement made = page.CreateElement("p")!;
            made.InnerText = "made";
            page.Body!.AppendChild(made);
            return page.Body.Children[page.Body.Children.Count - 1]!.OuterHtml;
        });
        Tell("the same element", () => page.GetElementById("box")! == page.GetElementById("box")!);
        Tell("one that isn't there asked", () => page.GetElementById("box")!.InvokeMember("noSuchMember"));
        Tell("an event heard", () =>
        {
            int heard = 0;
            page.GetElementById("go")!.Click += (_, e) => heard++;
            page.GetElementById("go")!.InvokeMember("click");
            Settle();
            return heard;
        });
    }

    private static void Scripts()
    {
        Step("a page of scripts", () => browser.DocumentText = """
            <html><body><script>
            function add(a, b) { return a + b; } function nothing() { } function none() { return null; } function yes() { return true; } function half() { return 1.5; }
            function many() { return [1, 2]; } function thing() { return { a: 1 }; } function fails() { throw new Error('no'); } function kind(x) { return typeof x; }
            function calls() { return window.external.Say('hello') + window.external.Add(2, 3) + window.external.Name; } function can() { return typeof window.external.Say; }
            function slow() { var s = 0; for (var i = 0; i < 100000; i++) s += i; return s; }
            </script></body></html>
            """);
        HtmlDocument page = browser.Document!;
        Tell("adds numbers", () => page.InvokeScript("add", [1, 2]));
        Tell("adds words", () => page.InvokeScript("add", ["a", "b"]));
        Tell("gives nothing", () => page.InvokeScript("nothing"));
        Tell("gives none", () => page.InvokeScript("none"));
        Tell("gives yes", () => page.InvokeScript("yes"));
        Tell("gives a half", () => page.InvokeScript("half"));
        Tell("gives several", () => page.InvokeScript("many")?.GetType().Name);
        Tell("gives a thing", () => page.InvokeScript("thing")?.GetType().Name);
        Tell("fails", () => page.InvokeScript("fails"));
        Tell("isn't there", () => page.InvokeScript("noSuchScript"));
        Tell("what kinds it is given", () => string.Join(' ', new object?[] { 1, "a", true, 1.5, null }.Select(each => page.InvokeScript("kind", [each!]))));
        Tell("counts long", () => page.InvokeScript("slow"));
        Tell("calls the app that gave it nothing", () => page.InvokeScript("calls"));
        browser.ObjectForScripting = new ForScripts();
        Tell("calls the app", () => page.InvokeScript("calls"));
        Step("the page of scripts again, with the app given", browser.Refresh);
        Tell("calls the app then", () => browser.Document!.InvokeScript("calls"));
        Tell("evaluates", () => browser.Document!.InvokeScript("eval", ["1 + 2"]));
        Tell("the window's name and size", () => $"{browser.Document!.Window!.Name}|{browser.Document.Window.Size.Width > 0}");
    }
}

/// <summary>What a page may call where the app gives it (window.external).</summary>
[ComVisible(true)]
public sealed class ForScripts
{
    public int Add(int one, int other) => one + other;

    public string Say(string words)
    {
        Pages.Heard($"page said {words}");
        return words + " heard";
    }

    public string Name { get; set; } = "app";
}
