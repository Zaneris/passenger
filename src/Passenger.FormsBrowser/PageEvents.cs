using System.Globalization;
using System.Text.Json;
using Passenger.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.Web.MsHtml;
using static Interop;

namespace Passenger.FormsBrowser;

/// <summary>What happens to a page's elements, for who listens to them. The page itself keeps a list of what happened, which the browser asks for now and then while
/// anybody listens: so nothing in it leads to the program, and an entry of a page's own making says no more than its scripts could do to the element themselves.</summary>
internal sealed class PageEvents(Browser browser, PageScripts scripts)
{
    private static readonly string[] OfElements =
    [
        "click", "dblclick", "keypress", "keydown", "keyup", "mouseout", "mouseover", "mousemove", "mousedown", "mouseup", "mouseenter", "mouseleave", "focus", "blur", "focusin", "focusout", "drag", "dragend",
        "dragover", "dragleave", "scroll", "resize",
    ];

    private readonly Dictionary<int, Action<Happened>> listeners = [];
    private int last;

    /// <summary>Who listens to a document's events, which the press that brings a page's menu is one of: asked about that at once, by their numbers as listeners.</summary>
    private readonly Dictionary<int, Mshtml.DHTMLDocumentEvents2> documents = [];

    /// <summary>Whether a page's menu may come up, by who hears of it.</summary>
    public bool MayShowMenu(Happened pressed)
    {
        foreach (Mshtml.DHTMLDocumentEvents2 each in documents.Values.ToArray())
        {
            each.oncontextmenu(pressed);
        }
        return pressed.GetReturnValue() is not false;
    }

    public void Landed()
    {
        listeners.Clear();
        documents.Clear();
        browser.Listens(false);
    }

    /// <summary>Listens to a thing of the page's, by the expression that gives it; the number to stop by.</summary>
    private int Listen(string target, IEnumerable<string> names, Action<Happened> told)
    {
        int number = ++last;
        listeners[number] = told;
        string listed = JsonSerializer.Serialize(names);
        browser.Ask($$"""
            (function(r,t,i,names,number){r.q=r.q||[];r.l=r.l||{};var h=function(e){if(r.q.length<500)r.q.push({l:i,t:e.type,
            b:e.type==='mousemove'?e.buttons:e.button===0?1:e.button===1?4:e.button===2?2:0,x:e.clientX|0,y:e.clientY|0,ox:e.offsetX|0,oy:e.offsetY|0,sx:e.screenX|0,sy:e.screenY|0,k:e.keyCode|0,
            a:!!e.altKey,c:!!e.ctrlKey,s:!!e.shiftKey,e:number(e.target),o:number(e.relatedTarget)});};
            r.l[i]={t:t,h:h,n:names};names.forEach(function(n){t.addEventListener(n,h);});})({{scripts.Registry}},{{target}},{{number.ToString(CultureInfo.InvariantCulture)}},{{listed}},{{scripts.Number}})
            """);
        browser.Listens(true);
        return number;
    }

    public void Stop(int number)
    {
        documents.Remove(number);
        if (listeners.Remove(number))
        {
            scripts.Run($"(function(r,i){{var l=r.l&&r.l[i];if(l){{l.n.forEach(function(n){{l.t.removeEventListener(n,l.h);}});delete r.l[i];}}}})({scripts.Registry},{number.ToString(CultureInfo.InvariantCulture)})");
            browser.Listens(listeners.Count > 0);
        }
    }

    /// <summary>One event by Internet Explorer's name for it, "on" before it, as an app attaches one.</summary>
    public int Attach(string target, string name, Action told) => Listen(target, [name.StartsWith("on", StringComparison.OrdinalIgnoreCase) ? name[2..] : name], _ => told());

    /// <summary>Where a listener to all of a thing's events is joined to it; null for a kind of them no one tells of.</summary>
    public Listening? Point(Guid which, string target)
    {
        if (which == typeof(Mshtml.DHTMLElementEvents2).GUID)
        {
            return new Listening(which, sink => sink is Mshtml.DHTMLElementEvents2 told ? Listen(target, OfElements, happened => Tell(told, happened)) : 0, Stop);
        }
        if (which == typeof(Mshtml.DHTMLDocumentEvents2).GUID)
        {
            return new Listening(which, sink =>
            {
                if (sink is not Mshtml.DHTMLDocumentEvents2 told)
                {
                    return 0;
                }
                int number = Listen(target, OfElements, happened => Tell(told, happened));
                documents[number] = told;
                return number;
            }, Stop);
        }
        return which != typeof(Mshtml.DHTMLWindowEvents2).GUID ? null
            : new Listening(which, sink => sink is Mshtml.DHTMLWindowEvents2 told ? Listen(target, ["focus", "blur", "resize", "scroll"], happened => Tell(told, happened)) : 0, Stop);
    }

    /// <summary>What to ask the page now and then: what happened since the last time.</summary>
    public string Asked => $"(function(r){{var q=r.q||[];r.q=[];return q;}})({scripts.Registry})";

    /// <summary>Raises an event by Internet Explorer's name for it, "on" before it, and has all who listen to what that does hear of it at once.</summary>
    public void Fire(string target, string name) =>
        Raise($"{target}.dispatchEvent(new Event({PageScripts.Written((name.StartsWith("on", StringComparison.OrdinalIgnoreCase) ? name[2..] : name).ToLowerInvariant())},{{bubbles:true,cancelable:true}}))");

    /// <summary>Runs a statement of the page's that may have something happen in it, and tells that before it comes back.</summary>
    public void Raise(string statement = "")
    {
        if (statement.Length > 0)
        {
            browser.Changed();
        }
        if (statement.Length > 0 || listeners.Count > 0)
        {
            browser.Raise($"(function(r){{try{{{statement};}}catch(e){{}}var q=r.q||[];r.q=[];return q;}})({scripts.Registry})", Tell);
        }
    }

    public void Tell(string told)
    {
        using JsonDocument read = JsonDocument.Parse(told);
        if (read.RootElement.ValueKind != JsonValueKind.Array)
        {
            return;
        }
        int page = scripts.Page;
        foreach (JsonElement each in read.RootElement.EnumerateArray())
        {
            // The page may be another by what the program did at the one before.
            if (page != scripts.Page || Happened.Of(each, scripts) is not { } happened)
            {
                continue;
            }
            if (listeners.TryGetValue(happened.Listener, out Action<Happened>? hears))
            {
                hears(happened);
            }
        }
    }

    private static void Tell(Mshtml.DHTMLElementEvents2 to, Happened what)
    {
        switch (what.Kind)
        {
            case "click": to.onclick(what); break;
            case "dblclick": to.ondblclick(what); break;
            case "keypress": to.onkeypress(what); break;
            case "keydown": to.onkeydown(what); break;
            case "keyup": to.onkeyup(what); break;
            case "mouseout": to.onmouseout(what); break;
            case "mouseover": to.onmouseover(what); break;
            case "mousemove": to.onmousemove(what); break;
            case "mousedown": to.onmousedown(what); break;
            case "mouseup": to.onmouseup(what); break;
            case "mouseenter": to.onmouseenter(what); break;
            case "mouseleave": to.onmouseleave(what); break;
            case "focus": to.onfocus(what); break;
            case "blur": to.onblur(what); break;
            case "focusin": to.onfocusin(what); break;
            case "focusout": to.onfocusout(what); break;
            case "drag": to.ondrag(what); break;
            case "dragend": to.ondragend(what); break;
            case "dragover": to.ondragover(what); break;
            case "dragleave": to.ondragleave(what); break;
            case "scroll": to.onscroll(what); break;
            case "resize": to.onresize(what); break;
        }
    }

    private static void Tell(Mshtml.DHTMLDocumentEvents2 to, Happened what)
    {
        switch (what.Kind)
        {
            case "click": to.onclick(what); break;
            case "dblclick": to.ondblclick(what); break;
            case "keypress": to.onkeypress(what); break;
            case "keydown": to.onkeydown(what); break;
            case "keyup": to.onkeyup(what); break;
            case "mouseout": to.onmouseout(what); break;
            case "mouseover": to.onmouseover(what); break;
            case "mousemove": to.onmousemove(what); break;
            case "mousedown": to.onmousedown(what); break;
            case "mouseup": to.onmouseup(what); break;
            case "focusin": to.onfocusin(what); break;
            case "focusout": to.onfocusout(what); break;
        }
    }

    private static void Tell(Mshtml.DHTMLWindowEvents2 to, Happened what)
    {
        switch (what.Kind)
        {
            case "focus": to.onfocus(what); break;
            case "blur": to.onblur(what); break;
            case "resize": to.onresize(what); break;
            case "scroll": to.onscroll(what); break;
        }
    }
}

/// <summary>One thing that happened, as HtmlElementEventArgs reads it. The page went on meanwhile, so what the program makes of it (its return value) changes nothing there, but for its menu.</summary>
internal sealed class Happened : Mshtml.IHTMLEventObj
{
    /// <summary>The one the page waits for the program at, and so the one it can call off.</summary>
    private const string Menu = "contextmenu";

    private readonly Dictionary<string, int> numbers;
    private readonly PageScripts scripts;
    private bool isStopped;
    private object result = true;

    private Happened(string kind, Dictionary<string, int> numbers, PageScripts scripts) => (Kind, this.numbers, this.scripts) = (kind, numbers, scripts);

    public string Kind { get; }

    public int Listener => this["l"];

    private int this[string name] => numbers.GetValueOrDefault(name);

    /// <summary>The press that brings a page's menu, where the program raises it itself.</summary>
    public static Happened Pressed(PageScripts scripts) => new(Menu, [], scripts);

    /// <summary>One as the page listed it; null for an entry that is none, as a page may write what it likes there.</summary>
    public static Happened? Of(JsonElement told, PageScripts scripts)
    {
        if (told.ValueKind != JsonValueKind.Object || !told.TryGetProperty("t", out JsonElement kind) || kind.ValueKind != JsonValueKind.String)
        {
            return null;
        }
        Dictionary<string, int> numbers = new(StringComparer.Ordinal);
        foreach (JsonProperty each in told.EnumerateObject())
        {
            numbers[each.Name] = each.Value.ValueKind == JsonValueKind.True ? 1 : each.Value.ValueKind == JsonValueKind.Number && each.Value.TryGetInt32(out int number) ? number : 0;
        }
        return new Happened(kind.GetString()!, numbers, scripts);
    }

    private IHTMLElement.Interface Element(string name) => (this[name] is > 0 and int number ? scripts.Known(number) : null)!;

    public IHTMLElement.Interface GetSrcElement() => Element("e");

    public IHTMLElement.Interface GetFromElement() => Element(Kind is "mouseover" or "mouseenter" or "focusin" ? "o" : "e");

    public IHTMLElement.Interface GetToElement() => Element(Kind is "mouseover" or "mouseenter" or "focusin" ? "e" : "o");

    public bool GetAltKey() => this["a"] != 0;

    public bool GetCtrlKey() => this["c"] != 0;

    public bool GetShiftKey() => this["s"] != 0;

    public void SetReturnValue(object p)
    {
        if (p is false && Kind != Menu)
        {
            Failures.Tell("what a page does at an event can't be stopped by the program that hears of it: it has been done");
        }
        result = p;
    }

    public object GetReturnValue() => result;

    public void SetCancelBubble(bool p) => isStopped = p;

    public bool GetCancelBubble() => isStopped;

    public void SetKeyCode(int p) => numbers["k"] = p;

    public int GetKeyCode() => this["k"];

    public int GetButton() => this["b"];

    public string GetEventType() => Kind;

    public string GetQualifier() => string.Empty;

    public int GetReason() => 0;

    public int GetX() => this["x"];

    public int GetY() => this["y"];

    public int GetClientX() => this["x"];

    public int GetClientY() => this["y"];

    public int GetOffsetX() => this["ox"];

    public int GetOffsetY() => this["oy"];

    public int GetScreenX() => this["sx"];

    public int GetScreenY() => this["sy"];

    public object GetSrcFilter() => null!;
}
