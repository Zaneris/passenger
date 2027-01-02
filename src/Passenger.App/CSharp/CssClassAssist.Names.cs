using Passenger.App.Navigation;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>Find Usages and Rename of a class or an id, from a stylesheet's rule, a page's attribute or its style block: one
/// name over the pages, stylesheets and scripts that share it (<see cref="PageStylesheets.UsesAsync"/>), which the CSS
/// server reads a sheet at a time. Where a name is put together, stands in a library's file, or the new name is used
/// already, Rename says so before it changes anything.</summary>
internal sealed partial class CssClassAssist
{
    /// <summary>The most of a place's own text a list of places shows.</summary>
    private const int PlaceWidth = 40;

    /// <summary>A class or an id where it is written: its name, as a person tells it by its '.' or '#', and where it begins.</summary>
    internal sealed record NamedStyle(string Name, bool Id, int Start)
    {
        public Words Shown => Words.Verbatim((Id ? "#" : ".") + Name);
    }

    /// <summary>A place told of, with its line, counted from 0, and the start of the code written there.</summary>
    private sealed record ToldPlace(StyleUse Use, int Line, string Code);

    public override async Task<bool> UsagesAsync(int offset, bool inPopup)
    {
        if (context.Editors.Active is not { } shown || !MayName(shown, offset))
        {
            return false;
        }
        using ChangeTracker asked = new(shown.Text);
        if (await NamedAtAsync(shown, offset, CancellationToken.None) is not { } named)
        {
            return false;
        }
        if (await AsWorkAsync(inPopup ? AppActions.ShowUsages : AppActions.FindUsages, named, (say, cancel) => UsesAsync(shown, named, say, cancel)) is ({ } places, var note))
        {
            context.ShowUsages(AssistWords.UsagesOf(named.Shown), places, inPopup ? asked.MapOffset(offset) : null, note,
                new ToolWindows.ListedSymbol(named.Name, shown.Path, shown.Text.Snapshot.GetPosition(asked.MapOffset(named.Start)), now => AssistWords.UsagesOf((named with { Name = now }).Shown)));
        }
        return true;
    }

    /// <summary>The places a class or an id is used, as a language server gives them, and what is said of those that may use it
    /// too; what it waits for and does told to <paramref name="say"/>.</summary>
    internal async Task<(IReadOnlyList<LspLocation> Places, Words? Note)?> UsesAsync(OpenDocument document, NamedStyle named, Action<Words> say, CancellationToken cancel)
    {
        if (context.Stylesheets?.Invoke() is not { } stylesheets)
        {
            return null;
        }
        StyleUses uses = await stylesheets.UsesAsync(document.Path, named.Name, named.Id, null, say, cancel);
        List<LspLocation> places = [];
        foreach (IGrouping<string, StyleUse> file in uses.Places.GroupBy(u => u.Path, PathNames.Comparer))
        {
            TextSnapshot text = TextSnapshot.From(file.First().Text);
            places.AddRange(file.Select(u => new LspLocation(DocumentUris.FromPath(u.Path),
                new LspRange(ServerPlaces.ServerPositionOf(text, text.GetPosition(u.Start)), ServerPlaces.ServerPositionOf(text, text.GetPosition(u.Start + u.Length))))));
        }
        IReadOnlyList<ToldPlace> unsure = Told(uses.Unsure);
        return (places, unsure.Count == 0 ? null : AssistWords.MayUseToo(unsure.Count, Shown(unsure).Aggregate(Clauses.Then)));
    }

    /// <summary>A search for a name's uses as the person's work under <paramref name="action"/>: its stages in the status bar,
    /// Stop ending it; null where Stop ended it or that action's work was under way already, either said.</summary>
    private async Task<T?> AsWorkAsync<T>(string action, NamedStyle named, Func<Action<Words>, CancellationToken, Task<T>> find)
    {
        Working? work = context.Work?.Begin(action, WebWords.FindingUses(named.Shown));
        if (work is null && context.Work is { } busy)
        {
            context.Say(busy.Busy(action));
            return default;
        }
        using (work)
        {
            try
            {
                return await find(stage => Said(work, stage), work?.Stopping ?? CancellationToken.None);
            }
            catch (OperationCanceledException) when (work is { IsStopped: true })
            {
                context.Say(WebWords.FindingUsesStopped(named.Shown));
                return default;
            }
        }
    }

    private void Said(Working? work, Words stage)
    {
        if (work is null)
        {
            context.Say(stage);
            return;
        }
        work.Say(stage);
    }

    /// <summary>Rename at a class or an id: its box, once the file's text was read; the language's own server's for any other name.</summary>
    public override bool Rename(int caret)
    {
        if (context.Editors.Active is not { } document || !MayName(document, caret))
        {
            return false;
        }
        IdeErrors.Observe(popups.Carried(ActionTitles.Rename.TrimmedEnd('…'), async () =>
        {
            int version = document.Text.Version;
            NamedStyle? named = await NamedAtAsync(document, caret, CancellationToken.None);
            if (context.Editors.Active != document)
            {
                return;
            }
            if (named is null || document.Text.Version != version)
            {
                actions.ShowServerRename();
                return;
            }
            actions.AskRename(document, named.Start, named.Name, (held, name, _) => RenamedByHandAsync(document, held.Offset, named, name, anyway: false));
        }, closeModal: false));
        return true;
    }

    /// <summary>A rename the person asked for, as their work under Rename: refused where Stop ended it.</summary>
    private async Task<RefactorOutcome> RenamedByHandAsync(OpenDocument document, int offset, NamedStyle named, string name, bool anyway) =>
        await AsWorkAsync(AppActions.Rename, named, (say, cancel) => RenameAsync(document, offset, named.Name, name, anyway, say, cancel))
        ?? RefactorOutcome.Refused(Refusals.NotApplied(ActionTitles.Rename.TrimmedEnd('…'), context.Work?.Of(AppActions.Rename) is { } other ? ActionWork.Busy(other)
            : WebWords.FindingUsesStopped(named.Shown)));

    /// <summary>The class or id written at an offset of a file, or put together there by SCSS or Less; null elsewhere, and for
    /// a file that names none.</summary>
    internal static async Task<NamedStyle?> NamedAtAsync(OpenDocument document, int offset, CancellationToken cancel)
    {
        if (!PageStylesheets.Names(document.Path))
        {
            return null;
        }
        (string path, TextSnapshot text) = (document.Path, document.Text.Snapshot);
        return await BackgroundWork.Run(() => PageStylesheets.NamingOf(path, text.ToString(), cancel).At(offset), cancel) is ({ } name, bool id, int start, _) ? new NamedStyle(name, id, start) : null;
    }

    /// <summary>Whether a file may name a class or an id at an offset, read from the text near it: a Razor file's C# is its
    /// server's to rename, as is that in a Web Forms page's or an MVC 5 view's attribute.</summary>
    private static bool MayName(OpenDocument document, int offset)
    {
        if (document.Language.IsCodeInMarkup(document.Text.Snapshot, offset))
        {
            return false;
        }
        if (!PageStylesheets.Names(document.Path) || !RazorFiles.Is(document.Path))
        {
            return PageStylesheets.Names(document.Path);
        }
        TextSnapshot text = document.Text.Snapshot;
        int from = Math.Max(0, offset - Reach);
        string near = text.GetText(from, Math.Min(text.Length, offset + Reach / 4) - from);
        int at = offset - from;
        bool styled = near.LastIndexOf("<style", at, StringComparison.OrdinalIgnoreCase) > near.LastIndexOf("</style", at, StringComparison.OrdinalIgnoreCase);
        return styled || MarkupTags.At(near, at, razor: true) is not null;
    }

    /// <summary>A class or an id renamed from where a file names it as <paramref name="old"/>, in every file that names it as one
    /// command of global undo, what it waits for and does told to <paramref name="say"/>. Places that may name it, a library's,
    /// and those that use the new name already in the same pages, are refused unless <paramref name="anyway"/>, offering to
    /// rename all the same (<see cref="RefactorOutcome.Anyway"/>), leaving the first two.</summary>
    internal async Task<RefactorOutcome> RenameAsync(OpenDocument document, int offset, string old, string name, bool anyway, Action<Words> say, CancellationToken cancel)
    {
        if (await NamedAtAsync(document, offset, cancel) is not { } named || named.Name != old || context.Stylesheets?.Invoke() is not { } stylesheets)
        {
            return RefactorOutcome.Refused(Refusals.NotRenamed(Words.Verbatim(old), AssistWords.NoLongerNamedThere));
        }
        // Given as a selector writes it, the name is what comes after its mark.
        string given = name.StartsWith(named.Id ? '#' : '.') ? name[1..] : name;
        if (given == old)
        {
            return new RefactorOutcome(AssistWords.NameAlready(Words.Verbatim(old)), null, [], []);
        }
        if (!StyleNames.Valid(given))
        {
            return RefactorOutcome.Refused(AssistWords.NotStyleName(Words.Verbatim(given), named.Shown));
        }
        StyleUses uses = await stylesheets.UsesAsync(document.Path, old, named.Id, given, say, cancel);
        IReadOnlyList<ToldPlace> left = Told([.. uses.Kept, .. uses.Unsure]);
        IReadOnlyList<ToldPlace> taken = Told(uses.Taken);
        Words title = ActionTitles.Rename.TrimmedEnd('…');
        Words becomes = Words.Verbatim((named.Id ? "#" : ".") + given);
        if ((left.Count > 0 || taken.Count > 0) && !anyway)
        {
            TextSnapshot asked = document.Text.Snapshot;
            List<Words> why = [];
            List<Words> question = [];
            if (left.Count > 0)
            {
                why.Add(AssistWords.MayUseToo(left.Count, Shown(left).Aggregate(Clauses.Then)));
                question.Add(AssistWords.RenameLeaves(left.Count, named.Shown, Shown(left).Aggregate(Clauses.Below)));
            }
            if (taken.Count > 0)
            {
                why.Add(AssistWords.UsedAlready(becomes, Shown(taken).Aggregate(Clauses.Then)));
                question.Add(AssistWords.RenameMerges(taken.Count, becomes, named.Shown, Shown(taken).Aggregate(Clauses.Below)));
            }
            question.Add(AssistWords.RenameItAnyway(Words.Verbatim(given)));
            return RefactorOutcome.Refused(Refusals.NotApplied(title, why.Aggregate(Clauses.Then))) with
            {
                Anyway = new FixConfirmed(
                    () => Task.FromResult(document.Text.Snapshot == asked ? Words.Joined("\n\n", question) : null),
                    AssistWords.RenameAnyway,
                    async _ => document.Text.Snapshot == asked ? await RenamedByHandAsync(document, offset, named, given, anyway: true)
                        : RefactorOutcome.Refused(Refusals.NotApplied(title, AssistWords.FileChangedNoLongerFits))),
            };
        }
        PlacedRename placed = new(old, given);
        foreach (IGrouping<string, StyleUse> file in uses.Places.Except(uses.Kept).GroupBy(u => u.Path, PathNames.Comparer))
        {
            placed.Add(file.Key, file.First().Text, [.. file.Select(u => new TextEdit(u.Start, u.Length, StyleNames.Written(given, u.Writing)))]);
        }
        if (await placed.LandAsync(actions, AssistWords.NoFileWritesIt) is { } refused)
        {
            return RefactorOutcome.Refused(refused);
        }
        Words said = placed.Count > 1 ? AssistWords.RenamedInFiles(placed.Count) : AssistWords.Renamed;
        return placed.Outcome(left.Count > 0 ? AssistWords.RenamedLeavingThese(said, Shown(left).Aggregate(Clauses.Then)) : said);
    }

    /// <summary>The places told of, each with its line, counted in one pass over each file's text: those alike on one line once,
    /// as a minified file's line holds a name many times.</summary>
    private static IReadOnlyList<ToldPlace> Told(IReadOnlyList<StyleUse> places)
    {
        List<ToldPlace> told = [];
        HashSet<(string Path, int Line, string Code)> seen = [];
        foreach (IGrouping<string, StyleUse> file in places.GroupBy(p => p.Path, PathNames.Comparer))
        {
            (int line, int counted) = (0, 0);
            foreach (StyleUse place in file.OrderBy(p => p.Start))
            {
                line += place.Text.AsSpan(counted, place.Start - counted).Count('\n');
                counted = place.Start;
                // Enough of a long place to cut it where it is shown.
                string code = place.Text.Substring(place.Start, Math.Min(place.Length, PlaceWidth * 2));
                if (seen.Add((file.Key, line, code)))
                {
                    told.Add(new ToldPlace(place, line, code));
                }
            }
        }
        return told;
    }

    /// <summary>Places as a person reads them: each file's name and line, and what is written there.</summary>
    private static IReadOnlyList<Words> Shown(IReadOnlyList<ToldPlace> places)
    {
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(places.Select(p => p.Use.Path), null);
        return CodeActions.Few(places, p => AssistWords.CodeAtPlace(FilePlace.Of(p.Use.Path, p.Line, apart), Words.Code(TextCuts.To(p.Code, PlaceWidth))));
    }
}
