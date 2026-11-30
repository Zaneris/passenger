using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>A document of a frame as the client may show it where its file is on no disk the client reads: its text by
/// <see cref="Reference"/> where the symbols carry it (<see cref="ManagedDebugger.DocumentText"/>), the address its Source
/// Link maps it to, and the hash of its text the symbols record.</summary>
public sealed record LibrarySource(int? Reference, string? SourceLink, (string Algorithm, string Hash)? Checksum);

/// <summary>Just My Code turned on or off as the program runs, and what a step or a stop into a library's code needs to
/// show it: its documents' text and Source Link, and the debugger's long work (a decompile) said while it lasts.</summary>
public partial class ManagedDebugger
{
    /// <summary>Each document given a reference, by its module and name, and the reference's place among them, from 1.</summary>
    private readonly Dictionary<(ModuleInfo Module, string Document), LibrarySource?> _librarySources = [];
    private readonly List<(ModuleInfo Module, string Document)> _sourceReferences = [];

    private int _progressCount;

    /// <summary>The symbol servers the session allows a library's PDB to be fetched from, each a folder's address.</summary>
    private IReadOnlyList<Uri> _symbolServers = [];

    /// <summary>The symbol servers a library with no symbols of its own has its PDB fetched from in this session, in turn,
    /// before it is decompiled, given before the program starts: each by its address, one that is neither HTTPS nor http on
    /// this machine passed over, said in the log.</summary>
    public void AllowSymbolServers(IReadOnlyList<string> addresses)
    {
        List<Uri> allowed = [];
        foreach (string address in addresses)
        {
            if (WebAddress.Of(address) is { } server && WebAddress.Secure(server))
            {
                allowed.Add(WebAddress.Folder(server));
                continue;
            }
            _logger?.Invoke($"Symbol server {address} passed over: no HTTPS address, nor http on this machine");
        }
        _symbolServers = allowed;
    }

    /// <summary>Long work of the debugger's begins, by an id of its own and in words (an assembly decompiled for a stop's
    /// source); raised on any thread.</summary>
    public event Action<string, Words>? OnProgressStart;

    /// <summary>Long work of the debugger's ends, by the id it began with; raised on any thread.</summary>
    public event Action<string>? OnProgressEnd;

    /// <summary>Work said while it lasts, from its start to its end however it ends.</summary>
    private async Task<T> ProgressingAsync<T>(Words title, Func<Task<T>> work)
    {
        string id = $"progress{Interlocked.Increment(ref _progressCount)}";
        OnProgressStart?.Invoke(id, title);
        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            OnProgressEnd?.Invoke(id);
        }
    }

    /// <summary>What a frame's document offers a client that cannot read its file: null where the symbols carry neither its
    /// text nor a Source Link address. Under the engine's lock.</summary>
    private LibrarySource? LibrarySourceOf(ModuleInfo module, string document)
    {
        if (_librarySources.TryGetValue((module, document), out LibrarySource? known))
        {
            return known;
        }
        ModuleMetadataReader reader = module.MetadataReader;
        int? reference = null;
        if (reader.EmbedsSource(document))
        {
            _sourceReferences.Add((module, document));
            reference = _sourceReferences.Count;
        }
        string? link = reader.SourceLinkOf(document);
        LibrarySource? source = reference is null && link is null ? null : new LibrarySource(reference, link, reader.ChecksumOf(document));
        _librarySources[(module, document)] = source;
        return source;
    }

    /// <summary>What a breakpoint in a decompiled document needs: its assembly's version, where loaded, given symbols as a
    /// stop in it would be (those the cache has, else a symbol server's where allowed, else decompiled), and where those are
    /// others, its decompiled ones read beside them, from the cache or decompiled off the engine's lock; its breakpoints
    /// bound once each is had. Under the engine's lock.</summary>
    private void DecompiledFor(string assembly, Guid mvid, ModuleInfo? loaded)
    {
        IEnumerable<ModuleInfo> candidates = loaded is null ? _modules.Values : [loaded];
        foreach (ModuleInfo module in candidates
            .Where(m => m.MetadataReader.Mvid == mvid && string.Equals(Path.GetFileNameWithoutExtension(m.ModuleName), assembly, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            if (WantedFor(module) is { } wanted)
            {
                // What it is given decides whether its decompiled symbols are read beside, as this is asked again once it is.
                Core.UnawaitedWork.Observe(BindOnceMadeAsync(wanted, module));
            }
            else if (module.MetadataReader.HasSymbols && !module.SymbolsFromDecompiled && !ReadDecompiledBeside(module)
                && DecompileWantedFor(module) is { } decompile)
            {
                Core.UnawaitedWork.Observe(BindOnceDecompiledBesideAsync(decompile, module));
            }
        }
    }

    /// <summary>Whether a line breakpoint is set in a decompiled document of a module, which loaded without symbols is then
    /// given those the cache has, binding it at once, or has them made (<see cref="DecompiledFor"/>).</summary>
    private bool DecompiledBreakpointIn(ModuleInfo module)
    {
        string name = Path.GetFileNameWithoutExtension(module.ModuleName);
        return _breakpointManager.GetAllBreakpoints().Any(bp => !bp.IsFunctionBreakpoint && !bp.Refused && DecompiledDocuments.Of(bp.FilePath) is { } decompiled
            && decompiled.Mvid == module.MetadataReader.Mvid && string.Equals(decompiled.Assembly, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A module's line breakpoints bound once its symbols are made, as they would be had it loaded with them.</summary>
    private async Task BindOnceMadeAsync(SymbolsWanted wanted, ModuleInfo module)
    {
        if (!await MakeSymbolsAsync(wanted).ConfigureAwait(false))
        {
            return;
        }
        using (await DapRequestAndRuntimeEventLock.LockAsync().ConfigureAwait(false))
        {
            if (!_exited.IsSet && _modules.ContainsValue(module) && LoadKeptSymbols(module))
            {
                BindLineBreakpoints(module);
            }
        }
    }

    /// <summary>A module's line breakpoints in its decompiled documents bound once they are decompiled, read beside the
    /// symbols it has.</summary>
    private async Task BindOnceDecompiledBesideAsync(SymbolsWanted wanted, ModuleInfo module)
    {
        if (!await DecompileAsync(wanted).ConfigureAwait(false))
        {
            return;
        }
        using (await DapRequestAndRuntimeEventLock.LockAsync().ConfigureAwait(false))
        {
            if (!_exited.IsSet && _modules.ContainsValue(module) && ReadDecompiledBeside(module))
            {
                BindLineBreakpoints(module);
            }
        }
    }

    /// <summary>A module's decompiled symbols the cache has, read beside its own (<see cref="ModuleInfo.DecompiledBeside"/>),
    /// once; false where the cache has none, or one that does not load, which is deleted to be made again. Under the
    /// engine's lock.</summary>
    private bool ReadDecompiledBeside(ModuleInfo module)
    {
        if (module.DecompiledBeside is not null)
        {
            return true;
        }
        if (_symbols?.Find(Path.GetFileNameWithoutExtension(module.ModuleName), module.MetadataReader.Mvid) is not { } pdb
            || ModuleMetadataReader.TryLoad(module.ModulePath) is not { } beside)
        {
            return false;
        }
        if (beside.TryLoadSymbols(pdb))
        {
            module.DecompiledBeside = beside;
            return true;
        }
        beside.Dispose();
        _logger?.Invoke($"Decompiled symbols {pdb} did not load beside {module.ModuleName}'s own: deleted, to be made again");
        _symbols.Discard(pdb);
        return false;
    }

    /// <summary>The symbols a line breakpoint binds by in a module: one in a decompiled document by the module's decompiled
    /// symbols, read beside its own where those are others; any other by the module's own.</summary>
    private static ModuleMetadataReader SymbolsOf(BreakpointManager.BreakpointInfo bp, ModuleInfo module) =>
        module is { SymbolsFromDecompiled: false, DecompiledBeside: { } beside } && DecompiledDocuments.Of(bp.FilePath) is not null ? beside : module.MetadataReader;

    /// <summary>A document's text by the reference a frame's source gave. Under the engine's lock.</summary>
    public string DocumentText(int reference)
    {
        if (reference >= 1 && reference <= _sourceReferences.Count && _sourceReferences[reference - 1] is var (module, document)
            && _modules.ContainsValue(module) && module.MetadataReader.EmbeddedSource(document) is { } text)
        {
            return text;
        }
        throw new DebuggerException(DebuggerWords.NoSourceHeld);
    }

    /// <summary>Marks a module of the user's code for Just My Code's steppers: all of it but the methods its own code says
    /// are not the user's, which they pass over.</summary>
    private static void MarkUsersCode(ICorDebugModule module, ModuleMetadataReader reader)
    {
        module.SetJMCStatus(true, 0, []);
        foreach (int token in reader.NonUserCodeMethodTokens())
        {
            if (module.GetFunctionFromToken(token) is ICorDebugFunction2 function)
            {
                function.TrySetJMCStatus(false);
            }
        }
    }

    /// <summary>Just My Code on or off from now on, the program held while its modules are marked for it (each of the user's
    /// loaded with it off, which no stepper of its read) and the runtime told which exceptions to tell of; a breakpoint it
    /// passed over is bound once it is off. Before the program starts, its start takes it.</summary>
    public void SetJustMyCode(bool on)
    {
        if (_justMyCode == on)
        {
            return;
        }
        _justMyCode = on;
        _logger?.Invoke($"Just My Code turned {(on ? "on" : "off")}");
        if (_process is not { } process || _exited.IsSet)
        {
            return;
        }
        bool held = false;
        if (process.TryIsRunning(out bool running) == Cor.S_OK && running)
        {
            process.Stop(0);
            held = true;
        }
        try
        {
            if (on)
            {
                foreach (ModuleInfo module in _modules.Values.Where(m => m.IsUserCode && m.MetadataReader.HasSymbols))
                {
                    MarkUsersCode(module.Module, module.MetadataReader);
                }
            }
            ConfigureExceptionCallbacks();
            foreach (BreakpointManager.BreakpointInfo breakpoint in _breakpointManager.GetAllBreakpoints().Where(b => !b.IsFunctionBreakpoint && !b.Refused && !b.Verified))
            {
                (bool unbindable, Words? said) = (breakpoint.Unbindable, breakpoint.Message);
                if (TryBindBreakpoint(breakpoint) || breakpoint.Unbindable != unbindable || breakpoint.Message != said)
                {
                    OnBreakpointChanged?.Invoke(breakpoint);
                }
            }
        }
        finally
        {
            if (held)
            {
                process.Continue(false);
            }
        }
    }
}
