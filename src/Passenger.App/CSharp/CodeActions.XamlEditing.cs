using System.Text.Json;
using Passenger.App.Editors;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Syntax;

namespace Passenger.App.CSharp;

/// <summary>The XAML refactorings, Avalonia's and WPF's alike: Extract Resource and Extract Style with their dialogs, and
/// the one way a refactoring's or fix's changes to files are made. What changes more than one file, or makes one, is one
/// command Undo takes back whole.</summary>
internal sealed partial class CodeActions
{
    /// <summary>Extract Resource (Extract XAML Resource): the value at the caret to a keyed resource, through its
    /// dialog.</summary>
    public async Task ExtractResource()
    {
        Words name = ActionTitles.ExtractResource.TrimmedEnd('…');
        ExtractResourceDialog? dialog = null;
        // Held until the dialog shows, which then waits for the person.
        using (BackgroundWork.Scope())
        {
            if (await XamlAtCaret(name) is not ({ } file, int caret))
            {
                return;
            }
            (ExtractableValue? value, Words? why) = await BackgroundWork.Run(() => XamlRefactorings.ValueAt(file, caret));
            if (value is null)
            {
                context.Say(why ?? AssistWords.NotAvailableHere(name));
                return;
            }
            Func<string, string?> texts = context.Editors.Texts().Text;
            IReadOnlyList<ResourcePlace> places = await BackgroundWork.Run(() => XamlRefactorings.Places(file, styles: false, texts));
            dialog = new ExtractResourceDialog(value, places, key => XamlRefactorings.KeyProblem(file, key), async (key, place, everywhere) =>
            {
                Words? refused = await ApplyFileChangesAsync(name, XamlRefactorings.ExtractResource(file, value, key, place, everywhere));
                if (refused is null)
                {
                    int replaced = everywhere ? value.Uses.Count : 1;
                    context.Say(replaced > 1 ? AssistWords.ResourceExtractedUsed(Words.Verbatim(key), Words.Verbatim(place.Title), replaced)
                        : AssistWords.ResourceExtracted(Words.Verbatim(key), Words.Verbatim(place.Title)));
                }
                return refused;
            });
        }
        if (dialog is not null)
        {
            await ShowAsync(dialog);
        }
    }

    /// <summary>Extract Style (Extract XAML Style): the element's properties at the caret to a style, through its
    /// dialog.</summary>
    public async Task ExtractStyle()
    {
        Words name = ActionTitles.ExtractStyle.TrimmedEnd('…');
        ExtractStyleDialog? dialog = null;
        using (BackgroundWork.Scope())
        {
            if (await XamlAtCaret(name) is not ({ } file, int caret))
            {
                return;
            }
            (StyleSource? source, Words? why) = await BackgroundWork.Run(() => XamlRefactorings.StyleAt(file, caret));
            if (source is null)
            {
                context.Say(why ?? AssistWords.NotAvailableHere(name));
                return;
            }
            Func<string, string?> texts = context.Editors.Texts().Text;
            IReadOnlyList<ResourcePlace> places = await BackgroundWork.Run(() => XamlRefactorings.Places(file, styles: source.ByClass, texts));
            dialog = new ExtractStyleDialog(source, places, styleName => XamlRefactorings.StyleNameProblem(file, source, styleName), async (styleName, chosen, place) =>
            {
                Words? refused = await ApplyFileChangesAsync(name, XamlRefactorings.ExtractStyle(file, source, styleName, chosen, place));
                if (refused is null)
                {
                    context.Say(AssistWords.StyleExtracted(chosen.Count, Words.Verbatim(source.ElementName), Words.Verbatim(styleName), Words.Verbatim(place.Title)));
                }
                return refused;
            });
        }
        if (dialog is not null)
        {
            await ShowAsync(dialog);
        }
    }

    /// <summary>The shown XAML file read as it stands and the caret; null, said in the status bar for
    /// <paramref name="what"/>, for a file that is not XAML of a project Passenger reads.</summary>
    private async Task<(XamlFile? File, int Caret)> XamlAtCaret(Words what)
    {
        if (context.XamlCurrent is not { } xaml || context.Editors.Active is not { } document)
        {
            context.Say(AssistWords.WorksInXaml(what));
            return (null, 0);
        }
        int caret = context.Caret;
        if (await xaml.FileAsync() is not { } file)
        {
            context.Say(AssistWords.XamlNotRead(what));
            return (null, 0);
        }
        return context.Editors.Active == document ? (file, caret) : (null, 0);
    }

    /// <summary>A refactoring's or fix's changes to files made in the command <paramref name="recording"/> follows (XAML's, an
    /// Aspire parameter's value set; Undo takes back every file, a file made included): each file's edits made from its text
    /// as it is now, open or on disk, those not open written before the window follows them. Null once made; else why not.</summary>
    private async Task<Words?> ChangeFilesAsync(Words name, IReadOnlyList<XamlFileChange> changes, CommandHistory.Recording recording)
    {
        List<object> documentChanges = [];
        foreach (XamlFileChange change in changes)
        {
            string uri = DocumentUris.FromPath(change.Path);
            if (change.Made is { } made)
            {
                if (File.Exists(change.Path) || context.Editors.Find(change.Path) is not null)
                {
                    return AssistWords.AlreadyThere(Words.Verbatim(Path.GetFileName(change.Path)));
                }
                documentChanges.Add(new { kind = "create", uri });
                documentChanges.Add(new { textDocument = new { uri }, edits = new[] { new LspTextEdit(new LspRange(new LspPosition(0, 0), new LspPosition(0, 0)), made) } });
                continue;
            }
            string text = context.ReadOpenOrDisk(change.Path);
            IReadOnlyList<TextEdit> edits = change.Edits?.Invoke(text) ?? [];
            if (edits.Count == 0)
            {
                return AssistWords.NoLongerAsFound(Words.Verbatim(Path.GetFileName(change.Path)), name);
            }
            documentChanges.Add(new { textDocument = new { uri }, edits = ServerPlaces.EditsOf(TextSnapshot.From(text), edits) });
        }
        JsonElement edit = JsonSerializer.SerializeToElement(new { documentChanges }, Json.Options);
        List<string> dropped = [];
        try
        {
            await context.ChangeFilesAsync([.. changes.Select(c => c.Path)], recording, () => TypeRename.Apply(context.Editors, edit, [], null, dropped, recording));
        }
        catch (WorkspaceEditFailed failed)
        {
            return Words.Verbatim(failed.Message);
        }
        return dropped.Count > 0 ? Refusals.NotAppliedEditedMeanwhile(name, dropped) : null;
    }

    /// <summary><see cref="ChangeFilesAsync"/> as one command, answered once the files not open it wrote have landed, the
    /// status bar saying meanwhile which another program holds (<see cref="CommandHistory.Recording.LandedAsync"/>).
    /// Null once made; else why not, all it did taken back where a file was refused.</summary>
    internal async Task<Words?> ApplyFileChangesAsync(Words name, IReadOnlyList<XamlFileChange> changes)
    {
        using CommandHistory.Recording recording = context.Editors.Commands.Record(name);
        if (await ChangeFilesAsync(name, changes, recording) is { } refused)
        {
            return refused;
        }
        return await recording.LandedAsync(context.Say) is [(string path, Exception why), ..]
            ? await recording.TakenBackAsync(WorkspaceEdits.Unwritten(path, why)) : null;
    }

    /// <summary>The refactorings offered at the caret of a XAML file (Refactor This, and after the fixes in Show
    /// Context Actions): Extract Resource on a value, Extract Style on an element.</summary>
    internal static IReadOnlyList<Choice> XamlRefactoringsAt(XamlFile file, int caret)
    {
        List<Choice> offered = [];
        if (XamlRefactorings.ValueAt(file, caret).Value is { } value)
        {
            offered.Add(new Choice(ActionTitles.ExtractResource, Words.Verbatim(value.Property), XamlRefactoring.Resource));
        }
        if (XamlRefactorings.StyleAt(file, caret).Source is { } source)
        {
            offered.Add(new Choice(ActionTitles.ExtractStyle, Words.Verbatim(source.ElementName), XamlRefactoring.Style));
        }
        return offered;
    }

    /// <summary>A XAML refactoring chosen from a list, run as its action would.</summary>
    internal Task RunXamlRefactoring(XamlRefactoring chosen) => chosen switch
    {
        XamlRefactoring.Resource => ExtractResource(),
        XamlRefactoring.Style => ExtractStyle(),
        _ => popups.Carried(ActionTitles.Rename.TrimmedEnd('…'), () =>
        {
            Rename();
            return Task.CompletedTask;
        }, closeModal: false),
    };

    internal enum XamlRefactoring
    {
        Resource,
        Style,
        Rename,
    }
}
