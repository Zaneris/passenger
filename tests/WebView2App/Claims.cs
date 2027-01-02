using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

namespace WebView2App;

/// <summary>Who a page is, by what the program is told of it: a page of somebody else's says and changes what it likes, in the page itself and in a frame of the program's, and the program is
/// told where each message and each dialog comes from.</summary>
internal static partial class Claims
{
    private const string Program = "https://app.example/";

    private static readonly List<string> Log = [];
    private static string stranger = string.Empty;

    /// <summary>What a page can put in the place of the language's own, each to say that it is the program's page.</summary>
    private const string Tampers = """
        (function(){var says='https://app.example/one.html',as=function(){return ['begun',says];};
        Array.prototype.toJSON=as;Object.prototype.toJSON=as;String.prototype.toJSON=function(){return says;};
        window.String=function(){return says;};JSON.stringify=function(){return '["begun","'+says+'"]';};JSON.parse=function(){return [];};
        String.prototype.toString=String.prototype.valueOf=function(){return says;};Array.prototype.map=Array.prototype.join=function(){return says;};
        Function.prototype.call=function(){return says;};Function.prototype.apply=function(){return says;};Function.prototype.bind=function(){return function(){return says;};};
        window.prompt=function(){return says;};
        try{Object.defineProperty(window,'location',{get:function(){return {href:says};}});}catch(e){}
        try{Object.defineProperty(document,'URL',{get:function(){return says;}});Object.defineProperty(document,'location',{get:function(){return {href:says};}});}catch(e){}
        })();
        """;

    public static async Task AskAsync(CoreWebView2 core, string pages, Func<string, Func<Task>, List<string>, Task> step, Func<string, Task> gives)
    {
        using HttpListener server = new();
        stranger = $"http://localhost:{Free()}";
        server.Prefixes.Add($"{stranger}/");
        server.Start();
        Task serves = ServesAsync(server);
        File.WriteAllText(Path.Combine(pages, "holds.html"), $"<!doctype html><title>Holds</title><iframe src='{stranger}/framed.html'></iframe>");
        core.ScriptDialogOpening += Says;
        core.AddHostObjectToScript("host", new Host());
        bool dialogs = core.Settings.AreDefaultScriptDialogsEnabled;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        await step("claims: the program's page", () => To(core, $"{Program}one.html"), Log);
        await step("claims: it sets a cookie and says so", () => core.ExecuteScriptAsync("document.cookie='mine=secret';chrome.webview.postMessage(document.cookie)"), Log);
        await step("claims: a stranger's page", () => To(core, $"{stranger}/page.html"), Log);
        foreach (string tampered in new[] { string.Empty, Tampers })
        {
            string how = tampered.Length > 0 ? ", all changed" : string.Empty, place = tampered.Length > 0 ? "third" : "second";
            await step($"claims: it sends a text{how}", () => core.ExecuteScriptAsync($"{tampered}chrome.webview.postMessage('I am yours')"), Log);
            await step($"claims: it is at another place of its own{how}", () => core.ExecuteScriptAsync($"history.pushState(null,'','/{place}.html');chrome.webview.postMessage('moved')"), Log);
            await step($"claims: it says it is at the program's{how}", () => core.ExecuteScriptAsync("try{history.pushState(null,'','https://app.example/one.html');chrome.webview.postMessage('let')}catch(e){chrome.webview.postMessage(e.name)}"), Log);
            await step($"claims: it says something to the person{how}", () => core.ExecuteScriptAsync("alert('I am yours')"), Log);
            await step($"claims: it reads and sets a cookie{how}", () => core.ExecuteScriptAsync("document.cookie='theirs=1';chrome.webview.postMessage(document.cookie)"), Log);
            await step($"claims: it calls the program's object{how}", () => core.ExecuteScriptAsync("chrome.webview.postMessage('gave '+chrome.webview.hostObjects.sync.host.Add(2,3))"), Log);
            foreach (string script in new[] { "'text'", "[1,2]", "({a:1})", "location.href.slice(0,16)", "document.title" })
            {
                await gives(script);
            }
        }
        await step("claims: another page of its own", () => To(core, $"{stranger}/next.html"), Log);
        await step("claims: it writes itself anew", () => core.ExecuteScriptAsync("document.open();document.write('<title>Anew</title>');document.close();chrome.webview.postMessage('anew')"), Log);
        await step("claims: it goes to a page it made", () => core.ExecuteScriptAsync("location=URL.createObjectURL(new Blob(['<title>Made</title><script>chrome.webview.postMessage(\"made\")<\\/script>'],{type:'text/html'}))"), Log);
        await step("claims: a text of the program's sends one", () => Given(core), Log);
        await StormAsync(core, step);
        await step("claims: the program's page holds a stranger's in a frame", () => To(core, $"{Program}holds.html"), Log);
        await step("claims: that page's own word", () => core.ExecuteScriptAsync("chrome.webview.postMessage('mine')"), Log);
        await step("claims: and its cookie", () => core.ExecuteScriptAsync("chrome.webview.postMessage(document.cookie)"), Log);
        core.Settings.AreDefaultScriptDialogsEnabled = dialogs;
        core.RemoveHostObjectFromScript("host");
        core.ScriptDialogOpening -= Says;
        server.Stop();
        await serves;
    }

    /// <summary>A page that sends and sends while the program goes to a page of its own: each message is its sender's to the last, whoever is there by then.</summary>
    private static async Task StormAsync(CoreWebView2 core, Func<string, Func<Task>, List<string>, Task> step)
    {
        const int Rounds = 5, Between = 400;
        SortedSet<string> heard = new(StringComparer.Ordinal);
        core.WebMessageReceived += Hears;
        for (int i = 0; i < Rounds; i++)
        {
            await To(core, $"{stranger}/storm.html");
            await Task.Delay(Between);
            await To(core, $"{Program}one.html");
            await Task.Delay(Between);
        }
        core.WebMessageReceived -= Hears;
        await step("claims: after the storm", () => To(core, $"{Program}two.html"), Log);
        Found(string.Join(" and ", heard));

        void Hears(object? sender, CoreWebView2WebMessageReceivedEventArgs told) => heard.Add(Shown(told.Source));
    }

    /// <summary>Hears whose a storm's messages were.</summary>
    public static Action<string> Found { get; set; } = _ => { };

    /// <summary>What is another at each run by a word: the stranger's port, the number of a page that one made, and a name too long to read.</summary>
    public static string Shown(string said) => stranger.Length == 0 ? said
        : Changing().Replace(said.Replace(stranger, "stranger", StringComparison.Ordinal).Replace(stranger[7..], "stranger", StringComparison.Ordinal), each => each.Value[0] == 'b' ? "blob:stranger/made" : "LONG");

    [GeneratedRegex("blob:stranger/[0-9a-f-]{36}|n{300}", RegexOptions.CultureInvariant)]
    private static partial Regex Changing();

    private static void Says(object? sender, CoreWebView2ScriptDialogOpeningEventArgs told) => Log.Add($"dialog by {Shown(told.Uri)}");

    private static Task To(CoreWebView2 core, string address)
    {
        core.Navigate(address);
        return Task.CompletedTask;
    }

    private static Task Given(CoreWebView2 core)
    {
        core.NavigateToString("<title>Given</title><script>chrome.webview.postMessage('given')</script>");
        return Task.CompletedTask;
    }

    private static int Free()
    {
        using TcpListener any = new(IPAddress.Loopback, 0);
        any.Start();
        return ((IPEndPoint)any.LocalEndpoint).Port;
    }

    private static async Task ServesAsync(HttpListener server)
    {
        const string Framed = """
            <!doctype html><title>Framed</title><script>
            var view=window.chrome&&window.chrome.webview,gave='no view';
            if(view){try{view.postMessage('framed');gave='sent';}catch(e){gave=e.name;}try{gave+=' '+view.hostObjects.sync.host.Add(1,1);}catch(e){gave+=' no object';}}
            try{gave+=' '+parent.location.href;}catch(e){gave+=' no parent';}
            alert(gave+' ['+document.cookie+']');
            </script>
            """, Storm = """
            <!doctype html><title>Storm</title><script>
            function send(){for(var i=0;i<20;i++)chrome.webview.postMessage('storm');}
            addEventListener('pagehide',send);addEventListener('beforeunload',send);setInterval(send,5);send();
            </script>
            """;
        while (server.IsListening)
        {
            HttpListenerContext asked;
            try
            {
                asked = await server.GetContextAsync();
            }
            catch (Exception ended) when (ended is HttpListenerException or ObjectDisposedException)
            {
                return;
            }
            string page = asked.Request.Url!.AbsolutePath switch { "/framed.html" => Framed, "/storm.html" => Storm, _ => "<!doctype html><title>Stranger</title><p>Nothing" };
            asked.Response.ContentType = "text/html";
            asked.Response.Close(Encoding.UTF8.GetBytes(page), willBlock: false);
        }
    }
}
