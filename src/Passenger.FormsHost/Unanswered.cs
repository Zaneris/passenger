using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Passenger.Win32;

namespace Passenger.FormsHost;

/// <summary>Says of each Windows function the program calls that nobody answers here, or whose answer breaks, once, what it is for and who called it: a person who
/// presses a button and sees nothing happen has to be able to find out why. Those Windows Forms calls fail as Windows' own would;
/// for any other .NET throws, which a program may take and go on.</summary>
internal static class Unanswered
{
    private static readonly ConcurrentDictionary<string, bool> Told = new(StringComparer.Ordinal);

    /// <summary>Whether the thread is in the midst of saying so: what is thrown meanwhile is not told of.</summary>
    [ThreadStatic]
    private static bool isTelling;

    /// <summary>Follows the program from now on; each line goes to what is given.</summary>
    public static void Follow(Action<string> tell)
    {
        Answers.Missing = (name, purpose) => Tell(name, $"{name}, which is Windows' for {purpose} and isn't answered here yet: it fails, and the program goes on");
        Answers.Broke = (name, thrown) => Tell($"{name} {thrown}", $"{name}, whose answer here breaks, and the program goes on without it: {Places(thrown)}");
        AppDomain.CurrentDomain.FirstChanceException += (_, thrown) =>
        {
            if (thrown.Exception is EntryPointNotFoundException or DllNotFoundException)
            {
                string what = thrown.Exception.Message.Split('\n')[0].Trim();
                Tell(what, $"for something of Windows' that isn't here, and .NET throws: {what}");
            }
        };

        void Tell(string once, string called)
        {
            if (isTelling)
            {
                return;
            }
            isTelling = true;
            try
            {
                if (Told.TryAdd(once, true))
                {
                    tell($"passenger-forms: {Caller()} calls {called}");
                }
            }
            finally
            {
                isTelling = false;
            }
        }
    }

    /// <summary>What was thrown and through which methods, innermost first; not its words, which may hold what a person gave the program.</summary>
    private static string Places(Exception thrown)
    {
        const int Most = 6;
        IEnumerable<string> places = new StackTrace(thrown).GetFrames().Select(frame => frame.GetMethod()).OfType<MethodBase>().Select(method => $"{method.DeclaringType?.FullName}.{method.Name}");
        return $"{thrown.GetType().Name} in {string.Join(", in ", places.Take(Most))}";
    }

    /// <summary>The program's own method that led to the call, as it is the one its author knows; Windows Forms where none did.</summary>
    private static string Caller()
    {
        MethodBase? own = new StackTrace().GetFrames().Select(frame => frame.GetMethod()).FirstOrDefault(IsOwn);
        return own is null ? "Windows Forms" : $"{own.DeclaringType?.FullName}.{own.Name}";
    }

    /// <summary>Whether it is code of the program's, and not only its word for the function called.</summary>
    private static bool IsOwn(MethodBase? method) =>
        method is not null && (method.Attributes & MethodAttributes.PinvokeImpl) == 0 && method.DeclaringType?.Assembly is { IsDynamic: false, Location: { Length: > 0 } from } && Path.GetDirectoryName(from) is { } folder && !Provided.Contains(folder);

    /// <summary>The folders of .NET itself, of Microsoft's Windows Forms and of this host.</summary>
    private static readonly HashSet<string> Provided = [Path.GetDirectoryName(typeof(object).Assembly.Location)!, Own, Path.Combine(Own, "winforms")];

    /// <summary>This host's folder; .NET's word for it is the program's once that runs.</summary>
    private static string Own => Path.GetDirectoryName(typeof(Unanswered).Assembly.Location)!;
}
