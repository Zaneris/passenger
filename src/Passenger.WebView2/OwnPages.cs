using Passenger.WebPages;

namespace Microsoft.Web.WebView2.Core;

/// <summary>Pages that the program answers for itself: those of a folder it gave a name on the web, and those it answers as they are asked for (WebResourceRequested). The system's web view lets
/// nobody answer for https, so such a page has a scheme of its own there, and the program knows it by https.</summary>
public partial class CoreWebView2
{
    private readonly RequestFilters filters = new();
    private readonly OwnCookies cookies;

    /// <summary>The page that the program answered before the web view went there, which asks for it next.</summary>
    private (Uri Address, WebAnswer Answer)? ready;

    /// <summary>The pages that the program left to the web and that are on their way there.</summary>
    private readonly HashSet<string> left = [];

    /// <summary>Whether a frame of the page that is there went to another host's.</summary>
    private bool hasOthers;

    /// <summary>The program's pages on their way into a frame of another site's page: they come without their cookies (SameSite=Lax).</summary>
    private readonly HashSet<string> framed = [];

    /// <summary>The page that only sends on to another address, by its own as the web view has it: the program is told nothing of it.</summary>
    private string? passes;

    /// <summary>Whether that is the page that is there.</summary>
    private bool isPassing;

    /// <summary>Whose page the program answered last.</summary>
    private string? answers;

    public event EventHandler<CoreWebView2WebResourceRequestedEventArgs>? WebResourceRequested;

    public void AddWebResourceRequestedFilter(string uri, CoreWebView2WebResourceContext ResourceContext)
    {
        filters.Add(uri, ResourceContext);
        Begins();
        TellOfOwn();
    }

    public void AddWebResourceRequestedFilter(string uri, CoreWebView2WebResourceContext ResourceContext, CoreWebView2WebResourceRequestSourceKinds RequestSourceKinds) => AddWebResourceRequestedFilter(uri, ResourceContext);

    public void RemoveWebResourceRequestedFilter(string uri, CoreWebView2WebResourceContext ResourceContext)
    {
        filters.Remove(uri, ResourceContext);
        Begins();
    }

    public void RemoveWebResourceRequestedFilter(string uri, CoreWebView2WebResourceContext ResourceContext, CoreWebView2WebResourceRequestSourceKinds RequestSourceKinds) => RemoveWebResourceRequestedFilter(uri, ResourceContext);

    private static void TellOfOwn() => Lacking.Tell("""
        a web page the program answers for itself (WebView2's WebResourceRequested and SetVirtualHostNameToFolderMapping) has "passenger-https:" as its scheme: its scripts read that in location, and what an element names by its whole address, https and all, comes from the web. What a page from the web itself asks for isn't told to the program
        """);

    public void NavigateWithWebResourceRequest(CoreWebView2WebResourceRequest Request)
    {
        Uri to = Addressed(Request.Uri);
        Leave(Shown(to), CoreWebView2NavigationKind.NewDocument, byPerson: true, _ => Open(to, Request));
    }

    /// <summary>Goes to a page the program was asked about: by what the program answers for it, or else to the web.</summary>
    private void Open(Uri to, CoreWebView2WebResourceRequest? with = null)
    {
        string uri = OwnAddress.WithoutPlace(to);
        if (OwnAddress.IsWeb(to) && hosts.Has(to))
        {
            page?.Go(OwnAddress.Of(to));
            return;
        }
        if (!OwnAddress.IsWeb(to) || !filters.Has(uri, CoreWebView2WebResourceContext.Document))
        {
            Go(with is { Method: not "GET" } or { Headers.Held.All.Count: > 0 });
            return;
        }
        CoreWebView2WebResourceRequest request = with ?? new(uri, "GET", null, new HeaderList());
        Carry(request);
        Trip asks = waits = trip;
        Ask(request, CoreWebView2WebResourceContext.Document, given =>
        {
            if (!ReferenceEquals(asks, waits))
            {
                return;
            }
            waits = null;
            WebAnswer? answer = given is null ? null : Taken(given, to, isTaken: true);
            if (answer is null)
            {
                Go(with is not null || request.IsChanged);
            }
            else if (OwnAddress.LedOn(answer, to) is { } on)
            {
                if (IsLedTooFar())
                {
                    FailLed(to, answer.Status);
                }
                else if (Starts(Shown(on), CoreWebView2NavigationKind.NewDocument, byPerson: true))
                {
                    Open(on);
                }
            }
            else
            {
                ready = (OwnAddress.Of(to), answer);
                answers = to.Authority;
                page?.Go(OwnAddress.Of(to));
            }
        });

        void Go(bool isMore)
        {
            if (isMore)
            {
                Lacking.Tell("a page of the web is asked for by its address alone on this system: the headers, the method and the content a program gives with it go nowhere");
            }
            page?.Go(to);
        }
    }

    /// <summary>The page on its way that the program hasn't answered yet; null for none.</summary>
    private Trip? waits;

    /// <summary>Leaves such a page, whose answer goes nowhere when it comes: there is nothing else on its way the web view doesn't know of.</summary>
    private void LeaveWaiting()
    {
        if (waits is { } left)
        {
            (waits, left.Stands) = (null, Stage.Whole);
            NavigationCompleted?.Invoke(this, new CoreWebView2NavigationCompletedEventArgs(left.Id, isThere: false, CoreWebView2WebErrorStatus.ConnectionAborted, http: 0));
        }
    }

    /// <summary>How often the page on its way was sent on to another address since the last one came.</summary>
    private int led;

    /// <summary>Counts one more: pages that send on to each other would go on without end, and Edge starts twenty and no more.</summary>
    private bool IsLedTooFar() => ++led >= MostLed;

    private const int MostLed = 20;

    /// <summary>Gives the page on its way up: the web view goes to where it was led last, and is answered nothing there.</summary>
    private void FailLed(Uri to, int status)
    {
        (led, trip.Fails, trip.Status) = (0, CoreWebView2WebErrorStatus.RedirectFailed, status);
        page?.Go(OwnAddress.Of(to));
    }

    /// <summary>Whether a page's link leads from the web to what the program may answer for itself: it is asked, and the web view goes there by its answer.</summary>
    private bool IsLeftToProgram(Uri address)
    {
        bool isLeft = IsPrograms(address);
        if (isLeft)
        {
            page?.Later(() => Open(address));
        }
        return isLeft;
    }

    /// <summary>Whether the program may answer for an address of the web's; not for one it has just left to it.</summary>
    private bool IsPrograms(Uri address) => OwnAddress.IsWeb(address) && !left.Remove(OwnAddress.WithoutPlace(address)) && (hosts.Has(address) || filters.Hosts.Append(answers).Contains(address.Authority, StringComparer.OrdinalIgnoreCase));

    /// <summary>The same for a frame, which the page sends there by the scheme then: WebView2 has events of their own for frames, which nobody answers here.</summary>
    private bool MayFrameGo(Uri address)
    {
        bool isLeft = IsPrograms(address);
        Uri known = OwnAddress.Known(address), around = new(Source);
        hasOthers |= address.Scheme != "about" && !(isOwn && OwnAddress.SiteOf(known) == OwnAddress.SiteOf(around));
        if (known != address && !OwnAddress.IsNear(known, around))
        {
            framed.Add(OwnAddress.WithoutPlace(known));
        }
        if (isLeft)
        {
            page?.Later(() => page?.Run(PageScript.Framing(address)));
        }
        return !isLeft;
    }

    private void Ask(CoreWebView2WebResourceRequest request, CoreWebView2WebResourceContext context, Action<WebAnswer?> then)
    {
        CoreWebView2WebResourceRequestedEventArgs told = new(request, context);
        WebResourceRequested?.Invoke(this, told);
        told.Tell(given => then(given is null ? null : new WebAnswer(given.StatusCode, given.ReasonPhrase, given.Headers.Held.All, given.Content)));
    }

    /// <summary>The same where a filter wants to hear of it; one that no filter does is left to the web.</summary>
    private void AskProgram(CoreWebView2WebResourceRequest request, CoreWebView2WebResourceContext context, Action<WebAnswer?> then)
    {
        if (filters.Has(request.Uri, context))
        {
            Ask(request, context, then);
        }
        else
        {
            then(null);
        }
    }

    /// <summary>Gives a request the cookies that go with it.</summary>
    private void Carry(CoreWebView2WebResourceRequest request)
    {
        const string Header = "Cookie";
        if (!request.Headers.Contains(Header) && cookies.Of(new Uri(request.Uri), forScript: false) is { Length: > 0 } held)
        {
            request.Headers.Held.Add(Header, held);
        }
    }

    /// <summary>Takes the cookies an answer sets, which the page is not told of.</summary>
    private WebAnswer Taken(WebAnswer answer, Uri from, bool isTaken)
    {
        foreach (string line in isTaken ? answer.Headers.Where(IsSet).Select(each => each.Value) : [])
        {
            cookies.Set(from, line, byScript: false);
        }
        return answer with { Headers = [.. answer.Headers.Where(each => !IsSet(each))] };

        static bool IsSet(KeyValuePair<string, string> header) => string.Equals(header.Key, "Set-Cookie", StringComparison.OrdinalIgnoreCase);
    }

    string? IWebPageHeard.Asked(string kind, string value, Uri from)
    {
        if (kind is not (PageScript.Cookies or PageScript.Cookie))
        {
            return null;
        }
        Uri page = OwnAddress.Known(from);
        // A page of the web's has its cookies from the web view.
        if (page == from)
        {
            return string.Empty;
        }
        if (kind == PageScript.Cookies)
        {
            return cookies.Of(page, forScript: true);
        }
        cookies.Set(page, value, byScript: true);
        return string.Empty;
    }

    Task<WebAnswer?> IWebPageHeard.AnswerAsync(WebAsked asked)
    {
        TaskCompletionSource<Task<WebAnswer?>> told = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Answer(asked, told);
        return told.Task.Unwrap();
    }

    /// <summary>Answers a part of a page, or the page: from a folder, by the program, or else by the web, which is asked as a browser would ask it for whoever asks.</summary>
    /// <param name="steps">How often it was sent on so far.</param>
    private void Answer(WebAsked asked, TaskCompletionSource<Task<WebAnswer?>> told, int steps = 0)
    {
        const int NoContent = 204;
        Uri address = OwnAddress.Known(asked.Address);
        CoreWebView2WebResourceContext context = PageScript.ContextOf(asked);
        bool isPage = context == CoreWebView2WebResourceContext.Document;
        if (isPage && trip is { Stands: Stage.Asked, Fails: not CoreWebView2WebErrorStatus.Unknown })
        {
            End(null);
            return;
        }
        if (WebItself.IsQuestion(asked))
        {
            // The web view's own before what a page asks of another host: that one is asked below, once the request itself comes.
            End(new WebAnswer(NoContent, "No Content", [new("Access-Control-Allow-Origin", "*"), new("Access-Control-Allow-Headers", "*"), new("Access-Control-Allow-Methods", "*")], null));
            return;
        }
        Asker asker = Asker.Of(asked, isOwn ? OwnAddress.SiteOf(new Uri(Source)) : null);
        bool isSame = asker.IsAt(address), isSafe = asked.Method is "GET" or "HEAD";
        if (hosts.Has(address))
        {
            End(hosts.Answer(address, asked.Header("Range"), isSame || isPage));
            return;
        }
        if (isPage && ready is var (of, answered) && OwnAddress.WithoutPlace(of) == OwnAddress.WithoutPlace(asked.Address))
        {
            ready = null;
            Tell(answered);
            return;
        }
        HeaderList headers = HeaderList.Of(asked.Headers.Where(each => !PageScript.IsMark(each.Key)).Select(each => KeyValuePair.Create(each.Key, OwnAddress.Known(each.Value))));
        if (!isSafe && !headers.Has(Asker.Header) && asker.Site is { } site)
        {
            headers.Add(Asker.Header, site);
        }
        CoreWebView2WebResourceRequest request = new(OwnAddress.WithoutPlace(address), asked.Method, asked.Sent is { Length: > 0 } sent ? new MemoryStream(sent) : null, headers);
        // As a cookie is by itself (SameSite=Lax); WebKitGTK says not who asks for a picture: the page, unless a frame in it is another host's.
        bool isCarried = isPage ? !framed.Remove(request.Uri) && (isSafe || isSame) : isSame && (asker.IsKnown || !hasOthers) && !PageScript.IsBare(asked);
        if (isCarried)
        {
            Carry(request);
        }
        if (!isSame && WebItself.QuestionBefore(request, asker.Site ?? Asker.Nobody) is { } question)
        {
            // Before any but the plainest request a page's browser asks whoever it goes to, the program or the web, whether it may.
            AskProgram(question, context, given =>
            {
                if (given is null && asker.IsOwn)
                {
                    told.SetResult(OnceAnsweredAsync(question, (leave, into) => Go(leave, into)));
                }
                else if (given is null)
                {
                    End(PageScript.LeftTo(asked));
                }
                else
                {
                    Go(given, told);
                }
            });
            return;
        }
        Send(told);

        void Go(WebAnswer leave, TaskCompletionSource<Task<WebAnswer?>> into)
        {
            if (WebItself.Allows(leave, request, asker.Site ?? Asker.Nobody))
            {
                Send(into);
            }
            else
            {
                End(null, into);
            }
        }

        void Send(TaskCompletionSource<Task<WebAnswer?>> into) => AskProgram(request, context, given =>
        {
            if (given is null)
            {
                ByWeb(into);
            }
            else
            {
                Take(Taken(given, address, isCarried), into);
            }
        });

        void End(WebAnswer? answer, TaskCompletionSource<Task<WebAnswer?>>? into = null) => (into ?? told).SetResult(Task.FromResult(answer));

        void Tell(WebAnswer answer, TaskCompletionSource<Task<WebAnswer?>>? into = null)
        {
            if (isPage && string.Equals(WithoutPlace(trip.Uri), OwnAddress.WithoutPlace(address), StringComparison.Ordinal))
            {
                trip.Status = answer.Status;
            }
            passes = isPage && passes == OwnAddress.WithoutPlace(asked.Address) ? null : passes;
            End(PageScript.Said(OwnAddress.Read(answer), asked, address), into);
        }

        void PassOn(Uri on, TaskCompletionSource<Task<WebAnswer?>> into)
        {
            passes = OwnAddress.WithoutPlace(asked.Address);
            End(PageScript.SendingTo(on), into);
        }

        void Take(WebAnswer answer, TaskCompletionSource<Task<WebAnswer?>> into)
        {
            if (OwnAddress.LedOn(answer, address) is not { } on)
            {
                // What a script was led to on another host it reads by that one's leave alone; the web view looks at that only for where the script asked first.
                bool mayRead = steps == 0 || !PageScript.IsFetched(asked) || asker.MayRead(answer, address);
                if (mayRead)
                {
                    Tell(answer, into);
                }
                else
                {
                    End(null, into);
                }
            }
            else if (isPage)
            {
                // The page goes there itself: shown for this address, it would be another host's in this one's name.
                if (IsLedTooFar())
                {
                    (led, trip.Fails, trip.Status) = (0, CoreWebView2WebErrorStatus.RedirectFailed, answer.Status);
                    End(null, into);
                }
                else
                {
                    PassOn(on, into);
                }
            }
            else if (steps < MostLed && OwnAddress.IsWeb(on))
            {
                bool isAnew = answer.Status == 303 || (answer.Status is 301 or 302 && asked.Method == "POST");
                IReadOnlyList<KeyValuePair<string, string>> with = PageScript.LedOn(asked.Headers, OwnAddress.SiteOf(on) == OwnAddress.SiteOf(address) ? null : asker);
                Answer(asked with { Method = isAnew ? "GET" : asked.Method, Address = OwnAddress.Of(on), Sent = isAnew ? null : asked.Sent, Headers = with }, into, steps + 1);
            }
            else
            {
                End(null, into);
            }
        }

        void ByWeb(TaskCompletionSource<Task<WebAnswer?>> into)
        {
            if (isPage && isSafe)
            {
                // A page of the web's has an address of its own there, and is nothing of the program's.
                left.Add(OwnAddress.WithoutPlace(address));
                PassOn(address, into);
            }
            else if (!asker.IsOwn)
            {
                End(PageScript.LeftTo(asked), into);
            }
            else
            {
                into.SetResult(OnceAnsweredAsync(request, (answer, rest) => Take(Taken(answer, address, isCarried), rest)));
            }
        }

        async Task<WebAnswer?> OnceAnsweredAsync(CoreWebView2WebResourceRequest asks, Action<WebAnswer, TaskCompletionSource<Task<WebAnswer?>>> then)
        {
            WebAnswer? answer = await WebItself.AnswerAsync(asks).ConfigureAwait(false);
            if (answer is null || page is not { } there)
            {
                return null;
            }
            TaskCompletionSource<Task<WebAnswer?>> rest = new(TaskCreationOptions.RunContinuationsAsynchronously);
            there.Later(() => then(answer, rest));
            return await rest.Task.Unwrap().ConfigureAwait(false);
        }
    }
}
