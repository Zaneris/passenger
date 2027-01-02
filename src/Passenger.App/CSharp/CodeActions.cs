using System.Diagnostics;
using Avalonia;
using Passenger.App.Editors;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>One of Passenger's own refactorings as Refactor This lists it: its action's id, its title and keys, what running
/// it says where it could not run (null once it ran), and the server's actions it stands for (<see cref="CodeActions.ServersOf"/>).</summary>
internal sealed record OwnRefactoring(string Id, Words Title, Words Keys, Func<Words?> Run, (Func<CodeAction, bool> Actions, bool Made)? Servers);

/// <summary>Code actions and refactorings: Show Fixes and Refactorings (Passenger's own fixes first, then ESLint's and the language
/// server's), Generate and Refactor This, the refactorings by their own keys and dialogs, Rename, Reformat Code, Code
/// Cleanup and Optimize Imports, each change one command that Undo takes back whole.</summary>
internal sealed partial class CodeActions(AssistContext context, PopupPlacement popups, CodeNavigation navigation)
{
    private CodeEditor Editor => context.Editor;

    /// <summary>The fixes Passenger offers itself at an offset of a file, which Show Fixes and Refactorings lists before asking the
    /// language server; none by default.</summary>
    public Func<OpenDocument, int, IReadOnlyList<EditorFix>>? EditorFixes { get; set; }

    /// <summary>Asks the person for a value a fix sets (a title, what is asked, whether it is a secret, masked as typed);
    /// null when they gave none.</summary>
    public Func<Words, Words, bool, Task<string?>>? AskValue { get; set; }

    /// <summary>Asks the person to agree to a fix (a title, what is asked, the button that agrees); whether they did.</summary>
    public Func<Words, Words, Words, Task<bool>>? ConfirmFix { get; set; }

    /// <summary>The fixes Passenger offers itself at an offset of a file that a language server is asked for first (a fake of
    /// the type there), listed after <see cref="EditorFixes"/>; none by default.</summary>
    public Func<OpenDocument, int, Task<IReadOnlyList<EditorFix>>>? EditorFixesAsked { get; set; }

    internal IReadOnlyList<EditorFix> OwnFixes(OpenDocument? file, int offset) =>
        file is null ? [] : [.. EditorFixes?.Invoke(file, offset) ?? [], .. context.Languages.Fixes(file, offset)];

    /// <summary>Passenger's own fixes at an offset of a file (<see cref="OwnFixes"/>) once each language's reading of it is
    /// up to its text, and a C# member's pulls into the interfaces lacking it: what an agent's code_fixes lists of what
    /// Show Fixes and Refactorings does.</summary>
    internal async Task<IReadOnlyList<EditorFix>> OwnFixesAsync(OpenDocument? file, int offset)
    {
        if (file is null)
        {
            return [];
        }
        IReadOnlyList<EditorFix> own = [.. (await OwnOffersAsync(new OffersAsked(file, Selection.At(offset)))).Select(o => (EditorFix)o.Row.Value)];
        return context.CSharp?.For(file)?.Lsp is { IsCSharp: true } lsp ? [.. own, .. await PullsIntoInterfacesAsync(lsp, file, Selection.At(offset))] : own;
    }

    /// <summary>Some of Passenger's own fixes listed as Show Fixes and Refactorings lists them, under a title, the one chosen made.</summary>
    internal void ShowOwnFixes(Words title, OpenDocument document, IReadOnlyList<EditorFix> fixes) =>
        popups.ShowModal(new ChoicePopup(title, [.. fixes.Select(f => new Choice(f.Title, f.Detail, f))]), Editor.Selections.Primary.Caret, title,
            choice => choice?.Value is EditorFix fix ? ApplyOwnFix(document, fix) : Task.CompletedTask);

    /// <summary>One of Passenger's own fixes made in the file shown, as one undoable edit: worked out again on its text as it
    /// stands (<see cref="EditorFix.On"/>), and refused, said in the status bar, when the text no longer has what it fixes;
    /// one made in another file (<see cref="EditorFix.Elsewhere"/>) is that file's command, said as it lands.</summary>
    internal async Task ApplyOwnFix(OpenDocument document, EditorFix fix)
    {
        if (context.Editors.Active != document)
        {
            return;
        }
        if (fix.On(document.Text.Snapshot) is not { } now)
        {
            context.Say(AssistWords.NoLongerFits(fix.Title));
            return;
        }
        if (now.Opens is { } opens)
        {
            opens();
            return;
        }
        if (now.Elsewhere is not null)
        {
            // Worked out again on the text as it stands each time it is made.
            RefactorOutcome outcome = await context.PatientlyAsync(AppActions.QuickFix, patience => fix.On(document.Text.Snapshot) is { Elsewhere: { } making } again
                ? making(again.Range, patience)
                : Task.FromResult(RefactorOutcome.Refused(AssistWords.NoLongerFits(fix.Title))));
            context.Say(outcome.Problem ?? outcome.Said);
            Follow(outcome);
            return;
        }
        if (now.Asks is { } asks)
        {
            // Not awaited: the question holds no background work, so a settle waits on the IDE, never on the person.
            IdeErrors.Observe(AskAndMakeAsync(now.Title.TrimmedEnd('…'), asks));
            return;
        }
        if (now.Confirms is { } confirms)
        {
            IdeErrors.Observe(ConfirmAndMakeAsync(now.Title.TrimmedEnd('…'), confirms));
            return;
        }
        if (now.Edits is { } edits)
        {
            WorkspaceEdits.ApplyTo(context.Editors, document, edits);
            return;
        }
        Editor.ApplyEdits([new TextEdit(now.Range.Start, now.Range.Length, now.Text)], SelectionSet.Single(now.Range.Start + (now.Caret ?? now.Text.Length)));
    }

    /// <summary>A fix's value asked of the person (<see cref="AskValue"/>), then the fix made from it as background work,
    /// what it came to said; nothing when they give none.</summary>
    private async Task AskAndMakeAsync(Words title, ValueAsked asks)
    {
        try
        {
            if (AskValue is null || await AskValue(title, asks.Question, asks.Secret) is not { } value)
            {
                return;
            }
            using (BackgroundWork.Scope())
            {
                RefactorOutcome made = await asks.MadeFrom(value, null);
                context.Say(made.Problem ?? made.Said);
            }
        }
        catch (Exception error)
        {
            IdeErrors.Report(error);
        }
    }

    /// <summary>What a refactoring came to said, or where it was refused only for uses it can't see, the person asked
    /// whether to make it anyway (<see cref="RefactorOutcome.Anyway"/>).</summary>
    private void Told(Words title, RefactorOutcome made)
    {
        if (made.Anyway is { } anyway && ConfirmFix is not null)
        {
            // Not awaited: the question holds no background work, so a settle waits on the IDE, never on the person.
            IdeErrors.Observe(ConfirmAndMakeAsync(title, anyway));
            return;
        }
        context.Say(made.Problem ?? made.Said);
    }

    /// <summary>A fix's question asked of the person (<see cref="ConfirmFix"/>) as the files stand, then the fix made as
    /// background work once they agree, what it came to said; nothing when they do not.</summary>
    private async Task ConfirmAndMakeAsync(Words title, FixConfirmed confirms)
    {
        try
        {
            Words? question;
            using (BackgroundWork.Scope())
            {
                question = await confirms.Question();
            }
            if (question is null)
            {
                context.Say(AssistWords.NoLongerFits(title));
                return;
            }
            if (ConfirmFix is null || !await ConfirmFix(title, question, confirms.Yes))
            {
                return;
            }
            using (BackgroundWork.Scope())
            {
                RefactorOutcome made = await confirms.Make(null);
                context.Say(made.Problem ?? made.Said);
            }
        }
        catch (Exception error)
        {
            IdeErrors.Report(error);
        }
    }

    private static readonly Task<IReadOnlyList<EditorFix>> NoFixes = Task.FromResult<IReadOnlyList<EditorFix>>([]);

    /// <summary>Pull Members Up of the member whose name the caret is on into each interface its class implements that
    /// lacks it, offered as fixes made as Pull Members Up makes them, with no dialog; none where the extension finds none,
    /// or cannot be asked.</summary>
    private async Task<IReadOnlyList<EditorFix>> PullsIntoInterfacesAsync(LspDocument lsp, OpenDocument document, Selection primary)
    {
        if (!primary.IsEmpty)
        {
            return [];
        }
        MemberPull pull;
        try
        {
            pull = await lsp.ExtensionAsync<MemberPull>(Handlers.InterfacesLacking, new Roslyn.Extension.Caret(lsp.PlaceOf(primary.Caret)));
        }
        catch (LanguageServerFailed)
        {
            // The server's own fixes are listed without them.
            return [];
        }
        if (pull.Member is not { } member)
        {
            return [];
        }
        Hierarchy hierarchy = new(null, pull.Type, [member], pull.Interfaces, []);
        return [.. pull.Interfaces.Select(into => new EditorFix(AssistWords.PullUpInto(Words.Verbatim(pull.Name), Words.Verbatim(into.Text)), ActionTitles.PullMembersUp.TrimmedEnd('…'), new TextRange(primary.Caret, 0), string.Empty)
        {
            Elsewhere = (at, patience) => MoveMembersAsync(document, at.Start, hierarchy, up: true, into.Id, [member.Id], [], patience),
        })];
    }

    /// <summary>A code action chosen, carried out: one that offers choices (a fix-all's scopes, the actions nested under
    /// it) offers them as a list at <paramref name="at"/> and applies the one chosen there, or the one choice
    /// <paramref name="keep"/> leaves; any other is applied at once, as the work of the action <paramref name="id"/>.
    /// <paramref name="applied"/> runs once its change is made; its list opens only while <paramref name="ask"/>, what asked for
    /// it, stands.</summary>
    private async Task Carry(OpenDocument document, CodeAction action, int at, Words what, string id, Asked? listed, Action? applied = null, Func<ActionChoice, bool>? keep = null,
        LatestAsk.Ask? ask = null)
    {
        IReadOnlyList<ActionChoice> offered = ClientCommands.Choices(action);
        IReadOnlyList<ActionChoice> choices = keep is null ? offered : [.. offered.Where(keep)];
        if (offered.Count > 0 && choices.Count == 0)
        {
            context.Say(AssistWords.NoneOfItsKind(what));
            return;
        }
        if (choices.Count == 0 || keep is not null && choices.Count == 1)
        {
            (CodeAction chosen, string? scope) = choices.Count == 1 ? (choices[0].Action, choices[0].Scope) : (action, null);
            if (await Apply(document, chosen, scope, what, choices.Count == 1 ? null : listed, id))
            {
                applied?.Invoke();
            }
            return;
        }
        if (ask?.Open() == false)
        {
            return;
        }
        // The server's own words for the action and its choices.
        popups.ShowModal(new ChoicePopup(ServerTitles.Shown(action.Title), [.. choices.Select(c => new Choice(Words.Verbatim(c.Text), string.Empty, c))]), at, what, async choice =>
        {
            if (choice?.Value is ActionChoice chosen && await Apply(document, chosen.Action, chosen.Scope, what, null, id))
            {
                applied?.Invoke();
            }
        });
    }

    /// <summary>A code action's change made (<see cref="ApplyAsync"/>), what it came to said in the status bar, and a name the
    /// server asks be renamed then offered to rename. <paramref name="listed"/> follows the files from when the actions were
    /// asked for. One whose edit the server works out as it is made waits, as the work of the action <paramref name="id"/>,
    /// for a file not open written a moment before (<see cref="AssistContext.PatientlyAsync{T}"/>). The first body it leaves
    /// to be written is selected, for typing to replace. Whether every file took it.</summary>
    private async Task<bool> Apply(OpenDocument document, CodeAction action, string? scope, Words what, Asked? listed, string? id)
    {
        using BodyLeftToWrite? body = document.Syntax is null ? null : new BodyLeftToWrite(document.Text);
        ((RefactorOutcome made, bool applied), Words? unread) = id is not null && (action.Edit is null || scope is not null)
            ? await context.PatientlyAsync(id, patience => ApplyAsync(document, action, scope, what, listed, patience), done => done.Outcome.Problem is not null)
            : (await ApplyAsync(document, action, scope, what, listed), null);
        made = made.Telling(unread);
        if (!Applied(made, what))
        {
            return false;
        }
        if (!made.Said.IsEmpty)
        {
            context.Say(made.Said);
        }
        Follow(made);
        if (made.RenameAt is { } place && context.Editors.Active == document && PathNames.Same(DocumentUris.ToPath(place.Uri), document.Path))
        {
            Editor.Selections = SelectionSet.Single(ServerLines.Of(document.Text.Snapshot).OffsetOf(place.Range.Start));
            Rename();
        }
        else if (context.Editors.Active == document && document.Syntax is { } syntax && body?.In(syntax.Current.Root) is { } throws)
        {
            Editor.GoTo(throws);
            // In Vim's normal mode the caret alone goes there: a selection would be its visual mode.
            if (Editor.VimModeShown is null or VimMode.Insert)
            {
                Editor.Select(throws);
            }
        }
        return applied;
    }

    /// <summary>A code action's change made, as <see cref="Apply"/> makes it, for the status bar or an agent: why not, else
    /// the files it changed, those left as edited meanwhile, and what to say beyond its being done (a command it carries that
    /// Passenger cannot run, that it changed nothing, or that it is done after a file landed late); and whether every file
    /// took it. The files come under the projects its edit reaches are waited for, and it is resolved again once they are
    /// in them. A refusal for files the server had yet to read is told its command's <paramref name="patience"/>.</summary>
    public async Task<(RefactorOutcome Outcome, bool Applied)> ApplyAsync(OpenDocument document, CodeAction action, string? scope, Words what, Asked? listed, Patience? patience = null)
    {
        bool resolve = (action.Edit is null && action.Data is not null) || scope is not null;
        for (bool again = false; ; again = true)
        {
            // An answer resolved now is for the text as it is now, and carried through what is typed while it comes.
            using Asked? resolving = resolve ? WorkspaceEdits.Track(context.Editors) : null;
            CodeAction chosen;
            try
            {
                chosen = resolve ? await context.Now(document).ResolveChosenAsync(action, scope) : action;
            }
            catch (LanguageServerFailed failed)
            {
                return (RefactorOutcome.Refused(Refusals.NotApplied(what, failed.Why)), false);
            }
            if (!again && chosen.Edit is { } reaching)
            {
                (Words? unloaded, bool waited) = await context.TakenInAsync(reaching);
                if (unloaded is not null)
                {
                    return (RefactorOutcome.Refused(Refusals.NotApplied(what, unloaded)), false);
                }
                if (waited && resolve)
                {
                    continue;
                }
            }
            if (chosen.Edit is { } extracting && TakenOut(document, extracting) is { } taken)
            {
                return await TakeOutAsync(document, taken, what);
            }
            return await ApplyChosenAsync(document, chosen, what, resolving ?? listed, patience);
        }
    }

    /// <summary>A code action's change made as <see cref="ApplyAsync"/> resolved it, what it changes of source generators'
    /// code made in the files the code is made from (<see cref="WorkspaceEdits.MadeFromAsync"/>): with a command its server
    /// runs, by <see cref="ServerCommands"/>.</summary>
    private async Task<(RefactorOutcome Outcome, bool Applied)> ApplyChosenAsync(OpenDocument document, CodeAction chosen, Words what, Asked? asked, Patience? patience)
    {
        System.Text.Json.JsonElement? edit = chosen.Edit;
        if (edit is { } reaching)
        {
            (System.Text.Json.JsonElement placed, Words? unplaced) = await WorkspaceEdits.MadeFromAsync(context.Editors, context.CSharp?.For(document)?.Lsp, reaching);
            if (unplaced is not null)
            {
                return (RefactorOutcome.Refused(Refusals.NotApplied(what, unplaced)), false);
            }
            edit = placed;
        }
        if (chosen.Command is { } run && (context.CSharp?.For(document)?.Lsp ?? context.WebOf(document)?.Lsp) is { } server && server.Runs(run))
        {
            RefactorOutcome ran = await ServerCommands.RunAsync(context.Editors, what, what, edit, taking => server.ExecuteCommandAsync(run, taking), asked, patience, context.Say);
            return (ran, ran.Problem is null && ran.Left.Count == 0 && ran.Files.Count > 0);
        }
        if (edit is { } changes && await StaleAsync(document, changes, asked, patience) is { } stale)
        {
            return (RefactorOutcome.Refused(Refusals.NotApplied(what, stale)), false);
        }
        RefactorOutcome made = edit is { } applying ? await ApplyEditAsync(applying, asked, what, what) : new RefactorOutcome(string.Empty, null, [], []);
        if (made.Problem is not null)
        {
            return (made, false);
        }
        Words said = chosen.Command is { } command ? NotRun(what, command) : edit is null ? AssistWords.ChangedNothing(what) : made.Said;
        return (made with { Said = said }, edit is not null && made.Left.Count == 0);
    }

    /// <summary>A workspace edit that changes nothing, for asking whether the server had read the files it answered from.</summary>
    private static readonly System.Text.Json.JsonElement NoEdit = System.Text.Json.JsonSerializer.SerializeToElement(new { });

    /// <summary>Why a server's edit must not be applied to the files not open it changes (<see cref="WorkspaceEdits.StaleAsync"/>):
    /// the C# server is asked what it holds of them, and of the files it answered from that it reads from disk (<paramref name="read"/>);
    /// another server's files are judged by when they changed alone.</summary>
    private Task<Words?> StaleAsync(OpenDocument document, System.Text.Json.JsonElement edit, Asked? asked, Patience? patience = null,
        IReadOnlyCollection<string>? read = null) =>
        WorkspaceEdits.StaleAsync(context.Editors, context.CSharp?.For(document)?.Lsp, edit, asked?.Since, patience, read: read);

    /// <summary>The XAML whose <c>x:Class</c> is the class around an offset of a C# file, which the server reads from disk to
    /// make that class's fields of its named elements; none outside such a class.</summary>
    private async Task<IReadOnlyList<string>> MarkupOfClassAtAsync(OpenDocument document, int offset) =>
        document.Language == Languages.Language.CSharp && TypeRename.ClassAround(document, offset) is { } className && context.Xaml?.Invoke() is { } service
            && await service.ClassFileAsync(className, document.Path) is { } xaml ? [xaml] : [];

    /// <summary>What the status bar says of a command left unrun: one its server does not run itself (<see cref="LanguageServer.Runs"/>).</summary>
    internal static Words NotRun(Words what, LspCommand command) => AssistWords.CommandNotRun(what, Words.Verbatim(command.Command));

    /// <summary>A refactoring by its own key, over the selection: the language server's action of that kind applied at
    /// once, as the work of the action <paramref name="id"/>, and for Extract Method its new method's name then offered to
    /// rename.</summary>
    public async Task Refactor(Func<CodeAction, bool> pick, Words name, bool renameMethod, string id)
    {
        if (context.Ask(name) is not { } lsp || context.Editors.Active is not { } document)
        {
            return;
        }
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            Selection primary = Editor.Selections.Primary;
            using Asked asked = WorkspaceEdits.Track(context.Editors);
            using ExtractedMethod? made = renameMethod && document.Syntax is { } syntax ? new ExtractedMethod(Editor.Document, syntax, primary) : null;
            CodeAction? action = (await lsp.CodeActionsAsync(primary.Range, [])).Where(a => a.Disabled is null).FirstOrDefault(pick);
            if (action is null)
            {
                context.Say(primary.IsEmpty && renameMethod ? AssistWords.NotAvailableSelectFirst(name) : AssistWords.NotAvailableHere(name));
                return;
            }
            // Choices the server nests under the action (Introduce Variable's occurrences) are offered as a list first.
            await Carry(document, action, primary.Caret, name, id, asked, () =>
            {
                context.Say(AssistWords.Done(name));
                // The call that replaced the selection is where the new name is typed, in the file still shown.
                if (made is not null && made.Document == Editor.Document && made.Call() is { } call)
                {
                    Editor.Selections = SelectionSet.Single(call);
                    Rename();
                }
            });
        }
        catch (LanguageServerFailed failed)
        {
            context.Failed(name, failed);
        }
    }

    /// <summary>Rename's options as they were left: whether a type's files and a file's type are renamed with it.</summary>
    public RenameSettings RenameSettings
    {
        get => renameSettings;
        set
        {
            if (value != renameSettings)
            {
                renameSettings = value;
                RenameSettingsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private RenameSettings renameSettings = new();

    /// <summary>An option of Rename's turned on or off, for the window to keep.</summary>
    public event EventHandler? RenameSettingsChanged;

    /// <summary>Rename at the editor's caret, as the shown file's language renames: a XAML name, a compose file's, a JSON
    /// property, an Aspire resource's of its own, else through the language server.</summary>
    public void Rename() => context.Languages.Rename(context.Caret);

    /// <summary>Rename through the language server at the editor's caret, a type's files offered with it; where there is no
    /// name to rename (a C# keyword, a comment), the status bar says so in place of the box.</summary>
    public void ShowServerRename()
    {
        if (context.Ask(Renaming) is not { } served || context.Editors.Active is not { } document)
        {
            return;
        }
        TextSnapshot text = Editor.Document.Snapshot;
        int caret = Editor.Selections.Primary.Caret;
        TextRange word = RenamedAt(document, text, caret);
        if (word.Length == 0 || !(WordCharacters.IsWord(text[word.Start]) || (context.WebCurrent is { } named && WebAssist.IsWebWordChar(named, text[word.Start])))
            || document.Syntax?.Current is { } parsed && !RenamedNames.MayStandAt(parsed.Root, word.Start))
        {
            context.Say(AssistWords.CannotBeRenamed);
            return;
        }
        RenameBox box = ShowRenameBox(document, text, word);
        box.RenamesFilesChanged += (_, on) => RenameSettings = RenameSettings with { RenameFiles = on };
        box.KeepsStoredChanged += (_, on) => RenameSettings = RenameSettings with { KeepStoredValues = on };
        IdeErrors.Observe(OfferFileRenamesAsync(box, document, served, text, word.Start));
        if (context.Languages.CSharp.InUnityProject(document))
        {
            IdeErrors.Observe(OfferKeepStoredAsync(box, document, served, text, word.Start));
        }
        if (document.Language == Languages.Language.CSharp && !served.IsRazor && popups.Modal == box)
        {
            IdeErrors.Observe(OfferRenameSuggestionsAsync(box, document, served, text, word.Start));
        }
    }

    /// <summary>The names offered under Rename's box, once the server gives them while the box is open on the text it was
    /// opened on, asked again where it could not (<see cref="AssistContext.AnsweredAsync"/>).</summary>
    private async Task OfferRenameSuggestionsAsync(RenameBox box, OpenDocument document, LspDocument served, TextSnapshot text, int offset)
    {
        CancellationToken open = popups.WhileOpen(box);
        try
        {
            await context.AnsweredAsync(document, served, (lsp, asking) => lsp.RenameSuggestionsAsync(offset, asking), suggestions =>
            {
                if (popups.Modal == box && context.Editors.Active == document && document.Text.Snapshot == text)
                {
                    box.OfferSuggestions(suggestions);
                    popups.Place(box, offset, above: true);
                }
            }, open);
        }
        catch (OperationCanceledException) when (open.IsCancellationRequested)
        {
        }
        catch (LanguageServerFailed)
        {
            // Names may still not come while the box's name is already usable.
        }
    }

    /// <summary>Keep the stored values under the old name, offered in Rename's box once the name is a Unity script's field the
    /// project's assets store, while the box is open on the text it was opened on.</summary>
    private async Task OfferKeepStoredAsync(RenameBox box, OpenDocument document, LspDocument served, TextSnapshot text, int offset)
    {
        CancellationToken open = popups.WhileOpen(box);
        try
        {
            if (await context.Languages.CSharp.UnityStoresAsync(await served.SymbolAtAsync(offset)) && !open.IsCancellationRequested && popups.Modal == box
                && document.Text.Snapshot == text)
            {
                box.OfferKeepStored(RenameSettings.KeepStoredValues);
                popups.Place(box, offset, above: true);
            }
        }
        catch (LanguageServerFailed)
        {
            // The rename asks the same server, and says why it could not.
        }
    }

    /// <summary>Also rename files to reflect this change, offered in Rename's box once the server says the name is a type's
    /// declared in files named after it, or an MVC action's that shows a view named so, while the box is open; asked again where it could not (<see
    /// cref="AssistContext.AnsweredAsync"/>), only of the text the box was opened on.</summary>
    private async Task OfferFileRenamesAsync(RenameBox box, OpenDocument document, LspDocument served, TextSnapshot text, int offset)
    {
        if (context.WebOf(document) is not null || context.CSharp?.Session?.Folder is not { } folder)
        {
            return;
        }
        CancellationToken open = popups.WhileOpen(box);
        try
        {
            await context.AnsweredAsync(document, served,
                async (lsp, asking) => document.Text.Snapshot != text ? null : await TypeRename.NamedAsync(context.Editors, folder, lsp, offset, asking) is { } type ? type.Files
                    : (await context.Languages.Views.ActionViewsAsync(document, lsp, offset, asking))?.Files,
                files =>
                {
                    if (files is { Count: > 0 } && popups.Modal == box)
                    {
                        box.OfferFiles(files, RenameSettings.RenameFiles);
                        popups.Place(box, offset, above: true);
                    }
                }, open);
        }
        catch (OperationCanceledException) when (open.IsCancellationRequested)
        {
        }
        catch (LanguageServerFailed)
        {
            // The rename asks the same server, and says why it could not.
        }
    }

    /// <summary>The rename box over a name of a file, C#'s, a web language's or a GDScript's, renamed through its server or
    /// Passenger's reading of the scripts (<see cref="AskRename(OpenDocument, int, RenameBox, Func{Anchor, string, Patience, Task{RefactorOutcome}})"/>),
    /// with a type's files where the box offers them and they are chosen.</summary>
    private RenameBox ShowRenameBox(OpenDocument document, TextSnapshot text, TextRange word)
    {
        RenameBox box = new(text.GetText(word));
        AskRename(document, word.Start, box, (held, name, patience) => RenameSymbolAsync(document, held, name, box.RenamesFiles, patience));
        return box;
    }

    /// <summary>Rename's box opened on a name at an offset of a file: once a new name is given, <paramref name="rename"/> renames
    /// it from a place held on the name through what is written meanwhile, while the box is open and as the rename is worked
    /// out, made again as <see cref="AssistContext.PatientlyAsync(string, Func{Patience, Task{RefactorOutcome}})"/> makes a
    /// change, and what it came to said; the name given unchanged renames nothing. A server's failure is said by the box's
    /// answer (<see cref="PopupPlacement.Carried"/>).</summary>
    internal void AskRename(OpenDocument document, int at, RenameBox box, Func<Anchor, string, Patience, Task<RefactorOutcome>> rename)
    {
        if (context.Editors.Active != document)
        {
            // The person went to another file while the name was read: no box of this one's opens over it.
            return;
        }
        string old = box.Text;
        ChangeTracker opened = new(document.Text);
        popups.ShowModal(box, at, async name =>
        {
            // Let go as the box closed, just before: what was written while it was open is still mapped.
            int now = opened.MapOffset(at);
            if (name is null || name == old)
            {
                return;
            }
            // Held on the name through what is written while the rename is out, however often it is worked out.
            Anchor held = HeldAt(document, now);
            string word = AssistContext.NameAt(document.Text.Snapshot, now);
            try
            {
                RefactorOutcome outcome = await context.PatientlyAsync(AppActions.Rename, patience => rename(held, name, patience));
                Told(Renaming, outcome);
                if (outcome is { Problem: null, Files.Count: > 0 })
                {
                    context.TellRenamed(old, name);
                    // Without what the box's name has before the word (a CSS class's dot).
                    string before = old.EndsWith(word, StringComparison.Ordinal) ? old[..^word.Length] : string.Empty;
                    context.TellRenamed(word, name.StartsWith(before, StringComparison.Ordinal) ? name[before.Length..] : name);
                }
            }
            finally
            {
                held.Remove();
            }
        });
        popups.WhenClosed(opened.Dispose);
    }

    /// <summary>Rename's box opened on the name <paramref name="old"/> at an offset of a file (<see cref="AskRename(OpenDocument, int, RenameBox, Func{Anchor, string, Patience, Task{RefactorOutcome}})"/>).</summary>
    internal void AskRename(OpenDocument document, int at, string old, Func<Anchor, string, Patience, Task<RefactorOutcome>> rename) =>
        AskRename(document, at, new RenameBox(old), rename);

    /// <summary>Whether a name can be written as an identifier of the file's language: as it is, or escaped as a keyword's
    /// name is, after an @ in C#, in brackets in Visual Basic, whose identifiers take the same characters.</summary>
    private static bool IsIdentifier(OpenDocument document, string name) => Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(
        document.Language == Languages.Language.VisualBasic ? (name is ['[', .. var inside, ']'] ? inside : name) : name.StartsWith('@') ? name[1..] : name);

    /// <summary>A place in an open file a rename starts from, held on its name through what is typed until the server is
    /// asked: what is typed at the name's start goes before it, and at its end or inside after it. Its holder removes it.</summary>
    internal Anchor HeldAt(OpenDocument document, int offset) =>
        document.Text.AnchorAt(offset, RenamedAt(document, document.Text.Snapshot, offset).Start == offset ? AnchorGravity.After : AnchorGravity.Before);

    /// <summary>The name a rename at an offset of a file renames: a web language's through its own characters (CSS's
    /// --accent, JavaScript's $el).</summary>
    internal TextRange RenamedAt(OpenDocument document, TextSnapshot text, int offset) =>
        context.WebOf(document) is { } web ? WebAssist.WebWordAt(web, text, offset) : TextNavigation.WordAt(text, offset);

    /// <summary>The character just before a renamed name that the server's edit of it in <paramref name="path"/> replaces
    /// too (a '.', '#', '$' or '@'), where <paramref name="name"/> does not begin with it; else null.</summary>
    internal static char? SigilOf(System.Text.Json.JsonElement edit, string path, TextSnapshot text, TextRange word, string name)
    {
        if (word.Start == 0 || word.Length == 0)
        {
            return null;
        }
        char before = text[word.Start - 1];
        if (AssistContext.IsIdentifierChar(before) || char.IsWhiteSpace(before) || name.StartsWith(before))
        {
            return null;
        }
        foreach (FileEdits file in Shapes.WorkspaceEdit(edit).Where(f => f.Operation is null && PathNames.Same(DocumentUris.ToPath(f.Uri), path)))
        {
            foreach (LspTextEdit change in file.Edits)
            {
                if (text.GetOffset(ServerPlaces.PositionOf(text, change.Range.Start)) == word.Start - 1
                    && text.GetOffset(ServerPlaces.PositionOf(text, change.Range.End)) == word.End)
                {
                    return before;
                }
            }
        }
        return null;
    }

    /// <summary>A name renamed through the language server at an offset of a file, a type's files named after it renamed
    /// with it when <paramref name="renameFiles"/> and the markup its class is made with following it
    /// (<see cref="TypeRename.MarkupAsync"/>), as one command of global undo: the window's Rename and an agent's alike. Why
    /// not, else the files it changed and moved, those it left as edited meanwhile, and the status bar's words, once the
    /// files not open it wrote have landed; a refusal for files the server had yet to read is told its <paramref name="patience"/>.</summary>
    internal async Task<RefactorOutcome> RenameSymbolAsync(OpenDocument document, int offset, string name, bool renameFiles, Patience? patience)
    {
        // Held on the name through what is typed while the rename is out.
        Anchor at = HeldAt(document, offset);
        try
        {
            return await RenameSymbolAsync(document, at, name, renameFiles, patience);
        }
        catch (WorkspaceEditFailed failed)
        {
            // What such code is made of holds the name no more.
            return RefactorOutcome.Refused(SharedWords.Failed(Renaming, failed.Why));
        }
        finally
        {
            at.Remove();
        }
    }

    /// <summary>Rename as a refusal names it, its action's title without the "…".</summary>
    private static Words Renaming => ActionTitles.Rename.TrimmedEnd('…');

    /// <summary>What a page's or a view's markup names of the folder's C# or its own at a place, renamed; null for a place that names nothing of
    /// either.</summary>
    internal async Task<RefactorOutcome?> RenameNamedAsync(INamesCode names, OpenDocument document, int offset, string name, bool renameFiles, Patience? patience)
    {
        if (await context.Languages.Views.ActionNamedAsync(document, offset, name) is ({ } action, _))
        {
            return await RenameActionAsync(action, name, renameFiles, patience);
        }
        if (await names.NamedAtAsync(document, offset) is not (string old, _, { } declared))
        {
            return null;
        }
        if (old == name)
        {
            return new RefactorOutcome(AssistWords.NameAlready(Words.Verbatim(name)), null, [], []);
        }
        if (!PathNames.Same(declared.Path, document.Path))
        {
            return await RenameDeclaredAsync(declared, old, name, renameFiles, patience);
        }
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        return context.CSharp?.Session is { IsLoaded: true } session && await names.CodeAsync(document) is { } code ? await context.Languages.Xaml.CodeRenameAsync(code, session, asked, offset, old, name)
            : RefactorOutcome.Refused(context.CSharp?.NotRunning ?? context.WhyNoCSharp);
    }

    /// <summary>Rename's box for such a name in the file shown; <paramref name="none"/> said where the place names nothing of the folder's C#.</summary>
    internal async Task AskNamedRenameAsync(INamesCode names, OpenDocument shown, int caret, Words none)
    {
        LatestAsk.Ask ask = AskAtCaret();
        (string Name, int Start)? at = await context.Languages.Views.ActionNamedAsync(shown, caret) is ({ } action, int link) ? (action.Name, link)
            : await names.NamedAtAsync(shown, caret) is (string named, int begins, _) ? (named, begins) : null;
        if (at is not (string old, int start))
        {
            context.Say(none);
            return;
        }
        if (!ask.Open())
        {
            return;
        }
        RenameBox box = new(old);
        AskRename(shown, start, box, async (held, name, patience) =>
            await RenameNamedAsync(names, shown, held.Offset, name, RenameSettings.RenameFiles, patience) ?? RefactorOutcome.Refused(none));
        box.RenamesFilesChanged += (_, on) => RenameSettings = RenameSettings with { RenameFiles = on };
        if (await context.Languages.Views.ActionViewsAsync(shown, null, start) is { Files: { Count: > 0 } files } && popups.Modal == box)
        {
            box.OfferFiles(files, RenameSettings.RenameFiles);
            popups.Place(box, start, above: true);
        }
    }

    /// <summary>What the folder's C# declares at <paramref name="declared"/> (Roslyn's line and column), read as
    /// <paramref name="written"/>, its own name or the property or a command the MVVM Toolkit makes of it, renamed from its
    /// declaration (<see cref="RenameSymbolAsync(OpenDocument, int, string, bool, Patience?)"/>) so it is read as
    /// <paramref name="name"/>: a field or method by the name that makes it, refused where none would. Its file is read for
    /// the rename where it is not open.</summary>
    internal async Task<RefactorOutcome> RenameDeclaredAsync(Passenger.Xaml.Metadata.SourcePlace declared, string written, string name, bool renameFiles, Patience? patience)
    {
        OpenDocument code;
        IDisposable hold;
        try
        {
            (code, hold) = context.Editors.Lend(declared.Path);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, AssistWords.CouldNotRead(Words.Verbatim(Path.GetFileName(declared.Path)), RefusedException.Of(unread))));
        }
        try
        {
            if (context.CSharp?.For(code)?.Lsp is not { } lsp)
            {
                return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, AssistWords.YetToRead(Words.Verbatim(Path.GetFileName(declared.Path)))));
            }
            int offset = lsp.OffsetOf(new LspPosition(declared.Line, declared.Column));
            TextSnapshot text = code.Text.Snapshot;
            string own = text.GetText(TextNavigation.WordAt(text, offset));
            if (Passenger.Xaml.Features.CodeSymbol.NameFor(own, written, name) is not { } renamed)
            {
                return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, AssistWords.GeneratorMakesNoName(Words.Verbatim(written), Words.Verbatim(own), Words.Verbatim(name))));
            }
            return renamed == own ? new RefactorOutcome(AssistWords.NameAlready(Words.Verbatim(name)), null, [], [])
                : await RenameSymbolAsync(code, offset, renamed, renameFiles, patience);
        }
        finally
        {
            hold.Dispose();
        }
    }

    /// <summary>Writes in the IDE's log a rename the server answered with nothing, none of its files known to be behind: where
    /// it says the name is declared, and each file of its solution written in the last minute, how long before the
    /// request, whether it holds the file as the disk has it, and when it was told the file changed.</summary>
    private async Task NoteNothingToRenameAsync(string name, IReadOnlyList<LspLocation> definitions, Asked asked)
    {
        if (context.CSharp?.Session is not { } session)
        {
            return;
        }
        string files;
        try
        {
            WrittenLately lately = await session.WrittenSinceAsync(asked.Since - TimeSpan.FromMinutes(1));
            IReadOnlyList<Roslyn.Extension.TextHeld> held = await session.HeldTextsAsync([.. lately.Written.Select(w => w.Path)]);
            // Each file read off the window's thread, as files of any size may have been written.
            files = await BackgroundWork.Run(() => string.Join("; ", held.Select(t => $"{Path.GetFileName(t.Path)} {Durations.Said(asked.Since - File.GetLastWriteTimeUtc(t.Path))} before, "
                + (t.Hash is { } hash && HeldTexts.OnDisk(t.Path, hash) == true ? "held as on disk" : "held otherwise")
                + (session.Server.WatchedFiles.ToldAt(t.Path) is { } told ? $", told {Durations.Said(Stopwatch.GetElapsedTime(told, asked.Sent))} before" : ", never told"))));
        }
        catch (LanguageServerFailed failed)
        {
            files = failed.Reason;
        }
        IdeLog.Write(IdeLog.Ide, $"Rename of {name}: the language server renames nothing there, declaring it at [{string.Join(", ", definitions.Select(d => d.Uri))}]; written lately: {files}");
    }

    /// <summary>A name renamed from a place held on it (<see cref="HeldAt"/>), the server asked where the place is then.</summary>
    private async Task<RefactorOutcome> RenameSymbolAsync(OpenDocument document, Anchor at, string name, bool renameFiles, Patience? patience)
    {
        // A GDScript's member or local is renamed by Passenger's reading of the project's scripts, its server asked for any other name.
        if (IsGDScript(document) && await GDScriptRenameAsync(document, at.Offset, name, patience: patience) is { } passengers)
        {
            return passengers;
        }
        if (await context.TakenInAsync(document, () => at.Offset) is { } unloaded)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, unloaded));
        }
        // A C# string naming a GDScript's member is renamed as from its declaration, its other uses following there.
        if (document.Language == Languages.Language.CSharp && await context.Languages.CSharp.ScriptMemberAtAsync(document, at.Offset) is ({ } script, int memberAt, var twice))
        {
            return twice is not null ? RefactorOutcome.Refused(Refusals.NotApplied(Renaming, Words.Verbatim(twice))) : await RenameInScriptAsync(script, memberAt, name, patience);
        }
        // A string that names an MVC action renames the action.
        if (document.Language == Languages.Language.CSharp && await context.Languages.Views.ActionNamedAsync(document, at.Offset, name) is ({ } action, _))
        {
            return await RenameActionAsync(action, name, renameFiles, patience);
        }
        // The member that holds the attributes of a model's property is renamed from that property, which it follows.
        if (document.Language == Languages.Language.CSharp && await context.Languages.CSharp.TwinModelAsync(context.Now(document), at.Offset) is { Path: { } model, At: { } its } spoken)
        {
            return await RenameDeclaredAsync(new Passenger.Xaml.Metadata.SourcePlace(model, its.Line, its.Character), spoken.Name, name, renameFiles, patience);
        }
        // A named element's field is made from its XAML, so it is renamed as the element is, there and in the code-behind.
        IReadOnlyList<LspLocation> definitions = document.Language == Languages.Language.CSharp ? await context.Now(document).DefinitionAsync(at.Offset) : [];
        if (document.Language == Languages.Language.CSharp && await context.Languages.Xaml.NamedElementOfAsync(document, definitions, at.Offset) is { Path: { } elementFile } element)
        {
            return element.Name == name ? new RefactorOutcome(AssistWords.NameAlready(Words.Verbatim(name)), null, [], [])
                : await context.Languages.Xaml.XamlRenameAsync(elementFile, element.Name, name, patience) ?? RefactorOutcome.Refused(XamlAssist.Unread(elementFile));
        }
        // A component's file at its start is the class Razor makes of it, which the server takes in the C# made of the file.
        TypeRename.Component? component = context.WebOf(document) is null
            ? await TypeRename.ComponentAtAsync(context.CSharp?.Session, document.Path, document.Text.Snapshot, at.Offset) : null;
        // Asked before the rename, where the type is declared still.
        TypeRename.Named? type = component?.Type ?? (context.WebOf(document) is null && context.CSharp?.Session?.Folder is { } folder
            ? await TypeRename.NamedAsync(context.Editors, folder, context.Now(document), at.Offset) : null);
        ViewAssist.ActionViews? views = type is null && document.Language == Languages.Language.CSharp ? await context.Languages.Views.ActionViewsAsync(document, context.Now(document), at.Offset) : null;
        TextSnapshot text = document.Text.Snapshot;
        string old = component?.Type.Type ?? text.GetText(RenamedAt(document, text, at.Offset));
        if (context.WebOf(document) is null && !IsIdentifier(document, name))
        {
            return RefactorOutcome.Refused(AssistWords.NotIdentifierKeepsName(Words.Verbatim(name), Words.Verbatim(old)));
        }
        if (component is null && context.WebOf(document) is null && name == old)
        {
            return new RefactorOutcome(AssistWords.NameAlreadyNothingRenamed(Words.Verbatim(old)), null, [], []);
        }
        Words? without = definitions is [{ } declaredAt, ..] ? context.ChangedWithout(declaredAt) : null;
        // The open files as the request went: what is typed meanwhile carries the answer on.
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        // A Godot script's member by any of Godot's names for it is renamed from the code's own, its other names following.
        GodotNamesFound? godot = component is null ? await context.Languages.CSharp.GodotNamesAsync(document, context.Now(document), at.Offset, uses: true) : null;
        (string own, _, string? misnamed) = godot is null ? (name, name, null) : CSharpAssist.GodotRenamed(godot, name);
        if (misnamed is not null)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, Words.Verbatim(misnamed)));
        }
        // Asked of the server running now: one there before may have been started again since.
        System.Text.Json.JsonElement? renamed = godot is { Via: not GodotNameVia.Own, Symbol: { Path: { } declaring, At: { } declared } } && context.CSharp?.Session is { } godotServer
            ? await godotServer.RenameAsync(new UriSpan(DocumentUris.FromPath(declaring), declared, declared), own)
            : component is null ? await context.Now(document).RenameAsync(at.Offset, name, WorkspaceEdits.Answered(context.Editors, asked))
            : context.CSharp?.Session is { } session ? await session.RenameAsync(component.Name, name) : null;
        // A server renaming the name with a sigil the name shown leaves out (.card, #main, $accent, @accent) is asked again with it.
        if (renamed is { } bare && context.WebOf(document) is not null && SigilOf(bare, document.Path, text, RenamedAt(document, text, at.Offset), name) is char sigil)
        {
            renamed = await context.Now(document).RenameAsync(at.Offset, sigil + name);
        }
        if (renamed is not { } edit)
        {
            // A property the MVVM Toolkit makes, which the server renames nowhere, is renamed through the field or method it is made of.
            if (component is null && godot is null && document.Language == Languages.Language.CSharp
                && await context.Now(document).SymbolAtAsync(at.Offset) is { MadeOf: { Path: { } maker, At: { } made } } toolkitMade)
            {
                return await RenameDeclaredAsync(new Passenger.Xaml.Metadata.SourcePlace(PathNames.Canonical(maker), made.Line, made.Character), toolkitMade.Name, name, renameFiles, patience);
            }
            // A server behind a file it reads from disk (the class's XAML making a field, however long ago written) may not know the name yet.
            if (await StaleAsync(document, NoEdit, asked, patience, await MarkupOfClassAtAsync(document, at.Offset)) is { } unread)
            {
                return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, unread));
            }
            await NoteNothingToRenameAsync(old, definitions, asked);
            return new RefactorOutcome(AssistWords.CannotBeRenamed, null, [], []);
        }
        // A type declared whole again elsewhere (a file copied beside its original), renamed where this file declares it, is renamed here alone.
        bool alone = type is { Apart: true } && PathNames.Same(type.Declaring, document.Path);
        if (alone)
        {
            edit = TypeRename.Only(edit, document.Path);
        }
        Carried carried = alone ? Carried.None
            : component is not null ? await CarriedAsync(component, name, asked, patience)
            : document.Language == Languages.Language.CSharp ? await CarriedAsync(document.Path, context.Now(document), () => at.Offset, name, asked, patience, godot)
            : document.Language == Languages.Language.Razor ? await CarriedFromRazorAsync(context.Now(document), at.Offset, name, asked, patience)
            : document.Language == Languages.Language.VisualBasic ? CarriedInBasic(edit, old, name) : Carried.None;
        if (carried.Problem is { } uncarried)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, uncarried));
        }
        // A GDScript's member's uses its own language's server never reads: its scenes' connections, the C# strings naming it.
        IReadOnlyList<PlacedEdits> scripted = Passenger.Workspace.GodotFileKinds.IsScript(document.Path) ? await context.Languages.CSharp.GodotScriptRenameAsync(document, at.Offset, name) : [];
        if (scripted.Count > 0)
        {
            edit = TypeRename.With(edit, scripted);
        }
        if (await StaleAsync(document, TypeRename.With(edit, carried.InCode), asked, patience) is { } stale)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, stale));
        }
        if (carried.Edits.Count > 0)
        {
            edit = TypeRename.With(edit, carried.Edits);
        }
        TakenAlong along = type is not null ? await TakenAlongAsync(type, name, renameFiles, edit, asked) : views is not null && renameFiles
            ? await WithViewsAsync(views, name, edit, asked) : new(edit, []);
        edit = along.Edit;
        List<(string From, string To)> moves = [.. along.Moves];
        IReadOnlyList<RefactoredFile> edited = await WorkspaceEdits.FilesAsync(context.Editors, edit, asked);
        // A scene's places were read from the project's index, which a save the folder's watcher has yet to tell of leaves behind.
        if (await context.Languages.CSharp.GodotOutOfDateAsync([.. carried.Edits, .. scripted], asked, patience) is { } overtaken)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, overtaken));
        }
        RefactorOutcome outcome = await MadeAsync(old, name, edit, moves, edited, asked, carried.Left);
        return outcome.Problem is null ? outcome with { Said = With(outcome.Said, without), Without = without } : outcome;
    }

    /// <summary>A rename's edit with the views of an action that go along, and what names them.</summary>
    private async Task<TakenAlong> WithViewsAsync(ViewAssist.ActionViews views, string name, System.Text.Json.JsonElement edit, Asked asked) =>
        new(TypeRename.With(edit, await context.Languages.Views.ViewRenameAsync(views, name, path => WorkspaceEdits.Answered(context.Editors, asked)(path))),
            [.. views.Files.Select(f => (From: f, To: TypeRename.Renamed(f, name))).Where(m => m.From != m.To)]);

    /// <summary>An action of ASP.NET MVC 5 renamed from a string that names it: as its method is where one has its name, else in every string
    /// alone, its methods keeping their own names.</summary>
    private async Task<RefactorOutcome> RenameActionAsync(Roslyn.Extension.ActionNamesFound action, string name, bool renameFiles, Patience? patience)
    {
        if (action.Method is { Path: { } path, At: { } at } method)
        {
            return await RenameDeclaredAsync(new Passenger.Xaml.Metadata.SourcePlace(PathNames.Canonical(path), at.Line, at.Character), method.Name, name, renameFiles, patience);
        }
        if (action.Name == name)
        {
            return new RefactorOutcome(AssistWords.NameAlready(Words.Verbatim(name)), null, [], []);
        }
        if (ViewAssist.Taken(action, name) is { } taken)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, taken));
        }
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        System.Text.Json.JsonElement edit = TypeRename.With(NoEdit, await context.Languages.Views.ActionStringsAsync(action, name, path => WorkspaceEdits.Answered(context.Editors, asked)(path)));
        TakenAlong along = renameFiles && await ViewAssist.ViewsOfAsync(action) is { } views ? await WithViewsAsync(views, name, edit, asked) : new(edit, []);
        return await MadeAsync(action.Name, name, along.Edit, [.. along.Moves], await WorkspaceEdits.FilesAsync(context.Editors, along.Edit, asked), asked);
    }

    /// <summary>A rename's edit made and its files moved, as one command: what it came to, and what goes by the old name still
    /// (<paramref name="stays"/>).</summary>
    private async Task<RefactorOutcome> MadeAsync(string old, string name, System.Text.Json.JsonElement edit, List<(string From, string To)> moves, IReadOnlyList<RefactoredFile> edited, Asked asked,
        Words? stays = null)
    {
        List<string> dropped = [];
        using CommandHistory.Recording recording = context.Editors.Commands.RecordWrites(AssistWords.RenameCommand(Words.Verbatim(old), Words.Verbatim(name)));
        TypeRename.Applied applied;
        List<string> left = [];
        Words? enginesUnfollowed;
        try
        {
            (applied, Words? unlisted) = await AppliedAsync(edit, moves, asked, dropped, recording);
            enginesUnfollowed = await EnginesFollowAsync(edit, applied, recording, left) ?? unlisted;
            // Written whether or not every file moved: the code is renamed either way.
            await WorkspaceEdits.LandedAsync(recording, context.Say);
        }
        catch (WorkspaceEditFailed failed)
        {
            return RefactorOutcome.Refused(SharedWords.Failed(Renaming, failed.Why));
        }
        context.TellRenamed(old, name);
        List<RefactoredFile> changed = [.. edited.Where(f => !(context.Editors.Find(f.Path) is { } open && dropped.Contains(open.Name)))];
        Words renamedIn = changed.Count > 1 ? AssistWords.RenamedInFiles(changed.Count) : AssistWords.Renamed;
        Words said = dropped.Count > 0 ? Refusals.EditedMeanwhile(AssistWords.Renamed, dropped)
            : applied.Moved.Count > 0 ? AssistWords.ThenAlso(renamedIn, applied.Moved.Select(m => AssistWords.MovedTo(Words.Verbatim(Path.GetFileName(m.From)), Words.Verbatim(Path.GetFileName(m.To))))
                .Aggregate(AssistWords.CommaThen)) : renamedIn;
        if (applied.Unmoved is { } unmoved)
        {
            said = AssistWords.ButAlso(said, dropped.Count > 0 ? "and" : "but", unmoved);
        }
        if (enginesUnfollowed is not null || left.Count > 0)
        {
            said = AssistWords.ThenAlso(said, enginesUnfollowed ?? Words.Verbatim(string.Join("; ", left)));
        }
        if (stays is not null)
        {
            said = AssistWords.ThenAlso(said, stays);
        }
        return new RefactorOutcome(said, null, [.. changed, .. applied.Moved.Select(m => new RefactoredFile(m.From, RefactoredChange.Moved, [], m.To))], dropped) { Unmoved = applied.Unmoved };
    }

    /// <summary>What a type's rename to <paramref name="name"/> takes along, Rename's and a code action's alike: the
    /// <c>x:Class</c> naming it, where the edit does not change it already; its files named after it when
    /// <paramref name="renameFiles"/>, and the markup its class is made with (<see cref="TypeRename.MarkupAsync"/>), each but
    /// those the edit moves itself. The edit with them, and the moves.</summary>
    private async Task<TakenAlong> TakenAlongAsync(TypeRename.Named type, string name, bool renameFiles, System.Text.Json.JsonElement edit, Asked? asked)
    {
        TypeRename.Markup markup = await TypeRename.MarkupAsync(context.Xaml?.Invoke(), type, name, renameFiles);
        if (markup.ClassFile is { } xaml && type.FullName is { } fullName && TypeRename.ClassEdit(xaml, WorkspaceEdits.Answered(context.Editors, asked)(xaml), fullName, name) is { } named
            && !WorkspaceEdits.Changes(edit, named.Path, named.Edit.Range))
        {
            edit = TypeRename.With(edit, named.Path, named.Edit);
        }
        IReadOnlyList<string> moved = WorkspaceEdits.Moved(edit);
        List<(string From, string To)> moves = [.. (renameFiles ? type.Files : []).Select(f => (From: f, To: TypeRename.Renamed(f, name))).Concat(markup.Moves)
            .Where(m => m.From != m.To && File.Exists(m.From) && !moved.Any(p => PathNames.Same(p, m.From))).Distinct()];
        // What is nested under one goes with it, as where the file is renamed: a form without its .resx doesn't open.
        foreach ((string from, string to) in moves.ToArray())
        {
            moves.AddRange(context.Nested(from, Path.GetFileName(to)).Where(n => File.Exists(n.From) && !moves.Any(m => PathNames.Same(m.From, n.From)) && !moved.Any(p => PathNames.Same(p, n.From))));
        }
        return new TakenAlong(edit, moves);
    }

    /// <summary>A rename's edit with what it takes along (a type's <see cref="TakenAlongAsync"/>, an action's views), and the files it moves.</summary>
    private sealed record TakenAlong(System.Text.Json.JsonElement Edit, IReadOnlyList<(string From, string To)> Moves);

    /// <summary>An edit made and its files moved, with the projects that name one following: what it came to, and why one could not follow.</summary>
    private async Task<(TypeRename.Applied Applied, Words? Unlisted)> AppliedAsync(System.Text.Json.JsonElement edit, List<(string From, string To)> moves, Asked? asked, List<string> dropped, CommandHistory.Recording recording)
    {
        TypeRename.Applied applied = new(0, [], null);
        Words? unlisted = null;
        await context.ChangeFilesAsync([.. WorkspaceEdits.Paths(edit), .. moves.SelectMany(m => new[] { m.From, m.To })], recording,
            () => applied = TypeRename.Apply(context.Editors, edit, moves, asked, dropped, recording,
                (moving, moved) => unlisted = context.FollowMoved([.. moved.Select(m => (m.From, PathNames.Canonical(m.To)))], moving)));
        return (applied, unlisted);
    }

    /// <summary>The game engines' projects following the files a change moved or deleted within its command: those its edit
    /// renamed and those a type's rename took along, their companions with them (<see cref="CSharpAssist.MovesFollowAsync"/>),
    /// the code that names a script moved (<see cref="CSharpAssist.ScriptsFollowAsync"/>), and the companions of those its edit deleted (<see cref="CSharpAssist.DeletesFollow"/>). Null once they follow, else
    /// why one could not.</summary>
    private async Task<Words?> EnginesFollowAsync(System.Text.Json.JsonElement edit, TypeRename.Applied applied, CommandHistory.Recording recording, List<string> left)
    {
        CSharpAssist csharp = context.Languages.CSharp;
        List<(string From, string To)> moved = [.. WorkspaceEdits.Renames(edit).Where(r => Path.Exists(r.To) && (!Path.Exists(r.From) || PathNames.Same(r.From, r.To)))
            .Concat(applied.Moved).Select(m => (m.From, PathNames.Canonical(m.To)))];
        return csharp.DeletesFollow([.. WorkspaceEdits.Deletes(edit).Where(d => !Path.Exists(d))], recording)
            ?? await csharp.MovesFollowAsync(moved, recording, left) ?? await csharp.ScriptsFollowAsync(moved, recording, left);
    }

    /// <summary>A GDScript's member renamed from where its script declares it, as Rename there renames it: the script lent
    /// with no tab where none shows it, renamed by Passenger's reading, else once Godot's server reads it, within
    /// <see cref="ScriptServed"/>.</summary>
    private async Task<RefactorOutcome> RenameInScriptAsync(string script, int offset, string name, Patience? patience)
    {
        (OpenDocument document, IDisposable hold) = context.Editors.Lend(script);
        using (hold)
        {
            if (await GDScriptRenameAsync(document, offset, name, patience: patience) is { } scripted)
            {
                return scripted;
            }
            Deadline until = Deadline.In(Waits.Of(ScriptServed));
            if (context.WebOf(document) is { Lsp: null })
            {
                context.Say(AssistWords.WaitsForGodotServer(Words.Verbatim(document.Name)));
            }
            while (context.WebOf(document) is { Lsp: null } && context.Web?.Invoke()?.CannotStart(document) == false && !until.Passed)
            {
                // Looked at every 50 ms: a web server's document comes as the server starts, raising nothing.
                await Task.Delay(50);
            }
            if (context.WebOf(document)?.Lsp is null)
            {
                return RefactorOutcome.Refused(Refusals.NotApplied(Renaming, context.Web?.Invoke()?.Unready(AssistWords.RenamingItsMembers, document)
                    ?? AssistWords.NoServerReads(Words.Verbatim(document.Name))));
            }
            return await RenameSymbolAsync(document, offset, name, renameFiles: false, patience);
        }
    }

    /// <summary>How long a rename from a C# string waits for Godot's server to read the script declaring the member, its
    /// editor started for it where none runs.</summary>
    private static readonly TimeSpan ScriptServed = TimeSpan.FromSeconds(90);

    /// <summary>Reformat Code laid out a whole file, as the person or an agent asked of it.</summary>
    public event EventHandler<OpenDocument>? ReformattedWhole;

    public async Task Reformat()
    {
        using (BackgroundWork.Scope())
        {
            await LayOutShownAsync(Tidying.Reformat);
        }
    }

    /// <summary>Reformat Code or Code Cleanup on the file shown, held as the action's work from its first moment until it is
    /// done, which it tells what it came to: laid out or not, or why not.</summary>
    private async Task LayOutShownAsync(Tidying kind)
    {
        if (context.Editors.Active is not { } document)
        {
            return;
        }
        Words what = TitleOf(kind);
        Words name = Words.Verbatim(document.Name);
        using Working? working = context.Work?.Begin(ActionOf(kind), kind == Tidying.Cleanup ? AssistWords.CleaningUp(name) : AssistWords.Reformatting(name), stoppable: false);
        Words? unready = null;
        LspDocument? Server()
        {
            unready = context.Unready(what);
            if (unready is not null)
            {
                context.Say(unready);
            }
            return context.Ask();
        }
        try
        {
            // Code Cleanup is the whole file's, but of markup, which it lays out alone.
            TextRange? within = kind == Tidying.Reformat || XamlAssist.LaysOut(document.Path) ? Selected(document) : null;
            Task<LspDocument?> Asked() => Task.FromResult(Server());
            if (await (kind == Tidying.Cleanup ? CleanUpAsync(document, Asked, within) : ReformatAsync(document, within, Asked)) is { } done)
            {
                context.Say(done.Said);
                working?.Tell(done.Applied, done.Said);
                if (done.Applied && within is null && kind == Tidying.Reformat)
                {
                    ReformattedWhole?.Invoke(this, document);
                }
            }
            else if (unready is not null)
            {
                working?.Tell(false, unready);
            }
        }
        catch (LanguageServerFailed failed)
        {
            context.Failed(what, failed);
            working?.Tell(false, SharedWords.Failed(what, failed.Why));
        }
    }

    /// <summary>Vim's =: each stretch of the file's lines laid out as Reformat Code lays out a selection, the last first so
    /// the lines above stay where they were, all one step of undo where nothing else made one meanwhile, then each caret on
    /// its line at the column = kept for it (<paramref name="columns"/>), its first non-blank where none was kept (Auto-Indent
    /// Lines); what it came to said and given back, changed where any stretch was, not applied where the language server
    /// could not be asked (its words already said), null where nothing lays the file out or the server failed.</summary>
    internal async Task<Reformatted?> ReformatLinesAsync(OpenDocument document, IReadOnlyList<(int First, int Last)> lines, IReadOnlyList<int> columns)
    {
        using (BackgroundWork.Scope())
        {
            Reformatted? done = null;
            Words? unasked = null;
            try
            {
                // dotnet format lays out the whole file, once for every stretch.
                if (UsesDotnetFormat(document))
                {
                    lines = lines.Count > 0 ? [lines[^1]] : lines;
                }
                long place = document.Text.UndoPlace;
                int laid = 0;
                for (int i = lines.Count - 1; i >= 0; i--)
                {
                    TextSnapshot text = document.Text.Snapshot;
                    if (lines[i].Last >= text.LineCount)
                    {
                        continue;
                    }
                    TextRange range = TextRange.FromBounds(text.GetLineStart(lines[i].First), text.GetLine(lines[i].Last).End);
                    done = await ReformatAsync(document, range, () =>
                    {
                        LspDocument? lsp = context.Ask(ActionTitles.Reformat);
                        unasked = lsp is null ? context.Unready(ActionTitles.Reformat) : null;
                        return lsp;
                    });
                    if (done is not { Applied: true })
                    {
                        break;
                    }
                    laid += done.Changed ? 1 : 0;
                }
                if (laid > 1 && document.Text.UndoPlace - place == laid)
                {
                    document.Text.JoinUndoSince(place);
                }
                if (done is { Applied: true, Changed: false } && laid > 0)
                {
                    done = done with { Changed = true, Said = AssistWords.Reformatted };
                }
                if (context.Editors.Active == document)
                {
                    TextSnapshot after = document.Text.Snapshot;
                    bool breakEnds = Vim.KeepsFinalLineBreak(document.Text.Saved);
                    SelectionSet carets = Editor.Selections;
                    List<Selection> placed = [];
                    for (int i = 0; i < carets.Count; i++)
                    {
                        int line = after.GetLineFromOffset(Math.Min(carets.Items[i].Caret, after.Length));
                        placed.Add(Selection.At(i < columns.Count ? Vim.AtColumn(after, line, columns[i], Editor.Indent.TabWidth, breakEnds)
                            : Vim.Settled(after, TextNavigation.IndentEnd(after, after.GetLine(line)), breakEnds)));
                    }
                    Editor.Selections = SelectionSet.Create(placed, carets.PrimaryIndex);
                }
                if (done is not null)
                {
                    context.Say(done.Said);
                }
                return done ?? (unasked is { } why ? new Reformatted(false, false, why) : null);
            }
            catch (LanguageServerFailed failed)
            {
                context.Failed(ActionTitles.Reformat, failed);
                return null;
            }
        }
    }

    /// <summary>What Reformat Code came to: whether it was applied, whether it changed the text (not when the file was
    /// formatted already), and what to say of it, or why it was not applied.</summary>
    internal sealed record Reformatted(bool Applied, bool Changed, Words Said)
    {
        /// <summary>Why a file was not laid out, as <see cref="Refused"/> was told, or its usings alone were tidied; null where
        /// it was, or where <see cref="Said"/> alone says why.</summary>
        public Words? Why { get; init; }

        /// <summary>A reformat not applied, saying why.</summary>
        public static Reformatted Refused(Words what, Words why) => new(false, false, Refusals.NotApplied(what, why)) { Why = why };

        /// <summary>A reformat of a file shown read-only, refused whatever its formatter would make of it; null for a file
        /// that takes one.</summary>
        public static Reformatted? ReadOnly(OpenDocument document, Words what) =>
            document.ReadOnlyWhy is { } readOnly ? Refused(what, readOnly) : null;

        /// <summary>A reformat's edits, in the offsets of the text as <paramref name="asked"/> began, carried onto the open
        /// file as it is now and applied as one undoable edit; refused where the file is read-only or the code one changes
        /// was edited meanwhile, and no change where there are none or the file has closed.</summary>
        public static Reformatted Apply(EditorArea editors, OpenDocument document, ChangeTracker asked, IReadOnlyList<TextEdit> edits, Words what)
        {
            if (ReadOnly(document, what) is { } refused)
            {
                return refused;
            }
            if (edits.Count == 0 || !editors.Documents.Contains(document))
            {
                return new(true, false, AssistWords.AlreadyFormatted);
            }
            if (asked.Map(edits) is not { } mapped)
            {
                return Refused(what, AssistWords.CodeEditedMeanwhile);
            }
            WorkspaceEdits.ApplyTo(editors, document, mapped);
            return new(true, true, AssistWords.Reformatted);
        }
    }

    /// <summary>Reformat Code on a file, the window's and an agent's alike, as one undoable edit, only <paramref name="within"/>
    /// when given: XAML and XML by Passenger's own layout, a web language by the formatter its folder names (Oxfmt, Biome)
    /// or its project's Prettier where it formats it on Reformat Code, else the language <paramref name="server"/> gives,
    /// asked for only then; a read-only file refused before any is asked. Null with no server to ask, or once the file has
    /// closed.</summary>
    internal Task<Reformatted?> ReformatAsync(OpenDocument document, TextRange? within, Func<LspDocument?> server, CancellationToken cancel = default) =>
        ReformatAsync(document, within, () => Task.FromResult(server()), cancel);

    /// <summary><see cref="ReformatAsync(OpenDocument, TextRange?, Func{LspDocument?}, CancellationToken)"/> with a server
    /// that may be waited for, for Reformat Code or, as its last step, Code Cleanup (<paramref name="kind"/>).</summary>
    internal async Task<Reformatted?> ReformatAsync(OpenDocument document, TextRange? within, Func<Task<LspDocument?>> server, CancellationToken cancel = default,
        Tidying kind = Tidying.Reformat)
    {
        Words what = TitleOf(kind);
        if (Reformatted.ReadOnly(document, what) is { } refused)
        {
            return refused;
        }
        if (UsesDotnetFormat(document))
        {
            return await DotnetFormatOneAsync(document, kind, within is not null, cancel);
        }
        using ChangeTracker asked = new(document.Text);
        within = within is { } range ? WholeLines(document.Text.Snapshot, range) : null;
        if (await context.Languages.FormatAsync(document, within, what) is { } done)
        {
            return done;
        }
        if (document.Language.Told is not null)
        {
            // Its server holds it with its code blanked out, and would write it so.
            return Reformatted.Refused(what, Refusals.PageNotLaidOut);
        }
        return await server() is { } lsp ? await ServerFormatAsync(lsp, document, what, asked.MapRange(within), cancel) : null;
    }

    /// <summary>How long a save waits for a language server's layout before it goes on without it.</summary>
    private static readonly TimeSpan SaveLimit = TimeSpan.FromSeconds(3);

    /// <summary>How long Reformat on save waits for dotnet format, which loads the projects each time.</summary>
    private static readonly TimeSpan DotnetFormatLimit = TimeSpan.FromSeconds(60);

    /// <summary>Reformat on save: a changed file laid out whole as Reformat Code lays it out, as one undoable edit, its
    /// language server given <see cref="SaveLimit"/> to answer. Null once done, or where nothing lays the file out; else
    /// why it was left as it was, in the status bar's words, the save going on regardless.</summary>
    internal async Task<Words?> ReformatOnSaveAsync(OpenDocument document)
    {
        if (document.Language.Told is not null)
        {
            return null;
        }
        Words what = Settings.SettingsWords.ReformatOnSaveLabel;
        Words? unready = null;
        LspDocument? ServerOf()
        {
            IServerDocument? served = context.ServerOf(document);
            if (served is { Lsp: null })
            {
                unready = context.WebOf(document) is not null && context.Web?.Invoke() is { } web ? web.Unready(what, document)
                    : context.CSharp?.Unready(what, document);
            }
            return served?.Lsp;
        }
        using CancellationTokenSource limit = new();
        // dotnet format loads the projects first, and the file is saved before it runs.
        bool dotnet = UsesDotnetFormat(document);
        limit.CancelAfter(Waits.Of(dotnet ? DotnetFormatLimit : SaveLimit));
        try
        {
            return await ReformatAsync(document, null, ServerOf, limit.Token) switch
            {
                null => unready,
                { Applied: true } => null,
                { Why: { } why } => AssistWords.NotAppliedToFile(what, Words.Verbatim(document.Name), why),
                { } refused => refused.Said,
            };
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            return AssistWords.NotAppliedToFile(what, Words.Verbatim(document.Name), dotnet ? AssistWords.DotnetFormatUnfinished(Durations.Words(Waits.Of(DotnetFormatLimit)))
                : AssistWords.ServerUnanswered(Durations.Words(Waits.Of(SaveLimit))));
        }
        catch (LanguageServerFailed failed)
        {
            return SharedWords.Failed(what, failed.Why);
        }
    }

    /// <summary>Optimize imports on save: a changed C# file's unused usings removed and the rest sorted, as Optimize Imports
    /// does, its language server given <see cref="SaveLimit"/> to answer. Null once done, or where nothing serves the file;
    /// else why it was left as it was, in the status bar's words, the save going on regardless.</summary>
    internal async Task<Words?> OptimizeImportsOnSaveAsync(OpenDocument document)
    {
        Words what = Settings.SettingsWords.OptimizeImportsOnSaveLabel;
        if (context.ServerOf(document) is not { } served)
        {
            return null;
        }
        if (served.Lsp is not { } lsp)
        {
            return context.CSharp?.Unready(what, document);
        }
        Task tidying = TidyUsings(lsp, document);
        try
        {
            await tidying.WaitAsync(Waits.Of(SaveLimit));
            return null;
        }
        catch (TimeoutException)
        {
            // Its edits, should they come, are carried through what was typed as Optimize Imports' are.
            UnawaitedWork.Dismiss(tidying);
            return AssistWords.NotAppliedToFile(what, Words.Verbatim(document.Name), AssistWords.ServerUnanswered(Durations.Words(Waits.Of(SaveLimit))));
        }
        catch (LanguageServerFailed failed)
        {
            return SharedWords.Failed(what, failed.Why);
        }
    }

    /// <summary>A selection ending at a line's start, as one of whole lines does, kept to the lines before it: the line it
    /// ends at is not among those to lay out.</summary>
    private static TextRange WholeLines(TextSnapshot text, TextRange range)
    {
        int line = text.GetLineFromOffset(range.End);
        return line > 0 && range.End == text.GetLineStart(line) && text.GetLine(line - 1).End > range.Start
            ? TextRange.FromBounds(range.Start, text.GetLine(line - 1).End)
            : range;
    }

    /// <summary>The language server's formatting of a file, or of <paramref name="within"/> where the server formats a
    /// range (else the whole file, said), by its conventions as they stand (<see cref="OpenDocument.ReadConventions"/>),
    /// carried through what was typed as it worked, applied; null once the file has closed.</summary>
    private async Task<Reformatted?> ServerFormatAsync(LspDocument lsp, OpenDocument document, Words what, TextRange? within = null, CancellationToken cancel = default)
    {
        document.ReadConventions();
        using ChangeTracker asked = new(document.Text);
        bool whole = within is null || !lsp.FormatsRanges;
        IReadOnlyList<LspTextEdit> answer = within is { } range && !whole
            ? await lsp.FormatAsync(range, document.Indentation.Options, document.Conventions, cancel)
            : await lsp.FormatAsync(document.Indentation.Options, document.Conventions, cancel);
        if (!context.Editors.Documents.Contains(document))
        {
            return null;
        }
        Reformatted done = Laid(document, asked, answer, what, within, whole);
        return done.Applied && within is not null && whole ? done with { Said = AssistWords.WholeFileServer(done.Said) } : done;
    }

    /// <summary>One of the folder's formatters' layout of a file (Oxfmt's, Biome's), always of the whole file, by its
    /// conventions as they stand (<see cref="OpenDocument.ReadConventions"/>), carried through what was typed as it worked,
    /// applied; null where it lays none of the file out, or once the file has closed.</summary>
    internal async Task<Reformatted?> ToolFormatAsync(Web.ToolDocument tool, OpenDocument document, Words what, TextRange? within, CancellationToken cancel = default)
    {
        document.ReadConventions();
        using ChangeTracker asked = new(document.Text);
        if (await tool.FormatAsync(cancel) is not { } answer || !context.Editors.Documents.Contains(document))
        {
            return null;
        }
        Reformatted done = Laid(document, asked, answer, what, within, whole: true);
        return done.Applied && within is not null ? done with { Said = AssistWords.WholeFileTool(done.Said, Words.Verbatim(tool.Tool.Name)) } : done;
    }

    /// <summary>A server's layout of a file, in the text as <paramref name="asked"/> began, applied as one undoable edit:
    /// <paramref name="within"/>'s own lines alone where it formatted only them.</summary>
    private Reformatted Laid(OpenDocument document, ChangeTracker asked, IReadOnlyList<LspTextEdit> answer, Words what, TextRange? within, bool whole)
    {
        List<TextEdit> laid = WorkspaceEdits.Convert(asked.Snapshot, answer, asked.Document.LineEnding, document.Indentation.Options);
        if (within is { } kept && !whole)
        {
            // Only the selection's own lines are laid out: the line after it keeps its indentation.
            laid.RemoveAll(e => e.Start >= kept.End);
        }
        // The server's edits that come to nothing in the file's line breaks and indentation are no reformat.
        return Reformatted.Apply(context.Editors, document, asked, laid, what);
    }

    /// <summary>The selection a file's reformatting keeps to: the editor's, when it shows the file and something is selected.</summary>
    private TextRange? Selected(OpenDocument document) =>
        context.Editors.Active == document && !Editor.Selections.Primary.IsEmpty ? Editor.Selections.Primary.Range : null;

    public async Task Cleanup()
    {
        using (BackgroundWork.Scope())
        {
            await LayOutShownAsync(Tidying.Cleanup);
        }
    }

    /// <summary>Code Cleanup on a file, the window's and an agent's alike, wherever it is asked: in a file the C# server serves the
    /// unnecessary usings removed and the rest sorted first, then, unless <paramref name="layOut"/> is false, the file laid out
    /// as Reformat Code lays it out (<see cref="ReformatAsync(OpenDocument, TextRange?, Func{Task{LspDocument?}}, CancellationToken, Tidying)"/>);
    /// what it did said in the status bar's words. Null with no server to ask where it takes one, or once the file has closed.</summary>
    internal async Task<Reformatted?> CleanUpAsync(OpenDocument document, Func<Task<LspDocument?>> server, TextRange? within = null, bool layOut = true, CancellationToken cancel = default)
    {
        if (Reformatted.ReadOnly(document, ActionTitles.CodeCleanup) is { } refused)
        {
            return refused;
        }
        List<Words> done = [];
        if (context.CSharp?.For(document) is not null)
        {
            if (await server() is not { } lsp)
            {
                return null;
            }
            (bool removed, bool sorted) = await TidyUsings(lsp, document);
            if (removed)
            {
                done.Add(AssistWords.RemovedUnusedUsings);
            }
            if (sorted)
            {
                done.Add(AssistWords.SortedUsings);
            }
        }
        if (layOut)
        {
            Reformatted? laid = await ReformatAsync(document, within, server, cancel, Tidying.Cleanup);
            if (laid is not { Applied: true })
            {
                // The usings tidied stand, with why the rest does not.
                return laid is null || done.Count == 0 ? laid : new Reformatted(true, true, Clauses.Then(CleanedUp(done), laid.Said)) { Why = laid.Why ?? laid.Said };
            }
            if (laid.Changed)
            {
                done.Add(AssistWords.ReformattedClause);
            }
        }
        return new Reformatted(true, done.Count > 0, CleanedUp(done));
    }

    /// <summary>What Code Cleanup says it did to a file.</summary>
    private static Words CleanedUp(IReadOnlyList<Words> done) => done.Count == 0 ? AssistWords.AlreadyClean : AssistWords.CleanedUpDid(done.Aggregate(AssistWords.CommaThen));

    /// <summary>Runs the server's action of that title at a range, if it offers one; whether it did.</summary>
    private async Task<bool> ApplyNamed(LspDocument lsp, OpenDocument document, TextRange range, IReadOnlyList<Diagnostic> diagnostics, string title)
    {
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        IReadOnlyList<CodeAction> actions = await lsp.CodeActionsAsync(range, diagnostics);
        if (actions.FirstOrDefault(a => ServerTitles.Is(a.Title, title) && a.Disabled is null) is not { } action)
        {
            return false;
        }
        return await Apply(document, action, null, Words.Verbatim(title), asked, null);
    }

    /// <summary>A workspace edit applied, its open files' edits carried through what was typed since the request, as one
    /// command that Undo takes back whole (a fix all's files not open with it); one whose edited text changed meanwhile is
    /// left alone and named in the status bar. Whether every file took it, once those not open have landed.</summary>
    internal async Task<bool> ApplyWorkspaceAsync(System.Text.Json.JsonElement edit, Asked? asked, Words what)
    {
        RefactorOutcome made = await ApplyEditAsync(edit, asked, what, what);
        return Applied(made, what) && made.Left.Count == 0;
    }

    /// <summary>Whether an edit was made, saying why not, or the files it left as they were edited meanwhile.</summary>
    private bool Applied(RefactorOutcome made, Words what)
    {
        if (made.Problem is not null)
        {
            context.Say(made.Problem);
            return false;
        }
        if (made.Left.Count > 0)
        {
            context.Say(Refusals.NotAppliedEditedMeanwhile(what, made.Left));
        }
        return true;
    }

    /// <summary>A server's edit made as one command of Undo under <paramref name="title"/>, the window's and an agent's alike,
    /// what it makes, moves or deletes followed as a refactoring's are (<see cref="AssistContext.ChangeFilesAsync"/>), once
    /// its files have landed: the files it changed and moved and those it left, with that it is done when the status bar said
    /// it was waiting for one, or that a file could not follow its type, or why not, each said as <paramref name="what"/>. A
    /// type or member it renames carries what Rename's does (<see cref="CarriedByAsync"/>), and a type its files.</summary>
    internal async Task<RefactorOutcome> ApplyEditAsync(System.Text.Json.JsonElement edit, Asked? asked, Words title, Words what)
    {
        List<(string From, string To)> moves = [];
        TypeRename.Renames renames = await TypeRename.RenamedByAsync(context.Editors, edit, asked);
        Carried carried;
        try
        {
            carried = await CarriedByAsync(renames, asked);
        }
        catch (LanguageServerFailed failed)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(what, failed.Why));
        }
        if ((carried.Problem ?? await context.Languages.CSharp.GodotOutOfDateAsync(carried.Edits, asked, null)) is { } uncarried)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(what, uncarried));
        }
        if (carried.Edits.Count > 0)
        {
            edit = TypeRename.With(edit, carried.Edits);
        }
        foreach ((TypeRename.Named type, string name, _) in renames.Types)
        {
            TakenAlong along = await TakenAlongAsync(type, name, RenameSettings.RenameFiles, edit, asked);
            edit = along.Edit;
            moves.AddRange(along.Moves.Where(m => !moves.Any(n => PathNames.Same(n.From, m.From))));
        }
        List<string> dropped = [];
        IReadOnlyList<RefactoredFile> files = await WorkspaceEdits.FilesAsync(context.Editors, edit, asked);
        bool waited;
        TypeRename.Applied applied;
        List<string> left = [];
        Words? unfollowed;
        using CommandHistory.Recording recording = context.Editors.Commands.RecordWrites(title);
        try
        {
            (applied, Words? unlisted) = await AppliedAsync(edit, moves, asked, dropped, recording);
            unfollowed = await EnginesFollowAsync(edit, applied, recording, left) ?? unlisted;
            waited = await WorkspaceEdits.LandedAsync(recording, context.Say);
        }
        catch (WorkspaceEditFailed failed)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(what, failed.Why));
        }
        Words said = applied.Unmoved is { } unmoved ? AssistWords.MadeBut(what, unmoved)
            : (unfollowed ?? (left.Count > 0 ? Words.Verbatim(string.Join("; ", left)) : carried.Left)) is { } behind ? AssistWords.MadeBut(what, behind)
            : waited ? AssistWords.Done(what) : string.Empty;
        return new RefactorOutcome(said, null, [.. files, .. applied.Moved.Select(m => new RefactoredFile(m.From, RefactoredChange.Moved, [], m.To))], dropped) { Unmoved = applied.Unmoved };
    }
}
