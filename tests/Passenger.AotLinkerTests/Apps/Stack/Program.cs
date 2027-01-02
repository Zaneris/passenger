using System.Runtime.InteropServices;

// Takes frames of native code larger than a page, on a thread with the room for them, and with "ends" on one without.
internal static class Program
{
    private const int Roomy = 16 * 1024 * 1024, Small = 1024 * 1024;

    [DllImport("stack")]
    private static extern double large(int a, long b, double c, float d, int e, double f);

    [DllImport("stack")]
    private static extern int sizes();

    private static int Main(string[] arguments)
    {
        bool ends = arguments is ["ends"];
        int right = 0;
        Thread[] threads = [.. Enumerable.Range(0, ends ? 1 : 8).Select(_ => new Thread(() =>
        {
            if (large(2, 30, 400.5, 5000.25f, 60000, 700000.125) == 765433.875 && sizes() == 0 && large(2, 30, 400.5, 5000.25f, 60000, 700000.125) == 765433.875)
            {
                Interlocked.Increment(ref right);
            }
        }, ends ? Small : Roomy))];
        Array.ForEach(threads, t => t.Start());
        Array.ForEach(threads, t => t.Join());
        Console.WriteLine($"{right} right");
        return right == threads.Length ? 0 : 1;
    }
}
