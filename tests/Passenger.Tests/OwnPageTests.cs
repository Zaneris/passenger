using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Avalonia.Platform;
using Passenger.App.Editors;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An HTML preview's page kept from leaving itself on Linux, in a WebKitGTK view of the test's own on an X server in memory, asked
/// as the preview asks it (<see cref="OwnPage"/>): every way a page has of going elsewhere, with nobody waited for (#4352).</summary>
[Collection(ProcessAlone.Name)]
public sealed class OwnPageTests(GtkView gtk) : IClassFixture<GtkView>, IDisposable
{
    private const string Stays = "still here", Elsewhere = "elsewhere", Unread = "http://a..b/";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("own-page-"));
    private readonly string outside = PathNames.Canonical(TestFolders.Create("outside-"));

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(outside);
    }

    [Fact]
    public async Task A_page_goes_nowhere_but_within_itself_however_it_tries()
    {
        Assert.SkipWhen(gtk.Lacks is not null, gtk.Lacks ?? string.Empty);
        string other = Path.Combine(folder, "other.html"), away = Path.Combine(outside, "away.html");
        await File.WriteAllTextAsync(other, $"<title>{Elsewhere}</title>", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(away, $"<title>{Elsewhere}</title>", TestContext.Current.CancellationToken);
        using TcpListener web = new(IPAddress.Loopback, 0);
        web.Start();
        ConcurrentQueue<string> asked = [];
        Task serving = ServeAsync(web, asked);
        string host = $"http://127.0.0.1:{((IPEndPoint)web.LocalEndpoint).Port}/";
        // What WebKit itself lets no page go to, it may ask nothing of.
        string[] silent = ["a link out of the folder"];
        // WebKit's own doing: a page that goes elsewhere while it is still read is read no further, kept there or not (the test after this one).
        string[] cut = ["location as the page begins"];
        (string Way, string Body, string Does, string? Kept)[] ways =
        [
            ("a link", "<a id=go href=other.html>x</a>", "go.click()", new Uri(other).AbsoluteUri),
            ("a link out of the folder", $"<a id=go href='{new Uri(away).AbsoluteUri}'>x</a>", "go.click()", new Uri(away).AbsoluteUri),
            ("a link to the web", $"<a id=go href='{host}link'>x</a>", "go.click()", host + "link"),
            ("location", "", "location.href = 'other.html'", new Uri(other).AbsoluteUri),
            ("location as the page begins", "<script>location.href = 'other.html'</script>", "", new Uri(other).AbsoluteUri),
            ("location replaced", "", "location.replace('other.html')", new Uri(other).AbsoluteUri),
            ("a form that gets", "<form id=go action=other.html></form>", "go.submit()", new Uri(other).AbsoluteUri + "?"),
            ("a form that posts", $"<form id=go method=post action='{host}form'><input name=a value=b></form>", "go.submit()", host + "form"),
            ("a page that sends itself on", "<meta http-equiv=refresh content='0;url=other.html'>", "", new Uri(other).AbsoluteUri),
            ("a frame", "<iframe src=other.html></iframe>", "", new Uri(other).AbsoluteUri),
            ("a frame of the web", $"<iframe src='{host}frame'></iframe>", "", host + "frame"),
            ("a frame that sends the page on", "<iframe srcdoc=\"<script>top.location.href = 'other.html'</script>\"></iframe>", "", new Uri(other).AbsoluteUri),
            ("a link to a window of its own", "<a id=go target=_blank href=other.html>x</a>", "go.click()", new Uri(other).AbsoluteUri),
            ("an address that .NET can't read", $"<a id=go href='{Unread}'>x</a>", "go.click()", null),
            ("a jump within it", "<a id=go href='#there'>x</a><p id=there>here</p>", "go.click()", null),
            ("a hash given", "", "location.hash = 'there'", null),
        ];
        Assert.False(Uri.TryCreate(Unread, UriKind.Absolute, out _), $"{Unread} can be read, so the page's going there shows nothing");
        List<string> faults = [];
        foreach ((string way, string body, string does, string? kept) in ways)
        {
            ConcurrentQueue<Uri> told = [];
            nint view = await gtk.ViewAsync();
            Own(told).Hear(new Shown(view), failed => Assert.Fail(failed.Message));
            await gtk.LoadAsync(view, Text(body, does), Folder);
            string? title = await gtk.TitledAsync(view, Stays);
            string at = await gtk.AtAsync(view);
            if (title != (cut.Contains(way) ? "own" : null) || !at.StartsWith(Folder, StringComparison.Ordinal))
            {
                faults.Add($"by {way} the page went to {at}, titled '{title ?? Stays}'");
            }
            if (kept is null ? !told.IsEmpty : !told.Any(to => to.AbsoluteUri == kept) && !(told.IsEmpty && silent.Contains(way)))
            {
                faults.Add($"by {way} the page was kept from [{string.Join(", ", told)}], not {kept ?? "nothing"}");
            }
            await gtk.EndAsync(view);
        }
        Assert.True(faults.Count == 0, string.Join('\n', faults));
        web.Stop();
        await serving;
        // WebKit may connect before it asks whether it may go there, as it does for a picture of the page's; what it asks for there is what counts.
        Assert.True(asked.IsEmpty, $"A page reached the web, which it was to be kept from: {string.Join("; ", asked)}");
    }

    /// <summary>Hears the first line of every request until the listener stops, none for a connection that asks nothing.</summary>
    private static async Task ServeAsync(TcpListener web, ConcurrentQueue<string> asked)
    {
        List<(TcpClient Client, Task Reads)> all = [];
        try
        {
            while (true)
            {
                TcpClient client = await web.AcceptTcpClientAsync();
                all.Add((client, ReadAsync(client)));
            }
        }
        catch (Exception stopped) when (stopped is SocketException or ObjectDisposedException)
        {
            foreach ((TcpClient client, Task reads) in all)
            {
                client.Dispose();
                await reads;
            }
        }

        async Task ReadAsync(TcpClient client)
        {
            try
            {
                if (await new StreamReader(client.GetStream()).ReadLineAsync() is { } line)
                {
                    asked.Enqueue(line);
                }
            }
            catch (Exception silent) when (silent is IOException or ObjectDisposedException)
            {
                // Nothing was asked before the listener stopped.
            }
        }
    }

    /// <summary>WebKit refused directly, with nothing of ours asked, reads no further in a page that goes elsewhere while it is still read. Should it once
    /// read on, the row above that is cut short is ours to mend.</summary>
    [Fact]
    public async Task A_page_refused_at_once_by_WebKit_alone_is_read_no_further_either()
    {
        Assert.SkipWhen(gtk.Lacks is not null, gtk.Lacks ?? string.Empty);
        nint view = await gtk.ViewAsync();
        await gtk.RefuseAsync(view, "other.html");
        await gtk.LoadAsync(view, Text("<script>location.href = 'other.html'</script>", ""), Folder);
        Assert.Equal("own", await gtk.TitledAsync(view, Stays));
        Assert.StartsWith(Folder, await gtk.AtAsync(view), StringComparison.Ordinal);
        await gtk.EndAsync(view);
    }

    /// <summary>A window a script opens is none, whether WebKit asks of it or not.</summary>
    [Fact]
    public async Task A_window_that_a_page_opens_by_script_is_none_and_the_page_stays()
    {
        Assert.SkipWhen(gtk.Lacks is not null, gtk.Lacks ?? string.Empty);
        await File.WriteAllTextAsync(Path.Combine(folder, "other.html"), $"<title>{Elsewhere}</title>", TestContext.Current.CancellationToken);
        nint view = await gtk.ViewAsync();
        Own([]).Hear(new Shown(view), failed => Assert.Fail(failed.Message));
        await gtk.LoadAsync(view, Text("", "window.name = window.open('other.html') === null ? 'none' : 'opened'"), Folder);
        Assert.Null(await gtk.TitledAsync(view, Stays));
        Assert.StartsWith(Folder, await gtk.AtAsync(view), StringComparison.Ordinal);
        await gtk.EndAsync(view);
    }

    /// <summary>The next page given while the one before still starts, or goes elsewhere, is the one shown.</summary>
    [Fact]
    public async Task A_page_given_while_the_one_before_still_starts_comes_and_stays()
    {
        Assert.SkipWhen(gtk.Lacks is not null, gtk.Lacks ?? string.Empty);
        await File.WriteAllTextAsync(Path.Combine(folder, "other.html"), $"<title>{Elsewhere}</title>", TestContext.Current.CancellationToken);
        nint view = await gtk.ViewAsync();
        Own([]).Hear(new Shown(view), failed => Assert.Fail(failed.Message));
        for (int round = 0; round < 10; round++)
        {
            await gtk.LoadAsync(view, "<title>before</title><script>location.href = 'other.html'</script>", Folder);
            await gtk.LoadAsync(view, Text("", "").Replace(Stays, $"{Stays} {round}", StringComparison.Ordinal), Folder);
            Assert.Null(await gtk.TitledAsync(view, $"{Stays} {round}"));
        }
        await gtk.EndAsync(view);
    }

    /// <summary>A web view made anew is given its page before it can be asked where that goes.</summary>
    [Fact]
    public async Task A_page_that_left_before_it_was_asked_is_taken_away()
    {
        Assert.SkipWhen(gtk.Lacks is not null, gtk.Lacks ?? string.Empty);
        string other = Path.Combine(folder, "other.html");
        await File.WriteAllTextAsync(other, $"<title>{Elsewhere}</title>", TestContext.Current.CancellationToken);
        ConcurrentQueue<Uri> told = [];
        nint view = await gtk.ViewAsync();
        await gtk.LoadAsync(view, "<script>location.href = 'other.html'</script>", Folder);
        Assert.Null(await gtk.TitledAsync(view, Elsewhere));
        Own(told).Hear(new Shown(view), failed => Assert.Fail(failed.Message));
        Assert.True(await Waiting.UntilAsync(async () => await gtk.AtAsync(view) == "about:blank", TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"The page that had left is still there: {await gtk.AtAsync(view)}");
        Assert.Contains(new Uri(other), told);
        await gtk.EndAsync(view);
    }

    private string Folder => new Uri(folder + Path.DirectorySeparatorChar).AbsoluteUri;

    private OwnPage Own(ConcurrentQueue<Uri> told)
    {
        OwnPage own = new(told.Enqueue);
        own.Is(new Uri(Path.Combine(folder, "index.html")), new Uri(Folder));
        return own;
    }

    /// <summary>A page that does something once it is there, and says later that it still is.</summary>
    private static string Text(string body, string does) =>
        $"<!doctype html><title>own</title>{body}<script>setTimeout(() => {{ {does} }}, 300); setTimeout(() => document.title = '{Stays}', 1000);</script>";

    private sealed class Shown(nint view) : IGtkWebViewPlatformHandle
    {
        public nint Handle => 0;

        public string HandleDescriptor => "XID";

        public nint WebKitWebView => view;
    }
}
