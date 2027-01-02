using System.Globalization;
using Passenger.App.Endpoints;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>Going between a web route and the .http requests that call it, from the window's routes: Go to Declaration from
/// a request to its route, Find Usages from a route to its requests. Completion between an .http file's braces offers its
/// requests by name, its variables and its environments' (never their values), and a request variable's parts in turn:
/// <c>response</c> or <c>request</c>, <c>body</c> or <c>headers</c>, then the headers and top members its request's last
/// exchange had.</summary>
internal sealed class HttpAssist(AssistContext context, CodeNavigation navigation, CodeCompletion completion) : LanguageAssist
{
    /// <summary>The characters beyond a name's that narrow a list of names rather than close it.</summary>
    private const string NameCharacters = "-_$";

    /// <summary>The characters beyond a name's that narrow a list of a body's paths.</summary>
    private const string PathCharacters = "-_$*.[]'\"/@";

    /// <summary>What an item of the list says on its card, and whether choosing it goes on to the reference's next part.</summary>
    private sealed record Offered(Words? Said, bool GoesOn);

    private readonly DescribedItems<Offered> described = new(completion);

    /// <summary>The routes the request on a line (the editor's, from zero) of an .http file calls.</summary>
    public Func<string, int, IReadOnlyList<LspLocation>>? HttpRouteTargets { get; set; }

    /// <summary>The .http requests that call the route a file declares at an offset, found off the window's thread, with the
    /// route's words; null where it declares none.</summary>
    public Func<string, int, (string Title, Task<IReadOnlyList<LspLocation>> Requests)?>? RouteCallers { get; set; }

    /// <summary>The last exchange of each named request of an .http file the session sent, by name.</summary>
    public Func<string, IReadOnlyDictionary<string, SentExchange>>? SentOf { get; set; }

    /// <summary>The open folder, up to which an .http file's environment files are looked for.</summary>
    public Func<string?>? Folder { get; set; }

    /// <summary>Whether the file shown is an .http or .rest file, whose requests go to their routes.</summary>
    public bool IsHttpFile(OpenDocument? file) => file is not null && HttpRouteTargets is not null && HttpFile.Is(file.Path);

    public override Task<Action?> DefinitionAsync(int offset) => Task.FromResult(HttpGoTo(offset));

    public override Task<Declared?> DeclaredAsync(OpenDocument document, int offset) => Task.FromResult(RoutesOf(document, offset));

    public override Task<bool> UsagesAsync(int offset, bool inPopup) => RouteUsagesAsync(offset, inPopup);

    public override bool Typed(string text)
    {
        if (context.Editors.Active is not { } shown || !HttpFile.Is(shown.Path) || ReferenceAt(context.Editor.Document.Snapshot, context.Caret) is not { } at)
        {
            return false;
        }
        char last = text[^1];
        // Opened by the second brace, by the dot that ends a part, or by a name's first character after the braces.
        if (last is '{' or '.' || (at.Typed.Length == 1 && !char.IsWhiteSpace(last)))
        {
            IdeErrors.Observe(completion.Start(null));
        }
        return true;
    }

    public override async Task<bool> CompleteAsync(string? trigger, bool incomplete)
    {
        if (context.Editors.Active is not { } shown || !HttpFile.Is(shown.Path) || ReferenceAt(shown.Text.Snapshot, context.Caret) is not { } at)
        {
            return false;
        }
        CancellationTokenSource cancel = completion.Asking();
        TextSnapshot asked = shown.Text.Snapshot;
        string path = shown.Path;
        string text = asked.ToString();
        string? folder = Folder?.Invoke();
        IReadOnlyDictionary<string, SentExchange> sent = SentOf?.Invoke(path) ?? FileRequests.None.Sent;
        // Off the window's thread: the environments' names are read from their files.
        (int from, List<(CompletionItem Item, Offered Said)> items, string characters) = await BackgroundWork.Run(
            () => ItemsFor(at.Typed, HttpFile.Parse(path, text), HttpVariables.EnvironmentNames(path, folder), sent), cancel.Token);
        if (await OvertakenAsync(context, shown, asked, cancel, trigger, incomplete) is { } answered)
        {
            return answered;
        }
        described.Show(items, listed => new CodeCompletion.Completion(listed, at.Start + from, [], false) { Own = this, WordCharacters = characters });
        return true;
    }

    /// <summary>A part written over the rest of the part the caret is in: one that goes on followed by its dot and the list
    /// of the next part, the last followed by the closing braces the text lacks there.</summary>
    public override void Commit(CompletionItem item, int start)
    {
        bool goesOn = described.TryGet(item, out Offered? offered) && offered.GoesOn;
        TextSnapshot text = context.Editor.Document.Snapshot;
        int end = context.Caret;
        while (end < text.Length && text[end] is not ('}' or '\n' or '\r' or ' ' or '\t') && !(goesOn && text[end] == '.'))
        {
            end++;
        }
        int closed = end < text.Length && text[end] == '}' ? end + 1 < text.Length && text[end + 1] == '}' ? 2 : 1 : 0;
        string after = goesOn ? end < text.Length && text[end] == '.' ? string.Empty : "." : "}}"[closed..];
        WriteOver(context, completion, new TextRange(start, end - start), item.Label + after, snippet: false, reopen: goesOn);
    }

    public override Words? Describe(CompletionItem item) => described.TryGet(item, out Offered? offered) ? offered.Said : null;

    /// <summary>What completes a reference written so far between braces: where in it the part being written begins, the
    /// items for that part, and the characters that narrow them. First the file's requests by name and the variables it
    /// and its environments set; after a request's name and dot, <c>response</c> or <c>request</c>; then <c>body</c> or
    /// <c>headers</c>; then the headers its last exchange had, or the whole body and its last body's top members.</summary>
    private static (int From, List<(CompletionItem Item, Offered Said)> Items, string Characters) ItemsFor(string typed, HttpFile file,
        IReadOnlyList<string> environment, IReadOnlyDictionary<string, SentExchange> sent)
    {
        List<(CompletionItem Item, Offered Said)> items = [];
        EndpointRequest[] named = [.. file.Requests.Where(r => r.Name.Length > 0).DistinctBy(r => r.Name, StringComparer.Ordinal)];
        string? request = named.Select(r => r.Name).Where(n => typed.StartsWith(n + ".", StringComparison.Ordinal)).MaxBy(n => n.Length);
        if (request is null)
        {
            foreach (EndpointRequest each in named)
            {
                Add(each.Name, CompletionItemKind.Reference, Words.Code($"{each.Method} {each.Url}"), EndpointWords.CompletesRequest(Words.Code(each.Name)), goesOn: true);
            }
            foreach (string variable in file.Variables.Keys)
            {
                Add(variable, CompletionItemKind.Variable, null, EndpointWords.CompletesFileVariable, goesOn: false);
            }
            foreach (string variable in environment.Where(v => !file.Variables.ContainsKey(v)))
            {
                Add(variable, CompletionItemKind.Variable, null, EndpointWords.CompletesEnvironmentVariable(Words.Code(HttpVariables.PublicFile)), goesOn: false);
            }
            return (0, items, NameCharacters);
        }
        int from = request.Length + 1;
        string[] parts = typed[from..].Split('.', 3);
        if (parts.Length == 1)
        {
            Add("response", CompletionItemKind.Keyword, null, EndpointWords.CompletesAnswer, goesOn: true);
            Add("request", CompletionItemKind.Keyword, null, EndpointWords.CompletesSent, goesOn: true);
            return (from, items, NameCharacters);
        }
        from += parts[0].Length + 1;
        if (parts[0] is not ("response" or "request"))
        {
            return (from, items, NameCharacters);
        }
        if (parts.Length == 2)
        {
            Add("body", CompletionItemKind.Keyword, null, EndpointWords.CompletesBody, goesOn: true);
            Add("headers", CompletionItemKind.Keyword, null, EndpointWords.CompletesHeaders, goesOn: true);
            return (from, items, NameCharacters);
        }
        from += parts[1].Length + 1;
        bool answer = parts[0] == "response";
        SentExchange? exchange = sent.GetValueOrDefault(request);
        if (parts[1] == "headers")
        {
            IEnumerable<KeyValuePair<string, string>> headers = exchange is null ? [] : answer ? exchange.Response.Headers : exchange.Headers;
            foreach (string header in headers.Select(h => h.Key).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                Add(header, CompletionItemKind.Property, null, null, goesOn: false);
            }
            return (from, items, NameCharacters);
        }
        if (parts[1] == "body")
        {
            Add("*", CompletionItemKind.Value, null, EndpointWords.CompletesWholeBody, goesOn: false);
            foreach (string path in exchange is null ? [] : RequestVariables.TopPaths(answer ? exchange.Response.Body : exchange.Body))
            {
                Add(path, CompletionItemKind.Field, null, null, goesOn: false);
            }
        }
        return (from, items, PathCharacters);

        void Add(string label, CompletionItemKind kind, Words? detail, Words? said, bool goesOn) => items.Add((new CompletionItem
        {
            Label = label,
            Kind = kind,
            Said = detail,
            SortText = string.Create(CultureInfo.InvariantCulture, $"{items.Count:D4}"),
        }, new Offered(said, goesOn)));
    }

    /// <summary>Where a reference between braces begins before the caret on its line (after <c>{{</c> and any spaces), and
    /// what is written of it up to the caret; null where the caret is between no braces.</summary>
    private static (int Start, string Typed)? ReferenceAt(TextSnapshot text, int caret)
    {
        int lineStart = text.GetLineStart(text.GetLineFromOffset(caret));
        string before = text.GetText(lineStart, caret - lineStart);
        int open = before.LastIndexOf("{{", StringComparison.Ordinal);
        if (open < 0 || before.IndexOf("}}", open, StringComparison.Ordinal) >= 0)
        {
            return null;
        }
        int start = open + 2;
        while (start < before.Length && before[start] == ' ')
        {
            start++;
        }
        return (lineStart + start, before[start..]);
    }

    /// <summary>Go to Declaration in an .http file: the route the request at the caret calls.</summary>
    private Action? HttpGoTo(int offset) =>
        context.Editors.Active is { } shown && RoutesOf(shown, offset) is { } routes ? () => navigation.Go(routes, offset) : null;

    /// <summary>The routes the request at an offset of an .http file calls; null for any other file.</summary>
    private Declared? RoutesOf(OpenDocument document, int offset)
    {
        if (!IsHttpFile(document))
        {
            return null;
        }
        TextSnapshot text = document.Text.Snapshot;
        int line = text.GetPosition(Math.Min(offset, text.Length)).Line;
        return new Declared(HttpRouteTargets!(document.Path, line), AssistWords.NoRouteTakesRequest) { Title = AssistWords.Routes };
    }

    /// <summary>Find Usages on a route's declaration: the .http requests that call it.</summary>
    private async Task<bool> RouteUsagesAsync(int offset, bool inPopup)
    {
        if (context.Editors.Active is not { } shown || RouteCallers?.Invoke(shown.Path, offset) is not { } callers)
        {
            return false;
        }
        using AskedPlace asked = context.Asked(shown, offset);
        IReadOnlyList<LspLocation> requests = await callers.Requests;
        if (inPopup && context.Editors.Active != shown)
        {
            // Gone to another file meanwhile: its editor is no place for the popup.
            return true;
        }
        if (requests.Count == 0)
        {
            context.Say(AssistWords.NoRequestCalls(Words.Verbatim(callers.Title)));
        }
        else
        {
            context.ShowUsages(AssistWords.RequestsTo(Words.Verbatim(callers.Title)), requests, inPopup ? asked.Offset : null);
        }
        return true;
    }
}
