using System.Reflection;
using System.Runtime.Loader;

// Makes Thread.StartCallback's entry point, a fixup precode, the first in a fresh reservation of the runtime's precodes,
// right after another reservation whose last page is reserved but not committed, then starts a thread. Run alone it runs to
// its end; debugged on .NET 9 or 10, the debugger's trace of the new thread's first call reads the bytes just before that
// entry, where nothing is committed, and the program ends there, unless the entry was made before Main elsewhere. It finds
// its own way on each system: whatever the runtime makes meanwhile lands early in the reservation it fills to its last
// slot, so the entry, made next, is the next reservation's first.
const int StubPage = 16384;
RuntimeMethodHandle[] pads = [.. typeof(Pad).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name.StartsWith('M')).Select(m => m.MethodHandle)];
RuntimeMethodHandle startCallback = typeof(Thread).GetMethod("StartCallback", BindingFlags.NonPublic | BindingFlags.Instance)!.MethodHandle;
string path = typeof(Pad).Assembly.Location;
int next = 0;
nint Make() => pads[next++].GetFunctionPointer();
nint Page(nint address) => address & ~(nint)(StubPage - 1);
Make();
Make();
// The collectible context's path made first, so its last time below asks the shared heap for no new reservation.
for (int i = 0; i < 3; i++)
{
    AssemblyLoadContext warm = new("warm", isCollectible: true);
    warm.LoadFromAssemblyPath(path);
    GC.KeepAlive(warm);
}
nint size = 0;
nint last = Make();
nint reservation = 0;
// A fresh reservation: a new code page not two pages past the one before (code then data, code then data).
while (next < pads.Length)
{
    nint made = Make();
    if (Page(made) == Page(last))
    {
        size = made - last;
    }
    else if (Page(made) - Page(last) != 2 * StubPage)
    {
        reservation = Page(made);
        last = made;
        break;
    }
    last = made;
}
// Another heap reserves past it, at once: a collectible context's loader allocator takes a reservation of its own, mostly
// uncommitted; what the runtime makes of the shared heap's precodes as it does lands in the fresh reservation's first page.
AssemblyLoadContext other = new("other", isCollectible: true);
other.LoadFromAssemblyPath(path);
GC.KeepAlive(other);
// Fills its two code pages to their last precode, so the next is made in a reservation of its own.
while (next < pads.Length && !(Page(last) == reservation + 2 * StubPage && Page(last + 2 * size - 1) != Page(last)))
{
    last = Make();
}
nint entry = startCallback.GetFunctionPointer();
string where = Page(entry) < reservation ? "made before"
    : entry % StubPage == 0 && Page(entry) - Page(last) > 2 * StubPage ? "first in a fresh reservation"
    : "not first in a fresh reservation";
Console.WriteLine($"fresh reservation 0x{reservation:x}, precode size {size}, last precode 0x{last:x} after {next} pads");
Console.WriteLine($"Thread.StartCallback's entry 0x{entry:x}, {where}");
Thread thread = new(() => Console.WriteLine("the new thread ran"));
thread.Start();
thread.Join();
Console.WriteLine("done");
