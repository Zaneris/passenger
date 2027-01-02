using System.Globalization;
using Avalonia.Controls;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>The refactorings that ask their options in a dialog of their own: Change Signature, Extract Interface, Move
/// to Another File and Move to Namespace, Pull Members Up and Push Members Down. Each asks Passenger's extension in the
/// language server what is at the caret, shows its dialog, and on Next has the extension compute the change, which is
/// applied as one command that Undo takes back whole, the files it makes included. The making is a method of its own
/// per refactoring (<see cref="ChangeSignatureAsync"/>...), which an agent's refactor tool calls with the dialog's
/// options.</summary>
internal sealed partial class CodeActions
{
    public Task ChangeSignature() => DialogAsync<Signature>(ActionTitles.ChangeSignature.TrimmedEnd('…'), Handlers.DescribeSignature, s => s.Problem?.Said,
        (signature, document, caret) => new ChangeSignatureDialog(signature, (method, returnType, parameters) =>
            Shown(context.PatientlyAsync(AppActions.ChangeSignature, patience => ChangeSignatureAsync(document, caret.Offset, signature, method, returnType, parameters, patience)))));

    public Task ExtractInterface() => DialogAsync<InterfaceSource>(ActionTitles.ExtractInterface.TrimmedEnd('…'), Handlers.DescribeInterface, s => s.Problem?.Said,
        (source, document, caret) => new ExtractInterfaceDialog(source, (interfaceName, file, members) =>
            Shown(context.PatientlyAsync(AppActions.ExtractInterface, patience => ExtractInterfaceAsync(document, caret.Offset, source, interfaceName, file, members, patience)))));

    /// <summary>A refactoring's dialog over what the extension says is at the caret (<see cref="DescribeAsync{T}"/>), the caret
    /// followed while it shows; where that says why the refactoring can't be made there, that is said instead.</summary>
    private async Task DialogAsync<T>(Words name, string handler, Func<T, Words?> problem, Func<T, OpenDocument, FollowedCaret, RefactoringDialog> dialog) where T : class
    {
        if (await DescribeAsync<T>(name, handler) is not ({ } found, { } document, { } caret))
        {
            return;
        }
        using (caret)
        {
            if (problem(found) is { } said)
            {
                context.Say(said);
                return;
            }
            await ShowAsync(dialog(found, document, caret));
        }
    }

    /// <summary>Move on a type: a list of where it can go, then the dialog of the one chosen.</summary>
    public async Task Move()
    {
        Words name = ActionTitles.Move.TrimmedEnd('…');
        LatestAsk.Ask ask = AskAtCaret();
        if (await DescribeAsync<TypeSource>(name, Handlers.DescribeType) is not ({ } type, { } document, { } caret))
        {
            return;
        }
        if (!ask.Open())
        {
            caret.Dispose();
            return;
        }
        if (type.Problem is { } problem)
        {
            caret.Dispose();
            context.Say(problem.Said);
            return;
        }
        popups.ShowModal(new ChoicePopup(AssistWords.MoveType(Words.Verbatim(type.Kind), Words.Verbatim(type.Name)),
            [new Choice(AssistWords.MoveToAnotherFileAsks, string.Empty, true, Mnemonic: '1'), new Choice(AssistWords.MoveToNamespaceAsks, string.Empty, false, Mnemonic: '2')]),
            caret.Offset, name, chosen =>
            {
                if (chosen?.Value is not bool toFile)
                {
                    return Task.CompletedTask;
                }
                // Not awaited: the list's choice is work a screenshot waits for, and the dialog waits for the person.
                IdeErrors.Observe(MoveAsync(type, document, new FollowedCaret(new ChangeTracker(document.Text), caret.Offset), toFile));
                return Task.CompletedTask;
            });
        // The list's own let go as it closes, however it closes: a choice follows the caret on from there with one of its own.
        popups.WhenClosed(caret.Dispose);
    }

    private async Task MoveAsync(TypeSource type, OpenDocument document, FollowedCaret caret, bool toFile)
    {
        using (caret)
        {
            await ShowAsync(toFile
                ? MoveTypeDialog.ToFile(type, Path.GetDirectoryName(document.Path)!, file => Shown(context.PatientlyAsync(AppActions.Move, patience => MoveTypeToFileAsync(document, caret.Offset, type, file, patience))))
                : MoveTypeDialog.ToNamespace(type, space => Shown(context.PatientlyAsync(AppActions.Move, patience => MoveTypeToNamespaceAsync(document, caret.Offset, type, space, patience)))));
        }
    }

    /// <summary>Pull Members Up (to a base type in the solution) or Push Members Down (to the classes derived from the
    /// one at the caret).</summary>
    public Task MoveMembers(bool up) => DialogAsync<Hierarchy>((up ? ActionTitles.PullMembersUp : ActionTitles.PushMembersDown).TrimmedEnd('…'), Handlers.DescribeHierarchy,
        hierarchy => MembersMoveProblem(hierarchy, up), (hierarchy, document, caret) =>
        {
            Func<string, IReadOnlyList<string>, IReadOnlyList<string>, Task<Words?>> make = (target, members, made) =>
                Shown(context.PatientlyAsync(up ? AppActions.PullMembersUp : AppActions.PushMembersDown, patience => MoveMembersAsync(document, caret.Offset, hierarchy, up, target, members, made, patience)));
            return up ? MembersMoveDialog.PullUp(hierarchy, make) : MembersMoveDialog.PushDown(hierarchy, make);
        });


    /// <summary>What Passenger's extension says is at a place of a file for a refactoring, as its dialog would show it: the
    /// method Change Signature changes (<see cref="Handlers.DescribeSignature"/>), the type Extract Interface or Move takes,
    /// the hierarchy Pull Members Up and Push Members Down move members in.</summary>
    public static Task<T> DescribeAtAsync<T>(LspDocument lsp, int offset, string handler) where T : class =>
        lsp.ExtensionAsync<T>(handler, new Roslyn.Extension.Caret(lsp.PlaceOf(offset)));

    /// <summary>Those of Passenger's own refactorings that have something to make at an offset of a C# file, as Refactor This
    /// lists them: each that asks the extension what is there before its dialog opens (Change Signature, Extract Interface,
    /// Move, Pull Members Up, Push Members Down), and Safe Delete, which first finds the declaration to take out, is asked that
    /// same question first and left out where the answer says why it cannot; the rest are listed as they are. One the server
    /// could not answer for is listed, its own run saying why.</summary>
    private async Task<IReadOnlyList<OwnRefactoring>> FittingAsync(IReadOnlyList<OwnRefactoring> refactorings, LspDocument lsp, int offset)
    {
        Task<Hierarchy>? hierarchy = null;
        Words?[] whyNot = await Task.WhenAll(refactorings.Select(r => WhyNotAsync(r.Id)));
        return [.. refactorings.Where((_, i) => whyNot[i] is null)];

        async Task<Words?> WhyNotAsync(string id)
        {
            try
            {
                return id switch
                {
                    AppActions.ChangeSignature => (await DescribeAtAsync<Signature>(lsp, offset, Handlers.DescribeSignature)).Problem?.Said,
                    AppActions.ExtractInterface => (await DescribeAtAsync<InterfaceSource>(lsp, offset, Handlers.DescribeInterface)).Problem?.Said,
                    AppActions.Move => (await DescribeAtAsync<TypeSource>(lsp, offset, Handlers.DescribeType)).Problem?.Said,
                    // One question of the hierarchy answers both.
                    AppActions.PullMembersUp or AppActions.PushMembersDown => MembersMoveProblem(await (hierarchy ??= DescribeAtAsync<Hierarchy>(lsp, offset, Handlers.DescribeHierarchy)),
                        up: id == AppActions.PullMembersUp),
                    AppActions.SafeDelete => (await DeclaredAsync(lsp, offset)).WhyNot,
                    _ => null,
                };
            }
            catch (LanguageServerFailed)
            {
                return null;
            }
        }
    }

    /// <summary>Why Pull Members Up or Push Members Down has nothing to do for the type described, said before its
    /// dialog would open; null when it has.</summary>
    public static Words? MembersMoveProblem(Hierarchy hierarchy, bool up) => hierarchy.Problem is { } problem ? problem.Said
        : up && hierarchy.Bases.Count == 0 ? AssistWords.NoBaseToPullUpTo(Words.Verbatim(hierarchy.Type))
        : !up && hierarchy.Derived.Count == 0 ? AssistWords.NoClassToPushDownTo(Words.Verbatim(hierarchy.Type))
        : hierarchy.Members.Count == 0 ? AssistWords.NoMembersToMove(Words.Verbatim(hierarchy.Type))
        : null;

    /// <summary>Change Signature on the method or constructor at an offset of a file, given its new name, return type and
    /// parameters (each the one it was, or new with the value every call passes): the declaration, its family's and every
    /// call changed, as one command.</summary>
    public Task<RefactorOutcome> ChangeSignatureAsync(OpenDocument document, int offset, Signature signature, string method, string returnType, IReadOnlyList<ParameterChange> parameters,
        Patience? patience = null) =>
        MakeForUsesAsync(ActionTitles.ChangeSignature.TrimmedEnd('…'), document, offset,
            lsp => lsp.ExtensionAsync<Refactored>(Handlers.ChangeSignature, new SignatureChange(lsp.PlaceOf(offset), method, returnType, parameters)),
            files => AssistWords.SignatureChanged(Words.Verbatim(signature.Kind == "method" ? $"{signature.Container}.{method}" : signature.Container), files), patience);

    /// <summary>Extract Interface from the type at an offset: an interface of this name, in a new file of this name beside
    /// the type's, of the members chosen by their ids, which the type then implements.</summary>
    public Task<RefactorOutcome> ExtractInterfaceAsync(OpenDocument document, int offset, InterfaceSource source, string name, string file, IReadOnlyList<string> members,
        Patience? patience = null) =>
        MakeAsync(ActionTitles.ExtractInterface.TrimmedEnd('…'), document, offset,
            lsp => lsp.ExtensionAsync<Refactored>(Handlers.ExtractInterface, new InterfaceExtraction(lsp.PlaceOf(offset), name, file, members)),
            _ => AssistWords.InterfaceExtracted(Words.Verbatim(name), Words.Verbatim(source.Type), Words.Verbatim(file)), patience);

    /// <summary>Move to Another File: the type at an offset into a new file of this name beside its own.</summary>
    public Task<RefactorOutcome> MoveTypeToFileAsync(OpenDocument document, int offset, TypeSource type, string file, Patience? patience = null) =>
        MakeAsync(AssistWords.MoveToAnotherFile, document, offset,
            lsp => lsp.ExtensionAsync<Refactored>(Handlers.MoveTypeToFile, new TypeToFile(lsp.PlaceOf(offset), file)),
            _ => AssistWords.MovedToFile(Words.Verbatim(type.Kind), Words.Verbatim(type.Name), Words.Verbatim(file)), patience);

    /// <summary>Move to Namespace: the type at an offset into this namespace, the files that use it following.</summary>
    public Task<RefactorOutcome> MoveTypeToNamespaceAsync(OpenDocument document, int offset, TypeSource type, string space, Patience? patience = null) =>
        MakeForUsesAsync(AssistWords.MoveToNamespace, document, offset,
            lsp => lsp.ExtensionAsync<Refactored>(Handlers.MoveTypeToNamespace, new TypeToNamespace(lsp.PlaceOf(offset), space)),
            files => AssistWords.MovedToNamespace(Words.Verbatim(type.Kind), Words.Verbatim(type.Name), Words.Verbatim(space), files), patience);

    /// <summary>Pull Members Up (into the base type whose id is the target) or Push Members Down (into each derived class
    /// whose id is a line of it): the members chosen by their ids, those listed as made abstract left abstract where they
    /// stay.</summary>
    public Task<RefactorOutcome> MoveMembersAsync(OpenDocument document, int offset, Hierarchy hierarchy, bool up, string target, IReadOnlyList<string> members, IReadOnlyList<string> made,
        Patience? patience = null) =>
        MakeAsync((up ? ActionTitles.PullMembersUp : ActionTitles.PushMembersDown).TrimmedEnd('…'), document, offset,
            lsp => lsp.ExtensionAsync<Refactored>(up ? Handlers.PullMembersUp : Handlers.PushMembersDown, new MembersMove(lsp.PlaceOf(offset), target, members, made)),
            files => up
                ? AssistWords.MembersPulledUp(members.Count, Words.Verbatim(hierarchy.Type), Words.Verbatim(hierarchy.Bases.FirstOrDefault(b => b.Id == target)?.Text ?? target))
                : AssistWords.MembersPushedDown(members.Count, Words.Verbatim(hierarchy.Type), target.Split('\n').Length), patience);

    /// <summary>As <see cref="MakeAsync(Words, OpenDocument, int, Func{LspDocument, Task{Refactored}}, Func{int, Words}, Patience?)"/>, a
    /// refactoring that changes every use of the symbol at the offset, which says whose uses it did not reach.</summary>
    private Task<RefactorOutcome> MakeForUsesAsync(Words name, OpenDocument document, int offset, Func<LspDocument, Task<Refactored>> ask, Func<int, Words> done, Patience? patience)
    {
        Words? without = null;
        return MakeAsync(name, document, offset, async lsp =>
        {
            without = await lsp.DefinitionAsync(offset) is [{ } declared, ..] ? context.ChangedWithout(declared) : null;
            return await ask(lsp);
        }, files => With(done(files), without), patience);
    }

    /// <summary>What Passenger's extension says is at the caret for a refactoring, with the file and the caret followed from
    /// now; null, said in the status bar, when the server cannot be asked.</summary>
    private async Task<(T? Found, OpenDocument? Document, FollowedCaret? Caret)> DescribeAsync<T>(Words name, string handler) where T : class
    {
        if (context.Ask(name) is not { } lsp || context.Editors.Active is not { } document)
        {
            return (null, null, null);
        }
        FollowedCaret caret = new(new ChangeTracker(document.Text), context.Caret);
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            return (await DescribeAtAsync<T>(lsp, context.Caret, handler), document, caret);
        }
        catch (LanguageServerFailed failed)
        {
            caret.Dispose();
            context.Failed(name, failed);
            return (null, null, null);
        }
    }

    /// <summary>The work of the refactoring that asks in a dialog, under way until the dialog asks (<see cref="ShowAsync"/>).</summary>
    private Working? asking;

    /// <summary>A refactoring that asks the person in a dialog or a list, its work held under its action's id from its first
    /// moment until it asks or ends, so an agent's ide_action waits for what it reads first and hears what it asks.</summary>
    internal async Task AskingAsync(string id, Func<Task> refactor)
    {
        using Working? reading = context.Work?.Begin(id, AssistWords.ReadingCodeAtCaret, stoppable: false);
        asking = reading;
        try
        {
            await refactor();
        }
        finally
        {
            asking = null;
        }
    }

    internal async Task ShowAsync(RefactoringDialog dialog)
    {
        if (TopLevel.GetTopLevel(Editor) is Window owner)
        {
            Task<bool> asked = dialog.ShowDialog<bool>(owner);
            // The answer is the person's, however long they take: the work ends as the dialog asks.
            asking?.Dispose();
            await asked;
        }
    }

    /// <summary>A refactoring's outcome as its dialog takes it: what it said in the status bar once made, else why not, for
    /// the dialog to say.</summary>
    private async Task<Words?> Shown(Task<RefactorOutcome> making)
    {
        RefactorOutcome made = await making;
        if (made.Problem is null)
        {
            context.Say(made.Said);
        }
        return made.Problem;
    }

    /// <summary>A refactoring computed by Passenger's extension for a file and applied as one command, which Undo takes back
    /// whole: every file it changes, open or not, and every file it makes, once the files come under the projects the symbol
    /// at <paramref name="offset"/> reaches are in them. What it came to once the files not open it wrote have landed (<see
    /// cref="WorkspaceEdits.LandedAsync"/>): the files it changed and what to say of it, or why it was not made, a
    /// refusal for files the server had yet to read told its command's <paramref name="patience"/>.</summary>
    internal async Task<RefactorOutcome> MakeAsync(Words name, OpenDocument document, int offset, Func<LspDocument, Task<Refactored>> ask, Func<int, Words> done, Patience? patience)
    {
        try
        {
            int version = document.Text.Version;
            if (await context.TakenInAsync(document, () => offset) is { } unloaded)
            {
                return RefactorOutcome.Refused(Refusals.NotApplied(name, unloaded));
            }
            // The place it was given is in the text as it was before the wait.
            if (document.Text.Version != version)
            {
                return RefactorOutcome.Refused(Refusals.NotAppliedChangedWhileTakenIn(name, Words.Verbatim(document.Name)));
            }
            LspDocument lsp = context.Now(document);
            return await MadeAsync(name, lsp, () => ask(lsp), done, patience);
        }
        catch (LanguageServerFailed failed)
        {
            return RefactorOutcome.Refused(SharedWords.Failed(name, failed.Why));
        }
        catch (WorkspaceEditFailed failed)
        {
            return RefactorOutcome.Refused(RefusedException.Of(failed));
        }
    }

    /// <summary>As <see cref="MakeAsync(Words, OpenDocument, int, Func{LspDocument, Task{Refactored}}, Func{int, Words}, Patience?)"/>,
    /// for a refactoring asked of the solution rather than of a file open (a Godot scene's fix made in its script): every file
    /// it reaches written as the server read it.</summary>
    internal async Task<RefactorOutcome> MakeAsync(Words name, Func<Task<Refactored>> ask, Func<int, Words> done, Patience? patience)
    {
        try
        {
            return await MadeAsync(name, null, ask, done, patience);
        }
        catch (LanguageServerFailed failed)
        {
            return RefactorOutcome.Refused(SharedWords.Failed(name, failed.Why));
        }
        catch (WorkspaceEditFailed failed)
        {
            return RefactorOutcome.Refused(RefusedException.Of(failed));
        }
    }

    /// <summary>The extension's answer applied as one command, held to what the server read of the files it reaches
    /// (<paramref name="lsp"/>'s texts, where one is open, are told it).</summary>
    private async Task<RefactorOutcome> MadeAsync(Words name, LspDocument? lsp, Func<Task<Refactored>> ask, Func<int, Words> done, Patience? patience)
    {
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        Refactored made = await ask();
        if (made.Problem is { } problem)
        {
            return RefactorOutcome.Refused(problem.Said);
        }
        made = await context.Languages.Pages.WithPagesAsync(made, asked);
        made = await context.Languages.Xaml.WithXamlAsync(made, lsp is null ? null : DocumentUris.ToPath(lsp.Uri), asked, patience);
        if (context.CSharp?.Session?.Server.Feed is { } feed)
        {
            // What a web site's pages are written as is written anew of them.
            made = made with { Changes = [.. made.Changes.Where(c => !feed.IsWritten(c.Path))] };
        }
        if (made.Changes.Count == 0)
        {
            return new RefactorOutcome(AssistWords.ChangedNothing(name), null, [], []);
        }
        System.Text.Json.JsonElement edit = RoslynExtension.WorkspaceEdit(made);
        if (await WorkspaceEdits.StaleAsync(context.Editors, lsp, edit, asked.Since, patience) is { } stale)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(name, stale));
        }
        List<string> dropped = [];
        Func<string, TextSnapshot?> texts = WorkspaceEdits.Answered(context.Editors, asked);
        IReadOnlyList<RefactoredFile> files = await WorkspaceEdits.FilesAsync(context.Editors, edit, asked);
        List<UnchangedUse> unchanged = [.. (made.Left ?? []).Select(use => Unchanged(use, texts))];
        using CommandHistory.Recording recording = context.Editors.Commands.Record(name);
        await context.ChangeFilesAsync([.. made.Changes.Select(c => c.Path), .. WorkspaceEdits.Paths(edit)], recording,
            () => WorkspaceEdits.ApplyAsCommand(context.Editors, edit, recording, asked, dropped));
        await WorkspaceEdits.LandedAsync(recording, context.Say);
        // Counted by file: a file made is its creation and its text, which the edit counts apart.
        Words edited = Refusals.EditedMeanwhile(done(made.Changes.Count - dropped.Count), dropped);
        Words said = unchanged.Count == 0 ? edited
            : AssistWords.UsesLeft(edited, unchanged.Count, unchanged.Select(use => AssistWords.UseLeftAt(Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(use.Path)}:{use.Line}")), use.Why))
                .Reverse().Aggregate((rest, first) => ExtensionWords.Apart(first, rest)));
        return new RefactorOutcome(said, null, files, dropped) { Unchanged = unchanged };
    }

    /// <summary>A use the extension left as it was, at the editor's line and column in the file's text as it answered.</summary>
    private static UnchangedUse Unchanged(UseLeft use, Func<string, TextSnapshot?> texts)
    {
        string path = PathNames.Canonical(use.Path);
        TextPosition at = ServerPlaces.PositionOf(texts(path), new LspPosition(use.At.Line, use.At.Character));
        return new UnchangedUse(path, at.Line + 1, at.Column + 1, use.Why.Said);
    }

    /// <summary>Where the caret was as a refactoring was asked for, followed through what changes the file until its
    /// dialog is done.</summary>
    private sealed class FollowedCaret(ChangeTracker tracker, int offset) : IDisposable
    {
        public int Offset => tracker.MapOffset(offset);

        public void Dispose() => tracker.Dispose();
    }
}
