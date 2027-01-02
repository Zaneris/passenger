using System.Windows.Forms;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;

namespace Passenger.FormsBrowser;

/// <summary>What an app has attached to events of one thing of a page's, each by Internet Explorer's name for it (HtmlElement.AttachEventHandler), until it is detached.</summary>
internal sealed unsafe class Attached(PageEvents events, string script)
{
    private readonly List<(HtmlToClrEventProxy Told, int Number)> all = [];

    public HRESULT Add(BSTR name, IDispatch* told, VARIANT_BOOL* into)
    {
        *into = false;
        if (Named(name) is var refused && refused.Failed)
        {
            return refused;
        }
        if (ComHelpers.GetObjectForIUnknown(told) is HtmlToClrEventProxy proxy)
        {
            all.Add((proxy, events.Attach(script, name.ToString(), proxy.OnHtmlEvent)));
            *into = true;
        }
        return HRESULT.S_OK;
    }

    public HRESULT Remove(IDispatch* told)
    {
        if (ComHelpers.GetObjectForIUnknown(told) is HtmlToClrEventProxy proxy)
        {
            foreach ((HtmlToClrEventProxy each, int number) in all.Where(each => each.Told == proxy).ToArray())
            {
                events.Stop(number);
                all.Remove((each, number));
            }
        }
        return HRESULT.S_OK;
    }

    /// <summary>What Internet Explorer says of a name that is none.</summary>
    private static HRESULT Named(BSTR name) => name.Value is null ? HRESULT.E_INVALIDARG : name.Length == 0 ? HRESULT.DISP_E_UNKNOWNNAME : HRESULT.S_OK;
}
