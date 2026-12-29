using System.Collections;

namespace Microsoft.Web.WebView2.Core;

// What a program is told of a page with each event, as WebView2 tells it.

/// <summary>Where a page is about to go, by the program, the person or itself: a program may hold it back.</summary>
public partial class CoreWebView2NavigationStartingEventArgs : EventArgs
{
    internal CoreWebView2NavigationStartingEventArgs(ulong id, string uri, CoreWebView2NavigationKind kind, bool byPerson) =>
        (NavigationId, Uri, NavigationKind, IsUserInitiated, RequestHeaders) = (id, uri, kind, byPerson, new CoreWebView2HttpRequestHeaders());

    public bool Cancel { get; set; }

    public bool IsRedirected => false;

    public bool IsUserInitiated { get; }

    public ulong NavigationId { get; }

    public CoreWebView2HttpRequestHeaders RequestHeaders { get; }

    public string Uri { get; }

    public CoreWebView2NavigationKind NavigationKind { get; }
}

/// <summary>A page's address is another, by a new page or in the one that is there.</summary>
public partial class CoreWebView2SourceChangedEventArgs : EventArgs
{
    internal CoreWebView2SourceChangedEventArgs(bool isNew) => IsNewDocument = isNew;

    public bool IsNewDocument { get; }
}

/// <summary>A page begins to come.</summary>
public partial class CoreWebView2ContentLoadingEventArgs : EventArgs
{
    internal CoreWebView2ContentLoadingEventArgs(ulong id, bool isError) => (NavigationId, IsErrorPage) = (id, isError);

    public bool IsErrorPage { get; }

    public ulong NavigationId { get; }
}

/// <summary>A page's own text is read, its pictures maybe not.</summary>
public partial class CoreWebView2DOMContentLoadedEventArgs : EventArgs
{
    internal CoreWebView2DOMContentLoadedEventArgs(ulong id) => NavigationId = id;

    public ulong NavigationId { get; }
}

/// <summary>A page is there whole, or why it isn't: the system's web view says that it failed, not by what.</summary>
public partial class CoreWebView2NavigationCompletedEventArgs : EventArgs
{
    internal CoreWebView2NavigationCompletedEventArgs(ulong id, bool isThere, CoreWebView2WebErrorStatus status, int http) => (NavigationId, IsSuccess, WebErrorStatus, HttpStatusCode) = (id, isThere, status, http);

    public bool IsSuccess { get; }

    public ulong NavigationId { get; }

    public CoreWebView2WebErrorStatus WebErrorStatus { get; }

    public int HttpStatusCode { get; }
}

/// <summary>What a page's script sent the program (chrome.webview.postMessage).</summary>
public partial class CoreWebView2WebMessageReceivedEventArgs : EventArgs
{
    internal CoreWebView2WebMessageReceivedEventArgs(string source, string json) => (Source, WebMessageAsJson) = (source, json);

    public string Source { get; }

    public string WebMessageAsJson { get; }

    public IReadOnlyList<object> AdditionalObjects => [];

    public string TryGetWebMessageAsString() => WebMessageAsJson is ['"', ..] ? Json.TextOf(WebMessageAsJson)! : throw new ArgumentException("Value does not fall within the expected range.");
}

/// <summary>A page asks for a window of its own: the program shows it, or takes it that nobody does.</summary>
public partial class CoreWebView2NewWindowRequestedEventArgs : EventArgs
{
    internal CoreWebView2NewWindowRequestedEventArgs(string uri) => Uri = uri;

    public bool Handled { get; set; }

    public bool IsUserInitiated => true;

    /// <summary>Another page of the program's that goes there in the new window's place.</summary>
    public CoreWebView2? NewWindow { get; set; }

    public string Uri { get; }

    public string Name => string.Empty;
}

/// <summary>What a page says to the person or asks them, where the program answers in the system's place.</summary>
public partial class CoreWebView2ScriptDialogOpeningEventArgs : EventArgs
{
    internal CoreWebView2ScriptDialogOpeningEventArgs(string uri, string message, bool asks) => (Uri, Message, Kind) = (uri, message, asks ? CoreWebView2ScriptDialogKind.Confirm : CoreWebView2ScriptDialogKind.Alert);

    internal bool IsAccepted { get; private set; }

    public string DefaultText => string.Empty;

    public CoreWebView2ScriptDialogKind Kind { get; }

    public string Message { get; }

    public string ResultText { get; set; } = string.Empty;

    public string Uri { get; }

    public void Accept() => IsAccepted = true;
}

/// <summary>Whether the browser behind a control is there.</summary>
public partial class CoreWebView2InitializationCompletedEventArgs : EventArgs
{
    public CoreWebView2InitializationCompletedEventArgs(Exception? ex = null) => InitializationException = ex;

    public bool IsSuccess => InitializationException is null;

    public Exception? InitializationException { get; }
}

/// <summary>What a script gave, or what it failed by.</summary>
public partial class CoreWebView2ExecuteScriptResult
{
    internal CoreWebView2ExecuteScriptResult(string json, CoreWebView2ScriptException? failure) => (ResultAsJson, Exception) = (json, failure);

    public CoreWebView2ScriptException? Exception { get; }

    public string ResultAsJson { get; }

    public bool Succeeded => Exception is null;

    public void TryGetResultAsString(out string? stringResult, out int value) => (stringResult, value) = ResultAsJson is ['"', ..] ? (Json.TextOf(ResultAsJson), 1) : (null, 0);
}

/// <summary>A script's failure.</summary>
public partial class CoreWebView2ScriptException
{
    internal CoreWebView2ScriptException(string name, string message) => (Name, Message) = (name, message);

    public uint ColumnNumber => 0;

    public uint LineNumber => 0;

    public string Message { get; }

    public string Name { get; }

    public string ToJson => "{}";
}

/// <summary>What a program is asked in time for: here it is waited for no longer than its handler runs.</summary>
public partial class CoreWebView2Deferral : IDisposable
{
    public void Complete()
    {
    }

    public void Dispose() => GC.SuppressFinalize(this);
}

/// <summary>The headers a page is asked for with, by any letters' case: those a program adds go nowhere, as the system's web view takes an address alone.</summary>
public partial class CoreWebView2HttpRequestHeaders : IEnumerable
{
    private readonly Dictionary<string, string> held = new(StringComparer.OrdinalIgnoreCase);

    internal CoreWebView2HttpRequestHeaders()
    {
    }

    public string GetHeader(string name) => held.TryGetValue(name, out string? value) ? value : throw new ArgumentException("Value does not fall within the expected range.");

    public CoreWebView2HttpHeadersCollectionIterator GetHeaders(string name) => new([.. held.Where(each => string.Equals(each.Key, name, StringComparison.OrdinalIgnoreCase))]);

    public bool Contains(string name) => held.ContainsKey(name);

    public void SetHeader(string name, string value)
    {
        held[name] = value;
        Lacking.Say("CoreWebView2HttpRequestHeaders.SetHeader");
    }

    public void RemoveHeader(string name) => held.Remove(name);

    public CoreWebView2HttpHeadersCollectionIterator GetIterator() => new([.. held]);

    public CoreWebView2HttpHeadersCollectionIterator GetEnumerator() => GetIterator();

    IEnumerator IEnumerable.GetEnumerator() => GetIterator();
}

/// <summary>Headers one after another.</summary>
public partial class CoreWebView2HttpHeadersCollectionIterator : IEnumerator, IDisposable
{
    private readonly KeyValuePair<string, string>[] all;
    private int at = -1;

    internal CoreWebView2HttpHeadersCollectionIterator(KeyValuePair<string, string>[] all) => this.all = all;

    public bool HasCurrentHeader => at < all.Length && all.Length > 0;

    public KeyValuePair<string, string> Current => all[Math.Max(0, at)];

    object IEnumerator.Current => Current;

    public bool MoveNext() => ++at < all.Length;

    public void Reset() => at = -1;

    public void Dispose() => GC.SuppressFinalize(this);
}
