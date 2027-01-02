using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>SHFileOperation on real files, with every question left out as a program may ask: what is one file by two spellings is never
/// copied over itself and then deleted. They hold on any disk, and are run on a drive on Linux that takes two cases for one by naming a folder there
/// (<see cref="DiskVariable"/>).</summary>
public sealed class FileOperationsTests : IDisposable
{
    private const uint Move = 1, Copy = 2, Rename = 4;

    private const string DiskVariable = "PASSENGER_TEST_DISK";

    private readonly string folder = Environment.GetEnvironmentVariable(DiskVariable) is { Length: > 0 } disk
        ? Directory.CreateDirectory(Path.Combine(disk, $"operations-{Guid.NewGuid():N}")).FullName : Directory.CreateTempSubdirectory("operations-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string At(string name) => Path.Combine(folder, name);

    private int Does(uint kind, string from, string to) => Does(kind, 0, [from], to);

    private unsafe int Does(uint kind, ushort flags, string[] from, string to)
    {
        const ushort Silent = 0x4, NoQuestions = 0x10, NoErrors = 0x400;
        fixed (char* source = string.Concat(from.Select(name => At(name) + "\0")) + "\0", target = At(to) + "\0")
        {
            FileOperation asked = new() { Kind = kind, From = source, To = target, Flags = (ushort)(flags | Silent | NoQuestions | NoErrors) };
            return FileOperations.SHFileOperationW(&asked);
        }
    }

    [Theory]
    [InlineData(Move)]
    [InlineData(Rename)]
    public void A_file_or_folder_given_other_letters_keeps_what_it_holds(uint kind)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        File.WriteAllText(At("list.txt"), "kept");
        Directory.CreateDirectory(At("held"));
        File.WriteAllText(At("held/one.txt"), "kept too");
        Assert.Equal(0, Does(kind, "list.txt", "LIST.TXT"));
        Assert.Equal("kept", File.ReadAllText(At("LIST.TXT")));
        Assert.Equal(["LIST.TXT", "held"], Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        if (kind == Rename)
        {
            Assert.Equal(0, Does(kind, "held", "Held"));
            Assert.Equal("kept too", File.ReadAllText(At("Held/one.txt")));
        }
    }

    /// <summary>A folder given other letters is into itself to a disk that has one name for both: that is refused, and nothing in it is gone.</summary>
    [Fact]
    public void A_folder_moved_to_its_own_name_in_other_letters_keeps_what_it_holds()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        Make("Held/One.txt", "Held/in/Two.txt");
        bool isOne = Directory.Exists(At("held"));
        Assert.Equal(isOne, Does(Move, "Held", "held") != 0);
        Assert.Equal(["Held/One.txt", "Held/in/Two.txt"], Held().Select(file => file[(file.IndexOf('=', StringComparison.Ordinal) + 1)..]));
        Assert.Equal(isOne, Does(Copy, isOne ? "Held" : "held", "HELD/below") != 0);
    }

    [Fact]
    public void A_file_of_two_names_moved_from_one_to_the_other_keeps_that_one()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        Make("one", "First");
        Assert.SkipUnless(Link(At("one"), At("two")) == 0, "the disk gives a file one name");
        Assert.Equal(0, Does(Move, "one", "two"));
        if (Link(At("First"), At("first")) == 0)
        {
            Assert.Equal(0, Does(Move, "First", "first"));
        }
        Assert.Equal(["first=First", "two=one"], Held().Select(file => file.Replace("First=", "first=", StringComparison.Ordinal)));
    }

    [DllImport("libc", EntryPoint = "link")]
    private static extern int Link([MarshalAs(UnmanagedType.LPUTF8Str)] string own, [MarshalAs(UnmanagedType.LPUTF8Str)] string made);

    /// <summary>A folder of the one moved to may be a link back into the one that is moved: its files would be written over themselves and then deleted.</summary>
    [Fact]
    public void A_folder_moved_over_a_link_that_leads_back_to_it_loses_nothing()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        Make("from/in/list.txt");
        Directory.CreateDirectory(At("to"));
        Leads("to/in", "from/in");
        Assert.NotEqual(0, Does(Move, "from/in", "to"));
        Assert.Equal("from/in/list.txt", File.ReadAllText(At("from/in/list.txt")));
    }

    [Fact]
    public void A_file_moved_to_where_it_is_by_way_of_a_link_stays()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        Directory.CreateDirectory(At("real"));
        Leads("other", "real");
        File.WriteAllText(At("real/list.txt"), "kept");
        Does(Move, "real/list.txt", "other/list.txt");
        Assert.Equal("kept", File.ReadAllText(At("real/list.txt")));
        Assert.NotEqual(0, Does(Copy, "real", "other/inside"));
        Assert.Equal(["list.txt"], Directory.GetFileSystemEntries(At("real")).Select(Path.GetFileName));
    }

    /// <summary>A copy that walked what it is writing would never end.</summary>
    [Theory]
    [InlineData(Copy, "docs/old")]
    [InlineData(Move, "docs/old")]
    [InlineData(Copy, "docs")]
    [InlineData(Move, "docs")]
    public void A_folder_goes_neither_into_itself_nor_below(uint kind, string to)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        Directory.CreateDirectory(At("docs"));
        File.WriteAllText(At("docs/list.txt"), "kept");
        Assert.NotEqual(0, Does(kind, "docs", to));
        Assert.Equal([At("docs"), At("docs/list.txt")], Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal));
    }

    /// <summary>To another disk a folder is copied and then deleted: where a file of it can't be read, the first is whole, and nothing of the half
    /// that was written is left, nor anything replaced.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [UnsupportedOSPlatform("windows")]
    public void A_folder_carried_to_another_disk_goes_whole_or_stays_whole(bool isThere)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        string[] held = ["a.txt", "b.txt", "in/c.txt"];
        Directory.CreateDirectory(At("from/in"));
        Array.ForEach(held, name => File.WriteAllText(At($"from/{name}"), name));
        File.SetUnixFileMode(At("from/in"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        if (isThere)
        {
            Directory.CreateDirectory(At("to"));
            File.WriteAllText(At("to/a.txt"), "was");
        }
        File.SetUnixFileMode(At("from/in/c.txt"), UnixFileMode.None);
        Assert.SkipUnless(File.GetUnixFileMode(At("from/in/c.txt")) == UnixFileMode.None, "the disk keeps no permissions");
        Assert.ThrowsAny<UnauthorizedAccessException>(() => FileOperations.Carry(At("from"), At("to"), leaves: false, overlaps: false));
        File.SetUnixFileMode(At("from/in/c.txt"), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Assert.Equal(held, held.Select(name => File.ReadAllText(At($"from/{name}"))));
        Assert.Equal(isThere ? ["was"] : [], Directory.Exists(At("to")) ? Directory.GetFiles(At("to"), "*", SearchOption.AllDirectories).Select(File.ReadAllText) : []);
        Assert.Equal(isThere, Directory.Exists(At("to")));

        FileOperations.Carry(At("from"), At("to"), leaves: false, overlaps: false);
        Assert.False(Directory.Exists(At("from")), "what was moved is still where it was");
        Assert.Equal(held, held.Select(name => File.ReadAllText(At($"to/{name}"))));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(At("to/in")));
    }

    /// <summary>A link to a folder, where the disk holds links.</summary>
    private void Leads(string link, string to)
    {
        try
        {
            Directory.CreateSymbolicLink(At(link), At(to));
        }
        catch (UnauthorizedAccessException)
        {
            Assert.Skip("the disk holds no links");
        }
    }

    /// <summary>Each file below the folder, by its path there, with what it holds.</summary>
    private string[] Held() => [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(file => $"{Path.GetRelativePath(folder, file)}={File.ReadAllText(file)}").Order(StringComparer.Ordinal)];

    private void Make(params string[] files)
    {
        foreach (string file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(At(file))!);
            File.WriteAllText(At(file), file);
        }
    }

    /// <summary>In a move the later of two of a name would be the only one of the first left: it stays where it is, said as a failure, and the rest
    /// goes. In a copy, where both are still there, the last wins.</summary>
    [Fact]
    public void Two_files_of_one_name_are_both_there_after_a_move()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        Make("a/x", "b/x", "b/z");
        Directory.CreateDirectory(At("to"));
        Assert.Equal(0, Does(Copy, 0, ["a/x", "b/x", "b/z"], "to"));
        Assert.Equal(["a/x=a/x", "b/x=b/x", "b/z=b/z", "to/x=b/x", "to/z=b/z"], Held());
        Directory.Delete(At("to"), recursive: true);
        Directory.CreateDirectory(At("to"));
        Assert.NotEqual(0, Does(Move, 0, ["a/x", "b/x", "b/z"], "to"));
        Assert.Equal(["b/x=b/x", "to/x=a/x", "to/z=b/z"], Held());
    }

    [Fact]
    public void Two_folders_of_one_name_become_one_and_no_file_of_theirs_is_lost()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        Make("a/docs/x", "b/docs/x", "b/docs/in/y");
        Directory.CreateDirectory(At("to"));
        Assert.NotEqual(0, Does(Move, 0, ["a/docs", "b/docs"], "to"));
        Assert.Equal(["b/docs/x=b/docs/x", "to/docs/in/y=b/docs/in/y", "to/docs/x=a/docs/x"], Held());
        Assert.False(Directory.Exists(At("a/docs")) || Directory.Exists(At("b/docs/in")), "a folder is left with nothing in it");
    }

    [Theory]
    [InlineData(Move)]
    [InlineData(Copy)]
    public void Two_files_of_one_name_get_a_name_each_where_the_program_asks_for_new_ones(uint kind)
    {
        const ushort NewNames = 0x8;
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        Make("a/x.txt", "b/x.txt", "to/x.txt");
        Assert.Equal(0, Does(kind, NewNames, ["a/x.txt", "b/x.txt"], "to"));
        Assert.Equal(["to/x (2).txt=a/x.txt", "to/x (3).txt=b/x.txt", "to/x.txt=to/x.txt"], Held().Where(file => file.StartsWith("to", StringComparison.Ordinal)));
    }

    /// <summary>Names that differ in case alone are two on one disk and one on another: whichever this is, no text is gone.</summary>
    [Fact]
    public void Names_are_compared_as_the_disk_they_go_to_compares_them()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        Make("a/LIST", "b/list");
        Directory.CreateDirectory(At("to"));
        bool isOne = File.Exists(At("a/list"));
        Assert.Equal(isOne, Does(Move, 0, ["a/LIST", "b/list"], "to") != 0);
        Assert.Equal(isOne ? ["b/list=b/list", "to/LIST=a/LIST"] : ["to/LIST=a/LIST", "to/list=b/list"], Held());
    }

    [Fact]
    public void A_name_as_long_as_the_disk_allows_is_copied()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        const int Longest = 255;
        string name = new('n', Longest);
        Make(name);
        Directory.CreateDirectory(At("to"));
        Assert.Equal(0, Does(Copy, name, "to"));
        Assert.Equal(name, File.ReadAllText(At($"to/{name}")));
    }

    [Fact]
    public void A_file_moved_onto_another_takes_its_place()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        File.WriteAllText(At("new.txt"), "new");
        File.WriteAllText(At("old.txt"), "old");
        Assert.Equal(0, Does(Move, "new.txt", "old.txt"));
        Assert.Equal(["old.txt"], Directory.GetFileSystemEntries(folder).Select(Path.GetFileName));
        Assert.Equal("new", File.ReadAllText(At("old.txt")));
    }
}
