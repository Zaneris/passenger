using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A file that is there and holds no text is never taken for one a command made (#4189): what a command writes over it comes back by
/// Undo byte for byte, and a command refused partway leaves it as it was, written or not.</summary>
public sealed class CommandBytesTests : IDisposable
{
    private static readonly byte[] Binary = [(byte)'o', 0, (byte)'l', 0, (byte)'d', 0, 0xFF, 0xFE, 1];

    private readonly string folder = PathNames.Canonical(TestFolders.Create("command-bytes-"));

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void A_file_of_no_text_a_command_writes_over_comes_back_and_is_never_taken_for_one_it_made()
    {
        Flow.StepApart<CommandBytesTests>("an export over a binary file is one step of Undo which brings its bytes back",
            t => t.An_export_over_a_binary_file_is_one_step_of_Undo_which_brings_its_bytes_back());
        Flow.StepApart<CommandBytesTests>("Get from Branch refused partway leaves a binary file as it was written or not",
            t => t.Get_from_Branch_refused_partway_leaves_a_binary_file_as_it_was_written_or_not());
        Flow.StepApart<CommandBytesTests>("a binary file made or put in a texts place is undone and made again",
            t => t.A_binary_file_made_or_put_in_a_texts_place_is_undone_and_made_again());
        Flow.StepApart<CommandBytesTests>("a revert over a file that became binary is undone to its bytes",
            t => t.A_revert_over_a_file_that_became_binary_is_undone_to_its_bytes());
    }

    private void An_export_over_a_binary_file_is_one_step_of_Undo_which_brings_its_bytes_back()
    {
        string export = Path.Combine(folder, "breakpoints.json");
        string code = TestFolders.Write(folder, "One.cs", "class One\n{\n    int x = 1;\n}\n");
        foreach (bool shown in new[] { false, true })
        {
            File.WriteAllBytes(export, Binary);
            MainWindow window = Opened();
            window.Debugger.Breakpoints.Set(code, 2);
            if (shown)
            {
                window.OpenFile(export);
                Ui.Settle();
            }
            window.PickBreakpointsExport = () => Task.FromResult<string?>(export);
            Assert.True(window.Perform(AppActions.ExportBreakpoints), $"Export Breakpoints did not run: {window.Status}");
            Ui.WaitFor(() => !File.ReadAllBytes(export).AsSpan().SequenceEqual(Binary), () => $"the export: {window.Status}");
            byte[] exported = File.ReadAllBytes(export);
            Undone(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllBytes(export).AsSpan().SequenceEqual(Binary), () => $"Undo to bring the file the export replaced back: {window.Status}");
            Undone(window, EditorActions.Redo);
            Ui.WaitFor(() => File.ReadAllBytes(export).AsSpan().SequenceEqual(exported), () => $"Redo to export again: {window.Status}");
            window.Close();
        }
    }

    private void Get_from_Branch_refused_partway_leaves_a_binary_file_as_it_was_written_or_not()
    {
        string binary = TestFolders.Write(folder, "data.txt", "text\n");
        string locked = TestFolders.Write(folder, "locked.txt", "text\n");
        TestGit.Init(folder);
        File.WriteAllBytes(binary, Binary);
        File.WriteAllText(locked, "mine\n");
        MainWindow window = Opened();
        Ui.WaitFor(() => window.Vcs.Changes.Count == 2, "both changes listed");
        File.SetAttributes(locked, FileAttributes.ReadOnly);
        try
        {
            foreach (string[] order in new[] { new[] { binary, locked }, [locked, binary] })
            {
                VcsOutcome taken = Ui.Await(window.GetFromAsync("HEAD", "HEAD", [.. order.Select(p => (p, p, (string?)null))]), "Get from HEAD");
                Assert.False(taken.Succeeded, "A file that can't be written was taken from the branch, so this shows nothing");
                Ui.Settle();
                Assert.True(File.Exists(binary), $"A command taken back deleted a binary file that was there before it: {window.Status}");
                Assert.True(File.ReadAllBytes(binary).AsSpan().SequenceEqual(Binary), $"A command taken back left the binary file otherwise than it was: {window.Status}");
            }
        }
        finally
        {
            File.SetAttributes(locked, FileAttributes.Normal);
        }

        Assert.True(Ui.Await(window.GetFromAsync("HEAD", "HEAD", [(binary, binary, null), (locked, locked, null)]), "Get from HEAD").Succeeded, window.Status);
        Assert.Equal("text\n", File.ReadAllText(binary));
        Undone(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllBytes(binary).AsSpan().SequenceEqual(Binary) && File.ReadAllText(locked) == "mine\n", () => $"Undo to bring both files back: {window.Status}");
        window.Close();
    }

    private void A_binary_file_made_or_put_in_a_texts_place_is_undone_and_made_again()
    {
        string text = TestFolders.Write(folder, "table.csv", "a;b\r\n");
        string made = Path.Combine(folder, "pictures", "new.png");
        MainWindow window = Opened();
        foreach (bool refused in new[] { true, false })
        {
            using (CommandHistory.Recording command = window.EditorArea.Commands.RecordWrites(Words.Verbatim("Export")))
            {
                command.Watch(text);
                command.Watch(made);
                Directory.CreateDirectory(Path.GetDirectoryName(made)!);
                File.WriteAllBytes(text, Binary);
                File.WriteAllBytes(made, Binary);
                if (refused)
                {
                    Ui.Await(command.TakenBackAsync(Words.Verbatim("Refused")), "the command taken back");
                }
            }
            if (refused)
            {
                Assert.Equal("a;b\r\n", File.ReadAllText(text));
                Assert.False(Directory.Exists(Path.GetDirectoryName(made)), "A command taken back left the folder it made");
            }
        }
        Undone(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(text) == "a;b\r\n" && !Directory.Exists(Path.GetDirectoryName(made)), () => $"Undo to bring the text back and take the picture away: {window.Status}");
        Undone(window, EditorActions.Redo);
        Ui.WaitFor(() => File.Exists(made) && File.ReadAllBytes(made).AsSpan().SequenceEqual(Binary) && File.ReadAllBytes(text).AsSpan().SequenceEqual(Binary), () => $"Redo to make both again: {window.Status}");
        window.Close();
    }

    private void A_revert_over_a_file_that_became_binary_is_undone_to_its_bytes()
    {
        string file = TestFolders.Write(folder, "notes.txt", "first\n");
        MainWindow window = Opened();
        Passenger.App.History.LocalHistory history = window.LocalHistory!;
        Ui.Settle();
        File.WriteAllText(file, "second\n");
        Ui.WaitFor(() => history.Snapshot().Events.Any(e => e.Path == file), "the file first seen");
        File.WriteAllText(file, "third\n");
        Ui.WaitFor(() => history.Snapshot().Events.Any(e => e is { Kind: Passenger.App.History.HistoryKind.Changed } && e.Path == file), "the change kept");
        File.WriteAllBytes(file, Binary);
        Ui.Settle();
        long set = Passenger.App.History.HistoryRows.OfFile(history.Snapshot().Events, history.Snapshot().Known, file)[0].Set;
        Assert.Null(Ui.Await(window.RevertLocalHistoryAsync(file, set), "the revert"));
        Ui.WaitFor(() => !File.ReadAllBytes(file).AsSpan().SequenceEqual(Binary), () => $"the revert written: {window.Status}");
        Undone(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllBytes(file).AsSpan().SequenceEqual(Binary), () => $"Undo to bring the bytes back: {window.Status}");
        window.Close();
    }

    private MainWindow Opened()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        return window;
    }

    /// <summary>Undo or Redo with the keys in the Explorer, where a command is the one it takes.</summary>
    private static void Undone(MainWindow window, string action)
    {
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows[0]);
        Ui.Run(window, action);
    }
}
