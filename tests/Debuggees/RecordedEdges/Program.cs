using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

// Recursions throwing to a catch, one deeper than the recorder follows a thread's calls; a ref to an int just past a
// buffer whose next page cannot be read, given to a method that never reads it; a struct given as an object; then two
// libraries, each loaded into a collectible load context unloaded before the next, so the system may map one where the
// other lay, each given its argument as an object (a long boxed); then an object of a type made in a collectible
// assembly, given to a method before the assembly unloads. Recorded, the program runs as it does alone.
Console.WriteLine($"after throws {Thrown(520)} {Thrown(3)}");
unsafe
{
    Console.WriteLine($"peeked {Peek(ref *PastEnd())}");
}
Console.WriteLine($"told {Told(new Spot { X = 3, Y = -4 })}");
List<nint> lay = [];
for (int round = 0; round < 4; round++)
{
    bool words = round % 2 == 0;
    nint at = Loaded(Path.Combine(AppContext.BaseDirectory, words ? "RecordedWords.dll" : "RecordedNumbers.dll"), words ? "text" : 123456789L, out WeakReference context);
    for (int i = 0; i < 20 && context.IsAlive; i++)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }
    Console.WriteLine(context.IsAlive ? "a library stayed loaded" : $"round {round} unloaded");
    if (lay.Count > 0 && lay[^1] == at)
    {
        Console.WriteLine("a library loaded where another lay");
    }
    lay.Add(at);
}
Console.WriteLine($"made {Made()}");
Console.WriteLine("done");

static int Peek(ref int at) => 1;

static string Told(object value) => value.ToString() ?? string.Empty;

// Catches what a recursion `depth` calls deep throws, then calls After.
static int Thrown(int depth)
{
    try
    {
        Down(depth);
    }
    catch (InvalidOperationException)
    {
    }
    return After(1) + After(2);
}

static int Down(int n) => n == 0 ? throw new InvalidOperationException("deep") : 1 + Down(n - 1);

static int After(int n) => n;

// Whether the collectible assembly a Shape was made in, one given to Took, unloaded.
[MethodImpl(MethodImplOptions.NoInlining)]
static bool Made()
{
    WeakReference made = Shaped();
    for (int i = 0; i < 20 && made.IsAlive; i++)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }
    return !made.IsAlive;
}

// A Shape of 4 sides, its type made in a collectible assembly, given to Took: the assembly, held by nothing after.
[MethodImpl(MethodImplOptions.NoInlining)]
static WeakReference Shaped()
{
    AssemblyBuilder built = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("RecordedShapes"), AssemblyBuilderAccess.RunAndCollect);
    TypeBuilder shape = built.DefineDynamicModule("RecordedShapes").DefineType("Shape", TypeAttributes.Public);
    shape.DefineField("Sides", typeof(int), FieldAttributes.Public);
    object made = Activator.CreateInstance(shape.CreateType())!;
    made.GetType().GetField("Sides")!.SetValue(made, 4);
    Took(made);
    return new WeakReference(built);
}

static int Took(object shape) => 1;

// Where a page that can be read ends, the page after it reserved and unreadable.
static unsafe int* PastEnd()
{
    nint page = Environment.SystemPageSize;
    byte* start;
    if (OperatingSystem.IsWindows())
    {
        start = (byte*)VirtualAlloc(0, 2 * page, 0x2000, 1);
        VirtualAlloc((nint)start, page, 0x1000, 4);
    }
    else
    {
        start = (byte*)Map(0, 2 * page, 3, OperatingSystem.IsMacOS() ? 0x1002 : 0x22, -1, 0);
        Protect((nint)(start + page), page, 0);
    }
    return (int*)(start + page);
}

// Calls a library's Go in a collectible load context, then unloads it: where its image lay.
[MethodImpl(MethodImplOptions.NoInlining)]
static nint Loaded(string path, object argument, out WeakReference context)
{
    AssemblyLoadContext loaded = new(Path.GetFileNameWithoutExtension(path), isCollectible: true);
    Assembly library = loaded.LoadFromAssemblyPath(path);
    object? went = library.GetTypes().Single(type => type.IsPublic).GetMethod("Go")!.Invoke(null, [argument]);
    Console.WriteLine($"{library.GetName().Name} went {went}");
    nint at = Marshal.GetHINSTANCE(library.ManifestModule);
    context = new WeakReference(loaded);
    loaded.Unload();
    return at;
}

[DllImport("libc", EntryPoint = "mmap")]
static extern nint Map(nint address, nint length, int protection, int flags, int descriptor, long offset);

[DllImport("libc", EntryPoint = "mprotect")]
static extern int Protect(nint address, nint length, int protection);

[DllImport("kernel32")]
static extern nint VirtualAlloc(nint address, nint length, int kind, int protection);

struct Spot
{
    public int X;
    public int Y;
}
