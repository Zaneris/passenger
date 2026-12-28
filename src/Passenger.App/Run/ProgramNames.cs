using System.Globalization;

namespace Passenger.App.Run;

/// <summary>What a program is called where another of its name may run beside it: by the run or the container it is in too.
/// A session, its Debug tab, the profiler and an agent all key by the name, so it is the same in every language.</summary>
[VerbatimWords("the name a program's session, tab and recording are found by, the same in every language")]
internal static class ProgramNames
{
    /// <summary>A service by the run it is of ("api of Shop").</summary>
    public static string Of(string service, string run) => $"{service} of {run}";

    /// <summary>A program by the container it runs in ("Shop.Api in shop-api-1").</summary>
    public static string In(string program, string container) => $"{program} in {container}";

    /// <summary>A program by its process where another of its name is debugged beside it ("Shop.Api (4321)").</summary>
    public static string WithId(string program, int process) => string.Create(CultureInfo.InvariantCulture, $"{program} ({process})");
}
