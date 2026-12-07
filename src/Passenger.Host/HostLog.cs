using System.Text;

namespace Passenger.Host;

/// <summary>The host's log: its standard error, which Passenger writes into its own log a line at a time. What the host
/// says of itself goes there whole; what anything else in the process writes to the console (an MSBuild task, a program
/// one starts) is heard there too (<see cref="Core.StandardOutput"/>), as the output of the design-time build whose task
/// was running in the host as it came.</summary>
internal static class HostLog
{
    private static readonly TextWriter Error = TextWriter.Synchronized(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true });

    /// <summary>The project whose design-time build runs a task in the host now, while a build session is open; it names
    /// no MSBuild type, so a line heard before the host has loaded MSBuild loads none.</summary>
    private static volatile Func<string?>? building;

    public static void Write(string line) => Error.WriteLine(line);

    /// <summary>A line written to the host's console, said as the output of the design-time build running a task in the
    /// host as it came, if one was.</summary>
    public static void Heard(string line) => Write(building?.Invoke() is { } project ? $"the design-time build of {project} wrote: {line}" : line);

    /// <summary>What says which project's design-time build runs a task in the host, while a build session is open.</summary>
    public static void Building(Func<string?>? running) => building = running;
}
