using System.Diagnostics;
using System.Reflection;

namespace Passenger.WindowsForms;

/// <summary>Runs an app's Main where its windows can be shown beside it.</summary>
public static class App
{
    /// <summary>AppContext's name for what serves the windows on the thread that calls it: it starts the thread it is given, the app's
    /// Main, once they can be shown, and comes back when that and every other with windows has ended. Set by what shows them, where
    /// the system wants that to be the main thread.</summary>
    public const string ServesData = "Passenger.Forms.Serves";

    /// <summary>The main thread's room for its calls, which the thread the app's Main runs on in its place has too.</summary>
    private const int MainStack = 8 * 1024 * 1024;

    /// <summary>Runs an app's own Main, which its build has handed here; what it returns. An app that is only started here runs it as it is;
    /// where the main thread is the windows', Main has a thread of its own and the main one serves them until Main and every
    /// thread with windows has ended. .NET then waits for the threads that are left, as after any Main.</summary>
    [DebuggerNonUserCode]
    public static int Run(RuntimeMethodHandle main, string[] arguments)
    {
        MethodInfo entry = (MethodInfo)MethodBase.GetMethodFromHandle(main)!;
        return Run(() => Invoke(entry, arguments));
    }

    [DebuggerNonUserCode]
    internal static int Run(Func<int> program)
    {
        if (AppContext.GetData(ServesData) is not Action<Thread> serves)
        {
            Threads.Main = Thread.CurrentThread;
            return program();
        }
        // Said once: an app whose build has it start here too is already on its own thread by then.
        AppContext.SetData(ServesData, null);
        int code = 0;
        Thread runs = new(() => code = program(), MainStack) { Name = "Main" };
        Threads.Main = runs;
        serves(runs);
        return code;
    }

    [DebuggerNonUserCode]
    private static int Invoke(MethodInfo entry, string[] arguments)
    {
        object?[]? given = entry.GetParameters().Length == 0 ? null : [arguments];
        return entry.Invoke(null, BindingFlags.DoNotWrapExceptions, null, given, null) is int code ? code : Environment.ExitCode;
    }
}
