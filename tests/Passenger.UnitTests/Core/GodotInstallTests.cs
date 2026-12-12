using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>Which archive Install Godot takes from a release's SHA512-SUMS.txt: this system's .NET build of a stable Godot 4,
/// the processor's own before a universal one, with the SHA-512 listed beside it, and none where the release has none.</summary>
public sealed class GodotInstallTests
{
    private static readonly Uri Feed = new("https://github.com/godotengine/godot/releases/");

    private static readonly string Sha = new('a', 128);

    /// <summary>The lines of Godot 4.8's list, as its GitHub release gives them, each with its own SHA-512.</summary>
    private static string Sums(string version = "4.8-stable") => string.Join('\n', ((string[])
    [
        "Godot_v{0}_export_templates.tpz", "Godot_v{0}_linux.x86_64.zip", "Godot_v{0}_macos.universal.zip", "Godot_v{0}_mono_export_templates.tpz",
        "Godot_v{0}_mono_linux_arm64.zip", "Godot_v{0}_mono_linux_x86_64.zip", "Godot_v{0}_mono_macos.arm64.zip", "Godot_v{0}_mono_macos.x86_64.zip",
        "Godot_v{0}_mono_win64.zip", "Godot_v{0}_mono_windows_arm64.zip", "Godot_v{0}_win64.exe.zip",
    ]).Select((name, i) => $"{new string((char)('a' + i), 128)}  {string.Format(System.Globalization.CultureInfo.InvariantCulture, name, version)}")) + "\n";

    [Fact]
    public void Each_system_takes_its_own_dotnet_build_with_the_sha512_listed_beside_it()
    {
        (OSPlatform System, Architecture Processor, string Name, char Sha)[] cases =
        [
            (OSPlatform.Linux, Architecture.X64, "Godot_v4.8-stable_mono_linux_x86_64.zip", 'f'),
            (OSPlatform.Linux, Architecture.Arm64, "Godot_v4.8-stable_mono_linux_arm64.zip", 'e'),
            (OSPlatform.OSX, Architecture.Arm64, "Godot_v4.8-stable_mono_macos.arm64.zip", 'g'),
            (OSPlatform.OSX, Architecture.X64, "Godot_v4.8-stable_mono_macos.x86_64.zip", 'h'),
            (OSPlatform.Windows, Architecture.X64, "Godot_v4.8-stable_mono_win64.zip", 'i'),
            (OSPlatform.Windows, Architecture.Arm64, "Godot_v4.8-stable_mono_windows_arm64.zip", 'j'),
        ];
        foreach ((OSPlatform system, Architecture processor, string name, char sha) in cases)
        {
            GodotDownload? chosen = GodotInstall.Choose(Sums(), GodotInstall.ArchiveEndings(system, processor), Feed);
            Assert.True(chosen is { Version: "4.8-stable", Shown: "4.8" } && chosen.FileName == name && chosen.Sha512 == new string(sha, 128)
                && chosen.Url.AbsoluteUri == $"https://github.com/godotengine/godot/releases/download/4.8-stable/{name}",
                $"{system} on {processor} took {chosen?.FileName} ({chosen?.Url}, {chosen?.Sha512[..4]}…), not {name}");
        }
    }

    [Fact]
    public void A_mac_takes_the_universal_build_where_the_release_has_none_of_its_processor()
    {
        string sums = $"{Sha}  Godot_v4.4.1-stable_mono_linux_x86_64.zip\n{Sha}  Godot_v4.4.1-stable_mono_macos.universal.zip\n";
        GodotDownload? chosen = GodotInstall.Choose(sums, GodotInstall.ArchiveEndings(OSPlatform.OSX, Architecture.Arm64), Feed);
        Assert.Equal("Godot_v4.4.1-stable_mono_macos.universal.zip", chosen?.FileName);
        Assert.Equal("4.4.1", chosen?.Shown);
    }

    [Fact]
    public void A_release_of_godot_3_a_pre_release_or_a_list_without_this_systems_build_offers_none()
    {
        IReadOnlyList<string> linux = GodotInstall.ArchiveEndings(OSPlatform.Linux, Architecture.X64);
        Assert.Null(GodotInstall.Choose($"{Sha}  Godot_v3.6.3-stable_mono_linux_x86_64.zip\n", linux, Feed));
        Assert.Null(GodotInstall.Choose($"{Sha}  Godot_v4.9-beta2_mono_linux_x86_64.zip\n", linux, Feed));
        Assert.Null(GodotInstall.Choose($"{Sha}  Godot_v4.8-stable_linux.x86_64.zip\n{Sha}  Godot_v4.8-stable_mono_win64.zip\n", linux, Feed));
        Assert.Null(GodotInstall.Choose($"abc  Godot_v4.8-stable_mono_linux_x86_64.zip\n", linux, Feed));
        Assert.Empty(GodotInstall.ArchiveEndings(OSPlatform.Linux, Architecture.S390x));
    }
}
