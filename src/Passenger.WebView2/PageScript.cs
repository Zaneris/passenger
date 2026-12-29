using System.Globalization;
using Passenger.WebPages;

namespace Microsoft.Web.WebView2.Core;

/// <summary>What every page begins with: chrome.webview, by which it and the program send each other what they like, and the word it gives of itself as it comes. The function
/// that takes a page's word to the program is given it by who shows the page, as "tell".</summary>
internal sealed class PageScript
{
    public const string Begun = "begun", Read = "read", Titled = "titled", Placed = "placed", Sent = "sent", Cookies = "cookies";

    private readonly SortedDictionary<int, string> own = [];
    private int last;

    /// <summary>A script of the program's; the name it is taken back by.</summary>
    public string Add(string script)
    {
        own[++last] = script;
        return last.ToString(CultureInfo.InvariantCulture);
    }

    public void Remove(string id)
    {
        if (int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
        {
            own.Remove(number);
        }
    }

    /// <summary>By which the scripts below say what a request is for, as the web view tells it of none.</summary>
    private const string Mark = "X-Passenger-For", Fetched = "fetch", Bare = Fetched + " omit";

    /// <summary>By which such a script is told what the web view tells it otherwise: where its answer came from in the end, and by what words.</summary>
    private const string At = "X-Passenger-At", Words = "X-Passenger-Words";

    /// <summary>Names the headers of ours in an answer, which a script that asked for it doesn't read.</summary>
    public const string Put = "X-Passenger-Put";

    /// <summary>Stands in for an answer the web is to give.</summary>
    private const string Left = "X-Passenger-Left";

    private const string Exposed = "Access-Control-Expose-Headers";

    /// <summary>On a request that an answer sent on.</summary>
    private const string LedHeader = "X-Passenger-Led";

    public static bool IsMark(string header) => string.Equals(header, LedHeader, StringComparison.OrdinalIgnoreCase) || string.Equals(header, Mark, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a script asked for it, by which what may be read of the answer is another matter than whether it comes.</summary>
    public static bool IsFetched(WebAsked asked) => asked.Header(Mark).StartsWith(Fetched, StringComparison.Ordinal);

    /// <summary>Whether a script asked for it without cookies.</summary>
    public static bool IsBare(WebAsked asked) => asked.Header(Mark) == Bare;

    /// <summary>The headers of a request that an answer sent on, to another host by whom it is asked and without what was for the first.</summary>
    /// <param name="asker">Null where it stays with the host.</param>
    public static IReadOnlyList<KeyValuePair<string, string>> LedOn(IReadOnlyList<KeyValuePair<string, string>> headers, Asker? asker)
    {
        HeaderList with = HeaderList.Of(headers);
        with.Set(LedHeader, "1");
        if (asker is { Site: { } site })
        {
            with.Remove("Authorization");
            with.Set(Asker.Header, asker.IsOwn ? IWebPages.Own + site : site);
        }
        return with.All;
    }

    /// <summary>In a page's place, one that goes on to another address: the web view knows it by that then, and asks the program about it.</summary>
    public static WebAnswer SendingTo(Uri address) =>
        new(200, "OK", [new("Content-Type", "text/html; charset=utf-8")], new MemoryStream(System.Text.Encoding.UTF8.GetBytes($"<!doctype html><script>location.replace({Json.Of(address.AbsoluteUri)})</script>")));

    /// <summary>Sends the frames that are to have an address there by the scheme of the program's own pages.</summary>
    public static string Framing(Uri address) => $"document.querySelectorAll('iframe,frame').forEach(function(frame){{if(frame.src==={Json.Of(address.OriginalString)})frame.src='{IWebPages.Own}'+frame.src;}})";

    /// <summary>What a page that is none of the program's asked for and the program left: its script is told to ask the web itself, as it would have; anything else is nowhere.</summary>
    public static WebAnswer? LeftTo(WebAsked asked) => !IsFetched(asked) || asked.Header(Mark) == Fetched ? null
        : new WebAnswer(200, "OK", [new(Left, "1"), new("Access-Control-Allow-Origin", asked.Header(Asker.Header) is { Length: > 0 } origin ? origin : "*"), new("Access-Control-Allow-Credentials", "true"), new(Exposed, Left)], null);

    /// <summary>An answer with what the script that asked for it is told besides. A Mac's web view has words of its own for each status.</summary>
    public static WebAnswer Said(WebAnswer answer, WebAsked asked, Uri from)
    {
        if (!IsFetched(asked))
        {
            return answer;
        }
        IEnumerable<KeyValuePair<string, string>> more = [.. asked.Header(LedHeader).Length > 0 ? new[] { KeyValuePair.Create(At, OwnAddress.WithoutPlace(from)) } : [], .. OperatingSystem.IsMacOS() ? new[] { KeyValuePair.Create(Words, answer.Reason) } : [], KeyValuePair.Create(Exposed, $"{At}, {Words}, {Put}"), .. answer.Header(Exposed).Length > 0 ? [] : new[] { KeyValuePair.Create(Put, Exposed) }];
        return answer with { Headers = [.. answer.Headers, .. more] };
    }

    /// <summary>Whether only a script can have sent it: nobody goes to a page so. A page's script says what it likes of what it takes.</summary>
    private static bool IsScripts(WebAsked asked) => asked.Method is not ("GET" or "HEAD" or "POST") || (asked.Method != "POST" && asked.Header(Asker.Header).Length > 0);

    /// <summary>What a request is for: by that word, by what it takes, or else by its name.</summary>
    public static CoreWebView2WebResourceContext ContextOf(WebAsked asked)
    {
        string takes = asked.Header("Accept");
        return IsFetched(asked) ? CoreWebView2WebResourceContext.XmlHttpRequest
            : takes.StartsWith("text/event-stream", StringComparison.Ordinal) ? CoreWebView2WebResourceContext.EventSource
            : takes.StartsWith("text/html", StringComparison.Ordinal) && !IsScripts(asked) ? CoreWebView2WebResourceContext.Document
            : takes.StartsWith("text/css", StringComparison.Ordinal) ? CoreWebView2WebResourceContext.Stylesheet
            : takes.StartsWith("image/", StringComparison.Ordinal) ? CoreWebView2WebResourceContext.Image
            : Path.GetExtension(asked.Address.AbsolutePath).ToUpperInvariant() switch
            {
                ".JS" or ".MJS" => CoreWebView2WebResourceContext.Script,
                ".CSS" => CoreWebView2WebResourceContext.Stylesheet,
                ".WOFF" or ".WOFF2" or ".TTF" or ".OTF" => CoreWebView2WebResourceContext.Font,
                ".MP4" or ".WEBM" or ".MP3" or ".OGG" or ".WAV" or ".M4A" or ".MOV" => CoreWebView2WebResourceContext.Media,
                ".VTT" => CoreWebView2WebResourceContext.TextTrack,
                ".WEBMANIFEST" => CoreWebView2WebResourceContext.Manifest,
                _ => CoreWebView2WebResourceContext.Other,
            };
    }

    /// <summary>Has a page's scripts ask the program for what is the program's own by its whole address (https), and read that of what they are answered with; a socket goes to the web.</summary>
    /// <param name="hosts">Whose addresses are the program's own, besides the page's.</param>
    private static string Asking(IReadOnlyList<string> hosts) => $$$"""
        (function(){
        var own='{{{IWebPages.Own}}}',mine=location.protocol.indexOf(own)===0,hosts=[{{{string.Join(',', hosts.Select(Json.Of))}}}];
        if(mine)hosts.push(location.host);if(!hosts.length)return;
        function known(u){return String(u).indexOf(own)===0?String(u).slice(own.length):u;}
        function to(u){try{var a=new URL(u,document.baseURI);}catch(e){return null;}
        return a.protocol.indexOf(own)===0?a.href:/^https?:$/.test(a.protocol)&&hosts.indexOf(a.host)>=0?own+a.href:null;}
        function says(what,name){var get=Object.getOwnPropertyDescriptor(what,name);if(get&&get.get)Object.defineProperty(what,name,{get:function(){return known(get.get.call(this));},configurable:true,enumerable:true});}
        says(Response.prototype,'url');
        function read(answer){
        var headers=new Headers(answer.headers),at=headers.get('{{{At}}}'),words=headers.get('{{{Words}}}'),put=headers.get('{{{Put}}}');if(at===null&&words===null&&put===null)return answer;
        if(put!==null){put.split(',').forEach(function(name){headers.delete(name.trim());});headers.delete('{{{Put}}}');}
        headers.delete('{{{At}}}');headers.delete('{{{Words}}}');
        function is(name,value){Object.defineProperty(answer,name,{value:value,configurable:true});}
        is('headers',headers);if(at!==null){is('url',at);is('redirected',true);}if(words!==null)is('statusText',words);
        return answer;}
        var asks=XMLHttpRequest.prototype;
        function told(name,header){var get=Object.getOwnPropertyDescriptor(asks,name).get;
        Object.defineProperty(asks,name,{get:function(){var it=known(get.call(this)),more=this.asksOwn&&it?this.getResponseHeader(header):null;return more===null?it:more;},configurable:true,enumerable:true});}
        told('responseURL','{{{At}}}');told('statusText','{{{Words}}}');
        var lists=asks.getAllResponseHeaders;asks.getAllResponseHeaders=function(){var all=lists.call(this);return this.asksOwn&&all?all.replace(/^x-passenger-[^\r\n]*\r?\n?/gim,''):all;};
        if(mine)Object.defineProperty(document,'cookie',{get:function(){return tell('{{{Cookies}}}',location.href)||'';},set:function(what){tell('{{{Cookies}}}',location.href+'\n'+what);},configurable:true});
        var ask=window.fetch,Asks=window.Request;
        window.fetch=function(what,how){
        var its=what instanceof Asks?what.url:what,at=to(its);if(!at||(!mine&&known(its)!==its))return ask.apply(window,arguments);
        try{var plain=mine?null:what instanceof Asks?what.clone():what,full=what instanceof Asks?new Asks(what,how):new Asks(at,how);}catch(e){return Promise.reject(e);}
        var headers=new Headers(full.headers);headers.set('{{{Mark}}}','{{{Fetched}}} '+full.credentials);
        var bare=full.method==='GET'||full.method==='HEAD';
        return (bare?Promise.resolve():full.arrayBuffer()).then(function(sent){
        return ask.call(window,at,{method:full.method,headers:headers,body:sent&&sent.byteLength?sent:undefined,signal:full.signal,mode:full.mode==='navigate'?'cors':full.mode,credentials:full.credentials}).then(function(answer){return plain!==null&&answer.headers.get('{{{Left}}}')!==null?ask.call(window,plain,how):read(answer);});});
        };
        var opens=XMLHttpRequest.prototype.open,sends=XMLHttpRequest.prototype.send;
        XMLHttpRequest.prototype.open=function(how,u){var at=/^https?:$/.test(location.protocol)?null:to(u),all=[].slice.call(arguments);this.asksOwn=!!at;this.waits=all.length<3||all[2]!==false;if(at)all[1]=at;return opens.apply(this,all);};
        XMLHttpRequest.prototype.send=function(what){var it=this;
        if(!it.asksOwn)return sends.apply(it,arguments);
        it.setRequestHeader('{{{Mark}}}','{{{Fetched}}}');
        if(!it.waits||!(what instanceof Blob||what instanceof FormData))return sends.call(it,what);
        var read=new Response(what),kind=read.headers.get('content-type');if(kind)it.setRequestHeader('content-type',kind);
        read.arrayBuffer().then(function(bytes){sends.call(it,bytes);});};
        if(window.EventSource){var Hears=window.EventSource;window.EventSource=class EventSource extends Hears{constructor(u,how){super(to(u)||u,how);}get url(){return known(super.url);}};}
        if(mine&&window.WebSocket){var Talks=window.WebSocket;window.WebSocket=class WebSocket extends Talks{constructor(u,how){var a=u;try{a=new URL(u,known(document.baseURI)).href.replace(/^http/,'ws');}catch(e){}
        if(how===undefined)super(a);else super(a,how);}};}
        if(navigator.sendBeacon){var tells=navigator.sendBeacon;navigator.sendBeacon=function(u,what){return tells.call(navigator,to(u)||u,what);};}
        })();
        """;

    /// <param name="hosts">Whose pages the program answers for itself.</param>
    public string Text(CoreWebView2Settings settings, IReadOnlyList<string> hosts) => Asking(hosts) + $$$"""

        tell('{{{Begun}}}',location.href);
        (function(){
        var title='',at=location.href,push=history.pushState,put=history.replaceState;
        function titled(){if(document.title!==title){title=document.title;tell('{{{Titled}}}',title);}}
        function placed(){if(location.href!==at){at=location.href;tell('{{{Placed}}}',at);}}
        history.pushState=function(){push.apply(history,arguments);placed();};
        history.replaceState=function(){put.apply(history,arguments);placed();};
        addEventListener('popstate',placed);addEventListener('hashchange',placed);
        document.addEventListener('DOMContentLoaded',function(){
        title=document.title;tell('{{{Read}}}',title);
        new MutationObserver(titled).observe(document.head||document.documentElement,{childList:true,subtree:true,characterData:true});
        });
        if({{{(settings.AreDefaultContextMenusEnabled ? "false" : "true")}}})document.addEventListener('contextmenu',function(e){e.preventDefault();});
        var view=new EventTarget(),write=JSON.stringify;
        if({{{(settings.IsWebMessageEnabled ? "true" : "false")}}})view.postMessage=function(what){var text=write(what);tell('{{{Sent}}}',text===undefined?'null':text);};
        view.hostObjects={sync:{}};
        window.chrome=window.chrome||{};
        Object.defineProperty(window.chrome,'webview',{value:view,configurable:true});
        })();
        [{{{string.Join(',', own.Values.Select(Json.Of))}}}].forEach(function(text){try{(0,eval)(text);}catch(e){setTimeout(function(){throw e;});}});
        """;

    /// <summary>What a page that forbids scripts made of texts (Content-Security-Policy) fails one by.</summary>
    public const string Forbidden = "EvalError";

    /// <summary>Runs a program's script in the page as one of the page's own, and gives what it came to, or what it failed by.</summary>
    public static string Running(string script) =>
        $$$"""
        (function(text){try{var gave=(0,eval)(text);return {gave:typeof gave==='function'?{}:gave};}
        catch(e){return {failed:e&&e.name||'Error',message:String(e)};}})({{{Json.Of(script)}}})
        """;

    /// <summary>The same where no text may be a script: as a part of one, with a value where it is one and else for what it does.</summary>
    public static IEnumerable<string> RunningAsItStands(string script) => [$"(function(){{return {{gave:({script}\n)}};}})()", $"(function(){{{script}\n;return {{}};}})()"];

    /// <summary>Hands the page a message of the program's, which its own scripts listen for.</summary>
    public static string Posting(string json) => $"(function(){{var view=window.chrome&&window.chrome.webview;if(view)view.dispatchEvent(new MessageEvent('message',{{data:JSON.parse({Json.Of(json)})}}));}})()";
}
