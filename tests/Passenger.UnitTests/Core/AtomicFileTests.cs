using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A file that may be a symbolic link is written to the file it names: the link, made by a relative path as a
/// dotfiles manager makes one, stays the link it was, and the file at the end of its links takes the bytes. On Windows a
/// file's own access control list stays through a write, and one its folder gives stays the folder's. A write lands over a
/// file another program reads sharing its deletion; on Windows one sharing none refuses it, the file kept. A file written
/// to be new takes its place only where none is, never over one made meanwhile.</summary>
public sealed partial class AtomicFileTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_file_written_whole_replaces_the_old_at_once_keeping_a_link_and_its_own_access() => Cases.AllApart<AtomicFileTests>(
        ("A link written through its target stays the link and the file it names takes the bytes", test => test.A_link_written_through_its_target_stays_the_link_and_the_file_it_names_takes_the_bytes()),
        ("A link to a link is written to the file at the end of both", test => test.A_link_to_a_link_is_written_to_the_file_at_the_end_of_both()),
        ("A link whose file is not there yet makes that file and stays the link", test => test.A_link_whose_file_is_not_there_yet_makes_that_file_and_stays_the_link()),
        ("A path that is no link is its own target whether or not it is there", test => test.A_path_that_is_no_link_is_its_own_target_whether_or_not_it_is_there()),
        ("On Windows a write keeps a files own access control list and leaves one its folder gives inherited", test =>
        {
            if (OperatingSystem.IsWindows())
            {
                test.On_Windows_a_write_keeps_a_files_own_access_control_list_and_leaves_one_its_folder_gives_inherited();
            }
            else
            {
                Assert.Skip("An access control list of a file's own, apart from its mode, is Windows'");
            }
        }));

    private void A_link_written_through_its_target_stays_the_link_and_the_file_it_names_takes_the_bytes()
    {
        string kept = Write(Path.Join(root, "dotfiles", "settings.json"), "{}\n");
        string link = Path.Join(root, "home", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        Link(() => File.CreateSymbolicLink(link, Path.Join("..", "dotfiles", "settings.json")));

        Assert.Equal(kept, AtomicFile.Target(link));
        AtomicFile.Write(AtomicFile.Target(link), "{ \"theme\": \"light\" }\n"u8);

        Assert.True(new FileInfo(link).LinkTarget == Path.Join("..", "dotfiles", "settings.json"),
            $"The link is no longer the one into the dotfiles folder (it links to {new FileInfo(link).LinkTarget ?? "nothing"}), so the person's later changes there never reach it");
        Assert.Equal("{ \"theme\": \"light\" }\n", File.ReadAllText(kept));
        string[] beside = Directory.GetFiles(Path.Join(root, "dotfiles"));
        Assert.True(beside.Length == 1, $"The write left {string.Join(", ", beside)} in the dotfiles folder, where only the file it wrote should be");
    }

    private void A_link_to_a_link_is_written_to_the_file_at_the_end_of_both()
    {
        string kept = Write(Path.Join(root, "dotfiles", ".zshrc"), "alias ll='ls -l'\n");
        string middle = Path.Join(root, "profile", ".zshrc");
        Directory.CreateDirectory(Path.GetDirectoryName(middle)!);
        Link(() => File.CreateSymbolicLink(middle, kept));
        string link = Path.Join(root, ".zshrc");
        Link(() => File.CreateSymbolicLink(link, Path.Join("profile", ".zshrc")));

        Assert.Equal(kept, AtomicFile.Target(link));
        AtomicFile.Write(AtomicFile.Target(link), "export PATH\n"u8);

        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.NotNull(new FileInfo(middle).LinkTarget);
        Assert.Equal("export PATH\n", File.ReadAllText(kept));
    }

    private void A_link_whose_file_is_not_there_yet_makes_that_file_and_stays_the_link()
    {
        Directory.CreateDirectory(Path.Join(root, "dotfiles"));
        string link = Path.Join(root, "settings.json");
        Link(() => File.CreateSymbolicLink(link, Path.Join("dotfiles", "settings.json")));

        AtomicFile.Write(AtomicFile.Target(link), "{}\n"u8);

        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal("{}\n", File.ReadAllText(Path.Join(root, "dotfiles", "settings.json")));
    }

    private void A_path_that_is_no_link_is_its_own_target_whether_or_not_it_is_there()
    {
        string file = Write(Path.Join(root, "settings.json"), "{}\n");
        Assert.Equal(file, AtomicFile.Target(file));
        string missing = Path.Join(root, "missing", "settings.json");
        Assert.Equal(missing, AtomicFile.Target(missing));
    }

    /// <summary>A folder whose list marks what it gives as inherited, as a person's own folders are: one file in it given a
    /// list of its own, inheritance off, that lets everyone read it, as a person shares one file; another with only what the
    /// folder gives. A write keeps the first's owner, entries and marks as they were, and the second's all inherited still.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void On_Windows_a_write_keeps_a_files_own_access_control_list_and_leaves_one_its_folder_gives_inherited()
    {
        string me = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        string shared = Path.Join(root, "shared");
        Directory.CreateDirectory(shared);
        System.Security.AccessControl.DirectorySecurity folder = new();
        folder.SetSecurityDescriptorSddlForm($"D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;{me})", System.Security.AccessControl.AccessControlSections.Access);
        new DirectoryInfo(shared).SetAccessControl(folder);
        string own = Write(Path.Join(shared, "own.json"), "old\n");
        System.Security.AccessControl.FileSecurity locked = new();
        locked.SetSecurityDescriptorSddlForm($"D:PAI(A;;FA;;;SY)(A;;FA;;;{me})(A;;FR;;;WD)", System.Security.AccessControl.AccessControlSections.Access);
        new FileInfo(own).SetAccessControl(locked);
        string inherited = Write(Path.Join(shared, "inherited.json"), "old\n");
        string ownBefore = Access(own);
        string inheritedBefore = Access(inherited);
        Assert.True(InheritedOnly(inherited), $"The folder gave its new file a list of its own ({inheritedBefore}), so nothing here is only inherited");

        AtomicFile.Write(own, "new\n"u8);
        AtomicFile.Write(inherited, "new\n"u8);

        Assert.Equal("new\n", File.ReadAllText(own));
        Assert.True(Access(own) == ownBefore, $"The write gave the file {Access(own)} in place of its own {ownBefore}: everyone it shared the file with to read, or its inheritance turned off, gone");
        Assert.Equal("new\n", File.ReadAllText(inherited));
        Assert.True(InheritedOnly(inherited) && Access(inherited) == inheritedBefore,
            $"The write gave a file whose list its folder gave {Access(inherited)} in place of {inheritedBefore}, a list of its own that no change to the folder's reaches");
    }

    /// <summary>A file's owner and access control list as stored, entries and marks, in the system's own words (SDDL).</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string Access(string path) => Security(path).GetSddlForm(System.Security.AccessControl.AccessControlSections.Owner | System.Security.AccessControl.AccessControlSections.Access);

    /// <summary>Whether a file's list is all its folder gives: inheritance on and every entry marked inherited.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool InheritedOnly(string path) => Security(path) is { } security
        && !security.ControlFlags.HasFlag(System.Security.AccessControl.ControlFlags.DiscretionaryAclProtected)
        && security.DiscretionaryAcl is { Count: > 0 } list && list.Cast<System.Security.AccessControl.GenericAce>().All(e => e.IsInherited);

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static System.Security.AccessControl.RawSecurityDescriptor Security(string path)
    {
        const uint OwnerAndList = 0x1 | 0x4;
        byte[] descriptor = new byte[4096];
        Assert.True(GetFileSecurity(path, OwnerAndList, descriptor, (uint)descriptor.Length, out uint _),
            $"{Path.GetFileName(path)}'s owner and list could not be read: {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}");
        return new System.Security.AccessControl.RawSecurityDescriptor(descriptor, 0);
    }

    [System.Runtime.InteropServices.LibraryImport("advapi32.dll", EntryPoint = "GetFileSecurityW", SetLastError = true, StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool GetFileSecurity(string path, uint asked, byte[] descriptor, uint length, out uint needed);

    [Fact]
    public void A_write_over_a_file_another_program_holds_lands_or_is_refused_keeping_the_file() => Cases.AllApart<AtomicFileTests>(
        ("A write lands over a file another program reads sharing its deletion which reads on in the old one", test => test.A_write_lands_over_a_file_another_program_reads_sharing_its_deletion_which_reads_on_in_the_old_one()),
        ("On Windows a write over a file another program reads sharing no deletion is refused and the file kept", test => test.On_Windows_a_write_over_a_file_another_program_reads_sharing_no_deletion_is_refused_and_the_file_kept()),
        ("A file written to be new takes its place only where none is leaving one made meanwhile as it is", test => test.A_file_written_to_be_new_takes_its_place_only_where_none_is_leaving_one_made_meanwhile_as_it_is()));

    private void A_write_lands_over_a_file_another_program_reads_sharing_its_deletion_which_reads_on_in_the_old_one()
    {
        string file = Write(Path.Join(root, "layout.json"), "old\n");
        using FileStream reading = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        AtomicFile.Write(file, "new\n"u8);

        Assert.Equal("new\n", File.ReadAllText(file));
        using StreamReader opened = new(reading);
        Assert.Equal("old\n", opened.ReadToEnd());
        string[] beside = Directory.GetFiles(root);
        Assert.True(beside.Length == 1, $"The write left {string.Join(", ", beside)} beside the file it wrote");
    }

    private void On_Windows_a_write_over_a_file_another_program_reads_sharing_no_deletion_is_refused_and_the_file_kept()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a move over a file another program has open");
        string file = Write(Path.Join(root, "layout.json"), "old\n");
        using FileStream reading = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        Exception? refused = Record.Exception(() => AtomicFile.Write(file, "new\n"u8));

        Assert.True(refused is IOException or UnauthorizedAccessException, $"The write over the held file was not refused as one the writer tries again: {refused?.GetType().Name ?? "it went ahead"}");
        Assert.Equal("old\n", File.ReadAllText(file));
        string[] beside = Directory.GetFiles(root);
        Assert.True(beside.Length == 1, $"The refused write left {string.Join(", ", beside)} beside the file");
    }

    private void A_file_written_to_be_new_takes_its_place_only_where_none_is_leaving_one_made_meanwhile_as_it_is()
    {
        string path = Path.Join(root, "SceneDelegate.cs");
        string written = Write(Path.Join(root, "first" + AtomicFile.Temporary), "written\n");

        Assert.True(AtomicFile.MoveNew(written, path), "A file written to be new did not take a place where no file was");
        Assert.Equal("written\n", File.ReadAllText(path));
        Assert.False(File.Exists(written));

        string again = Write(Path.Join(root, "again" + AtomicFile.Temporary), "again\n");
        Assert.False(AtomicFile.MoveNew(again, path), "A file written to be new took the place of one already there");
        Assert.Equal("written\n", File.ReadAllText(path));
        Assert.False(File.Exists(again), "The file written to be new was left beside the one it was refused over");
    }

    private static string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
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
