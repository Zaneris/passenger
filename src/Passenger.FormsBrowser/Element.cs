using System.Text.Json;
using System.Windows.Forms;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Variant;
using Windows.Win32.Web.MsHtml;

namespace Passenger.FormsBrowser;

/// <summary>An element of the page, as Windows Forms' HtmlElement holds it. One of a page that is gone says nothing any more.</summary>
internal sealed unsafe class Element(Browser browser, PageScripts scripts, PageEvents events, int number) : ElementFaces, IConnectionPointContainer.Interface
{
    private readonly List<(HtmlToClrEventProxy Told, int Number)> attached = [];
    private readonly int page = scripts.Page;
    private readonly Names names = new();

    /// <summary>It as a script writes it.</summary>
    public string Script => page == scripts.Page ? scripts.Of(number) : "null";

    private HRESULT Text(BSTR* into, string member)
    {
        *into = new BSTR(scripts.TextOf($"{Script}.{member}"));
        return HRESULT.S_OK;
    }

    private HRESULT Whole(int* into, string member)
    {
        *into = scripts.WholeOf($"{Script}.{member}");
        return HRESULT.S_OK;
    }

    private HRESULT Put(string member, object? value)
    {
        scripts.Do($"{Script}.{member}={PageScripts.Written(value)}");
        return HRESULT.S_OK;
    }

    private HRESULT Do(string call)
    {
        scripts.Do($"{Script}.{call}");
        return HRESULT.S_OK;
    }

    internal static T* Given<T>(object? made) where T : unmanaged, IComIID => made is null ? null : ComHelpers.GetComPointer<T>(made);

    public override HRESULT get_tagName(BSTR* into) => Text(into, "tagName");

    public override HRESULT get_id(BSTR* into) => Text(into, "id");

    public override HRESULT put_id(BSTR value) => Put("id", value.ToString());

    public override HRESULT get_innerHTML(BSTR* into) => Text(into, "innerHTML");

    public override HRESULT put_innerHTML(BSTR value) => Put("innerHTML", value.ToString());

    /// <summary>Its words with Windows' ends of lines, and none at the end, as programs cut them up by.</summary>
    private HRESULT Words(BSTR* into)
    {
        *into = new BSTR(scripts.TextOf($"{Script}.innerText").ReplaceLineEndings("\r\n").TrimEnd('\r', '\n'));
        return HRESULT.S_OK;
    }

    public override HRESULT get_innerText(BSTR* into) => Words(into);

    public override HRESULT put_innerText(BSTR value) => Put("innerText", value.ToString());

    public override HRESULT get_outerHTML(BSTR* into) => Text(into, "outerHTML");

    public override HRESULT put_outerHTML(BSTR value) => Put("outerHTML", value.ToString());

    public override HRESULT get_outerText(BSTR* into) => Words(into);

    public override HRESULT put_outerText(BSTR value) => Do($"replaceWith({PageScripts.Written(value.ToString())})");

    /// <summary>What the element has by a name, its own state first, then what its tag says: text alone, as Windows Forms makes nothing of the rest.</summary>
    public override HRESULT getAttribute(BSTR name, int how, VARIANT* into)
    {
        string named = PageScripts.Written(name.ToString());
        PageScripts.Give(scripts.Ask($"(function(e,n){{var p=e[n];return typeof p==='string'||typeof p==='number'||typeof p==='boolean'?p:e.getAttribute(n);}})({Script},{named})"), into);
        return HRESULT.S_OK;
    }

    public override HRESULT setAttribute(BSTR name, VARIANT value, int how)
    {
        scripts.Do($"(function(e,n,v){{if(n in e&&typeof e[n]!=='object')e[n]=v;else e.setAttribute(n,v);}})({Script},{PageScripts.Written(name.ToString())},{PageScripts.Written(value.ToObject())})");
        return HRESULT.S_OK;
    }

    public override HRESULT get_parentElement(IHTMLElement** into)
    {
        *into = Given<IHTMLElement>(scripts.ElementOf($"{Script}.parentElement"));
        return HRESULT.S_OK;
    }

    public override HRESULT get_offsetParent(IHTMLElement** into)
    {
        *into = Given<IHTMLElement>(scripts.ElementOf($"{Script}.offsetParent"));
        return HRESULT.S_OK;
    }

    public override HRESULT get_children(IDispatch** into)
    {
        *into = (IDispatch*)Given<IHTMLElementCollection>(scripts.ListOf($"{Script}.children"));
        return HRESULT.S_OK;
    }

    public override HRESULT get_all(IDispatch** into)
    {
        *into = (IDispatch*)Given<IHTMLElementCollection>(scripts.ListOf($"{Script}.querySelectorAll('*')"));
        return HRESULT.S_OK;
    }

    public override HRESULT getElementsByTagName(BSTR tag, IHTMLElementCollection** into)
    {
        *into = Given<IHTMLElementCollection>(scripts.ListOf($"{Script}.getElementsByTagName({PageScripts.Written(tag.ToString())})"));
        return HRESULT.S_OK;
    }

    public override HRESULT get_firstChild(IHTMLDOMNode** into)
    {
        *into = Given<IHTMLDOMNode>(scripts.ElementOf($"{Script}.firstElementChild"));
        return HRESULT.S_OK;
    }

    public override HRESULT get_nextSibling(IHTMLDOMNode** into)
    {
        *into = Given<IHTMLDOMNode>(scripts.ElementOf($"{Script}.nextElementSibling"));
        return HRESULT.S_OK;
    }

    public override HRESULT get_canHaveChildren(VARIANT_BOOL* into)
    {
        *into = !scripts.Is($"/^(area|base|br|col|embed|hr|img|input|link|meta|param|source|track|wbr)$/i.test({Script}.tagName)");
        return HRESULT.S_OK;
    }

    /// <summary>Puts another of the page's elements beside this one or within it, as an app makes them.</summary>
    public override HRESULT insertAdjacentElement(BSTR where, IHTMLElement* put, IHTMLElement** into)
    {
        *into = null;
        if (put == null || ComHelpers.GetObjectForIUnknown(put) is not Element other)
        {
            return HRESULT.E_INVALIDARG;
        }
        scripts.Do($"{Script}.insertAdjacentElement({PageScripts.Written(where.ToString())},{other.Script})");
        *into = Given<IHTMLElement>(other);
        return HRESULT.S_OK;
    }

    public override HRESULT get_style(IHTMLStyle** into)
    {
        *into = Given<IHTMLStyle>(new ElementStyle(scripts, this));
        return HRESULT.S_OK;
    }

    public override HRESULT get_document(IDispatch** into) => browser.get_Document(into);

    public override HRESULT get_clientHeight(int* into) => Whole(into, "clientHeight");

    public override HRESULT get_clientWidth(int* into) => Whole(into, "clientWidth");

    public override HRESULT get_clientTop(int* into) => Whole(into, "clientTop");

    public override HRESULT get_clientLeft(int* into) => Whole(into, "clientLeft");

    public override HRESULT get_offsetHeight(int* into) => Whole(into, "offsetHeight");

    public override HRESULT get_offsetWidth(int* into) => Whole(into, "offsetWidth");

    public override HRESULT get_offsetTop(int* into) => Whole(into, "offsetTop");

    public override HRESULT get_offsetLeft(int* into) => Whole(into, "offsetLeft");

    public override HRESULT get_scrollHeight(int* into) => Whole(into, "scrollHeight");

    public override HRESULT get_scrollWidth(int* into) => Whole(into, "scrollWidth");

    public override HRESULT get_scrollTop(int* into) => Whole(into, "scrollTop");

    public override HRESULT get_scrollLeft(int* into) => Whole(into, "scrollLeft");

    public override HRESULT put_scrollTop(int value) => Put("scrollTop", value);

    public override HRESULT put_scrollLeft(int value) => Put("scrollLeft", value);

    public override HRESULT scrollIntoView(VARIANT top) => Do($"scrollIntoView({PageScripts.Written(top.ToObject())})");

    public override HRESULT get_tabIndex(short* into)
    {
        *into = (short)scripts.WholeOf($"{Script}.tabIndex");
        return HRESULT.S_OK;
    }

    public override HRESULT put_tabIndex(short value) => Put("tabIndex", value);

    public override HRESULT get_disabled(VARIANT_BOOL* into)
    {
        *into = scripts.Is($"{Script}.disabled");
        return HRESULT.S_OK;
    }

    public override HRESULT put_disabled(VARIANT_BOOL value) => Put("disabled", (bool)value);

    public override HRESULT focus() => Do("focus()");

    public override HRESULT blur() => Do("blur()");

    /// <summary>An event as Internet Explorer names it, with "on" before.</summary>
    public override HRESULT fireEvent(BSTR name, VARIANT* about, VARIANT_BOOL* into)
    {
        string named = name.ToString();
        named = named.StartsWith("on", StringComparison.OrdinalIgnoreCase) ? named[2..] : named;
        scripts.Do($"{Script}.dispatchEvent(new Event({JsonSerializer.Serialize(named.ToLowerInvariant())},{{bubbles:true,cancelable:true}}))");
        *into = true;
        return HRESULT.S_OK;
    }

    // What happens to it.

    public HRESULT EnumConnectionPoints(IEnumConnectionPoints** points)
    {
        *points = null;
        return Refused("IConnectionPointContainer.EnumConnectionPoints");
    }

    public HRESULT FindConnectionPoint(Guid* which, IConnectionPoint** point) => Listening.Give(events.Point(*which, Script), point);

    public override HRESULT attachEvent(BSTR name, IDispatch* told, VARIANT_BOOL* into)
    {
        *into = false;
        if (ComHelpers.GetObjectForIUnknown(told) is HtmlToClrEventProxy proxy)
        {
            attached.Add((proxy, events.Attach(Script, name.ToString(), proxy.OnHtmlEvent)));
            *into = true;
        }
        return HRESULT.S_OK;
    }

    public override HRESULT detachEvent(BSTR name, IDispatch* told)
    {
        if (ComHelpers.GetObjectForIUnknown(told) is HtmlToClrEventProxy proxy)
        {
            foreach ((HtmlToClrEventProxy each, int number) in attached.Where(each => each.Told == proxy).ToArray())
            {
                events.Stop(number);
                attached.Remove((each, number));
            }
        }
        return HRESULT.S_OK;
    }

    // Any other member by its name, as InvokeMember has it.

    public override HRESULT GetIDsOfNames(Guid* face, PWSTR* asked, uint count, uint language, int* into) => names.Of(asked, count, into, name => scripts.Is($"{PageScripts.Written(name)} in {Script}"));

    public override HRESULT Invoke(int member, Guid* face, uint language, DISPATCH_FLAGS how, DISPPARAMS* given, VARIANT* into, EXCEPINFO* failed, uint* wrong)
    {
        if (names[member] is not { } name)
        {
            return HRESULT.DISP_E_MEMBERNOTFOUND;
        }
        browser.Changed();
        string? told = scripts.Ask($"(function(e,n){{var p=e[n];return typeof p==='function'?p.apply(e,[{PageScripts.Arguments(given)}]):p;}})({Script},{PageScripts.Written(name)})");
        if (into != null)
        {
            PageScripts.Give(told, into);
        }
        return HRESULT.S_OK;
    }
}

/// <summary>How an element is drawn by its own tag (its style attribute).</summary>
internal sealed unsafe class ElementStyle(PageScripts scripts, Element element) : StyleFaces
{
    public override HRESULT get_cssText(BSTR* into)
    {
        *into = new BSTR(scripts.TextOf($"{element.Script}.style.cssText"));
        return HRESULT.S_OK;
    }

    public override HRESULT put_cssText(BSTR value)
    {
        scripts.Do($"{element.Script}.style.cssText={PageScripts.Written(value.ToString())}");
        return HRESULT.S_OK;
    }
}

/// <summary>Several elements, by the expression that gives them: asked anew as the page may have changed, and many at once, as Windows Forms asks how many there are before each that it goes through.</summary>
internal sealed unsafe class ElementList(PageScripts scripts, string expression) : ElementListFaces
{
    private const int AtOnce = 500;

    private ((long, int) At, int Count)? counted;
    private ((long, int) At, int From, IReadOnlyList<Element> Elements)? part;

    public override HRESULT get_length(int* into)
    {
        if (counted is not var (at, count) || at != scripts.Moment)
        {
            count = scripts.WholeOf($"({expression}).length");
            counted = (scripts.Moment, count);
        }
        *into = count;
        return HRESULT.S_OK;
    }

    private Element? At(int place)
    {
        if (part is not var (at, from, elements) || at != scripts.Moment || place < from || place >= from + AtOnce)
        {
            (from, elements) = (place, scripts.ElementsOf(expression, place, AtOnce));
            part = (scripts.Moment, from, elements);
        }
        return elements.ElementAtOrDefault(place - from);
    }

    /// <summary>One by its place, or by its id or its name.</summary>
    public override HRESULT item(VARIANT name, VARIANT index, IDispatch** into)
    {
        Element? found = name.ToObject() switch
        {
            int at => at >= 0 ? At(at) : null,
            string named => scripts.ElementOf($"Array.prototype.find.call({expression},function(e){{return e.id==={PageScripts.Written(named)}||e.getAttribute('name')==={PageScripts.Written(named)};}})"),
            _ => null,
        };
        *into = (IDispatch*)Element.Given<IHTMLElement>(found);
        return HRESULT.S_OK;
    }
}

/// <summary>The scripts of a page, each called by its name.</summary>
internal sealed unsafe class Scripts(Browser browser, PageScripts scripts) : ScriptFaces
{
    private readonly Names names = new();

    public override HRESULT GetIDsOfNames(Guid* face, PWSTR* asked, uint count, uint language, int* into) => names.Of(asked, count, into, name => scripts.Is($"typeof window[{PageScripts.Written(name)}]==='function'"));

    public override HRESULT Invoke(int member, Guid* face, uint language, DISPATCH_FLAGS how, DISPPARAMS* given, VARIANT* into, EXCEPINFO* failed, uint* wrong)
    {
        if (names[member] is not { } name)
        {
            return HRESULT.DISP_E_MEMBERNOTFOUND;
        }
        browser.Changed();
        string? told = scripts.Ask($"window[{PageScripts.Written(name)}].apply(window,[{PageScripts.Arguments(given)}])");
        if (into != null)
        {
            PageScripts.Give(told, into);
        }
        return HRESULT.S_OK;
    }
}

/// <summary>The window a page is in, as its scripts know it.</summary>
internal sealed unsafe class PageWindow(Browser browser, PageScripts scripts, PageEvents events) : PageWindowFaces, IConnectionPointContainer.Interface
{
    public HRESULT EnumConnectionPoints(IEnumConnectionPoints** points)
    {
        *points = null;
        return Refused("IConnectionPointContainer.EnumConnectionPoints");
    }

    public HRESULT FindConnectionPoint(Guid* which, IConnectionPoint** point) => Listening.Give(events.Point(*which, "window"), point);

    private HRESULT Do(string statement)
    {
        scripts.Do(statement);
        return HRESULT.S_OK;
    }

    public override HRESULT get_name(BSTR* into)
    {
        *into = new BSTR(scripts.TextOf("window.name"));
        return HRESULT.S_OK;
    }

    public override HRESULT put_name(BSTR value) => Do($"window.name={PageScripts.Written(value.ToString())}");

    public override HRESULT get_document(IHTMLDocument2** into) => browser.get_Document((IDispatch**)into);

    public override HRESULT get_closed(VARIANT_BOOL* into)
    {
        *into = false;
        return HRESULT.S_OK;
    }

    public override HRESULT focus() => Do("window.focus()");

    public override HRESULT blur() => Do("window.blur()");

    public override HRESULT scrollTo(int x, int y) => Do($"window.scrollTo({PageScripts.Written(x)},{PageScripts.Written(y)})");

    public override HRESULT alert(BSTR message) => Do($"window.alert({PageScripts.Written(message.ToString())})");

    /// <summary>How many frames: a page's frames are not told apart here.</summary>
    public override HRESULT get_length(int* into)
    {
        *into = 0;
        return HRESULT.S_OK;
    }
}
