using Avalonia;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>One fix or refactoring offered at a place: its row in the list, whether it fixes a problem the file shows there
/// (an error, a warning, a suggestion or code marked unneeded that it answers for) rather than only offering a change, and
/// what choosing it does.</summary>
internal sealed record Offer(Choice Row, bool Fixes, Func<Task> Make)
{
    /// <summary>Stands at the list's end, after the fixes and refactorings and all that joins them, and opens no list alone:
    /// an offer to open a chooser (a colour's picker), or to have a warning said no more, neither of which fixes anything.</summary>
    public bool Last { get; init; }
}

/// <summary>What is offered at a place of a file, in its list's order under its title; <see cref="None"/> says there is
/// nothing, and <see cref="Unanswered"/> why a server that was asked gave no answer.</summary>
internal sealed record Offers(Words Title, IReadOnlyList<Offer> Listed, Words None)
{
    public LanguageServerFailed? Unanswered { get; init; }

    /// <summary>What joins the list after all it lists, once found: the next part of an answer a language server gives in
    /// parts (<see cref="LspDocument.CodeActionsInParts"/>), the last of which may take it many seconds; null for a list
    /// that is whole. It never fails: a part not answered, or asked for no more, joins nothing.</summary>
    public Task<Joining>? Later { get; init; }

    /// <summary>The list with what joins it, part by part, as far as the first part with which it is <paramref name="enough"/>.</summary>
    public async Task<Offers> ThroughAsync(Func<IReadOnlyList<Offer>, bool> enough)
    {
        (IReadOnlyList<Offer> listed, Task<Joining>? later) = (Listed, Later);
        while (later is not null && !enough(listed))
        {
            Joining joined = await later;
            (listed, later) = ([.. listed, .. joined.Listed], joined.Later);
        }
        return this with { Listed = listed, Later = later };
    }

    /// <summary>The list with all that joins it, once it has come.</summary>
    public Task<Offers> WholeAsync() => ThroughAsync(static _ => false);

    /// <summary>What the list says under its rows while what joins it later is worked out, where that is what needs the
    /// project compiled, as a load ends; null where the list waits for its first answers before it opens.</summary>
    public Words? Coming { get; init; }
}

/// <summary>What joins a list of offers after it was first answered, and what joins after that in its turn; null once no
/// more comes.</summary>
internal sealed record Joining(IReadOnlyList<Offer> Listed, Task<Joining>? Later)
{
    /// <summary>What the list offered before that is taken out as this comes: what an answer offered early, the server's
    /// own answer offers not.</summary>
    public IReadOnlyList<Offer> Gone { get; init; } = [];

    /// <summary>The project turned out to have compiled: the list no longer says more join once it compiles, once it shows a
    /// row.</summary>
    public bool Compiled { get; init; }

    /// <summary>What joins from two sources as one, each part as it comes, whichever first.</summary>
    public static async Task<Joining> MergedAsync(Task<Joining>? one, Task<Joining>? other)
    {
        if (one is null || other is null)
        {
            return await (one ?? other ?? Task.FromResult(new Joining([], null)));
        }
        Task<Joining> came = await Task.WhenAny(one, other);
        Joining joined = await came;
        Task<Joining> rest = came == one ? other : one;
        return joined with { Later = joined.Later is { } next ? MergedAsync(next, rest) : rest };
    }
}

/// <summary>A place whose offers are asked for (a caret, or a selection), and by what: the action whose work the one chosen
/// is, only some of the server's (<see cref="Only"/>, Generate's and Refactor This' under a title of their own), Passenger's
/// own refactorings among them, or the window itself with no one waiting (<see cref="Quietly"/>), which says nothing.</summary>
internal sealed record OffersAsked(OpenDocument File, Selection At)
{
    public string Action { get; init; } = AppActions.QuickFix;

    public Func<CodeAction, bool>? Only { get; init; }

    public Words? Title { get; init; }

    public Words? None { get; init; }

    public IReadOnlyList<OwnRefactoring> Refactorings { get; init; } = [];

    public bool Quietly { get; init; }

    /// <summary>The problems at the place itself alone, the line's others left out: a hover card's.</summary>
    public bool AtPlace { get; init; }

    /// <summary>A person waits for the list itself: where the file's project has yet to compile, as a load ends, it opens on
    /// what needs no compilation, and the rest joins it as it comes.</summary>
    public bool Waited { get; init; }

    public CancellationToken Cancel { get; init; }
}

/// <summary>What is offered at a place, found one way for all that shows it: Show Fixes and Refactorings' list, the mark at
/// the caret's line (<see cref="FixMarks"/>), a problem's card (<see cref="QuickInfo"/>), and an agent's code_fixes, which
/// takes the server's part of it.</summary>
internal sealed partial class CodeActions
{
    /// <summary>The most problems of the caret's line, nearest first, whose fixes are asked for beside those where it
    /// stands.</summary>
    private const int MostBeyond = 4;

    /// <summary>Where the next list asked for opens in place of the caret (the light bulb clicked), as a point of the editor
    /// whose line it opens under, and what is told once that list has closed, or none opened.</summary>
    public (Point At, Action Closed)? ListAt { get; set; }

    /// <summary>A list is asked for (true), or its answer has come (false): the window's own question meanwhile would have the
    /// server work out the same twice.</summary>
    public event EventHandler<bool>? Asking;

    /// <summary>The fixes and refactorings at the caret (those <paramref name="only"/> takes), listed under
    /// <paramref name="title"/>, the one chosen made as the work of the action <paramref name="id"/>, or
    /// <paramref name="none"/> said where there are none; in a C# file, Passenger's own <paramref name="refactorings"/>
    /// first, those the server's own actions make only where it offers them, and none of the server's actions one of them
    /// stands for.</summary>
    public Task ShowFixes(string id, Func<CodeAction, bool>? only = null, Words? title = null, IReadOnlyList<OwnRefactoring>? refactorings = null, Words? none = null)
    {
        OpenDocument? file = context.Editors.Active;
        ListAsked asked = new(id, file, file is null ? default : Editor.Selections.Primary, file?.Text.Snapshot);
        if (listAsked is var (same, waited) && same == asked)
        {
            (Point At, Action Closed)? again = ListAt;
            ListAt = null;
            again?.Closed();
            return waited;
        }
        // A list asked at another place lets the one still waiting go: it stands only while its place does.
        LatestAsk.Ask ask = AskAtCaret();
        Task listed = ShownAsync(asked, ask, only, title, refactorings, none);
        if (!listed.IsCompleted)
        {
            listAsked = (asked, listed);
        }
        return listed;
    }

    /// <summary>A list, or Rename's box, asked for at the caret, whose answer is waited for: it opens (<see cref="LatestAsk.Ask.Open"/>)
    /// only while the same file is shown, its text and the caret as they are now, and no other was asked for since (#4114).</summary>
    internal LatestAsk.Ask AskAtCaret()
    {
        OpenDocument? file = context.Editors.Active;
        Selection at = file is null ? default : Editor.Selections.Primary;
        TextSnapshot? text = file?.Text.Snapshot;
        return lists.Begin(() => context.Editors.Active is { } shown && shown == file && Editor.Selections.Primary == at && ReferenceEquals(shown.Text.Snapshot, text));
    }

    /// <summary>What asks for a list: an action, at a selection of a file's text as it stood.</summary>
    private readonly record struct ListAsked(string Action, OpenDocument? File, Selection At, TextSnapshot? Text);

    /// <summary>The list asked for latest (<see cref="LatestAsk"/>).</summary>
    private readonly LatestAsk lists = new();

    /// <summary>The caret moved in the active editor: a list still waiting for its answer where it no longer is is let go.</summary>
    public void CaretMoved() => lists.Moved();

    /// <summary>The list being asked for and by what: asked for again by the same before its answer, it is the one waited
    /// for, so the server is asked once however often the keys are pressed.</summary>
    private (ListAsked By, Task Shown)? listAsked;

    /// <summary>The list <see cref="ShowFixes"/> asks for, shown once its answer has come.</summary>
    private async Task ShownAsync(ListAsked asked, LatestAsk.Ask ask, Func<CodeAction, bool>? only, Words? title, IReadOnlyList<OwnRefactoring>? refactorings, Words? none)
    {
        using IDisposable held = BackgroundWork.Scope();
        (Point At, Action Closed)? clicked = ListAt;
        ListAt = null;
        bool listed = false;
        Asking?.Invoke(this, true);
        try
        {
            listed = await ListedAsync(asked.Action, ask, only, title, refactorings, none, clicked);
        }
        finally
        {
            if (listAsked?.By == asked)
            {
                listAsked = null;
            }
            Asking?.Invoke(this, false);
            if (!listed)
            {
                clicked?.Closed();
            }
        }
    }

    /// <summary>The list <see cref="ShowFixes"/> opens, as soon as anything is offered and only while it is still asked
    /// where it was (<paramref name="asking"/>): what joins it later is added to it while it is open, and asked for no more
    /// once it has closed. Whether it opened.</summary>
    private async Task<bool> ListedAsync(string id, LatestAsk.Ask asking, Func<CodeAction, bool>? only, Words? title, IReadOnlyList<OwnRefactoring>? refactorings,
        Words? none, (Point At, Action Closed)? clicked)
    {
        if (context.Editors.Active is not { } file)
        {
            return false;
        }
        Selection at = Editor.Selections.Primary;
        Words what = only is null ? ActionTitles.QuickFix : title ?? AssistWords.FixesAndRefactorings;
        bool opened = false;
        try
        {
            OffersAsked place = new(file, at) { Action = id, Only = only, Title = title, None = none, Refactorings = refactorings ?? [], Cancel = asking.Token, Waited = true };
            if (await OffersAsync(place) is not { } offers || !asking.Stands)
            {
                return false;
            }
            if (offers.Unanswered is { } failed)
            {
                context.Failed(what, failed);
                return false;
            }
            // Nothing to show yet: the list opens on the first part that offers a fix or refactoring, or on what it says is coming.
            offers = offers.Coming is null ? await offers.ThroughAsync(static listed => listed.Any(o => !o.Last)) : offers;
            (IReadOnlyList<Offer> listed, Task<Joining>? later) = (offers.Listed, offers.Later);
            Words? coming = later is null ? null : offers.Coming;
            if (listed.Count == 0 && coming is null)
            {
                if (asking.Stands)
                {
                    context.Say(offers.None);
                }
                return false;
            }
            if (!asking.Open())
            {
                return false;
            }
            Choice[] rows = [.. listed.Where(o => !o.Last).Concat(listed.Where(o => o.Last)).Select(o => o.Row with { Value = o })];
            ChoicePopup popup = new(offers.Title, rows) { Coming = coming, Last = [.. rows.Where(r => r.Value is Offer { Last: true })] };
            popups.ShowModal(popup, clicked?.At ?? Editor.PointOf(at.Caret), what, choice => choice?.Value is Offer chosen ? chosen.Make() : Task.CompletedTask);
            popups.WhenClosed(() =>
            {
                asking.Stop();
                clicked?.Closed();
            });
            if (listed.Count == 0 && coming is not null)
            {
                // A list of no rows yet is heard by what it says is coming.
                popups.Tell(coming, Urgency.Polite, popup);
            }
            if (later is not null)
            {
                IdeErrors.Observe(JoinAsync(popup, later, offers.None));
            }
            opened = true;
            return true;
        }
        finally
        {
            if (!opened)
            {
                asking.Stop();
            }
        }
    }

    /// <summary>What joins an open list added at its end as each part comes, the rows it shows left where they are; once
    /// all has come, what it said was coming goes, and a list that came to nothing closes saying <paramref name="none"/>.</summary>
    private async Task JoinAsync(ChoicePopup popup, Task<Joining>? later, Words none)
    {
        using IDisposable held = BackgroundWork.Scope();
        bool compiled = false;
        while (later is not null)
        {
            Joining joined = await later;
            if (joined.Gone.Count > 0)
            {
                popups.TakeOut(popup, [.. joined.Gone]);
            }
            if (joined.Listed.Count > 0)
            {
                Choice[] rows = [.. joined.Listed.Select(o => o.Row with { Value = o })], last = [.. rows.Where(r => r.Value is Offer { Last: true })];
                popups.Join(popup, [.. rows.Except(last)]);
                popups.Join(popup, last);
                popup.Last = [.. last, .. popup.Last];
            }
            compiled |= joined.Compiled;
            if (compiled && !popup.IsEmpty)
            {
                popup.Coming = null;
            }
            later = joined.Later;
        }
        popup.Coming = null;
        if (popup.IsEmpty && popups.Modal == popup)
        {
            popups.CloseModal();
            context.Say(none);
        }
    }

    /// <summary>What is offered at a place: Passenger's own fixes, which need no server, then its refactorings, the linters'
    /// fixes and the language server's, or in a XAML file what its checks and markup have; the server asked beside
    /// Passenger's own, which may wait on it too, and what it answers later joining after (<see cref="Offers.Later"/>). Null
    /// where the file has none to ask for, a server not ready then said unless asked quietly, and where the question was
    /// dropped.</summary>
    internal async Task<Offers?> OffersAsync(OffersAsked asked)
    {
        OpenDocument file = asked.File;
        int caret = asked.At.Caret;
        bool all = asked.Only is null;
        if (context.XamlOf(file) is { } xaml)
        {
            return await context.Languages.Xaml.OffersAsync(this, xaml, asked, all ? OwnOffers(asked, OwnFixes(file, caret)) : []);
        }
        IServerDocument? current = context.ServerOf(file);
        if (asked is { Waited: true, Only: null, Refactorings.Count: 0, Quietly: false } && current is CSharpDocument { Lsp: { CodeActionsInParts: true } early }
            && await EarlyAsync(early, current, asked) is { } opened)
        {
            return opened;
        }
        Task<Served>? serving = current?.Lsp is { } ready ? ServedOnceAsync(ready, current, asked) : null;
        List<Offer> own = all ? await OwnOffersAsync(asked) : [];
        Words title = asked.Title ?? AssistWords.FixesAndRefactorings;
        Words none = asked.None ?? (all ? AssistWords.NoFixesHere : AssistWords.NoRefactoringsHere);
        LspDocument? lsp = asked.Quietly || own.Count > 0 ? current?.Lsp : context.Ask(all ? ActionTitles.QuickFix : title);
        if (asked.Cancel.IsCancellationRequested || lsp is null || current is null)
        {
            if (serving is not null)
            {
                UnawaitedWork.Dismiss(serving);
            }
            return asked.Cancel.IsCancellationRequested || (own.Count == 0 && lsp is null) ? null : new Offers(title, own, none);
        }
        serving ??= ServedOnceAsync(lsp, current, asked);
        bool csharp = current is CSharpDocument { Lsp.IsCSharp: true };
        Task<IReadOnlyList<EditorFix>> pulls = all && csharp ? PullsIntoInterfacesAsync(lsp, file, asked.At) : NoFixes;
        // Passenger's own refactorings are C#'s, never a Razor or Visual Basic file's.
        Task<IReadOnlyList<OwnRefactoring>> fitting = csharp && asked.Refactorings.Count > 0 ? FittingAsync(asked.Refactorings, lsp, caret) : Task.FromResult<IReadOnlyList<OwnRefactoring>>([]);
        IReadOnlyList<LintFix> linted = [];
        Served served = new([], null);
        LanguageServerFailed? unanswered = null;
        try
        {
            // The linters' fixes for the line come first in the list, before the language's own.
            linted = all ? await context.Languages.Web.LintFixes(file, caret, asked.Cancel) : [];
            served = await serving;
        }
        catch (LanguageServerFailed failed)
        {
            unanswered = failed;
        }
        catch (OperationCanceledException) when (asked.Cancel.IsCancellationRequested)
        {
            // Dropped, once what else was asked has ended.
        }
        // Not awaited where the linters failed first.
        UnawaitedWork.Dismiss(serving);
        own.AddRange((await pulls).Select(f => OwnOffer(file, f, fixes: false)));
        IReadOnlyList<OwnRefactoring> fits = await fitting;
        if (asked.Cancel.IsCancellationRequested)
        {
            return null;
        }
        if (unanswered is not null && own.Count == 0)
        {
            return new Offers(title, [], none) { Unanswered = unanswered };
        }
        // A server's action one of Passenger's refactorings stands for stays out, the refactoring listed or not.
        IReadOnlyList<OwnRefactoring> standing = csharp ? asked.Refactorings : [];
        IReadOnlyList<ServerOffer> Kept(IReadOnlyList<ServerOffer> offered) => [.. offered.Where(a => asked.Only?.Invoke(a.Action) ?? true)];
        IReadOnlyList<ServerOffer> first = Kept(served.Listed);
        // One of Passenger's refactorings that a server's own action makes is listed only once the server offers that action.
        IEnumerable<Offer> Fitting(IReadOnlyList<ServerOffer> offered, IReadOnlyList<ServerOffer>? before) =>
            fits.Where(r => r.Servers is ({ } made, true) ? offered.Any(a => made(a.Action)) && before?.Any(a => made(a.Action)) != true : before is null)
                .Select(r => new Offer(new Choice(r.Title, r.Keys, r), false, () => Ran(r)));
        IEnumerable<Offer> Offered(IReadOnlyList<ServerOffer> offered) => ServerOffers(offered.Where(a => !standing.Any(r => r.Servers?.Actions(a.Action) == true)), asked);
        async Task<Joining> JoiningAsync(Task<Served> coming, IReadOnlyList<ServerOffer> before)
        {
            Served next = await coming;
            IReadOnlyList<ServerOffer> more = Kept(next.Listed);
            return asked.Cancel.IsCancellationRequested ? new Joining([], null)
                : new Joining([.. Fitting(more, before), .. Offered(more)], next.Later is { } later ? JoiningAsync(later, [.. before, .. more]) : null);
        }
        return new Offers(title,
            [.. own,
            .. Fitting(first, null),
            .. linted.Select(f => new Offer(new Choice(f.Title, CodeActionKinds.Shown(f.Action.Kind), f), f.From.Tool.Mends(f) && (!asked.AtPlace || f.From.AnswersAt(f, caret)), () => context.Languages.Web.RunLintFix(file, f))),
            .. Offered(first)],
            none)
        {
            Later = served.Later is { } later ? JoiningAsync(later, first) : null,
        };
    }

    /// <summary>A language server's actions offered by their own titles, as it writes them.</summary>
    private IEnumerable<Offer> ServerOffers(IEnumerable<ServerOffer> offered, OffersAsked asked) => offered
        .Select(a => new Offer(new Choice(ServerTitles.Shown(a.Action.Title), CodeActionKinds.Shown(a.Action.Kind), a), a.Fixes,
            () => Carry(asked.File, a.Action, asked.At.Caret, ServerTitles.Shown(a.Action.Title), asked.Action, null)) { Last = CodeActionKinds.Silences(a.Action) });

    /// <summary>What a person's list offers at once where the C# file's project has yet to compile, as a load ends:
    /// Passenger's own fixes and the usings the project's kept types offer, saying what is coming, while the server's
    /// refactorings that bind nothing, its other parts and what Passenger offers from them join as they come, none listed
    /// twice. Null where the server has said the project's compilation stands, or the file is in no project of the
    /// folder's, so the list waits for the server's first part as it does once a project has compiled.</summary>
    private async Task<Offers?> EarlyAsync(LspDocument lsp, IServerDocument current, OffersAsked asked)
    {
        if (context.CSharp is not { } csharp || csharp.ProjectOf(asked.File) is not { } project || csharp.HasCompiled(asked.File))
        {
            return null;
        }
        // Asked at once beside the unbound part: where the project has compiled, its first part answers soon after.
        Task<Served> serving = ServedOnceAsync(lsp, current, asked);
        HashSet<string> listed = [];
        Task<Joining> unbound = UnboundAsync();
        (OpenDocument file, int caret) = (asked.File, asked.At.Caret);
        await context.Languages.ReadyAsync(file);
        List<Offer> own = OwnOffers(asked, OwnFixes(file, caret));
        Task<IReadOnlyList<EditorFix>> made = EditorFixesAsked?.Invoke(file, caret) ?? NoFixes;
        Task<IReadOnlyList<EditorFix>> pulls = PullsIntoInterfacesAsync(lsp, file, asked.At);
        Dictionary<string, Offer> indexed = [];
        foreach (string space in await IndexedUsingsAsync(project, file, caret))
        {
            string title = $"using {space};";
            indexed[title] = new Offer(new Choice(Words.Code(title), AssistWords.QuickFixKind, title), true, () => MadeByServerAsync(lsp, current, asked, title));
        }
        listed.UnionWith(indexed.Keys);
        bool firstPart = true;

        // The refactorings that bind nothing, worked out over the file alone; none where the project turns out compiled.
        async Task<Joining> UnboundAsync()
        {
            UnboundActions? found;
            try
            {
                found = await lsp.UnboundCodeActionsAsync(asked.At.Range, await binding.KnownAsync(), asked.Cancel);
            }
            catch (Exception failed) when (failed is LanguageServerFailed or OperationCanceledException)
            {
                return new Joining([], null);
            }
            if (found is null)
            {
                csharp.Compiled(asked.File);
                return new Joining([], null) { Compiled = true };
            }
            IdeErrors.Observe(binding.LearnAsync(found.Binding));
            return asked.Cancel.IsCancellationRequested ? new Joining([], null)
                : new Joining([.. ServerOffers(found.Actions.Where(a => a.Disabled is null && !CodeActionKinds.PartsFile(a, asked.File.Path) && listed.Add(a.Title)).Select(a => new ServerOffer(a, false)), asked)], null);
        }

        async Task<Joining> OwnLaterAsync()
        {
            try
            {
                return new Joining([.. (await made).Concat(await pulls).Select(f => OwnOffer(file, f, fixes: false))], null);
            }
            catch (Exception failed) when (failed is LanguageServerFailed or OperationCanceledException)
            {
                return new Joining([], null);
            }
        }

        // What a later part lists of what the first listed, or a part before, is left out.
        async Task<Joining> ServerLaterAsync(Task<Served> coming)
        {
            Served next;
            try
            {
                next = await coming;
            }
            catch (Exception failed) when (failed is LanguageServerFailed or OperationCanceledException)
            {
                return new Joining([], null);
            }
            if (asked.Cancel.IsCancellationRequested)
            {
                return new Joining([], null);
            }
            // The server's own first part offers each using it makes; one the kept types offered that it does not goes.
            Offer[] gone = firstPart ? [.. indexed.Where(i => !next.Listed.Any(o => o.Action.Title == i.Key)).Select(i => i.Value)] : [];
            if (firstPart)
            {
                firstPart = false;
                if (context.CSharp is { } service)
                {
                    IdeErrors.Observe(service.AskNamesAsync(file, lsp));
                }
            }
            return new Joining([.. ServerOffers(next.Listed.Where(o => listed.Add(o.Action.Title)), asked)], next.Later is { } later ? ServerLaterAsync(later) : null) { Gone = gone };
        }

        return new Offers(asked.Title ?? AssistWords.FixesAndRefactorings, [.. own, .. indexed.Values], asked.None ?? AssistWords.NoFixesHere)
        {
            Later = Joining.MergedAsync(unbound, Joining.MergedAsync(OwnLaterAsync(), ServerLaterAsync(serving))),
            Coming = AssistWords.ComingOnceCompiled,
        };
    }

    /// <summary>The server's refactoring providers found binding, as sessions before kept them (<see cref="BindingRefactorings"/>).</summary>
    private readonly BindingRefactorings binding = new();

    /// <summary>The namespaces whose using the kept types of a file's project offer for the name at the caret.</summary>
    private async Task<IReadOnlyList<string>> IndexedUsingsAsync(string? project, OpenDocument file, int caret)
    {
        if (project is null || file.Syntax is not { } syntax || context.CSharp is not { } csharp || await csharp.Imports.OfAsync(project) is not { } index)
        {
            return [];
        }
        Languages.CSharp.ParsedText parsed = await syntax.CurrentAsync();
        return ReferenceEquals(parsed.Text, file.Text.Snapshot) ? await BackgroundWork.Run(() => index.UsingsAt(parsed.Root, caret)) : [];
    }

    /// <summary>A using the kept types offered, made only as the server's own fix of that title: its first part waited for, as
    /// the list's question went with the list, and why not said where it offers no such fix.</summary>
    private async Task MadeByServerAsync(LspDocument lsp, IServerDocument current, OffersAsked asked, string title)
    {
        using CancellationTokenSource waiting = new();
        try
        {
            Served served = await ServedOnceAsync(lsp, current, asked with { Cancel = waiting.Token, Waited = false });
            if (served.Listed.FirstOrDefault(o => o.Action.Title == title) is { Action: { } action })
            {
                await Carry(asked.File, action, asked.At.Caret, Words.Code(title), asked.Action, null);
                return;
            }
            context.Say(AssistWords.NotOfferedOnceCompiled(Words.Code(title)));
        }
        finally
        {
            waiting.Cancel();
        }
    }

    /// <summary>One of Passenger's refactorings run, why it could not said.</summary>
    private Task Ran(OwnRefactoring refactoring)
    {
        if (refactoring.Run() is { } why)
        {
            context.Say(why);
        }
        return Task.CompletedTask;
    }

    private Offer OwnOffer(OpenDocument file, EditorFix fix, bool fixes) =>
        new(new Choice(fix.Title, fix.Detail, fix), fixes && (fix.Opens is null || fix.Answers), () => ApplyOwnFix(file, fix)) { Last = fix.Opens is not null && !fix.Answers };

    /// <summary>Passenger's own fixes found at a place, each a fix of a problem where one is shown there or over what it
    /// changes, with those of the line's other problems after them, nearest the place first.</summary>
    private List<Offer> OwnOffers(OffersAsked asked, IReadOnlyList<EditorFix> here)
    {
        (OpenDocument file, int offset) = (asked.File, asked.At.Caret);
        IReadOnlyList<Marker> shown = ShownOnLine(file, offset);
        List<Offer> offers = [.. here.Select(f => OwnOffer(file, f, shown.Any(m => Touches(m.Range, new TextRange(offset, 0)) || Touches(m.Range, f.Range))))];
        foreach (Marker problem in shown.Where(m => !Touches(m.Range, new TextRange(offset, 0))).OrderBy(m => Distance(m.Range, offset)).Take(asked.AtPlace ? 0 : MostBeyond))
        {
            offers.AddRange(OwnFixes(file, problem.Range.Start).Where(f => !offers.Any(o => o.Row.Text.English == f.Title.English)).Select(f => OwnOffer(file, f, fixes: true)).ToList());
        }
        return offers;
    }

    /// <summary>Passenger's own fixes at a place of a file once each language's reading of it is up to its text
    /// (<see cref="OwnOffers"/>), then what it offers to make there (<see cref="EditorFixesAsked"/>), which fixes no problem.</summary>
    private async Task<List<Offer>> OwnOffersAsync(OffersAsked place)
    {
        (OpenDocument file, int offset) = (place.File, place.At.Caret);
        await context.Languages.ReadyAsync(file);
        List<Offer> own = OwnOffers(place, OwnFixes(file, offset));
        own.AddRange((await ServedFixesAsync(file, offset)).Select(f => OwnOffer(file, f, fixes: true)));
        if (EditorFixesAsked is { } asked)
        {
            own.AddRange((await asked(file, offset)).Select(f => OwnOffer(file, f, fixes: false)));
        }
        return own;
    }

    /// <summary>C#'s fixes for the problems of the code in a page's or a view's markup on the line of a place.</summary>
    private async Task<IReadOnlyList<EditorFix>> ServedFixesAsync(OpenDocument file, int offset)
    {
        TextSnapshot text = file.Text.Snapshot;
        if (context.Languages.NamesCode(file) is not { } names || await names.CodeAsync(file) is not { } code)
        {
            return [];
        }
        List<EditorFix> fixes = [];
        foreach (string title in (await code.FixesAsync(context, offset)).Select(f => f.Title))
        {
            EditorFix fix = new(Words.Verbatim(title), Words.Verbatim(string.Empty), new TextRange(offset, 0), string.Empty) { Elsewhere = (_, _) => ServedFixAsync(names, file, offset, title) };
            fixes.Add(fix with { Again = now => now == text ? fix : null });
        }
        return fixes;
    }

    /// <summary>One of those fixes made, asked for anew so that it is of all files as they stand.</summary>
    private async Task<RefactorOutcome> ServedFixAsync(INamesCode names, OpenDocument file, int offset, string title)
    {
        Words named = Words.Verbatim(title);
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        Dictionary<string, int?> versions = context.Languages.Xaml.CSharpVersions();
        TextSnapshot read = file.Text.Snapshot;
        if (await names.CodeAsync(file) is not { } code || (await code.FixesAsync(context, offset)).FirstOrDefault(f => f.Title == title) is not { } fix || code.Text != read.ToString())
        {
            return RefactorOutcome.Refused(AssistWords.NoLongerFits(named));
        }
        List<Roslyn.Extension.XamlCodeEdit> written = [.. fix.Written];
        foreach (string space in fix.Namespaces)
        {
            (int at, string line) = names.ImportOf(code.Text, space);
            written.Add(new Roslyn.Extension.XamlCodeEdit(at, at, line + "\n"));
        }
        return await ApplyEditAsync(XamlAssist.EditOf(file.Path, read, written.OrderBy(w => w.Start), fix.Files, versions), asked, named, named);
    }

    /// <summary>The problems a file's text is marked with on the line of an offset.</summary>
    private static IReadOnlyList<Marker> ShownOnLine(OpenDocument file, int offset) =>
        [.. file.Decorations.Markers.Touching(file.Text.Snapshot.LineAround(offset))];

    private static bool Touches(TextRange range, TextRange place) => range.Start <= place.End && place.Start <= range.End;

    private static int Distance(TextRange range, int offset) => Math.Max(0, Math.Max(range.Start - offset, offset - range.End));

    /// <summary>One of a language server's actions, and whether it fixes a problem the file shows (<see cref="Offer.Fixes"/>).</summary>
    internal readonly record struct ServerOffer(CodeAction Action, bool Fixes);

    /// <summary>What a language server offers over a range, in the parts it comes in: what it <see cref="Listed"/> first,
    /// and what joins after, each part once the server has found it and none of it listed already (<see cref="Later"/>;
    /// null once no more comes, as from a server that answers whole). A later part never fails: not answered, or asked for
    /// no more, it is empty and the last.</summary>
    internal sealed record Served(IReadOnlyList<ServerOffer> Listed, Task<Served>? Later)
    {
        /// <summary>All of it, once every part has come, as a server that answers whole lists it.</summary>
        public async Task<IReadOnlyList<ServerOffer>> WholeAsync()
        {
            List<ServerOffer> whole = [.. Listed];
            for (Task<Served>? later = Later; later is not null;)
            {
                Served next = await later;
                whole.AddRange(next.Listed);
                later = next.Later;
            }
            return whole;
        }
    }

    /// <summary>A server's actions over a range of a file, the caret at one end of it, asked with the diagnostics on the
    /// caret's line (<paramref name="here"/>); where nothing is selected and <paramref name="beyond"/> asks for them, the fixes of the line's problems
    /// the caret stands beside too, nearest first, after the fixes where it stands and before the rest. A server that
    /// answers in parts is asked for each once the one before has come, the caret's before the line's other problems',
    /// which then find what the caret's had the server work out; asked <paramref name="whole"/>, for its one list as ever.</summary>
    internal static Task<Served> ServedAsync(LspDocument lsp, IReadOnlyList<Diagnostic> here, TextRange range, int caret, bool beyond, CancellationToken cancel,
        bool whole = false)
    {
        TextRange[] at = DiagnosticMarks.Offsets(lsp.OffsetsOf, here, static d => d.Range);
        ILookup<TextRange, Diagnostic> problems = here.Zip(at).Where(p => DiagnosticMarks.Marker(p.First, p.Second) is not null).ToLookup(p => p.Second, p => p.First);
        IGrouping<TextRange, Diagnostic>[] others = !beyond || range.Length > 0 ? []
            : [.. problems.Where(p => !Touches(p.Key, range)).OrderBy(p => Distance(p.Key, caret)).Take(MostBeyond)];
        Diagnostic[] touched = [.. problems.Where(p => Touches(p.Key, range)).SelectMany(p => p)];
        TextSnapshot text = lsp.Text.Snapshot;
        string path = DocumentUris.ToPath(lsp.Uri);
        return PartAsync(lsp.CodeActionsInParts && !whole ? Roslyn.Extension.CodeActionParts.First : null, [], new int[others.Length + 1]);

        // Each range's part is asked as of the actions its own parts before listed (counted, the caret's first).
        async Task<Served> PartAsync(int? part, IReadOnlyList<ServerOffer> before, int[] counted)
        {
            IReadOnlyList<CodeAction> mine = await lsp.CodeActionsAsync(range, here, part, counted[0], cancel);
            // The ranges asked about are places of that text alone.
            IReadOnlyList<CodeAction>[] beside = ReferenceEquals(lsp.Text.Snapshot, text)
                ? await Task.WhenAll(others.Select((p, i) => lsp.CodeActionsAsync(p.Key, [.. p], part, counted[i + 1], cancel)))
                : [.. others.Select(_ => (IReadOnlyList<CodeAction>)[])];
            IReadOnlyList<ServerOffer> listed = [.. Listed([mine, .. beside], others, touched).Where(o => !before.Any(b => b.Action.Title == o.Action.Title) && !CodeActionKinds.PartsFile(o.Action, path))];
            int[] now = [counted[0] + ClientCommands.Counted(mine), .. beside.Select((b, i) => counted[i + 1] + ClientCommands.Counted(b))];
            return new Served(listed, part is null or Roslyn.Extension.CodeActionParts.Last ? null : LaterAsync(part.Value + 1, [.. before, .. listed], now));
        }

        async Task<Served> LaterAsync(int part, IReadOnlyList<ServerOffer> before, int[] counted)
        {
            try
            {
                return ReferenceEquals(lsp.Text.Snapshot, text) ? await PartAsync(part, before, counted) : new Served([], null);
            }
            catch (Exception failed) when (failed is LanguageServerFailed or OperationCanceledException)
            {
                return new Served([], null);
            }
        }
    }

    /// <summary>A server's answers over a range (the first) and for each of the line's other problems as one list: the
    /// range's own, then before those of them that fix nothing, the others' fixes not listed already; each fix-all, which only
    /// asks how far to go, after what is made where it stands; and what mends nothing, only handing a warning on or having it
    /// said no more, after what does.</summary>
    private static List<ServerOffer> Listed(IReadOnlyList<CodeAction>[] answers, IGrouping<TextRange, Diagnostic>[] others, Diagnostic[] touched)
    {
        List<ServerOffer> offers = [.. answers[0].Where(a => a.Disabled is null).Select(a => new ServerOffer(a, CodeActionKinds.Fixes(a, touched)))];
        int next = offers.FindIndex(o => !o.Fixes) is >= 0 and int rest ? rest : offers.Count;
        foreach (CodeAction action in others.SelectMany((p, i) => answers[i + 1].Where(a => a.Disabled is null && CodeActionKinds.Fixes(a, [.. p]))))
        {
            // A server that answers for every diagnostic it is given, wherever it is asked, has listed it already.
            if (offers.FindIndex(o => o.Action.Title == action.Title) is >= 0 and int listed)
            {
                offers[listed] = offers[listed] with { Fixes = true };
                continue;
            }
            offers.Insert(next++, new ServerOffer(action, true));
        }
        ServerOffer[] wide = [.. offers.Where(o => ClientCommands.IsFixAll(o.Action))];
        offers.RemoveAll(o => ClientCommands.IsFixAll(o.Action));
        offers.InsertRange(offers.FindLastIndex(o => o.Fixes) + 1, wide.Where(o => o.Fixes));
        offers.AddRange(wide.Where(o => !o.Fixes));
        ServerOffer[] on = [.. offers.Where(o => CodeActionKinds.HandsOn(o.Action))], silences = [.. offers.Where(o => CodeActionKinds.Silences(o.Action))];
        offers.RemoveAll(o => on.Contains(o) || silences.Contains(o));
        offers.InsertRange(offers.FindLastIndex(o => o.Fixes) + 1, on);
        offers.AddRange(silences);
        return offers;
    }

    /// <summary>A server's answer to what is asked at a place being worked out, which whoever asks the same of the same
    /// text meanwhile shares: the list taking over the question the mark at the caret's line began, never a second one for
    /// the server to work out beside it. It is asked for no more once all who asked have stopped waiting.</summary>
    private sealed class Flight(LspDocument lsp, TextSnapshot text, IReadOnlyList<Diagnostic> here, TextRange range, bool beyond)
    {
        private readonly CancellationTokenSource stop = new();
        private int holding;

        private int waited;

        /// <summary>Who waits on the answer: nobody, while only the window's own questions share it.</summary>
        public LanguageServer.Asker Asker { get; } = new();

        public Task<Served> Answer { get; private set; } = Task.FromResult(new Served([], null));

        /// <summary>Done once all of the answer has come, or none will: null until its first part has.</summary>
        private Task? whole;

        public bool Asks(LspDocument asked, TextSnapshot of, IReadOnlyList<Diagnostic> with, TextRange over, bool beside) =>
            asked == lsp && ReferenceEquals(of, text) && over == range && beside == beyond
            && with.Select(d => (d.Range, d.Code, d.Message)).SequenceEqual(here.Select(d => (d.Range, d.Code, d.Message)));

        /// <summary>Whether any of the answer is still to come and someone still waits for it.</summary>
        public bool Flying => !stop.IsCancellationRequested && whole is not { IsCompleted: true };

        public void Begin(Func<CancellationToken, Task<Served>> ask) => Answer = AnsweredAsync(ask);

        /// <summary>Done once all of the answer has come, or none will.</summary>
        public async Task EndedAsync()
        {
            await Answer.Ended();
            await whole!.Ended();
        }

        private async Task<Served> AnsweredAsync(Func<CancellationToken, Task<Served>> ask)
        {
            try
            {
                Served served = await ask(stop.Token);
                whole = served.WholeAsync();
                return served;
            }
            finally
            {
                whole ??= Task.CompletedTask;
            }
        }

        /// <summary>The answer for one more who asks, a person who waits on it (<paramref name="person"/>) or the window
        /// itself, until <paramref name="asker"/> stops waiting.</summary>
        public Task<Served> Join(bool person, CancellationToken asker)
        {
            Interlocked.Increment(ref holding);
            Asker.Waits = (person ? Interlocked.Increment(ref waited) : Volatile.Read(ref waited)) > 0;
            if (asker.CanBeCanceled && person)
            {
                asker.UnsafeRegister(static flight => ((Flight)flight!).Leave(person: true), this);
            }
            else if (asker.CanBeCanceled)
            {
                asker.UnsafeRegister(static flight => ((Flight)flight!).Leave(person: false), this);
            }
            return Answer.WaitAsync(asker);
        }

        private void Leave(bool person)
        {
            Asker.Waits = (person ? Interlocked.Decrement(ref waited) : Volatile.Read(ref waited)) > 0;
            if (Interlocked.Decrement(ref holding) == 0 && Flying)
            {
                stop.Cancel();
            }
        }
    }

    /// <summary>The questions of the server in flight (<see cref="Flight"/>), a few at most.</summary>
    private readonly List<Flight> flights = [];

    /// <summary>Whether any part of a question's answer is still to come, which the next to ask the same would share.</summary>
    public bool IsAsking => flights.Any(static f => f.Flying);

    /// <summary>Lets go of a question once it is answered: kept until the next was asked, it would hold its file, closed since.</summary>
    private async Task LandedAsync(Flight flight)
    {
        await flight.EndedAsync();
        flights.Remove(flight);
    }

    /// <summary>The server's answer to what <paramref name="asked"/> asks at its place, with the problems the file shows on
    /// the caret's line: the one already being worked out for the same question of the same text, else a new one.</summary>
    private Task<Served> ServedOnceAsync(LspDocument lsp, IServerDocument current, OffersAsked asked)
    {
        TextSnapshot text = asked.File.Text.Snapshot;
        int caret = asked.At.Caret;
        IReadOnlyList<Diagnostic> here = current.DiagnosticsIn(text.LineAround(caret));
        bool beyond = asked.Only is null && !asked.AtPlace;
        flights.RemoveAll(f => !f.Flying);
        if (flights.Find(f => f.Asks(lsp, text, here, asked.At.Range, beyond)) is not { } flight)
        {
            flight = new Flight(lsp, text, here, asked.At.Range, beyond);
            CSharpService? compiling = lsp.CodeActionsInParts ? context.CSharp : null;
            flight.Begin(async stop =>
            {
                // Told to a person past the server's patience only while one waits on it.
                LanguageServer.AskedBy(flight.Asker);
                Served served = await ServedAsync(lsp, here, asked.At.Range, caret, beyond, stop);
                // A part of the list is answered from the project's compilation.
                compiling?.Compiled(asked.File);
                return served;
            });
            // Its fault is each asker's own to hear, and no one's once all have stopped waiting.
            UnawaitedWork.Dismiss(flight.Answer);
            flights.Add(flight);
            IdeErrors.Observe(LandedAsync(flight));
        }
        return flight.Join(!asked.Quietly, asked.Cancel);
    }
}
