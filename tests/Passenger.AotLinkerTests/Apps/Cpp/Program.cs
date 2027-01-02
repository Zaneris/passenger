using System.Runtime.InteropServices;

internal static class Program
{
    [DllImport("native")]
    private static extern int caught(int n);

    private static int Main(string[] arguments) => caught(arguments.Length);
}
