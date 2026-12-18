using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A .NET program's own assembly is read from its command line one way, for the name Attach to Process shows and
/// for the container tools' look at whether it is a Release build: the dotnet host's, or Passenger's helper host's. How a
/// process started is read from the system's record of it, its arguments then its environment.</summary>
public sealed class DotnetProcessTests
{
    /// <summary>A program in front of a terminal's shell runs a shell on another machine by its name, whatever its folder,
    /// extension or letter case: ssh, mosh, telnet and wsl always, docker, podman, kubectl and oc only where they exec into a
    /// container; any other program, ssh's server among them, none (#3207).</summary>
    [Fact]
    public void A_program_runs_a_shell_on_another_machine_by_its_name_and_a_container_tools_exec() => Cases.Each<(string[] Arguments, bool Runs)>(
    [
        (["ssh", "far-server"], true),
        (["/usr/bin/ssh", "-p", "2222", "me@far-server"], true),
        ([@"C:\Windows\System32\OpenSSH\ssh.exe", "far-server"], true),
        (["mosh-client", "10.0.0.2", "60001"], true),
        (["telnet", "far-server"], true),
        (["WSL.EXE"], true),
        (["docker", "exec", "-it", "shop", "sh"], true),
        (["podman", "--log-level=error", "exec", "-it", "shop", "sh"], true),
        (["kubectl", "exec", "-it", "shop-0", "--", "sh"], true),
        (["docker", "build", "."], false),
        (["kubectl", "get", "pods"], false),
        (["sshd", "-D"], false),
        (["git", "push"], false),
        ([], false),
    ], row => Assert.True(RemoteShells.Runs(row.Arguments) == row.Runs,
        $"[{string.Join(' ', row.Arguments)}] was taken as {(row.Runs ? "no" : "a")} shell on another machine"));

    [Fact]
    public void A_dotnet_programs_assembly_name_and_build_are_read_from_its_command_line() => Cases.All(
        ("A processs arguments and environment are read from the systems record of its start", A_processs_arguments_and_environment_are_read_from_the_systems_record_of_its_start),
        ("A programs assembly and name come from its command line", A_programs_assembly_and_name_come_from_its_command_line),
        ("Processes are asked for their runtimes files only while new so a look costs as much among many as among few", Processes_are_asked_for_their_runtimes_files_only_while_new_so_a_look_costs_as_much_among_many_as_among_few),
        ("A wrapper that execs a lineages program is asked again as that program in the folder its own environment names", A_wrapper_that_execs_a_lineages_program_is_asked_again_as_that_program_in_the_folder_its_own_environment_names));

    /// <summary>Passenger looks each second for the .NET processes its lineage started apart: once every process is past its
    /// first few looks, a look asks none of them anything and makes nothing among 2,000 processes as among 10, where it
    /// asked each its start and made two paths to ask the disk of; a process come since, or making its files late in its
    /// first looks, is still found, and one gone forgotten. Each is asked once for a temporary folder of its own, where one
    /// keeping its files there alone is found (#2111).</summary>
    private void Processes_are_asked_for_their_runtimes_files_only_while_new_so_a_look_costs_as_much_among_many_as_among_few()
    {
        HashSet<int> holding = [7, 1007];
        int asked = 0;
        int folders = 0;
        RuntimeFileLooks looks = new(id => id * 10L, id => 1, (id, started, temporary, own) =>
        {
            asked++;
            return started == id * 10L && temporary == "/tmp/" && (holding.Contains(id) || own == "/own" && id == 9);
        }, id =>
        {
            folders++;
            return (1, id == 9 ? "/own" : null);
        });
        int[] few = [.. Enumerable.Range(1, 10)];
        int[] many = [.. Enumerable.Range(1, 2_000)];
        List<(int Id, long Started)> found = new(16);
        for (int i = 0; i < RuntimeFileLooks.Asked; i++)
        {
            found.Clear();
            looks.Look(many, "/tmp/", found);
        }
        Assert.Equal([(7, 70L), (9, 90L), (1007, 10_070L)], found);
        Assert.True(folders == 2_000, $"The 2,000 processes were asked {folders} times for a temporary folder of their own, not once each at their first look");
        asked = 0;
        folders = 0;
        found.Clear();
        long before = GC.GetAllocatedBytesForCurrentThread();
        looks.Look(many, "/tmp/", found);
        long all = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(asked == 0 && folders == 0 && all == 0,
            $"A look among 2,000 processes past their first looks asked {asked} of them for their files, {folders} for their folders, and allocated {all:N0} bytes");

        // Those not listed are forgotten: listed again (a process new under its id), each is asked afresh.
        found.Clear();
        looks.Look(few, "/tmp/", found);
        Assert.Equal([(7, 70L), (9, 90L)], found);
        holding.Add(2_001);
        found.Clear();
        looks.Look([.. many, 2_001], "/tmp/", found);
        Assert.Contains((2_001, 20_010L), found);
        Assert.True(asked == 1_991, $"Listed again after a look that left them out, {asked} processes were asked for their files, not the 1,990 forgotten and the one new");
    }

    /// <summary>A process a lineage starts apart may run a wrapper that execs the .NET program with a TMPDIR of its own
    /// (#2815): a wrapper whose environment shows the lineage and another folder, as Linux gives perl's, or none, as macOS
    /// withholds a system program's, is asked again once it runs another image, past its first looks too, and found where the
    /// program's own environment names; one unread at its first look, partway through an exec, is read again at its next;
    /// one of no lineage is asked its image no more, a look among them making nothing.</summary>
    private void A_wrapper_that_execs_a_lineages_program_is_asked_again_as_that_program_in_the_folder_its_own_environment_names()
    {
        Dictionary<int, long> images = new() { [5] = 1, [6] = 1, [7] = 1 };
        HashSet<int> unread = [5, 7];
        int imagesAsked = 0;
        RuntimeFileLooks looks = new(id => id * 10L, id =>
        {
            imagesAsked++;
            return images.GetValueOrDefault(id, 1);
        }, (id, started, temporary, own) => own == $"/own{id}" && started == id * 10L, id =>
            unread.Contains(id) ? null
            : id is 5 or 6 or 7 ? (images[id], images[id] == 1 && id != 7 ? "/run" : $"/own{id}")
            : (1, null));
        int[] listed = [.. Enumerable.Range(1, 1_000)];
        List<(int Id, long Started)> found = new(4);
        for (int i = 0; i <= RuntimeFileLooks.Asked; i++)
        {
            found.Clear();
            looks.Look(listed, "/tmp/", found);
            // Read once its exec has ended, at its second look.
            unread.Remove(7);
        }
        Assert.True(found.SequenceEqual([(7, 70L)]), $"Past their first looks, as wrappers, [{string.Join(", ", found)}] were found, not the program read again once its exec ended");

        images[5] = images[6] = 2;
        unread.Remove(5);
        found.Clear();
        looks.Look(listed, "/tmp/", found);
        Assert.True(found.SequenceEqual([(5, 50L), (6, 60L), (7, 70L)]),
            $"Once the wrappers exec'd the programs, [{string.Join(", ", found)}] were found, not each in the folder its own environment names");

        imagesAsked = 0;
        found.Clear();
        long before = GC.GetAllocatedBytesForCurrentThread();
        looks.Look(listed, "/tmp/", found);
        long all = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(imagesAsked == 0 && all == 0, $"A look once every program was found asked {imagesAsked} images and allocated {all:N0} bytes");
    }

    private void A_processs_arguments_and_environment_are_read_from_the_systems_record_of_its_start()
    {
        byte[] record = [.. BitConverter.GetBytes(2), .. Text("/Apps/Shop.app/Contents/MacOS/Shop"), 0, 0, 0, .. Text("Shop"), .. Text("-v"),
            .. Text("HOME=/Users/a"), .. Text("PASSENGER_APP_START=A1B2"), 0, .. Text("executable_path=/Apps/Shop.app/Contents/MacOS/Shop")];

        (IReadOnlyList<string> arguments, IReadOnlyList<string> environment) = DotnetProcesses.Started(record);

        Assert.Equal(["Shop", "-v"], arguments);
        Assert.Equal(["HOME=/Users/a", "PASSENGER_APP_START=A1B2"], environment);
        (IReadOnlyList<string> cut, IReadOnlyList<string> none) = DotnetProcesses.Started([.. BitConverter.GetBytes(3), .. Text("/bin/x"), .. Text("Shop")]);
        Assert.Equal(["Shop"], cut);
        Assert.Empty(none);
        Assert.Empty(DotnetProcesses.Started([1, 0]).Arguments);
        Assert.Equal("/Users/a", DotnetProcesses.ValueIn(DotnetProcesses.EnvironmentIn(record), "HOME"));
        Assert.Null(DotnetProcesses.ValueIn(DotnetProcesses.EnvironmentIn(record), "HOM"));
        Assert.Null(DotnetProcesses.ValueIn(DotnetProcesses.EnvironmentIn(record), "executable_path"));
        Assert.Null(DotnetProcesses.LineageFolderIn(DotnetProcesses.EnvironmentIn(record)));
        byte[] apart = [.. BitConverter.GetBytes(1), .. Text("/bin/dash"), .. Text("dash"), .. Text("TMPDIR=/tmp/own"), .. Text($"{Lifeline.LineageVariable}=7-70"), 0, .. Text("TMPDIR=/after")];
        Assert.Equal("/tmp/own", DotnetProcesses.LineageFolderIn(DotnetProcesses.EnvironmentIn(apart)));
        Assert.Equal(DotnetProcesses.RuntimeTemporary, DotnetProcesses.LineageFolderIn(DotnetProcesses.EnvironmentIn([.. BitConverter.GetBytes(0), .. Text("/bin/dash"), .. Text($"{Lifeline.LineageVariable}=7-70")])));

        static byte[] Text(string text) => [.. System.Text.Encoding.UTF8.GetBytes(text), 0];
    }

    private void A_programs_assembly_and_name_come_from_its_command_line() => Cases.Each<(string name, string commandLine, string? assembly, string program)>(
    [
        ("dotnet", "/usr/share/dotnet/dotnet /app/Shop.Api.dll --urls http://+:80", "/app/Shop.Api.dll", "Shop.Api"),
        ("dotnet.exe", "\"C:\\Program Files\\dotnet\\dotnet.exe\" \"C:\\My App\\Shop.Api.dll\"", "C:\\My App\\Shop.Api.dll", "Shop.Api"),
        ("dotnet", "/usr/share/dotnet/dotnet run --no-build -e DOTNET_WATCH=1 -e DOTNET_STARTUP_HOOKS=/usr/share/dotnet/sdk/10.0.404/DotnetTools/dotnet-watch/10.0.404/tools/net10.0/any/hotreload/net10.0/Microsoft.Extensions.DotNetDeltaApplier.dll", null, "dotnet"),
        ("dotnet", "/usr/share/dotnet/dotnet exec --fx-version 10.0.15 /opt/passenger/passenger-helper.dll /opt/passenger/debugger/Passenger.DebugAdapter.dll", "/opt/passenger/debugger/Passenger.DebugAdapter.dll", "Passenger.DebugAdapter"),
        ("Passenger.Tests.exe", "C:\\work\\Passenger.Tests.exe", "C:\\work\\Passenger.Tests.dll", "Passenger.Tests"),
        ("passenger-helper", "/opt/passenger/passenger-helper /opt/passenger/host/Passenger.Host.dll --folder /src", "/opt/passenger/host/Passenger.Host.dll", "Passenger.Host"),
        ("passenger-helper.exe", "\"C:\\Passenger\\passenger-helper.exe\" C:\\Passenger\\debugger\\Passenger.DebugAdapter.dll", "C:\\Passenger\\debugger\\Passenger.DebugAdapter.dll", "Passenger.DebugAdapter"),
    ], row =>
    {
        (string name, string commandLine, string? assembly, string program) = row;
        DotnetProcess process = new(1, name, commandLine, "me", IsMine: true);
        Assert.Equal(assembly, process.Assembly);
        Assert.Equal(program, process.Program);
    });
}
