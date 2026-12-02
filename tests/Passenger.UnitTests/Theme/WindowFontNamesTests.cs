using Passenger.App;
using Passenger.Core;

namespace Passenger.UnitTests.Theme;

/// <summary>The window's typeface a setting names: the carried Inter where it names none or Inter, the system's own UI
/// font by system-ui (macOS's hidden San Francisco where it draws, else the platform's default family), an installed
/// family spelt as installed, and a name nothing has as missing; Settings lists the installed ones a person may choose. A
/// language no installed font draws (Chinese, Hindi, Punjabi: Passenger carries no font for a script) names the command
/// that installs one on the distribution and release os-release names.</summary>
public class WindowFontNamesTests
{
    private static readonly string[] Installed = ["Segoe UI", "Arial", "JetBrains Mono", ".AppleSystemUIFont", "Noto Sans"];

    [Fact]
    public void The_windows_font_is_the_family_named_installed_or_the_carried_Inter() => Cases.All(
        ("no name or Inter is the carried Inter", () => Cases.Each<string?>(
        [
            null,
            " inter ",
        ], No_name_or_Inter_is_the_carried_Inter)),
        ("system ui is the systems own family whatever it is here", () => Cases.Each<string>(
        [
            " System-UI ",
        ], System_ui_is_the_systems_own_family_whatever_it_is_here)),
        ("an installed family is taken by any letter case and spelt as installed", An_installed_family_is_taken_by_any_letter_case_and_spelt_as_installed),
        ("the system font is San Francisco where macOS draws it and the platforms default elsewhere", The_system_font_is_San_Francisco_where_macOS_draws_it_and_the_platforms_default_elsewhere),
        ("the system choice names its family unless the system hides it", The_system_choice_names_its_family_unless_the_system_hides_it),
        ("a language no font draws names the command installing one on the distribution and release os release names or else the font", () => Cases.Each<(string, string, string?, string)>(
        [
            ("zh-Hans", "Simplified Chinese", "NAME=\"Ubuntu\"\nID=ubuntu\nID_LIKE=debian\n", "install one, as with sudo apt install fonts-noto-cjk, then"),
            ("zh-Hans", "Simplified Chinese", "ID=\"rocky\"\nID_LIKE=\"rhel centos fedora\"\nVERSION_ID=\"9.5\"\n", "install one, as with sudo dnf install google-noto-sans-cjk-ttc-fonts, then"),
            ("zh-Hans", "Simplified Chinese", "ID=\"ol\"\nID_LIKE=\"fedora\"\nVERSION_ID=\"9.6\"\n", "install one, as with sudo dnf install google-noto-sans-cjk-ttc-fonts, then"),
            ("zh-Hans", "Simplified Chinese", "ID=\"centos\"\nID_LIKE=\"rhel fedora\"\nVERSION_ID=\"10\"\n", "install one, as with sudo dnf install google-noto-sans-cjk-fonts, then"),
            ("zh-Hans", "Simplified Chinese", "ID=\"opensuse-tumbleweed\"\nID_LIKE=\"opensuse suse\"\n", "install one, as with sudo zypper install noto-sans-sc-fonts, then"),
            ("zh-Hans", "Simplified Chinese", null, "install one, such as your distribution's Noto Sans CJK, then"),
            ("hi", "Hindi", "NAME=\"Ubuntu\"\nID=ubuntu\nID_LIKE=debian\n", "install one, as with sudo apt install fonts-noto-core, then"),
            ("hi", "Hindi", "ID=arch\n", "install one, as with sudo pacman -S noto-fonts, then"),
            ("hi", "Hindi", "ID=\"opensuse-leap\"\nID_LIKE=\"suse opensuse\"\n", "install one, as with sudo zypper install noto-sans-devanagari-fonts, then"),
            ("pa", "Punjabi", "ID=fedora\n", "install one, as with sudo dnf install google-noto-sans-gurmukhi-fonts, then"),
            ("pa", "Punjabi", "ID=alpine\n", "install one, as with sudo apk add font-noto-gurmukhi, then"),
            ("pa", "Punjabi", "ID=nixos\n", "install one, such as your distribution's Noto Sans Gurmukhi, then"),
        ], A_language_no_font_draws_names_the_command_installing_one_on_the_distribution_os_release_names_or_else_the_font)));

    private void No_name_or_Inter_is_the_carried_Inter(string? name) =>
        Assert.Equal(new WindowFontChoice(WindowFontKind.Carried, WindowFontNames.Carried), WindowFontNames.Of(name, Installed, "Segoe UI"));

    private void System_ui_is_the_systems_own_family_whatever_it_is_here(string name) =>
        Assert.Equal(new WindowFontChoice(WindowFontKind.System, "Noto Sans"), WindowFontNames.Of(name, Installed, "Noto Sans"));

    private void An_installed_family_is_taken_by_any_letter_case_and_spelt_as_installed() =>
        Assert.Equal(new WindowFontChoice(WindowFontKind.Installed, "JetBrains Mono"), WindowFontNames.Of("jetbrains mono ", Installed, "Segoe UI"));

    private void The_system_font_is_San_Francisco_where_macOS_draws_it_and_the_platforms_default_elsewhere()
    {
        Assert.Equal(WindowFontNames.MacSystem, WindowFontNames.SystemFamily(macSystemDraws: true, "Helvetica"));
        Assert.Equal("Segoe UI", WindowFontNames.SystemFamily(macSystemDraws: false, "Segoe UI"));
    }

    private void The_system_choice_names_its_family_unless_the_system_hides_it()
    {
        Assert.Equal("System font (Segoe UI)", WindowFontNames.SystemShown("Segoe UI").English);
        Assert.Equal("System font", WindowFontNames.SystemShown(WindowFontNames.MacSystem).English);
    }

    private void A_language_no_font_draws_names_the_command_installing_one_on_the_distribution_os_release_names_or_else_the_font(
        (string Tag, string Name, string? OsRelease, string Install) row)
    {
        LinuxFonts.Lack lack = LinuxFonts.For(row.Tag, row.Name, row.OsRelease);
        Assert.Equal($"No installed font draws {row.Name}, so its words show as boxes: {row.Install} start Passenger again.", lack.Said);
        Assert.Equal(row.Install.StartsWith("install one, as with ", StringComparison.Ordinal) ? row.Install["install one, as with ".Length..^", then".Length] : null, lack.Command);
    }
}
