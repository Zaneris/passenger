using System.Globalization;
using System.Text;
using Microsoft.Web.WebView2.Core;

namespace WebView2App;

/// <summary>What goes wrong in answering a page or a part of one: pages that lead to each other without end, files that can't be opened, and addresses no file can have.</summary>
internal static class Failing
{
    private const string Site = "https://failing.example/", Folder = "https://app.example/";

    private static readonly List<string> Log = [];
    private static int asked;

    public static async Task AskAsync(CoreWebView2 core, string pages, Func<string, Func<Task>, List<string>, Task> step, Func<string, Task> gives)
    {
        core.WebResourceRequested += Answers;
        core.AddWebResourceRequestedFilter($"{Site}*", CoreWebView2WebResourceContext.All);
        await step("failing: a page led on ten times", () => To(core, $"{Site}led/10"), Log);
        await step("failing: a page led on without end", () => To(core, $"{Site}circle"), Log);
        await step("failing: and after it", () => To(core, $"{Site}led/0"), Log);
        File.WriteAllText(Path.Combine(pages, "held.html"), "<title>Held</title>");
        File.WriteAllText(Path.Combine(pages, "held.js"), "window.held=1");
        using (Held(pages, "held.html"))
        {
            await step("failing: a page whose file can't be opened", () => To(core, $"{Folder}held.html"), Log);
        }
        using (Held(pages, "held.js"))
        {
            await step("failing: a page before a part of it", () => To(core, $"{Folder}one.html"), Log);
            await EachAsync("'held.js'");
        }
        await EachAsync("'held.js'");
        foreach (string address in new[] { "'none.js'", "'a%00b.js'", "'%2e%2e/%2e%2e/etc/passwd'", "'%'", "'%ff.js'", "'" + new string('n', 300) + ".js'", "'sub%5c..%5cheld.js'", "'.'", "''" })
        {
            await EachAsync(address);
        }
        foreach (string address in new[] { "none.html", "a%00b.html", $"{new string('n', 300)}.html", string.Empty })
        {
            string shown = address.Length > 40 ? "a name of 300 letters" : address;
            await step($"failing: a page at '{shown}'", () => To(core, Folder + address), Log);
        }
        foreach (string after in new[] { "another page", "a stop" })
        {
            foreach (string answer in new[] { "a page", "a way on" })
            {
                await step($"failing: a page kept waiting, left for {after}", async () =>
                {
                    await To(core, $"{Site}late/{(answer == "a page" ? "page" : "on")}");
                    for (int i = 0; i < 200 && waits is null; i++)
                    {
                        await Task.Delay(20);
                    }
                    Log.Add(waits is null ? "never asked" : "asked");
                    await (after == "a stop" ? Stopped(core) : To(core, $"{Site}led/0"));
                }, Log);
                await step($"failing: {answer} given for it after all", () =>
                {
                    waits?.Invoke();
                    waits = null;
                    return Task.CompletedTask;
                }, Log);
            }
        }
        await RelativeAsync(core, step);
        await step("failing: a page that is there still comes", () => To(core, $"{Folder}two.html"), Log);
        core.RemoveWebResourceRequestedFilter($"{Site}*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested -= Answers;

        async Task EachAsync(string address)
        {
            string shown = address.Length > 60 ? "a name of 300 letters" : address;
            await step($"failing: asks for {shown}", () => core.ExecuteScriptAsync($"window.r='waits';fetch({address}).then(a=>a.text().then(t=>r=a.status+' '+(t.length>20?'a page':t)),e=>r=e.name);0"), Log);
            await gives("r");
        }
    }

    /// <summary>What gives the answer that is kept waiting.</summary>
    private static Action? waits;

    private static Task Stopped(CoreWebView2 core)
    {
        core.Stop();
        return Task.CompletedTask;
    }

    /// <summary>Folders by their way from where the program is.</summary>
    private static async Task RelativeAsync(CoreWebView2 core, Func<string, Func<Task>, List<string>, Task> step)
    {
        const string Name = "relative.example", Beside = "beside it";
        string folder = Path.Combine(Path.GetDirectoryName(typeof(Failing).Assembly.Location)!, Beside, "pages");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "page.html"), "<title>Relative</title>");
        foreach (string way in new[] { $"{Beside}/pages", $"{Beside}\\pages\\", $"./{Beside}/pages", $"{Beside}/../{Beside}/pages", $"{Beside}/none", string.Empty })
        {
            await step($"failing: a folder given as '{way}'", () =>
            {
                try
                {
                    core.SetVirtualHostNameToFolderMapping(Name, way, CoreWebView2HostResourceAccessKind.Allow);
                }
                catch (Exception none) when (none is IOException or ArgumentException)
                {
                    Log.Add($"threw {none.GetType().Name}");
                    return Task.CompletedTask;
                }
                return To(core, $"https://{Name}/page.html");
            }, Log);
            core.ClearVirtualHostNameToFolderMapping(Name);
        }
        Directory.Delete(Path.GetDirectoryName(folder)!, recursive: true);
    }

    /// <summary>A file nobody else can open meanwhile: where there is no Windows, as nobody may read it.</summary>
    private static IDisposable Held(string pages, string name)
    {
        string file = Path.Combine(pages, name);
        if (OperatingSystem.IsWindows())
        {
            return new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        File.SetUnixFileMode(file, UnixFileMode.None);
        return new Unreadable(file);
    }

    private sealed class Unreadable(string file) : IDisposable
    {
        public void Dispose()
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
    }

    private static Task To(CoreWebView2 core, string address)
    {
        asked = 0;
        core.Navigate(address);
        return Task.CompletedTask;
    }

    private static void Answers(object? sender, CoreWebView2WebResourceRequestedEventArgs told)
    {
        string path = new Uri(told.Request.Uri).AbsolutePath;
        if (path == "/favicon.ico")
        {
            return;
        }
        CoreWebView2Environment environment = ((CoreWebView2)sender!).Environment;
        if (path.StartsWith("/late/", StringComparison.Ordinal))
        {
            CoreWebView2Deferral held = told.GetDeferral();
            waits = () =>
            {
                told.Response = path == "/late/on" ? environment.CreateWebResourceResponse(null, 302, "Found", $"Location: {Site}led/1")
                    : environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes("<title>Late</title>")), 200, "OK", "Content-Type: text/html");
                held.Complete();
            };
            return;
        }
        // One that never ends would hold this program for good.
        const int Enough = 2000;
        int left = path.StartsWith("/led/", StringComparison.Ordinal) ? int.Parse(path[5..], CultureInfo.InvariantCulture) : path is "/circle" or "/round" && ++asked < Enough ? 1 : 0;
        string on = path switch { "/circle" => "round", "/round" => "circle", _ => $"led/{(left - 1).ToString(CultureInfo.InvariantCulture)}" };
        told.Response = left > 0 ? environment.CreateWebResourceResponse(null, 302, "Found", $"Location: {Site}{on}")
            : environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes($"<title>There {asked >= Enough}</title>")), 200, "OK", "Content-Type: text/html");
    }
}
