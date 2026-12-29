using System.Drawing;
using System.Text.Json;
using Passenger.WebPages;

namespace Microsoft.Web.WebView2.Core;

/// <summary>A page and what a program does with it, each event in WebView2's order: where it goes, what its scripts give, and what the two send each other. What the system's web view
/// tells of a page is that it may go somewhere and that it is there; what comes between is told by the script it begins with.</summary>
public partial class CoreWebView2 : IWebPageHeard
{
    private const string Blank = "about:blank";

    private readonly Action<bool> focused;
    private readonly PageScript begins = new();
    private readonly VirtualHosts hosts = new();
    private IWebPage? page;

    /// <summary>The page on its way, or the last one there was.</summary>
    private Trip trip = new(0, Blank) { Stands = Stage.Whole };

    /// <summary>What the program is about to send the page to do, which the web view asks about as it starts.</summary>
    private CoreWebView2NavigationKind? expected;
    private ulong trips;

    /// <summary>Whether the page that is there is one the program answers for itself.</summary>
    private bool isOwn;

    private enum Stage
    {
        Asked, Begun, Read, Whole,
    }

    /// <summary>One page's way, from the program's being asked to its being there.</summary>
    private sealed record Trip(ulong Id, string Uri)
    {
        public Stage Stands { get; set; }

        /// <summary>What the program answered for it, by HTTP's number.</summary>
        public int? Status { get; set; }
    }

    internal CoreWebView2(CoreWebView2Environment environment, CoreWebView2Profile profile, Action<bool> focused)
    {
        (Environment, Profile, this.focused) = (environment, profile, focused);
        cookies = profile.IsInPrivateModeEnabled ? new OwnCookies(null) : environment.Cookies;
        Settings = new CoreWebView2Settings(this);
    }

    public CoreWebView2Environment Environment { get; }

    public CoreWebView2Profile Profile { get; }

    public CoreWebView2Settings Settings { get; }

    public string Source { get; private set; } = Blank;

    public string DocumentTitle { get; private set; } = string.Empty;

    public bool CanGoBack { get; private set; }

    public bool CanGoForward { get; private set; }

    public string StatusBarText => string.Empty;

    public bool ContainsFullScreenElement => false;

    public bool IsSuspended { get; private set; }

    public CoreWebView2MemoryUsageTargetLevel MemoryUsageTargetLevel { get; set; }

    public event EventHandler<CoreWebView2NavigationStartingEventArgs>? NavigationStarting;

    public event EventHandler<CoreWebView2SourceChangedEventArgs>? SourceChanged;

    public event EventHandler<CoreWebView2ContentLoadingEventArgs>? ContentLoading;

    public event EventHandler<object>? HistoryChanged;

    public event EventHandler<object>? DocumentTitleChanged;

    public event EventHandler<CoreWebView2DOMContentLoadedEventArgs>? DOMContentLoaded;

    public event EventHandler<CoreWebView2NavigationCompletedEventArgs>? NavigationCompleted;

    public event EventHandler<CoreWebView2WebMessageReceivedEventArgs>? WebMessageReceived;

    public event EventHandler<CoreWebView2NewWindowRequestedEventArgs>? NewWindowRequested;

    public event EventHandler<CoreWebView2ScriptDialogOpeningEventArgs>? ScriptDialogOpening;

    /// <summary>The web view is the system's, which starts a page's process anew by itself.</summary>
    public event EventHandler<CoreWebView2ProcessFailedEventArgs> ProcessFailed { add { } remove { } }

    public event EventHandler<object> ContainsFullScreenElementChanged { add { } remove { } }

    public event EventHandler<object> StatusBarTextChanged { add { } remove { } }

    internal void Begins(IWebPage page)
    {
        this.page = page;
        Begins();
    }

    /// <summary>Gives the pages from the next on what they begin with, as the program has it now.</summary>
    internal void Begins() => page?.Begin(begins.Text(Settings, [.. hosts.Names.Concat(filters.Hosts)]));

    internal void Close() => page = null;

    private IWebPage There => page ?? throw new InvalidOperationException("The WebView control is no longer valid because its controller was closed.");

    // Where it goes.

    public void Navigate(string uri)
    {
        Uri to = Addressed(uri);
        if (IsPlaceIn(to))
        {
            There.Go(isOwn ? OwnAddress.Of(to) : to);
            return;
        }
        Leave(Shown(to), CoreWebView2NavigationKind.NewDocument, byPerson: true, _ => Open(to));
    }

    /// <summary>An address with a scheme and nothing less, as WebView2 takes one.</summary>
    private Uri Addressed(string uri) => Uri.TryCreate(uri, UriKind.Absolute, out Uri? read) && !uri.StartsWith('/') && There.Read(uri) is { } to
        ? to : throw new ArgumentException("Value does not fall within the expected range.");

    public void NavigateToString(string htmlContent) =>
        Leave($"data:text/html;charset=utf-8;base64,{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(htmlContent))}", CoreWebView2NavigationKind.NewDocument, byPerson: false, there => there.Show(htmlContent));

    public void Reload() => Leave(Source, CoreWebView2NavigationKind.Reload, byPerson: true, there => there.Again());

    public void Stop() => There.Stop();

    public void GoBack() => Step(CanGoBack, there => there.Back());

    public void GoForward() => Step(CanGoForward, there => there.Forward());

    /// <summary>The web view alone knows where that is, and asks as it starts.</summary>
    private void Step(bool isThere, Action<IWebPage> goes)
    {
        if (isThere)
        {
            expected = CoreWebView2NavigationKind.BackOrForward;
            goes(There);
        }
    }

    /// <summary>Asks the program as it next takes a message, and goes there.</summary>
    private void Leave(string uri, CoreWebView2NavigationKind kind, bool byPerson, Action<IWebPage> goes) => There.Later(() =>
    {
        if (page is { } there && Starts(uri, kind, byPerson))
        {
            goes(there);
        }
    });

    private bool Starts(string uri, CoreWebView2NavigationKind kind, bool byPerson)
    {
        CoreWebView2NavigationStartingEventArgs told = new(++trips, uri, kind, byPerson);
        NavigationStarting?.Invoke(this, told);
        if (told.Cancel)
        {
            page?.Later(() => NavigationCompleted?.Invoke(this, new CoreWebView2NavigationCompletedEventArgs(told.NavigationId, isThere: false, CoreWebView2WebErrorStatus.OperationCanceled, http: 0)));
            return false;
        }
        trip = new Trip(told.NavigationId, uri);
        return true;
    }

    /// <summary>Whether it is another place in the page that is there, for which no page starts.</summary>
    private bool IsPlaceIn(Uri to) => to.Fragment.Length > 0 && string.Equals(WithoutPlace(Shown(to)), WithoutPlace(Source), StringComparison.Ordinal);

    private static string WithoutPlace(string uri) => uri.Split('#')[0];

    bool IWebPageHeard.MayGo(Uri address, bool isNew, bool isFrame)
    {
        if (isFrame)
        {
            return MayFrameGo(address);
        }
        string uri = Shown(address);
        if (isNew)
        {
            CoreWebView2NewWindowRequestedEventArgs asked = new(uri);
            NewWindowRequested?.Invoke(this, asked);
            if (asked.NewWindow is { } other)
            {
                other.Navigate(uri);
            }
            else if (!asked.Handled && address.Scheme is "http" or "https")
            {
                Lacking.Tell("a web page's link that opens a window of its own goes to the person's browser");
                Environment.Browser.Open(address);
            }
            return false;
        }
        if (IsPlaceIn(address))
        {
            return true;
        }
        CoreWebView2NavigationKind kind = expected ?? CoreWebView2NavigationKind.NewDocument;
        expected = null;
        return Starts(uri, kind, byPerson: true) && !IsLeftToProgram(address);
    }

    // What a page tells as it comes.

    void IWebPageHeard.Told(string kind, string value)
    {
        isPassing = kind == PageScript.Begun ? passes is not null && WithoutPlace(value) == passes : isPassing;
        if (isPassing)
        {
            return;
        }
        switch (kind)
        {
            case PageScript.Begun:
                Begun(value);
                break;
            case PageScript.Read:
                Read(value);
                break;
            case PageScript.Titled:
                Titled(value);
                break;
            case PageScript.Placed:
                Placed(value);
                break;
            case PageScript.Sent when Settings.IsWebMessageEnabled:
                WebMessageReceived?.Invoke(this, new CoreWebView2WebMessageReceivedEventArgs(Source, value));
                break;
        }
    }

    private void Begun(string address)
    {
        hasOthers = false;
        isOwn = address.StartsWith(IWebPages.Own, StringComparison.Ordinal);
        if (trip.Stands != Stage.Asked)
        {
            // Nobody asked about it: the web view came by it itself, as by a page it kept.
            trip = new Trip(++trips, Seen(address));
        }
        trip.Stands = Stage.Begun;
        string now = Seen(address);
        if (now != Source)
        {
            Source = now;
            SourceChanged?.Invoke(this, new CoreWebView2SourceChangedEventArgs(isNew: true));
        }
        ContentLoading?.Invoke(this, new CoreWebView2ContentLoadingEventArgs(trip.Id, isError: false));
    }

    private void Read(string title)
    {
        trip.Stands = Stage.Read;
        if (title.Length > 0)
        {
            Titled(title);
        }
        DOMContentLoaded?.Invoke(this, new CoreWebView2DOMContentLoadedEventArgs(trip.Id));
        Titled(title);
    }

    private void Titled(string title)
    {
        // WebView2 names a page without a title by its address, as a browser shows one.
        string now = title.Length > 0 ? title : Source.StartsWith(OwnAddress.Web, StringComparison.Ordinal) ? Source[OwnAddress.Web.Length..] : Source;
        if (now != DocumentTitle)
        {
            DocumentTitle = now;
            DocumentTitleChanged?.Invoke(this, null!);
        }
    }

    /// <summary>The page is at another address of its own accord, or at another place in it.</summary>
    private void Placed(string address)
    {
        string now = Seen(address);
        if (now != Source)
        {
            Source = now;
            SourceChanged?.Invoke(this, new CoreWebView2SourceChangedEventArgs(isNew: false));
            HistoryChanged?.Invoke(this, null!);
        }
    }

    private string Seen(string address) => Uri.TryCreate(address, UriKind.Absolute, out Uri? read) ? Shown(read) : address;

    /// <summary>An address as the program knows it.</summary>
    private string Shown(Uri address) => page?.Written(OwnAddress.Known(address)) ?? address.AbsoluteUri;

    void IWebPageHeard.Landed(Uri address, string title, bool isThere, bool hasBack, bool hasForward)
    {
        const int Found = 200, Wrong = 400;
        if (passes is not null && OwnAddress.WithoutPlace(address) == passes)
        {
            return;
        }
        if (trip.Stands is Stage.Asked or Stage.Whole)
        {
            // What runs no script, a picture or a page that can't be reached, told nothing itself.
            Begun(address.OriginalString);
        }
        if (trip.Stands == Stage.Begun)
        {
            Read(title);
        }
        trip.Stands = Stage.Whole;
        bool moved = (hasBack, hasForward) != (CanGoBack, CanGoForward);
        (CanGoBack, CanGoForward) = (hasBack, hasForward);
        if (moved)
        {
            HistoryChanged?.Invoke(this, null!);
        }
        Titled(title);
        int http = !isThere || !Source.StartsWith("http", StringComparison.Ordinal) ? 0 : trip.Status ?? Found;
        NavigationCompleted?.Invoke(this, new CoreWebView2NavigationCompletedEventArgs(trip.Id, isThere && http < Wrong, CoreWebView2WebErrorStatus.Unknown, http));
    }

    void IWebPageHeard.Focused(bool isIn) => focused(isIn);

    bool? IWebPageHeard.Says(string text, bool asks)
    {
        if (Settings.AreDefaultScriptDialogsEnabled)
        {
            return null;
        }
        CoreWebView2ScriptDialogOpeningEventArgs told = new(Source, text, asks);
        ScriptDialogOpening?.Invoke(this, told);
        return told.IsAccepted;
    }

    // What the program and the page have of each other.

    public async Task<string> ExecuteScriptAsync(string javaScript) => (await RunAsync(javaScript)).ResultAsJson;

    public Task<CoreWebView2ExecuteScriptResult> ExecuteScriptWithResultAsync(string javaScript) => RunAsync(javaScript);

    private async Task<CoreWebView2ExecuteScriptResult> RunAsync(string script)
    {
        CoreWebView2ExecuteScriptResult? gave = GiftOf(await There.AskAsync(PageScript.Running(script)));
        foreach (string stands in gave?.Exception?.Name == PageScript.Forbidden ? PageScript.RunningAsItStands(script) : [])
        {
            if (page is { } there && GiftOf(await there.AskAsync(stands)) is { } last)
            {
                return last;
            }
        }
        return gave ?? new CoreWebView2ExecuteScriptResult(None, null);
    }

    private const string None = "null";

    private static CoreWebView2ExecuteScriptResult? GiftOf(string? told)
    {
        const string Failed = "failed", Message = "message", Gave = "gave";
        if (told is null)
        {
            return null;
        }
        using JsonDocument read = JsonDocument.Parse(told);
        JsonElement gave = read.RootElement;
        return gave.ValueKind != JsonValueKind.Object ? null
            : gave.TryGetProperty(Failed, out JsonElement name) ? new CoreWebView2ExecuteScriptResult(None, new CoreWebView2ScriptException(name.ToString(), gave.GetProperty(Message).ToString()))
            : new CoreWebView2ExecuteScriptResult(gave.TryGetProperty(Gave, out JsonElement value) ? Json.Of(value) : None, null);
    }

    public Task<string> AddScriptToExecuteOnDocumentCreatedAsync(string javaScript)
    {
        string id = begins.Add(javaScript);
        Begins();
        return Task.FromResult(id);
    }

    public void RemoveScriptToExecuteOnDocumentCreated(string id)
    {
        begins.Remove(id);
        Begins();
    }

    public void PostWebMessageAsString(string webMessageAsString) => Post(Json.Of(webMessageAsString));

    public void PostWebMessageAsJson(string webMessageAsJson) => Post(Json.Is(webMessageAsJson) ? webMessageAsJson : throw new ArgumentException("Value does not fall within the expected range."));

    private void Post(string json)
    {
        if (Settings.IsWebMessageEnabled)
        {
            There.Run(PageScript.Posting(json));
        }
    }

    public void AddHostObjectToScript(string name, object rawObject)
    {
        if (Settings.AreHostObjectsAllowed)
        {
            There.Offer(name, rawObject);
        }
    }

    public void RemoveHostObjectFromScript(string name) => There.Offer(name, null);

    public void SetVirtualHostNameToFolderMapping(string hostName, string folderPath, CoreWebView2HostResourceAccessKind accessKind)
    {
        hosts.Set(hostName, There.Read(folderPath) is { IsFile: true } folder && Directory.Exists(folder.LocalPath) ? folder.LocalPath : throw new DirectoryNotFoundException(), accessKind);
        Begins();
        TellOfOwn();
    }

    public void ClearVirtualHostNameToFolderMapping(string hostName)
    {
        hosts.Remove(hostName);
        Begins();
    }

    public void Resume() => IsSuspended = false;

    public void ShowPrintUI() => There.Run("window.print()");

    public void ShowPrintUI(CoreWebView2PrintDialogKind printDialogKind) => ShowPrintUI();
}
