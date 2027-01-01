using System.Drawing;

namespace Passenger.WebPages;

/// <summary>The system's web view as WebView2's types ask for it. Whoever runs the program gives it by <see cref="Data"/>, as this assembly holds nothing of Passenger's.</summary>
public interface IWebPages
{
    /// <summary>Under what name it is an app's data, as a Func that makes it once it is asked for.</summary>
    const string Data = "Passenger.WebPages";

    /// <summary>What stands before the scheme of an address whose pages the program answers for itself, as no web view of the system's lets it answer for http or https.</summary>
    const string Own = "passenger-";

    /// <summary>A page in a window of the calling thread's, over none of it yet.</summary>
    IWebPage Make(nint parent, IWebPageHeard heard);

    /// <summary>The folder that what pages keep for this program is in; null where nothing is kept.</summary>
    string? Folder { get; }

    /// <summary>Opens an address in the person's own browser.</summary>
    void Open(Uri address);
}

/// <summary>One page, for the thread that made it.</summary>
public interface IWebPage
{
    /// <summary>Where it lies in the window it is in, and whether it shows.</summary>
    void Place(nint parent, Rectangle place, bool isShown);

    /// <summary>An address as the system has it, a file's by where the file is; null for what is none.</summary>
    Uri? Read(string address);

    /// <summary>An address as the program has it.</summary>
    string Written(Uri address);

    /// <summary>What every page from the next on begins with, and the program's own scripts after it, each by itself; null for nothing.</summary>
    void Begin(string? script, IReadOnlyList<string> own);

    void Go(Uri address);

    void Show(string html);

    void Again();

    void Stop();

    void Back();

    void Forward();

    void Zoom(double factor);

    void Focus();

    /// <summary>Runs a script of the program's, once and by no rule of the page's: {"gave":value} as JSON, or {"failed":name,"message":text}; null for a page that is gone.</summary>
    Task<string?> RunAsync(string script);

    /// <summary>Runs one of our own, with nobody to wait for it.</summary>
    void Run(string script);

    /// <summary>Has scripts call an object of the program's by a name, as chrome.webview.hostObjects gives it; null takes it back.</summary>
    void Offer(string name, object? held);

    /// <summary>Does something as the thread next takes a message.</summary>
    void Later(Action does);

    void End();
}

/// <summary>What a page of the program's own asks for (<see cref="IWebPages.Own"/>), by the address as the web view has it.</summary>
public sealed record WebAsked(string Method, Uri Address, IReadOnlyList<KeyValuePair<string, string>> Headers, byte[]? Sent);

/// <summary>What the program answers, its text read as the page takes it.</summary>
public sealed record WebAnswer(int Status, string Reason, IReadOnlyList<KeyValuePair<string, string>> Headers, Stream? Content);

/// <summary>What a page tells the program, on its thread but for <see cref="Says"/> and <see cref="Asked"/>.</summary>
public interface IWebPageHeard
{
    /// <summary>Whether the page may go where the person or a script of its own sends it, or to a window of its own.</summary>
    bool MayGo(Uri address, bool isNew, bool isFrame);

    /// <summary>What a page's own word is, given by the script it begins with.</summary>
    /// <param name="from">Where the page is, by the web view's word.</param>
    void Told(string kind, string value, Uri from);

    /// <summary>What a page's own word is answered with while its script waits, on any thread; null for one that is told in its turn (<see cref="Told"/>).</summary>
    string? Asked(string kind, string value, Uri from);

    /// <summary>What a page says to the person (alert), or asks them (confirm): whether they agree, null where the system's box is to ask them.</summary>
    /// <param name="from">Where it is that says so, a frame in the page too; null where the web view doesn't tell.</param>
    /// <param name="isFrame">Whether it is a frame; null where the web view doesn't tell, and the address is the page's.</param>
    bool? Says(string text, bool asks, Uri? from, bool? isFrame);

    /// <summary>What a page of the program's own asks for; null for what isn't there.</summary>
    Task<WebAnswer?> AnswerAsync(WebAsked asked);

    /// <summary>A page can't be reached: what comes under its address next only says so.</summary>
    void Lost(Uri address);

    void Landed(Uri address, string title, bool isThere, bool hasBack, bool hasForward);

    void Focused(bool isIn);
}
