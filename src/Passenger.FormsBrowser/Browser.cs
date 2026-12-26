using System.Runtime.InteropServices;
using System.Windows.Forms;
using Passenger.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Ole;
using Windows.Win32.System.Variant;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using static Interop;
using Rect = Passenger.Win32.Rect;

namespace Passenger.FormsBrowser;

/// <summary>The browser behind a WebBrowser: a child window of the control's, over which the system's web view shows a page. It lives on the control's thread. What the
/// web view tells comes as a message to that window, so an event of the control's is raised as any other, and only what a page asks of the program is answered while
/// the program itself waits for the page.</summary>
internal sealed unsafe class Browser : BrowserFaces, IPageHeard
{
    /// <summary>A message of a program's own (WM_APP).</summary>
    private const uint Told = 0x8001;

    private const string Blank = "about:blank";

    private static readonly Dictionary<nint, Browser> All = [];
    private static readonly Uri BlankPage = new(Blank);

    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly Queue<Action> told = [];
    private readonly Document document;
    private readonly PageScripts scripts;
    private readonly PageEvents heard;
    private readonly External external;
    private Mshtml.IDocHostUIHandler? site;
    private nint window;
    private ShownPage? page;
    private SHDocVw.DWebBrowserEvents2? events;
    private READYSTATE state = READYSTATE.READYSTATE_UNINITIALIZED;
    private (Uri Address, bool IsNew, string? Script)? wanted;
    private Uri? address;
    private bool isBusy, hasBack, hasForward, isSilent, isAgain, isGiven;
    private bool takesDrops = true;

    /// <summary>A page the program was asked about already, by where it goes: the web view asks of each once more as it starts.</summary>
    private Uri? allowed;

    public Browser()
    {
        scripts = new PageScripts(this);
        scripts.Heard = heard = new PageEvents(this, scripts);
        external = new External(thread, OfProgram);
        document = new Document(this, scripts, heard);
    }

    /// <summary>The text the program gave as its page; null for a page from elsewhere.</summary>
    public string? Given { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Whether the program changed the page since it is there, so what it was given as is no longer what it is.</summary>
    public bool IsChanged { get; private set; }

    public void Changed() => (Given, IsChanged) = (null, true);

    // The control's part: a window of its own, and where it stands.

    /// <summary>Says that it wants its site first, as Internet Explorer does: the control gives it to no other.</summary>
    public override HRESULT GetMiscStatus(DVASPECT aspect, OLEMISC* status)
    {
        *status = OLEMISC.OLEMISC_SETCLIENTSITEFIRST;
        return HRESULT.S_OK;
    }

    public override HRESULT SetClientSite(IOleClientSite* site)
    {
        this.site = site == null ? null : ComHelpers.GetObjectForIUnknown((IUnknown*)site) as Mshtml.IDocHostUIHandler;
        return HRESULT.S_OK;
    }

    /// <summary>What each page begins with: the program's object, and what the control was told of scroll bars and of the menu a right press brings.</summary>
    private string? Beginning()
    {
        WebBrowser? control = (site as WebBrowserSiteBase)?.Host as WebBrowser;
        HasOwnMenu = control is { IsWebBrowserContextMenuEnabled: false };
        List<string> all = [];
        hasObject = false;
        if (external.Script() is { } calls)
        {
            hasObject = true;
            all.Add(calls);
        }
        if (control is { ScrollBarsEnabled: false })
        {
            all.Add("(function(){function hide(){var e=document.documentElement;if(e)e.style.setProperty('overflow','hidden','important');}hide();document.addEventListener('DOMContentLoaded',hide);})();");
        }
        if (HasOwnMenu)
        {
            all.Add(heard.MenuScript);
        }
        return all.Count == 0 ? null : string.Join('\n', all);
    }

    /// <summary>Whether a right press brings the program's menu, or none, in place of the page's.</summary>
    public bool HasOwnMenu { get; private set; }

    /// <summary>Shows the program's menu where the page was pressed.</summary>
    public void ShowMenu(int x, int y)
    {
        System.Drawing.Point at = new(x, y);
        Passenger.Win32.WindowCalls.ClientToScreen(window, (Win32.Point*)&at);
        site?.ShowContextMenu(0, &at, null!, null!);
    }

    /// <summary>What the program gave a page's scripts to call it by; null for nothing.</summary>
    private object? OfProgram() => site is { } asked && asked.GetExternal(out object? given).Succeeded ? given : null;

    public override HRESULT SetHostNames(PCWSTR program, PCWSTR document) => HRESULT.S_OK;

    /// <summary>Makes the window where it is to be, as every verb the control uses does.</summary>
    public override HRESULT DoVerb(int verb, MSG* message, IOleClientSite* site, int index, HWND parent, RECT* place)
    {
        const int Hide = -3;
        if (verb == Hide)
        {
            return HRESULT.S_OK;
        }
        if (window == 0)
        {
            window = Made((nint)parent.Value, *place);
            if (window == 0)
            {
                return HRESULT.E_FAIL;
            }
            All[window] = this;
            page = WindowSystem.It?.Page(this);
            if (page is not null)
            {
                PagePlaces.Add(Desk.Of(window)!, page);
            }
        }
        WindowCalls.ShowWindow(window, command: 5);
        return HRESULT.S_OK;
    }

    private static nint Made(nint parent, RECT place)
    {
        const string Name = "Shell Embedding";
        const uint Look = Style.Child | Style.ClipSiblings;
        fixed (char* name = Name)
        {
            ClassDescribed described = new() { Procedure = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Heard, ClassName = name };
            WindowCalls.RegisterClassW(&described);
            return WindowCalls.CreateWindowExW(0, name, null, Look, 0, 0, place.right - place.left, place.bottom - place.top, parent, 0, 0, 0);
        }
    }

    [UnmanagedCallersOnly]
    private static nint Heard(nint window, uint message, nint w, nint l)
    {
        if (All.TryGetValue(window, out Browser? browser))
        {
            if (message == Told)
            {
                browser.Tell();
                return 0;
            }
            if (message == Wm.Timer)
            {
                browser.Look();
                return 0;
            }
            if (message == Wm.Paint)
            {
                browser.Paint();
                return 0;
            }
            if (message == Wm.Destroy)
            {
                All.Remove(window);
                browser.End();
            }
        }
        return MessageCalls.DefWindowProcW(window, message, w, l);
    }

    private void End()
    {
        external.Dispose();
        window = 0;
        if (page is { } shown)
        {
            page = null;
            PagePlaces.Remove(shown);
            shown.End();
        }
    }

    public override HRESULT GetWindow(HWND* into)
    {
        *into = (HWND)window;
        return window == 0 ? HRESULT.E_FAIL : HRESULT.S_OK;
    }

    /// <summary>The place is the control's in its form; the page's window is all of the control's own.</summary>
    public override HRESULT SetObjectRects(RECT* place, RECT* within)
    {
        const uint KeepsOrder = 0x14;
        WindowCalls.SetWindowPos(window, 0, 0, 0, place->right - place->left, place->bottom - place->top, KeepsOrder);
        return HRESULT.S_OK;
    }

    public override HRESULT SetExtent(DVASPECT aspect, SIZE* size) => HRESULT.S_OK;

    public override HRESULT GetExtent(DVASPECT aspect, SIZE* size)
    {
        // In hundredths of a millimeter.
        const int ToAnInch = 2540, Units = 96;
        Rect whole = Desk.Of(window)?.Bounds ?? default;
        (size->cx, size->cy) = (whole.Width * ToAnInch / Units, whole.Height * ToAnInch / Units);
        return HRESULT.S_OK;
    }

    public override HRESULT InPlaceDeactivate() => HRESULT.S_OK;

    public override HRESULT UIDeactivate() => HRESULT.S_OK;

    public override HRESULT Close(uint how)
    {
        if (window != 0)
        {
            WindowCalls.DestroyWindow(window);
        }
        return HRESULT.S_OK;
    }

    public override HRESULT OnAmbientPropertyChange(int which) => HRESULT.S_OK;

    public override HRESULT FreezeEvents(BOOL freeze) => HRESULT.S_OK;

    public override HRESULT TranslateAccelerator(MSG* message) => HRESULT.S_FALSE;

    public override HRESULT OnFrameWindowActivate(BOOL active) => HRESULT.S_OK;

    public override HRESULT OnDocWindowActivate(BOOL active) => HRESULT.S_OK;

    public override HRESULT EnableModeless(BOOL enable) => HRESULT.S_OK;

    /// <summary>Who hears of the browser's events; what it says of the control's own properties nobody needs.</summary>
    public override HRESULT FindConnectionPoint(Guid* which, IConnectionPoint** point) => Listening.Give(*which != typeof(SHDocVw.DWebBrowserEvents2).GUID ? null
        : new Listening(*which, sink => (events = sink as SHDocVw.DWebBrowserEvents2) is null ? 0 : 1, _ => events = null), point);

    // The browser's part: where it goes, and what it is at.

    public override HRESULT Navigate(BSTR url, VARIANT* flags, VARIANT* frame, VARIANT* post, VARIANT* headers) => Navigate(url.ToString(), flags, post, headers);

    public override HRESULT Navigate2(VARIANT* url, VARIANT* flags, VARIANT* frame, VARIANT* post, VARIANT* headers) => Navigate(url->ToObject() as string, flags, post, headers);

    private HRESULT Navigate(string? address, VARIANT* flags, VARIANT* post, VARIANT* headers)
    {
        const int NewWindow = 1;
        if (IsGiven(post) || IsGiven(headers))
        {
            Failures.Tell("what a program sends a web page with its address, a form's fields or headers of its own, is left out: the system's web view goes to an address alone");
        }
        string written = address?.Trim() ?? string.Empty;
        if (Addresses.ScriptOf(written) is { } script)
        {
            Go(BlankPage, isNew: false, script);
            return HRESULT.S_OK;
        }
        if (Addresses.Of(written) is { } to)
        {
            Go(to, flags != null && ((int)*flags & NewWindow) != 0);
            return HRESULT.S_OK;
        }
        Failures.Tell("a web page's address that is none is not looked for on the web, as Internet Explorer does");
        return HRESULT.E_INVALIDARG;
    }

    private static bool IsGiven(VARIANT* value) => value != null && value->vt is not (VARENUM.VT_EMPTY or VARENUM.VT_NULL or VARENUM.VT_ERROR);

    /// <summary>Goes there once the program next looks for a message, the newest place wins.</summary>
    private void Go(Uri to, bool isNew, string? script = null)
    {
        if (state == READYSTATE.READYSTATE_COMPLETE)
        {
            state = READYSTATE.READYSTATE_LOADING;
        }
        bool isFirst = wanted is null;
        wanted = (to, isNew, script);
        if (isFirst)
        {
            Later(Leave);
        }
    }

    private void Leave()
    {
        if (wanted is not (var to, var isNew, var script))
        {
            return;
        }
        wanted = null;
        if (script is not null ? !RunsIn(script) : isNew ? !AsksNew() : !Asks(to))
        {
            // The page that is there stays, as whole as it was.
            state = address is null ? READYSTATE.READYSTATE_UNINITIALIZED : READYSTATE.READYSTATE_COMPLETE;
            return;
        }
        if (script is not null)
        {
            return;
        }
        Given = null;
        isBusy = true;
        allowed = to;
        page?.Begin(Beginning());
        if (page is null)
        {
            // Nobody shows it: it is there at once, with nothing in it.
            Landed(new PageLanded(to, string.Empty, HasBack: false, HasForward: false));
        }
        else if (to == BlankPage)
        {
            page.Show(string.Empty);
        }
        else
        {
            page.Go(to);
        }
    }

    /// <summary>Runs a script a program gave as an address, by which many call a page's functions; whether what it gave, a text, takes the page's place.</summary>
    private bool RunsIn(string address)
    {
        if (!Asks(address))
        {
            return false;
        }
        if (Addresses.Runs(address) is not { } script)
        {
            Failures.Tell("a web page runs no VBScript, as an address or in it");
            return false;
        }
        Changed();
        const string Refused = "1";
        // A page may forbid that a text is run as a script; as a function's body it runs all the same, but gives nothing.
        string? gave = Ask($"(function(s){{try{{var g=(0,eval)(s);return typeof g==='string'?g:null;}}catch(e){{return e instanceof EvalError?{Refused}:null;}}}})({PageScripts.Written(script)})");
        if (gave == Refused)
        {
            scripts.Run(script);
        }
        else if (PageText.Of(gave) is { } text)
        {
            Load(text);
            return true;
        }
        return false;
    }

    /// <summary>Shows a text of the program's own where the empty page is (IPersistStreamInit's Load on it).</summary>
    public void Load(string text)
    {
        (Given, isGiven, isBusy, allowed) = (text, true, true, BlankPage);
        page?.Begin(Beginning());
        if (page is null)
        {
            // Not before the control is done with the page it gives the text to.
            Later(() => Landed(new PageLanded(BlankPage, string.Empty, HasBack: false, HasForward: false)));
        }
        else
        {
            page.Show(text);
        }
    }

    /// <summary>Whether the page that is there has the program's object, or began when there was none.</summary>
    private bool hasObject;

    /// <summary>Puts the program's object in the page that is there, where the program gave it only since: Internet Explorer asks for it at each call.</summary>
    private void GiveLate()
    {
        if (!hasObject && page is { } there && external.Script() is { } script)
        {
            hasObject = true;
            Desk.Mine.WaitFor(there.AskAsync($"(function(){{{script}}})()"));
        }
    }

    /// <summary>What a script of ours gives, as JSON; the program's thread waits for it.</summary>
    public string? Ask(string script)
    {
        if (external.IsCalled)
        {
            // The page waits for the program itself: it runs this and waits on.
            return external.Ask(script);
        }
        GiveLate();
        if (page?.AskAsync(script) is not { } answer)
        {
            return null;
        }
        Desk.Mine.WaitFor(answer);
        return answer.IsCompletedSuccessfully ? answer.Result : null;
    }

    private const int Looks = 1;
    private bool isLooking;

    /// <summary>Whether anybody listens to the page: then it is asked every so often what happened.</summary>
    public void Listens(bool does)
    {
        const uint Every = 50;
        if (does)
        {
            MessageCalls.SetTimer(window, Looks, Every, 0);
        }
        else if (window != 0)
        {
            MessageCalls.KillTimer(window, Looks);
        }
    }

    /// <summary>Asks the page what happened, and goes on: the answer comes as a message.</summary>
    private void Look()
    {
        if (isLooking || page is not { } shown)
        {
            return;
        }
        isLooking = true;
        Task<string?> asked = shown.AskAsync(heard.Asked);
        asked.GetAwaiter().OnCompleted(() => Later(() =>
        {
            isLooking = false;
            if (asked.IsCompletedSuccessfully && asked.Result is { } told)
            {
                heard.Tell(told);
            }
        }));
    }

    /// <summary>An address as the program is told of it: a file's by its path, but for one with a place in it.</summary>
    private static string Shown(Uri address) => address.IsFile && address.Fragment.Length == 0 ? Answers.PathShown(address.LocalPath) : Whole(address);

    /// <summary>An address whole, a file's by where the program has it.</summary>
    private static string Whole(Uri address) => address.IsFile ? new Uri(Answers.PathShown(address.LocalPath)).AbsoluteUri + address.Fragment : address.AbsoluteUri;

    /// <summary>Where the page is, as an address; nothing before there was any.</summary>
    public string Place => address is null ? string.Empty : Whole(address);

    private bool Asks(Uri to) => Asks(Shown(to));

    private bool Asks(string address)
    {
        object self = this, none = 0, post = string.Empty;
        object? url = address, frame = string.Empty, headers = string.Empty;
        bool cancel = false;
        events?.BeforeNavigate2(self, ref url, ref none, ref frame, ref post, ref headers, ref cancel);
        return !cancel;
    }

    private bool AsksNew()
    {
        object into = this;
        bool cancel = false;
        events?.NewWindow2(ref into, ref cancel);
        if (!cancel)
        {
            Failures.Tell("a page that asks for a window of its own gets none: the program is asked, and nothing opened");
        }
        return false;
    }

    public override HRESULT GoBack() => Step(hasBack, page is { } shown ? shown.Back : null);

    public override HRESULT GoForward() => Step(hasForward, page is { } shown ? shown.Forward : null);

    private static HRESULT Step(bool isThere, Action? goes)
    {
        if (!isThere || goes is null)
        {
            return HRESULT.E_FAIL;
        }
        goes();
        return HRESULT.S_OK;
    }

    public override HRESULT Refresh()
    {
        if (address is null || address == BlankPage)
        {
            // The control gives such a page its text anew by itself.
            events?.DownloadBegin();
            events?.TitleChange(string.Empty);
            return HRESULT.S_OK;
        }
        // Not asked about, as it goes nowhere.
        (isAgain, allowed) = (page is not null, address);
        page?.Begin(Beginning());
        page?.Again();
        return HRESULT.S_OK;
    }

    public override HRESULT Refresh2(VARIANT* level) => Refresh();

    public override HRESULT Stop()
    {
        (wanted, isBusy) = (null, false);
        page?.Stop();
        return HRESULT.S_OK;
    }

    public override HRESULT get_ReadyState(READYSTATE* into)
    {
        *into = state;
        return HRESULT.S_OK;
    }

    public override HRESULT get_Busy(VARIANT_BOOL* into)
    {
        *into = isBusy;
        return HRESULT.S_OK;
    }

    public override HRESULT get_LocationURL(BSTR* into)
    {
        *into = new BSTR(Place);
        return HRESULT.S_OK;
    }

    public override HRESULT get_LocationName(BSTR* into)
    {
        *into = new BSTR(Title.Length > 0 ? Title : Place);
        return HRESULT.S_OK;
    }

    public override HRESULT get_Document(IDispatch** into)
    {
        *into = address is null ? null : (IDispatch*)ComHelpers.GetComPointer<global::Windows.Win32.Web.MsHtml.IHTMLDocument2>(document);
        return HRESULT.S_OK;
    }

    public override HRESULT get_Silent(VARIANT_BOOL* into)
    {
        *into = isSilent;
        return HRESULT.S_OK;
    }

    /// <summary>Whether a page's failing scripts are told to the person, which the system's web view never does.</summary>
    public override HRESULT put_Silent(VARIANT_BOOL silent)
    {
        isSilent = silent;
        return HRESULT.S_OK;
    }

    public override HRESULT get_Offline(VARIANT_BOOL* into)
    {
        *into = false;
        return HRESULT.S_OK;
    }

    public override HRESULT get_RegisterAsDropTarget(VARIANT_BOOL* into)
    {
        *into = takesDrops;
        return HRESULT.S_OK;
    }

    public override HRESULT put_RegisterAsDropTarget(VARIANT_BOOL takes)
    {
        takesDrops = takes;
        return HRESULT.S_OK;
    }

    // What the web view tells, on its own thread.

    public bool MayGo(Uri to, bool isNew)
    {
        if (!isNew && Interlocked.Exchange(ref allowed, null) is { } own && own == to)
        {
            return true;
        }
        const int Asked = 0, Answered = 1, Late = 2;
        TimeSpan most = TimeSpan.FromSeconds(2);
        int stands = Asked;
        bool may = false;
        using ManualResetEventSlim done = new();
        Desk.Queue(thread).Tell(() =>
        {
            bool goes = window != 0 && (isNew ? AsksNew() : Asks(to));
            may = goes;
            if (Interlocked.CompareExchange(ref stands, Answered, Asked) == Asked)
            {
                done.Set();
            }
            else if (goes)
            {
                // The web view was kept from it meanwhile: it goes there now, by its address.
                allowed = to;
                page?.Go(to);
            }
        });
        return done.Wait(most) || Interlocked.CompareExchange(ref stands, Late, Asked) != Asked ? may : false;
    }

    Task<string>? IPageHeard.Asked(string text) => external.Asked(text);

    Task<bool> IPageHeard.Says(string text, bool asks)
    {
        const int Agrees = 1;
        const uint Warning = 0x30, Question = 0x20, OrCancel = 1;
        TaskCompletionSource<bool> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Desk.Queue(thread).Tell(() => answer.TrySetResult(Desk.Of(window) is { Destroyed: false } shown
            && Win32.MessageBox.Ask(shown.Top.Handle, text, BoxWords.Of(BoxWords.SaidByPage), asks ? Question | OrCancel : Warning) == Agrees));
        return answer.Task;
    }

    void IPageHeard.Landed(PageLanded landed) => Later(() => Landed(landed));

    /// <summary>Tells the program of a page that is there, each thing in Internet Explorer's order: a page of its own text is told of after the empty one it is shown on.</summary>
    private void Landed(PageLanded landed)
    {
        // A page gone to since by a link is no longer the text the program gave.
        Given = isGiven || isAgain ? Given : null;
        isGiven = false;
        bool isText = Given is not null;
        scripts.Landed();
        heard.Landed();
        events?.DownloadBegin();
        if (isAgain)
        {
            (isAgain, Title) = (false, landed.Title);
            events?.TitleChange(Title);
            return;
        }
        object self = this;
        object? url = Shown(landed.Address);
        (address, state) = (landed.Address, isText ? READYSTATE.READYSTATE_COMPLETE : READYSTATE.READYSTATE_LOADING);
        if (landed.HasBack != hasBack)
        {
            hasBack = landed.HasBack;
            events?.CommandStateChange(CommandStateChangeConstants.CSC_NAVIGATEBACK, hasBack);
        }
        if (landed.HasForward != hasForward)
        {
            hasForward = landed.HasForward;
            events?.CommandStateChange(CommandStateChangeConstants.CSC_NAVIGATEFORWARD, hasForward);
        }
        (Title, IsChanged) = (landed.Title, false);
        if (!isText)
        {
            events?.DownloadBegin();
            events?.TitleChange(Title);
        }
        events?.NavigateComplete2(self, ref url);
        events?.TitleChange(Title);
        (state, isBusy) = (READYSTATE.READYSTATE_COMPLETE, false);
        events?.DocumentComplete(self, ref url);
    }

    /// <summary>There is no web view: each page is there at once with nothing in it, so the program goes on, and the window says why in its place.</summary>
    void IPageHeard.Lacks(string what) => Later(() =>
    {
        Failures.Tell($"a web page can't be shown, as {what} is missing on this system");
        lacking = BoxWords.With(BoxWords.NoWebView, what);
        if (page is { } none)
        {
            page = null;
            PagePlaces.Remove(none);
            none.End();
        }
        PaintCalls.InvalidateRect(window, null, 1);
        if (isBusy)
        {
            Landed(new PageLanded(address ?? BlankPage, string.Empty, HasBack: false, HasForward: false));
        }
    });

    /// <summary>What stands in the page's place where none can be shown.</summary>
    private string? lacking;

    private void Paint()
    {
        const uint Centered = 0x1, Lines = 0x10, Measured = 0x400;
        const int Beside = 12, High = -12, Plain = 400;
        Painting paint;
        nint context = PaintCalls.BeginPaint(window, &paint);
        Rect whole = Desk.Of(window)?.Client ?? default;
        whole = new Rect(0, 0, whole.Width, whole.Height);
        SystemCalls.FillRect(context, &whole, SystemCalls.GetSysColorBrush(SystemColor.Window));
        if (lacking is { } words)
        {
            Rect area = new(Beside, 0, Math.Max(Beside, whole.Right - Beside), 0);
            nint font = Handles.Add(new GdiFont(FontDescribed.Of("Segoe UI", High, Plain, italic: false))), before = Contexts.SelectObject(context, font);
            fixed (char* text = words)
            {
                TextCalls.DrawTextW(context, text, words.Length, &area, Lines | Measured);
                int top = Math.Max(0, (whole.Height - area.Height) / 2);
                area = new Rect(Beside, top, whole.Right - Beside, whole.Bottom);
                TextCalls.DrawTextW(context, text, words.Length, &area, Centered | Lines);
            }
            Contexts.SelectObject(context, before);
            Contexts.DeleteObject(font);
        }
        PaintCalls.EndPaint(window, &paint);
    }

    /// <summary>Leaves something for the thread of the control, to be done as it next takes a message.</summary>
    private void Later(Action does)
    {
        lock (told)
        {
            told.Enqueue(does);
        }
        MessageCalls.PostMessageW(window, Told, 0, 0);
    }

    private void Tell()
    {
        Action? next;
        lock (told)
        {
            told.TryDequeue(out next);
        }
        next?.Invoke();
    }
}

/// <summary>Where a listener is joined to what it hears of: an object of .NET's again once taken out of what COM holds it in.</summary>
/// <param name="joins">Takes the listener; the number it is let go of by, 0 for one that isn't taken.</param>
internal sealed unsafe class Listening(Guid kind, Func<object, int> joins, Action<int> leaves) : Refusing, IConnectionPoint.Interface, IManagedWrapper<IConnectionPoint>
{
    /// <summary>The point as COM has it; null for none, which the caller is told of.</summary>
    public static HRESULT Give(Listening? point, IConnectionPoint** into)
    {
        const int NoConnection = unchecked((int)0x80040200);
        *into = point is null ? null : ComHelpers.GetComPointer<IConnectionPoint>(point);
        return point is null ? (HRESULT)NoConnection : HRESULT.S_OK;
    }

    public HRESULT GetConnectionInterface(Guid* which)
    {
        *which = kind;
        return HRESULT.S_OK;
    }

    public HRESULT GetConnectionPointContainer(IConnectionPointContainer** container)
    {
        *container = null;
        return Refused("IConnectionPoint.GetConnectionPointContainer");
    }

    public HRESULT Advise(IUnknown* sink, uint* cookie)
    {
        int number = joins(ComHelpers.GetObjectForIUnknown(sink));
        *cookie = (uint)number;
        return number == 0 ? HRESULT.E_NOINTERFACE : HRESULT.S_OK;
    }

    public HRESULT Unadvise(uint cookie)
    {
        leaves((int)cookie);
        return HRESULT.S_OK;
    }

    public HRESULT EnumConnections(IEnumConnections** connections)
    {
        *connections = null;
        return Refused("IConnectionPoint.EnumConnections");
    }
}
