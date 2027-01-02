using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>An open text file whose disk's bytes become binary (#4088): its tab shows them as it does any binary file's, and nothing ever writes
/// an empty text over them.</summary>
public sealed class BecameBinaryTests : IDisposable
{
    private const string Text = "one\ntwo\n";

    private static readonly byte[] Committed = [(byte)'a', 0, (byte)'b', 0, (byte)'\n', 0, 0xFF];

    private readonly string folder = PathNames.Canonical(TestFolders.Create("became-binary-"));

    private string Data => Path.Combine(folder, "data.txt");

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void An_open_file_that_became_binary_is_shown_as_its_bytes_and_never_written_empty()
    {
        Flow.StepApart<BecameBinaryTests>("a rollback to a binary version leaves its bytes on disk through save Undo and Redo",
            t => t.A_rollback_to_a_binary_version_leaves_its_bytes_on_disk_through_save_Undo_and_Redo());
        Flow.StepApart<BecameBinaryTests>("a file another program made binary or text again is shown as what it is and edits over it are asked about",
            t => t.A_file_another_program_made_binary_or_text_again_is_shown_as_what_it_is_and_edits_over_it_are_asked_about());
    }

    private void A_rollback_to_a_binary_version_leaves_its_bytes_on_disk_through_save_Undo_and_Redo()
    {
        File.WriteAllBytes(Data, Committed);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "first\n");
        TestGit.Init(folder);
        File.WriteAllText(Data, Text);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "second\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.OpenFile(Path.Combine(folder, "notes.txt"));
        window.OpenFile(Data);
        Ui.WaitFor(() => window.Vcs.Changes.Count == 2, "both changes listed");
        window.Perform(AppActions.ShowCommit);
        Ui.WaitFor(() => window.CommitView.Chosen.Count == 2, "both files ticked");
        ListBox list = window.CommitView.GetVisualDescendants().OfType<ListBox>().First(l => l.ItemsSource == window.CommitView.Rows);
        Ui.Click(Ui.Row(list, window.CommitView.Rows.OfType<CommitRow>().First()));
        Ui.Press(window, Ui.Command("A"));
        Assert.Equal(2, window.CommitView.SelectedChanges.Count);

        Assert.Null(window.Actions.Run(AppActions.Rollback));
        Ui.WaitFor(() => window.Vcs.Changes.Count == 0, () => $"the files rolled back: {window.Status}");
        ShowsBytes(window, "the rollback");

        Undone(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(Data) == Text && Shown(window) is { HoldsText: true, IsModified: false } back && back.Text.Snapshot.ToString() == Text,
            () => $"Undo to bring the text back in the file and its tab: {window.Status}");
        Assert.Equal("second\n", File.ReadAllText(Path.Combine(folder, "notes.txt")));
        Undone(window, EditorActions.Redo);
        Ui.WaitFor(() => File.ReadAllText(Path.Combine(folder, "notes.txt")) == "first\n" && File.ReadAllBytes(Data).AsSpan().SequenceEqual(Committed), () => $"Redo to put the committed bytes back: {window.Status}");
        ShowsBytes(window, "Redo");
        window.Close();
    }

    private void A_file_another_program_made_binary_or_text_again_is_shown_as_what_it_is_and_edits_over_it_are_asked_about()
    {
        File.WriteAllText(Data, Text);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(Data);
        Ui.Settle();
        File.WriteAllBytes(Data, Committed);
        ShowsBytes(window, "another program");
        File.WriteAllText(Data, Text);
        Ui.WaitFor(() => Shown(window) is { HoldsText: true } back && back.Text.Snapshot.ToString() == Text, "the tab showing the text the file has again");

        // Edits made here are never written over such bytes unasked.
        List<OpenDocument> asked = [];
        window.EditorArea.SaveConflicted += (_, document) => asked.Add(document);
        window.EditorArea.CodeEditor.Focus();
        window.AskConflict = _ => Task.FromResult<bool?>(null);
        window.KeyTextInput("typed ");
        File.WriteAllBytes(Data, Committed);
        window.EditorArea.SaveAll();
        Ui.Settle();
        Assert.True(File.ReadAllBytes(Data).AsSpan().SequenceEqual(Committed), "A save wrote the edits over bytes another program had put there, without a question");
        Assert.NotEmpty(asked);
        window.AskConflict = _ => Task.FromResult<bool?>(true);
        window.EditorArea.Save(Shown(window)!);
        ShowsBytes(window, "the disk's version chosen");
        window.Close();
    }

    private OpenDocument? Shown(MainWindow window) => window.EditorArea.Documents.SingleOrDefault(d => PathNames.Same(d.Path, Data));

    /// <summary>The file's tab shows its bytes, unmodified, and saving everything leaves them.</summary>
    private void ShowsBytes(MainWindow window, string after)
    {
        Ui.WaitFor(() => Shown(window) is { IsBinary: true, IsModified: false }, () => $"the tab showing the bytes after {after}: {window.Status}");
        window.EditorArea.SaveAll();
        Ui.Settle();
        Assert.True(File.ReadAllBytes(Data).AsSpan().SequenceEqual(Committed), $"After {after} a save left {new FileInfo(Data).Length} bytes of the file's {Committed.Length}");
        Assert.True(window.EditorArea.HasTab(Shown(window)!), $"After {after} the file has no tab");
    }

    private static void Undone(MainWindow window, string action)
    {
        window.Perform(AppActions.FocusExplorer);
        Ui.Run(window, action);
    }
}
