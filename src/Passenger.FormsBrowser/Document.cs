using System.Text;
using Passenger.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.Web.MsHtml;

namespace Passenger.FormsBrowser;

/// <summary>The page a browser shows, as Windows Forms' HtmlDocument holds it: where it is, its title, and its text as a stream.</summary>
internal sealed unsafe class Document(Browser browser) : DocumentFaces
{
    private string letters = "utf-8";

    public override HRESULT get_location(IHTMLLocation** into)
    {
        *into = ComHelpers.GetComPointer<IHTMLLocation>(new Location(browser));
        return HRESULT.S_OK;
    }

    public override HRESULT get_title(BSTR* into)
    {
        *into = new BSTR(browser.Title);
        return HRESULT.S_OK;
    }

    /// <summary>Which letters the page is read in: a text is the web view's as it is.</summary>
    public override HRESULT put_charset(BSTR named)
    {
        letters = named.ToString();
        return HRESULT.S_OK;
    }

    public override HRESULT get_charset(BSTR* into)
    {
        *into = new BSTR(letters);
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

    /// <summary>The page's text: the program's own as it gave it, else what the page is made of now.</summary>
    public override HRESULT Save(IStream* stream, BOOL clears)
    {
        const string Whole = "(document.doctype ? '<!DOCTYPE ' + document.doctype.name + '>' : '') + document.documentElement.outerHTML";
        string text = browser.Given ?? PageText.Of(browser.Ask(Whole)) ?? string.Empty;
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        uint written;
        fixed (byte* from = bytes)
        {
            return stream->Write(from, (uint)bytes.Length, &written);
        }
    }
}

/// <summary>Where a page is (window.location).</summary>
internal sealed unsafe class Location(Browser browser) : LocationFaces
{
    public override HRESULT get_href(BSTR* into)
    {
        *into = new BSTR(browser.Address?.AbsoluteUri ?? string.Empty);
        return HRESULT.S_OK;
    }
}
