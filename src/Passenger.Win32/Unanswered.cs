using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>The functions Windows Forms calls that nobody answers yet, by what each is for (Unanswered.txt). One that is called says so
/// and fails as Windows' own does that can't do as asked, so the program goes on, or finds a failure it knows.</summary>
internal static unsafe class Unanswered
{
    private static readonly Dictionary<string, string> Purposes = Win32.Purposes.Read();

    private static delegate* unmanaged<int, byte*> named;

    /// <summary>Those told of, by their numbers: a call after the first, as in a loop, costs one look here.</summary>
    private static readonly bool[] Told = new bool[Purposes.Count];

    /// <summary>What every such function goes to, given what tells their names by their numbers.</summary>
    public static nint Start(nint names)
    {
        named = (delegate* unmanaged<int, byte*>)names;
        return (nint)(delegate* unmanaged<int, uint, nint>)&Called;
    }

    public static bool Holds(string name) => Purposes.ContainsKey(name);

    [UnmanagedCallersOnly]
    private static nint Called(int which, uint fails)
    {
        if (Told[which])
        {
            return (nint)fails;
        }
        Told[which] = true;
        string name = Marshal.PtrToStringUTF8((nint)named(which))!;
        try
        {
            Answers.Missing?.Invoke(name, Purposes[name]);
        }
        catch (Exception e)
        {
            Failures.Of(name, e);
        }
        return (nint)fails;
    }
}
