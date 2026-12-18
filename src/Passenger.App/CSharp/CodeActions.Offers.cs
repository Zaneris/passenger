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
internal sealed record Offer(Choice Row, bool Fixes, Func<Task> Make);

/// <summary>What is offered at a place of a file, in its list's order under its title; <see cref="None"/> says there is
/// nothing, and <see cref="Unanswered"/> why a server that was asked gave no answer.</summary>
internal sealed record Offers(Words Title, IReadOnlyList<Offer> Listed, Words None)
{
    public LanguageServerFailed? Unanswered { get; init; }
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

    public CancellationToken Cancel { get; init; }
}

/// <summary>What is offered at a place, found one way for all that shows it: Show Fixes and Refactorings' list, the mark at
/// the caret's line (<see cref="FixMarks"/>), a problem's card (<see cref="QuickInfo"/>), and an agent's code_actions, which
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
        Task shown = ShownAsync(asked, only, title, refactorings, none);
        if (!shown.IsCompleted)
        {
            listAsked = (asked, shown);
        }
        return shown;
    }

    /// <summary>What asks for a list: an action, at a selection of a file's text as it stood.</summary>
    private readonly record struct ListAsked(string Action, OpenDocument? File, Selection At, TextSnapshot? Text);

    /// <summary>The list being asked for and by what: asked for again by the same before its answer, it is the one waited
    /// for, so the server is asked once however often the keys are pressed.</summary>
    private (ListAsked By, Task Shown)? listAsked;

    /// <summary>The list <see cref="ShowFixes"/> asks for, shown once its answer has come.</summary>
    private async Task ShownAsync(ListAsked asked, Func<CodeAction, bool>? only, Words? title, IReadOnlyList<OwnRefactoring>? refactorings, Words? none)
    {
        using IDisposable held = BackgroundWork.Scope();
        (Point At, Action Closed)? clicked = ListAt;
        ListAt = null;
        bool listed = false;
        Asking?.Invoke(this, true);
        try
        {
            listed = await ListedAsync(asked.Action, only, title, refactorings, none, clicked);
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

    /// <summary>The list <see cref="ShowFixes"/> opens; whether it opened.</summary>
    private async Task<bool> ListedAsync(string id, Func<CodeAction, bool>? only, Words? title, IReadOnlyList<OwnRefactoring>? refactorings, Words? none,
        (Point At, Action Closed)? clicked)
    {
        if (context.Editors.Active is not { } file)
        {
            return false;
        }
        Selection at = Editor.Selections.Primary;
        Words what = only is null ? ActionTitles.QuickFix : title ?? AssistWords.FixesAndRefactorings;
        if (await OffersAsync(new OffersAsked(file, at) { Action = id, Only = only, Title = title, None = none, Refactorings = refactorings ?? [] }) is not { } offers
            || context.Editors.Active != file)
        {
            return false;
        }
        if (offers.Unanswered is { } failed)
        {
            context.Failed(what, failed);
            return false;
        }
        if (offers.Listed.Count == 0)
        {
            context.Say(offers.None);
            return false;
        }
        popups.ShowModal(new ChoicePopup(offers.Title, [.. offers.Listed.Select(o => o.Row with { Value = o })]), clicked?.At ?? Editor.PointOf(at.Caret), what,
            choice => choice?.Value is Offer chosen ? chosen.Make() : Task.CompletedTask);
        if (clicked is { } mark)
        {
            popups.WhenClosed(mark.Closed);
        }
        return true;
    }

    /// <summary>What is offered at a place: Passenger's own fixes, which need no server, then its refactorings, the linters'
    /// fixes and the language server's, or in a XAML file what its checks and markup have. Null where the file has none to
    /// ask for, a server not ready then said unless asked quietly, and where the question was dropped.</summary>
    internal async Task<Offers?> OffersAsync(OffersAsked asked)
    {
        OpenDocument file = asked.File;
        int caret = asked.At.Caret;
        bool all = asked.Only is null;
        if (context.XamlOf(file) is { } xaml)
        {
            return await context.Languages.Xaml.OffersAsync(this, xaml, asked, all ? OwnOffers(asked, OwnFixes(file, caret)) : []);
        }
        List<Offer> own = all ? await OwnOffersAsync(asked) : [];
        IServerDocument? current = context.ServerOf(file);
        Words title = asked.Title ?? AssistWords.FixesAndRefactorings;
        Words none = asked.None ?? (all ? AssistWords.NoFixesHere : AssistWords.NoRefactoringsHere);
        LspDocument? lsp = asked.Quietly || own.Count > 0 ? current?.Lsp : context.Ask(all ? ActionTitles.QuickFix : title);
        if (asked.Cancel.IsCancellationRequested || (own.Count == 0 && lsp is null))
        {
            return null;
        }
        if (lsp is null || current is null)
        {
            return new Offers(title, own, none);
        }
        bool csharp = current is CSharpDocument { Lsp.IsRazor: false };
        Task<IReadOnlyList<EditorFix>> pulls = all && csharp ? PullsIntoInterfacesAsync(lsp, file, asked.At) : NoFixes;
        // Passenger's own refactorings are C#'s, never a Razor file's.
        Task<IReadOnlyList<OwnRefactoring>> fitting = csharp && asked.Refactorings.Count > 0 ? FittingAsync(asked.Refactorings, lsp, caret) : Task.FromResult<IReadOnlyList<OwnRefactoring>>([]);
        IReadOnlyList<LintFix> linted = [];
        IReadOnlyList<ServerOffer> served = [];
        LanguageServerFailed? unanswered = null;
        try
        {
            // The linters' fixes for the line first, before the language's own.
            linted = all ? await context.Languages.Web.LintFixes(file, caret, asked.Cancel) : [];
            served = [.. (await ServedAsync(lsp, current.DiagnosticsIn(file.Text.Snapshot.LineAround(caret)), asked.At.Range, caret, all && !asked.AtPlace, asked.Cancel)).Where(a => asked.Only?.Invoke(a.Action) ?? true)];
        }
        catch (LanguageServerFailed failed)
        {
            unanswered = failed;
        }
        catch (OperationCanceledException) when (asked.Cancel.IsCancellationRequested)
        {
            // Dropped, once what else was asked has ended.
        }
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
        return new Offers(title,
            [.. own,
            .. fits.Where(r => r.Servers is not ({ } made, true) || served.Any(a => made(a.Action))).Select(r => new Offer(new Choice(r.Title, r.Keys, r), false, () => Ran(r))),
            .. linted.Select(f => new Offer(new Choice(f.Title, CodeActionKinds.Shown(f.Action.Kind), f), f.From.Tool.Mends(f) && (!asked.AtPlace || f.From.AnswersAt(f, caret)), () => context.Languages.Web.RunLintFix(file, f))),
            // A language server's actions by their own titles, as it writes them.
            .. served.Where(a => !standing.Any(r => r.Servers?.Actions(a.Action) == true)).Select(a => new Offer(new Choice(Words.Verbatim(a.Action.Title), CodeActionKinds.Shown(a.Action.Kind), a), a.Fixes,
                () => Carry(file, a.Action, caret, Words.Verbatim(a.Action.Title), asked.Action, null)))],
            none);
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

    private Offer OwnOffer(OpenDocument file, EditorFix fix, bool fixes) => new(new Choice(fix.Title, fix.Detail, fix), fixes, () => ApplyOwnFix(file, fix));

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
        if (EditorFixesAsked is { } asked)
        {
            own.AddRange((await asked(file, offset)).Select(f => OwnOffer(file, f, fixes: false)));
        }
        return own;
    }

    /// <summary>The problems a file's text is marked with on the line of an offset.</summary>
    private static IReadOnlyList<Marker> ShownOnLine(OpenDocument file, int offset) =>
        [.. file.Decorations.Markers.Touching(file.Text.Snapshot.LineAround(offset))];

    private static bool Touches(TextRange range, TextRange place) => range.Start <= place.End && place.Start <= range.End;

    private static int Distance(TextRange range, int offset) => Math.Max(0, Math.Max(range.Start - offset, offset - range.End));

    /// <summary>One of a language server's actions, and whether it fixes a problem the file shows (<see cref="Offer.Fixes"/>).</summary>
    internal readonly record struct ServerOffer(CodeAction Action, bool Fixes);

    /// <summary>A server's actions over a range of a file, the caret at one end of it, asked with the diagnostics on the
    /// caret's line (<paramref name="here"/>); where nothing is selected and <paramref name="beyond"/> asks for them, the fixes of the line's problems
    /// the caret stands beside too, nearest first, after the fixes where it stands and before the rest.</summary>
    internal static async Task<IReadOnlyList<ServerOffer>> ServedAsync(LspDocument lsp, IReadOnlyList<Diagnostic> here, TextRange range, int caret, bool beyond,
        CancellationToken cancel)
    {
        TextRange[] at = DiagnosticMarks.Offsets(lsp.OffsetsOf, here, static d => d.Range);
        ILookup<TextRange, Diagnostic> problems = here.Zip(at).Where(p => DiagnosticMarks.Marker(p.First, p.Second) is not null).ToLookup(p => p.Second, p => p.First);
        IGrouping<TextRange, Diagnostic>[] others = !beyond || range.Length > 0 ? []
            : [.. problems.Where(p => !Touches(p.Key, range)).OrderBy(p => Distance(p.Key, caret)).Take(MostBeyond)];
        IReadOnlyList<CodeAction>[] answers = await Task.WhenAll(
            [lsp.CodeActionsAsync(range, here, cancel), .. others.Select(p => lsp.CodeActionsAsync(p.Key, [.. p], cancel))]);
        Diagnostic[] touched = [.. problems.Where(p => Touches(p.Key, range)).SelectMany(p => p)];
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
        return offers;
    }
}
