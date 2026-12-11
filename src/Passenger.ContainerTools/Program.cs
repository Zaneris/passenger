using System.Globalization;
using System.Text;
using Passenger.ContainerTools;
using Passenger.Core;
using Passenger.Profiler;
using Words = Passenger.Profiler.ContainerToolsWords;

// Passenger's container tools, run by the IDE through docker exec. The first word is the mode; a mode or flag it does not
// know is fatal (exit code 2), so a typo never runs something other than what was asked. A mode's standard output is its
// answer's alone (StandardOutput.Take), what else writes there said in its log, its standard error, as do its own words.
const string Usage = $$"""
    passenger-tools MODE [FLAGS]
      {{Words.Dap}}        Passenger's debug adapter on standard input and output ({{Words.Dap}} --help lists its flags)
      {{Words.Processes}}  this container's .NET programs as a JSON array, those the debugger cannot attach to saying why
      {{Words.Trace}}      {{Words.Pid}} PID [{{Words.Resume}}] [{{Words.Requests}} | {{Words.Metrics}}]: the profiler's EventPipe session of a program, its
                 .nettrace on standard output until standard input ends; {{Words.Resume}} lets a program held at its start go once
                 recording; {{Words.Requests}} records a web app's requests and their database commands instead (the Requests window's),
                 {{Words.Metrics}} the meters .NET ships (the Stats tab's)
      {{Words.Heap}}       {{Words.Pid}} PID: a memory snapshot of a program for each line '{{InContainer.TakeSnapshot}}' on standard input, its heap graph on
                 standard output, until standard input ends
      {{Words.Sources}}    the source file and line of each method given a line (TOKEN, a tab, MODULE) from its module's PDB
      {{Words.Version}}    the tools' version, which is the IDE's that they came with
    """;

if (args is [] or ["--help" or "-h"])
{
    Console.WriteLine(Usage);
    return args.Length == 0 ? 2 : 0;
}

string[] rest = args[1..];
switch (args[0])
{
    case Words.Dap:
        return await Passenger.DebugAdapter.AdapterProgram.RunAsync(rest, $"passenger-tools {Words.Dap}");
    case Words.Processes:
        if (!NoFlags(Words.Processes, rest))
        {
            return 2;
        }
        using (TextWriter answer = Answer())
        {
            Processes.Write(answer);
        }
        return 0;
    case Words.Trace:
    {
        if (Target(Words.Trace, rest, [Words.Resume, Words.Requests, Words.Metrics, Words.Tasks]) is not (int process, IReadOnlySet<string> switches))
        {
            return 2;
        }
        await using Stream input = Console.OpenStandardInput();
        await using Stream output = StandardOutput.Take(StandardOutput.Unnamed);
        return await InContainer.TraceAsync(process, switches.Contains(Words.Resume), input, output, StandardOutput.Log, switches.Contains(Words.Requests),
            switches.Contains(Words.Metrics), switches.Contains(Words.Tasks));
    }
    case Words.Heap:
    {
        if (Target(Words.Heap, rest, []) is not (int process, _))
        {
            return 2;
        }
        await using Stream input = Console.OpenStandardInput();
        await using Stream output = StandardOutput.Take(StandardOutput.Unnamed);
        return await InContainer.HeapAsync(process, input, output, StandardOutput.Log);
    }
    case Words.Sources:
    {
        if (!NoFlags(Words.Sources, rest))
        {
            return 2;
        }
        using TextWriter answers = Answer();
        return InContainer.Sources(Console.In, answers, StandardOutput.Log);
    }
    case Words.Version:
        if (!NoFlags(Words.Version, rest))
        {
            return 2;
        }
        using (TextWriter answer = Answer())
        {
            // The informational version, less the commit after its '+'.
            answer.WriteLine((System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Processes).Assembly)
                ?.InformationalVersion ?? "0.0.0").Split('+')[0]);
        }
        return 0;
    default:
        StandardOutput.Log.WriteLine($"Unknown mode '{args[0]}'");
        StandardOutput.Log.WriteLine(Usage);
        return 2;
}

// A mode's answer in lines, each written as it comes, on its standard output taken.
static TextWriter Answer() => new StreamWriter(StandardOutput.Take(StandardOutput.Unnamed), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };

// Whether a mode that takes no flags was given none; said why when it was.
static bool NoFlags(string mode, string[] flags)
{
    if (flags.Length > 0)
    {
        StandardOutput.Log.WriteLine($"{mode} takes no flags, not '{string.Join(' ', flags)}'");
        return false;
    }
    return true;
}

// A profiling mode's flags: --pid with a process id of this container, once, and the switches it allows; null, said why,
// for anything else.
static (int Process, IReadOnlySet<string> Switches)? Target(string mode, string[] flags, string[] allowed)
{
    int? process = null;
    HashSet<string> switches = new(StringComparer.Ordinal);
    for (int i = 0; i < flags.Length; i++)
    {
        string flag = flags[i];
        if (flag == Words.Pid && process is null && i + 1 < flags.Length
            && int.TryParse(flags[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0)
        {
            process = id;
            i++;
        }
        else if (!allowed.Contains(flag) || !switches.Add(flag))
        {
            StandardOutput.Log.WriteLine(flag == Words.Pid
                ? $"{mode} takes {Words.Pid} once, with a process id of this container"
                : $"{mode} takes {Words.Pid} PID{string.Concat(allowed.Select(a => $" [{a}]"))}, not '{flag}'");
            return null;
        }
    }
    if (process is not int found)
    {
        StandardOutput.Log.WriteLine($"{mode} needs {Words.Pid} PID, the process id of the program in this container");
        return null;
    }
    return (found, switches);
}
