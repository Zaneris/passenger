using System.Diagnostics;
using System.Runtime.Versioning;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The Linux archive's install.sh run as a person runs it, for one person, over a home of the test's own and an
/// unpacked folder standing in for the archive's (tools/linux's own files, a script for the app): what it finds where it
/// installs is either Passenger's to replace or left as it was. Each run is a shell of its own over the test's folders, so
/// the class runs beside the window tests.</summary>
[Collection(Beside.Name)]
public sealed class LinuxInstallTests
{
    /// <summary>Why the tests skip on Windows.</summary>
    private const string NoShell = "install.sh is a POSIX shell script for Linux, which Windows has no shell to run";

    /// <summary>The name of the desktop entry and the files beside it.</summary>
    private const string App = "io.github.zaneris.passenger";

    private const UnixFileMode Runnable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead
        | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    /// <summary>The command's name on the PATH.</summary>
    private const string Command = "passenger-ide";

    /// <summary>install.sh installs a release and refreshes its menu entry, leaves another program's command of its
    /// name, takes over only a link to a passenger, keeps the release replaced among the updates and leaves the install
    /// as it was where its last move fails, as one flow, each step the check one test made in an instance of its
    /// own.</summary>
    [Fact]
    public async Task A_Linux_install_takes_only_what_is_Passengers_and_an_update_failing_leaves_it_as_it_was()
    {
        await Flow.StepApartAsync("an install leaves another programs command of its name and refuses naming it (\"program\")", () => new LinuxInstallTests(), t => t.An_install_leaves_another_programs_command_of_its_name_and_refuses_naming_it("program"));
        await Flow.StepApartAsync("an install leaves another programs command of its name and refuses naming it (\"folder\")", () => new LinuxInstallTests(), t => t.An_install_leaves_another_programs_command_of_its_name_and_refuses_naming_it("folder"));
        await Flow.StepApartAsync("an install moves its former passenger link to the new name and leaves phusions passenger as it was (\"ours\")", () => new LinuxInstallTests(), t => t.An_install_moves_its_former_passenger_link_to_the_new_name_and_leaves_phusions_passenger_as_it_was("ours"));
        await Flow.StepApartAsync("an install moves its former passenger link to the new name and leaves phusions passenger as it was (\"link\")", () => new LinuxInstallTests(), t => t.An_install_moves_its_former_passenger_link_to_the_new_name_and_leaves_phusions_passenger_as_it_was("link"));
        await Flow.StepApartAsync("an install takes over a link that leads to a passenger", () => new LinuxInstallTests(), t => t.An_install_takes_over_a_link_that_leads_to_a_passenger());
        await Flow.StepApartAsync("an update whose last move fails leaves the installed passenger as it was", () => new LinuxInstallTests(), t => t.An_update_whose_last_move_fails_leaves_the_installed_passenger_as_it_was());
        await Flow.StepApartAsync("an installed install sh installs the release from names and run again refreshes the menu entry", () => new LinuxInstallTests(), t => t.An_installed_install_sh_installs_the_release_from_names_and_run_again_refreshes_the_menu_entry());
        await Flow.StepApartAsync("an install keeping the release replaced leaves it in the updates folder and nothing beside the install", () => new LinuxInstallTests(), t => t.An_install_keeping_the_release_replaced_leaves_it_in_the_updates_folder_and_nothing_beside_the_install());
        await Flow.StepApartAsync("an uninstall takes what updates kept beside the install and nothing else there", () => new LinuxInstallTests(), t => t.An_uninstall_takes_what_updates_kept_beside_the_install_and_nothing_else_there());
        await Flow.StepApartAsync("a portable copys data stays through an update an uninstall and an install after it", () => new LinuxInstallTests(), t => t.A_portable_copys_data_stays_through_an_update_an_uninstall_and_an_install_after_it());
        await Flow.StepApartAsync("an install finding fonts fontconfig lists not refreshes its cache or says to (true)", () => new LinuxInstallTests(), t => t.An_install_finding_fonts_fontconfig_lists_not_refreshes_its_cache_or_says_to(true));
        await Flow.StepApartAsync("an install finding fonts fontconfig lists not refreshes its cache or says to (false)", () => new LinuxInstallTests(), t => t.An_install_finding_fonts_fontconfig_lists_not_refreshes_its_cache_or_says_to(false));
    }

    /// <summary>Another program of the command's name in the bin folder, a link to one, or a folder, is left as it was,
    /// and the install stops naming it before it has installed anything.</summary>
    private async Task An_install_leaves_another_programs_command_of_its_name_and_refuses_naming_it(string what)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(NoShell);
            return;
        }
        string root = PathNames.Canonical(TestFolders.Create("install-"));
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        string command = Path.Combine(Directory.CreateDirectory(Path.Combine(home, ".local", "bin")).FullName, Command);
        switch (what)
        {
            case "program":
                Program(command);
                break;
            case "link":
                File.CreateSymbolicLink(command, Program(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "gems", "bin")).FullName, Command)));
                break;
            default:
                File.WriteAllText(Path.Combine(Directory.CreateDirectory(command).FullName, "notes.txt"), "kept");
                break;
        }
        string before = Held(command);

        ChildResult install = await Install(Unpacked(Path.Combine(root, "download"), "1"), home);

        Assert.True(Held(command) == before,
            $"An install over {what} at ~/.local/bin/{Command} made it {Held(command)} where it was {before}: what the person had there is gone");
        Assert.False(install.Succeeded, $"An install over {what} at ~/.local/bin/{Command} went ahead without its command: {install.Output}");
        Assert.True(install.Error.Contains(command, StringComparison.Ordinal),
            $"An install refused over {what} at ~/.local/bin/{Command} did not say where: {install.Said}");
        Assert.False(Directory.Exists(Path.Combine(home, ".local", "opt", "passenger")),
            $"An install refused over {what} at ~/.local/bin/{Command} installed the app all the same, with no command to start it");
    }

    /// <summary>The command's former name, <c>passenger</c>: an earlier install's link of it, leading to the install, moves
    /// to <c>passenger-ide</c> as the install is updated, and an uninstall takes either away; Phusion Passenger's own
    /// <c>passenger</c>, a program or a link to one, is left as it was, the install going ahead beside it.</summary>
    private async Task An_install_moves_its_former_passenger_link_to_the_new_name_and_leaves_phusions_passenger_as_it_was(string what)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(NoShell);
            return;
        }
        string root = PathNames.Canonical(TestFolders.Create("install-"));
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        string bin = Directory.CreateDirectory(Path.Combine(home, ".local", "bin")).FullName;
        string former = Path.Combine(bin, "passenger");
        string command = Path.Combine(bin, Command);
        string installed = Path.Combine(home, ".local", "opt", "passenger");
        ChildResult install = await Install(Unpacked(Path.Combine(root, "first"), "1"), home);
        Assert.True(install.Succeeded, $"The first release's install failed: {install.Said}");
        switch (what)
        {
            case "ours":
                File.CreateSymbolicLink(former, Path.Combine(installed, "passenger"));
                break;
            case "program":
                Program(former);
                break;
            default:
                File.CreateSymbolicLink(former, Program(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "gems", "bin")).FullName, "passenger")));
                break;
        }
        string before = Held(former);

        install = await Install(Unpacked(Path.Combine(root, "second"), "2"), home);

        Assert.True(install.Succeeded, $"An update with {what} at ~/.local/bin/passenger refused: {install.Said}");
        Assert.True(new FileInfo(command).LinkTarget == Path.Combine(installed, "passenger"),
            $"An update with {what} at ~/.local/bin/passenger left ~/.local/bin/{Command} {Held(command)}, not leading to the install");
        if (what == "ours")
        {
            Assert.True(!File.Exists(former) && new FileInfo(former).LinkTarget is null,
                $"An update left the earlier install's ~/.local/bin/passenger {Held(former)} beside ~/.local/bin/{Command}");
            File.CreateSymbolicLink(former, Path.Combine(installed, "passenger"));
            install = await Install(Path.Combine(installed, "install.sh"), home, uninstall: true);
            Assert.True(install.Succeeded, $"The uninstall refused: {install.Said}");
            Assert.True(new FileInfo(former).LinkTarget is null && new FileInfo(command).LinkTarget is null,
                $"The uninstall left ~/.local/bin/passenger {Held(former)} and ~/.local/bin/{Command} {Held(command)}");
        }
        else
        {
            Assert.True(Held(former) == before,
                $"An update made Phusion Passenger's {what} at ~/.local/bin/passenger {Held(former)} where it was {before}: the person's program is gone");
        }
    }

    /// <summary>An update put in place as Passenger closed keeps the release it replaced beside the install until the next
    /// start, which never comes to a Passenger uninstalled: the uninstall removes it, and a release unpacked and not yet in
    /// place. A person's own folder there stays, and what a link of an update folder's name leads to.</summary>
    private async Task An_uninstall_takes_what_updates_kept_beside_the_install_and_nothing_else_there()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(NoShell);
            return;
        }
        string root = PathNames.Canonical(TestFolders.Create("install-"));
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        string installed = Path.Combine(home, ".local", "opt", "passenger");
        ChildResult install = await Install(Unpacked(Path.Combine(root, "download"), "1"), home);
        Assert.True(install.Succeeded, $"The install failed: {install.Said}");
        string replaced = UpdateFolders.Beside(installed, "1.0.0");
        string waiting = UpdateFolders.Beside(installed, "2.0.0");
        Unpacked(replaced, "0");
        Unpacked(waiting, "2");
        string own = Directory.CreateDirectory(Path.Combine(home, ".local", "opt", "tools")).FullName;
        string elsewhere = Directory.CreateDirectory(Path.Combine(root, "elsewhere")).FullName;
        File.WriteAllText(Path.Combine(elsewhere, "notes.txt"), "kept");
        Directory.CreateSymbolicLink(UpdateFolders.Beside(installed, "linked"), elsewhere);

        install = await Install(Path.Combine(installed, "install.sh"), home, uninstall: true);

        Assert.True(install.Succeeded, $"The uninstall refused: {install.Said}");
        string[] left = [.. new[] { installed, replaced, waiting }.Where(Directory.Exists)];
        Assert.True(left.Length == 0, $"The uninstall left {string.Join(", ", left)}, which nothing removes once Passenger is gone");
        Assert.True(Directory.Exists(own) && File.Exists(Path.Combine(elsewhere, "notes.txt")), $"The uninstall removed what is the person's: {own} or {elsewhere}");
    }

    /// <summary>The data folder that makes an installed copy portable holds its settings and history: an update carries it
    /// into the new release, never a data folder of the copy it comes from, and leaves it, saying where, if it can't be
    /// moved; an uninstall leaves it alone in the folder, where an install after it takes it up (#4095).</summary>
    private async Task A_portable_copys_data_stays_through_an_update_an_uninstall_and_an_install_after_it()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(NoShell);
            return;
        }
        string root = PathNames.Canonical(TestFolders.Create("install-"));
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        string opt = Path.Combine(home, ".local", "opt"), installed = Path.Combine(opt, "passenger"), data = Path.Combine(installed, ThisCopy.DataName);
        ChildResult install = await Install(Unpacked(Path.Combine(root, "first"), "1"), home);
        Assert.True(install.Succeeded, $"The first release's install failed: {install.Said}");
        TestFolders.Write(data, "settings.json", "mine");
        string second = Unpacked(Path.Combine(root, "second"), "2");
        string theirs = Path.Combine(Path.GetDirectoryName(second)!, ThisCopy.DataName);
        TestFolders.Write(theirs, "settings.json", "theirs");

        install = await Install(second, home);

        Assert.True(install.Succeeded, $"The update over a portable copy failed: {install.Said}");
        Assert.Equal(("2", "mine", "theirs"), (Release(), Settings(data), Settings(theirs)));
        Assert.Equal(["passenger"], Directory.EnumerateFileSystemEntries(opt).Select(Path.GetFileName));

        // A disk full as the release is copied in, before anything is moved; then as the data is, where a move has to copy.
        string before = Held(installed);
        string programs = Directory.CreateDirectory(Path.Combine(root, "programs")).FullName;
        Script(Path.Combine(programs, "cp"), "#!/bin/sh\nmkdir -p \"$3/app\"\necho \"cp: No space left on device\" >&2\nexit 1\n");
        string third = Unpacked(Path.Combine(root, "third"), "3");
        install = await Install(third, home, programs);
        Assert.False(install.Succeeded, $"An update the disk had no room for said it was installed: {install.Output}");
        Assert.Equal(before, Held(installed));
        Assert.Equal(["passenger"], Directory.EnumerateFileSystemEntries(opt).Select(Path.GetFileName));
        File.Delete(Path.Combine(programs, "cp"));
        Script(Path.Combine(programs, "mv"), "#!/bin/sh\ncase $1 in\n    *.old-*/data) mkdir \"$2\"; echo part > \"$2/settings.json\"; exit 1 ;;\nesac\nexec /bin/mv \"$@\"\n");
        install = await Install(third, home, programs);
        Assert.False(Directory.Exists(data), "What a disk with no room took of the data is used as if it were all of it");
        string aside = Assert.Single(Directory.EnumerateDirectories(opt), folder => folder != installed);
        Assert.Equal("mine", Settings(Path.Combine(aside, ThisCopy.DataName)));
        Assert.True(!install.Succeeded && install.Error.Contains(aside, StringComparison.Ordinal), $"Data that could not be moved was left behind unsaid: {install.Said}");
        Directory.Move(Path.Combine(aside, ThisCopy.DataName), data);
        Directory.Delete(aside, recursive: true);

        // Kept elsewhere and linked to, it stays there and the link leads to it still.
        string elsewhere = Path.Combine(root, "elsewhere");
        Directory.Move(data, elsewhere);
        Directory.CreateSymbolicLink(data, elsewhere);
        install = await Install(Unpacked(Path.Combine(root, "linked"), "3"), home);
        Assert.True(install.Succeeded, $"The update over a copy whose data is a link failed: {install.Said}");
        Assert.Equal((elsewhere, "mine"), (new DirectoryInfo(data).LinkTarget, Settings(elsewhere)));

        install = await Install(Path.Combine(installed, "install.sh"), home, uninstall: true);

        Assert.True(install.Succeeded && install.Output.Contains(data, StringComparison.Ordinal), $"The uninstall did not say where a portable copy's settings stay: {install.Said}");
        Assert.Equal([ThisCopy.DataName], Directory.EnumerateFileSystemEntries(installed).Select(Path.GetFileName));
        Assert.Equal("mine", Settings(data));

        install = await Install(Unpacked(Path.Combine(root, "fourth"), "4"), home);

        Assert.True(install.Succeeded, $"An install where an uninstall left a portable copy's settings refused: {install.Said}");
        Assert.Equal(("4", "mine"), (Release(), Settings(data)));

        string Release() => File.ReadAllText(Path.Combine(installed, "app", "release.txt"));
        static string Settings(string folder) => File.ReadAllText(Path.Combine(folder, "settings.json"));
    }

    [UnsupportedOSPlatform("windows")]
    private static string Program(string path)
    {
        File.WriteAllText(path, "#!/bin/sh\necho 'Phusion Passenger(R) 6.0.27'\n");
        File.SetUnixFileMode(path, Runnable);
        return path;
    }

    /// <summary>A link at the command's path leading to another Passenger (an unpacked folder linked by hand), or to this
    /// install's launcher whose folder was deleted, is Passenger's to replace: the install goes ahead and links its own.</summary>
    private async Task An_install_takes_over_a_link_that_leads_to_a_passenger()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(NoShell);
            return;
        }
        string root = PathNames.Canonical(TestFolders.Create("install-"));
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        string command = Path.Combine(Directory.CreateDirectory(Path.Combine(home, ".local", "bin")).FullName, Command);
        string installed = Path.Combine(home, ".local", "opt", "passenger");
        string earlier = Unpacked(Path.Combine(root, "earlier"), "1");
        File.CreateSymbolicLink(command, Path.Combine(Path.GetDirectoryName(earlier)!, "passenger"));

        ChildResult install = await Install(Unpacked(Path.Combine(root, "download"), "2"), home);

        Assert.True(install.Succeeded, $"An install over a link to another unpacked Passenger refused: {install.Said}");
        Assert.True(new FileInfo(command).LinkTarget == Path.Combine(installed, "passenger"),
            $"An install over a link to another unpacked Passenger left the command {Held(command)}, not leading to the install");

        Directory.Delete(installed, recursive: true);
        install = await Install(Path.Combine(root, "download", "passenger", "install.sh"), home);

        Assert.True(install.Succeeded, $"An install whose command's link leads to its own deleted folder refused: {install.Said}");
        Assert.True(File.Exists(Path.Combine(installed, "app", "Passenger")), "An install over a link to its own deleted folder did not put the app back");
    }

    /// <summary>An update whose move of the new release into place fails, once the installed one is set aside, leaves the
    /// installed release where it was, every file as it was and nothing beside it; the same update run again then lands.
    /// The failure is a <c>mv</c> on the PATH refusing the new folder: a parent made read-only would refuse the first move
    /// as well, before anything was set aside.</summary>
    private async Task An_update_whose_last_move_fails_leaves_the_installed_passenger_as_it_was()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(NoShell);
            return;
        }
        string root = PathNames.Canonical(TestFolders.Create("install-"));
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        string opt = Path.Combine(home, ".local", "opt");
        string installed = Path.Combine(opt, "passenger");
        ChildResult install = await Install(Unpacked(Path.Combine(root, "first"), "1"), home);
        Assert.True(install.Succeeded, $"The first release's install failed: {install.Said}");
        string before = Held(installed);
        string programs = Directory.CreateDirectory(Path.Combine(root, "programs")).FullName;
        File.WriteAllText(Path.Combine(programs, "mv"),
            "#!/bin/sh\ncase $1 in\n    *.new-*) echo \"mv: cannot move '$1' to '$2': Permission denied\" >&2; exit 1 ;;\nesac\nexec /bin/mv \"$@\"\n");
        File.SetUnixFileMode(Path.Combine(programs, "mv"), Runnable);
        string update = Unpacked(Path.Combine(root, "second"), "2");

        install = await Install(update, home, programs);

        Assert.True(Held(installed) == before,
            $"An update whose last move failed left ~/.local/opt/passenger {Held(installed)} where it was {before}: the person's Passenger is gone");
        Assert.False(install.Succeeded, $"An update whose last move failed said it was installed: {install.Output}");
        Assert.True(Directory.EnumerateFileSystemEntries(opt).Select(Path.GetFileName).SequenceEqual(["passenger"]),
            $"An update whose last move failed left {string.Join(", ", Directory.EnumerateFileSystemEntries(opt).Select(Path.GetFileName))} in ~/.local/opt");

        install = await Install(update, home);

        Assert.True(install.Succeeded, $"The update run again after its last move failed refused: {install.Said}");
        Assert.True(File.ReadAllText(Path.Combine(installed, "app", "release.txt")) == "2",
            $"The update run again after its last move failed left ~/.local/opt/passenger {Held(installed)}, not the second release");
        Assert.True(Directory.EnumerateFileSystemEntries(opt).Select(Path.GetFileName).SequenceEqual(["passenger"]),
            $"The update left {string.Join(", ", Directory.EnumerateFileSystemEntries(opt).Select(Path.GetFileName))} in ~/.local/opt");
    }

    /// <summary>The installed install.sh given another unpacked release with <c>--from</c> installs that one in its place,
    /// and run again with nothing given refreshes the menu entry where it is, describing Passenger in each language, leaving
    /// the install as it is.</summary>
    private async Task An_installed_install_sh_installs_the_release_from_names_and_run_again_refreshes_the_menu_entry()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(NoShell);
            return;
        }
        string root = PathNames.Canonical(TestFolders.Create("install-"));
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        string installed = Path.Combine(home, ".local", "opt", "passenger");
        string entry = Path.Combine(home, ".local", "share", "applications", App + ".desktop");
        ChildResult install = await Install(Unpacked(Path.Combine(root, "first"), "1"), home);
        Assert.True(install.Succeeded, $"The first release's install failed: {install.Said}");
        string second = Path.GetDirectoryName(Unpacked(Path.Combine(root, "second"), "2"))!;

        install = await Install(Path.Combine(installed, "install.sh"), home, from: second);

        Assert.True(install.Succeeded, $"The installed install.sh given --from {second} refused: {install.Said}");
        Assert.True(File.ReadAllText(Path.Combine(installed, "app", "release.txt")) == "2",
            $"The installed install.sh given --from the second release left ~/.local/opt/passenger {Held(installed)}");
        Assert.True(Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(installed)!).Select(Path.GetFileName).SequenceEqual(["passenger"]),
            $"The install --from left {string.Join(", ", Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(installed)!).Select(Path.GetFileName))} in ~/.local/opt");

        File.Delete(entry);
        string before = Held(installed);
        install = await Install(Path.Combine(installed, "install.sh"), home);

        Assert.True(install.Succeeded, $"The installed install.sh run again refused: {install.Said}");
        Assert.True(File.ReadAllText(entry).Contains($"Exec=\"{installed}/passenger\" %f", StringComparison.Ordinal),
            $"The installed install.sh run again did not make the menu entry naming the install's launcher: {Held(entry)}");
        string[] described = [.. File.ReadLines(entry).Where(l => l.StartsWith("GenericName[", StringComparison.Ordinal) || l.StartsWith("Comment[", StringComparison.Ordinal))];
        Assert.True(described.Contains("GenericName[de]=Integrierte Entwicklungsumgebung") && described.Contains("Comment[zh_CN]=适用于 C# 和 .NET 的 IDE"),
            $"The menu entry install.sh made describes Passenger in [{string.Join("; ", described)}], so a German or Chinese desktop describes it in English");
        Assert.True(Held(installed) == before, $"The installed install.sh run again changed the install, to {Held(installed)} from {before}");
    }

    /// <summary>The installed install.sh given an update's unpacked release with <c>--keep-replaced</c>, as Passenger's
    /// update of an install for everyone runs it, installs that release and keeps the one it replaced beside the release's
    /// folder, in the update's own folder, for the new one's start to remove: nothing is left beside the install.</summary>
    private async Task An_install_keeping_the_release_replaced_leaves_it_in_the_updates_folder_and_nothing_beside_the_install()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(NoShell);
            return;
        }
        string root = PathNames.Canonical(TestFolders.Create("install-"));
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        string installed = Path.Combine(home, ".local", "opt", "passenger");
        ChildResult install = await Install(Unpacked(Path.Combine(root, "first"), "1"), home);
        Assert.True(install.Succeeded, $"The first release's install failed: {install.Said}");
        string update = Path.Combine(root, "updates", "2");
        string second = Path.GetDirectoryName(Unpacked(update, "2"))!;

        install = await Install(Path.Combine(installed, "install.sh"), home, from: second, keepReplaced: true);

        Assert.True(install.Succeeded, $"The installed install.sh given --from {second} --keep-replaced refused: {install.Said}");
        Assert.True(File.ReadAllText(Path.Combine(installed, "app", "release.txt")) == "2",
            $"The install keeping the release replaced left ~/.local/opt/passenger {Held(installed)}, not the second release");
        string kept = Path.Combine(update, "replaced");
        Assert.True(File.Exists(Path.Combine(kept, "app", "release.txt")) && File.ReadAllText(Path.Combine(kept, "app", "release.txt")) == "1",
            $"The install keeping the release replaced left the update's folder {Held(update)}, without the first release");
        Assert.True(Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(installed)!).Select(Path.GetFileName).SequenceEqual(["passenger"]),
            $"The install keeping the release replaced left {string.Join(", ", Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(installed)!).Select(Path.GetFileName))} in ~/.local/opt");
    }

    /// <summary>A font installed that fontconfig lists not, its cache being out of date: the install refreshes the cache with
    /// <c>fc-cache -f</c> and says so, never that no font is installed; where fontconfig still lists none after it, the
    /// install says to run <c>fc-cache -f</c>. Stand-ins of fontconfig's tools list the font only once the cache is
    /// refreshed, or never.</summary>
    private async Task An_install_finding_fonts_fontconfig_lists_not_refreshes_its_cache_or_says_to(bool refreshes)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(NoShell);
            return;
        }
        string root = PathNames.Canonical(TestFolders.Create("install-"));
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(home, ".local", "share", "fonts")).FullName, "DejaVuSans.ttf"), "font");
        string programs = Directory.CreateDirectory(Path.Combine(root, "programs")).FullName;
        string cached = Path.Combine(root, "cached");
        string asked = Path.Combine(root, "fc-cache-asked");
        Script(Path.Combine(programs, "fc-list"), $"#!/bin/sh\n[ -f '{cached}' ] && echo 'DejaVu Sans'\nexit 0\n");
        Script(Path.Combine(programs, "fc-cache"), $"#!/bin/sh\necho \"$*\" >> '{asked}'\n{(refreshes ? $"touch '{cached}'\n" : string.Empty)}exit 0\n");

        ChildResult install = await Install(Unpacked(Path.Combine(root, "download"), "1"), home, programs);

        Assert.True(install.Succeeded, $"The install with fontconfig's cache out of date failed: {install.Said}");
        Assert.True(File.Exists(asked) && File.ReadAllText(asked) == "-f\n",
            $"The install with fonts fontconfig lists not ran fc-cache {(File.Exists(asked) ? $"as '{File.ReadAllText(asked).Trim()}'" : "not at all")}, not once as fc-cache -f");
        Assert.False(install.Error.Contains("No font is installed", StringComparison.Ordinal),
            $"The install said no font is installed where one is, fontconfig's cache being out of date: {install.Error}");
        if (refreshes)
        {
            Assert.True(install.Output.Contains("refreshed it with fc-cache -f", StringComparison.Ordinal),
                $"The install refreshed fontconfig's cache without saying so: {install.Output}");
            Assert.False(install.Error.Contains("fontconfig", StringComparison.Ordinal),
                $"The install whose fc-cache -f listed the fonts again still warned of them: {install.Error}");
        }
        else
        {
            Assert.True(install.Error.Contains("refresh it with fc-cache -f", StringComparison.Ordinal),
                $"The install whose fonts fontconfig still lists not after fc-cache -f did not say to run it: {install.Error}");
        }
    }

    [UnsupportedOSPlatform("windows")]
    private static void Script(string path, string text)
    {
        File.WriteAllText(path, text);
        File.SetUnixFileMode(path, Runnable);
    }

    /// <summary>Runs an unpacked folder's install.sh for one person, <paramref name="home"/> theirs, with a folder of
    /// programs before the PATH's own where one is given, installing another unpacked folder where one is (keeping the
    /// release it replaces where asked), or removing the install.</summary>
    private static async Task<ChildResult> Install(string script, string home, string? programs = null, string? from = null, bool uninstall = false,
        bool keepReplaced = false)
    {
        string[] arguments = uninstall ? [script, "--uninstall"] : from is null ? [script] : keepReplaced ? [script, "--from", from, "--keep-replaced"] : [script, "--from", from];
        ProcessStartInfo start = ChildProcesses.Command("/bin/sh", arguments, home);
        start.Environment["HOME"] = home;
        start.Environment["XDG_DATA_HOME"] = Path.Combine(home, ".local", "share");
        start.Environment.Remove("SUDO_USER");
        if (programs is not null)
        {
            start.Environment["PATH"] = programs + Path.PathSeparator + start.Environment["PATH"];
        }
        return await ChildProcesses.RunAsync(start, limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
    }

    /// <summary>A passenger/ folder in <paramref name="folder"/> as the archive unpacks, its app a script that names
    /// <paramref name="release"/>, as does app/release.txt beside it; its install.sh's path.</summary>
    [UnsupportedOSPlatform("windows")]
    private static string Unpacked(string folder, string release)
    {
        string linux = Path.Combine(XamlTests.Repository, "tools", "linux");
        string passenger = Directory.CreateDirectory(Path.Combine(folder, "passenger")).FullName;
        string app = Directory.CreateDirectory(Path.Combine(passenger, "app")).FullName;
        File.WriteAllText(Path.Combine(app, "Passenger"), $"#!/bin/sh\necho 'Passenger {release}'\n");
        File.SetUnixFileMode(Path.Combine(app, "Passenger"), Runnable);
        File.WriteAllText(Path.Combine(app, "release.txt"), release);
        foreach (string script in (string[])["install.sh", "passenger"])
        {
            File.Copy(Path.Combine(linux, script), Path.Combine(passenger, script));
            File.SetUnixFileMode(Path.Combine(passenger, script), Runnable);
        }
        File.Copy(Path.Combine(linux, "libraries"), Path.Combine(passenger, "libraries"));
        File.Copy(Path.Combine(linux, App + ".desktop"), Path.Combine(passenger, App + ".desktop"));
        File.Copy(Path.Combine(linux, App + ".xml"), Path.Combine(passenger, App + ".xml"));
        File.WriteAllText(Path.Combine(passenger, App + ".png"), "png");
        File.WriteAllText(Path.Combine(passenger, App + ".svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        return Path.Combine(passenger, "install.sh");
    }

    /// <summary>What a path holds, said whole: a link's target, a file's mode and bytes (a short one's text, a longer one's
    /// hash), a folder's entries each so.</summary>
    [UnsupportedOSPlatform("windows")]
    private static string Held(string path)
    {
        FileInfo file = new(path);
        if (file.LinkTarget is { } target)
        {
            return $"a link to {target}";
        }
        if (Directory.Exists(path))
        {
            return "a folder of " + string.Join(", ", Directory.EnumerateFileSystemEntries(path).Order(StringComparer.Ordinal)
                .Select(entry => $"{Path.GetFileName(entry)} ({Held(entry)})"));
        }
        if (!file.Exists)
        {
            return "nothing";
        }
        byte[] bytes = File.ReadAllBytes(path);
        return $"a file of mode {File.GetUnixFileMode(path)} " + (bytes.Length <= 100
            ? $"reading \"{System.Text.Encoding.UTF8.GetString(bytes)}\""
            : $"of {bytes.Length} bytes hashing to {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..16]}");
    }
}
