using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Win32;
using Passenger.App;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>passenger-ide, Passenger's command in a terminal, made where each system makes it and run as a person runs it:
/// on macOS added and removed from the Tools menu over a home of the test's own and an app bundle standing in for the one
/// installed; on Windows put in an install's root and its folder on and off the user's Path as the installer's hooks do,
/// over an install and a registry key of the test's own, and run as a new process finds it. Each run hands a folder, a file
/// and a caret, named from the folder it was started in, to the Passenger running (the test's), whose window on the folder
/// takes them, and the command ends.</summary>
[AboutMacOS]
public sealed partial class PassengerCommandTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("command-"));

    /// <summary>The project the launches name, its name holding what a command line's shell or cmd.exe would read.</summary>
    private const string Project = "R&D 100%";

    private readonly string? shellHome = ShellPath.HomeStandIn;

    private string Home => Path.Combine(folder, "home");

    private string Link => Path.Combine(Home, ".local", "bin", PassengerCommand.Name);

    public PassengerCommandTests()
    {
        Directory.CreateDirectory(Home);
        ShellPath.HomeStandIn = Home;
    }

    public void Dispose()
    {
        ShellPath.HomeStandIn = shellHome;
        PassengerCommand.BundleStandIn = null;
        PassengerCommand.InstallStandIn = null;
        TestFolders.Delete(folder);
    }

    /// <summary>On macOS the Tools menu adds the passenger-ide command, which a terminal runs to open a file at a line,
    /// and removes it, leaving another program's command of that name, as one flow of macOS's steps, each in an
    /// instance of its own.</summary>
    [AvaloniaFact]
    public void On_macOS_the_passenger_ide_command_is_added_run_and_removed_leaving_another_programs()
    {
        Flow.StepApart<PassengerCommandTests>("on macOS another programs passenger ide stays and a link to another Passengers is replaced", t => t.On_macOS_another_programs_passenger_ide_stays_and_a_link_to_another_Passengers_is_replaced());
        Flow.StepApart<PassengerCommandTests>("on macOS the Tools menu adds the command a terminal runs it from a folder to open a file at a line and the menu removes it", t => t.On_macOS_the_Tools_menu_adds_the_command_a_terminal_runs_it_from_a_folder_to_open_a_file_at_a_line_and_the_menu_removes_it());
    }

    /// <summary>On Windows the installer's hooks put the command in the install's root and its folder on the person's Path
    /// once, an earlier version's moved over, and take them away, and a new process finds the command there after an install
    /// and after an update and it hands a folder, file and caret to the running Passenger, as one flow of Windows's steps,
    /// each in an instance of its own.</summary>
    [AvaloniaFact]
    public void On_Windows_the_passenger_ide_command_is_on_the_Path_and_hands_its_launch_to_the_running_Passenger()
    {
        Flow.StepApart<PassengerCommandTests>("on Windows the installers hooks put the command beside current and its folder on the users Path once moving an earlier versions over and take them away", t => t.On_Windows_the_installers_hooks_put_the_command_beside_current_and_its_folder_on_the_users_Path_once_moving_an_earlier_versions_over_and_take_them_away());
        Flow.StepApart<PassengerCommandTests>("on Windows a new process finds the command on its Path after an install and an update and it hands a relative folder file and caret to the running Passenger", t => t.On_Windows_a_new_process_finds_the_command_on_its_Path_after_an_install_and_an_update_and_it_hands_a_relative_folder_file_and_caret_to_the_running_Passenger());
        Flow.StepApart<PassengerCommandTests>("on Windows a shell waits for the command and gets Passengers words and exit code", t => t.On_Windows_a_shell_waits_for_the_command_and_gets_Passengers_words_and_exit_code());
    }

    /// <summary>Velopack's own Update.exe replaces an install's current\ while a program watching the Path's folders holds
    /// the folder the install's hook put on it (#2300), as the same watch on a folder inside current\ would refuse: an
    /// install of the test's own, applied a package of a version above it. Velopack's Update.exe is in the package cache
    /// once its vpk tool is restored (dotnet tool restore, as just package-win and CI's installer job run it).</summary>
    [Fact]
    public async Task On_Windows_Velopacks_Update_exe_replaces_current_while_a_program_watching_the_Paths_folders_holds_the_commands()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Velopack's install and its Update.exe are Windows'");
            return;
        }
        string version = AvaloniaApp.Metadata("VelopackVersion");
        string update = Path.Combine(AvaloniaApp.Metadata("NuGetPackageRoot"), "vpk", version, "vendor",
            RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "update_arm64.exe" : "update_x64.exe");
        Assert.SkipUnless(File.Exists(update), $"Velopack's Update.exe is in the package cache once its vpk tool {version} is restored there (dotnet tool restore): {update}");
        await UpdatedWhileWatchedAsync(update);
    }

    private void On_macOS_the_Tools_menu_adds_the_command_a_terminal_runs_it_from_a_folder_to_open_a_file_at_a_line_and_the_menu_removes_it()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Skip("On Windows the installer makes the command, and on Linux install.sh");
            return;
        }
        PassengerCommand.BundleStandIn = Bundle();
        string project = Directory.CreateDirectory(Path.Combine(folder, Project)).FullName;
        string script = TestFolders.Write(project, "Player.cs", "one\ntwo\nthree\nfour\n");
        MainWindow window = Ui.OpenFolder(project, languageServer: false);
        Ui.WaitFor(() => window.PassengerCommandRead is not null, "the window to read where the command stands");
        string startup = window.PassengerCommandRead!.OnPath?.File
            ?? throw new Xunit.Sdk.XunitException($"Passenger found {Path.GetDirectoryName(Link)} on the PATH of the test's own home, which nothing puts there");
        if (startup.EndsWith(".fish", StringComparison.Ordinal))
        {
            Assert.Skip("The login shell is fish, whose lines /bin/sh cannot read");
            return;
        }
        Assert.Equal(Refusals.CommandIsThePersons.Shown, window.Actions.WhyNot(AppActions.AddCommand, window.Actions.Context().ForAgent())?.Shown);
        Assert.Equal(Refusals.NoCommand(Link).Shown, window.Actions.WhyNot(AppActions.RemoveCommand, window.Actions.Context())?.Shown);

        Chosen(window, $"Add the {PassengerCommand.Name} Command…");
        ConfirmDialog adding = Asked(window);
        Assert.True(Said(adding).Contains($"to the end of {PathNames.Shown(startup, null)}", StringComparison.Ordinal),
            $"Add the command did not say it changes {startup} before it asked: {Said(adding)}");
        Ui.ClickButton(adding, "Add Command");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.AddCommand) is null, () => $"Add the command to end ({window.Status})");

        string launcher = Path.Combine(PassengerCommand.BundleStandIn, "Contents", "Resources", "bin", PassengerCommand.Name);
        Assert.True(new FileInfo(Link).LinkTarget is { } target && PathNames.Same(target, PathNames.Canonical(launcher)),
            $"~/.local/bin/{PassengerCommand.Name} was to lead to the app's launcher at {launcher}; it is {new FileInfo(Link).LinkTarget ?? "no link"} ({window.Status})");
        Assert.Contains("export PATH=\"$HOME/.local/bin:$PATH\"\n", File.ReadAllText(startup), StringComparison.Ordinal);
        Assert.True(window.Actions.WhyNot(AppActions.AddCommand, window.Actions.Context())?.Shown == Refusals.CommandThere(Link).Shown,
            $"With the command added Add the command was to say it is there; it says {window.Actions.WhyNot(AppActions.AddCommand, window.Actions.Context())?.Shown ?? "nothing"}, the window reading {window.PassengerCommandRead}");

        // As a shell started since runs it, after its startup file, in the folder above the project it names from there.
        Ended(Started("/bin/sh", ["-c", ". \"$1\" && exec passenger-ide \"$2\" --file Player.cs --caret 3:2", "sh", startup, Project], folder));
        Ui.WaitFor(() => Caret(window) == (PathNames.Canonical(script), new TextPosition(2, 1)),
            () => $"the command's file in the window on its folder at 3:2; it shows {window.EditorArea.Active?.Path ?? "nothing"} at {Caret(window).At}");

        Chosen(window, $"Remove the {PassengerCommand.Name} Command…");
        Ui.ClickButton(Asked(window), "Remove Command");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.RemoveCommand) is null, () => $"Remove the command to end ({window.Status})");
        Assert.True(!File.Exists(Link) && new FileInfo(Link).LinkTarget is null, $"Remove left ~/.local/bin/{PassengerCommand.Name} leading to {new FileInfo(Link).LinkTarget}");
        Assert.True(File.ReadAllText(startup).Contains("$HOME/.local/bin", StringComparison.Ordinal),
            $"Remove took ~/.local/bin off the PATH in {startup}, where other programs' commands may be");
        Assert.Equal(Refusals.NoCommand(Link).Shown, window.Actions.WhyNot(AppActions.RemoveCommand, window.Actions.Context())?.Shown);
    }

    /// <summary>Another program of the command's name, or a link to one, stays as it was and the command is not added; a link
    /// to another Passenger's launcher (an app moved since, or another copy) is Passenger's to replace.</summary>
    private void On_macOS_another_programs_passenger_ide_stays_and_a_link_to_another_Passengers_is_replaced()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Skip("On Windows the installer makes the command, and on Linux install.sh");
            return;
        }
        PassengerCommand.BundleStandIn = Bundle();
        Directory.CreateDirectory(Path.GetDirectoryName(Link)!);
        File.WriteAllText(Link, "#!/bin/sh\necho 'Phusion Passenger(R) 6.0.27'\n");
        MainWindow window = Ui.OpenFolder(Directory.CreateDirectory(Path.Combine(folder, "open")).FullName, languageServer: false);
        Ui.WaitFor(() => window.PassengerCommandRead is not null, "the window to read where the command stands");

        Assert.Equal(Refusals.CommandOthers(Link).Shown, window.Actions.WhyNot(AppActions.AddCommand, window.Actions.Context())?.Shown);
        Assert.Equal(Refusals.CommandOthers(Link).Shown, window.Actions.WhyNot(AppActions.RemoveCommand, window.Actions.Context())?.Shown);
        Assert.ThrowsAny<IOException>(() => PassengerCommand.Add());
        Assert.Equal("#!/bin/sh\necho 'Phusion Passenger(R) 6.0.27'\n", File.ReadAllText(Link));

        File.Delete(Link);
        File.CreateSymbolicLink(Link, Path.Combine(folder, "Moved", "Passenger.app", "Contents", "Resources", "bin", PassengerCommand.Name));
        MacCommand added = PassengerCommand.Add();
        Assert.True(added.Held == CommandHeld.This, $"A link to a Passenger moved away was left as {new FileInfo(Link).LinkTarget}, not replaced by this one's ({added.Held})");
    }

    /// <summary>The hooks over an install and a key of the test's own: the install's puts the command alone in bin\ in the
    /// install's root, as the install carries it, and that folder at the end of the Path once however often the hook runs
    /// (an install, then each update), every other entry kept as written and the value's kind kept; an update's moves an
    /// earlier version's folder inside current\ over in its place, and goes on past a command running from the folder; the
    /// uninstall's takes both off, leaving the value as it was, and the folder away. A Path made for it alone goes with it.</summary>
    private void On_Windows_the_installers_hooks_put_the_command_beside_current_and_its_folder_on_the_users_Path_once_moving_an_earlier_versions_over_and_take_them_away()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Only Windows' installer puts the command's folder on a user's Path");
            return;
        }
        Hooks();
    }

    [SupportedOSPlatform("windows")]
    private void Hooks()
    {
        string root = Installed(linked: false);
        string bin = Path.Combine(root, "bin");
        string command = Path.Combine(bin, PassengerCommand.Name + ".exe");
        string earlier = Path.Combine(root, "current", "bin");
        WithUserKey(key =>
        {
            const string Had = @"C:\Tools;;%USERPROFILE%\bin;";
            SetPath(key, Had, RegistryValueKind.String);
            Assert.True(PassengerCommand.PutOnPath(), "The install's hook did not put the command's folder on the Path");
            Assert.True(PathNames.Same(PassengerCommand.Carried, bin), $"The folder the Path takes is {PassengerCommand.Carried}, not bin in the install's root, {bin}");
            string[] put = [.. Directory.EnumerateFileSystemEntries(bin).Select(Path.GetFileName).OfType<string>()];
            Assert.True(put is [PassengerCommand.Name + ".exe"], $"The folder the Path names was to hold the command alone; it holds {string.Join(", ", put)}");
            Assert.True(File.ReadAllBytes(command).AsSpan().SequenceEqual(File.ReadAllBytes(Carried(root))), $"{command} is not the command the install carries");
            Assert.False(PassengerCommand.PutOnPath(), "An update's hook put the command's folder on the Path a second time");
            Assert.Equal(($"{Had}{bin};", RegistryValueKind.String), Registered(key));
            Assert.True(PassengerCommand.TakeOffPath(), "The uninstall's hook found no command's folder on the Path to take off");
            Assert.Equal((Had, RegistryValueKind.String), Registered(key));
            Assert.False(Directory.Exists(bin), $"The uninstall's hook left the command's folder, {bin}");

            // An earlier version's install, whose Path names the folder inside current\ where the person left it.
            SetPath(key, $@"C:\Tools;{earlier};%USERPROFILE%\bin", RegistryValueKind.ExpandString);
            Assert.True(PassengerCommand.PutOnPath(), "The update's hook left the Path naming the earlier version's folder");
            Assert.Equal(($@"C:\Tools;{bin};%USERPROFILE%\bin", RegistryValueKind.ExpandString), Registered(key));

            // A command running from the folder as the hook runs, which Windows keeps in place: the next hook replaces it.
            File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), command, overwrite: true);
            using (Process running = ChildProcesses.Start(ChildProcesses.Command(command, ["-n", "600", "127.0.0.1"])))
            {
                try
                {
                    PassengerCommand.PutOnPath();
                    Assert.True(File.Exists(command), $"The update's hook left no command in {bin} while one ran from it");
                }
                finally
                {
                    ChildProcesses.Kill(running);
                }
            }
            Ui.WaitFor(() => !PassengerCommand.PutOnPath() && File.ReadAllBytes(command).AsSpan().SequenceEqual(File.ReadAllBytes(Carried(root))),
                $"the next update's hook to put the command the install carries in {bin} once the one running there ended");
            Assert.True(PassengerCommand.TakeOffPath(), "The uninstall's hook found no command's folder on the Path to take off");
            Assert.Equal((@"C:\Tools;%USERPROFILE%\bin", RegistryValueKind.ExpandString), Registered(key));

            SetPath(key, null, RegistryValueKind.Unknown);
            PassengerCommand.PutOnPath();
            Assert.Equal((bin, RegistryValueKind.ExpandString), Registered(key));
            PassengerCommand.TakeOffPath();
            Assert.Equal((null, RegistryValueKind.Unknown), Registered(key));
        });
    }

    /// <summary>A new process finds the command on the Path the install's hook made, the install's current\ the test's own
    /// build, and the command, run from the folder above the project with the project's name holding a space, an ampersand
    /// and a percent sign as written, ends at once, and the running Passenger opens the file at the line; then again once an
    /// update's hook moved over an earlier version's folder inside current\, first on the Path.</summary>
    private void On_Windows_a_new_process_finds_the_command_on_its_Path_after_an_install_and_an_update_and_it_hands_a_relative_folder_file_and_caret_to_the_running_Passenger()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The command's program is Windows'; macOS and Linux run a script");
            return;
        }
        FoundAndRun();
    }

    [SupportedOSPlatform("windows")]
    private void FoundAndRun()
    {
        string root = Installed(linked: true);
        try
        {
            Run(root);
        }
        finally
        {
            // The link alone, never the build it leads to.
            Directory.Delete(Path.Combine(root, "current"));
        }
    }

    /// <summary>What Passenger answers and ends on, its version and then a flag it refuses, asked by PowerShell, which waits
    /// for no program of no console and has no exit code of one.</summary>
    private void On_Windows_a_shell_waits_for_the_command_and_gets_Passengers_words_and_exit_code()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("macOS's and Linux's command is a script Passenger takes the place of, its words and exit code its own");
            return;
        }
        const string Unknown = "--no-such-flag";
        string command = Path.Combine(AppContext.BaseDirectory, "bin", PassengerCommand.Name + ".exe");
        ProcessStartInfo shell = ChildProcesses.Command(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-Command", $"& '{command}' --version; & '{command}' {Unknown}; exit $LASTEXITCODE"]);
        TimeSpan limit = TimeSpan.FromMinutes(2);
        ChildResult ran = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(shell, limit: limit.Scaled())), "PowerShell to run the command twice", limit + TimeSpan.FromSeconds(30));
        Assert.True(ran.Output.Contains($"Passenger {Product.Named}", StringComparison.Ordinal), $"PowerShell got '{ran.Output}' of the command asked for the version: {ran.Error}");
        Assert.True(ran.ExitCode == 2 && ran.Error.Contains(Unknown, StringComparison.Ordinal),
            $"PowerShell has exit code {ran.ExitCode} and '{ran.Error}' of the command given a flag Passenger refuses");
    }

    [SupportedOSPlatform("windows")]
    private void Run(string root)
    {
        string project = Directory.CreateDirectory(Path.Combine(folder, Project)).FullName;
        string script = TestFolders.Write(project, "Player.cs", "one\ntwo\nthree\nfour\n");
        MainWindow window = Ui.OpenFolder(project, languageServer: false);
        Assert.Equal(Refusals.CommandMadeElsewhere?.Shown, window.Actions.WhyNot(AppActions.AddCommand, window.Actions.Context())?.Shown);
        WithUserKey(key =>
        {
            SetPath(key, @"C:\Tools", RegistryValueKind.String);
            PassengerCommand.PutOnPath();
            Ended(Started(Found(root), [Project, "--file", "Player.cs", "--caret", "3:2"], folder));
            Ui.WaitFor(() => Caret(window) == (PathNames.Canonical(script), new TextPosition(2, 1)),
                () => $"the command's file in the window on its folder at 3:2; it shows {window.EditorArea.Active?.Path ?? "nothing"} at {Caret(window).At}");

            // An update of an earlier version, whose install put its folder inside current\ first on the Path.
            SetPath(key, $@"{Path.Combine(root, "current", "bin")};C:\Tools", RegistryValueKind.ExpandString);
            Directory.Delete(Path.Combine(root, "bin"), recursive: true);
            PassengerCommand.PutOnPath();
            Ended(Started(Found(root), [Project, "--file", "Player.cs", "--caret", "4:1"], folder));
            Ui.WaitFor(() => Caret(window) == (PathNames.Canonical(script), new TextPosition(3, 0)),
                () => $"the command's file in the window on its folder at 4:1 after the update; it shows {window.EditorArea.Active?.Path ?? "nothing"} at {Caret(window).At}");
        });
    }

    /// <summary>An install of the test's own, as Velopack lays one out, standing in for Passenger's: in its current\ the
    /// command the build carries for the root, or, <paramref name="linked"/>, the test's build itself, linked, whose
    /// Passenger the command starts.</summary>
    private string Installed(bool linked)
    {
        string root = Directory.CreateDirectory(Path.Combine(folder, "PassengerIDE")).FullName;
        string current = Path.Combine(root, "current");
        if (linked)
        {
            TestFolders.LinkFolder(current, Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Carried(root))!);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "install", PassengerCommand.Name + ".exe"), Carried(root));
        }
        PassengerCommand.InstallStandIn = root;
        return root;
    }

    /// <summary>The command an install carries in its current\ for its root.</summary>
    private static string Carried(string root) => Path.Combine(root, "current", "install", PassengerCommand.Name + ".exe");

    /// <summary>The program a new process finds for the command, as cmd.exe finds one (where.exe), on the Path Windows gives
    /// it now: the system's folder, then the user's Path of the test's key, its names expanded. It is the install root's.</summary>
    [SupportedOSPlatform("windows")]
    private static string Found(string root)
    {
        string path = $"{Environment.SystemDirectory};{Environment.ExpandEnvironmentVariables(UserEnvironment.Get(UserEnvironment.PathVariable) ?? string.Empty)}";
        ProcessStartInfo where = ChildProcesses.Command(Path.Combine(Environment.SystemDirectory, "where.exe"), [PassengerCommand.Name]);
        where.Environment["PATH"] = path;
        TimeSpan limit = TimeSpan.FromMinutes(1);
        ChildResult found = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(where, limit: limit.Scaled())), "where.exe to find the command", limit + TimeSpan.FromSeconds(30));
        string first = found.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
            ?? throw new Xunit.Sdk.XunitException($"A new process found no {PassengerCommand.Name} on its Path, {path}: {found.Error}");
        string installed = Path.Combine(root, "bin", PassengerCommand.Name + ".exe");
        Assert.True(PathNames.Same(first, installed), $"A new process found {first} for {PassengerCommand.Name} on its Path, {path}, not the install root's {installed}");
        return first;
    }

    /// <summary>Update.exe applies a package of a version above an install's, with its own words as Passenger's hand-off
    /// gives them, while a change notification (as a program watching the Path's folders takes) holds each folder of the
    /// install the hook put on the Path, and leaves the command there; the same watch on the earlier version's folder,
    /// inside current\, refuses a rename of current\, as it refused Update.exe's. The install is portable to Velopack, which
    /// so writes no uninstall entry of the person's, nor shortcuts, and Update.exe logs where the test says.</summary>
    [SupportedOSPlatform("windows")]
    private async Task UpdatedWhileWatchedAsync(string update)
    {
        string root = Installed(linked: false);
        string current = Path.Combine(root, "current");
        string packages = Directory.CreateDirectory(Path.Combine(root, "packages")).FullName;
        File.Copy(update, Path.Combine(root, "Update.exe"));
        File.WriteAllText(Path.Combine(root, ".portable"), string.Empty);
        string channel = $"win-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";
        File.WriteAllText(Path.Combine(current, "sq.version"), VelopackPackages.Manifest("1.0.0", channel));
        string package = Path.Combine(packages, $"PassengerIDE-2.0.0-{channel}-full.nupkg");
        File.WriteAllBytes(package, VelopackPackages.Full("2.0.0", channel));
        string log = Path.Combine(folder, "velopack.log");
        string[] watched = [];
        WithUserKey(_ =>
        {
            PassengerCommand.PutOnPath();
            watched = [.. (UserEnvironment.Get(UserEnvironment.PathVariable) ?? string.Empty).Split(';').Where(entry => entry.Length > 0 && PathNames.IsUnder(entry, root))];
        });
        Assert.NotEmpty(watched);

        string inside = Directory.CreateDirectory(Path.Combine(current, "bin")).FullName;
        using (ChangeWatch _ = new(inside))
        {
            Exception? refused = Record.Exception(() => Directory.Move(current, $"{current}.moved"));
            Assert.True(refused is IOException or UnauthorizedAccessException,
                $"current\\ was renamed while a watch held {inside}, so the watch holds no folder as a program watching the Path's does ({refused?.Message ?? "renamed"})");
        }
        Directory.Delete(inside);

        ChangeWatch[] watches = [.. watched.Select(each => new ChangeWatch(each))];
        ChildResult applied;
        try
        {
            applied = await ChildProcesses.RunAsync(ChildProcesses.Command(Path.Combine(root, "Update.exe"),
                ["--silent", "--log", log, "apply", "--norestart", "--package", package, "--rootDir", root, "--packageDir", packages]),
                limit: TimeSpan.FromMinutes(2).Scaled(), cancel: TestContext.Current.CancellationToken);
        }
        finally
        {
            foreach (ChangeWatch watch in watches)
            {
                watch.Dispose();
            }
        }
        string manifest = File.Exists(Path.Combine(current, "sq.version")) ? File.ReadAllText(Path.Combine(current, "sq.version")) : "none";
        Assert.True(applied.Succeeded && manifest.Contains("<version>2.0.0</version>", StringComparison.Ordinal),
            $"Update.exe did not replace current\\ while a watch held {string.Join(", ", watched)}: exit code {applied.ExitCode}, its manifest {manifest}\n"
            + (File.Exists(log) ? File.ReadAllText(log) : applied.Output + applied.Error));
        Assert.True(File.Exists(Path.Combine(PassengerCommand.Carried, PassengerCommand.Name + ".exe")),
            $"Update.exe's apply took the command from {PassengerCommand.Carried}, the folder the Path names, which no update is to touch");
    }

    /// <summary>A change notification on a folder, held open as a program watching it holds one, until disposed.</summary>
    [SupportedOSPlatform("windows")]
    private sealed partial class ChangeWatch : IDisposable
    {
        private readonly IntPtr handle;

        public ChangeWatch(string folder)
        {
            handle = FindFirstChangeNotification(folder, watchSubtree: false, FileNameChanges | FolderNameChanges | WriteChanges);
            Assert.True(handle != new IntPtr(-1), $"No change notification on {folder}: Windows error {Marshal.GetLastPInvokeError()}");
        }

        public void Dispose() => FindCloseChangeNotification(handle);

        /// <summary>FILE_NOTIFY_CHANGE_FILE_NAME, _DIR_NAME and _LAST_WRITE.</summary>
        private const uint FileNameChanges = 0x1;
        private const uint FolderNameChanges = 0x2;
        private const uint WriteChanges = 0x10;

        [LibraryImport("kernel32.dll", EntryPoint = "FindFirstChangeNotificationW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        private static partial IntPtr FindFirstChangeNotification(string folder, [MarshalAs(UnmanagedType.Bool)] bool watchSubtree, uint filter);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool FindCloseChangeNotification(IntPtr handle);
    }

    /// <summary>The user's variables under a key of the test's own, taken away after.</summary>
    [SupportedOSPlatform("windows")]
    private static void WithUserKey(Action<string> run)
    {
        string tests = $@"Software\Passenger-tests\{Guid.NewGuid():N}";
        string key = $@"{tests}\Environment";
        string standing = UserEnvironment.Key;
        UserEnvironment.Key = key;
        try
        {
            run(key);
        }
        finally
        {
            UserEnvironment.Key = standing;
            Registry.CurrentUser.DeleteSubKeyTree(tests, throwOnMissingSubKey: false);
        }
    }

    /// <summary>The user's Path under a key as a person or an earlier version left it, of its kind; none for null.</summary>
    [SupportedOSPlatform("windows")]
    private static void SetPath(string key, string? path, RegistryValueKind kind)
    {
        using RegistryKey made = Registry.CurrentUser.CreateSubKey(key);
        if (path is null)
        {
            made.DeleteValue(UserEnvironment.PathVariable, throwOnMissingValue: false);
        }
        else
        {
            made.SetValue(UserEnvironment.PathVariable, path, kind);
        }
    }

    [SupportedOSPlatform("windows")]
    private static (string? Value, RegistryValueKind Kind) Registered(string key)
    {
        using RegistryKey? environment = Registry.CurrentUser.OpenSubKey(key);
        return environment?.GetValue(UserEnvironment.PathVariable, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string value
            ? (value, environment.GetValueKind(UserEnvironment.PathVariable))
            : (null, RegistryValueKind.Unknown);
    }

    /// <summary>An app bundle standing in for the one installed: the launcher the build carries in its Resources/bin, and
    /// Passenger's program and assembly in its Contents/MacOS, links to the test's own.</summary>
    private string Bundle()
    {
        string bundle = Path.Combine(folder, "Passenger.app");
        string bin = Directory.CreateDirectory(Path.Combine(bundle, "Contents", "Resources", "bin")).FullName;
        File.Copy(Path.Combine(AppContext.BaseDirectory, "bin", PassengerCommand.Name), Path.Combine(bin, PassengerCommand.Name));
        string programs = Directory.CreateDirectory(Path.Combine(bundle, "Contents", "MacOS")).FullName;
        File.CreateSymbolicLink(Path.Combine(programs, "Passenger"), Product.Program);
        File.CreateSymbolicLink(Path.Combine(programs, "Passenger.dll"), Path.Combine(AppContext.BaseDirectory, "Passenger.dll"));
        return bundle;
    }

    /// <summary>A program started as a terminal starts one, in a folder, with the test's home and state, its input kept open
    /// so a launch no Passenger took would not end.</summary>
    private Process Started(string program, IReadOnlyList<string> arguments, string at)
    {
        ProcessStartInfo start = new(program) { WorkingDirectory = at, RedirectStandardInput = true, RedirectStandardError = true };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        start.Environment[StateStore.Variable] = StateStore.DefaultRoot;
        if (!OperatingSystem.IsWindows())
        {
            start.Environment["HOME"] = Home;
            start.Environment["PATH"] = "/usr/bin:/bin";
        }
        return Process.Start(start)!;
    }

    /// <summary>Waits for a launch to end with exit code 0, the window's loop run meanwhile.</summary>
    private static void Ended(Process launch)
    {
        using (launch)
        {
            Task<string> error = launch.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            try
            {
                bool ended = Ui.Pumped(() => !DotnetProcesses.Runs(launch), TimeSpan.FromSeconds(60));
                Assert.True(ended && launch.ExitCode == 0, ended ? $"The command ended with exit code {launch.ExitCode}: {Ui.AwaitPumped(error, "the command's errors")}"
                    : "The command was still running after 60 s: it started a Passenger of its own rather than handing the launch to the one running");
            }
            finally
            {
                if (DotnetProcesses.Runs(launch))
                {
                    OwnProcess.Of(launch).Kill();
                }
            }
        }
    }

    /// <summary>A menu bar item of Tools, chosen as the person chooses it.</summary>
    private static void Chosen(MainWindow window, string title)
    {
        NativeMenuItem item = Ui.Submenu(window.MenuBar, "Tools").Items.OfType<NativeMenuItem>().SingleOrDefault(i => i.Header == title)
            ?? throw new Xunit.Sdk.XunitException($"Tools has no {title}");
        Assert.True(item.IsEnabled, $"{title} is greyed: {window.Actions.WhyNot(title == $"Add the {PassengerCommand.Name} Command…" ? AppActions.AddCommand : AppActions.RemoveCommand, window.Actions.Context())?.Shown}");
        item.Command!.Execute(null);
        Ui.Settle();
    }

    private static ConfirmDialog Asked(MainWindow window)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the command's question");
        return DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().Single());
    }

    private static string Said(ConfirmDialog dialog) =>
        string.Join(" | ", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<TextBlock>().Select(t => t.Text));

    /// <summary>The caret's place in the window's file shown, and that file.</summary>
    private static (string? Path, TextPosition At) Caret(MainWindow window)
    {
        if (window.EditorArea.Active is not { } shown)
        {
            return (null, default);
        }
        int caret = window.EditorArea.CodeEditor.Selections.Primary.Caret;
        TextSnapshot text = shown.Text.Snapshot;
        int line = text.GetLineFromOffset(caret);
        return (shown.Path, new TextPosition(line, caret - text.GetLineStart(line)));
    }
}
