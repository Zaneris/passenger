using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>What a command writes over a file not open comes back by Undo byte for byte, one that holds no text never taken for one the
/// command made (#4189), and a command refused partway leaves it as it was, written or not; neither goes under edits not saved.</summary>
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
        Flow.StepApart<CommandBytesTests>("a revert of a closed file is undone to its encoding and byte order mark",
            t => t.A_revert_of_a_closed_file_is_undone_to_its_encoding_and_byte_order_mark());
        Flow.StepApart<CommandBytesTests>("a change is neither taken back nor made again under the edits of a file opened since",
            t => t.A_change_is_neither_taken_back_nor_made_again_under_the_edits_of_a_file_opened_since());
        Flow.StepApart<CommandBytesTests>("an open file a command writes several times on the disk is undone whole without what was typed meanwhile",
            t => t.An_open_file_a_command_writes_several_times_on_the_disk_is_undone_whole_without_what_was_typed_meanwhile());
        Flow.StepApart<CommandBytesTests>("the window closed while a change writes files closes once all are written, and closed again asks whether to stop it",
            t => t.The_window_closed_while_a_change_writes_files_closes_once_all_are_written_and_closed_again_asks_whether_to_stop_it());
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

    /// <summary>A closed file whose version reverted to is in another encoding, which can't hold what it says now (#4226).</summary>
    private void A_revert_of_a_closed_file_is_undone_to_its_encoding_and_byte_order_mark()
    {
        string file = TestFolders.Write(folder, "prices.txt", "first\n");
        byte[] old = [.. System.Text.Encoding.Latin1.GetBytes("caf\u00e9\n")], now = [.. System.Text.Encoding.Unicode.GetPreamble(), .. System.Text.Encoding.Unicode.GetBytes("\u20ac 5\n")];
        MainWindow window = Opened();
        Passenger.App.History.LocalHistory history = window.LocalHistory!;
        Ui.Settle();
        File.WriteAllBytes(file, old);
        Ui.WaitFor(() => history.Snapshot().Events.Any(e => e.Path == file), "the file first seen");
        File.WriteAllBytes(file, now);
        Ui.WaitFor(() => history.Snapshot().Events.Any(e => e is { Kind: Passenger.App.History.HistoryKind.Changed } && e.Path == file), "the change kept");
        long set = Passenger.App.History.HistoryRows.OfFile(history.Snapshot().Events, history.Snapshot().Known, file)[0].Set;
        Assert.Null(Ui.Await(window.RevertLocalHistoryAsync(file, set), "the revert"));
        Ui.WaitFor(() => File.ReadAllBytes(file).AsSpan().SequenceEqual(old), () => $"the revert written: {window.Status}");
        Undone(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllBytes(file).AsSpan().SequenceEqual(now), () => $"Undo to bring back each byte, in the encoding it had: {Convert.ToHexString(File.ReadAllBytes(file))}, {window.Status}");
        Undone(window, EditorActions.Redo);
        Ui.WaitFor(() => File.ReadAllBytes(file).AsSpan().SequenceEqual(old), () => $"Redo to revert again: {window.Status}");
        window.Close();
    }

    /// <summary>A file a command wrote while it was closed, opened and typed in since (#4228): Undo and Redo are refused naming it, and a
    /// command refused partway leaves it, each going on once the edits are gone.</summary>
    private void A_change_is_neither_taken_back_nor_made_again_under_the_edits_of_a_file_opened_since()
    {
        string file = TestFolders.Write(folder, "Till.txt", "Shop\n");
        MainWindow window = Opened();
        using (CommandHistory.Recording command = window.EditorArea.Commands.Record(Words.Verbatim("Rename")))
        {
            command.Change(file, text => text.Replace("Shop", "Store", StringComparison.Ordinal));
            Assert.Null(Ui.Await(command.WriteAsync(), "the change written"));
        }
        foreach ((string action, string there, string after) in new[] { (EditorActions.Undo, "Store\n", "Shop\n"), (EditorActions.Redo, "Shop\n", "Store\n") })
        {
            Passenger.App.Workspace.OpenDocument open = Edited(window, file);
            string typed = open.Text.Snapshot.ToString();
            bool redo = action == EditorActions.Redo;
            CommandHistory.Command command = (redo ? window.EditorArea.Commands.ToRedo(null) : window.EditorArea.Commands.ToUndo(null))!;
            Undone(window, action);
            Ui.Settle();
            Assert.Equal(there, File.ReadAllText(file));
            Assert.Equal(typed, open.Text.Snapshot.ToString());
            Assert.Equal(EditorWords.EditsNotSaved(open.Name), Ui.Await(window.EditorArea.Commands.BlockedAsync(command, redo), "why it can't be put"));
            window.EditorArea.Step(open, redo: false);
            Ui.Settle();
            Undone(window, action);
            Ui.WaitFor(() => File.ReadAllText(file) == after && open.Text.Snapshot.ToString() == after, () => $"the command put once the edits were taken back: {window.Status}");
            window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, open);
            Ui.Settle();
        }

        string watched = TestFolders.Write(folder, "Watched.txt", "Shop\n");
        using (CommandHistory.Recording command = window.EditorArea.Commands.RecordWrites(Words.Verbatim("Refused partway")))
        {
            command.Watch(watched);
            File.WriteAllText(watched, "Store\n");
            Edited(window, watched);
            Ui.Await(command.TakenBackAsync(Words.Verbatim("Refused")), "the command taken back");
        }
        Assert.Equal("Store\n", File.ReadAllText(watched));
        window.Close();
    }

    /// <summary>A command whose program writes an open file on the disk (#4238): each write one step for Undo, none where the last put the
    /// file back, and what the person types over it theirs to undo, the command waiting for it.</summary>
    private void An_open_file_a_command_writes_several_times_on_the_disk_is_undone_whole_without_what_was_typed_meanwhile()
    {
        string file = TestFolders.Write(folder, "Versions.txt", "A 1\nB 1\n");
        MainWindow window = Opened();
        window.OpenFile(file);
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument open = window.EditorArea.Find(file)!;
        CommandHistory commands = window.EditorArea.Commands;
        string Text() => open.Text.Snapshot.ToString();
        void Made(string name, bool typed, params string[] writes)
        {
            using CommandHistory.Recording command = commands.RecordWrites(Words.Verbatim(name));
            command.Also(new CommandHistory.Part(Words.Verbatim("a part"), _ => null, _ => Task.FromResult<Words?>(null)));
            foreach (string text in writes)
            {
                command.Watch(file);
                File.WriteAllText(file, text);
                window.FollowWritten([file]);
                if (typed)
                {
                    window.EditorArea.CodeEditor.Focus();
                    Ui.Type(window, "X", "X");
                }
                command.TakeOpen();
            }
        }

        Made("Put back", typed: false, "A 2\nB 1\n", "A 1\nB 1\n");
        Assert.Empty(commands.ToUndo(null)!.Texts);

        Made("Both", typed: false, "A 2\nB 1\n", "A 2\nB 2\n");
        Undone(window, EditorActions.Undo);
        Ui.WaitFor(() => Text() == "A 1\nB 1\n", () => $"one Undo to take back both writes: {Text()}");
        Undone(window, EditorActions.Redo);
        Ui.WaitFor(() => Text() == "A 2\nB 2\n", () => $"Redo to make both again: {Text()}");

        Made("Typed over", typed: true, "A 3\nB 2\n");
        CommandHistory.Command over = commands.ToUndo(null)!;
        string typedOver = Text();
        Undone(window, EditorActions.Undo);
        Ui.Settle();
        Assert.Equal(typedOver, Text());
        Assert.NotNull(Ui.Await(commands.BlockedAsync(over, redo: false), "what was typed over the command to hold its Undo"));
        window.EditorArea.Step(open, redo: false);
        Assert.Equal("A 3\nB 2\n", Text());
        Undone(window, EditorActions.Undo);
        Ui.WaitFor(() => Text() == "A 2\nB 2\n", () => $"the command's own write taken back once the typing was: {Text()}");
        window.Close();
    }

    /// <summary>A change of closed files held at its first write, in a window a person sees (#4230): closed again and the question answered no, the
    /// window stays and every file is written; closed once, it closes with every file written.</summary>
    private void The_window_closed_while_a_change_writes_files_closes_once_all_are_written_and_closed_again_asks_whether_to_stop_it()
    {
        string[] files = [.. Enumerable.Range(0, 5).Select(i => TestFolders.Write(folder, $"File{i}.txt", "One\n"))];
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, Unseen = false };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        int asked = 0;
        bool givenUp = false;
        window.Confirm = (_, _, _) =>
        {
            asked++;
            return Task.FromResult(false);
        };
        Written("One", "Two", () =>
        {
            window.Close();
            Assert.True(window.IsVisible && asked == 0, $"The window, closed while a change writes files, is {(window.IsVisible ? "open" : "closed")} and asked {asked} times");
            // Again by a quit, which the answer gives up with the close (#4242).
            Assert.False(PassengerApp.Quit(() => givenUp = true), "Passenger quit while a change writes files");
            Ui.PumpUntil(() => asked == 1, "the window, closed again, to ask whether to stop the change");
        });
        Ui.Settle();
        Assert.True(givenUp, "The person would not stop the change, and the quit that asked was never given up");
        Assert.True(window.IsVisible, "The window closed though the person would not stop the change");
        Written("Two", "Three", window.Close);
        Ui.PumpUntil(() => !window.IsVisible, "the window to close once the change was written");

        void Written(string was, string now, Action meanwhile)
        {
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task held = window.EditorArea.Commands.HoldNextWrite(release.Task), written;
            CommandHistory.Recording command = window.EditorArea.Commands.Record(Words.Verbatim("Replace"));
            Array.ForEach(files, file => command.Change(file, text => text.Replace(was, now, StringComparison.Ordinal)));
            command.Dispose();
            written = command.Ended;
            Ui.PumpUntil(() => held.IsCompleted, "the first write held");
            meanwhile();
            Assert.All(files, file => Assert.Equal(was + "\n", File.ReadAllText(file)));
            release.SetResult();
            Ui.PumpUntil(() => written.IsCompleted, "the change written");
            Assert.All(files, file => Assert.Equal(now + "\n", File.ReadAllText(file)));
        }
    }

    /// <summary>A file opened and typed in, not saved.</summary>
    private static Passenger.App.Workspace.OpenDocument Edited(MainWindow window, string path)
    {
        window.OpenFile(path);
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument open = window.EditorArea.Find(path)!;
        Ui.Type(window, "X", "X");
        Assert.True(open.IsModified, "Nothing was typed, so this shows nothing");
        return open;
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
