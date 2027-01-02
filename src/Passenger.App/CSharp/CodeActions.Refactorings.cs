using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>Optimize Imports and refactorings beyond Refactor This: Safe Delete, built from the server's definition and
/// usages, XAML's uses and the file's syntax, and Introduce Field, Introduce Parameter and Encapsulate Field, the
/// server's own code actions under names of their own.</summary>
internal sealed partial class CodeActions
{
    /// <summary>A refactoring the server offers as code actions in words of its own: which of its actions are it, which
    /// of their nested choices fit it, and what to say when the server offers none here.</summary>
    public sealed record ServerRefactoring(Words Name, Func<CodeAction, bool> Pick, Words Missing, Func<ActionChoice, bool>? Keep = null);

    /// <summary>The server makes a field only of a constant (its Introduce constant, whose nested choices include a
    /// local constant) or of a field initializer's value; of anything else, a local.</summary>
    public static readonly ServerRefactoring IntroduceField = new(ActionTitles.IntroduceField.TrimmedEnd('…'),
        a => ServerTitles.Begins(a.Title, RoslynNames.IntroduceField) || ServerTitles.Begins(a.Title, RoslynNames.IntroduceConstant),
        AssistWords.FieldOnlyOfConstant,
        c => !ServerTitles.Begins(c.Text, RoslynNames.IntroduceLocal));

    public static readonly ServerRefactoring IntroduceParameter = new(ActionTitles.IntroduceParameter.TrimmedEnd('…'),
        a => ServerTitles.Begins(a.Title, RoslynNames.IntroduceParameter),
        AssistWords.ChooseExpressionUsingNoLocals);

    public static readonly ServerRefactoring EncapsulateField = new(ActionTitles.EncapsulateField.TrimmedEnd('…'),
        a => ServerTitles.Begins(a.Title, RoslynNames.EncapsulateField),
        AssistWords.CaretOnFieldDeclaration);

    /// <summary>Extract Method's own action of the server's, which it makes and then names.</summary>
    public static readonly Func<CodeAction, bool> ExtractsMethod = a => ServerTitles.Is(a.Title, RoslynNames.ExtractMethod);

    /// <summary>Introduce Variable's actions of the server's.</summary>
    public static readonly Func<CodeAction, bool> IntroducesLocal = a => ServerTitles.Begins(a.Title, RoslynNames.IntroduceLocal);

    /// <summary>Inline's actions of the server's.</summary>
    public static readonly Func<CodeAction, bool> Inlines = a => a.Kind == RoslynNames.InlineKind || ServerTitles.Begins(a.Title, RoslynNames.Inline);

    /// <summary>The server's actions one of Passenger's refactorings stands for, by its action's id, and whether it is them
    /// under Passenger's name, so that it applies only where the server offers one; null for a refactoring the server has
    /// none of.</summary>
    public static (Func<CodeAction, bool> Actions, bool Made)? ServersOf(string id) => id switch
    {
        AppActions.ExtractMethod => (ExtractsMethod, true),
        AppActions.IntroduceVariable => (IntroducesLocal, true),
        AppActions.Inline => (Inlines, true),
        AppActions.IntroduceField => (IntroduceField.Pick, true),
        AppActions.IntroduceParameter => (IntroduceParameter.Pick, true),
        AppActions.EncapsulateField => (EncapsulateField.Pick, true),
        // Its dialog asks what the server's own takes as it chooses.
        AppActions.ExtractInterface => (a => ServerTitles.Begins(a.Title, RoslynNames.ExtractInterface), false),
        _ => null,
    };

    /// <summary>A refactoring the server offers under its own words, over the selection: its one action carried out, or
    /// a list of them when it offers several (Encapsulate Field's with and without the property used), then the choices
    /// nested under the one chosen (Introduce Parameter's into a new overload or an extracted method), as the work of the
    /// action <paramref name="id"/>.</summary>
    public async Task Refactor(ServerRefactoring refactoring, string id)
    {
        Words name = refactoring.Name;
        if (context.Ask(name) is not { } lsp || context.Editors.Active is not { } document)
        {
            return;
        }
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            Selection primary = Editor.Selections.Primary;
            LatestAsk.Ask ask = AskAtCaret();
            using Asked asked = WorkspaceEdits.Track(context.Editors);
            IReadOnlyList<CodeAction> offered = await OfferedAsync(lsp, primary.Range, refactoring);
            if (offered.Count == 0)
            {
                context.Say(AssistWords.NotAvailableHereBecause(name, refactoring.Missing));
                return;
            }
            Action done = () => context.Say(AssistWords.Done(name));
            if (offered.Count == 1)
            {
                await Carry(document, offered[0], primary.Caret, name, id, asked, done, refactoring.Keep, ask);
                return;
            }
            if (!ask.Open())
            {
                return;
            }
            popups.ShowModal(new ChoicePopup(name, [.. offered.Select(a => new Choice(ServerTitles.Shown(a.Title), string.Empty, a))]), primary.Caret, name,
                choice => choice?.Value is CodeAction chosen ? Carry(document, chosen, primary.Caret, name, id, null, done, refactoring.Keep) : Task.CompletedTask);
        }
        catch (LanguageServerFailed failed)
        {
            context.Failed(name, failed);
        }
    }

    /// <summary>The server's actions that are a refactoring over a range of a file, those it would not let run left
    /// out.</summary>
    public static async Task<IReadOnlyList<CodeAction>> OfferedAsync(LspDocument lsp, TextRange range, ServerRefactoring refactoring) =>
        [.. (await lsp.CodeActionsAsync(range, [])).Where(a => a.Disabled is null && refactoring.Pick(a))];

    /// <summary>The choices the server nests under one of a refactoring's actions that are of its kind (Introduce Field's
    /// without its local constant), as its list offers them.</summary>
    public static IReadOnlyList<ActionChoice> ChoicesOf(CodeAction action, ServerRefactoring refactoring) =>
        refactoring.Keep is { } keep ? [.. ClientCommands.Choices(action).Where(keep)] : ClientCommands.Choices(action);

    public async Task OptimizeUsings()
    {
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            if (context.Ask(ActionTitles.OptimizeUsings) is not { } lsp || context.Editors.Active is not { } document)
            {
                return;
            }
            (bool removed, bool sorted) = await TidyUsings(lsp, document);
            context.Say(Optimized(removed, sorted));
        }
        catch (LanguageServerFailed failed)
        {
            context.Failed(ActionTitles.OptimizeUsings, failed);
        }
    }

    /// <summary>What Optimize Imports says it did to a file.</summary>
    public static Words Optimized(bool removed, bool sorted) => (removed, sorted) switch
    {
        (true, true) => AssistWords.OptimizedRemovedAndSorted,
        (true, false) => AssistWords.OptimizedRemoved,
        (false, true) => AssistWords.OptimizedSorted,
        _ => AssistWords.AlreadyOptimized,
    };

    /// <summary>Optimize Imports in C#, as Code Cleanup's first step too: the usings nothing needs removed, then the rest
    /// sorted, in one request of Passenger's extension (<see cref="TidiedUsingsAsync"/>); with a server it can't ask, by the
    /// server's own fixes, IDE0005's and Sort Usings; whether each changed the file.</summary>
    public async Task<(bool Removed, bool Sorted)> TidyUsings(LspDocument lsp, OpenDocument document)
    {
        if (lsp.Extended && await TidiedUsingsAsync(lsp, document) is { } tidied)
        {
            return tidied;
        }
        // Asked of the server now rather than read from the diagnostics shown, which a file just opened has yet to get.
        (IReadOnlyList<Diagnostic> found, _) = await lsp.DiagnosticsAsync(DiagnosticPull.Own);
        List<Diagnostic> unused = [.. found.Where(d => !d.CodeIsNumber && d.Code == RoslynNames.UnnecessaryUsing)];
        bool removed = unused.Count > 0
            && await ApplyNamed(lsp, document, LineRange(document.Text.Snapshot, document.Text.Snapshot.GetLineFromOffset(lsp.OffsetOf(unused[0].Range.Start))), unused, RoslynNames.RemoveUnnecessaryUsings);
        TextSnapshot text = document.Text.Snapshot;
        int usingLine = Enumerable.Range(0, text.LineCount).FirstOrDefault(l => text.GetLineText(l).TrimStart().StartsWith("using ", StringComparison.Ordinal) && text.GetLineText(l).TrimEnd().EndsWith(';'), -1);
        bool sorted = false;
        if (usingLine >= 0)
        {
            string before = text.ToString();
            sorted = await ApplyNamed(lsp, document, LineRange(text, usingLine), [], RoslynNames.SortUsings) && document.Text.Snapshot.ToString() != before;
        }
        return (removed, sorted);
    }

    /// <summary>A file's usings tidied by Passenger's extension as the server's own code cleanup tidies them
    /// (<see cref="LspDocument.TidyUsingsAsync"/>), its edits carried through what was typed while it worked and applied
    /// as one command; whether it removed any and sorted the rest, none for a change it could not make, which the status
    /// bar says, and null for a file the extension cannot read, which the server's own fixes tidy.</summary>
    private async Task<(bool Removed, bool Sorted)?> TidiedUsingsAsync(LspDocument lsp, OpenDocument document)
    {
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        Roslyn.Extension.UsingsTidied tidied;
        try
        {
            tidied = await lsp.TidyUsingsAsync();
        }
        catch (LanguageServerFailed failed) when (!failed.Cancelled && !failed.Ended)
        {
            return null;
        }
        if (tidied.Made.Changes.Count == 0)
        {
            return (false, false);
        }
        Words what = ActionTitles.OptimizeUsings;
        System.Text.Json.JsonElement edit = RoslynExtension.WorkspaceEdit(tidied.Made);
        if (await StaleAsync(document, edit, asked) is { } stale)
        {
            context.Say(Refusals.NotApplied(what, stale));
            return (false, false);
        }
        return Applied(await ApplyEditAsync(edit, asked, what, what), what) ? (tidied.Removed, tidied.Sorted) : (false, false);
    }

    private static TextRange LineRange(TextSnapshot text, int line)
    {
        LineSpan span = text.GetLine(line);
        return new TextRange(span.Start, span.Length);
    }

    /// <summary>Safe Delete of the symbol at the caret (its declaration or a use of it): the server's definition says
    /// where it is declared, the file's syntax what deleting it takes out, and the server's usages with the XAML that names
    /// it what would break. With no usage outside the declaration it is deleted at once; with some, or where a project that may
    /// hold some did not load, they are listed first and it is deleted only if the person says Delete Anyway.</summary>
    public async Task SafeDelete()
    {
        if (context.Ask(SafeDeleting) is null || context.Editors.Active is not { } document)
        {
            return;
        }
        int caret = context.Caret;
        Doomed? doomed;
        using (BackgroundWork.Scope())
        {
            try
            {
                (doomed, Words? whyNot) = await FindDoomedAsync(document, caret);
                if (whyNot is not null)
                {
                    context.Say(whyNot);
                }
            }
            catch (LanguageServerFailed failed)
            {
                context.Failed(SafeDeleting, failed);
                return;
            }
        }
        if (doomed is null)
        {
            return;
        }
        try
        {
            if ((doomed.Uses.Count > 0 || doomed.Without is not null) && !await DeleteAnyway(doomed))
            {
                context.Say(AssistWords.SafeDeleteLeft(Declared(doomed.Removal)));
                return;
            }
            context.Say((await DeleteAsync(doomed)).Said);
        }
        finally
        {
            doomed.Dispose();
        }
    }

    /// <summary>What Safe Delete would take out of the symbol at an offset of a file (its declaration or a use of it), and
    /// the usages that would break, once the files come under the projects it reaches are in them; else why it cannot (no
    /// declaration, one outside the folder's code, a parameter). The caller disposes what it found.</summary>
    public async Task<(Doomed? Doomed, Words? WhyNot)> FindDoomedAsync(OpenDocument document, int caret)
    {
        // Followed through what is typed while the files just made are waited for.
        using (ChangeTracker waited = new(document.Text))
        {
            if (await context.TakenInAsync(document, () => waited.MapOffset(caret)) is { } unloaded)
            {
                return (null, Refusals.NotApplied(SafeDeleting, unloaded));
            }
            caret = waited.MapOffset(caret);
        }
        LspDocument lsp = context.Now(document);
        (Declaration? declared, Words? whyNot) = await DeclaredAsync(lsp, caret);
        if (declared is null)
        {
            return (null, whyNot);
        }
        (string path, OpenDocument? open, ParsedText syntax, ServerLines lines, int at, Removal removal) = declared;
        // The open file followed from the text read, so what is typed while the usages come is carried.
        ChangeTracker? tracker = open is null ? null : new ChangeTracker(open.Text);
        try
        {
            using AskedPlace asked = context.Asked(document, caret);
            IReadOnlyList<LspLocation> found = await context.Languages.UsesAsync(lsp, asked);
            Dictionary<string, string> paths = DocumentUris.ToPaths(found.Select(r => r.Uri));
            // What uses it from inside what goes with it (a recursive call, a constructor of a type) goes too.
            List<LspLocation> uses = [.. found
                .Where(r => paths[r.Uri] != path || !removal.Range.Contains(lines.OffsetOf(r.Range.Start)))
                .OrderBy(r => paths[r.Uri], StringComparer.Ordinal).ThenBy(r => r.Range.Start.Line).ThenBy(r => r.Range.Start.Character)];
            return (new Doomed(path, open, tracker, syntax.Text, at, removal, uses, context.UsesWithout(path, DeclarationReach.Of(syntax, at))), null);
        }
        catch
        {
            tracker?.Dispose();
            throw;
        }
    }

    /// <summary>The declaration Safe Delete would take out for the symbol at an offset of a file as the server reads it now
    /// (its declaration or a use of it): the file it is in, that file's text as read, where the declaration is and what deleting
    /// it takes out; else why it cannot (no declaration, one outside the folder's code, a parameter).</summary>
    private async Task<(Declaration? Found, Words? WhyNot)> DeclaredAsync(LspDocument lsp, int caret)
    {
        IReadOnlyList<LspLocation> declared = await lsp.DefinitionAsync(caret);
        if (declared.Count != 1)
        {
            return (null, declared.Count == 0 ? AssistWords.NothingToDeleteHere : AssistWords.DeclaredInPlaces(declared.Count));
        }
        string path = DocumentUris.ToPath(declared[0].Uri);
        string? root = context.CSharp?.Session?.Folder;
        OpenDocument? open = context.Editors.Find(path);
        if (root is null || !PathNames.IsUnder(path, root) || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || open?.IsReadOnly == true)
        {
            return (null, AssistWords.DeletesOnlyOwnCode);
        }
        ParsedText? syntax = open?.Syntax?.Current ?? (FileText.Load(path) is { } file ? SafeDeletion.Parse(file.Text, context.Editors.ParseOptions(path)) : null);
        if (syntax is null)
        {
            return (null, AssistWords.SafeDeleteCannotRead(Words.Verbatim(Path.GetFileName(path))));
        }
        ServerLines lines = ServerLines.Of(syntax.Text);
        int at = lines.OffsetOf(declared[0].Range.Start);
        if (SafeDeletion.At(syntax, at) is not { } removal)
        {
            return (null, AssistWords.NoneDeclaredHere);
        }
        return removal.WhyNot is { } why ? (null, why) : (new Declaration(path, open, syntax, lines, at, removal), null);
    }

    /// <summary>A declaration Safe Delete would take out, as <see cref="DeclaredAsync"/> found it.</summary>
    private sealed record Declaration(string Path, OpenDocument? Open, ParsedText Syntax, ServerLines Lines, int At, Removal Removal);

    /// <summary>Asks whether to delete what is still used, listing each usage that would break by its file, line and code, or may be,
    /// saying what the list went without.</summary>
    private async Task<bool> DeleteAnyway(Doomed doomed)
    {
        if (TopLevel.GetTopLevel(Editor) is not Window owner)
        {
            return false;
        }
        string root = context.CSharp?.Session?.Folder ?? string.Empty;
        Grid rows = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Dictionary<string, string> paths = DocumentUris.ToPaths(doomed.Uses.Select(u => u.Uri));
        Func<string, LspPosition, (int Line, string Code)> preview = navigation.LinePreviews();
        foreach ((LspLocation use, int row) in doomed.Uses.Select((u, i) => (u, i)))
        {
            string path = paths[use.Uri];
            string shown = PathNames.Shown(path, root);
            (int line, string used) = preview(path, use.Range.Start);
            rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            TextBlock where = new() { Text = string.Create(CultureInfo.InvariantCulture, $"{shown}:{line + 1}"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Wide, 0) };
            TextBlock code = new TextBlock
            {
                Text = used,
                Classes = { StyleClasses.Code, StyleClasses.Muted },
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetRow(where, row);
            Grid.SetRow(code, row);
            Grid.SetColumn(code, 1);
            rows.Children.Add(where);
            rows.Children.Add(code);
        }
        int count = doomed.Uses.Count;
        Words text = count > 0 ? AssistWords.UsagesWouldBreak(Declared(doomed.Removal).Capitalized(), count) : AssistWords.NoUsageFoundOf(Declared(doomed.Removal));
        text = doomed.Without is { } without ? Words.Joined("\n\n", count > 0 ? [without, text] : [text, without]) : text;
        ScrollViewer? list = count == 0 ? null : new() { MaxHeight = 220, Content = rows, Margin = new Thickness(0, 0, 0, Gaps.Tight) };
        return await new ConfirmDialog(SafeDeleting, text, AssistWords.DeleteAnyway, detail: list) { Lasting = false }.ShowDialog<bool>(owner);
    }

    /// <summary>A file not open written with the declaration taken out, off the window's thread, in its own encoding,
    /// <paramref name="wrote"/> told: false, leaving it as it is, when it is not as Safe Delete read it.</summary>
    private static bool Removed(Doomed doomed, TextSnapshot after, Action<string> wrote)
    {
        if (FileText.Load(doomed.Path) is not { } file || file.Text != doomed.Text.ToString())
        {
            return false;
        }
        _ = FileText.SaveOver(doomed.Path, file, after.ToString());
        wrote(doomed.Path);
        return true;
    }

    /// <summary>Takes the declaration out of its file as it is now: an open one through its document, one undo step; one
    /// not open on disk, a command of its own, written off the window's thread once the writes of files not open asked for
    /// before it have ended, and said once its write has landed. One whose declaration was edited meanwhile is left alone,
    /// and said so.</summary>
    public async Task<RefactorOutcome> DeleteAsync(Doomed doomed)
    {
        Removal removal = doomed.Removal;

        int first = doomed.Text.GetLineFromOffset(removal.Range.Start);
        int last = doomed.Text.GetLineFromOffset(Math.Max(removal.Range.Start, removal.Range.Start + removal.Range.Length - 1));
        try
        {
            if (doomed.Open is { } open)
            {
                if (!context.Editors.Documents.Contains(open) || open.Syntax is not { } parser
                    || SafeDeletion.At(parser.Current, doomed.Tracker!.MapOffset(doomed.Offset)) is not { WhyNot: null } now || now.Name != removal.Name)
                {
                    return RefactorOutcome.Refused(Refusals.NotApplied(SafeDeleting, AssistWords.NameEditedMeanwhile(Words.Verbatim(removal.Name))));
                }
                WorkspaceEdits.ApplyTo(context.Editors, open, [new TextEdit(now.Range.Start, now.Range.Length, string.Empty)]);
            }
            else
            {
                // A command of its own, as the file has no undo: Undo in the Solution view puts the declaration back.
                using Editors.CommandHistory.Recording recording = context.Editors.Commands.RecordWrites(SafeDeleting);
                TextSnapshot after = doomed.Text.Replace(removal.Range.Start, removal.Range.Length, string.Empty);
                if (!await context.Editors.Commands.InTurnAsync(SafeDeleting, [doomed.Path], wrote => Removed(doomed, after, wrote)))
                {
                    return RefactorOutcome.Refused(Refusals.NotApplied(SafeDeleting, AssistWords.FileChangedMeanwhile(Words.Verbatim(Path.GetFileName(doomed.Path)))));
                }
                recording.Wrote(doomed.Path, doomed.Text, after);
                if (await recording.LandedAsync(said => context.Say(said)) is [(_, Exception refused), ..])
                {
                    return RefactorOutcome.Refused(SharedWords.Failed(SafeDeleting, RefusedException.Of(refused)));
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return RefactorOutcome.Refused(SharedWords.Failed(SafeDeleting, RefusedException.Of(error)));
        }
        Words deleted = With(doomed.Uses.Count == 0 ? AssistWords.Deleted(Declared(removal)) : AssistWords.DeletedLeaving(Declared(removal), doomed.Uses.Count), doomed.Without);
        return new RefactorOutcome(deleted, null,
            [new RefactoredFile(doomed.Path, RefactoredChange.Changed, [.. Enumerable.Range(first + 1, last - first + 1)])], []);
    }

    /// <summary>What a refactoring came to, then what of the uses it went by it was <paramref name="without"/>.</summary>
    private static Words With(Words said, Words? without) => without is null ? said : Clauses.Then(said, without.Uncapitalized());

    private static Words SafeDeleting => ActionTitles.SafeDelete.TrimmedEnd('…');

    /// <summary>What Safe Delete takes out, said with its kind and name (the method 'Save').</summary>
    public static Words Declared(Removal removal) => AssistWords.TheDeclared(removal.Kind.Replace(' ', '_'), Words.Verbatim(removal.Name));

    /// <summary>What Safe Delete takes out: the declaring file (its document when open, followed from when its usages were
    /// asked for), its text then, where the name is in it, what goes, the usages that would break, and what they were found without, where
    /// a project that may use it did not load.</summary>
    public sealed record Doomed(string Path, OpenDocument? Open, ChangeTracker? Tracker, TextSnapshot Text, int Offset, Removal Removal, IReadOnlyList<LspLocation> Uses, Words? Without) : IDisposable
    {
        public void Dispose() => Tracker?.Dispose();
    }
}
