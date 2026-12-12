using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>
/// Tracks information about a loaded module including its symbol reader
/// </summary>
public class ModuleInfo : IDisposable
{
    /// <summary>
    /// The ICorDebugModule for this module
    /// </summary>
    public ICorDebugModule Module { get; }

    /// <summary>
    /// Full path to the module on disk (if available)
    /// </summary>
    public string ModulePath { get; }

    /// <summary>
    /// Module name (typically the filename without path)
    /// </summary>
    public string ModuleName { get; }

    /// <summary>
    /// Symbol reader for this module (null if no PDB available)
    /// </summary>
    public ModuleMetadataReader MetadataReader { get; private set; }
    public bool SymbolsFromDecompiled { get; set; }

    /// <summary>The module's decompiled symbols read beside its own, which are others (a symbol server's, its build's), for
    /// the breakpoints set in its decompiled documents: null until one is.</summary>
    internal ModuleMetadataReader? DecompiledBeside { get; set; }

    /// <summary>Base address of the module's image in memory, which another module of the same image shares (the assembly
    /// loaded into another load context); one emitted as the program runs has none, and a key of its own.</summary>
    public CORDB_ADDRESS BaseAddress { get; }

    /// <summary>Just My Code's verdict: the person's own code (<see cref="IsOwn"/>) whose code the runtime compiles
    /// unoptimized, so its steps stop there.</summary>
    public bool IsUserCode { get; }

    /// <summary>The person's own code, however the runtime compiles it: its symbols name a file of theirs, or it was built
    /// unoptimized where no host runs its own code so; never emitted or carried in.</summary>
    public bool IsOwn { get; init; }

    /// <summary>The user's code built optimized (a Release build), which the runtime compiles unoptimized for the debugger as
    /// it loads but never lets be edited.</summary>
    public bool BuiltOptimized { get; init; }

    /// <summary>Made as the program runs (System.Reflection.Emit): no file, no image, its metadata the runtime's own.</summary>
    public bool IsDynamic { get; }

    /// <summary>This load of it, in the order the debugger heard of them: another load of the same assembly (another load
    /// context) is another module with an id of its own.</summary>
    public int Id { get; }

    private static int lastId;

    /// <summary>Whether the runtime compiles its code optimized, as the module was set up for the debugger.</summary>
    public bool CompiledOptimized { get; set; }

    public ModuleInfo(ICorDebugModule module, string modulePath, ModuleMetadataReader metadataReader, bool isUserCode, CORDB_ADDRESS? emittedKey = null)
    {
        Id = Interlocked.Increment(ref lastId);
        Module = module;
        ModulePath = modulePath;
        IsUserCode = isUserCode;
        ModuleName = Path.GetFileName(modulePath);
        MetadataReader = metadataReader;
        IsDynamic = emittedKey is not null;
        BaseAddress = emittedKey ?? module.BaseAddress;
    }

    /// <summary>An emitted module the runtime has added to (a type emitted) since its metadata was read.</summary>
    internal bool Stale { get; set; }

    /// <summary>Whether the runtime has Edit and Continue on for the module, so Hot Reload can change its code; and why not
    /// when it has not.</summary>
    internal bool Editable { get; set; }

    internal Core.Words? WhyNotEditable { get; set; } = Dap.DebuggerWords.LoadedBeforeAsked;

    /// <summary>The module's metadata as Hot Reload's updates have made it, in memory that does not move; null before any.</summary>
    internal byte[]? CurrentMetadata { get; set; }

    /// <summary>Copies of an emitted module's metadata read before the current one, kept with the module, as a request may
    /// still be reading one.</summary>
    private readonly List<ModuleMetadataReader> _superseded = [];

    /// <summary>An emitted module's metadata read again, once the runtime has added to it.</summary>
    internal void Reload(ModuleMetadataReader metadataReader)
    {
        _superseded.Add(MetadataReader);
        MetadataReader = metadataReader;
        Stale = false;
    }

    public void Dispose()
    {
        MetadataReader.Dispose();
        DecompiledBeside?.Dispose();
        foreach (ModuleMetadataReader superseded in _superseded)
        {
            superseded.Dispose();
        }
    }
}
