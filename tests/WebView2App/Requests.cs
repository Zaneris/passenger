using System.Globalization;
using System.Text;
using Microsoft.Web.WebView2.Core;

namespace WebView2App;

/// <summary>Pages the program answers for itself (WebResourceRequested), as an app does that has its whole page within: which requests come, in what order and with what, what an answer
/// may be, and what the page has of its own address then.</summary>
internal static class Requests
{
    private const string Own = "https://own.example/";

    private static readonly List<string> Log = [];

    /// <summary>What there is, by its path: its kind and its text. All else isn't there.</summary>
    private static readonly Dictionary<string, (string Kind, string Text)> There = new()
    {
        ["page.html"] = ("text/html", """
            <!doctype html><title>Own</title><link rel="stylesheet" href="look.css"><img id="i" src="/dot.svg?x=1"><h1>Own</h1><script src="code.js"></script>
            <script>var said=[];function say(what){said.push(what);}</script>
            """),
        ["look.css"] = ("text/css", "h1{color:rgb(1,2,3)}"),
        ["code.js"] = ("text/javascript", "window.ran='ran';"),
        ["dot.svg"] = ("image/svg+xml", "<svg xmlns='http://www.w3.org/2000/svg' width='7' height='5'/>"),
        ["data.json"] = ("application/json", "{\"a\":\"\u00e9\"}"),
    };

    public static async Task AskAsync(CoreWebView2 core, Func<string, Func<Task>, List<string>, Task> step, Func<string, Task> gives)
    {
        core.WebResourceRequested += (_, asked) => Log.Add($"no filter {asked.Request.Uri}");
        await step("own: nothing filtered", () => Going(core, "page.html"), Log);
        core.WebResourceRequested += Answers;
        core.AddWebResourceRequestedFilter($"{Own}*", CoreWebView2WebResourceContext.All);
        await step("own: a page", () => Going(core, "page.html"), Log);
        foreach (string script in new[]
        {
            "window.ran", "getComputedStyle(document.querySelector('h1')).color", "document.getElementById('i').naturalWidth", "location.href", "location.origin", "document.baseURI", "document.getElementById('i').src", "isSecureContext", "typeof crypto.subtle",
            "typeof navigator.serviceWorker", "typeof navigator.clipboard", "typeof navigator.mediaDevices",
        })
        {
            await gives(script);
        }
        string[] asks =
        [
            "fetch('data.json').then(r=>r.json().then(j=>[r.status,r.statusText,r.ok,r.url,r.type,r.headers.get('content-type'),r.headers.get('x-mine'),j.a]))",
            $"fetch('{Own}data.json',{{method:'POST',body:'sent \u00e9',headers:{{'X-Its':'1'}}}}).then(r=>[r.status,r.url])",
            "fetch('none.json').then(r=>r.text().then(t=>[r.status,r.statusText,t]))", "fetch('left-out').then(r=>[r.status])", "fetch('late.txt').then(r=>r.text())", "fetch('empty').then(r=>r.text().then(t=>[r.status,t.length]))",
            "fetch('moved').then(r=>[r.status,r.url,r.redirected])", "fetch('https://other.example/x').then(r=>[r.status])",
            $"new Promise(d=>{{var x=new XMLHttpRequest();x.open('GET','{Own}data.json?q=a b#c');x.onloadend=()=>d([x.status,x.responseText,x.responseURL]);x.send();}})",
            // A file sent as most pages do, with its kind said by the page, and by none but the file.
            "new Promise(d=>{var x=new XMLHttpRequest();x.open('POST','data.json?sends');x.setRequestHeader('X-Its','a kind');x.setRequestHeader('Content-Type','image/png');x.onloadend=()=>d(x.status);x.send(new File(['it'],'it.png',{type:'image/png'}));})",
            "new Promise(d=>{var x=new XMLHttpRequest();x.open('POST','data.json?sends');x.setRequestHeader('X-Its','a kind');x.onloadend=()=>d(x.status);x.send(new Blob(['it'],{type:'text/its'}));})",
        ];
        for (int i = 0; i < asks.Length; i++)
        {
            await step($"own: {asks[i]}", () => core.ExecuteScriptAsync($"window.a{i}='waits';{asks[i]}.then(r=>a{i}=JSON.stringify(r),e=>a{i}=e.name)"), Log);
            await gives($"a{i}");
        }
        await step("own: kept by the page", () => core.ExecuteScriptAsync("localStorage.kept='it';document.cookie='mine=1';sessionStorage.s='2'"), Log);
        await gives("[localStorage.kept,document.cookie,sessionStorage.s]");
        await step("own: a link in it", () => core.ExecuteScriptAsync("var l=document.createElement('a');l.href='page.html?again#at';document.body.append(l);l.click()"), Log);
        await gives("[location.href,localStorage.kept,document.cookie,document.referrer]");
        await step("own: its script loads it anew at that place", () => core.ExecuteScriptAsync("location.reload()"), Log);
        await gives("[location.href,document.title]");
        await step("own: a page that isn't there", () => Going(core, "none.html"), Log);
        await step("own: a page moved", () => Going(core, "gone.html"), Log);
        await step("own: a page with a frame", () => Going(core, "framed.html"), Log);
        await gives("frames[0].location.href");
        await step("own: a page asked for with more", () =>
        {
            CoreWebView2WebResourceRequest asks = core.Environment.CreateWebResourceRequest($"{Own}page.html", "POST", new MemoryStream(Encoding.UTF8.GetBytes("a=1")), "X-Its: 3\r\nContent-Type: text/plain");
            core.NavigateWithWebResourceRequest(asks);
            return Task.CompletedTask;
        }, Log);
        core.AddWebResourceRequestedFilter("https://app.example/*", CoreWebView2WebResourceContext.All);
        await step("own: a page of a folder with a name", () => { core.Navigate("https://app.example/one.html"); return Task.CompletedTask; }, Log);
        await step("own: from there to what isn't in it", () => core.ExecuteScriptAsync("fetch('https://app.example/none').then(r=>window.f=r.status,e=>window.f=e.name);fetch('https://own.example/data.json').then(r=>window.g=r.status,e=>window.g=e.name)"), Log);
        await gives("[window.f,window.g]");
        await step("own: a page asks one named with capitals", () => core.ExecuteScriptAsync("fetch('https://capital.example/one.html').then(r=>window.h=r.status,e=>window.h=e.name)"), Log);
        await gives("window.h");
        core.RemoveWebResourceRequestedFilter("https://app.example/*", CoreWebView2WebResourceContext.All);
        await CookiesAsync(core, step, gives);
        await step("own: an answer by its parts", () => { Log.Add(Parts(core.Environment)); return Task.CompletedTask; }, Log);
        core.AddWebResourceRequestedFilter($"{Own}*", CoreWebView2WebResourceContext.Image);
        await step("own: a second filter on some of it", () => Going(core, "page.html"), Log);
        core.RemoveWebResourceRequestedFilter($"{Own}*", CoreWebView2WebResourceContext.All);
        await step("own: images alone", () => core.ExecuteScriptAsync("document.body.append(Object.assign(new Image(),{src:'dot.svg?2'}));fetch('data.json').catch(()=>0);0"), Log);
        core.RemoveWebResourceRequestedFilter($"{Own}*", CoreWebView2WebResourceContext.Image);
        foreach (string filter in new[] { "*", "https://own.example/", "own.example/*", "https://OWN.example/pa*", "https://own.example/pag?.html", "*page*", "http*://own.example/*" })
        {
            core.AddWebResourceRequestedFilter(filter, CoreWebView2WebResourceContext.Document);
            await step($"own: by the filter {filter}", () => Going(core, "page.html"), Log);
            core.RemoveWebResourceRequestedFilter(filter, CoreWebView2WebResourceContext.Document);
        }
        await step("own: a filter that was none taken away", () =>
        {
            core.RemoveWebResourceRequestedFilter("https://never.example/*", CoreWebView2WebResourceContext.All);
            return Task.CompletedTask;
        }, Log);
        core.WebResourceRequested -= Answers;
    }

    /// <summary>What a page and the program have of each other's cookies: those an answer sets, and those a script does.</summary>
    private static async Task CookiesAsync(CoreWebView2 core, Func<string, Func<Task>, List<string>, Task> step, Func<string, Task> gives)
    {
        await step("cookies: a page", () => Going(core, "page.html"), Log);
        await step("cookies: set by an answer", () => core.ExecuteScriptAsync("fetch('signin').then(r=>window.s=[r.status,[...r.headers.keys()].sort()])"), Log);
        await gives("window.s");
        await gives("document.cookie.split('; ').sort()");
        await step("cookies: with the next", () => core.ExecuteScriptAsync("fetch('data.json').then(()=>fetch('data.json',{credentials:'omit'}))"), Log);
        string[] sets = ["p=1; path=/sub", "gone=1", "gone=; max-age=0", "sid=x", "own=1; HttpOnly", "=2", "plain", "far=1; domain=other.example", "wide=1; domain=.own.example", "old=1; expires=Thu, 01 Jan 1970 00:00:00 GMT", "quoted=\"a b\"; path=/", "seen=c"];
        foreach (string set in sets)
        {
            await gives($"(document.cookie='{set}',document.cookie.split('; ').sort())");
        }
        await step("cookies: below", () => core.ExecuteScriptAsync("fetch('sub/none')"), Log);
        await step("cookies: led on with one", () => Going(core, "signed.html"), Log);
        await gives("document.cookie.split('; ').sort()");
        await step("cookies: a request led on with one", () => core.ExecuteScriptAsync("fetch('signed-too').then(r=>window.t=[r.status,r.url,r.redirected])"), Log);
        await gives("window.t");
        await gives("document.cookie.split('; ').sort()");
        await step("cookies: a picture's", () => core.ExecuteScriptAsync("fetch('https://own.example/data.json').then(()=>document.body.append(Object.assign(new Image(),{src:'dot.svg?own'})))"), Log);
    }

    /// <summary>What a page of the program's own finds of what it kept the last time the program ran.</summary>
    public static async Task KeptAsync(CoreWebView2 core, Func<string, Func<Task>, List<string>, Task> step, Func<string, Task> gives)
    {
        core.WebResourceRequested += Answers;
        core.AddWebResourceRequestedFilter($"{Own}*", CoreWebView2WebResourceContext.All);
        await step("kept: a page", () => Going(core, "page.html"), Log);
        await gives("[localStorage.kept||'nothing',document.cookie]");
        // A web view puts it down a moment after: a program that ends at once may lose it.
        await step("kept: anew", () => core.ExecuteScriptAsync("localStorage.kept='it';document.cookie='still=1; max-age=600';document.cookie='gone=1'"), Log);
    }

    private static Task Going(CoreWebView2 core, string page)
    {
        core.Navigate(Own + page);
        return Task.CompletedTask;
    }

    private static void Answers(object? sender, CoreWebView2WebResourceRequestedEventArgs asked)
    {
        CoreWebView2WebResourceRequest request = asked.Request;
        string path = new Uri(request.Uri).AbsolutePath.TrimStart('/'), sent = string.Empty;
        if (request.Content is { } content)
        {
            using StreamReader reads = new(content, Encoding.UTF8);
            sent = $" sent '{reads.ReadToEnd()}'";
        }
        string own = request.Headers.Contains("X-Its") ? $" its {request.Headers.GetHeader("X-Its")}" : string.Empty;
        own += request.Headers.Contains("X-Its") && request.Headers.GetHeader("X-Its") == "a kind" ? $" {request.Headers.GetHeader("Content-Type")}" : string.Empty;
        own += request.Headers.Contains("Cookie") ? $" cookie '{string.Join("; ", request.Headers.GetHeader("Cookie").Split("; ").Order(StringComparer.Ordinal))}'" : string.Empty;
        Log.Add($"{asked.ResourceContext} {asked.RequestedSourceKind} {request.Method} {request.Uri}{sent}{own} had {asked.Response is not null}");
        CoreWebView2Environment makes = ((CoreWebView2)sender!).Environment;
        if (path == "left-out" || !request.Uri.StartsWith(Own, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        if (path == "late.txt")
        {
            CoreWebView2Deferral waits = asked.GetDeferral();
            System.Windows.Forms.Timer later = new() { Interval = 300 };
            later.Tick += (_, _) =>
            {
                later.Dispose();
                asked.Response = Made(makes, 200, "OK", "text/plain", "late");
                waits.Complete();
            };
            later.Start();
            return;
        }
        asked.Response = path switch
        {
            "empty" => makes.CreateWebResourceResponse(null, 204, "No Content", string.Empty),
            "moved" => makes.CreateWebResourceResponse(null, 302, "Found", $"Location: {Own}data.json"),
            "signin" => makes.CreateWebResourceResponse(null, 200, "OK", "Set-Cookie: sid=5; HttpOnly\r\nSet-Cookie: seen=a,b; Max-Age=600; Path=/\r\nX-Mine: yes"),
            "signed.html" => makes.CreateWebResourceResponse(null, 302, "Found", "Location: /page.html?signed\r\nSet-Cookie: led=1"),
            "signed-too" => makes.CreateWebResourceResponse(null, 302, "Found", "Location: /data.json?signed\r\nSet-Cookie: too=1"),
            "gone.html" => makes.CreateWebResourceResponse(null, 301, "Moved", "Location: /page.html?moved"),
            "framed.html" => Made(makes, 200, "OK", "text/html", "<title>Framed</title><iframe src='page.html?framed'></iframe>"),
            _ when There.TryGetValue(path, out (string Kind, string Text) it) => Made(makes, 200, "Fine", it.Kind, it.Text),
            _ => Made(makes, 404, "Not here", "text/plain", "nothing"),
        };
    }

    /// <summary>What an answer gives of itself, and what its headers do.</summary>
    private static string Parts(CoreWebView2Environment makes)
    {
        CoreWebView2WebResourceResponse made = Made(makes, 200, "OK", "text/plain", "text");
        made.Headers.AppendHeader("X-Mine", "no");
        made.Headers.AppendHeader("A", "1");
        string all = string.Join(",", made.Headers.Select(each => $"{each.Key}={each.Value}")), of = string.Join(",", Each(made.Headers.GetHeaders("x-mine")));
        (made.StatusCode, made.ReasonPhrase) = (201, "Made");
        string none = makes.CreateWebResourceResponse(null, 200, "OK", null).Content is null ? "none" : "a stream";
        return string.Create(CultureInfo.InvariantCulture, $"{all} ; {of} ; {made.Headers.GetHeader("a")} {made.Headers.Contains("b")} {made.StatusCode} {made.ReasonPhrase} {none}");

        static IEnumerable<string> Each(CoreWebView2HttpHeadersCollectionIterator all)
        {
            while (all.MoveNext())
            {
                yield return $"{all.Current.Key}={all.Current.Value}";
            }
        }
    }

    private static CoreWebView2WebResourceResponse Made(CoreWebView2Environment makes, int status, string reason, string kind, string text) =>
        makes.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(text)), status, reason, string.Create(CultureInfo.InvariantCulture, $"Content-Type: {kind}\r\nX-Mine: yes"));
}
