using System.Globalization;

namespace Passenger.Core;

/// <summary>What adds a font for a language's script to a Linux lacking one: the command installing one on the distribution
/// /etc/os-release names (by its ID, then ID_LIKE's, as install.sh names DejaVu's, and by its VERSION_ID where a release's
/// package has another name), else the family to look for.</summary>
public static class LinuxFonts
{
    /// <summary>The commands installing a font for a language, by its tag, the first taking a distribution /etc/os-release
    /// names among its ID and ID_LIKE at its release; and the family to name where none does. Enterprise Linux 8 and 9 (RHEL,
    /// CentOS Stream, Rocky, AlmaLinux, and Oracle Linux, whose ID_LIKE is fedora alone) package Noto Sans CJK as
    /// google-noto-sans-cjk-ttc-fonts, Enterprise Linux 10 and Fedora as google-noto-sans-cjk-fonts.</summary>
    private static readonly Dictionary<string, (string Family, Install[] Commands)> Packages = new(StringComparer.Ordinal)
    {
        ["zh-Hans"] = ("Noto Sans CJK", [
            new(["debian", "ubuntu"], "sudo apt install fonts-noto-cjk"),
            new(["fedora", "rhel", "centos"], "sudo dnf install google-noto-sans-cjk-ttc-fonts", Below: 10),
            new(["fedora", "rhel", "centos"], "sudo dnf install google-noto-sans-cjk-fonts"),
            new(["arch"], "sudo pacman -S noto-fonts-cjk"),
            new(["opensuse", "suse", "sles"], "sudo zypper install noto-sans-sc-fonts"),
            new(["alpine"], "sudo apk add font-noto-cjk"),
        ]),
        ["ja"] = ("Noto Sans CJK", [
            new(["debian", "ubuntu"], "sudo apt install fonts-noto-cjk"),
            new(["fedora", "rhel", "centos"], "sudo dnf install google-noto-sans-cjk-ttc-fonts", Below: 10),
            new(["fedora", "rhel", "centos"], "sudo dnf install google-noto-sans-cjk-fonts"),
            new(["arch"], "sudo pacman -S noto-fonts-cjk"),
            new(["opensuse", "suse", "sles"], "sudo zypper install noto-sans-jp-fonts"),
            new(["alpine"], "sudo apk add font-noto-cjk"),
        ]),
        ["hi"] = ("Noto Sans Devanagari", [
            new(["debian", "ubuntu"], "sudo apt install fonts-noto-core"),
            new(["fedora", "rhel", "centos"], "sudo dnf install google-noto-sans-devanagari-fonts"),
            new(["arch"], "sudo pacman -S noto-fonts"),
            new(["opensuse", "suse", "sles"], "sudo zypper install noto-sans-devanagari-fonts"),
            new(["alpine"], "sudo apk add font-noto-devanagari"),
        ]),
        ["pa"] = ("Noto Sans Gurmukhi", [
            new(["debian", "ubuntu"], "sudo apt install fonts-noto-core"),
            new(["fedora", "rhel", "centos"], "sudo dnf install google-noto-sans-gurmukhi-fonts"),
            new(["arch"], "sudo pacman -S noto-fonts"),
            new(["opensuse", "suse", "sles"], "sudo zypper install noto-sans-gurmukhi-fonts"),
            new(["alpine"], "sudo apk add font-noto-gurmukhi"),
        ]),
    };

    /// <summary>A command installing a font on the distributions named, of any release or of one whose VERSION_ID's first
    /// number is below <paramref name="Below"/>.</summary>
    private sealed record Install(string[] Ids, string Command, int? Below = null)
    {
        /// <summary>Whether it installs on a distribution of this ID or one of its variants (opensuse-leap), at this release.</summary>
        public bool Takes(string id, int release) =>
            (Below is not int below || release < below) && Ids.Any(i => id == i || id.StartsWith(i + "-", StringComparison.Ordinal));
    }

    /// <summary>What adds a font for a language whose script no installed face draws: the command installing one, where one
    /// is known for the distribution, else the family to look for, where one is known for the language.</summary>
    public sealed record Lack(string? Command, string? Family);

    /// <summary>What adds a font for a language (its culture's tag) on the distribution an os-release file names.</summary>
    public static Lack For(string tag, string? osRelease)
    {
        string? command = null;
        string? family = null;
        if (Packages.TryGetValue(tag, out (string Family, Install[] Commands) known))
        {
            family = known.Family;
            int release = Release(osRelease);
            command = DistributionIds(osRelease)
                .Select(id => known.Commands.FirstOrDefault(c => c.Takes(id, release))?.Command)
                .FirstOrDefault(c => c is not null);
        }
        return new Lack(command, family);
    }

    /// <summary>The first number of an os-release file's VERSION_ID ("9" of "9.5"); past every bound where it has none.</summary>
    private static int Release(string? osRelease)
    {
        string? line = osRelease?.Split('\n').FirstOrDefault(l => l.StartsWith("VERSION_ID=", StringComparison.Ordinal));
        string version = line is null ? "" : line["VERSION_ID=".Length..].Trim().Trim('"', '\'');
        return int.TryParse(version.Split('.')[0], NumberStyles.None, CultureInfo.InvariantCulture, out int release) ? release : int.MaxValue;
    }

    /// <summary>The distributions an os-release file names, its ID first, then each of ID_LIKE's, unquoted.</summary>
    private static IEnumerable<string> DistributionIds(string? osRelease)
    {
        string[] lines = osRelease?.Split('\n') ?? [];
        foreach (string key in (string[])["ID=", "ID_LIKE="])
        {
            foreach (string line in lines.Where(l => l.StartsWith(key, StringComparison.Ordinal)))
            {
                foreach (string id in line[key.Length..].Trim().Trim('"', '\'').Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    yield return id;
                }
            }
        }
    }
}
