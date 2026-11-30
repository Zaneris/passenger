using System.Diagnostics;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

public readonly record struct SourceInfo(string FilePath, int StartLine, int EndLine, int StartColumn, int EndColumn, DecompiledSourceInfo? DecompiledSourceInfo);
public class DecompiledSourceInfo
{
    public required string TypeFullName { get; init; }
    public required AssemblyPathAndMvid Assembly { get; init; }
    public required string CallingUserCodeAssemblyPath { get; init; }
}
public record struct AssemblyPathAndMvid(string AssemblyPath, Guid Mvid);

/// <summary>An assembly to make symbols for, its PDB asked of the symbol servers by its <see cref="Key"/> first where
/// there is one, else decompiled: read under the engine's lock, made off it.</summary>
public sealed record SymbolsWanted(string AssemblyPath, string Name, Guid Mvid, IReadOnlyList<string> References, Core.SymbolKey? Key);

public partial class ManagedDebugger
{
    /// <summary>A frame's source and place, as its PDB counts them, from 1. With <paramref name="decompiled"/>, a
    /// module with no symbols of its own takes the decompiled ones the cache has.</summary>
    private SourceInfo? GetSourceInfoAtFrame(ICorDebugFrame? frame, bool decompiled)
    {
        if (frame is not ICorDebugILFrame ilFrame)
        {
            throw new DebuggerException(DebuggerWords.FrameNotIl);
        }

        ICorDebugFunction function = ilFrame.Function;
        if (FindModule(function.Module) is not { } module)
        {
            return null;
        }
        if (decompiled)
        {
            LoadKeptSymbols(module);
        }

        if (module.MetadataReader.HasSymbols && StoppedShortAt(frame) is { } placed)
        {
            return new SourceInfo(placed.DocumentPath, placed.StartLine, placed.EndLine, placed.StartColumn, placed.EndColumn, null);
        }
        if (module.MetadataReader.HasSymbols)
        {
            int ilOffset = WrittenAt(frame) ?? ilFrame.IP.pnOffset;
            mdMethodDef methodToken = function.Token;
            int? version = module.MetadataReader.VersionOf(ilFrame);
            (string sourceFilePath, int startLine, int endLine, int startColumn, int endColumn)? sourceInfo = module.MetadataReader.GetSourceLocationForOffset(methodToken, ilOffset, version);
            // A frame still in a method's old code, at a statement Hot Reload moved: shown where the statement now is.
            if (sourceInfo is { } old && version is int at && _statementUpdates.TryGetValue((module.MetadataReader.Mvid, methodToken, at, ilOffset), out StatementUpdate? moved))
            {
                sourceInfo = (old.sourceFilePath, moved.StartLine + 1, moved.EndLine + 1, moved.StartColumn + 1, moved.EndColumn + 1);
            }
            if (sourceInfo is not null)
            {
                DecompiledSourceInfo? decompiledSourceInfo = null;
                if (module.SymbolsFromDecompiled)
                {
                    string? callingUserCodeAssemblyPath = FindCallingUserCodeAssemblyPath(frame.Caller);
                    decompiledSourceInfo = CreateDecompiledSourceInfo(module, methodToken, callingUserCodeAssemblyPath);
                }

                return new SourceInfo(sourceInfo.Value.sourceFilePath, sourceInfo.Value.startLine, sourceInfo.Value.endLine, sourceInfo.Value.startColumn, sourceInfo.Value.endColumn, decompiledSourceInfo);
            }
        }

        return null;
    }

    /// Walks the physical caller chain looking for the closest frame from a user code assembly
    private string? FindCallingUserCodeAssemblyPath(ICorDebugFrame? startFrame)
    {
        for (ICorDebugFrame? frame = startFrame; frame is not null; frame = frame.Caller)
        {
            if (frame is not ICorDebugILFrame ilFrame)
            {
                continue;
            }

            if (FindModule(ilFrame.Function.Module) is { IsUserCode: true } callerModule)
            {
                return callerModule.ModulePath;
            }
        }
        return null;
    }

    private static DecompiledSourceInfo? CreateDecompiledSourceInfo(ModuleInfo module, int methodToken, string? callingUserCodeAssemblyPath)
    {
        if (callingUserCodeAssemblyPath is null)
        {
            return null;
        }

        IMetaDataImport metadataImport = module.Module.GetMetaDataInterface<IMetaDataImport>();
        Guid mvid = metadataImport.ScopeProps.pmvid;
        mdTypeDef containingTypeDef = metadataImport.GetMethodProps(methodToken).pClass;
        return new DecompiledSourceInfo
        {
            TypeFullName = MetadataTypeNames.Of(metadataImport, containingTypeDef, '+'),
            Assembly = new AssemblyPathAndMvid(module.ModulePath, mvid),
            CallingUserCodeAssemblyPath = callingUserCodeAssemblyPath
        };
    }

    /// <summary>A module with no symbols of its own given those the cache has, read once: a symbol server's first, else its
    /// decompiled ones, but not while the servers are still to be asked for its own (<see cref="FetchFirst"/>); false while
    /// the cache has none, which only <see cref="MakeSymbolsAsync"/> makes, off the engine's lock. One that does not load is
    /// deleted, to be made again once.</summary>
    private bool LoadKeptSymbols(ModuleInfo module)
    {
        if (module.SymbolsFromDecompiled)
        {
            return true;
        }
        if (_symbols is null || module.IsDynamic || module.MetadataReader.HasSymbols)
        {
            return module.MetadataReader.HasSymbols;
        }
        string name = Path.GetFileNameWithoutExtension(module.ModuleName);
        if (LoadServedSymbols(module.MetadataReader, name))
        {
            OnModuleChanged?.Invoke(Described(module));
            return true;
        }
        if (FetchFirst(module) is not null || _symbols.Find(name, module.MetadataReader.Mvid) is not { } pdb)
        {
            return false;
        }
        if (module.MetadataReader.TryLoadSymbols(pdb))
        {
            module.SymbolsFromDecompiled = true;
            OnModuleChanged?.Invoke(Described(module));
            return true;
        }
        _logger?.Invoke($"Decompiled symbols {pdb} did not load: deleted, to be made again");
        _symbols.Discard(pdb);
        return false;
    }

    /// <summary>The PDB a symbol server gave of a module with no symbols of its own, where the cache has it, read into its
    /// reader; false where it has none, or one that does not load, which is deleted.</summary>
    private bool LoadServedSymbols(ModuleMetadataReader reader, string name)
    {
        if (_symbols?.FindServed(name, reader.Mvid) is not { } served)
        {
            return false;
        }
        if (reader.TryLoadSymbols(served))
        {
            return true;
        }
        _logger?.Invoke($"{served}, a symbol server's, did not load: deleted, to be fetched again");
        _symbols.Discard(served);
        return false;
    }

    /// <summary>What a module needs made before its frames can show source: its PDB asked of the symbol servers
    /// (<see cref="FetchFirst"/>), else its decompile; null when it has symbols (its own, or those the cache has), when it
    /// cannot be decompiled, or when this session has decompiled it already (once is enough: a second that would not load
    /// either leaves it without source). Under the engine's lock.</summary>
    private SymbolsWanted? WantedFor(ModuleInfo module)
    {
        if (_symbols is null || module.IsDynamic || module.MetadataReader.HasSymbols || string.IsNullOrEmpty(module.ModulePath)
            || LoadKeptSymbols(module) || !File.Exists(module.ModulePath))
        {
            return null;
        }
        if (FetchFirst(module) is { } key)
        {
            return Wanting(module, key);
        }
        return Tried(_decompiling, module.MetadataReader.Mvid) ? null : Wanting(module, key: null);
    }

    /// <summary>The PDB a module with no symbols of its own is asked of the symbol servers by before a decompile of it is
    /// read or made, as a library's own source is better than its decompiled code: null where none is allowed, its assembly
    /// names none or is not on this disk, this session asked already, or every server said lately that it lacks it. Under
    /// the engine's lock.</summary>
    private Core.SymbolKey? FetchFirst(ModuleInfo module)
    {
        Guid mvid = module.MetadataReader.Mvid;
        return _symbols is { } symbols && _symbolServers.Count > 0 && !string.IsNullOrEmpty(module.ModulePath) && !Tried(_fetching, mvid)
            && module.MetadataReader.PdbKey is { } key && File.Exists(module.ModulePath)
            && !symbols.Lacked(_symbolServers, key, Path.GetFileNameWithoutExtension(module.ModuleName), mvid) ? key : null;
    }

    /// <summary>What a module needs decompiled before a breakpoint in its decompiled documents binds beside the symbols it
    /// has, which are others: null when it cannot be decompiled, or this session decompiled it already. Under the engine's
    /// lock.</summary>
    private SymbolsWanted? DecompileWantedFor(ModuleInfo module)
    {
        if (_symbols is null || module.IsDynamic || string.IsNullOrEmpty(module.ModulePath) || !File.Exists(module.ModulePath)
            || Tried(_decompiling, module.MetadataReader.Mvid))
        {
            return null;
        }
        return Wanting(module, key: null);
    }

    /// <summary>Whether this session has made an assembly version's symbols already, in <paramref name="tries"/>.</summary>
    private static bool Tried(Dictionary<Guid, Task<bool>> tries, Guid mvid)
    {
        lock (tries)
        {
            return tries.TryGetValue(mvid, out Task<bool>? tried) && tried.IsCompleted;
        }
    }

    /// <summary>A module's symbols to make, its PDB asked of the symbol servers by <paramref name="key"/> where there is one,
    /// the modules loaded its decompile's references.</summary>
    private SymbolsWanted Wanting(ModuleInfo module, Core.SymbolKey? key)
    {
        List<string> references = [.. _modules.Values.Select(m => m.ModulePath).Where(path => !string.IsNullOrEmpty(path))];
        return new SymbolsWanted(module.ModulePath, Path.GetFileNameWithoutExtension(module.ModuleName), module.MetadataReader.Mvid, references, key);
    }

    /// <summary>Makes an assembly's symbols into the cache, never under the engine's lock (CoreLib's decompile takes many
    /// seconds, and a disconnect meanwhile must be answered): with a key, its PDB fetched from the symbol servers the
    /// session allows, else the decompile the cache has, else one made; without, decompiled. Each once per assembly a
    /// session, whoever asks, given up as the session ends. True when the cache has them.</summary>
    public Task<bool> MakeSymbolsAsync(SymbolsWanted wanted) =>
        wanted.Key is null ? DecompileAsync(wanted) : Once(_fetching, wanted.Mvid, () => FetchOffTheLockAsync(wanted));

    /// <summary>Decompiles an assembly's symbols into the cache, as <see cref="MakeSymbolsAsync"/> makes them, whether or not
    /// a symbol server has its own; once per assembly a session. True when the cache has them.</summary>
    private Task<bool> DecompileAsync(SymbolsWanted wanted) => Once(_decompiling, wanted.Mvid, () => DecompileOffTheLockAsync(wanted));

    /// <summary>Work for an assembly version begun once a session, whoever asks, in <paramref name="tries"/>.</summary>
    private static Task<bool> Once(Dictionary<Guid, Task<bool>> tries, Guid mvid, Func<Task<bool>> work)
    {
        lock (tries)
        {
            if (!tries.TryGetValue(mvid, out Task<bool>? begun))
            {
                begun = work();
                tries[mvid] = begun;
            }
            return begun;
        }
    }

    private async Task<bool> FetchOffTheLockAsync(SymbolsWanted wanted)
    {
        if (await ProgressingAsync(DebuggerWords.FetchingSymbols(wanted.Name), () => _symbols!.FetchAsync(_symbolServers, wanted.Key!, wanted.Name, wanted.Mvid, _ending.Token))
            .ConfigureAwait(false))
        {
            return true;
        }
        // A decompile an earlier session made is read now none gave the PDB (LoadKeptSymbols), never made again.
        return _symbols!.Find(wanted.Name, wanted.Mvid) is not null || await DecompileAsync(wanted).ConfigureAwait(false);
    }

    private async Task<bool> DecompileOffTheLockAsync(SymbolsWanted wanted)
    {
        _logger?.Invoke($"Decompiling {wanted.Name} ({wanted.Mvid}) for its symbols, off the engine's lock");
        long began = Stopwatch.GetTimestamp();
        bool made = await ProgressingAsync(DebuggerWords.Decompiling(wanted.Name),
            () => _symbols!.WriteAsync(wanted.AssemblyPath, wanted.Name, wanted.Mvid, wanted.References, _ending.Token)).ConfigureAwait(false);
        _logger?.Invoke($"Decompiling {wanted.Name} {(made ? "made its symbols" : "made none")} in {Durations.Said(Stopwatch.GetElapsedTime(began))}");
        return made;
    }
}
