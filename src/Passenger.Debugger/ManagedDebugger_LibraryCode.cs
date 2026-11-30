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

    /// <summary>What a breakpoint in a decompiled document needs: its assembly's version, where loaded, takes the symbols the
    /// cache has of it, else has them decompiled off the engine's lock, its breakpoints bound once they are. Under the
    /// engine's lock.</summary>
    private void DecompiledFor(string assembly, Guid mvid, ModuleInfo? loaded)
    {
        IEnumerable<ModuleInfo> candidates = loaded is null ? _modules.Values : [loaded];
        foreach (ModuleInfo module in candidates
            .Where(m => m.MetadataReader.Mvid == mvid && string.Equals(Path.GetFileNameWithoutExtension(m.ModuleName), assembly, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            if (WantedFor(module) is { } wanted)
            {
                Core.UnawaitedWork.Observe(BindOnceDecompiledAsync(wanted, module));
            }
        }
    }

    /// <summary>A module's line breakpoints bound once its symbols are decompiled, as they would be had it loaded with them.</summary>
    private async Task BindOnceDecompiledAsync(SymbolsWanted wanted, ModuleInfo module)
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
