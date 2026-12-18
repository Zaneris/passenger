using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A folder carried as from one volume to another (an Undo setting a made project aside under the state, Redo
/// bringing it back, a Trash on another drive) arrives as it was: its folder and file links still links to where they led,
/// what builds wrote under bin and obj, hidden files, and each entry's permissions and last write time, as do a file and a
/// link carried alone. A rename refused on one volume is no move between volumes.</summary>
public sealed class FolderMovesTests : IDisposable
{
    private static readonly DateTime Written = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_folder_carried_between_volumes_arrives_as_it_was() => Cases.AllApart<FolderMovesTests>(
        ("A folder carried away and back keeps its links build output hidden files and times", test => test.A_folder_carried_away_and_back_keeps_its_links_build_output_hidden_files_and_times()),
        ("A file and a link carried alone arrive as themselves", test => test.A_file_and_a_link_carried_alone_arrive_as_themselves()),
        ("A file last written through another hard link keeps that time", test => test.A_file_last_written_through_another_hard_link_keeps_that_time()),
        ("A carry refused leaves the folder where it was as it was and says why", test => test.A_carry_refused_leaves_the_folder_where_it_was_as_it_was_and_says_why()),
        ("A carry stopped leaves the folder where it was as it was and says it stopped", test => test.A_carry_stopped_leaves_the_folder_where_it_was_as_it_was_and_says_it_stopped()),
        ("A rename refused for a file held under the folder is thrown never taken for another volume", test => test.A_rename_refused_for_a_file_held_under_the_folder_is_thrown_never_taken_for_another_volume()));

    private void A_folder_carried_away_and_back_keeps_its_links_build_output_hidden_files_and_times()
    {
        string made = Path.Join(root, "volume-a", "Shop");
        string outside = Write(Path.Join(root, "elsewhere", "shared.txt"), "shared\n");
        Write(Path.Join(made, "Program.cs"), "class Program { }\n");
        Write(Path.Join(made, "Lib", "Code.cs"), "class Code { }\n");
        Write(Path.Join(made, "bin", "Debug", "Shop.dll"), "built\n");
        Write(Path.Join(made, "obj", "project.assets.json"), "{}\n");
        Write(Path.Join(made, ".editorconfig"), "root = true\n");
        Link(() => Directory.CreateSymbolicLink(Path.Join(made, "LibLink"), "Lib"));
        Link(() => File.CreateSymbolicLink(Path.Join(made, "Main.cs"), "Program.cs"));
        Link(() => File.CreateSymbolicLink(Path.Join(made, "shared.txt"), outside));
        Link(() => File.CreateSymbolicLink(Path.Join(made, "gone.txt"), "nothing-there.txt"));
        Write(Path.Join(made, "Secrets", "key.txt"), "key\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Join(made, "Secrets"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Directory.SetLastWriteTimeUtc(Path.Join(made, "Lib"), Written);
        List<string> before = Listed(made);

        string aside = Path.Join(root, "volume-b", "undone", "Shop");
        FolderMoves.Carry(made, aside);
        Assert.False(Directory.Exists(made), "The folder carried away is still where it was");
        Assert.Equal(before, Listed(aside));

        FolderMoves.Carry(aside, made);
        Assert.False(Directory.Exists(aside), "The folder carried back is still where it was set aside");
        Assert.Equal(before, Listed(made));
        Assert.Equal("shared\n", File.ReadAllText(Path.Join(made, "shared.txt")));
        Assert.Equal(["Shop"], Directory.EnumerateFileSystemEntries(Path.Join(root, "volume-a")).Select(Path.GetFileName));
    }

    private void A_file_and_a_link_carried_alone_arrive_as_themselves()
    {
        string from = Path.Join(root, "volume-a");
        string to = Path.Join(root, "volume-b");
        string run = Write(Path.Join(from, "run.sh"), "#!/bin/sh\n");
        Write(Path.Join(from, "Lib", "Code.cs"), "class Code { }\n");
        Link(() => File.CreateSymbolicLink(Path.Join(from, "gone.txt"), "nothing-there.txt"));
        Link(() => Directory.CreateSymbolicLink(Path.Join(from, "LibLink"), "Lib"));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(run, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        List<string> before = [.. Listed(from).Where(e => !e.StartsWith("Lib/", StringComparison.Ordinal))];

        foreach (string name in (string[])["run.sh", "gone.txt", "LibLink"])
        {
            FolderMoves.Carry(Path.Join(from, name), Path.Join(to, name));
        }
        Assert.Equal(before, Listed(to));
        Assert.Equal(["Lib"], Directory.EnumerateFileSystemEntries(from).Select(Path.GetFileName));
        Assert.Equal("class Code { }\n", File.ReadAllText(Path.Join(from, "Lib", "Code.cs")));
    }

    /// <summary>Windows goes on listing such a file with the time it had before (<see cref="Listed"/>), which a carry that
    /// took the listing's word would put over the one its copy already kept.</summary>
    private void A_file_last_written_through_another_hard_link_keeps_that_time()
    {
        string made = Path.Join(root, "volume-a", "Shop");
        string notes = Write(Path.Join(made, "notes.txt"), "notes\n");
        string other = Path.Join(Directory.CreateDirectory(Path.Join(root, "elsewhere")).FullName, "notes.txt");
        File.CreateHardLink(other, notes);
        File.AppendAllText(other, "more\n");
        DateTime written = File.GetLastWriteTimeUtc(other);
        Assert.NotEqual(Written, written);

        string aside = Path.Join(root, "volume-b", "Shop");
        FolderMoves.Carry(made, aside);
        Assert.Equal((written, "notes\nmore\n"), (File.GetLastWriteTimeUtc(Path.Join(aside, "notes.txt")), File.ReadAllText(Path.Join(aside, "notes.txt"))));
    }

    private void A_carry_refused_leaves_the_folder_where_it_was_as_it_was_and_says_why()
    {
        string made = Path.Join(root, "volume-a", "Shop");
        Write(Path.Join(made, "Program.cs"), "class Program { }\n");
        Write(Path.Join(made, "bin", "Shop.dll"), "built\n");
        List<string> before = Listed(made);
        string taken = Write(Path.Join(root, "volume-b", "Shop"), "a file where the folder would go\n");

        IOException refused = Assert.ThrowsAny<IOException>(() => FolderMoves.Carry(made, taken));
        Assert.Contains(taken, refused.Message, StringComparison.Ordinal);
        Assert.Equal(before, Listed(made));
        Assert.Equal(["Shop"], Directory.EnumerateFileSystemEntries(Path.Join(root, "volume-a")).Select(Path.GetFileName));
        Assert.Equal("a file where the folder would go\n", File.ReadAllText(taken));
    }

    /// <summary>A carry Stop ends (a delete to another drive's Trash) puts the folder back whole and says it stopped, not
    /// that the disk refused it, leaving nothing where it was going (#3125).</summary>
    private void A_carry_stopped_leaves_the_folder_where_it_was_as_it_was_and_says_it_stopped()
    {
        string made = Path.Join(root, "volume-a", "Shop");
        Write(Path.Join(made, "Program.cs"), "class Program { }\n");
        Write(Path.Join(made, "bin", "Shop.dll"), "built\n");
        List<string> before = Listed(made);
        string aside = Path.Join(root, "volume-b", "Shop");

        Assert.ThrowsAny<OperationCanceledException>(() => FolderMoves.Carry(made, aside, new CancellationToken(canceled: true)));
        Assert.Equal(before, Listed(made));
        Assert.Equal(["Shop"], Directory.EnumerateFileSystemEntries(Path.Join(root, "volume-a")).Select(Path.GetFileName));
        Assert.False(Path.Exists(aside), "A carry stopped left a copy where the folder was going");
    }

    /// <summary>Windows refuses a folder's rename while a file under it is open, however its reader shares it, as a virus
    /// scanner reading what was just written holds it: a copy of the folder beside it would meet the scanner again, so the
    /// refusal is the caller's to wait out or work around, never a move between volumes.</summary>
    private void A_rename_refused_for_a_file_held_under_the_folder_is_thrown_never_taken_for_another_volume()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a folder's rename for a file open under it");
        string unpacked = Path.Join(root, "unpacked", "shared");
        string file = Write(Path.Join(unpacked, "Microsoft.NETCore.App", "System.Private.CoreLib.dll"), "runtime\n");
        string target = Path.Join(root, "dotnet", "shared");

        using (FileStream held = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            bool renamed = false;
            Exception? refused = Record.Exception(() => renamed = FolderMoves.Renamed(unpacked, target));
            Assert.True(refused is IOException, refused is null
                ? $"A rename on one volume refused for a held file was taken for a move between volumes, to be carried (renamed: {renamed})"
                : $"The refusal came as {refused.GetType().Name}: {refused.Message}");
        }

        Assert.Equal(["shared"], Directory.EnumerateFileSystemEntries(Path.Join(root, "unpacked")).Select(Path.GetFileName));
        Assert.False(Directory.Exists(target), "The refused rename left something where the folder goes");
        Assert.True(FolderMoves.Renamed(unpacked, target), "Once let go, the folder was not renamed where it goes");
        Assert.Equal("runtime\n", File.ReadAllText(Path.Join(target, "Microsoft.NETCore.App", "System.Private.CoreLib.dll")));
    }

    /// <summary>Every entry under a folder, by its path from there: a link with where it leads, a file with its text, and
    /// each file and folder with its permissions and its own last write time, which Windows' listing of the folder may be
    /// behind.</summary>
    private static List<string> Listed(string folder)
    {
        List<string> listed = [];
        Walk(folder);
        listed.Sort(StringComparer.Ordinal);
        return listed;

        void Walk(string at)
        {
            foreach (FileSystemInfo entry in new DirectoryInfo(at).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }))
            {
                entry.Refresh();
                string name = Path.GetRelativePath(folder, entry.FullName).Replace('\\', '/');
                if (entry.LinkTarget is { } target)
                {
                    listed.Add($"{name} -> {target}");
                }
                else if (entry is DirectoryInfo)
                {
                    listed.Add($"{name}/ {Mode(entry)} at {entry.LastWriteTimeUtc:O}");
                    Walk(entry.FullName);
                }
                else
                {
                    listed.Add($"{name}: {File.ReadAllText(entry.FullName).Trim()} {Mode(entry)} at {entry.LastWriteTimeUtc:O}");
                }
            }
        }

        static string Mode(FileSystemInfo entry) => OperatingSystem.IsWindows() ? string.Empty : entry.UnixFileMode.ToString();
    }

    private static string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, Written);
        return path;
    }

    /// <summary>Makes a link, the test skipped where the system lets this user make none (Windows without Developer Mode).</summary>
    private static void Link(Func<FileSystemInfo> make)
    {
        try
        {
            make();
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Windows lets this user make no symlink: {refused.Message}");
        }
    }
}
