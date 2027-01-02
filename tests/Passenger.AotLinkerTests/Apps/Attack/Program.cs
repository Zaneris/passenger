using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Does to itself what an attacker would, one way each time it is started (attack.c), and ends with a number of its own where nothing stops it.
internal static unsafe class Program
{
    [DllImport("attack")]
    private static extern int smash_return(int n);

    [DllImport("attack")]
    private static extern int smash_throw(int kind, int n);

    [DllImport("attack")]
    private static extern int call_pointer(int kind);

    [DllImport("attack")]
    private static extern void* evil_page();

    [DllImport("attack")]
    private static extern int return_changed();

    [DllImport("attack")]
    private static extern int jump(int n);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Smash(int n)
    {
        byte* held = stackalloc byte[32];
        for (int i = 0; i < n; i++)
        {
            held[i] = 0x41;
        }
        return held[n & 31] != 0 ? 70 : 71;
    }

    private static int Main(string[] arguments)
    {
        int n = arguments.Length > 1 ? int.Parse(arguments[1]) : 0;
        return arguments[0] switch
        {
            "return" => smash_return(n),
            "throw" => smash_throw(n, int.Parse(arguments[2])),
            "call" => call_pointer(n),
            "changed" => return_changed(),
            "jump" => jump(n),
            "managed-smash" => Smash(n),
            "managed-call" => ((delegate* unmanaged<int>)evil_page())(),
            _ => 99,
        };
    }
}
