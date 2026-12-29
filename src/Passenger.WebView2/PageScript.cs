using System.Globalization;

namespace Microsoft.Web.WebView2.Core;

/// <summary>What every page begins with: chrome.webview, by which it and the program send each other what they like, and the word it gives of itself as it comes. The function
/// that takes a page's word to the program is given it by who shows the page, as "tell".</summary>
internal sealed class PageScript
{
    public const string Begun = "begun", Read = "read", Titled = "titled", Placed = "placed", Sent = "sent";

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

    public string Text(CoreWebView2Settings settings) => $$$"""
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
