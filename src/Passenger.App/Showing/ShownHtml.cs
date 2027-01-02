using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.App.Showing;

/// <summary>An HTML file's page drawn in a Chromium browser of this machine that nobody sees, on a profile of its own that
/// goes with it: given the text as the editor has it, its folder's files as the HTML preview serves them
/// (<see cref="ServedPage"/>), light or dark, at a size and in a language. Where no such browser is, its elements are told
/// from its text alone.</summary>
internal sealed class ShownHtml : IShownView
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>The window a page is drawn in where none is asked for, as a small laptop's.</summary>
    private const double Wide = 1280, High = 800;

    /// <summary>The highest a page is drawn, what is under it left out.</summary>
    private const double Highest = 12_000;

    private const int MostElements = 3000;

    /// <summary>What a request kept from the page is said to be.</summary>
    private const string Blocked = "BlockedByClient";

    /// <summary>The attribute each tag's line stands in, in the copy of the text the page never sees.</summary>
    private const string Mark = "data-passenger-line";

    private static readonly Lazy<string> Script = new(ReadScript);

    private readonly string file;
    private readonly Func<string> text;
    private readonly Func<Task<IReadOnlyList<string>>> leftOut;
    private readonly ChromiumFound browser;
    private readonly ShownAs how;
    private readonly List<string> notes = [];
    private UnseenBrowser? running;
    private ServedPage? served;
    private TaskCompletionSource loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether the browser shows the page asked for last, not the one before it.</summary>
    private volatile bool arrived;

    /// <param name="text">The file's text as it stands.</param>
    /// <param name="leftOut">What .gitignore leaves out under its folder, which no page is served.</param>
    public ShownHtml(string file, Func<string> text, Func<Task<IReadOnlyList<string>>> leftOut, ChromiumFound browser, ShownAs how)
    {
        this.file = file;
        this.text = text;
        this.leftOut = leftOut;
        this.browser = browser;
        this.how = how;
    }

    public async Task<ShownPicture> DrawAsync(CancellationToken cancel)
    {
        UiThread.Check();
        // A page's scripts are its folder's code, whoever draws it.
        if (!WorkspaceTrust.Trusts(file))
        {
            throw new RefusedException(Refusals.Untrusted);
        }
        string html = text();
        try
        {
            running ??= await BackgroundWork.Run(() => UnseenBrowser.StartAsync(browser, Heard, cancel), cancel);
        }
        catch (RefusedException refused)
        {
            // One that doesn't start (a system refusing it its sandbox) draws as little as one that is not there.
            return await BackgroundWork.Run(() => OfText(file, html, refused.Why.English), cancel);
        }
        using CancellationTokenSource limited = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limited.CancelAfter(Waits.Of(Limit));
        try
        {
            return await DrawnAsync(html, limited.Token);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw Slow(Path.GetFileName(file));
        }
        catch (CdpException gone)
        {
            throw Gone(browser.Name, gone);
        }
        catch (JsonException changed)
        {
            throw Untold(Path.GetFileName(file), changed);
        }
    }

    [VerbatimWords(ShownViews.AgentsWords)]
    private static TimeoutException Slow(string name) => new($"{name} was not drawn in {Durations.Said(Limit)}: a script of its may not end, or what it asks for did not come");

    [VerbatimWords(ShownViews.AgentsWords)]
    private static InvalidOperationException Gone(string browser, Exception why) => new($"{browser} ended while it drew the page: ask again", why);

    [VerbatimWords(ShownViews.AgentsWords)]
    private static InvalidOperationException Untold(string name, Exception why) => new($"{name} could not be read as it is drawn: its own scripts change what a script is answered", why);

    private static string ReadScript()
    {
        using Stream stream = typeof(ShownHtml).Assembly.GetManifestResourceStream("Showing/ShownHtml.js")
            ?? throw new UnreachableException("Passenger carries no Showing/ShownHtml.js");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    private async Task<ShownPicture> DrawnAsync(string html, CancellationToken cancel)
    {
        IReadOnlyList<string> ignored = await leftOut();
        (double width, double height) = how.Size is { } size ? (size.Width, size.Height) : (Wide, High);
        bool phone = width < 600;
        CdpConnection page = running!.Page;
        lock (notes)
        {
            notes.Clear();
        }
        ServedPage next = new(file, html, ignored);
        next.Refused += (_, said) => Note(said.English);
        served = next;
        arrived = false;
        loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await page.SendAsync(CdpCommands.SetDeviceMetrics, new { width = (int)width, height = (int)height, deviceScaleFactor = 1, mobile = phone }, cancel);
        await page.SendAsync(CdpCommands.SetMedia, new { features = new[] { new { name = "prefers-color-scheme", value = how.Dark == true ? "dark" : "light" } } }, cancel);
        if (how.Language is { } spoken)
        {
            await page.SendAsync(CdpCommands.SetLocale, new { locale = spoken }, cancel);
        }
        await page.SendAsync(CdpCommands.PageNavigate, new { url = next.Address.AbsoluteUri }, cancel);
        await loaded.Task.WaitAsync(cancel);
        // Its fonts in, then a frame drawn with them.
        await ToldAsync(page, "document.fonts.ready.then(() => new Promise(drawn => requestAnimationFrame(() => requestAnimationFrame(() => drawn('')))))", cancel);
        string told = await ToldAsync(page, $"({Script.Value})({JsonSerializer.Serialize(await BackgroundWork.Run(() => Marked(html), cancel))}, '{Mark}', {MostElements})", cancel);
        ToldPage shown = JsonSerializer.Deserialize<ToldPage>(told, JsonSerializerOptions.Web) ?? throw new JsonException();
        double whole = Math.Max(width, shown.Width);
        // A phone shows all of a page wider than itself, shrunk; a window scrolls across it.
        double across = phone ? whole : width;
        double down = height * across / width;
        double tall = Math.Min(Highest, Math.Max(down, shown.Height));
        JsonElement picture = await page.SendAsync(CdpCommands.CaptureScreenshot,
            new { format = "png", captureBeyondViewport = true, clip = new { x = 0, y = 0, width = across, height = tall, scale = ShownPixels.Fitting(across, tall, how.Scale) } }, cancel);
        SkiaSharp.SKBitmap drawn = await BackgroundWork.Run(() => SkiaSharp.SKBitmap.Decode(Convert.FromBase64String(JsonMembers.Text(picture, "data") ?? string.Empty)), cancel);
        (IReadOnlyList<ShownPart> parts, IReadOnlyList<string> unread) = Parts(shown.Parts, new LookBox(0, 0, across, tall));
        if (whole > width + 1)
        {
            Note(phone ? $"A phone {ShownFacts.Number(width)} wide lays it out {ShownFacts.Number(whole)} wide and shrinks it: it names no viewport, or is wider than it"
                : $"It is {ShownFacts.Number(whole)} wide in a window of {ShownFacts.Number(width)}, so it scrolls across");
        }
        lock (notes)
        {
            return new ShownPicture(file)
            {
                Pixels = new ShownPixels(drawn, drawn.Width / across),
                Width = across,
                Height = tall,
                Opens = tall > down * 1.25 ? new LookBox(0, 0, across, down) : null,
                Checked = true,
                Parts = parts,
                Mistakes = unread,
                Notes = [.. notes.Distinct()],
            };
        }
    }

    /// <summary>An expression's answer, a text, once what it promises has come.</summary>
    private static async Task<string> ToldAsync(CdpConnection page, string expression, CancellationToken cancel)
    {
        JsonElement answer = await page.SendAsync(CdpCommands.Evaluate, new { expression, awaitPromise = true, returnByValue = true }, cancel);
        return JsonMembers.Text(JsonMembers.Object(answer, "result"), "value") ?? throw new CdpException(CdpCommands.Evaluate, "the page answered nothing");
    }

    /// <summary>What the browser says of the page, on the conversation's own thread: a request is answered, a dialog of its
    /// scripts let go unanswered, its load told.</summary>
    private async Task Heard(CdpConnection page, string method, JsonElement said)
    {
        switch (method)
        {
            case CdpEvents.FrameNavigated when JsonMembers.Object(said, "frame") is { } frame && JsonMembers.Text(frame, "url") == served?.Address.AbsoluteUri:
                arrived = true;
                break;
            // A page whose script goes elsewhere as it loads, kept here, stops loading and never says that it loaded.
            case CdpEvents.LoadFired when arrived:
            case CdpEvents.StoppedLoading when arrived && JsonMembers.Text(said, "frameId") == running?.Frame:
                loaded.TrySetResult();
                break;
            case CdpEvents.DialogOpening:
                Note($"Its script asked a person something, which was let go: {TextCuts.To(JsonMembers.Text(said, "message") ?? string.Empty, 100)}");
                await page.SendAsync(CdpCommands.HandleDialog, new { accept = false });
                break;
            case CdpEvents.ExceptionThrown:
                Note($"Its script threw: {TextCuts.To(ThrownIn(said), 200)}");
                break;
            case CdpEvents.RequestPaused:
                await AnswerAsync(page, said);
                break;
        }
    }

    private static string ThrownIn(JsonElement said) =>
        JsonMembers.Object(said, "exceptionDetails") is { } details ? JsonMembers.Text(JsonMembers.Object(details, "exception"), "description") ?? JsonMembers.Text(details, "text") ?? string.Empty : string.Empty;

    /// <summary>A request answered: the page and its folder's files as the preview serves them, the web's let on, and the
    /// page itself kept from going anywhere else.</summary>
    private async Task AnswerAsync(CdpConnection page, JsonElement said)
    {
        if (JsonMembers.Text(said, "requestId") is not { } id || JsonMembers.Text(JsonMembers.Object(said, "request"), "url") is not { } url)
        {
            return;
        }
        if (served is not { } from || !Uri.TryCreate(url, UriKind.Absolute, out Uri? asked) || asked.Scheme is not ("http" or "https"))
        {
            await page.SendAsync(CdpCommands.FailRequest, new { requestId = id, errorReason = Blocked });
            return;
        }
        if (JsonMembers.Text(said, "resourceType") == "Document" && JsonMembers.Text(said, "frameId") == running?.Frame && asked != from.Address)
        {
            Note($"It would have gone to {url}, and was kept");
            // No content leaves the browser on the page it shows, where a failure puts an error's page of its own there.
            await page.SendAsync(CdpCommands.FulfillRequest, new { requestId = id, responseCode = 204 });
            return;
        }
        if (string.Equals(asked.Host, ServedPage.Host, StringComparison.OrdinalIgnoreCase))
        {
            PageAnswer answer = from.Answer(asked);
            // A browser asks every host for its tab's icon by itself.
            if (answer.Status == PageAnswer.Missing.Status && asked.AbsolutePath != "/favicon.ico")
            {
                Note($"It asks for {Uri.UnescapeDataString(asked.AbsolutePath).TrimStart('/')}, which is not there");
            }
            using MemoryStream body = new();
            try
            {
                using Stream? content = answer.Open();
                content?.CopyTo(body);
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                Note($"It asks for {Uri.UnescapeDataString(asked.AbsolutePath).TrimStart('/')}, which can't be read");
                await page.SendAsync(CdpCommands.FailRequest, new { requestId = id, errorReason = Blocked });
                return;
            }
            object[] headers = [.. answer.Headers.Split("\r\n").Select(h => h.Split(": ", 2)).Select(h => new { name = h[0], value = h[1] })];
            await page.SendAsync(CdpCommands.FulfillRequest, new { requestId = id, responseCode = answer.Status, responseHeaders = headers, body = Convert.ToBase64String(body.ToArray()) });
            return;
        }
        await page.SendAsync(CdpCommands.ContinueRequest, new { requestId = id });
    }

    private void Note(string said)
    {
        lock (notes)
        {
            notes.Add(said);
        }
    }

    /// <summary>A page told by its text alone, where no browser draws it here and <paramref name="why"/>: its elements in their
    /// order, with their lines and what stands between their tags.</summary>
    [VerbatimWords(ShownViews.AgentsWords)]
    public static ShownPicture OfText(string file, string html, string why)
    {
        PageFile read = PageFile.Read(html);
        LineStarts lines = new(html);
        List<ShownPart> parts = [];
        Dictionary<PageTag, int> placed = [];
        PageTag[] tags = [.. read.Tags.OrderBy(t => t.Start)];
        for (int i = 0; i < tags.Length && parts.Count < MostElements; i++)
        {
            PageTag tag = tags[i];
            string between = html[tag.End..(i + 1 < tags.Length ? tags[i + 1].Start : html.Length)];
            string words = string.Join(' ', (between.IndexOf('<') is var ends and >= 0 ? between[..ends] : between).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            string? id = tag.Attributes.FirstOrDefault(a => a.Name.Equals("id", StringComparison.OrdinalIgnoreCase))?.Value;
            placed[tag] = parts.Count;
            parts.Add(new ShownPart(tag.Name.ToLowerInvariant(), new LookBox(0, 0, 0, 0))
            {
                Name = id is { Length: > 0 } ? id : null,
                Line = lines.LineOf(tag.Start) + 1,
                Text = words.Length > 0 && !tag.Name.Equals("script", StringComparison.OrdinalIgnoreCase) && !tag.Name.Equals("style", StringComparison.OrdinalIgnoreCase) ? System.Net.WebUtility.HtmlDecode(words) : null,
                Holder = tag.Parent is { } holder && placed.TryGetValue(holder, out int at) ? at : null,
            });
        }
        return new ShownPicture(file) { Parts = parts, Notes = [$"No picture and no places: {why.TrimEnd('.')}"] };
    }

    /// <summary>The text with each start tag's line on the tag, for the script to match the page's elements with.</summary>
    internal static string Marked(string html)
    {
        PageFile read = PageFile.Read(html);
        LineStarts lines = new(html);
        StringBuilder marked = new(html.Length + (read.Tags.Count * 32));
        int from = 0;
        foreach (PageTag tag in read.Tags.Where(t => t.Ended).OrderBy(t => t.Start))
        {
            marked.Append(html, from, tag.NameEnd - from).Append(CultureInfo.InvariantCulture, $" {Mark}=\"{lines.LineOf(tag.Start) + 1}\"");
            from = tag.NameEnd;
        }
        return marked.Append(html, from, html.Length - from).ToString();
    }

    /// <summary>The elements told as the picture's parts, and the images that could not be read.</summary>
    [VerbatimWords(ShownViews.AgentsWords)]
    private static (IReadOnlyList<ShownPart> Parts, IReadOnlyList<string> Unread) Parts(IReadOnlyList<ToldElement> told, LookBox whole)
    {
        List<ShownPart> parts = [];
        List<LookHolder> holders = [];
        List<string> unread = [];
        foreach (ToldElement one in told)
        {
            // Told a holder before what it holds; a page may have changed what its script answers with.
            int? holder = one.Holder is { } held && held >= 0 && held < parts.Count ? held : null;
            (LookBox? seen, LookBox? inView) = LookRoom.Of(one.Box, Around(holder, parts, holders, whole));
            parts.Add(new ShownPart(one.Classes.Length > 0 && one.Id.Length == 0 ? $"{one.Tag}.{one.Classes}" : one.Tag, one.Box)
            {
                Name = one.Id.Length > 0 ? one.Id : null,
                Line = one.Line,
                Text = one.Said.Length > 0 ? one.Said : null,
                Holder = holder,
                Look = new ElementLook
                {
                    Seen = seen,
                    InView = inView,
                    Disabled = one.Disabled ? true : null,
                    Used = one.Used ? true : null,
                    Words = one.Words is { } at && one.Said.Length > 0 ? [new LookWords(one.Said, at, one.Size) { Bold = one.Bold ? true : null, AsksWidth = one.Wide }] : null,
                },
            });
            holders.Add(new LookHolder(one.Box, one.Clips, one.Across, one.Along));
            if (one.Unread is { } source)
            {
                unread.Add($"{(one.Line is { } line ? $"Line {Numbers.Said(line)}: " : string.Empty)}the image {source} could not be read");
            }
        }
        return (parts, unread);
    }

    private static IEnumerable<LookHolder> Around(int? holder, List<ShownPart> parts, List<LookHolder> holders, LookBox whole)
    {
        for (int? at = holder; at is { } around; at = parts[around].Holder)
        {
            yield return holders[around];
        }
        yield return new LookHolder(whole, Clips: true);
    }

    public void Dispose()
    {
        if (running is { } browsing)
        {
            running = null;
            IdeErrors.Observe(browsing.DisposeAsync().AsTask());
        }
    }

    /// <summary>What ShownHtml.js tells of a page: its size, and its elements in their order.</summary>
    private sealed record ToldPage(double Width, double Height, IReadOnlyList<ToldElement> Parts);

    /// <summary>An element as ShownHtml.js tells it: its tag, id, classes and line, the one it stands in by its place in the
    /// list, its box, its own words with their box and size, the width they ask for where less is given, whether it clips
    /// what it holds and which ways it scrolls, and the image it could not read.</summary>
    private sealed record ToldElement(string Tag, string Id, string Classes, int? Line, int? Holder, LookBox Box, string Said, LookBox? Words, double Size, bool Bold, double? Wide,
        bool Clips, bool Across, bool Along, bool Disabled, bool Used, string? Unread);
}
