using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace WebView2App;

/// <summary>Asks Microsoft's WebView2 control, of pages in a folder of its own: its events in their order with what they carry, what a script gives, and what fails by what.</summary>
internal static class Program
{
    private const string Site = "https://app.example/";

    /// <summary>In UTF-8 on Windows too, where a console's is another.</summary>
    private static readonly StreamWriter Says = new(Console.OpenStandardOutput()) { AutoFlush = true };
    private static readonly List<string> Log = [];
    private static readonly WebView2 View = new() { Dock = DockStyle.Fill };

    [STAThread]
    /// <param name="arguments">"kept" for what the last start kept alone.</param>
    private static void Main(string[] arguments)
    {
        isAgain = arguments is ["kept"];
        Application.ThreadException += (_, failed) => Tell("failed", failed.Exception.ToString().ReplaceLineEndings(" "));
        using Form form = new() { Text = "Pages", ClientSize = new Size(600, 400), StartPosition = FormStartPosition.Manual, Location = new Point(100, 100) };
        form.Controls.Add(View);
        Task asks = Task.CompletedTask;
        form.Shown += (_, _) => asks = AllAsync(form);
        Application.Run(form);
        if (asks.Exception is { } failed)
        {
            Tell("failed", failed.ToString().ReplaceLineEndings(" "));
        }
        Says.WriteLine("ends");
    }

    private static async Task AllAsync(Form form)
    {
        try
        {
            await AskAsync(PagesMade());
        }
        finally
        {
            form.Close();
        }
    }

    private static bool isAgain;

    private static void Tell(string asked, string said) => Says.WriteLine($"{asked} = {Claims.Shown(Origins.Lettered(said))}");

    /// <summary>What the pages are, made anew for each run.</summary>
    private static string PagesMade()
    {
        string folder = Directory.CreateTempSubdirectory("webview2-app-").FullName;
        File.WriteAllText(Path.Combine(folder, "one.html"), """
            <!doctype html><title>One</title><h1 id="heard">One</h1><a id="on" href="two.html">two</a><a id="new" target="_blank" href="two.html">new</a>
            <script>chrome.webview.addEventListener('message',function(told){document.getElementById('heard').textContent=typeof told.data+':'+JSON.stringify(told.data);});</script>
            """);
        File.WriteAllText(Path.Combine(folder, "two.html"), "<!doctype html><title>Two</title><h1>Two</h1>");
        return folder;
    }

    private static string Own(string address) => address.StartsWith("data:", StringComparison.Ordinal) ? "data:" : address.Replace(Site, "app:/", StringComparison.Ordinal);

    /// <summary>Does something and tells what came of it, once nothing more has for a while.</summary>
    private static async Task StepAsync(string asked, Func<Task> does, Func<string>? more = null)
    {
        const int Quiet = 700;
        Log.Clear();
        try
        {
            await does();
        }
        catch (Exception failed) when (failed is InvalidOperationException or ArgumentException)
        {
            Log.Add($"threw {failed.GetType().Name} {failed.HResult:X}");
        }
        // A page that began is waited for: the first takes a slow machine longer than any quiet between two events.
        TimeSpan most = TimeSpan.FromSeconds(20);
        long began = Stopwatch.GetTimestamp();
        for (int had = -1; had != Log.Count || (Of("starting") > Of("completed") && Stopwatch.GetElapsedTime(began) < most);)
        {
            had = Log.Count;
            await Task.Delay(Quiet);
        }

        static int Of(string begins) => Log.Count(told => told.StartsWith(begins, StringComparison.Ordinal));

        string stands = View.IsDisposed || View.CoreWebView2 is not { } core ? "none" : $"{Own(core.Source)} '{core.DocumentTitle}' {(core.CanGoBack ? "back" : "-")} {(core.CanGoForward ? "forward" : "-")}";
        Tell(asked, $"{string.Join(" | ", Log)} ; {stands}{(more is null ? string.Empty : $" ; {more()}")}");
    }

    private static Task StepAsync(string asked, Action does) => StepAsync(asked, () =>
    {
        does();
        return Task.CompletedTask;
    });

    private static async Task GivesAsync(string script) => Tell($"script {script}", await View.ExecuteScriptAsync(script));

    private static async Task AskAsync(string pages)
    {
        View.CoreWebView2InitializationCompleted += (_, told) => Log.Add($"initialized {told.IsSuccess}");
        View.NavigationStarting += (_, told) => Log.Add($"starting {Own(told.Uri)} {told.NavigationKind}{(told.IsUserInitiated ? " by the user" : "")}");
        View.ContentLoading += (_, told) => Log.Add($"loading{(told.IsErrorPage ? " an error" : "")}");
        View.SourceChanged += (_, told) => Log.Add($"source {(told.IsNewDocument ? "new" : "same")}");
        View.NavigationCompleted += (_, told) => Log.Add(string.Create(CultureInfo.InvariantCulture, $"completed {told.IsSuccess} {told.WebErrorStatus} {told.HttpStatusCode}"));
        View.WebMessageReceived += (_, told) => Log.Add($"message {told.WebMessageAsJson} {TextOf(told)} from {Own(told.Source)}");
        await StepAsync("a string before it is ready", () => View.NavigateToString("<p>x"));
        await StepAsync("a script before it is ready", () => View.ExecuteScriptAsync("1"));
        await StepAsync("ready", () => View.EnsureCoreWebView2Async());
        await StepAsync("ready again", () => View.EnsureCoreWebView2Async());
        CoreWebView2 core = View.CoreWebView2;
        core.DocumentTitleChanged += (_, _) => Log.Add($"title '{core.DocumentTitle}'");
        core.DOMContentLoaded += (_, _) => Log.Add("read");
        core.NewWindowRequested += (_, told) =>
        {
            Log.Add($"new window {Own(told.Uri)}");
            told.Handled = true;
        };
        core.ScriptDialogOpening += (_, told) =>
        {
            Log.Add($"dialog {told.Kind} '{told.Message}'");
            if (told.Kind != CoreWebView2ScriptDialogKind.Alert)
            {
                told.Accept();
            }
        };
        core.SetVirtualHostNameToFolderMapping("app.example", pages, CoreWebView2HostResourceAccessKind.Allow);
        // An address has a name in small letters, whatever the program wrote.
        core.SetVirtualHostNameToFolderMapping("Capital.Example", pages, CoreWebView2HostResourceAccessKind.Allow);
        if (isAgain)
        {
            await Requests.KeptAsync(core, AnswersAsync, GivesAsync);
            return;
        }
        await GoesAsync(core);
        await ScriptsAsync(core);
        await SaysAsync(core);
        await ObjectsAsync(core);
        await Requests.AskAsync(core, AnswersAsync, GivesAsync);
        await Ruled.AskAsync(core, AnswersAsync, Tell);
        await Origins.AskAsync(core, pages, AnswersAsync, GivesAsync);
        Claims.Found = whose => Tell("claims: a storm's messages are from", whose);
        await Claims.AskAsync(core, pages, AnswersAsync, GivesAsync);
        await Failing.AskAsync(core, pages, AnswersAsync, GivesAsync);
        core.Settings.IsWebMessageEnabled = false;
        await StepAsync("messages off, the next page", () => core.Navigate($"{Site}one.html"));
        await StepAsync("a message of the page's nobody takes", () => View.ExecuteScriptAsync("chrome.webview.postMessage&&chrome.webview.postMessage('hello')"));
        View.ZoomFactor = 1.5;
        await StepAsync("the page drawn larger", () => View.ExecuteScriptAsync("1"));
        await StepAsync("nothing", () => core.Navigate("about:blank"));
        core.ClearVirtualHostNameToFolderMapping("app.example");
        await StepAsync("disposed", View.Dispose);
    }

    private static async Task AnswersAsync(string asked, Func<Task> does, List<string> requests)
    {
        requests.Clear();
        await StepAsync(asked, does, () => string.Join(" | ", requests));
    }

    private static string TextOf(CoreWebView2WebMessageReceivedEventArgs told)
    {
        try
        {
            return $"'{told.TryGetWebMessageAsString()}'";
        }
        catch (ArgumentException none)
        {
            return $"threw {none.GetType().Name} {none.HResult:X}";
        }
    }

    private static async Task GoesAsync(CoreWebView2 core)
    {
        await StepAsync("a string", () => View.NavigateToString("<title>Given</title><p>Text"));
        await StepAsync("a page", () => core.Navigate($"{Site}one.html"));
        await StepAsync("another, by the control's source", () => View.Source = new Uri($"{Site}two.html"));
        await StepAsync("the same source again", () => View.Source = new Uri($"{Site}two.html"));
        await StepAsync("back", View.GoBack);
        await StepAsync("forward", View.GoForward);
        await StepAsync("forward past the end", View.GoForward);
        await StepAsync("again", View.Reload);
        await StepAsync("a place in it", () => core.Navigate($"{Site}two.html#here"));
        await StepAsync("no address", () => core.Navigate("nothing"));
        await StepAsync("an empty address", () => core.Navigate(""));
        View.NavigationStarting += Refuses;
        await StepAsync("a page the program refuses", () => core.Navigate($"{Site}one.html"));
        View.NavigationStarting -= Refuses;
        await StepAsync("the first page again", () => core.Navigate($"{Site}one.html"));
        await StepAsync("a link pressed", () => View.ExecuteScriptAsync("document.getElementById('on').click()"));
        await StepAsync("back from there", View.GoBack);
        await StepAsync("a link to a new window", () => View.ExecuteScriptAsync("document.getElementById('new').click()"));
        await StepAsync("a title set", () => View.ExecuteScriptAsync("document.title='Set'"));

        static void Refuses(object? sender, CoreWebView2NavigationStartingEventArgs told) => told.Cancel = true;
    }

    private static async Task ScriptsAsync(CoreWebView2 core)
    {
        string[] scripts = ["1+1", "'text'", "'a\"b\\n<\u00e9'", "null", "undefined", "true", "({a:1,b:[1,2]})", "document.title", "nothing.at.all", "(", "0.5", "1/0", "NaN", "document.body", "(function(){})", "var x=5;x*2", "let y=1;y", "[undefined]", "'\\u2028'"];
        foreach (string script in scripts)
        {
            await GivesAsync(script);
        }
        CoreWebView2ExecuteScriptResult failed = await core.ExecuteScriptWithResultAsync("nothing.at.all"), gave = await core.ExecuteScriptWithResultAsync("'x'");
        gave.TryGetResultAsString(out string text, out int isText);
        Tell("a script's failure, told", string.Create(CultureInfo.InvariantCulture, $"{failed.Succeeded} {failed.Exception.Name} {failed.ResultAsJson} {gave.Succeeded} {gave.ResultAsJson} {text} {isText}"));
    }

    private static async Task SaysAsync(CoreWebView2 core)
    {
        await StepAsync("the page sends a text", () => View.ExecuteScriptAsync("chrome.webview.postMessage('hello')"));
        await StepAsync("an object", () => View.ExecuteScriptAsync("chrome.webview.postMessage({a:1})"));
        await StepAsync("nothing at all", () => View.ExecuteScriptAsync("chrome.webview.postMessage(null)"));
        await StepAsync("the program sends a text", () => core.PostWebMessageAsString("words"));
        await GivesAsync("document.getElementById('heard').textContent");
        await StepAsync("the program sends JSON", () => core.PostWebMessageAsJson("{\"a\":[1,true]}"));
        await GivesAsync("document.getElementById('heard').textContent");
        await StepAsync("the program sends what is no JSON", () => core.PostWebMessageAsJson("{a"));
        string id = await core.AddScriptToExecuteOnDocumentCreatedAsync("window.mine=document.documentElement?'late':'first';chrome.webview.postMessage('begins')");
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        await StepAsync("a script of the program's in each page", () => core.Navigate($"{Site}two.html"));
        core.RemoveScriptToExecuteOnDocumentCreated(id);
        await StepAsync("and taken back", () => core.Navigate($"{Site}one.html"));
        await GivesAsync("window.mine");
        await StepAsync("the page asks", () => View.ExecuteScriptAsync("document.title=String(confirm('sure?'))"));
        await StepAsync("the page says", () => View.ExecuteScriptAsync("alert('told')"));
    }

    private static async Task ObjectsAsync(CoreWebView2 core)
    {
        core.AddHostObjectToScript("host", new Host());
        await StepAsync("the program's object", () => View.ExecuteScriptAsync("""
            (async function(){var host=chrome.webview.hostObjects.host,sync=chrome.webview.hostObjects.sync.host,say=function(what){chrome.webview.postMessage(what);};
            say('sum '+await host.Add(2,3));say('name '+await host.Name);say('at once '+sync.Add(4,5));sync.Name='new';say('set '+sync.Name);
            try{await host.Fails();say('went on');}catch(e){say('failed');}})();0
            """));
        core.RemoveHostObjectFromScript("host");
    }
}

/// <summary>What a page's scripts call: seen by COM, as WebView2 asks.</summary>
[ClassInterface(ClassInterfaceType.AutoDual)]
[ComVisible(true)]
public sealed class Host
{
    public string Name { get; set; } = "it";

    public int Add(int one, int other) => one + other;

    public void Fails() => throw new InvalidOperationException("no");
}
