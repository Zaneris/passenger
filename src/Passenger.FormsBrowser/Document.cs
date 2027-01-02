using System.Globalization;
using System.Text;
using Passenger.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Variant;
using Windows.Win32.Web.MsHtml;

namespace Passenger.FormsBrowser;

/// <summary>The page a browser shows, as Windows Forms' HtmlDocument holds it: where it is, its title, and its text as a stream.</summary>
internal sealed unsafe class Document(Browser browser, PageScripts asks, PageEvents events) : DocumentFaces, IConnectionPointContainer.Interface
{
    public HRESULT EnumConnectionPoints(IEnumConnectionPoints** points)
    {
        *points = null;
        return Refused("IConnectionPointContainer.EnumConnectionPoints");
    }

    public HRESULT FindConnectionPoint(Guid* which, IConnectionPoint** point) => Listening.Give(events.Point(*which, "document"), point);

    private readonly Attached attached = new(events, "document");

    /// <summary>Whether the program began the page anew with it, which is nowhere then.</summary>
    private bool isOpened;

    public override HRESULT attachEvent(BSTR name, IDispatch* told, VARIANT_BOOL* into) => attached.Add(name, told, into);

    public override HRESULT detachEvent(BSTR name, IDispatch* told) => attached.Remove(told);

    public override HRESULT fireEvent(BSTR name, VARIANT* about, VARIANT_BOOL* into)
    {
        *into = !"oncontextmenu".Equals(name.ToString(), StringComparison.OrdinalIgnoreCase) || events.MayShowMenu(Happened.Pressed(asks));
        events.Fire("document", name.ToString());
        return HRESULT.S_OK;
    }

    private string letters = "utf-8";

    private HRESULT Listed(IHTMLElementCollection** into, string expression)
    {
        *into = Element.Given<IHTMLElementCollection>(asks.ListOf(expression));
        return HRESULT.S_OK;
    }

    private HRESULT Found(IHTMLElement** into, string expression)
    {
        *into = Element.Given<IHTMLElement>(asks.ElementOf(expression));
        return HRESULT.S_OK;
    }

    /// <summary>Its body, which it has none of until a page is there.</summary>
    public override HRESULT get_body(IHTMLElement** into) => Found(into, browser.Place.Length == 0 ? "null" : "document.body");

    public override HRESULT get_activeElement(IHTMLElement** into) => Found(into, "document.activeElement");

    /// <summary>By its id, whichever way its letters are written, as Internet Explorer finds it unless a page asks for its later ways; one written just so goes first.</summary>
    public override HRESULT getElementById(BSTR id, IHTMLElement** into) => id.Value is null ? HRESULT.E_INVALIDARG
        : Found(into, $"(function(i){{return document.getElementById(i)||(i?document.querySelector('[id=\"'+CSS.escape(i)+'\" i]'):null);}})({PageScripts.Written(PageScripts.Text(id))})");

    /// <summary>What lies there, and where nothing else does the root, within the page or beside it: the body, in a page without a doctype.</summary>
    public override HRESULT elementFromPoint(int x, int y, IHTMLElement** into) =>
        Found(into, $"(function(e,d){{return e&&e!==d.documentElement?e:d.compatMode==='BackCompat'?d.body:d.documentElement;}})(document.elementFromPoint({PageScripts.Written(x)},{PageScripts.Written(y)}),document)");

    /// <summary>By its name, or by a whole tag with what the element is to have, which Internet Explorer takes as well.</summary>
    public override HRESULT createElement(BSTR tag, IHTMLElement** into) => tag.Value is null ? HRESULT.E_INVALIDARG
        : Found(into, $"(function(t){{if(t.charAt(0)!=='<')return document.createElement(t);var m=document.createElement('template');m.innerHTML=t;return document.adoptNode(m.content.firstElementChild);}})({PageScripts.Written(PageScripts.Text(tag))})");

    public override HRESULT getElementsByTagName(BSTR tag, IHTMLElementCollection** into) => tag.Value is null ? HRESULT.E_INVALIDARG : Listed(into, $"document.getElementsByTagName({PageScripts.Written(tag.ToString())})");

    public override HRESULT get_all(IHTMLElementCollection** into) => Listed(into, "document.querySelectorAll('*')");

    public override HRESULT get_forms(IHTMLElementCollection** into) => Listed(into, "document.forms");

    public override HRESULT get_links(IHTMLElementCollection** into) => Listed(into, "document.links");

    public override HRESULT get_images(IHTMLElementCollection** into) => Listed(into, "document.images");

    public override HRESULT get_Script(IDispatch** into)
    {
        *into = Element.Given<IDispatch>(new Scripts(browser, asks));
        return HRESULT.S_OK;
    }

    public override HRESULT get_parentWindow(IHTMLWindow2** into)
    {
        *into = Element.Given<IHTMLWindow2>(new PageWindow(browser, asks, events));
        return HRESULT.S_OK;
    }

    public override HRESULT get_cookie(BSTR* into)
    {
        *into = PageScripts.Told(asks.TextOf("document.cookie"));
        return HRESULT.S_OK;
    }

    public override HRESULT put_cookie(BSTR value)
    {
        asks.Do($"document.cookie={PageScripts.Written(PageScripts.Text(value))}");
        return HRESULT.S_OK;
    }

    /// <summary>The part of its address by which it is at one with others, which only a part of its own can be made.</summary>
    public override HRESULT put_domain(BSTR value)
    {
        const int Failed = unchecked((int)0x800A01BC);
        return asks.Is($"(function(d){{document.domain=d;return d!==''&&document.domain===d;}})({PageScripts.Written(PageScripts.Text(value))})") ? HRESULT.S_OK : (HRESULT)Failed;
    }

    public override HRESULT get_domain(BSTR* into)
    {
        *into = new BSTR(asks.TextOf("document.domain"));
        return HRESULT.S_OK;
    }

    public override HRESULT put_title(BSTR value)
    {
        asks.Do($"document.title={PageScripts.Written(PageScripts.Text(value))}");
        return HRESULT.S_OK;
    }

    public override HRESULT focus()
    {
        asks.Do("window.focus()");
        return HRESULT.S_OK;
    }

    public override HRESULT hasFocus(VARIANT_BOOL* into)
    {
        *into = asks.Is("document.hasFocus()");
        return HRESULT.S_OK;
    }

    /// <summary>Writes at the page's end, or a page anew once it was opened for that.</summary>
    public override HRESULT write(SAFEARRAY* given)
    {
        browser.Anew();
        VARIANT* all = (VARIANT*)given->pvData;
        for (int i = 0; i < given->rgsabound[0].cElements; i++)
        {
            asks.Do($"document.write({PageScripts.Written(all[i].ToObject())})");
        }
        return HRESULT.S_OK;
    }

    public override HRESULT open(BSTR kind, VARIANT name, VARIANT how, VARIANT replaces, IDispatch** into)
    {
        browser.Anew();
        asks.Do("document.open()");
        // The same page, and another object to who compares the two.
        *into = Element.Given<IDispatch>(new Document(browser, asks, events) { isOpened = true });
        return HRESULT.S_OK;
    }

    public override HRESULT close()
    {
        asks.Do("document.close()");
        return HRESULT.S_OK;
    }

    /// <summary>Does one of a page's commands: one of Internet Explorer's the web view hasn't got does nothing, and one neither has is refused.</summary>
    public override HRESULT execCommand(BSTR command, VARIANT_BOOL shows, VARIANT value, VARIANT_BOOL* into)
    {
        const int NotSupported = unchecked((int)0x80040100);
        string name = PageScripts.Text(command);
        *into = false;
        if (!asks.Is($"document.queryCommandSupported({PageScripts.Written(name)})"))
        {
            if (!PageCommands.Knows(name))
            {
                return (HRESULT)NotSupported;
            }
            Failures.Tell($"the command {name} of a web page is Internet Explorer's, and the system's web view does nothing by it");
            return HRESULT.S_OK;
        }
        *into = asks.Is($"document.execCommand({PageScripts.Written(name)},false,{PageScripts.Written(value.ToObject())})");
        return HRESULT.S_OK;
    }

    public override HRESULT get_location(IHTMLLocation** into)
    {
        *into = ComHelpers.GetComPointer<IHTMLLocation>(new Location(isOpened || browser.Place.Length == 0 ? "about:blank" : browser.Place));
        return HRESULT.S_OK;
    }

    public override HRESULT get_title(BSTR* into)
    {
        *into = new BSTR(browser.IsChanged ? asks.TextOf("document.title") : browser.Title);
        return HRESULT.S_OK;
    }

    /// <summary>The colors a page has in Internet Explorer that says none itself.</summary>
    private const int White = 0xFFFFFF, Black = 0, Blue = 0x0000FF, Purple = 0x800080;

    private HRESULT Color(VARIANT* into, string of, int otherwise)
    {
        *into = VARIANT.FromObject(PageColors.Read(asks.TextOf($"document.{of}"), otherwise));
        return HRESULT.S_OK;
    }

    private HRESULT PutColor(string of, VARIANT value)
    {
        asks.Do($"document.{of}={PageScripts.Written(PageColors.Given(value.ToObject()))}");
        return HRESULT.S_OK;
    }

    public override HRESULT get_bgColor(VARIANT* into) => Color(into, "bgColor", White);

    public override HRESULT put_bgColor(VARIANT value) => PutColor("bgColor", value);

    public override HRESULT get_fgColor(VARIANT* into) => Color(into, "fgColor", Black);

    public override HRESULT put_fgColor(VARIANT value) => PutColor("fgColor", value);

    public override HRESULT get_linkColor(VARIANT* into) => Color(into, "linkColor", Blue);

    public override HRESULT put_linkColor(VARIANT value) => PutColor("linkColor", value);

    public override HRESULT get_alinkColor(VARIANT* into) => Color(into, "alinkColor", Blue);

    public override HRESULT put_alinkColor(VARIANT value) => PutColor("alinkColor", value);

    public override HRESULT get_vlinkColor(VARIANT* into) => Color(into, "vlinkColor", Purple);

    public override HRESULT put_vlinkColor(VARIANT value) => PutColor("vlinkColor", value);

    /// <summary>Which letters the page is read in: a text is the web view's as it is, and "unicode", which Windows Forms says of each it gives, changes nothing of one already read.</summary>
    public override HRESULT put_charset(BSTR named)
    {
        string name = PageScripts.Text(named).ToLowerInvariant();
        if (name != Given && !IsOfLetters(name))
        {
            return HRESULT.E_INVALIDARG;
        }
        letters = name == Given ? letters : name;
        return HRESULT.S_OK;
    }

    public override HRESULT get_charset(BSTR* into)
    {
        *into = new BSTR(letters);
        return HRESULT.S_OK;
    }

    private const string Given = "unicode";

    private static bool IsOfLetters(string name) => name.Length > 0 && (CodePagesEncodingProvider.Instance.GetEncoding(name) is not null
        || Array.Exists(Encoding.GetEncodings(), each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));

    private string? usual;

    /// <summary>Which letters a page that names none is read in: the ones of the person's own language, until the program says others.</summary>
    public override HRESULT get_defaultCharset(BSTR* into)
    {
        *into = new BSTR(usual ?? (CultureInfo.CurrentCulture.TextInfo.ANSICodePage is > 0 and var page ? CodePagesEncodingProvider.Instance.GetEncoding(page)?.WebName : null) ?? "utf-8");
        return HRESULT.S_OK;
    }

    public override HRESULT put_defaultCharset(BSTR named)
    {
        usual = PageScripts.Told(PageScripts.Text(named)).ToString();
        return HRESULT.S_OK;
    }

    /// <summary>Whether it is read from the right, which its root says.</summary>
    public override HRESULT get_dir(BSTR* into)
    {
        *into = PageScripts.Told(asks.TextOf("document.dir"));
        return HRESULT.S_OK;
    }

    public override HRESULT put_dir(BSTR value)
    {
        asks.Do($"document.dir={PageScripts.Written(PageScripts.Text(value))}");
        return HRESULT.S_OK;
    }

    /// <summary>What kind of file the page is, as the system names it to the person.</summary>
    public override HRESULT get_mimeType(BSTR* into)
    {
        *into = new BSTR(BoxWords.Of(BoxWords.PageKind));
        return HRESULT.S_OK;
    }

    public override HRESULT IsDirty() => HRESULT.S_FALSE;

    public override HRESULT InitNew() => HRESULT.S_OK;

    /// <summary>A text of the program's own, in UTF-8 or as the mark before it says.</summary>
    public override HRESULT Load(IStream* stream)
    {
        const int Piece = 4096;
        using MemoryStream all = new();
        byte* piece = stackalloc byte[Piece];
        uint read;
        while (stream->Read(piece, Piece, &read).Succeeded && read > 0)
        {
            all.Write(new ReadOnlySpan<byte>(piece, (int)read));
        }
        all.Position = 0;
        using StreamReader reader = new(all, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        browser.Load(reader.ReadToEnd());
        return HRESULT.S_OK;
    }

    /// <summary>The page's text: the program's own as it gave it, a file's as it is there, else what the page is made of now. Before any page is there it has the one Internet Explorer begins with.</summary>
    public override HRESULT Save(IStream* stream, BOOL clears)
    {
        const string Whole = "(document.doctype ? '<!DOCTYPE ' + document.doctype.name + '>' : '') + document.documentElement.outerHTML";
        byte[] bytes = browser.Written ?? Encoding.UTF8.GetBytes(browser.Place.Length == 0 ? "<HTML></HTML>" : browser.Given ?? PageText.Of(browser.Ask(Whole)) ?? string.Empty);
        uint written;
        fixed (byte* from = bytes)
        {
            return stream->Write(from, (uint)bytes.Length, &written);
        }
    }
}

/// <summary>Where a page is (window.location).</summary>
internal sealed unsafe class Location(string place) : LocationFaces
{
    public override HRESULT get_href(BSTR* into)
    {
        *into = new BSTR(place);
        return HRESULT.S_OK;
    }
}
