using System.Windows.Forms;
using Passenger.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;
using Windows.Win32.System.Ole;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Passenger.FormsBrowser;

/// <summary>What stands in a form for an ActiveX control that isn't there: it is held, placed, shown and let go of as the control would be, and its window says which one is missing and why. It has none of the
/// control's own calls, so those fail as they do before a control is ready.</summary>
internal sealed unsafe class Absent(Guid which) : Keeping, IOleObject.Interface, IOleWindow.Interface, IOleInPlaceObject.Interface, IOleInPlaceActiveObject.Interface, IOleControl.Interface,
    IConnectionPointContainer.Interface, IPersistStream.Interface, IManagedWrapper<IOleObject, IOleWindow, IOleInPlaceObject, IOleInPlaceActiveObject, IOleControl, IConnectionPointContainer, IPersistStreamInit,
        IPersistStorage, IPersistPropertyBag, IPersistStream>
{
    private PageHolder? shows;
    private ToolTip? tip;

    /// <summary>The control as the program names it: the class it made for it, or else the number of its own.</summary>
    private string Name => Host?.GetType() is { } made && made != typeof(AxHost) ? made.Name : which.ToString("B");

    public HRESULT SetClientSite(IOleClientSite* site)
    {
        HeldBy(site);
        if (site != null)
        {
            Failures.Tell($"{Name} is an ActiveX control ({which:B}), and those run on Windows alone: its place in the form says so, and what the program calls of it fails");
        }
        return HRESULT.S_OK;
    }

    public HRESULT GetClientSite(IOleClientSite** site) => Nothing((void**)site);

    public HRESULT DoVerb(int verb, MSG* message, IOleClientSite* site, int index, HWND parent, RECT* place)
    {
        const int Hide = -3, AsItIs = 5;
        if (verb == Hide)
        {
            Show(0);
            return HRESULT.S_OK;
        }
        if (Window == 0)
        {
            shows = PageHolder.Make((nint)parent.Value, new Win32.Rect(place->left, place->top, place->right, place->bottom));
            if (shows is null)
            {
                return HRESULT.E_FAIL;
            }
            shows.Cut = Unfold;
            string says = BoxWords.With(BoxWords.NoActiveX, Name);
            shows.Say(says);
            TellReaders(says);
        }
        Stands();
        Show(AsItIs);
        return HRESULT.S_OK;
    }

    /// <summary>A reader asks the form's control, which has no words of its window's: a name the program gave it stays, and the words come after it then.</summary>
    private void TellReaders(string says)
    {
        if (Host is not { } held)
        {
            return;
        }
        if (string.IsNullOrEmpty(held.AccessibleName))
        {
            held.AccessibleName = says;
        }
        else if (held.AccessibleName != says && string.IsNullOrEmpty(held.AccessibleDescription))
        {
            held.AccessibleDescription = says;
        }
    }

    private nint Window => shows?.Handle ?? 0;

    private void Show(int how)
    {
        if (Window != 0)
        {
            WindowCalls.ShowWindow(Window, how);
        }
    }

    /// <summary>A control too small for the words shows them as the mouse rests on it.</summary>
    private void Unfold(string? words)
    {
        if (Host is { IsDisposed: false } shown && words != tip?.GetToolTip(shown))
        {
            tip ??= new ToolTip();
            tip.SetToolTip(shown, words);
        }
    }

    public HRESULT GetWindow(HWND* into)
    {
        *into = (HWND)Window;
        return Window == 0 ? HRESULT.E_FAIL : HRESULT.S_OK;
    }

    public HRESULT SetObjectRects(RECT* place, RECT* within)
    {
        const uint KeepsOrder = 0x14;
        WindowCalls.SetWindowPos(Window, 0, place->left, place->top, place->right - place->left, place->bottom - place->top, KeepsOrder);
        return HRESULT.S_OK;
    }

    public HRESULT GetExtent(DVASPECT aspect, SIZE* size)
    {
        System.Drawing.Size whole = Host?.Size ?? default;
        return Measured(size, whole.Width, whole.Height);
    }

    public HRESULT InPlaceDeactivate() => Close(0);

    public HRESULT Close(uint how)
    {
        Leaves();
        tip?.Dispose();
        shows?.Close();
        (tip, shows) = (null, null);
        return HRESULT.S_OK;
    }

    public HRESULT GetMiscStatus(DVASPECT aspect, OLEMISC* status)
    {
        *status = OLEMISC.OLEMISC_SETCLIENTSITEFIRST | OLEMISC.OLEMISC_ACTIVATEWHENVISIBLE | OLEMISC.OLEMISC_INSIDEOUT;
        return HRESULT.S_OK;
    }

    public HRESULT GetUserClassID(Guid* into)
    {
        *into = which;
        return HRESULT.S_OK;
    }

    public HRESULT GetControlInfo(CONTROLINFO* into)
    {
        *into = new CONTROLINFO { cb = (uint)sizeof(CONTROLINFO) };
        return HRESULT.S_OK;
    }

    // What changes nothing of a stand-in.

    public HRESULT SetHostNames(PCWSTR program, PCWSTR document) => HRESULT.S_OK;

    public HRESULT SetExtent(DVASPECT aspect, SIZE* size) => Sized(size);

    public HRESULT Update() => HRESULT.S_OK;

    public HRESULT IsUpToDate() => HRESULT.S_OK;

    public HRESULT SetColorScheme(Windows.Win32.Graphics.Gdi.LOGPALETTE* palette) => HRESULT.S_OK;

    public HRESULT ContextSensitiveHelp(BOOL enters) => HRESULT.S_OK;

    public HRESULT UIDeactivate() => HRESULT.S_OK;

    public HRESULT ReactivateAndUndo() => HRESULT.S_OK;

    public HRESULT TranslateAccelerator(MSG* message) => HRESULT.S_FALSE;

    public HRESULT OnFrameWindowActivate(BOOL active) => HRESULT.S_OK;

    public HRESULT OnDocWindowActivate(BOOL active) => HRESULT.S_OK;

    public HRESULT ResizeBorder(RECT* border, IOleInPlaceUIWindow* window, BOOL isFrame) => HRESULT.S_OK;

    public HRESULT EnableModeless(BOOL enable) => HRESULT.S_OK;

    public HRESULT OnMnemonic(MSG* message) => HRESULT.S_OK;

    public HRESULT OnAmbientPropertyChange(int what) => HRESULT.S_OK;

    public HRESULT FreezeEvents(BOOL freeze) => HRESULT.S_OK;

    public HRESULT Unadvise(uint connection) => HRESULT.S_OK;

    // What it has none of.

    public HRESULT SetMoniker(uint which, IMoniker* moniker) => HRESULT.E_NOTIMPL;

    public HRESULT GetMoniker(uint assign, uint which, IMoniker** moniker) => Nothing((void**)moniker);

    public HRESULT InitFromData(Windows.Win32.System.Com.IDataObject* data, BOOL creates, uint reserved) => HRESULT.E_NOTIMPL;

    public HRESULT GetClipboardData(uint reserved, Windows.Win32.System.Com.IDataObject** data) => Nothing((void**)data);

    public HRESULT EnumVerbs(IEnumOLEVERB** verbs) => Nothing((void**)verbs);

    public HRESULT GetUserType(uint form, PWSTR* type) => Nothing((void**)type);

    public HRESULT Advise(IAdviseSink* sink, uint* connection)
    {
        *connection = 0;
        return HRESULT.E_NOTIMPL;
    }

    public HRESULT EnumAdvise(IEnumSTATDATA** advises) => Nothing((void**)advises);

    public HRESULT EnumConnectionPoints(IEnumConnectionPoints** points) => Nothing((void**)points);

    public HRESULT FindConnectionPoint(Guid* events, IConnectionPoint** point)
    {
        const int NoConnection = unchecked((int)0x80040200);
        *point = null;
        return (HRESULT)NoConnection;
    }

    private static HRESULT Nothing(void** into)
    {
        if (into != null)
        {
            *into = null;
        }
        return HRESULT.E_NOTIMPL;
    }
}
