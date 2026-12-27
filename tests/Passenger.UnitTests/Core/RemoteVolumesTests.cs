using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>The volumes another machine holds, told from what the system says of its own (<see cref="RemoteVolumes"/>).</summary>
public class RemoteVolumesTests
{
    [Fact]
    public void A_drive_or_a_mount_is_another_machines_by_what_the_system_says_of_it() => Cases.All(
        ("a drive is on the share its redirector's device names, whichever redirector, and a disk's is on none", Drives),
        ("a mount is another machine's by its file system, its folder's name read with its spaces", Mounts),
        ("this machine's own temporary folder is on no other's volume", () => Assert.Null(RemoteVolumes.Of(Path.GetTempPath()))));

    private static void Drives()
    {
        static string? Of(string? device) => RemoteVolumes.MappedTo(device, 'Z', letter => letter == 'Y' ? @"\\other\share" : null);
        Assert.Equal(@"\\server\code", Of(@"\Device\LanmanRedirector\;Z:0000000000012345\server\code"));
        Assert.Equal(@"\\server\code", Of(@"\Device\Mup\;LanmanRedirector\;z:0000000000012345\server\code\below"));
        Assert.Equal(@"\\server\code", Of(@"\??\UNC\server\code\below"));
        Assert.Equal(@"\\other\share", Of(@"\??\Y:\folder"));
        Assert.Null(Of(@"\??\C:\folder"));
        Assert.Null(Of(@"\??\Z:\folder"));
        Assert.Null(Of(@"\Device\HarddiskVolume3"));
        Assert.Null(Of(null));
    }

    private static void Mounts() => Assert.Equal(
        [("/", false), ("/home/ada/My code", true), ("/run/user/1000/gvfs", true), ("/media/ada/STICK", false)],
        RemoteVolumes.OfLinux(
        [
            "29 1 259:2 / / rw,relatime shared:1 - ext4 /dev/nvme0n1p2 rw",
            @"310 29 0:52 / /home/ada/My\040code rw,relatime shared:170 - cifs //server/code rw,vers=3.1.1",
            "88 29 0:45 / /run/user/1000/gvfs rw,nosuid shared:71 master:3 - fuse.gvfsd-fuse gvfsd-fuse rw",
            "91 29 8:17 / /media/ada/STICK rw shared:72 - vfat /dev/sdb1 rw",
            "not a line of mountinfo",
        ]));
}
