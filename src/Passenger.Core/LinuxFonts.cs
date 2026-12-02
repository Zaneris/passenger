namespace Passenger.Core;

/// <summary>What a Linux lacking a font for a language's script is told, in English, which the fonts Passenger carries always
/// draw: the command installing one on the distribution /etc/os-release names (by its ID, then ID_LIKE's, as install.sh
/// names DejaVu's), else the font to look for.</summary>
[VerbatimWords("why a language's words draw as boxes, said in English, the one language whose words the fonts Passenger carries always draw")]
public static class LinuxFonts
{
    /// <summary>The command installing a font for a language, by its tag, on each distribution /etc/os-release names among
    /// its ID and ID_LIKE; and the family to name where it names none of them.</summary>
    private static readonly Dictionary<string, (string Family, (string[] Ids, string Command)[] Commands)> Packages = new(StringComparer.Ordinal)
    {
        ["zh-Hans"] = ("Noto Sans CJK", [
            (["debian", "ubuntu"], "sudo apt install fonts-noto-cjk"),
            (["fedora", "rhel", "centos"], "sudo dnf install google-noto-sans-cjk-fonts"),
            (["arch"], "sudo pacman -S noto-fonts-cjk"),
            (["opensuse", "suse", "sles"], "sudo zypper install noto-sans-sc-fonts"),
            (["alpine"], "sudo apk add font-noto-cjk"),
        ]),
        ["hi"] = ("Noto Sans Devanagari", [
            (["debian", "ubuntu"], "sudo apt install fonts-noto-core"),
            (["fedora", "rhel", "centos"], "sudo dnf install google-noto-sans-devanagari-fonts"),
            (["arch"], "sudo pacman -S noto-fonts"),
            (["opensuse", "suse", "sles"], "sudo zypper install noto-sans-devanagari-fonts"),
            (["alpine"], "sudo apk add font-noto-devanagari"),
        ]),
        ["pa"] = ("Noto Sans Gurmukhi", [
            (["debian", "ubuntu"], "sudo apt install fonts-noto-core"),
            (["fedora", "rhel", "centos"], "sudo dnf install google-noto-sans-gurmukhi-fonts"),
            (["arch"], "sudo pacman -S noto-fonts"),
            (["opensuse", "suse", "sles"], "sudo zypper install noto-sans-gurmukhi-fonts"),
            (["alpine"], "sudo apk add font-noto-gurmukhi"),
        ]),
    };

    /// <summary>What is said where a language's script draws in no face, in English, and the command that adds one where one
    /// is known.</summary>
    public sealed record Lack(string Said, string? Command);

    /// <summary>What is said of a language (its culture's tag and English name) whose script no installed face draws, naming
    /// the command that installs one on the distribution an os-release file names, else the font to look for.</summary>
    public static Lack For(string tag, string name, string? osRelease)
    {
        string? command = null;
        string? family = null;
        if (Packages.TryGetValue(tag, out (string Family, (string[] Ids, string Command)[] Commands) known))
        {
            family = known.Family;
            command = DistributionIds(osRelease).Select(id => known.Commands.FirstOrDefault(c => c.Ids.Any(i => id == i || id.StartsWith(i + "-", StringComparison.Ordinal))).Command)
                .FirstOrDefault(c => c is not null);
        }
        string install = command is not null ? $"install one, as with {command}"
            : family is not null ? $"install one, such as your distribution's {family}"
            : "install one from your distribution's packages";
        return new Lack($"No installed font draws {name}, so its words show as boxes: {install}, then start Passenger again.", command);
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
