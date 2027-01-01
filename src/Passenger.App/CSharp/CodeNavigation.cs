using System.Globalization;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>Going from code to code: Go to Declaration and Find Usages as the file's language answers them, Go to
/// Implementation, Go to Type Declaration, Base and Derived Symbols through the server's type hierarchy, and the next or
/// previous error; straight to one place, else the places to choose from.</summary>
internal sealed class CodeNavigation(AssistContext context, PopupPlacement popups, QuickInfo quickInfo)
{
    private CodeEditor Editor => context.Editor;

    public async Task GoToDefinition(int offset)
    {
        using (BackgroundWork.Scope())
        {
            await context.Languages.DefinitionAsync(offset);
        }
    }

    public async Task GoToImplementation(int offset)
    {
        using (BackgroundWork.Scope())
        {
            if (context.Ask(ActionTitles.GoToImplementation) is not { } lsp)
            {
                return;
            }
            try
            {
                if (context.Editors.Active is { } shown && await AssistContext.AsAskedAsync(shown, async () => await CopiedAsync(await lsp.ImplementationAsync(offset))) is { } found
                    && context.Editors.Active == shown)
                {
                    Go(found, offset, AssistWords.Implementations, AssistWords.NoImplementations, without: context.DeclaredWithout(shown), titled: _ => AssistWords.Implementations);
                }
            }
            catch (LanguageServerFailed failed)
            {
                context.Failed(ActionTitles.GoToImplementation, failed);
            }
        }
    }

    public Task GoToTypeDeclaration(int offset) => GoToRelated(AssistWords.TypeDeclaration, offset,
        async (lsp, at) => [.. (await lsp.TypeDefinitionAsync(at)).Select(l => new RelatedSymbols.Target(l))], AssistWords.NoTypeDeclaration);

    public Task GoToBaseSymbols(int offset) => GoToRelated(ActionTitles.BaseSymbols, offset, (lsp, at) => RelatedSymbols.BaseAsync(lsp, at, context.NameAt(at), context.Syntax, () => context.CSharp?.Session), AssistWords.NoBaseSymbols);

    public Task GoToDerivedSymbols(int offset) => GoToRelated(ActionTitles.DerivedSymbols, offset, (lsp, at) => RelatedSymbols.DerivedAsync(lsp, at, context.NameAt(at), () => context.CSharp?.Session), AssistWords.NoDerivedSymbols,
        declaring: true);

    /// <summary>Goes to what the server finds from the symbol at an offset (its type's declaration, its base or derived
    /// symbols): straight there when it is one place, else the places to choose from; the status bar says when none. What
    /// derives from the symbol (<paramref name="declaring"/>) says what it went without.</summary>
    private async Task GoToRelated(Words what, int offset, Func<LspDocument, int, Task<IReadOnlyList<RelatedSymbols.Target>>> find, Words none, bool declaring = false)
    {
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            if (context.Ask(what) is { } lsp && context.Editors.Active is { } file)
            {
                TextDocument asked = Editor.Document;
                string name = context.NameAt(offset);
                if (await AssistContext.AsAskedAsync(file, async () => await find(lsp, offset)) is not { } found)
                {
                    return;
                }
                IReadOnlyList<LspLocation> places = await CopiedAsync([.. found.Select(t => t.Location)]);
                // The editor shows another file now: the places were for the one it showed.
                if (Editor.Document == asked)
                {
                    Go(places, offset, name.Length > 0 ? AssistWords.RelatedOf(what, Words.Verbatim(name)) : what, none, [.. found.Select(t => t.Name is { } named ? Words.Verbatim(named) : null)],
                        declaring && context.Editors.Active is { } shown ? context.DeclaredWithout(shown) : null, now => AssistWords.RelatedOf(what, Words.Verbatim(now)));
                }
            }
        }
        catch (LanguageServerFailed failed)
        {
            context.Failed(what, failed);
        }
    }

    /// <summary>Find Usages, the usages in the Find window, or Show Usages, in a popup at the offset.</summary>
    public async Task FindUsages(int offset, bool inPopup = false)
    {
        using (BackgroundWork.Scope())
        {
            await context.Languages.UsagesAsync(offset, inPopup);
        }
    }

    /// <summary>Find Usages through the language server: the usages of the name at an offset, with a C# symbol's in XAML,
    /// for the Find window or the popup, which names the files come under the projects that could use it that the server
    /// has not taken in yet.</summary>
    public async Task ServerUsagesAsync(int offset, bool inPopup)
    {
        if (context.Editors.Active is not { } shown)
        {
            return;
        }
        // The name asked of, wherever what is typed meanwhile moves it.
        using AskedPlace asked = context.Asked(shown, offset);
        IReadOnlyList<(string Path, string Project)> untaken = await context.UntakenAsync(shown, () => asked.Offset);
        // Gone to another file before its server could be asked: that file's would answer of it.
        if (context.Editors.Active != shown || context.Ask(ActionTitles.FindUsages) is not { } lsp)
        {
            return;
        }
        try
        {
            IReadOnlyList<LspLocation> served = await lsp.ReferencesAsync(asked.Offset);
            // What it reads beside the server's places (a project's XAML) is said as its work's stage, gone once read.
            Action<Words?> stages = context.Work?.Waits(inPopup ? AppActions.ShowUsages : AppActions.FindUsages, context.Say) ?? (_ => { });
            IReadOnlyList<LspLocation> beside;
            try
            {
                beside = [.. await context.Languages.UsedBesideServerAsync(shown, lsp, asked.Offset, served, stages),
                    .. await context.Languages.Gherkin.BoundStepsAsync(shown, asked.Offset)];
            }
            finally
            {
                stages(null);
            }
            IReadOnlyList<LspLocation> usages = [.. served, .. beside];
            // A project that may use it did not load: what was found, none too, is said to be without its uses.
            Words? without = context.UsesWithout(shown);
            if (usages.Count == 0)
            {
                context.Say(without is null ? AssistWords.NoUsagesFound : Clauses.Then(AssistWords.NoUsagesFound, without.Uncapitalized()));
                return;
            }
            TextSnapshot text = shown.Text.Snapshot;
            int start = AssistContext.WordStart(text, asked.Offset);
            int end = asked.Offset;
            while (end < text.Length && AssistContext.IsIdentifierChar(text[end]))
            {
                end++;
            }
            string name = text.GetText(start, end - start);
            Words? untakenNote = untaken.Count > 0 ? Refusals.Untaken([.. untaken.Select(u => Path.GetFileName(u.Path))]) : null;
            context.ShowUsages(asked, name.Length > 0 ? AssistWords.UsagesOf(Words.Verbatim(name)) : AssistWords.UsagesOfSymbol, usages, inPopup,
                untakenNote is null ? without : without is null ? untakenNote : Clauses.Then(untakenNote, without.Uncapitalized()));
        }
        catch (LanguageServerFailed failed)
        {
            context.Failed(ActionTitles.FindUsages, failed);
        }
    }

    /// <summary>Where a declaration's answer leads, <paramref name="onItself"/> to its usages where it was asked on the
    /// declaration itself (<see cref="AssistContext.GoesToUses"/>): its page opened, else its places (<see cref="Go(IReadOnlyList{LspLocation}, int, Words, Words, IReadOnlyList{Words?}?, Words?, Func{string, Words}?)"/>).</summary>
    public void Go(Declared declared, int offset, bool onItself = false)
    {
        if (onItself && context.GoesToUses(declared.Places, offset, () => Go(declared, offset)))
        {
            return;
        }
        if (declared.Page is { } page)
        {
            context.Browse(page);
            return;
        }
        Go(declared.Places, offset, declared.Title, declared.None, declared.Names);
    }

    /// <summary>Straight to the one place, else the places to choose from, in a popup or kept in the Find window; the status
    /// bar says <paramref name="none"/> when there are none. What the places went without (<paramref name="without"/>: a
    /// project that may add to them did not load) is said with them, in the list and the status bar. Kept, they are the
    /// declarations found from the symbol at the offset, titled by its name as <paramref name="titled"/> says.</summary>
    public void Go(IReadOnlyList<LspLocation> locations, int offset, Words title, Words none, IReadOnlyList<Words?>? names = null, Words? without = null, Func<string, Words>? titled = null)
    {
        if (locations.Count == 0)
        {
            context.Say(without is null ? none : Clauses.Then(none, without.Uncapitalized()));
        }
        else if (locations.Count == 1)
        {
            Arrive(locations[0]);
            if (without is not null)
            {
                context.Say(without);
            }
        }
        else if (context.KeepsPlaces())
        {
            context.ShowUsages(title, locations, popupAt: null, without, context.Editors.Active is { } shown ? AssistContext.Listed(shown, offset, titled ?? (_ => title)) : null, declares: true);
        }
        else
        {
            Pick(title, locations, offset, names, without);
            if (without is not null)
            {
                context.Say(without);
            }
        }
    }

    /// <summary>The places to choose from: a type by its name with its file and line beside it, any other place by its file
    /// and line with its line of code beside it.</summary>
    private void Pick(Words title, IReadOnlyList<LspLocation> locations, int offset, IReadOnlyList<Words?>? names = null, Words? without = null)
    {
        string root = context.Root ?? string.Empty;
        Dictionary<string, string> paths = DocumentUris.ToPaths(locations.Select(l => l.Uri));
        Func<string, LspPosition, (int Line, string Code)> preview = LinePreviews();
        List<Choice> choices = locations.Select((l, i) =>
        {
            string path = paths[l.Uri];
            (int line, string code) = preview(path, l.Range.Start);
            string shown = string.Create(CultureInfo.InvariantCulture, $"{PathNames.Shown(path, root)}:{line + 1}");
            return names?[i] is { } name
                ? new Choice(name, Words.Verbatim(shown), l)
                : new Choice(Words.Verbatim(shown), Words.Verbatim(code), l, DetailIsCode: true);
        }).ToList();
        popups.ShowModal(new ChoicePopup(title, choices) { Note = without }, offset, title, choice =>
        {
            if (choice?.Value is LspLocation location)
            {
                Arrive(location);
            }
            return Task.CompletedTask;
        });
    }

    /// <summary>Places the server named, each in a source generator's code taken to its copy (<see cref="GeneratedCode"/>).</summary>
    private async Task<IReadOnlyList<LspLocation>> CopiedAsync(IReadOnlyList<LspLocation> places) =>
        context.CSharp is { } csharp ? await csharp.Generated.CopiedAsync(places) : places;

    /// <summary>Opens a place, a source generator's code that could not be copied said to be so.</summary>
    public void Arrive(LspLocation location)
    {
        if (DocumentUris.GeneratedName(location.Uri) is { } generated)
        {
            context.Say(AssistWords.GeneratedNotGiven(Words.Verbatim(generated)));
            return;
        }
        string path = DocumentUris.ToPath(location.Uri);
        context.Navigate((path, ServerPlaces.PositionOf(context.Editors, path, location.Range.Start)));
    }

    /// <summary>The line of each of a list of places, in the editor's lines, and its code, each closed file read once for
    /// the list, not once a place, since it is read on the UI thread; an open file's from its text.</summary>
    public Func<string, LspPosition, (int Line, string Code)> LinePreviews()
    {
        Func<string, TextSnapshot?> texts = ServerPlaces.Texts(context.Editors);
        return (path, at) =>
        {
            TextSnapshot? text = texts(path);
            TextPosition place = ServerPlaces.PositionOf(text, at);
            return (place.Line, text is not null && place.Line < text.LineCount ? text.GetLineText(place.Line).Trim() : string.Empty);
        };
    }

    /// <summary>The next (or previous) error or warning after the caret, wrapping.</summary>
    public void StepToMarker(bool forward)
    {
        List<Marker> problems = Editor.Markers.Where(m => m.Kind is MarkerKind.Error or MarkerKind.Warning).ToList();
        if (problems.Count == 0)
        {
            context.Say(AssistWords.NoErrorsOrWarnings);
            return;
        }
        int caret = Editor.Selections.Primary.Caret;
        Marker target = forward
            ? problems.FirstOrDefault(m => m.Range.Start > caret, problems[0])
            : problems.LastOrDefault(m => m.Range.Start < caret, problems[^1]);
        Editor.Selections = SelectionSet.Single(target.Range.Start);
        IdeErrors.Observe(quickInfo.Show(target.Range.Start, Editor.PointOf(target.Range.Start)));
    }
}
