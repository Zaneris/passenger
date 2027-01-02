using System.Windows.Forms;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;
using Windows.Win32.System.Ole;

namespace Passenger.FormsBrowser;

/// <summary>A control as a form holds it. What the form kept of it (the .resx file's OcxState) is taken in each of the ways a form keeps it, and nothing of it used or changed; and where AxHost holds it, as it
/// does what aximp made a class for, it tells when it is in its place, as the form takes its window for the control's own only then.</summary>
internal abstract unsafe class Keeping : Refusing, IPersistStreamInit.Interface, IPersistStorage.Interface, IPersistPropertyBag.Interface
{
    private AxHost.OleInterfaces? holder;
    private bool isInPlace;
    private SIZE extent;

    /// <summary>The form's control where AxHost is it; null under Windows Forms' own web browser, which has a window beside this one's.</summary>
    protected AxHost? Host => holder?.GetAxHost();

    /// <summary>Who holds it, which is kept as the form lets go, as the control is still asked of then.</summary>
    protected void HeldBy(IOleClientSite* site) => holder = site == null ? holder : ComHelpers.GetObjectForIUnknown((IUnknown*)site) as AxHost.OleInterfaces;

    /// <summary>Its window is there.</summary>
    protected void Stands()
    {
        if (!isInPlace && holder is IOleInPlaceSite.Interface place)
        {
            isInPlace = true;
            place.OnInPlaceActivate();
        }
    }

    /// <summary>Its window goes, which the form lets go of first; whether it was the control's own.</summary>
    protected bool Leaves()
    {
        bool was = isInPlace;
        isInPlace = false;
        (was ? holder as IOleInPlaceSite.Interface : null)?.OnInPlaceDeactivate();
        return was;
    }

    /// <summary>The size a form gives it under AxHost, which asks for it again and goes by the answer.</summary>
    protected HRESULT Sized(SIZE* size)
    {
        extent = *size;
        return HRESULT.S_OK;
    }

    /// <summary>That size, or the one given here in pixels where there was none yet.</summary>
    protected HRESULT Measured(SIZE* size, int width, int height)
    {
        // In hundredths of a millimeter.
        const int ToAnInch = 2540, Units = 96;
        *size = extent.cx == 0 && extent.cy == 0 ? new SIZE(width * ToAnInch / Units, height * ToAnInch / Units) : extent;
        return HRESULT.S_OK;
    }

    public HRESULT GetClassID(Guid* which)
    {
        *which = Guid.Empty;
        return HRESULT.S_OK;
    }

    /// <summary>S_FALSE: nothing to keep again, so what the form has stays.</summary>
    public HRESULT IsDirty() => HRESULT.S_FALSE;

    public HRESULT InitNew() => HRESULT.S_OK;

    public HRESULT InitNew(IStorage* storage) => HRESULT.S_OK;

    public HRESULT Load(IStream* stream) => HRESULT.S_OK;

    public HRESULT Load(IStorage* storage) => HRESULT.S_OK;

    public HRESULT Load(IPropertyBag* bag, IErrorLog* errors) => HRESULT.S_OK;

    public HRESULT Save(IStream* stream, BOOL clears) => HRESULT.E_NOTIMPL;

    public HRESULT Save(IStorage* storage, BOOL isSame) => HRESULT.E_NOTIMPL;

    public HRESULT Save(IPropertyBag* bag, BOOL clears, BOOL all) => HRESULT.E_NOTIMPL;

    public HRESULT SaveCompleted(IStorage* storage) => HRESULT.S_OK;

    public HRESULT HandsOffStorage() => HRESULT.S_OK;

    public HRESULT GetSizeMax(ulong* size)
    {
        *size = 0;
        return HRESULT.S_OK;
    }
}
