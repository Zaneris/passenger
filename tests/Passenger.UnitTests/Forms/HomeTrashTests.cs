using System.Runtime.Versioning;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>What a Windows Forms program puts in the Recycle Bin, in freedesktop.org's home Trash (src/Passenger.Win32's Trash).</summary>
public sealed class HomeTrashTests
{
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void What_goes_to_the_trash_can_be_put_back_by_its_record_and_takes_no_others_place()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has a Recycle Bin of its own");
        string folder = Directory.CreateTempSubdirectory("trash-").FullName, trash = Path.Combine(folder, "Trash"), item = Path.Combine(folder, "a list.csv");
        try
        {
            foreach (string text in new[] { "first", "second" })
            {
                File.WriteAllText(item, text);
                Trash.PutIn(trash, item);
                Assert.False(File.Exists(item));
            }
            Assert.Equal(["first", "second"], new[] { "a list.csv", "a list.csv.2" }.Select(name => File.ReadAllText(Path.Combine(trash, "files", name))));
            string[] record = File.ReadAllLines(Path.Combine(trash, "info", "a list.csv.2.trashinfo"));
            Assert.Equal(["[Trash Info]", $"Path={item.Replace(" ", "%20", StringComparison.Ordinal)}"], record[..2]);
            Assert.ThrowsAny<IOException>(() => Trash.PutIn(trash, item));
            Assert.Equal(2, Directory.GetFiles(Path.Combine(trash, "info")).Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
