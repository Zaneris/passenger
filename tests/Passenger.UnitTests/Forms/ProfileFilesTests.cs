using Passenger.Core;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>Files of settings (INI) as Windows' functions change them off Windows: nothing a person has in one is lost by it (src/Passenger.Win32's ProfileFile).</summary>
public sealed class ProfileFilesTests : IDisposable
{
    private const string Section = "Shop", Before = "; mine\r\n[Shop]\r\nTill=3\r\n";
    private const UnixFileMode Persons = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly string folder = Directory.CreateTempSubdirectory("inis-").FullName;

    private string Ini => Path.Combine(folder, "app.ini");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private bool Set(string key, string? value) => ProfileFile.Change(Ini, file => file.Set(Section, key, value), Path.Combine(folder, "held"));

    [Theory]
    [InlineData(UnixFileMode.UserWrite)]
    [InlineData(UnixFileMode.UserRead)]
    [InlineData(UnixFileMode.None)]
    public void A_file_that_cant_be_read_or_written_is_left_as_it_is_though_its_folder_takes_another(UnixFileMode rights)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Rights are a Unix system's");
            return;
        }
        Assert.SkipWhen(Environment.UserName == "root", "Root reads every file");
        const int NotLetIn = 5;
        File.WriteAllText(Ini, Before);
        File.SetUnixFileMode(Ini, rights);
        Assert.False(Set("Drawer", "1"), "a change that wasn't made is told as one");
        Assert.Equal(NotLetIn, LastError.Last);
        Assert.Equal(rights, File.GetUnixFileMode(Ini));
        File.SetUnixFileMode(Ini, Persons);
        Assert.Equal(Before, File.ReadAllText(Ini));
        Assert.Single(Directory.GetFiles(folder));
    }

    [Fact]
    public void A_file_in_a_folder_that_takes_no_other_is_written_where_it_is()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Rights are a Unix system's");
            return;
        }
        Assert.SkipWhen(Environment.UserName == "root", "Root writes in every folder");
        File.WriteAllText(Ini, Before);
        Directory.CreateDirectory(Path.Combine(folder, "held"));
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.True(Set("Till", null), "a file that may be written isn't");
            Assert.True(Set("Drawer", "1"), "a file that may be written isn't");
        }
        finally
        {
            File.SetUnixFileMode(folder, Persons | UnixFileMode.UserExecute);
        }
        Assert.Equal("; mine\r\n[Shop]\r\nDrawer=1\r\n", File.ReadAllText(Ini));
    }

    [Fact]
    public void A_file_another_program_holds_is_left_as_it_is()
    {
        const int InUse = 32;
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows tells its own functions what failed");
        File.WriteAllText(Ini, Before);
        using (new FileStream(Ini, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(Set("Drawer", "1"), "a change that wasn't made is told as one");
        }
        Assert.Equal(InUse, LastError.Last);
        Assert.Equal(Before, File.ReadAllText(Ini));
    }

    [Fact]
    public void A_link_stays_one_and_a_files_rights_stay_its_own()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Rights are a Unix system's");
            return;
        }
        string kept = Path.Combine(folder, "kept.ini");
        File.WriteAllText(kept, Before);
        File.SetUnixFileMode(kept, Persons);
        File.CreateSymbolicLink(Ini, kept);
        Assert.True(Set("Till", "4"), "a file that is a link can't be changed");
        Assert.Equal(kept, new FileInfo(Ini).LinkTarget);
        Assert.Equal(Before.Replace('3', '4'), File.ReadAllText(kept));
        Assert.Equal(Persons, File.GetUnixFileMode(kept));
    }

    [Fact]
    public void Two_that_change_one_file_lose_none_of_each_others_keys()
    {
        const int Each = 40;
        ApartScheduler.ForEach("ini program", ["one", "other"], 2, TestContext.Current.CancellationToken, name =>
        {
            for (int i = 0; i < Each; i++)
            {
                Assert.True(Set($"{name}{i}", "x"));
            }
        });
        Assert.Equal(2 * Each, ProfileFile.Of(Ini).Keys(Section).Count());
    }
}
