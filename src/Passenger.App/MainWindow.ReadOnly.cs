using Avalonia.Controls;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>Clear Read-Only Status: a file marked read-only (a Perforce or TFVC file not checked out, one made a-w) is
/// never written by a save, on any system (<see cref="ReadOnlyFileException"/>). Its first edit asks whether to make it
/// writable; Save and Save All ask again of one still read-only; and closing the window with changes it cannot save
/// asks once whether to make them writable or close without them, rather than stay open.</summary>
public partial class MainWindow
{
    /// <summary>Files the person chose to close the window without saving.</summary>
    private readonly HashSet<OpenDocument> leftUnsaved = [];

    private bool askingWritable;

    /// <summary>Whether the window, closed, holds its close until the person says what to do with changes it could not save
    /// or with programs its close would stop, or until its saves still landing have landed, then closing or not itself (a
    /// quit it held carries on or is given up).</summary>
    internal bool ClosesLater { get; private set; }

    private void AddReadOnly() => Editors.Opened += (_, document) =>
    {
        bool modified = document.IsModified;
        document.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(OpenDocument.IsModified))
            {
                return;
            }
            bool was = modified;
            modified = document.IsModified;
            if (modified && !was && !document.IsReadOnly && ShareFiles.Is(document.Path))
            {
                IdeErrors.Observe(AskWritableOnShareAsync(document));
            }
            else if (modified && !was && !document.IsReadOnly && FileText.IsReadOnly(document.Path))
            {
                IdeErrors.Observe(MakeWritableAsync([document]));
            }
        };
    };

    /// <summary>Asks as <see cref="MakeWritableAsync"/> does of a share's file typed in, once its host has said it is read-only.</summary>
    private async Task AskWritableOnShareAsync(OpenDocument document)
    {
        if (await BackgroundWork.UnheldThread(() => FileText.IsReadOnly(document.Path)) && document.IsModified && Editors.Documents.Contains(document))
        {
            await MakeWritableAsync([document]);
        }
    }

    /// <summary>Asks whether to make read-only files writable, and makes them so when the person agrees; whether every one
    /// is writable now. Kept read-only, their changes stay unsaved in the editor, and each save says why.</summary>
    private async Task<bool> MakeWritableAsync(IReadOnlyList<OpenDocument> files)
    {
        if (askingWritable || files.Count == 0)
        {
            return false;
        }
        askingWritable = true;
        try
        {
            Words text = files.Count == 1 ? WindowWords.MakeWritableAsked(files[0].Name)
                : WindowWords.MakeWritableManyAsked(files.Select(f => Words.Verbatim(f.Name)).Aggregate(Clauses.Below));
            if (!await ConfirmAsync(WindowWords.ClearReadOnlyTitle, text, WindowWords.MakeWritable, null, lasting: false))
            {
                status.Text = (files.Count == 1 ? WindowWords.ReadOnlyNotSaved(files[0].Name) : WindowWords.ReadOnlyFilesNotSaved);
                return false;
            }
            return MakeWritable(files);
        }
        finally
        {
            askingWritable = false;
        }
    }

    private bool MakeWritable(IEnumerable<OpenDocument> files)
    {
        foreach (OpenDocument document in files)
        {
            try
            {
                FileText.MakeWritable(document.Path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                status.Text = WindowWords.NotMadeWritable(document.Name, RefusedException.Of(error));
                return false;
            }
        }
        return true;
    }

    /// <summary>Save or Save All left read-only files unsaved: asked, those made writable are saved now.</summary>
    private async Task SaveReadOnlyAsync(IEnumerable<OpenDocument> saving)
    {
        List<OpenDocument> locked = [.. saving.Where(d => d.IsModified && Editors.Documents.Contains(d) && FileText.IsReadOnly(d.Path))];
        if (await MakeWritableAsync(locked))
        {
            foreach (OpenDocument document in locked)
            {
                Editors.Save(document);
            }
        }
    }

    /// <summary>The window was closed with changes it could not save (read-only, or refused by the system): rather than
    /// staying open with no way to close, it asks once, Make Writable for read-only ones, else Close Without Saving them,
    /// or Cancel to keep it open with their changes; then it closes again, saving what it now can, and a quit it held
    /// carries on (<see cref="PassengerApp.Answered"/>).</summary>
    private async Task CloseUnsavedAsync(bool quit)
    {
        List<OpenDocument> unsaved = [.. Editors.Documents.Where(d => d.IsModified && !conflicted.Contains(d) && !leftUnsaved.Contains(d))];
        if (unsaved.Count == 0 || askingWritable)
        {
            return;
        }
        askingWritable = true;
        ClosesLater = true;
        Words? answer;
        List<OpenDocument> locked = [.. unsaved.Where(d => FileText.IsReadOnly(d.Path))];
        try
        {
            Words names = unsaved.Select(d => locked.Contains(d) ? WindowWords.ReadOnlyNamed(d.Name) : Words.Verbatim(d.Name)).Aggregate(Clauses.Below);
            answer = await new ChoiceDialog(locked.Count > 0 ? WindowWords.ClearReadOnlyTitle : WindowWords.UnsavedChangesTitle, WindowWords.ChangesNotSaved(unsaved.Count, names),
                locked.Count > 0 ? [WindowWords.MakeWritable, WindowWords.CloseWithoutSaving] : [WindowWords.CloseWithoutSaving], locked.Count > 0 ? WindowWords.MakeWritable : null)
                .ShowDialog<Words?>(this);
        }
        finally
        {
            askingWritable = false;
            ClosesLater = false;
        }
        bool closes = answer == WindowWords.CloseWithoutSaving || (answer == WindowWords.MakeWritable && MakeWritable(locked));
        if (answer == WindowWords.CloseWithoutSaving)
        {
            leftUnsaved.UnionWith(unsaved);
            unsavedTexts!.LetGo(unsaved);
        }
        if (quit)
        {
            PassengerApp.Answered(carryOn: closes);
        }
        else if (closes)
        {
            CloseAsAnswered();
        }
    }
}
