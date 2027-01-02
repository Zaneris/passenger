using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Passenger.Win32;

namespace Passenger.FormsLayer;

/// <summary>Says of each Windows function the program calls that nobody answers here, or whose answer breaks, once, what it is for and who called it: a person who
/// presses a button and sees nothing happen has to be able to find out why. Those Windows Forms calls fail as Windows' own would;
/// for any other .NET throws, which a program may take and go on.</summary>
internal static class Unanswered
{
    private static readonly ConcurrentDictionary<string, bool> Told = new(StringComparer.Ordinal);

    /// <summary>How many times each thing was asked for that is told only to who asks for it by hand.</summary>
    private static readonly ConcurrentDictionary<string, int> Asked = new(StringComparer.Ordinal);

    /// <summary>Whether the thread is in the midst of saying so: what is thrown meanwhile is not told of.</summary>
    [ThreadStatic]
    private static bool isTelling;

    /// <summary>Follows the program from now on; each line goes to what is given.</summary>
    public static void Follow(Action<string> tell)
    {
        Answers.Missing = (name, purpose) => Tell(name, $"{name}, which is Windows' for {purpose} and isn't answered here yet: it fails, and the program goes on");
        Answers.Broke = (name, thrown) => Tell($"{name} {thrown}", $"{name}, whose answer here breaks, and the program goes on without it: {Places(thrown)}");
        Answers.SaidToCaller = what =>
        {
            const int Enough = 50;
            // Windows Forms asks for some of it at every turn, and who asks is no cheap question.
            if (isTelling || Asked.AddOrUpdate(what, 1, (_, times) => times + 1) > Enough || !IsOwnCall() || Caller() is not { } own)
            {
                return false;
            }
            tell($"passenger-forms: {own} calls {what}");
            return true;
        };
        AppDomain.CurrentDomain.FirstChanceException += (_, thrown) =>
        {
            if (thrown.Exception is EntryPointNotFoundException or DllNotFoundException && !IsOurs())
            {
                string what = thrown.Exception.Message.Split('\n')[0].Trim();
                Tell(what, $"for something of Windows' that isn't here, and .NET throws: {what}");
            }
            else if (!isTelling && thrown.Exception is PlatformNotSupportedException && Refused() is { } refused)
            {
                Tell(refused, $"{refused}, which .NET refuses here: {thrown.Exception.Message.Split('\n')[0].Trim()}");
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
                    tell($"passenger-forms: {Caller() ?? "Windows Forms"} calls {called}");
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

    /// <summary>The program's own method that led to the call, as it is the one its author knows; null where Windows Forms asks for itself.</summary>
    private static string? Caller()
    {
        MethodBase? own = new StackTrace().GetFrames().Select(frame => frame.GetMethod()).FirstOrDefault(IsOwn);
        return own is null ? null : $"{own.DeclaringType?.FullName}.{own.Name}";
    }

    /// <summary>What of .NET's the program called that has just refused, by the name its author wrote: .NET's own words often name nothing. Null where the program
    /// throws by itself, or the runtime does for it.</summary>
    private static string? Refused()
    {
        MethodBase[] calls = [.. new StackTrace().GetFrames().Select(frame => frame.GetMethod()).OfType<MethodBase>()];
        MethodBase? called = calls.Take(Math.Max(Array.FindIndex(calls, IsOwn), 0)).LastOrDefault(method => method.DeclaringType?.Assembly is { } from && !Between.Contains(from.GetName().Name!));
        return called?.DeclaringType is { IsVisible: true } type ? $"{type.FullName}.{(called.IsConstructor ? type.Name : called.IsSpecialName ? called.Name[(called.Name.IndexOf('_', StringComparison.Ordinal) + 1)..] : called.Name)}" : null;
    }

    /// <summary>What a call goes through on its way here, which is not who made it: .NET's registry, and the helpers a program's build puts in the place of .NET's calls.</summary>
    private static readonly HashSet<string> Between = ["Microsoft.Win32.Registry", "Passenger.WindowsForms"];

    /// <summary>Whether the program's own code made the call under way, and not Windows Forms, which the program may well be calling itself, nor a package
    /// of Microsoft's beside it.</summary>
    private static bool IsOwnCall() => new StackTrace().GetFrames().Select(frame => frame.GetMethod()?.DeclaringType?.Assembly)
        .FirstOrDefault(each => each is { IsDynamic: false } && each != typeof(object).Assembly && each != typeof(Unanswered).Assembly && AssemblyLoadContext.GetLoadContext(each) is not AnswersContext && !Between.Contains(each.GetName().Name!)) is { Location: { Length: > 0 } from } asks
        && Path.GetDirectoryName(from) is { } folder && !Provided.Contains(folder) && asks.GetName().Name is { } name && !name.StartsWith("System.", StringComparison.Ordinal) && !name.StartsWith("Microsoft.", StringComparison.Ordinal);

    /// <summary>Whether what shows the windows looks for a library of its own, one of this system's that it can do without.</summary>
    private static bool IsOurs() => new StackTrace().GetFrames().Select(frame => frame.GetMethod()?.DeclaringType?.Assembly).FirstOrDefault(each => each is not null && each != typeof(object).Assembly && each != typeof(Unanswered).Assembly) is { } asks
        && AssemblyLoadContext.GetLoadContext(asks) is AnswersContext;

    /// <summary>Whether it is code of the program's, and not only its word for the function called.</summary>
    private static bool IsOwn(MethodBase? method) =>
        method is not null && (method.Attributes & MethodAttributes.PinvokeImpl) == 0 && method.DeclaringType?.Assembly is { IsDynamic: false, Location: { Length: > 0 } from } && Path.GetDirectoryName(from) is { } folder && !Provided.Contains(folder);

    /// <summary>The folders of .NET itself, of Microsoft's Windows Forms and of this host.</summary>
    private static readonly HashSet<string> Provided = [Path.GetDirectoryName(typeof(object).Assembly.Location)!, Own, Path.Combine(Own, "winforms")];

    /// <summary>This host's folder; .NET's word for it is the program's once that runs.</summary>
    private static string Own => Path.GetDirectoryName(typeof(Unanswered).Assembly.Location)!;
}
