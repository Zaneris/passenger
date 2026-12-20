using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Files through the whole window: opened from a folder or dropped from the file manager, edited, saved with the
/// platform's own Save shortcut, and written back the way they were stored, or as UTF-8 when that would lose a character.</summary>
[AboutMacOS]
public sealed partial class FileTests : IDisposable
{
    private readonly string folder = TestFolders.Create("test-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>The gate's nine checks that a save lands and never goes where it should not, as one flow: no link
    /// followed, a dropped file opened, closing and leaving saving every edit, a file another program reads saved, a
    /// read-only file never written unasked, and edits saved as the focus leaves or the IDE idles.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_saves_hold_as_one_flow()
    {
        Flow.StepApart<FileTests>("saving a file does not follow a planted temporary file link", t => t.Saving_a_file_does_not_follow_a_planted_temporary_file_link());
        Flow.StepApart<FileTests>("a save never writes through a link left where its temporary file would go", t => t.A_save_never_writes_through_a_link_left_where_its_temporary_file_would_go());
        Flow.StepApart<FileTests>("files dropped from the file manager open in the editor and a folder dropped on the Welcome screen opens", t => t.Files_dropped_from_the_file_manager_open_in_the_editor_and_a_folder_dropped_on_the_Welcome_screen_opens());
        Flow.StepApart<FileTests>("closing a tab or the window saves every unsaved edit without asking", t => t.Closing_a_tab_or_the_window_saves_every_unsaved_edit_without_asking());
        Flow.StepApart<FileTests>("a file another program reads without letting it be deleted is still saved and quitting goes ahead", t => t.A_file_another_program_reads_without_letting_it_be_deleted_is_still_saved_and_quitting_goes_ahead());
        Flow.StepApart<FileTests>("edits are saved when the focus goes to the terminal unless settings say not and before another folder opens", t => t.Edits_are_saved_when_the_focus_goes_to_the_terminal_unless_settings_say_not_and_before_another_folder_opens());
        Flow.StepApart<FileTests>("an edit left alone is saved once the IDE has been idle as long as settings say", t => t.An_edit_left_alone_is_saved_once_the_IDE_has_been_idle_as_long_as_settings_say());
        Flow.StepApart<FileTests>("a read only file is never written by a save and its first edit and each save ask to make it writable", t => t.A_read_only_file_is_never_written_by_a_save_and_its_first_edit_and_each_save_ask_to_make_it_writable());
        Flow.StepApart<FileTests>("a window closed with a read only files changes asks and closes with the file made writable or left as it was", t => t.A_window_closed_with_a_read_only_files_changes_asks_and_closes_with_the_file_made_writable_or_left_as_it_was());
    }

    /// <summary>A save keeps a file's byte order mark, line breaks and encoding or warns before it cannot, a binary or
    /// too large file is shown read only or refused and never taken for text, a file another program reads is saved at
    /// once, and each system's own marks on a file stay through a save, as one flow, each step the check one test made
    /// in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_save_keeps_the_files_encoding_line_breaks_and_what_its_system_keeps_of_it()
    {
        Flow.StepApart<FileTests>("an edit saved keeps the files byte order mark and its windows line endings", t => t.An_edit_saved_keeps_the_files_byte_order_mark_and_its_windows_line_endings());
        Flow.StepApart<FileTests>("a file in the systems code page shows its letters saves back in it and a character it cannot hold is warned of then saved as UTF 8", t => t.A_file_in_the_systems_code_page_shows_its_letters_saves_back_in_it_and_a_character_it_cannot_hold_is_warned_of_then_saved_as_UTF_8());
        Flow.StepApart<FileTests>("a binary file opens as its bytes text read only and typing never changes it", t => t.A_binary_file_opens_as_its_bytes_text_read_only_and_typing_never_changes_it());
        Flow.StepApart<FileTests>("a file too large to open as text or bytes is refused with why in the status bar", t => t.A_file_too_large_to_open_as_text_or_bytes_is_refused_with_why_in_the_status_bar());
        Flow.StepApart<FileTests>("a binary files bytes are no text for the status bar an agent replace in files or a bookmark", t => t.A_binary_files_bytes_are_no_text_for_the_status_bar_an_agent_replace_in_files_or_a_bookmark());
        Flow.StepApart<FileTests>("a file another program reads sharing its deletion is saved at once and that program reads on in the old one", t => t.A_file_another_program_reads_sharing_its_deletion_is_saved_at_once_and_that_program_reads_on_in_the_old_one());
        Flow.Step("each system's own marks on a file and a hard link stay through a save", () => Cases.All(
            ("a save on macOS keeps the files Finder tags its access control list and its creation date", () => Flow.StepApart("a save on macOS keeps the files Finder tags its access control list and its creation date", () => new FileTests(), t => t.A_save_on_macOS_keeps_the_files_Finder_tags_its_access_control_list_and_its_creation_date())),
            ("a save on Linux keeps the files extended attributes its access control list and its group", () => Flow.StepApart("a save on Linux keeps the files extended attributes its access control list and its group", () => new FileTests(), t => t.A_save_on_Linux_keeps_the_files_extended_attributes_its_access_control_list_and_its_group())),
            ("a save on macOS and Linux of a file another hard link names is read through that link", () => Flow.StepApart("a save on macOS and Linux of a file another hard link names is read through that link", () => new FileTests(), t => t.A_save_on_macOS_and_Linux_of_a_file_another_hard_link_names_is_read_through_that_link())),
            ("a save on Windows keeps the files attributes its explicit access control list and its alternate data streams", () => Flow.StepApart("a save on Windows keeps the files attributes its explicit access control list and its alternate data streams", () => new FileTests(), t =>
                {
                    if (OperatingSystem.IsWindows())
                    {
                        t.A_save_on_Windows_keeps_the_files_attributes_its_explicit_access_control_list_and_its_alternate_data_streams();
                    }
                    else
                    {
                        Assert.Skip("This step runs on Windows alone");
                    }
                })),
            ("a save on Windows of a file with only the access control list its folder gives moves it into place", () => Flow.StepApart("a save on Windows of a file with only the access control list its folder gives moves it into place", () => new FileTests(), t =>
                {
                    if (OperatingSystem.IsWindows())
                    {
                        t.A_save_on_Windows_of_a_file_with_only_the_access_control_list_its_folder_gives_moves_it_into_place();
                    }
                    else
                    {
                        Assert.Skip("This step runs on Windows alone");
                    }
                })),
            ("a save on Windows keeps a files own access control list as it was and one its folder gives inherited", () => Flow.StepApart("a save on Windows keeps a files own access control list as it was and one its folder gives inherited", () => new FileTests(), t =>
                {
                    if (OperatingSystem.IsWindows())
                    {
                        t.A_save_on_Windows_keeps_a_files_own_access_control_list_as_it_was_and_one_its_folder_gives_inherited();
                    }
                    else
                    {
                        Assert.Skip("This step runs on Windows alone");
                    }
                }))));
    }

    /// <summary>On Windows a save of a file another program holds lands once it lets go with the window's thread free,
    /// one held past its wait leaves its changes unsaved saying why, and a tab closed meanwhile comes back with its
    /// edits, as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public void On_Windows_a_save_of_a_held_file_lands_once_let_go_or_keeps_its_edits_and_says_why()
    {
        Flow.StepApart<FileTests>("a save of a file another program holds lands once it lets go the windows thread free and a later save after it", t => t.A_save_of_a_file_another_program_holds_lands_once_it_lets_go_the_windows_thread_free_and_a_later_save_after_it());
        Flow.StepApart<FileTests>("a save of a file held past its wait leaves its changes unsaved and says why", t => t.A_save_of_a_file_held_past_its_wait_leaves_its_changes_unsaved_and_says_why());
        Flow.StepApart<FileTests>("a tab closed while its save waits for a held file comes back with its edits when the save never lands", t => t.A_tab_closed_while_its_save_waits_for_a_held_file_comes_back_with_its_edits_when_the_save_never_lands());
    }

    private void An_edit_saved_keeps_the_files_byte_order_mark_and_its_windows_line_endings()
    {
        byte[] bom = [0xEF, 0xBB, 0xBF];
        string path = Path.Combine(folder, "Program.cs");
        File.WriteAllBytes(path, [.. bom, .. Encoding.UTF8.GetBytes("class A\r\n{\r\n}\r\n")]);

        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile("Program.cs");
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = Text.SelectionSet.Single("class A".Length);

        Ui.Press(window, "ENTER");
        window.KeyTextInput("// added");
        Ui.Settle();
        Ui.Press(window, Ui.Shortcut(AppActions.Save));

        byte[] saved = File.ReadAllBytes(path);
        Assert.Equal(bom, saved[..3]);
        Assert.Equal("class A\r\n// added\r\n{\r\n}\r\n", Encoding.UTF8.GetString(saved, 3, saved.Length - 3));
        Assert.False(window.EditorArea.Active!.IsModified);
        window.Close();
    }

    /// <summary>A file with no BOM that is not UTF-8 is read in the system's code page, as the compiler reads it: Windows-1252
    /// here, but on a Windows of another, a Chinese one's GBK too. It shows its letters (Windows-1252's quotes, dashes and
    /// euro are bytes 0x80–0x9F, Latin-1's control characters), the status bar names the code page, an edit saves back in
    /// it, and a character it cannot hold is warned of, then saved as UTF-8.</summary>
    private void A_file_in_the_systems_code_page_shows_its_letters_saves_back_in_it_and_a_character_it_cannot_hold_is_warned_of_then_saved_as_UTF_8()
    {
        FileEncoding system = FileEncoding.EightBit;
        // Letters beyond ASCII it holds: Chinese where its characters take two bytes.
        (string written, string typed) = system.Encoding.IsSingleByte ? ("// “Café” – 5 € — prices\nclass Prices { }\n", " señor") : ("// 中文 5 prices\nclass Prices { }\n", " 測試");
        string unheld = new[] { "→", "⌘" }.First(c => FileText.Unheld(system.Encoding, c) is not null);
        string path = Path.Combine(folder, "Prices.cs");
        File.WriteAllBytes(path, system.Encoding.GetBytes(written));
        MainWindow window = Open();
        window.OpenFile("Prices.cs");
        Ui.Settle();
        Assert.Equal(written, window.EditorArea.CodeEditor.Document.Snapshot.ToString());
        Assert.Equal(system.Name, EncodingShown(window));

        int lineEnd = written.IndexOf('\n', StringComparison.Ordinal);
        window.EditorArea.CodeEditor.Selections = Text.SelectionSet.Single(lineEnd);
        window.KeyTextInput(typed);
        Ui.Settle();
        Assert.Null(window.EditorArea.ActiveGroup.BannerText);
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        string edited = written.Insert(lineEnd, typed);
        Assert.Equal(system.Encoding.GetBytes(edited), File.ReadAllBytes(path));
        Assert.Equal(system.Name, EncodingShown(window));

        window.KeyTextInput($" {unheld} 🚀");
        Ui.Settle();
        Assert.Equal(Passenger.App.Workspace.WorkspaceWords.EncodingCannotHold(encoding: system.Name, character: unheld, file: "Prices.cs").Shown, window.EditorArea.ActiveGroup.BannerText);
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        byte[] saved = File.ReadAllBytes(path);
        Assert.False(Array.IndexOf(saved, (byte)'?') >= 0, $"A character {system.Name} cannot hold was saved as a question mark");
        Assert.Equal(written.Insert(lineEnd, $"{typed} {unheld} 🚀"), new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(saved));
        Assert.Equal("UTF-8", EncodingShown(window));
        Assert.Equal(TextWords.SavedAsUtf8(file: "Prices.cs", encoding: system.Name, character: unheld).Shown, window.Status);
        Assert.Null(window.EditorArea.ActiveGroup.BannerText);
        Assert.False(window.EditorArea.Active!.IsModified);
        window.Close();
    }

    private void A_binary_file_opens_as_its_bytes_text_read_only_and_typing_never_changes_it()
    {
        // A file with no view of its own: an image's name would open it as a preview.
        string path = Path.Combine(folder, "data.bin");
        byte[] bytes = [0x89, 0x50, 0x4E, 0x47, 0x00, 0x00, 0x1A, 0x0A];
        File.WriteAllBytes(path, bytes);
        MainWindow window = Ui.OpenFolder(folder);
        Assert.Null(window.OpenFile("data.bin"));
        Ui.Settle();
        Assert.True(window.EditorArea.Active is { IsBinary: true, IsReadOnly: true }, "data.bin should open as its bytes' text, read-only");

        Ui.Type(window, "x", "x");
        window.Perform(AppActions.SaveAll);
        Ui.Settle();
        Assert.True(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "Typing in a binary file's tab should never change the file");
        window.Close();
    }

    /// <summary>A file past what the editor opens as text or bytes (64 MB) is refused at once, nothing of it read, with
    /// why in the status bar: opened, a file holds about six and a half times its size.</summary>
    private void A_file_too_large_to_open_as_text_or_bytes_is_refused_with_why_in_the_status_bar()
    {
        string log = Path.Combine(folder, "huge.log");
        using (FileStream file = File.Create(log))
        {
            file.SetLength(65 * 1024 * 1024);
        }
        MainWindow window = Ui.OpenFolder(folder);
        long before = GC.GetAllocatedBytesForCurrentThread();
        string? why = window.OpenFile("huge.log")?.English;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Ui.Settle();
        Assert.Equal("huge.log is 65 MB: the editor opens a file of up to 64 MB as text", why);
        Assert.Equal(why, window.Status);
        Assert.Empty(window.EditorArea.Documents);
        Assert.True(allocated < 16 << 20, $"Refusing huge.log allocated {allocated >> 20} MB on the UI thread: it was read first");

        window.Close();
        MainWindow front = new() { Width = 1200, Height = 800 };
        front.Show();
        Ui.Settle();
        Assert.Equal("huge.log is 65 MB: the editor opens a file of up to 64 MB as text", front.Open(log));
        Assert.Empty(front.EditorArea.Documents);
        front.Close();
    }

    /// <summary>A binary file's tab shows its bytes drawn as signs, none of the file's text: what reads or changes a
    /// file's text leaves it alone, or an agent's replace would write the signs over its bytes.</summary>
    private void A_binary_files_bytes_are_no_text_for_the_status_bar_an_agent_replace_in_files_or_a_bookmark()
    {
        string path = Path.Combine(folder, "data.bin");
        byte[] bytes = [(byte)'k', (byte)'e', (byte)'y', 0, (byte)'\n', (byte)'k', (byte)'e', (byte)'y', 0xFF];
        File.WriteAllBytes(path, bytes);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "key\n");
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile("data.bin");
        Ui.Settle();
        Assert.True(window.EditorArea.Active is { IsBinary: true, HoldsText: false }, "data.bin did not open as its bytes' text");
        Assert.Equal("A binary file, shown as its bytes' text, read-only", window.EditorArea.Active!.Origin.English);

        Assert.False(window.FindControl<Button>("EncodingButton")!.IsVisible, "A binary file's tab shows a text encoding");
        Assert.False(window.Perform(AppActions.ToggleBookmark), "A bookmark was put on a line of a binary file");
        Assert.Empty(window.Bookmarks.All);
        Passenger.App.Mcp.PassengerTools agent = new(window);
        foreach (Task asked in new Task[] { agent.EditorText("data.bin"), agent.Edit("data.bin", "key", "lock") })
        {
            Ui.WaitFor(() => asked.IsCompleted, "the agent's answer");
            Assert.True(asked.IsFaulted, "An agent read or edited a binary file's bytes as its text");
            Assert.Contains("data.bin is a binary file, shown as its bytes' text", asked.Exception!.InnerException!.Message, StringComparison.Ordinal);
        }
        Task<string> replacing = agent.ReplaceInFiles("key", "lock");
        Assert.DoesNotContain("data.bin", Ui.Await(replacing, "replace_in_files' answer"), StringComparison.Ordinal);
        Assert.Equal("lock\n", File.ReadAllText(Path.Combine(folder, "notes.txt")));
        Assert.True(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "Replace in Files wrote over a binary file's bytes");
        Assert.False(window.EditorArea.Active.IsModified, "Replace in Files changed a binary file's tab");
        window.Close();
    }

    private void Saving_a_file_does_not_follow_a_planted_temporary_file_link()
    {
        string path = Path.Combine(folder, "One.cs");
        string sentinel = Path.Combine(TestFolders.Create("save-sentinel-"), "sentinel.txt");
        File.WriteAllText(path, "class One { }\n");
        File.WriteAllText(sentinel, "keep this file\n");
        string planted = path + FileText.SaveSuffix;
        TestFolders.Link(planted, sentinel);
        MainWindow window = Open();
        try
        {
            Edit(window, "One.cs", "public ");
            Ui.Press(window, Ui.Shortcut(AppActions.Save));
            Assert.Equal("public class One { }\n", File.ReadAllText(path));
            Assert.Equal("keep this file\n", File.ReadAllText(sentinel));
            Assert.NotNull(new FileInfo(planted).LinkTarget);
            Assert.Equal([planted], Directory.EnumerateFiles(folder, "*" + FileText.SaveSuffix));
        }
        finally
        {
            window.Close();
        }
    }

    private void Files_dropped_from_the_file_manager_open_in_the_editor_and_a_folder_dropped_on_the_Welcome_screen_opens()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "notes\n");
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        Ui.Settle();

        Ui.Drop(window, window.EditorArea, folder);
        Assert.True(window.Folder == PathNames.Canonical(folder), $"The folder dropped on the Welcome screen opened {window.Folder ?? "nothing"}");

        Ui.Drop(window, window.EditorArea, Path.Combine(folder, "One.cs"), Path.Combine(folder, "notes.txt"));
        Assert.Equal(["One.cs", "notes.txt"], window.EditorArea.Documents.Select(d => d.Name));
        Assert.Equal("notes.txt", window.EditorArea.Active?.Name);
        window.Close();
    }

    private void Closing_a_tab_or_the_window_saves_every_unsaved_edit_without_asking()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        File.WriteAllText(Path.Combine(folder, "Two.cs"), "class Two { }\n");
        File.WriteAllText(Path.Combine(folder, "Three.cs"), "class Three { }\n");
        MainWindow window = Open();
        Edit(window, "One.cs", "public ");
        Edit(window, "Two.cs", "internal ");
        Edit(window, "Three.cs", "sealed ");

        window.Perform(AppActions.CloseTab);
        Ui.Settle();
        Assert.False(window.IsPopupOpen, "Closing a changed tab asked a question Rider never asks");
        Assert.Equal("sealed class Three { }\n", File.ReadAllText(Path.Combine(folder, "Three.cs")));

        window.Close();
        Assert.Equal("public class One { }\n", File.ReadAllText(Path.Combine(folder, "One.cs")));
        Assert.Equal("internal class Two { }\n", File.ReadAllText(Path.Combine(folder, "Two.cs")));
    }

    private void A_file_another_program_reads_without_letting_it_be_deleted_is_still_saved_and_quitting_goes_ahead()
    {
        string path = Path.Combine(folder, "One.cs");
        File.WriteAllText(path, "class One { }\n");
        MainWindow window = Open();
        Edit(window, "One.cs", "public ");

        // As a virus scanner or a build reading it holds it: reading and writing shared, deleting (so replacing) not.
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            window.Close();
            Ui.WaitFor(() => !window.IsVisible, () => $"Quitting stopped at a file another program was reading: {window.Status}");
        }
        Assert.Equal("public class One { }\n", File.ReadAllText(path));
        Assert.Empty(Directory.EnumerateFiles(folder, "*" + FileText.SaveSuffix));
    }

    /// <summary>A save of a file another program reads sharing its deletion (a scanner, an indexer) lands at once as a new
    /// file in its place, that program reading on in the file it opened, never a write into the file it reads.</summary>
    private void A_file_another_program_reads_sharing_its_deletion_is_saved_at_once_and_that_program_reads_on_in_the_old_one()
    {
        string path = Path.Combine(folder, "One.cs");
        File.WriteAllText(path, "class One { }\n");
        MainWindow window = Open();
        Edit(window, "One.cs", "public ");
        using (FileStream reading = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            Ui.Press(window, Ui.Shortcut(AppActions.Save));
            Assert.True(File.ReadAllText(path) == "public class One { }\n",
                $"The save did not land while another program read One.cs sharing its deletion: it holds '{File.ReadAllText(path)}', {window.Status}");
            using StreamReader opened = new(reading);
            Assert.True(opened.ReadToEnd() == "class One { }\n", "The save wrote into the file another program was reading, which saw the bytes change under it");
        }
        Assert.Empty(Directory.EnumerateFiles(folder, "*" + FileText.SaveSuffix));
        window.Close();
    }

    /// <summary>Windows refuses a save while another program holds the file sharing neither writes nor its deletion, as a
    /// build reading it does: the save lands once the program lets go, the window's thread running on meanwhile, a save
    /// made meanwhile landing after it, and Local History keeping each one's old bytes.</summary>
    private void A_save_of_a_file_another_program_holds_lands_once_it_lets_go_the_windows_thread_free_and_a_later_save_after_it()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string path = Path.Combine(folder, "One.cs");
        File.WriteAllText(path, "class One { }\n");
        MainWindow window = Open();
        Edit(window, "One.cs", "public ");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Ui.Press(window, Ui.Shortcut(AppActions.Save), settle: false);
            Ui.PumpUntil(() => !window.EditorArea.Active!.IsModified, "the window to take the held file's save and run on", TimeSpan.FromSeconds(10));
            window.EditorArea.CodeEditor.Selections = Text.SelectionSet.Single(0);
            window.KeyTextInput("sealed ");
            Ui.Press(window, Ui.Shortcut(AppActions.Save), settle: false);
            Ui.PumpUntil(() => !window.EditorArea.Active!.IsModified, "the window to take the second save", TimeSpan.FromSeconds(10));
            Assert.True(File.ReadAllText(path) == "class One { }\n", "A save landed in a file another program held, sharing no writes");
        }
        Ui.WaitFor(() => Ui.Shared(path) == "sealed public class One { }\n", () => $"the saves to land once the file was let go: '{Ui.Shared(path)}', {window.Status}");
        Assert.Empty(Directory.EnumerateFiles(folder, "*" + FileText.SaveSuffix));
        Passenger.App.History.LocalHistory history = window.LocalHistory!;
        string canonical = PathNames.Canonical(path);
        Ui.WaitFor(() => history.Snapshot().Events.Count(e => e.Kind == Passenger.App.History.HistoryKind.Changed && e.Path == canonical) >= 2, "Local History to keep both saves");
        List<string> kept = [.. history.Snapshot().Events.Where(e => e.Kind == Passenger.App.History.HistoryKind.Changed && e.Path == canonical)
            .Select(e => $"{Kept(history, e.Before)} -> {Kept(history, e.After)}")];
        Assert.Equal(["class One { }\n -> public class One { }\n", "public class One { }\n -> sealed public class One { }\n"], kept);
        window.Close();
    }

    /// <summary>A save another program holds the file against for longer than the save waits never lands: its changes are
    /// unsaved again, and the status bar says why.</summary>
    private void A_save_of_a_file_held_past_its_wait_leaves_its_changes_unsaved_and_says_why()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string path = Path.Combine(folder, "One.cs");
        File.WriteAllText(path, "class One { }\n");
        MainWindow window = Open();
        Edit(window, "One.cs", "public ");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Ui.Press(window, Ui.Shortcut(AppActions.Save), settle: false);
            Ui.PumpUntil(() => !window.EditorArea.Active!.IsModified, "the window to take the held file's save", TimeSpan.FromSeconds(10));
            Ui.PumpUntil(() => window.EditorArea.Active!.IsModified, "the held save to give up and leave its changes unsaved");
        }
        Assert.StartsWith("One.cs could not be saved: ", window.Status, StringComparison.Ordinal);
        Assert.Equal("class One { }\n", File.ReadAllText(path));
        Assert.Empty(Directory.EnumerateFiles(folder, "*" + FileText.SaveSuffix));
        window.Close();
        Ui.WaitFor(() => !window.IsVisible, () => $"the window to close, saving the file let go: {window.Status}");
        Assert.Equal("public class One { }\n", File.ReadAllText(path));
    }

    /// <summary>A tab closed while its save waits for a file another program holds closes at once; once the save gives up,
    /// the file comes back in a tab with its edits, unsaved, rather than lost in no tab and no file.</summary>
    private void A_tab_closed_while_its_save_waits_for_a_held_file_comes_back_with_its_edits_when_the_save_never_lands()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string path = Path.Combine(folder, "One.cs");
        File.WriteAllText(path, "class One { }\n");
        MainWindow window = Open();
        Edit(window, "One.cs", "public ");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Ui.Run(window, AppActions.CloseTab, settle: false);
            Ui.PumpUntil(() => window.EditorArea.Active is null, "the tab to close as its save waits for the held file", TimeSpan.FromSeconds(10));
            Ui.PumpUntil(() => window.EditorArea.Active is { Name: "One.cs" }, "One.cs back in a tab once its save gave up");
        }
        Passenger.App.Workspace.OpenDocument back = window.EditorArea.Active!;
        Assert.True(back.IsModified, "One.cs came back with its edits taken as saved, though its save never landed");
        Assert.Equal("public class One { }\n", back.Text.Snapshot.ToString());
        Assert.StartsWith("One.cs could not be saved: ", window.Status, StringComparison.Ordinal);
        Assert.Equal("class One { }\n", File.ReadAllText(path));
        window.Close();
        Ui.WaitFor(() => !window.IsVisible, () => $"the window to close, saving the file let go: {window.Status}");
        Assert.Equal("public class One { }\n", File.ReadAllText(path));
    }

    /// <summary>The text of bytes Local History kept, by their hash.</summary>
    private static string? Kept(Passenger.App.History.LocalHistory history, string? hash) =>
        hash is not null && history.Content(hash) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>A save writes its temporary file under a name of its own, made new, so a link a cloned repository
    /// carries under a fixed name (One.cs.passenger-save.user) never takes the save elsewhere.</summary>
    private void A_save_never_writes_through_a_link_left_where_its_temporary_file_would_go()
    {
        string path = Path.Combine(folder, "One.cs");
        string elsewhere = Path.Combine(TestFolders.Create("save-elsewhere-"), "kept.txt");
        File.WriteAllText(path, "class One { }\n");
        File.WriteAllText(elsewhere, "keep this file\n");
        string planted = path + FileText.SaveSuffix;
        TestFolders.Link(planted, elsewhere);
        MainWindow window = Open();
        Edit(window, "One.cs", "public ");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));

        Assert.Equal("public class One { }\n", File.ReadAllText(path));
        Assert.True(File.ReadAllText(elsewhere) == "keep this file\n", "The save was written through a link beside the file, to the file it points at");
        Assert.NotNull(new FileInfo(planted).LinkTarget);
        Assert.Equal([planted], Directory.EnumerateFiles(folder, "*" + FileText.SaveSuffix));
        window.Close();
    }

    private void Edits_are_saved_when_the_focus_goes_to_the_terminal_unless_settings_say_not_and_before_another_folder_opens()
    {
        string path = Path.Combine(folder, "One.cs");
        File.WriteAllText(path, "class One { }\n");
        MainWindow window = Open();
        Edit(window, "One.cs", "public ");
        Ui.Run(window, AppActions.ShowTerminal);
        Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the terminal to take the focus");
        Assert.Equal("public class One { }\n", File.ReadAllText(path));

        window.ApplySettings(window.Settings with { SaveOnDeactivation = false });
        Ui.Run(window, AppActions.ShowTerminal);
        Ui.Settle();
        Edit(window, "One.cs", "sealed ");
        Ui.Run(window, AppActions.ShowTerminal);
        Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the terminal to take the focus");
        Assert.True(window.EditorArea.Active!.IsModified, "The terminal's focus saved although Settings turned that off");
        Assert.Equal("public class One { }\n", File.ReadAllText(path));

        window.OpenFolder(TestFolders.Create("other-"));
        Assert.Equal("sealed public class One { }\n", File.ReadAllText(path));
        window.Close();
    }

    private void An_edit_left_alone_is_saved_once_the_IDE_has_been_idle_as_long_as_settings_say()
    {
        string path = Path.Combine(folder, "One.cs");
        File.WriteAllText(path, "class One { }\n");
        MainWindow window = Open();
        window.ApplySettings(window.Settings with { SaveWhenIdle = true, IdleSeconds = 1 });
        Edit(window, "One.cs", "static ");
        Assert.True(window.EditorArea.Active!.IsModified);
        Ui.WaitFor(() => !window.EditorArea.Active!.IsModified, "the idle save", TimeSpan.FromSeconds(10));
        Assert.Equal("static class One { }\n", File.ReadAllText(path));
        window.Close();
    }

    private void A_save_on_macOS_keeps_the_files_Finder_tags_its_access_control_list_and_its_creation_date()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Finder's tags, macOS's ACLs and a creation date a program may set are macOS's");
        string path = Path.Combine(folder, "Tagged.cs");
        File.WriteAllText(path, "class Tagged { }\n");
        Run("xattr", "-w", "com.apple.metadata:_kMDItemUserTags", "Red", path);
        Run("xattr", "-w", "com.apple.TextEncoding", "utf-8;134217984", path);
        Run("chmod", "+a", "everyone allow read", path);
        DateTime created = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetCreationTimeUtc(path, created);
        MainWindow window = Open();
        Edit(window, "Tagged.cs", "public ");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));

        Assert.Equal("public class Tagged { }\n", File.ReadAllText(path));
        Assert.True(Run("xattr", "-p", "com.apple.metadata:_kMDItemUserTags", path).Trim() == "Red", "The save took the file's Finder tag away");
        Assert.Equal("utf-8;134217984", Run("xattr", "-p", "com.apple.TextEncoding", path).Trim());
        Assert.Contains("everyone allow read", Run("ls", "-le", path), StringComparison.Ordinal);
        Assert.True(File.GetCreationTimeUtc(path) == created, $"The save made the file anew: created {File.GetCreationTimeUtc(path):u}, not {created:u}");
        window.Close();
    }

    /// <summary>A file with a note of its own as a user.* attribute, an ACL entry letting user 65534 (nobody) read it and,
    /// where the person is in another group, that group: a save keeps all three, as an edit in place would. The ACL is
    /// checked where the volume holds one, the group where there is another.</summary>
    private void A_save_on_Linux_keeps_the_files_extended_attributes_its_access_control_list_and_its_group()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "user.* attributes, and a POSIX ACL as an extended attribute, are Linux's");
        string path = Path.Combine(folder, "Noted.cs");
        File.WriteAllText(path, "class Noted { }\n");
        Assert.SkipWhen(SetAttribute(path, "user.passenger.note", "kept"u8.ToArray()) != 0,
            $"The test folder's volume takes no user.* attribute (errno {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()})");
        byte[]? acl = SetAttribute(path, PosixAcl, ReadableBy(65534)) == 0 ? Attribute(path, PosixAcl) : null;
        string? group = Run("id", "-G").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(g => g != Run("stat", "-c", "%g", path).Trim());
        if (group is not null)
        {
            Run("chgrp", group, path);
        }
        MainWindow window = Open();
        Edit(window, "Noted.cs", "public ");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));

        Assert.Equal("public class Noted { }\n", File.ReadAllText(path));
        Assert.False(window.EditorArea.Active!.IsModified, $"The noted file was not saved: {window.Status}");
        Assert.True(Attribute(path, "user.passenger.note") is { } note && note.AsSpan().SequenceEqual("kept"u8), "The save took the file's user.passenger.note attribute away");
        Assert.True(acl is null || Attribute(path, PosixAcl) is { } kept && kept.AsSpan().SequenceEqual(acl),
            "The save took the file's own ACL away, which let user 65534 read it");
        Assert.True(group is null || Run("stat", "-c", "%g", path).Trim() == group, $"The save gave the file the person's own group, not its {group}");
        window.Close();
    }

    /// <summary>A file a second hard link outside the folder also names, as a dotfiles folder or a build's copy shares
    /// one: a save writes it in place, so the link reads what was saved rather than the text before it.</summary>
    private void A_save_on_macOS_and_Linux_of_a_file_another_hard_link_names_is_read_through_that_link()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A save on Windows replaces the file with ReplaceFile, which a hard link does not follow either");
        string path = Path.Combine(folder, "Shared.cs");
        File.WriteAllText(path, "class Shared { }\n");
        string elsewhere = TestFolders.Create("linked-");
        try
        {
            string link = Path.Combine(elsewhere, "Shared.cs");
            Run("ln", path, link);
            MainWindow window = Open();
            Edit(window, "Shared.cs", "public ");
            Ui.Press(window, Ui.Shortcut(AppActions.Save));

            Assert.Equal("public class Shared { }\n", File.ReadAllText(path));
            Assert.False(window.EditorArea.Active!.IsModified, $"The linked file was not saved: {window.Status}");
            Assert.True(File.ReadAllText(link) == "public class Shared { }\n", "The save made the file anew, leaving its other hard link naming the text before it");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(elsewhere);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void A_save_on_Windows_keeps_the_files_attributes_its_explicit_access_control_list_and_its_alternate_data_streams()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "File attributes such as Hidden, an explicit ACL and alternate data streams are NTFS's");
        string path = Path.Combine(folder, "Hidden.cs");
        File.WriteAllText(path, "class Hidden { }\n");
        // As a download is marked, and as a person shares one file with everyone or hides it.
        File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        FileInfo info = new(path);
        System.Security.AccessControl.FileSecurity security = info.GetAccessControl();
        System.Security.Principal.SecurityIdentifier everyone = new(System.Security.Principal.WellKnownSidType.WorldSid, null);
        security.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(everyone, System.Security.AccessControl.FileSystemRights.Read, System.Security.AccessControl.AccessControlType.Allow));
        info.SetAccessControl(security);
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
        MainWindow window = Open();
        Edit(window, "Hidden.cs", "public ");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));

        Assert.Equal("public class Hidden { }\n", File.ReadAllText(path));
        Assert.False(window.EditorArea.Active!.IsModified, $"The hidden file was not saved: {window.Status}");
        Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.Hidden), $"The save took the file's Hidden attribute away: {File.GetAttributes(path)}");
        bool shared = new FileInfo(path).GetAccessControl().GetAccessRules(includeExplicit: true, includeInherited: false, typeof(System.Security.Principal.SecurityIdentifier))
            .OfType<System.Security.AccessControl.FileSystemAccessRule>()
            .Any(r => r.IdentityReference.Equals(everyone) && r.FileSystemRights.HasFlag(System.Security.AccessControl.FileSystemRights.Read));
        Assert.True(shared, "The save gave the file its folder's inherited ACL in place of its own, which let everyone read it");
        Assert.True(File.Exists(path + ":Zone.Identifier") && File.ReadAllText(path + ":Zone.Identifier").Contains("ZoneId=3", StringComparison.Ordinal),
            "The save took the file's Zone.Identifier stream away");
        window.Close();
    }

    /// <summary>A file whose access control list is just what its folder gives a new file, its entries unmarked as a folder
    /// whose own list is not marked auto-inherited gives them: a save moves the new file into place, never through
    /// ReplaceFile, which holds the file from every other program's read while it replaces it.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void A_save_on_Windows_of_a_file_with_only_the_access_control_list_its_folder_gives_moves_it_into_place()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "ReplaceFile and an access control list's marks of inheritance are Windows'");
        string plain = Path.Combine(folder, "Plain");
        Directory.CreateDirectory(plain);
        using (System.Security.Principal.WindowsIdentity me = System.Security.Principal.WindowsIdentity.GetCurrent())
        {
            // Not marked auto-inherited, as a list an older tool set is kept: a file made in the folder takes its entries unmarked.
            System.Security.AccessControl.RawSecurityDescriptor unmarked = new($"D:(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;{me.User})");
            byte[] given = new byte[unmarked.BinaryLength];
            unmarked.GetBinaryForm(given, 0);
            Assert.True(SetFileSecurity(plain, DaclSecurityInformation, given), $"The folder's list was refused: {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}");
        }
        string path = Path.Combine(plain, "Plain.cs");
        File.WriteAllText(path, "class Plain { }\n");
        Assert.True(Unmarked(path), "The folder gave its new file a list marked inherited, so nothing here asks for a move");
        MainWindow window = Open();
        Edit(window, Path.Combine("Plain", "Plain.cs"), "public ");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));

        Assert.Equal("public class Plain { }\n", File.ReadAllText(path));
        Assert.False(window.EditorArea.Active!.IsModified, $"The file was not saved: {window.Status}");
        Assert.True(Unmarked(path), "The save went through ReplaceFile (its list came back marked auto-inherited), which holds the file from every other program's read meanwhile, though a move loses nothing it has");
        window.Close();
    }

    /// <summary>A folder whose list marks what it gives as inherited, as a person's own folders are: one file in it the person
    /// locked down, inheritance off and only they and the system let in, and one with only what the folder gives. Each saved
    /// keeps its owner, entries and marks as they were, the first never opened to the folder's other users, the second
    /// still following the folder.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void A_save_on_Windows_keeps_a_files_own_access_control_list_as_it_was_and_one_its_folder_gives_inherited()
    {
        string me = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        string shared = Path.Combine(folder, "Shared");
        Directory.CreateDirectory(shared);
        System.Security.AccessControl.DirectorySecurity given = new();
        given.SetSecurityDescriptorSddlForm($"D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;{me})(A;OICI;FR;;;BU)", System.Security.AccessControl.AccessControlSections.Access);
        new DirectoryInfo(shared).SetAccessControl(given);
        string locked = Path.Combine(shared, "Locked.cs");
        File.WriteAllText(locked, "class Locked { }\n");
        System.Security.AccessControl.FileSecurity own = new();
        own.SetSecurityDescriptorSddlForm($"D:PAI(A;;FA;;;SY)(A;;FA;;;{me})", System.Security.AccessControl.AccessControlSections.Access);
        new FileInfo(locked).SetAccessControl(own);
        string followed = Path.Combine(shared, "Followed.cs");
        File.WriteAllText(followed, "class Followed { }\n");
        string lockedBefore = Access(locked);
        string followedBefore = Access(followed);
        Assert.True(InheritedOnly(followed), $"The folder gave its new file a list of its own ({followedBefore}), so nothing here is only inherited");

        MainWindow window = Open();
        Edit(window, Path.Combine("Shared", "Locked.cs"), "public ");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Edit(window, Path.Combine("Shared", "Followed.cs"), "public ");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));

        Assert.Equal("public class Locked { }\n", File.ReadAllText(locked));
        Assert.Equal("public class Followed { }\n", File.ReadAllText(followed));
        Assert.False(window.EditorArea.Documents.Any(d => d.IsModified), $"A file was not saved: {window.Status}");
        Assert.True(Access(locked) == lockedBefore,
            $"The save gave the locked-down file {Access(locked)} in place of its own {lockedBefore}, which lets the folder's other users read it");
        Assert.True(InheritedOnly(followed) && Access(followed) == followedBefore,
            $"The save gave a file whose list its folder gave {Access(followed)} in place of {followedBefore}, a list of its own that no change to the folder's reaches");
        window.Close();
    }

    private void A_read_only_file_is_never_written_by_a_save_and_its_first_edit_and_each_save_ask_to_make_it_writable()
    {
        // As Perforce or TFVC leave a file not checked out: macOS and Linux would let a save move a new file over it.
        string path = Path.Combine(folder, "Locked.cs");
        File.WriteAllText(path, "class Locked { }\n");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        MainWindow window = Open();
        List<string> asked = [];
        bool agree = false;
        window.Confirm = (title, text, yes) =>
        {
            asked.Add($"{title}: {text} [{yes}]");
            return Task.FromResult(agree);
        };

        Edit(window, "Locked.cs", "public ");
        Assert.Equal(["Clear Read-Only Status: Locked.cs is read-only, so its changes cannot be saved. Make it writable? [Make Writable]"], asked);
        Assert.Equal("Locked.cs is read-only: its changes are not saved", window.Status);

        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Ui.WaitFor(() => asked.Count == 2, "Save to ask again");
        Assert.Equal("class Locked { }\n", File.ReadAllText(path));
        Assert.True(new FileInfo(path).IsReadOnly, "The save made the read-only file writable");
        Assert.True(window.EditorArea.Active!.IsModified, "The read-only file's changes were taken for saved");

        Task<string> saving = new Passenger.App.Mcp.PassengerTools(window).SaveAll();
        Ui.WaitFor(() => saving.IsCompleted, "save_all's answer");
        Assert.Equal("Saved 0 of 1 files; not saved: Locked.cs (read-only)", Assert.IsType<ModelContextProtocol.McpException>(saving.Exception?.InnerException).Message);
        Assert.Equal("class Locked { }\n", File.ReadAllText(path));

        agree = true;
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Ui.WaitFor(() => !window.EditorArea.Active!.IsModified, "the save once the file is writable");
        Assert.Equal("public class Locked { }\n", File.ReadAllText(path));
        Assert.False(new FileInfo(path).IsReadOnly);
        window.Close();
    }

    private void A_window_closed_with_a_read_only_files_changes_asks_and_closes_with_the_file_made_writable_or_left_as_it_was()
    {
        string path = Path.Combine(folder, "Locked.cs");
        File.WriteAllText(path, "class Locked { }\n");
        File.SetAttributes(path, FileAttributes.ReadOnly);

        MainWindow window = Open();
        window.Confirm = (_, _, _) => Task.FromResult(false);
        Edit(window, "Locked.cs", "public ");
        window.Close();
        ChoiceDialog asked = Asked(window);
        Assert.Contains("Locked.cs (read-only)", asked.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text).OfType<string>().Single(t => t.Contains("could not be saved", StringComparison.Ordinal)), StringComparison.Ordinal);
        Ui.ClickButton(asked, "Cancel");
        Assert.True(window.IsVisible, "Cancel closed the window, and the file's changes with it");
        window.Close();
        Ui.ClickButton(Asked(window), "Close Without Saving");
        Ui.WaitFor(() => !window.IsVisible, "the window to close without the file's changes");
        Assert.Equal("class Locked { }\n", File.ReadAllText(path));
        Assert.True(new FileInfo(path).IsReadOnly);

        window = Open();
        window.Confirm = (_, _, _) => Task.FromResult(false);
        Edit(window, "Locked.cs", "public ");
        window.Close();
        Ui.ClickButton(Asked(window), "Make Writable");
        Ui.WaitFor(() => !window.IsVisible, "the window to close once the file was saved");
        Assert.Equal("public class Locked { }\n", File.ReadAllText(path));
        Assert.False(new FileInfo(path).IsReadOnly);
    }

    /// <summary>The question a window closed with changes it cannot save asks, held to the dialogs' rules.</summary>
    private static ChoiceDialog Asked(MainWindow window)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(), "the window to ask about the changes it cannot save");
        ChoiceDialog asked = DialogButtonsTests.Check(window.OwnedWindows.OfType<ChoiceDialog>().Single());
        Assert.Equal("Clear Read-Only Status", asked.Title);
        return asked;
    }

    /// <summary>What a program of the system says, failing when it fails.</summary>
    private static string Run(string program, params string[] arguments)
    {
        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"{program} {string.Join(' ', arguments)} failed: {error}");
        return output;
    }

    private MainWindow Open() => Ui.OpenFolder(folder);

    /// <summary>Linux's name for a file's own POSIX ACL as an extended attribute.</summary>
    private const string PosixAcl = "system.posix_acl_access";

    /// <summary>A POSIX ACL as Linux stores it (version 2, then each entry's tag, permissions and id, little-endian, by
    /// tag): the owner reads and writes, one more user, its group and the mask read, others nothing.</summary>
    private static byte[] ReadableBy(uint user)
    {
        const uint Undefined = uint.MaxValue;
        (ushort Tag, ushort Allowed, uint Id)[] entries = [(0x01, 6, Undefined), (0x02, 4, user), (0x04, 4, Undefined), (0x10, 4, Undefined), (0x20, 0, Undefined)];
        byte[] acl = new byte[4 + (entries.Length * 8)];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(acl, 2);
        for (int i = 0; i < entries.Length; i++)
        {
            Span<byte> entry = acl.AsSpan(4 + (i * 8), 8);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(entry, entries[i].Tag);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(entry[2..], entries[i].Allowed);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(entry[4..], entries[i].Id);
        }
        return acl;
    }

    private static int SetAttribute(string path, string name, byte[] value) => SetXattr(path, name, value, (nuint)value.Length, 0);

    /// <summary>A Linux file's extended attribute, or null when it has none of that name.</summary>
    private static byte[]? Attribute(string path, string name)
    {
        nint size = GetXattr(path, name, null, 0);
        if (size < 0)
        {
            return null;
        }
        byte[] value = new byte[size];
        return GetXattr(path, name, value, (nuint)value.Length) == size ? value : null;
    }

    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "setxattr", SetLastError = true, StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf8)]
    private static partial int SetXattr(string path, string name, byte[] value, nuint size, int flags);

    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "getxattr", StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf8)]
    private static partial nint GetXattr(string path, string name, byte[]? value, nuint size);

    /// <summary>DACL_SECURITY_INFORMATION: a file's access control list alone.</summary>
    private const uint DaclSecurityInformation = 0x4;

    /// <summary>OWNER_SECURITY_INFORMATION: a file's owner.</summary>
    private const uint OwnerSecurityInformation = 0x1;

    /// <summary>A file's owner and access control list as stored, entries and marks, in the system's own words (SDDL).</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string Access(string path) =>
        Security(path, OwnerSecurityInformation | DaclSecurityInformation).GetSddlForm(System.Security.AccessControl.AccessControlSections.Owner | System.Security.AccessControl.AccessControlSections.Access);

    /// <summary>Whether a file's list is all its folder gives: inheritance on and every entry marked inherited.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool InheritedOnly(string path) => Security(path, DaclSecurityInformation) is { } security
        && !security.ControlFlags.HasFlag(System.Security.AccessControl.ControlFlags.DiscretionaryAclProtected)
        && security.DiscretionaryAcl is { Count: > 0 } list && list.Cast<System.Security.AccessControl.GenericAce>().All(e => e.IsInherited);

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static System.Security.AccessControl.RawSecurityDescriptor Security(string path, uint asked)
    {
        byte[] descriptor = new byte[4096];
        Assert.True(GetFileSecurity(path, asked, descriptor, (uint)descriptor.Length, out uint _),
            $"{Path.GetFileName(path)}'s access control list could not be read: {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}");
        return new System.Security.AccessControl.RawSecurityDescriptor(descriptor, 0);
    }

    /// <summary>Whether a file's access control list, as stored, is neither marked auto-inherited nor holds an entry marked
    /// inherited, as one ReplaceFile writes always is.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool Unmarked(string path)
    {
        System.Security.AccessControl.RawSecurityDescriptor security = Security(path, DaclSecurityInformation);
        return !security.ControlFlags.HasFlag(System.Security.AccessControl.ControlFlags.DiscretionaryAclAutoInherited)
            && security.DiscretionaryAcl is { } list && list.Cast<System.Security.AccessControl.GenericAce>().All(e => !e.IsInherited);
    }

    [System.Runtime.InteropServices.LibraryImport("advapi32.dll", EntryPoint = "GetFileSecurityW", SetLastError = true, StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool GetFileSecurity(string path, uint asked, byte[] descriptor, uint length, out uint needed);

    [System.Runtime.InteropServices.LibraryImport("advapi32.dll", EntryPoint = "SetFileSecurityW", SetLastError = true, StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool SetFileSecurity(string path, uint given, byte[] descriptor);

    private static string? EncodingShown(MainWindow window) => Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.TextBlock>(window, "EncodingText")!.Text;

    /// <summary>Types text at the start of a file, leaving it unsaved.</summary>
    private static void Edit(MainWindow window, string file, string text)
    {
        window.OpenFile(file);
        Ui.Settle();
        window.EditorArea.CodeEditor.Selections = Text.SelectionSet.Single(0);
        window.KeyTextInput(text);
        Ui.Settle();
    }
}
