using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// A library any program can load, each of its functions called from threads that .NET didn't begin.
public static unsafe class Library
{
    [ThreadStatic]
    private static int mine;

    [UnmanagedCallersOnly(EntryPoint = "add", CallConvs = [typeof(CallConvCdecl)])]
    public static int Add(int a, int b) => a + b;

    [UnmanagedCallersOnly(EntryPoint = "each_thread", CallConvs = [typeof(CallConvCdecl)])]
    public static int EachThread()
    {
        for (int i = 0; i < 1000; i++)
        {
            _ = new string('x', i % 90);
        }
        return ++mine;
    }

    [UnmanagedCallersOnly(EntryPoint = "caught", CallConvs = [typeof(CallConvCdecl)])]
    public static int Caught()
    {
        try
        {
            object? nothing = null;
            return nothing!.GetHashCode();
        }
        catch (NullReferenceException)
        {
            GC.Collect();
            return 7;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "text", CallConvs = [typeof(CallConvCdecl)])]
    public static byte* Text(int n) => (byte*)Marshal.StringToCoTaskMemUTF8($"{n}: zwei ü");
}
