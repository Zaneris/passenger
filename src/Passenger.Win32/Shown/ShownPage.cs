using System.Text.Json;

namespace Passenger.Win32;

/// <summary>A web page shown over a part of one of the program's windows, by the system's own web view: asked by the program's thread, which waits for nothing but a
/// script's answer.</summary>
internal abstract class ShownPage
{
    /// <summary>On which of the program's top windows it lies, where on what that shows, and whether it does: a control made before its form lies on another one first.</summary>
    /// <param name="parts">What of it shows beside the controls in front of it and within what it stands in, from its corner; null for all of it.</param>
    public abstract void Place(nint top, Rect place, bool isShown, Rect[]? parts);

    /// <summary>Goes to an address the program was asked about already.</summary>
    public abstract void Go(Uri address);

    /// <summary>Shows a text of the program's own as a page of no address (about:blank).</summary>
    public abstract void Show(string html);

    /// <summary>Gives every page that comes a script to begin with, before any of its own; null for none.</summary>
    /// <param name="own">The program's, which come after it, each by itself: one that can't be read keeps none of the others away.</param>
    public abstract void Begin(string? script, IReadOnlyList<string>? own = null);

    public abstract void Again();

    public abstract void Stop();

    public abstract void Back();

    public abstract void Forward();

    /// <summary>Draws the page so many times as large as it is.</summary>
    public abstract void Zoom(double factor);

    /// <summary>What a script gives, as JSON; null where it fails or the page is gone.</summary>
    public abstract Task<string?> AskAsync(string script);

    /// <summary>Runs a script of the program's, once and by no rule of the page's: {"gave":value} as JSON, or {"failed":name,"message":text}; null where the page is gone.</summary>
    public abstract Task<string?> RunAsync(string script);

    public abstract void End();
}

/// <summary>What the web view tells of a page, on a thread of its own.</summary>
internal interface IPageHeard
{
    /// <summary>Whether the page may go where a person or a script of its own sends it: the program is asked and waited for a moment. One that answers later is taken at its
    /// word then.</summary>
    /// <param name="isNew">Whether a window of its own is asked for.</param>
    /// <param name="isFrame">Whether it is a frame in the page that goes there: on Linux known of one that the page itself has there alone.</param>
    bool MayGo(Uri address, bool isNew, bool isFrame = false);

    /// <summary>What a page's dialog for a text (prompt) is answered with, where it is a call of the program and no dialog: the page waits for it. Null for a dialog.</summary>
    /// <param name="by">Who asks, by the web view's word.</param>
    Task<string>? Asked(string text, PageSpeaker by);

    /// <summary>What a page has to say to the person (alert), or asks them (confirm): whether they agree, once they have answered. The page waits for it.</summary>
    Task<bool> Says(string text, bool asks, PageSpeaker by);

    /// <summary>A page is there, whole or as the system says it can't be reached.</summary>
    void Landed(PageLanded page);

    /// <summary>A page that is there and whole has another title, by its own script or the program's.</summary>
    void Titled(string title)
    {
    }

    /// <summary>What answers for pages of the program's own; null for a page that has none.</summary>
    Func<PartAsked, Task<PartAnswer?>>? Answers => null;

    /// <summary>A page can't be reached, and what comes under its address says so: no page of it.</summary>
    void Lost(Uri address)
    {
    }

    /// <summary>There is no web view here, by the name of what the system lacks.</summary>
    void Lacks(string what);
}

/// <summary>Who speaks to the program out of a web view, as that itself tells it: a page says of itself what it likes, and is never asked.</summary>
/// <param name="Address">Where the page is; null where the web view doesn't say, and then nothing is believed of it.</param>
/// <param name="IsFrame">Whether it is a frame in the page; null where the web view doesn't tell, as WebKitGTK's.</param>
internal sealed record PageSpeaker(Uri? Address, bool? IsFrame)
{
    /// <summary>One of the page itself.</summary>
    public static PageSpeaker Of(Uri address) => new(address, IsFrame: false);

    /// <summary>Where one is that is of an origin: at the first of these addresses that is of the same, null where none is.</summary>
    /// <param name="origin">Scheme and host and port; null for a page of none, as one of a text is.</param>
    public static Uri? At(Uri? origin, params ReadOnlySpan<Uri?> addresses)
    {
        foreach (Uri? address in addresses)
        {
            if (address is not null && (origin is null ? OriginOf(address) is null : OriginOf(address) is { } own && own.Scheme == origin.Scheme && own.Host == origin.Host && own.Port == origin.Port))
            {
                return address;
            }
        }
        return null;
    }

    /// <summary>An address's origin; null where it has none of its own. One a page made (blob) is its maker's.</summary>
    public static Uri? OriginOf(Uri address) => address.Scheme == "blob" ? Uri.TryCreate(address.AbsolutePath, UriKind.Absolute, out Uri? maker) ? OriginOf(maker) : null
        : address.Scheme is "about" or "data" ? null : address;
}

/// <summary>A part of a page of the program's own that is asked for, or the page itself.</summary>
internal sealed record PartAsked(string Method, Uri Address, IReadOnlyList<KeyValuePair<string, string>> Headers, byte[]? Sent)
{
    /// <summary>What stands before http and https in the address of such a page: no web view lets a program answer for those themselves.</summary>
    public const string Scheme = "passenger-";
}

/// <summary>What the program answers, null in its place where nobody does.</summary>
internal sealed record PartAnswer(int Status, string Reason, IReadOnlyList<KeyValuePair<string, string>> Headers, Stream? Content)
{
    public string? Kind => Headers.FirstOrDefault(each => string.Equals(each.Key, "Content-Type", StringComparison.OrdinalIgnoreCase)).Value;
}

/// <summary>A page that is there: its address, what its text and its title are, and whether there is one before it and one after.</summary>
internal sealed record PageLanded(Uri Address, string Title, bool HasBack, bool HasForward)
{
    /// <summary>Whether it is the page itself, and no word of the system's on why it can't be reached.</summary>
    public bool IsThere { get; init; } = true;
}

/// <summary>What a script gave as the text it is to be; a page's own scripts say what they like, so anything else is none.</summary>
internal static class PageText
{
    public static string? Of(string? told)
    {
        if (told is null)
        {
            return null;
        }
        using JsonDocument read = JsonDocument.Parse(told);
        return read.RootElement.ValueKind == JsonValueKind.String ? read.RootElement.GetString() : null;
    }
}
