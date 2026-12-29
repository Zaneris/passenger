using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Web.WebView2.Core;

namespace WebView2App;

/// <summary>Who may ask whom: pages the program answers for and pages of the web's, between two servers on this machine. What each server and the program are asked, and what the page has of
/// the answer; first of all that nobody is asked to do a thing by a page a browser would have asked about first.</summary>
internal static class Origins
{
    private static readonly List<string> Log = [];

    /// <summary>A page of the program's that is of no other's site, as two servers of one name are.</summary>
    private const string Apart = "https://apart.example/";

    private static readonly string[] Sites = [$"http://localhost:{Free()}", $"http://localhost:{Free()}"];

    private static int Free()
    {
        using TcpListener any = new(IPAddress.Loopback, 0);
        any.Start();
        return ((IPEndPoint)any.LocalEndpoint).Port;
    }

    /// <summary>The page's own part: asks an address, and has what came of it in r.</summary>
    private static string Page(string title, string more = "") => $$$"""
        <!doctype html><title>{{{title}}}</title><a id="away" href="/away.html">away</a><script>
        var A='{{{Sites[0]}}}',B='{{{Sites[1]}}}',r='waits',X={method:'DELETE',headers:{'X-Any':'1'}};
        function go(u,how){r='waits';fetch(u,how).then(a=>a.text().then(t=>r=JSON.stringify([a.status,a.url.replace(A,'A').replace(B,'B'),t.slice(0,9)])),e=>r=e.name);return 0;}
        function pic(u){r='waits';var i=new Image();i.onload=()=>r='shown';i.onerror=()=>r='error';i.src=u;return 0;}
        </script>{{{more}}}
        """;

    public static async Task AskAsync(CoreWebView2 core, string pages, Func<string, Func<Task>, List<string>, Task> step, Func<string, Task> gives)
    {
        using HttpListener server = new();
        Array.ForEach(Sites, site => server.Prefixes.Add($"{site}/"));
        server.Start();
        Task serves = ServesAsync(server);
        (string Name, CoreWebView2HostResourceAccessKind Kind)[] kinds = [("allow.example", CoreWebView2HostResourceAccessKind.Allow), ("deny.example", CoreWebView2HostResourceAccessKind.Deny), ("cors.example", CoreWebView2HostResourceAccessKind.DenyCors)];
        Array.ForEach(kinds, each => core.SetVirtualHostNameToFolderMapping(each.Name, pages, each.Kind));
        core.WebResourceRequested += Answers;
        core.AddWebResourceRequestedFilter($"{Sites[0]}/*", CoreWebView2WebResourceContext.All);
        core.AddWebResourceRequestedFilter($"{Sites[1]}/program*", CoreWebView2WebResourceContext.All);
        await step("origins: a page of the program's", () => To(core, 0, "page.html"), Log);
        await EachAsync("the program's page", ["A+'/left'", "A+'/left',X", "A+'/left',{method:'POST',body:'x'}", "B+'/may'", "B+'/may',X", "B+'/not'", "B+'/not',X", "B+'/not',{method:'POST',body:'x'}", "B+'/program'", "B+'/program',X", "B+'/program-open'",
            "B+'/program-open',X", "'https://allow.example/one.html'", "'https://deny.example/one.html'", "'https://cors.example/one.html'", "A+'/away'", "A+'/away-open'", "A+'/left-away'", "A+'/left-on'"]);
        await step("origins: led away by a link", () => core.ExecuteScriptAsync("document.getElementById('away').click()"), Log);
        await gives("[document.title,location.origin===B]");
        await step("origins: a page of the web's", () => To(core, 1, "web.html"), Log);
        await EachAsync("the web's page", ["A+'/left'", "A+'/left',X", "A+'/api'", "A+'/api',X", "A+'/api-open'", "A+'/api-open',X", "'https://allow.example/one.html'", "'https://deny.example/one.html'", "'https://cors.example/one.html'"]);
        // By the scheme that such pages have elsewhere, which Edge doesn't know.
        await EachAsync("the web's page, by our scheme", ["'passenger-'+A+'/left'", "'passenger-'+A+'/left',X", "'passenger-'+A+'/left',{method:'POST',body:'x',mode:'no-cors'}", "'passenger-'+B+'/not',X", "'passenger-https://deny.example/one.html'",
            "'passenger-'+A+'/left',{method:'DELETE',headers:{Accept:'text/html'}}", "'passenger-'+A+'/left',{headers:{Accept:'text/html'}}", "'passenger-https://deny.example/one.html',{headers:{Accept:'text/html'}}"]);
        foreach (string picture in new[] { "'passenger-'+A+'/left'", "'passenger-https://deny.example/dot.svg'" })
        {
            await step($"origins: the web's page shows {picture}", () => core.ExecuteScriptAsync($"pic({picture})"), Log);
            await gives("r");
        }
        await step("origins: a frame of the web's in the program's page", () => To(core, 0, "framing.html"), Log);
        await step("origins: a frame of the program's by its whole address", () => To(core, 0, "holding.html"), Log);
        await gives("[document.title,frames[0].document.title]");
        core.AddWebResourceRequestedFilter($"{Apart}*", CoreWebView2WebResourceContext.All);
        await step("origins: a page with a cookie", () =>
        {
            core.Navigate($"{Apart}cookie.html");
            return Task.CompletedTask;
        }, Log);
        await step("origins: the web's page has that one in a frame", () => To(core, 1, "around.html"), Log);
        core.RemoveWebResourceRequestedFilter($"{Apart}*", CoreWebView2WebResourceContext.All);
        core.RemoveWebResourceRequestedFilter($"{Sites[0]}/*", CoreWebView2WebResourceContext.All);
        core.RemoveWebResourceRequestedFilter($"{Sites[1]}/program*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested -= Answers;
        server.Stop();
        await serves;

        async Task EachAsync(string who, string[] asks)
        {
            foreach (string ask in asks)
            {
                await step($"origins: {who} asks {ask}", () => core.ExecuteScriptAsync($"go({ask})"), Log);
                await gives("r");
            }
        }
    }

    private static Task To(CoreWebView2 core, int site, string page)
    {
        core.Navigate($"{Sites[site]}/{page}");
        return Task.CompletedTask;
    }

    /// <summary>An address with the servers by their letters, as their ports are others each time.</summary>
    public static string Lettered(string text) => text.Replace(Sites[0], "A", StringComparison.Ordinal).Replace(Sites[1], "B", StringComparison.Ordinal);

    private static string Told(string who, string method, string uri, string? origin) => Lettered($"{who} {method} {uri}{(origin is null ? string.Empty : $" from {origin}")}");

    /// <summary>The program answers for its page and for a few things more; the rest it leaves.</summary>
    private static void Answers(object? sender, CoreWebView2WebResourceRequestedEventArgs asked)
    {
        CoreWebView2WebResourceRequest request = asked.Request;
        string path = new Uri(request.Uri).AbsolutePath;
        if (path == "/favicon.ico")
        {
            return;
        }
        Log.Add(Told("program", request.Method, request.Uri, request.Headers.Contains("Origin") ? request.Headers.GetHeader("Origin") : null));
        if (request.Headers.Contains("Cookie") && request.Uri.StartsWith(Apart, StringComparison.Ordinal))
        {
            Log.Add($"with {request.Headers.GetHeader("Cookie")}");
        }
        const string Open = "Access-Control-Allow-Origin: *\r\nAccess-Control-Allow-Methods: DELETE\r\nAccess-Control-Allow-Headers: X-Any";
        (int Status, string Headers, string Text)? answer = path switch
        {
            "/page.html" => (200, "Content-Type: text/html", Page("Program")),
            "/framing.html" => (200, "Content-Type: text/html", Page("Framing", $"<iframe src='{Sites[1]}/framed.html'></iframe>")),
            "/holding.html" => (200, "Content-Type: text/html", Page("Holding", $"<iframe src='{Sites[0]}/page.html'></iframe>")),
            "/cookie.html" => (200, "Content-Type: text/html\r\nSet-Cookie: kept=1", "<title>Cookie</title>"),
            "/api" or "/program" => (200, "Content-Type: text/plain", "program"),
            "/api-open" or "/program-open" => (200, $"Content-Type: text/plain\r\n{Open}", "program"),
            "/away" => (302, $"Location: {Sites[1]}/not", string.Empty),
            "/away-open" => (302, $"Location: {Sites[1]}/may", string.Empty),
            "/away.html" => (302, $"Location: {Sites[1]}/web.html", string.Empty),
            _ => null,
        };
        if (answer is var (status, headers, text))
        {
            asked.Response = ((CoreWebView2)sender!).Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(text)), status, "Program's", headers);
        }
    }

    private static async Task ServesAsync(HttpListener server)
    {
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
            string path = asked.Request.Url!.AbsolutePath;
            if (path != "/favicon.ico")
            {
                Log.Add(Told("server", asked.Request.HttpMethod, $"http://localhost:{asked.Request.LocalEndPoint.Port.ToString(CultureInfo.InvariantCulture)}{path}", asked.Request.Headers["Origin"]));
            }
            HttpListenerResponse answer = asked.Response;
            if (path == "/may")
            {
                answer.Headers["Access-Control-Allow-Origin"] = "*";
                answer.Headers["Access-Control-Allow-Methods"] = "DELETE";
                answer.Headers["Access-Control-Allow-Headers"] = "X-Any";
            }
            (answer.StatusCode, answer.RedirectLocation) = path switch
            {
                "/left-away" => (302, $"{Sites[1]}/not"),
                "/left-on" => (302, "/left"),
                _ => (200, null),
            };
            (answer.ContentType, string text) = path switch
            {
                "/web.html" => ("text/html", Page("Web")),
                "/around.html" => ("text/html", $"<title>Around</title><iframe src='{Apart}cookie.html'></iframe>"),
                "/framed.html" => ("text/html", Page("Framed", "<script>go('passenger-'+A+'/left',X)</script>")),
                _ => ("text/plain", "server"),
            };
            answer.Close(Encoding.UTF8.GetBytes(text), willBlock: false);
        }
    }
}
