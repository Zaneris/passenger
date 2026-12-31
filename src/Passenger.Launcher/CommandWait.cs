namespace Passenger.Launcher;

/// <summary>What passenger-ide on Windows waits for while Passenger reads its command line: the event its variable names,
/// which Passenger sets once it accepted the line and goes on without the terminal. A Passenger that ends before that has
/// answered or refused, and the command gives its words and its exit code. Linked into Passenger, which lets it go.</summary>
[IdentifierHome]
internal static class CommandWait
{
    public const string Variable = "PASSENGER_COMMAND_WAIT";

    /// <summary>Lets the command that started this process end, where one waits: whether one did. Nothing started from here
    /// on hears of it.</summary>
    public static bool LetGo()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable(Variable) is not { Length: > 0 } name)
        {
            return false;
        }
        Environment.SetEnvironmentVariable(Variable, null);
        if (EventWaitHandle.TryOpenExisting(name, out EventWaitHandle? waits))
        {
            using (waits)
            {
                waits.Set();
            }
        }
        return true;
    }
}
