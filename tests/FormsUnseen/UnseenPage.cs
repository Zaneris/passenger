using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Threading;
using Passenger.FormsWindows;
using Passenger.Win32;

namespace FormsUnseen;

/// <summary>A web view nobody sees: it takes a page's text and its title from what it is given or from a file, goes back and forward, and answers the few scripts the
/// browser asks of itself. What a real one does with a page is tried in the VMs.</summary>
internal sealed partial class UnseenPage : PageView
{
    private readonly IPageHeard heard;

    /// <summary>Where it was sent before it lay in a window, as a real one goes nowhere until then.</summary>
    private (Uri Address, string Text)? waits;

    private UnseenPage(IPageHeard heard)
    {
        this.heard = heard;
        Control.AttachedToVisualTree += (_, _) =>
        {
            if (waits is var (address, text))
            {
                waits = null;
                Land(address, text);
            }
        };
    }

    /// <summary>Where the page asks to go before it answers its next script, as one that is on its way somewhere does.</summary>
    private Uri? asksFirst;
    private readonly List<(Uri Address, string Text)> been = [];
    private int at = -1;

    /// <summary>What the system lacks to show pages, as the pipe has it; none.</summary>
    private static volatile string? lacking;

    public static PageView? Make(IPageHeard heard)
    {
        if (lacking is not { } what)
        {
            return new UnseenPage(heard);
        }
        heard.Lacks(what);
        return null;
    }

    /// <summary>The last one made, which the pipe presses links of.</summary>
    private static UnseenPage? Last { get; set; }

    public override Control Control { get; } = new Border();

    private Passenger.Win32.Rect[]? parts;

    public override void Cut(Passenger.Win32.Rect[]? parts) => this.parts = parts;

    private string Text => at < 0 ? string.Empty : been[at].Text;

    /// <summary>Goes where a link of the page's leads, or to a window of its own, as a person's press does; where it then is, and where the page stands.</summary>
    public static string Do(string[] words)
    {
        if (words is ["lacks", ..])
        {
            lacking = string.Join(' ', words[1..]);
            return "done";
        }
        if (Last is not { } page)
        {
            return "no page is there";
        }
        if (words is ["go" or "new", { } to])
        {
            Uri address = new(to);
            // From a thread of its own, as a system's web view asks and is not the windows' to hold.
            _ = Task.Run(() =>
            {
                if (page.heard.MayGo(address, isNew: words[0] == "new"))
                {
                    Dispatcher.UIThread.Post(() => page.Go(address));
                }
            });
        }
        if (words is ["parts"])
        {
            return page.parts is { } shown ? string.Join(' ', shown.Select(part => $"{part.Left},{part.Top},{part.Width},{part.Height}")) : "whole";
        }
        if (words is ["asks", { } before])
        {
            page.asksFirst = new Uri(before);
        }
        return $"{(page.at < 0 ? "nowhere" : page.been[page.at].Address)};{Canvas.GetLeft(page.Control)},{Canvas.GetTop(page.Control)},{page.Control.Width},{page.Control.Height};{page.Control.IsEffectivelyVisible && TopLevel.GetTopLevel(page.Control) is not null}";
    }

    private void Land(Uri address, string text)
    {
        Last = this;
        if (TopLevel.GetTopLevel(Control) is null)
        {
            waits = (address, text);
            return;
        }
        been.RemoveRange(at + 1, been.Count - at - 1);
        // A text of the program's own takes the place of the empty page it is shown on, and any page that of a text, which a web view keeps none of to go back to.
        if (at >= 0 && (been[at].Address == address || been[at].Address.Scheme == "about"))
        {
            been[at] = (address, text);
        }
        else
        {
            been.Add((address, text));
            at++;
        }
        Tell();
    }

    private void Tell() => heard.Landed(new PageLanded(been[at].Address, Title(), at > 0, at < been.Count - 1));

    private string Title() => WebUtility.HtmlDecode(Titled().Match(Text).Groups[1].Value);

    public override void Go(Uri address) => Land(address, address.IsFile && File.Exists(address.LocalPath) ? File.ReadAllText(address.LocalPath) : string.Empty);

    public override void Show(string html) => Land(new Uri("about:blank"), html);

    /// <summary>What the pages begin with, which the pipe calls the program by as a page's script would.</summary>
    private string? begins;

    public override void Begin(string? script, IReadOnlyList<string>? own = null) => begins = script;

    /// <summary>Calls the program as window.external does, by what the script the pages begin with knows: what is asked, and each script the program runs meanwhile is
    /// answered with the page's title, or yes where it asks for none. What came of it at last; "nothing" where no page may call.</summary>
    public static async Task<string> CallAsync(string asked)
    {
        if (Last is not { begins: { } begins } shown)
        {
            return "nothing";
        }
        string word = Called().Match(begins).Groups[1].Value;
        for (string body = asked; ;)
        {
            if (shown.heard.Asked(word + body, PageSpeaker.Of(shown.been[shown.at].Address)) is not { } answer)
            {
                return "a dialog";
            }
            string told = await answer;
            using JsonDocument read = JsonDocument.Parse(told);
            if (!read.RootElement.TryGetProperty("run", out JsonElement script))
            {
                return told;
            }
            body = JsonSerializer.Serialize(new { gave = script.GetString()!.Contains("document.title", StringComparison.Ordinal) ? (object)shown.Title() : true });
        }
    }

    [GeneratedRegex("word='([0-9A-F]{32})'", RegexOptions.CultureInvariant)]
    private static partial Regex Called();

    public override void Again() => Tell();

    public override void Stop()
    {
    }

    public override void Back() => Step(-1);

    public override void Forward() => Step(1);

    public override void Zoom(double factor)
    {
    }

    private void Step(int by)
    {
        at = Math.Clamp(at + by, 0, been.Count - 1);
        Tell();
    }

    public override async Task<string?> AskAsync(string script)
    {
        if (asksFirst is { } first)
        {
            asksFirst = null;
            await Task.Run(() => heard.MayGo(first, isNew: false));
        }
        return script.Contains("outerHTML", StringComparison.Ordinal) ? JsonSerializer.Serialize(Text.Length > 0 ? Text : "<html><head></head><body></body></html>") : null;
    }

    /// <summary>It has no scripts to run one among.</summary>
    public override Task<string?> RunAsync(string script) => Task.FromResult<string?>(null);

    [GeneratedRegex("<title>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Titled();
}
