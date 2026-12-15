using System.Runtime.Versioning;
using Passenger.App;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Linux's Trash as its file managers keep it, each drive its own, as Delete, Undo and Redo reach it: an item goes
/// to its own drive's and comes back as it was, and one whose drive takes none is carried to the home Trash whole (#3120).
/// The other drive is <see cref="OtherDrive"/>; the home Trash is a folder of the test's own.</summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxTrashTests : IDisposable
{
    private readonly string home = Path.Combine(PathNames.Canonical(TestFolders.Create("home-")), "Trash");
    private readonly string folder = OtherDrive.Create("trash-");

    public LinuxTrashTests()
    {
        Trash.Folder = null;
        FreedesktopTrash.Home = home;
    }

    public void Dispose()
    {
        FreedesktopTrash.Home = null;
        OtherDrive.Forget(folder);
        TestFolders.Delete(Path.GetDirectoryName(home)!);
    }

    [Fact]
    public static void On_Linux_an_item_goes_to_its_own_drives_Trash_and_back_or_is_carried_to_the_home_one()
    {
        OtherDrive.Needed();
        Flow.StepApart<LinuxTrashTests>("a folder and a file on another drive go to its own Trash by a record any file manager reads and come back as they were",
            t => t.A_folder_and_a_file_on_another_drive_go_to_its_own_Trash_by_a_record_any_file_manager_reads_and_come_back_as_they_were());
        Flow.StepApart<LinuxTrashTests>("an administrators Trash is taken only with its sticky bit and no link",
            t => t.An_administrators_Trash_is_taken_only_with_its_sticky_bit_and_no_link());
        Flow.StepApart<LinuxTrashTests>("an item whose drive takes no Trash is carried to the home one and back whole",
            t => t.An_item_whose_drive_takes_no_Trash_is_carried_to_the_home_one_and_back_whole());
        Flow.StepApart<LinuxTrashTests>("an item no Trash takes stays where it was as it was",
            t => t.An_item_no_Trash_takes_stays_where_it_was_as_it_was());
    }

    private void A_folder_and_a_file_on_another_drive_go_to_its_own_Trash_by_a_record_any_file_manager_reads_and_come_back_as_they_were()
    {
        string books = Books();
        string note = Path.Combine(folder, "Stück 50%.txt");
        File.WriteAllText(note, "half\n");
        List<string> before = Listed(folder);

        Trashed first = Gone(books);
        Trashed noted = Gone(note);
        Assert.True(Directory.EnumerateFileSystemEntries(folder).ToList() is [], "What went to the Trash is still where it was");
        string below = Path.GetFileName(folder);
        Assert.True(first.At == Path.Combine(OtherDrive.Trash, "files", Path.GetFileName(books)) && first.Record == Path.Combine(OtherDrive.Trash, "info", Path.GetFileName(books) + ".trashinfo"),
            $"The folder went to {first.At}, its record to {first.Record}, not to its own drive's Trash");
        Assert.Matches($"^\\[Trash Info\\]\nPath={below}/R%C3%A4ume%20und%20B%C3%BCcher\nDeletionDate={Moment}\n$", File.ReadAllText(first.Record!));
        Assert.Contains($"\nPath={below}/St%C3%BCck%2050%25.txt\n", File.ReadAllText(noted.Record!), StringComparison.Ordinal);

        // Another of the same name takes a name of its own there, and each comes back as itself.
        Directory.CreateDirectory(books);
        File.WriteAllText(Path.Combine(books, "second.txt"), "second\n");
        Trashed second = Gone(books);
        Assert.True(second.At != first.At && Trash.Holds(first) && Trash.Holds(second), $"Two folders of one name went to {first.At} and {second.At}");
        Back(second);
        Assert.Equal(["second.txt"], Directory.EnumerateFileSystemEntries(books).Select(Path.GetFileName));
        Directory.Delete(books, recursive: true);
        Back(first);
        Back(noted);
        Assert.Equal(before, Listed(folder));
        Assert.False(Path.Exists(home), "An item whose own drive has a Trash touched the home one");
    }

    private void An_administrators_Trash_is_taken_only_with_its_sticky_bit_and_no_link()
    {
        string shared = Path.Combine(OtherDrive.Top, ".Trash");
        Assert.SkipWhen(Path.Exists(shared), $"{shared} is there already, an administrator's");
        const UnixFileMode Everyones = (UnixFileMode)0x1FF;
        string note = Path.Combine(folder, "note.txt");
        try
        {
            Directory.CreateDirectory(shared);
            File.SetUnixFileMode(shared, Everyones | UnixFileMode.StickyBit);
            string own = Path.Combine(shared, Libc.EffectiveUserId().ToString(System.Globalization.CultureInfo.InvariantCulture));
            WentTo(own, "an administrator's .Trash with its sticky bit");
            File.SetUnixFileMode(shared, Everyones);
            WentTo(OtherDrive.Trash, "a .Trash with no sticky bit, where another user could delete or put back what is the person's");
            Directory.Delete(shared, recursive: true);
            Directory.CreateSymbolicLink(shared, folder);
            WentTo(OtherDrive.Trash, "a .Trash that is a link, which leads where its maker chose");
        }
        finally
        {
            TestFolders.Delete(shared);
        }

        void WentTo(string trash, string beside)
        {
            File.WriteAllText(note, "note\n");
            Trashed went = Gone(note);
            Assert.True(PathNames.IsUnder(went.At, trash), $"Beside {beside}, a file went to {went.At}, not under {trash}");
            Back(went);
        }
    }

    private void An_item_whose_drive_takes_no_Trash_is_carried_to_the_home_one_and_back_whole()
    {
        string books = Books();
        string run = Path.Combine(folder, "run.sh");
        File.WriteAllText(run, "#!/bin/sh\n");
        File.SetUnixFileMode(run, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string link = Path.Combine(folder, "books");
        Directory.CreateSymbolicLink(link, Path.GetFileName(books));
        List<string> before = Listed(folder);
        Directory.CreateDirectory(OtherDrive.Trash);
        using IDisposable another = FoldersUp.HeldByAnother(OtherDrive.Trash);

        Trashed[] went = [Gone(link), Gone(books), Gone(run)];
        Assert.True(went.All(w => PathNames.IsUnder(w.At, Path.Combine(home, "files"))), $"With the drive's Trash another user's, items went to {string.Join(", ", went.Select(w => w.At))}, not the home Trash");
        Assert.True(Directory.EnumerateFileSystemEntries(folder).ToList() is [], $"What was carried left [{string.Join(", ", Directory.EnumerateFileSystemEntries(folder))}] where it was");
        Assert.Contains($"\nPath={folder}/run.sh\n", File.ReadAllText(went[2].Record!), StringComparison.Ordinal);
        foreach (Trashed item in went)
        {
            Back(item);
        }
        Assert.Equal(before, Listed(folder));
    }

    private void An_item_no_Trash_takes_stays_where_it_was_as_it_was()
    {
        Assert.SkipWhen(Libc.EffectiveUserId() == 0, "Root may write in every folder, so none can refuse it");
        string books = Books();
        string note = Path.Combine(folder, "note.txt");
        File.WriteAllText(note, "note\n");
        List<string> before = Listed(folder);
        Directory.CreateDirectory(OtherDrive.Trash);
        using IDisposable another = FoldersUp.HeldByAnother(OtherDrive.Trash);
        string files = Directory.CreateDirectory(Path.Combine(home, "files")).FullName;
        File.SetUnixFileMode(files, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            foreach (string item in (string[])[books, note])
            {
                Exception refused = Assert.ThrowsAny<Exception>(() => Trash.Move(item));
                Assert.True(refused is IOException or UnauthorizedAccessException, $"The refusal was not one the window says: {refused}");
            }
        }
        finally
        {
            File.SetUnixFileMode(files, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Assert.Equal(before, Listed(folder));
        Assert.True(Directory.EnumerateFileSystemEntries(Path.Combine(home, "info")).ToList() is [], "A refused item left its record in the Trash");
    }

    /// <summary>A folder of a name with spaces and letters beyond ASCII, holding a private folder, an empty one, a hidden file
    /// and links to a file, a folder and nothing.</summary>
    private string Books()
    {
        string books = Path.Combine(folder, "Räume und Bücher");
        Directory.CreateDirectory(Path.Combine(books, "leer"));
        Directory.CreateDirectory(Path.Combine(books, "private"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.WriteAllText(Path.Combine(books, "private", "Größe.txt"), "42\n");
        File.WriteAllText(Path.Combine(books, ".hidden"), "hidden\n");
        File.CreateSymbolicLink(Path.Combine(books, "size"), "private/Größe.txt");
        Directory.CreateSymbolicLink(Path.Combine(books, "empty"), "leer");
        File.CreateSymbolicLink(Path.Combine(books, "nothing"), "not there");
        Directory.SetLastWriteTimeUtc(Path.Combine(books, "leer"), new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        return books;
    }

    private static Trashed Gone(string path)
    {
        Trashed went = Trash.Move(path) ?? throw new InvalidOperationException($"The Trash kept {Path.GetFileName(path)} nowhere Passenger could find");
        Assert.True(Trash.Holds(went) && File.Exists(went.Record), $"The Trash does not hold {path} where it was said to go, {went.At}, with its record {went.Record}");
        return went;
    }

    private static void Back(Trashed went)
    {
        Trash.PutBack(went);
        Assert.False(Trash.Holds(went) || File.Exists(went.Record), $"{went.From} put back is still in the Trash, or its record is");
    }

    /// <summary>What a folder holds, each entry with its permissions, where a link leads, or a file's text.</summary>
    private static List<string> Listed(string folder) => [.. Directory.EnumerateFileSystemEntries(folder, "*", new EnumerationOptions { AttributesToSkip = 0, RecurseSubdirectories = true })
        .Select(path => new FileInfo(path).LinkTarget is { } led ? $"{path} -> {led}"
            : $"{path} {File.GetUnixFileMode(path)} {(File.Exists(path) ? File.ReadAllText(path) : $"{Directory.GetLastWriteTimeUtc(path):O}")}")
        .Order(StringComparer.Ordinal)];

    /// <summary>A moment as a record writes it, in the machine's own time.</summary>
    private const string Moment = @"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}";
}

/// <summary>A second drive on Linux that needs no root: /dev/shm, a file system in memory of its own mount, whose top any user
/// may write in.</summary>
internal static class OtherDrive
{
    public const string Top = "/dev/shm";

    /// <summary>The Trash of its own the drive keeps for the test's user.</summary>
    public static string Trash => Path.Combine(Top, $".Trash-{Libc.EffectiveUserId()}");

    /// <summary>Skips the test where there is no such drive.</summary>
    public static void Needed()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux keeps a Trash on each drive that Passenger finds by itself");
        Assert.SkipUnless(Environment.GetLogicalDrives().Contains(Top) && AtomicFile.Unwritable(Top) is null, $"{Top} is no mount of its own a user may write in here, so there is no second drive");
    }

    public static bool Holds(string path) => PathNames.IsUnder(path, Top);

    /// <summary>A new, empty folder on the drive, which <see cref="Forget"/> removes.</summary>
    public static string Create(string name) => Directory.CreateDirectory(Path.Combine(Top, $"passenger-{name}{Guid.NewGuid():N}")).FullName;

    /// <summary>Removes a folder made on the drive with what went from it to the drive's Trash, and the Trash once it holds
    /// nothing; nothing for a folder elsewhere.</summary>
    public static void Forget(string folder)
    {
        if (!Holds(folder))
        {
            return;
        }
        TestFolders.Delete(folder);
        string info = Path.Combine(Trash, "info");
        string files = Path.Combine(Trash, "files");
        if (!Directory.Exists(info))
        {
            TestFolders.Delete(Trash);
            return;
        }
        foreach (string record in Directory.EnumerateFiles(info, "*.trashinfo").Where(r => File.ReadAllText(r).Contains($"\nPath={Path.GetFileName(folder)}/", StringComparison.Ordinal)).ToList())
        {
            TestFolders.Delete(Path.Combine(files, Path.GetFileNameWithoutExtension(record)));
            File.Delete(Path.Combine(files, Path.GetFileNameWithoutExtension(record)));
            File.Delete(record);
        }
        if (!Directory.EnumerateFileSystemEntries(info).Any() && !Directory.EnumerateFileSystemEntries(files).Any())
        {
            TestFolders.Delete(Trash);
        }
    }
}
