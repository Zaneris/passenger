using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>What Windows Forms' WebBrowser tells as it shows pages of the app's own, by text and by file: its events in their order with what its properties say at each,
/// what stops it, what the page's elements and scripts answer, and what a page may call of the app.</summary>
internal static class Pages
{
    private static readonly List<string> Log = [];
    private static WebBrowser browser = null!;
    private static string folder = string.Empty;

    /// <summary>What the control and the page's own objects throw.</summary>
    private static bool IsTold(Exception e) => e is ExternalException or InvalidOperationException or ArgumentException or FormatException or System.Reflection.TargetInvocationException or NullReferenceException or NotSupportedException
        or UnauthorizedAccessException or InvalidCastException or IOException or MissingMemberException;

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
