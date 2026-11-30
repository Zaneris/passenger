using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A file's stamp is the file a read of its path reads: a symbolic link's moves as the file at the end of its links
/// is written, the link's own staying as it was made; a link to nothing, links that go round and a file not there have
/// none. A link's end is found one link at a time, a target rooted on no drive (Windows' \run) from its link's volume
/// root, and links that go round lead nowhere, a write through them refused.</summary>
public sealed class FileStampTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_files_stamp_is_the_file_a_read_of_its_path_reads() => Cases.AllApart<FileStampTests>(
        ("A links stamp moves as the file at the end of its links is written", test => test.A_links_stamp_moves_as_the_file_at_the_end_of_its_links_is_written()),
        ("A link to nothing links that go round and a file not there have no stamp", test => test.A_link_to_nothing_links_that_go_round_and_a_file_not_there_have_no_stamp()),
        ("A links end is followed one link at a time through a chain round a loop and from the volume root for a target rooted on no drive", test => test.A_links_end_is_followed_one_link_at_a_time_through_a_chain_round_a_loop_and_from_the_volume_root_for_a_target_rooted_on_no_drive()));

    private void A_links_stamp_moves_as_the_file_at_the_end_of_its_links_is_written()
    {
        string kept = Path.Join(root, "dotfiles", "vimrc");
        Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
        File.WriteAllText(kept, "nnoremap Q dd\n");
        string middle = Path.Join(root, "profile", "vimrc");
        Directory.CreateDirectory(Path.GetDirectoryName(middle)!);
        Link(() => File.CreateSymbolicLink(middle, kept));
        string link = Path.Join(root, "vimrc");
        Link(() => File.CreateSymbolicLink(link, Path.Join("profile", "vimrc")));
        File.SetLastWriteTimeUtc(kept, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new FileStamp(14, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)), FileStamp.Of(link));

        FileStamp before = FileStamp.Of(link)!.Value;
        File.WriteAllText(kept, "nnoremap Q dd\nnnoremap W dd\n");
        File.SetLastWriteTimeUtc(kept, new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.True(FileStamp.Of(link) is { } after && after != before && after == FileStamp.Of(kept),
            $"The link's stamp ({FileStamp.Of(link)}) did not follow the file it names ({FileStamp.Of(kept)}), so a change written there is never looked at again");
        Assert.Equal(new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc), FileStamp.WrittenAt(link));
    }

    private void A_link_to_nothing_links_that_go_round_and_a_file_not_there_have_no_stamp()
    {
        string dangling = Path.Join(root, "settings.json");
        Link(() => File.CreateSymbolicLink(dangling, Path.Join(root, "dotfiles", "settings.json")));
        string one = Path.Join(root, "one");
        string other = Path.Join(root, "other");
        Link(() => File.CreateSymbolicLink(one, other));
        Link(() => File.CreateSymbolicLink(other, one));

        Assert.Null(FileStamp.Of(dangling));
        Assert.Null(FileStamp.Of(one));
        Assert.Null(FileStamp.Of(Path.Join(root, "none")));
        Assert.Equal(DateTime.MinValue, FileStamp.WrittenAt(Path.Join(root, "none")));
    }

    private void A_links_end_is_followed_one_link_at_a_time_through_a_chain_round_a_loop_and_from_the_volume_root_for_a_target_rooted_on_no_drive()
    {
        string kept = Path.Join(root, "dotfiles", "vimrc");
        Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
        File.WriteAllText(kept, "set number\n");
        string middle = Path.Join(root, "profile", "vimrc");
        Directory.CreateDirectory(Path.GetDirectoryName(middle)!);
        Link(() => File.CreateSymbolicLink(middle, Path.Join("..", "dotfiles", "vimrc")));
        string chain = Path.Join(root, "vimrc");
        Link(() => File.CreateSymbolicLink(chain, middle));
        string one = Path.Join(root, "one");
        string other = Path.Join(root, "other");
        Link(() => File.CreateSymbolicLink(one, other));
        Link(() => File.CreateSymbolicLink(other, one));
        // As an extracted Linux root holds them: var/run to /run, which on Windows is rooted on no drive.
        string volume = Path.GetPathRoot(root)!;
        string rootless = Path.DirectorySeparatorChar + root[volume.Length..];
        string run = Path.Join(root, "rootfs", "var", "run");
        Directory.CreateDirectory(Path.GetDirectoryName(run)!);
        Link(() => File.CreateSymbolicLink(run, Path.Join(rootless, "dotfiles", "vimrc")));
        string missing = $"passenger-no-such-{Guid.NewGuid():N}";
        string gone = Path.Join(root, "rootfs", "var", "lock");
        Link(() => File.CreateSymbolicLink(gone, Path.DirectorySeparatorChar + missing));

        Assert.True(FileLinks.End(chain) == kept, $"The chain of links from {chain} led to {FileLinks.End(chain) ?? "nowhere"}, not to {kept} at its end");
        Assert.True(FileLinks.End(kept) == kept, $"A file that is no link led to {FileLinks.End(kept) ?? "nowhere"}, not to itself");
        Assert.True(FileLinks.End(one) is null, $"Links that go round led to {FileLinks.End(one)}, where no read could open anything");
        Assert.Throws<IOException>(() => AtomicFile.Target(one));
        Assert.True(FileLinks.End(run) == kept && FileStamp.Of(run) == FileStamp.Of(kept),
            $"A link to {Path.Join(rootless, "dotfiles", "vimrc")} led to {FileLinks.End(run) ?? "nowhere"} (stamped {FileStamp.Of(run)}), not to {kept} on its own volume");
        Assert.True(FileLinks.End(gone) == Path.Join(volume, missing) && FileStamp.Of(gone) is null,
            $"A link to {Path.DirectorySeparatorChar + missing}, there on no volume, led to {FileLinks.End(gone) ?? "nowhere"} (stamped {FileStamp.Of(gone)}), not to its volume's root");
    }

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
