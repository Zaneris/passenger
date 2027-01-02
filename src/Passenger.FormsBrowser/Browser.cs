using System.Runtime.InteropServices;
using System.Text.Json;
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
    private const string Blank = "about:blank";

    private static readonly Uri BlankPage = new(Blank);

    private readonly int thread = Hearing.Now;
    private readonly Document document;
    private readonly PageScripts scripts;
    private readonly PageEvents heard;
    private readonly External external;
    private Mshtml.IDocHostUIHandler? site;
    private PageHolder? shows;
    private SHDocVw.DWebBrowserEvents2? events;
    private READYSTATE state = READYSTATE.READYSTATE_UNINITIALIZED;
    private (Uri Address, bool IsNew, string? Script)? wanted;
    private Uri? address;
    private bool isBusy, hasBack, hasForward, isSilent, isAgain, isGiven;
    private bool takesDrops = true;

    private readonly PageGate gate;

    private nint Window => shows?.Handle ?? 0;

    private ShownPage? Page => shows?.Page;

    public Browser()
    {
        scripts = new PageScripts(this);
        scripts.Heard = heard = new PageEvents(this, scripts);
        external = new External(thread, OfProgram, MayShowMenu);
        document = new Document(this, scripts, heard);
        gate = new PageGate(thread);
    }

    /// <summary>The text the program gave as its page; null for a page from elsewhere.</summary>
    public string? Given { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Whether the program changed the page since it is there, so what it was given as is no longer what it is.</summary>
    public bool IsChanged { get; private set; }

    public void Changed() => (IsChanged, Changes) = (true, Changes + 1);

    /// <summary>The page is begun anew, so neither the text it was given as nor the file it came from is what it is any more.</summary>
    public void Anew()
    {
        (Given, isWritten) = (null, true);
        Changed();
    }

    private bool isWritten;

    /// <summary>How often the program changed the page.</summary>
    public int Changes { get; private set; }

    // The control's part: a window of its own, and where it stands.

    /// <summary>Says that it wants its site first, as Internet Explorer does: the control gives it to no other.</summary>
    public override HRESULT GetMiscStatus(DVASPECT aspect, OLEMISC* status)
    {
        *status = OLEMISC.OLEMISC_SETCLIENTSITEFIRST;
        return HRESULT.S_OK;
    }

    public override HRESULT SetClientSite(IOleClientSite* site)
    {
        HeldBy(site);
        this.site = site == null ? null : ComHelpers.GetObjectForIUnknown((IUnknown*)site) as Mshtml.IDocHostUIHandler;
        return HRESULT.S_OK;
    }

    /// <summary>What each page begins with: the program's object, what the control was told of scroll bars, and the question whether its menu may come up.</summary>
    private string Beginning()
    {
        WebBrowser? control = (site as WebBrowserSiteBase)?.Host as WebBrowser;
        List<string> all = [external.MenuScript(scripts.Number)];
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
        return string.Join('\n', all);
    }

    /// <summary>Whether a page's menu may come up where it was pressed: who hears of that may call it off, and the control has its own, or none, in its place where it allows none of the page's.</summary>
    private bool MayShowMenu(JsonElement pressed)
    {
        if (Happened.Of(pressed, scripts) is not { } happened || !heard.MayShowMenu(happened))
        {
            return false;
        }
        System.Drawing.Point at = new(happened.GetX(), happened.GetY());
        Passenger.Win32.WindowCalls.ClientToScreen(Window, (Win32.Point*)&at);
        return site is null || site.ShowContextMenu(0, &at, null!, null!) != HRESULT.S_OK;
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
        if (Window == 0)
        {
            shows = PageHolder.Make((nint)parent.Value, At(place), thread);
            if (shows is null)
            {
                return HRESULT.E_FAIL;
            }
            (shows.Ticks, shows.Ends) = (Look, external.Dispose);
            shows.Open(this);
        }
        Stands();
        WindowCalls.ShowWindow(Window, command: 5);
        return HRESULT.S_OK;
    }

    public override HRESULT GetWindow(HWND* into)
    {
        *into = (HWND)Window;
        return Window == 0 ? HRESULT.E_FAIL : HRESULT.S_OK;
    }

    /// <summary>The place is the control's in its form; the page's window is all of the control's own, and under AxHost it is the control's.</summary>
    private Rect At(RECT* place) => new Rect(place->left, place->top, place->right, place->bottom) is var whole && Host is null ? whole.Offset(-whole.Left, -whole.Top) : whole;

    public override HRESULT SetObjectRects(RECT* place, RECT* within)
    {
        const uint KeepsOrder = 0x14;
        Rect at = At(place);
        WindowCalls.SetWindowPos(Window, 0, at.Left, at.Top, at.Width, at.Height, KeepsOrder);
        return HRESULT.S_OK;
    }

    public override HRESULT SetExtent(DVASPECT aspect, SIZE* size) => Host is null ? HRESULT.S_OK : Sized(size);

    /// <summary>Under AxHost it is 300 by 150 until it is given a size, as Windows' own is, by which a form that has less room for it makes that much.</summary>
    public override HRESULT GetExtent(DVASPECT aspect, SIZE* size)
    {
        const int Across = 300, Down = 150;
        if (Host is not null)
        {
            return Measured(size, Across, Down);
        }
        Rect whole = Desk.Of(Window)?.Bounds ?? default;
        return Measured(size, whole.Width, whole.Height);
    }

    /// <summary>Under AxHost the window goes with the place, and another is made for the next.</summary>
    public override HRESULT InPlaceDeactivate() => Leaves() ? Close(0) : HRESULT.S_OK;

    public override HRESULT UIDeactivate() => HRESULT.S_OK;

    public override HRESULT Close(uint how)
    {
        Leaves();
        shows?.Close();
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

    /// <summary>Whether the program ever had it go anywhere, from when on it has a document, if one with nothing in it yet.</summary>
    private bool hasGone;

    /// <summary>Goes there once the program next looks for a message, the newest place wins; the first time at once, as Internet Explorer does.</summary>
    private void Go(Uri to, bool isNew, string? script = null)
    {
        if (state == READYSTATE.READYSTATE_COMPLETE)
        {
            state = READYSTATE.READYSTATE_LOADING;
        }
        bool isFirst = wanted is null, isAtOnce = !hasGone && shows is not null && !isNew && script is null;
        (wanted, hasGone) = ((to, isNew, script), true);
        if (isAtOnce)
        {
            Leave();
        }
        else if (isFirst)
        {
            shows?.Later(Leave);
        }
    }

    private void Leave()
    {
        if (wanted is not (var to, var isNew, var script))
        {
            return;
        }
        wanted = null;
        if (script is not null ? !RunsIn(script) : isNew ? !AsksNew() : !Leaves(to))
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
        gate.Allowed = to;
        Page?.Begin(Beginning());
        if (Page is null)
        {
            // Nobody shows it: it is there by the program's next message, with nothing in it.
            shows?.Later(() => Landed(new PageLanded(to, string.Empty, HasBack: false, HasForward: false)));
        }
        else if (to == BlankPage)
        {
            Page.Show(string.Empty);
        }
        else
        {
            Page.Go(to);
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
        (Given, isGiven, isBusy, gate.Allowed) = (text, true, true, BlankPage);
        Page?.Begin(Beginning());
        if (Page is null)
        {
            // Not before the control is done with the page it gives the text to.
            shows?.Later(() => Landed(new PageLanded(BlankPage, string.Empty, HasBack: false, HasForward: false)));
        }
        else
        {
            Page.Show(text);
        }
    }

    /// <summary>Whether the page that is there has the program's object, or began when there was none.</summary>
    private bool hasObject;

    /// <summary>Puts the program's object in the page that is there, where the program gave it only since: Internet Explorer asks for it at each call.</summary>
    private void GiveLate()
    {
        if (!hasObject && Page is { } there && external.Script() is { } script)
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
        if (Page?.AskAsync(script) is not { } answer)
        {
            return null;
        }
        Desk.Mine.WaitFor(answer);
        return answer.IsCompletedSuccessfully ? answer.Result : null;
    }

    /// <summary>Has the page do something and tells what happened in it before this comes back, as Internet Explorer calls who listens from within: the next line of the program may read what its handler did. No
    /// message of the program's is taken meanwhile. A page that is busy for longer is waited for no more, and what happened is told once it answers.</summary>
    public void Raise(string script, Action<string> tells)
    {
        TimeSpan most = TimeSpan.FromSeconds(2);
        if (external.IsCalled)
        {
            if (external.Ask(script) is { } at)
            {
                tells(at);
            }
            return;
        }
        GiveLate();
        if (Page?.AskAsync(script) is not { } answer)
        {
            return;
        }
        Desk.Mine.WaitFor(Task.WhenAny(answer, Task.Delay(most)));
        if (answer.IsCompleted)
        {
            Told();
        }
        else
        {
            answer.GetAwaiter().OnCompleted(() => shows?.Later(Told));
        }

        void Told()
        {
            if (answer.IsCompletedSuccessfully && answer.Result is { } told)
            {
                tells(told);
            }
        }
    }

    private const int Looks = 1;
    private bool isLooking;

    /// <summary>Whether anybody listens to the page: then it is asked every so often what happened.</summary>
    public void Listens(bool does)
    {
        const uint Every = 50;
        if (does)
        {
            MessageCalls.SetTimer(Window, Looks, Every, 0);
        }
        else if (Window != 0)
        {
            MessageCalls.KillTimer(Window, Looks);
        }
    }

    /// <summary>Asks the page what happened, and goes on: the answer comes as a message.</summary>
    private void Look()
    {
        if (isLooking || Page is not { } shown)
        {
            return;
        }
        isLooking = true;
        Task<string?> asked = shown.AskAsync(heard.Asked);
        asked.GetAwaiter().OnCompleted(() => shows?.Later(() =>
        {
            isLooking = false;
            if (asked.IsCompletedSuccessfully && asked.Result is { } told)
            {
                heard.Tell(told);
            }
        }));
    }

    /// <summary>Where the page is, as an address; nothing before there was any.</summary>
    public string Place => address is null ? string.Empty : Addresses.Whole(address);

    /// <summary>What is in the file the page is; null for a page that is none, or one that can't be read any more.</summary>
    public byte[]? Written
    {
        get
        {
            if (isWritten || (address ?? onItsWay) is not { IsFile: true } at || !File.Exists(at.LocalPath))
            {
                return null;
            }
            try
            {
                return File.ReadAllBytes(at.LocalPath);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    private bool Asks(Uri to) => Asks(Addresses.Shown(to));

    private bool Asks(string address)
    {
        object self = this, none = 0, post = string.Empty;
        object? url = address, frame = string.Empty, headers = string.Empty;
        bool cancel = false;
        events?.BeforeNavigate2(self, ref url, ref none, ref frame, ref post, ref headers, ref cancel);
        return !cancel;
    }

    /// <summary>Whether the program agrees to a place, which it is told then that the browser is on its way to.</summary>
    private bool Leaves(Uri to)
    {
        if (!Asks(to))
        {
            return false;
        }
        onItsWay = to;
        state = READYSTATE.READYSTATE_LOADING;
        events?.DownloadBegin();
        if (to != BlankPage)
        {
            events?.ProgressChange(0, Whole);
        }
        if (address is null)
        {
            Starts(to);
        }
        else
        {
            Waits(to);
        }
        return true;
    }

    /// <summary>Where the program was told that the browser is on its way to; null once a page is there.</summary>
    private Uri? onItsWay;

    /// <summary>How much the whole of a page is, of which the program is told how much is there; the empty one has none.</summary>
    private const int Whole = 10000;

    private static int WholeOf(Uri at) => at == BlankPage ? 0 : Whole;

    /// <summary>What is told of the first page before it is waited for.</summary>
    private void Starts(Uri to)
    {
        events?.StatusTextChange(string.Empty);
        Locks(to);
        events?.StatusTextChange(string.Empty);
    }

    private void Waits(Uri to) => events?.StatusTextChange(BoxWords.With(BoxWords.PageAwaited, Addresses.Whole(to)));

    private void Done() => events?.StatusTextChange(BoxWords.Of(BoxWords.PageThere));

    /// <summary>Says how safely the page came, as Windows Forms numbers it: the system's web view takes no weaker key than one of 128 bits.</summary>
    private void Locks(Uri at)
    {
        const int Open = 0, Strong = 6;
        events?.SetSecureLockIcon(at.Scheme == Uri.UriSchemeHttps ? Strong : Open);
    }

    /// <summary>Says that all of a page is there, with its title.</summary>
    private void Ends(Uri at)
    {
        const int Over = -1;
        int whole = WholeOf(at);
        Done();
        if (whole > 0)
        {
            events?.ProgressChange(whole, whole);
        }
        events?.ProgressChange(Over, whole);
        events?.TitleChange(Title);
        events?.ProgressChange(whole, whole);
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

    /// <summary>To the page the person begins with, and to the one they search by: no system but Windows has either, so both are the empty one.</summary>
    public override HRESULT GoHome() => Begins();

    public override HRESULT GoSearch() => Begins();

    private HRESULT Begins()
    {
        Failures.Tell("the person's own page to begin with, and the one to search by, are Internet Explorer's: a web page goes to the empty one in their place");
        Go(BlankPage, isNew: false);
        return HRESULT.S_OK;
    }

    public override HRESULT GoBack() => Step(hasBack, Page is { } shown ? shown.Back : null);

    public override HRESULT GoForward() => Step(hasForward, Page is { } shown ? shown.Forward : null);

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
            shows?.Later(() =>
            {
                Freshens(BlankPage);
                events?.DownloadBegin();
                Ends(BlankPage);
            });
            return HRESULT.S_OK;
        }
        Uri there = address;
        shows?.Later(() => Freshens(there));
        // Not asked about, as it goes nowhere.
        (isAgain, gate.Allowed) = (Page is not null, address);
        Page?.Begin(Beginning());
        Page?.Again();
        return HRESULT.S_OK;
    }

    /// <summary>Says that the page that is there is fetched anew.</summary>
    private void Freshens(Uri at)
    {
        events?.StatusTextChange(string.Empty);
        Locks(at);
        if (at != BlankPage)
        {
            events?.ProgressChange(0, Whole);
        }
        Waits(at);
    }

    public override HRESULT Refresh2(VARIANT* level) => Refresh();

    public override HRESULT Stop()
    {
        (wanted, isBusy) = (null, false);
        Page?.Stop();
        return HRESULT.S_OK;
    }

    public override HRESULT get_ReadyState(READYSTATE* into)
    {
        *into = state;
        return HRESULT.S_OK;
    }

    public override HRESULT get_Busy(VARIANT_BOOL* into)
    {
        // Until the first page is there it says that it is idle, as Internet Explorer does.
        *into = isBusy && address is not null;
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
        *into = address is null && !hasGone ? null : (IDispatch*)ComHelpers.GetComPointer<global::Windows.Win32.Web.MsHtml.IHTMLDocument2>(document);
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

    public bool MayGo(Uri to, bool isNew, bool isFrame) => gate.MayGo(to, isNew, () => Window != 0 && (isNew ? AsksNew() : Leaves(to)), () => Page?.Go(to));

    Task<string>? IPageHeard.Asked(string text, PageSpeaker by) => external.Asked(text, by);

    Task<bool> IPageHeard.Says(string text, bool asks, PageSpeaker by) => gate.SaysAsync(() => PageHolder.Say(Window, text, asks));

    void IPageHeard.Landed(PageLanded landed) => shows?.Later(() => Landed(landed));

    /// <summary>The page there is given another title by its script, as a page for signing in tells its app what came of that.</summary>
    void IPageHeard.Titled(string title) => shows?.Later(() =>
    {
        if (state == READYSTATE.READYSTATE_COMPLETE && !isBusy && !isAgain && title != Title)
        {
            Title = title;
            events?.TitleChange(Title);
        }
    });

    /// <summary>Tells the program of a page that is there, each thing in Internet Explorer's order: a page of its own text is told of after the empty one it is shown on.</summary>
    private void Landed(PageLanded landed)
    {
        // A page gone to since by a link is no longer the text the program gave.
        Given = isGiven || isAgain ? Given : null;
        (isGiven, isWritten) = (false, false);
        bool isText = Given is not null;
        scripts.Landed();
        heard.Landed();
        bool isFirst = address is null;
        if (isText)
        {
            Done();
        }
        else if (onItsWay is null && !isAgain)
        {
            events?.DownloadBegin();
        }
        onItsWay = null;
        events?.DownloadBegin();
        if (isAgain)
        {
            (isAgain, Title) = (false, landed.Title);
            Locks(landed.Address);
            Ends(landed.Address);
            Rests(landed.Address);
            return;
        }
        object self = this;
        object? url = Addresses.Shown(landed.Address);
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
        if (isFirst)
        {
            Locks(landed.Address);
        }
        events?.StatusTextChange(string.Empty);
        if (isFirst)
        {
            Waits(landed.Address);
        }
        if (isText || isFirst)
        {
            Locks(landed.Address);
        }
        if (!isText)
        {
            events?.TitleChange(Title);
        }
        events?.NavigateComplete2(self, ref url);
        if (!isText)
        {
            Locks(landed.Address);
            if (!isFirst)
            {
                events?.StatusTextChange(string.Empty);
            }
        }
        Ends(landed.Address);
        (state, isBusy) = (READYSTATE.READYSTATE_COMPLETE, false);
        events?.DocumentComplete(self, ref url);
        Rests(landed.Address);
    }

    /// <summary>Says that nothing is on its way any more.</summary>
    private void Rests(Uri at)
    {
        if (at != BlankPage)
        {
            events?.ProgressChange(0, 0);
        }
    }

    /// <summary>There is no web view: each page is there at once with nothing in it, so the program goes on, and the window says why in its place.</summary>
    void IPageHeard.Lacks(string what) => shows?.Later(() =>
    {
        shows.Lack(what);
        if (isBusy)
        {
            Landed(new PageLanded(address ?? BlankPage, string.Empty, HasBack: false, HasForward: false));
        }
    });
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
