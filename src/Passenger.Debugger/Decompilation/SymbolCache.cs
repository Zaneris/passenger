using System.Reflection.PortableExecutable;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.Metadata;
using ICSharpCode.Decompiler.TypeSystem;
using Passenger.Core;

namespace Passenger.Debugger.Decompilation;

/// <summary>Symbols of assemblies that ship none, kept in the folder the client names: a portable PDB per assembly version
/// at <c>NAME/MVID/NAME.STAMP.pdb</c> where decompiled, STAMP the decompiler's version and <see cref="PortablePdbWriter2"/>'s,
/// either of which moves the lines, or at <c>NAME/MVID/NAME.pdb</c> as a symbol server gave it, and beside them each symbol
/// server's answer that it lacks that PDB (<see cref="Lacked"/>). Written whole (<see cref="UsedCache"/>), so an adapter
/// killed mid-write leaves no entry; one that does not load is deleted. Pruned as the adapter starts.</summary>
public sealed class SymbolCache
{
    /// <summary>An entry unused this long is deleted: .NET's patches come monthly, each runtime's a new CoreLib, so the
    /// version a machine has moved on from goes a month later.</summary>
    public static readonly TimeSpan UnusedFor = TimeSpan.FromDays(30);

    /// <summary>The most the entries may take, past which the least recently used go: CoreLib's, the largest a program
    /// loads, is about 5 MB, so a hundred of them, for libraries without symbols that are larger or many.</summary>
    public const long MostBytes = 512L << 20;

    /// <summary>How long a symbol server's answer that it lacks a PDB is taken for its answer, the server not asked for it
    /// again: one published later is had within the week.</summary>
    public static readonly TimeSpan LackingFor = TimeSpan.FromDays(7);

    /// <summary>The extension of the file that remembers a symbol server's answer that it lacks a PDB.</summary>
    private const string Lacking = ".lacking";

    /// <summary>An entry used this recently is never deleted: another session may be reading it.</summary>
    private static readonly TimeSpan InUse = TimeSpan.FromDays(1);

    /// <summary>A temporary file this old is a write that never finished, its adapter killed; a younger one may still be written.</summary>
    private static readonly TimeSpan Abandoned = TimeSpan.FromHours(1);

    /// <summary>The version of what Passenger's PDB writer makes, raised whenever a change to it moves what it maps.</summary>
    private const int Format = 1;

    /// <summary>What names each entry beside its assembly: another decompiler's lines, or another writer's, are not these.</summary>
    private static readonly string Stamp = $"{DecompilerVersionInfo.Version}-{Format}";

    /// <summary>A test's hold: each thread of a decompile waits after its first file until the session ends, saying so in the
    /// log, as a decompile of CoreLib lasts on a slow machine with every one of its threads taken.</summary>
    public static bool Held { get; set; }

    private readonly UsedCache cache;
    private readonly Action<string>? log;

    /// <summary>The prune begun as the cache was opened, which every write waits for.</summary>
    private readonly Task pruned;

    /// <summary>Opened as the prune ends, for every read to wait on: a read comes from the frames' synchronous reads under the
    /// engine's lock, which cannot await the prune's task.</summary>
    private readonly ManualResetEventSlim prunedGate = new();

    public SymbolCache(string folder, Action<string>? log = null)
    {
        this.log = log;
        cache = new UsedCache(folder, UsedEntries.Files(3, ".pdb", Lacking), new UsedLimits(UnusedFor, InUse, MostBytes, Abandoned),
            log is null ? null : line => log($"Symbol cache: {line}"));
        // Not held: the cache's own chore, which the first write waits for.
        pruned = Core.BackgroundWork.Unheld(() =>
        {
            try
            {
                cache.Prune(DateTime.UtcNow);
            }
            finally
            {
                prunedGate.Set();
            }
        });
    }

    public string Folder => cache.Folder;

    /// <summary>Where an assembly version's decompiled PDB is kept.</summary>
    public string PathOf(string name, Guid mvid) => Path.Combine(Folder, name, mvid.ToString("N"), $"{name}.{Stamp}.pdb");

    /// <summary>An assembly version's decompiled PDB, marked as used now, or null when the cache has none.</summary>
    public string? Find(string name, Guid mvid)
    {
        prunedGate.Wait();
        string pdb = PathOf(name, mvid);
        if (!File.Exists(pdb))
        {
            return null;
        }
        // Pruned or held a moment ago, the load that follows says which.
        cache.Touch(pdb);
        return pdb;
    }

    /// <summary>Where an assembly version's PDB a symbol server gave is kept.</summary>
    public string ServedPathOf(string name, Guid mvid) => Path.Combine(Folder, name, mvid.ToString("N"), $"{name}.pdb");

    /// <summary>An assembly version's PDB a symbol server gave, marked as used now, or null when the cache has none.</summary>
    public string? FindServed(string name, Guid mvid)
    {
        prunedGate.Wait();
        string pdb = ServedPathOf(name, mvid);
        if (!File.Exists(pdb))
        {
            return null;
        }
        cache.Touch(pdb);
        return pdb;
    }

    /// <summary>Where the answer of <paramref name="server"/>, asked in turn with <paramref name="servers"/>, that it lacks an
    /// assembly version's PDB is remembered: beside its entry, named by the PDB's key, the server and the list, so a change of
    /// the list forgets it.</summary>
    private string LackingPathOf(string name, Guid mvid, SymbolKey key, Uri server, IReadOnlyList<Uri> servers)
    {
        string asked = $"{key.Name}\n{key.Id:N}{key.Stamp:X8}\n{server.AbsoluteUri}\n{string.Join('\n', servers.Select(each => each.AbsoluteUri))}";
        return Path.Combine(Folder, name, mvid.ToString("N"), $"{name}.{FileNames.Hash(asked, 16)}{Lacking}");
    }

    /// <summary>Whether <paramref name="server"/> said within <see cref="LackingFor"/> that it lacks an assembly version's PDB.</summary>
    private bool Lacks(string name, Guid mvid, SymbolKey key, Uri server, IReadOnlyList<Uri> servers)
    {
        // A file never written reads as written in 1601; one written ahead of the clock, set back since, is asked again.
        TimeSpan since = DateTime.UtcNow - File.GetLastWriteTimeUtc(LackingPathOf(name, mvid, key, server, servers));
        return since >= TimeSpan.Zero && since < LackingFor;
    }

    /// <summary>Whether every symbol server of <paramref name="servers"/> said lately that it lacks an assembly version's
    /// PDB, so none is asked for it.</summary>
    public bool Lacked(IReadOnlyList<Uri> servers, SymbolKey key, string name, Guid mvid)
    {
        prunedGate.Wait();
        return servers.All(server => Lacks(name, mvid, key, server, servers));
    }

    /// <summary>An assembly version's PDB asked of each symbol server in turn (<see cref="SymbolKey.FetchAsync"/>) but those
    /// that said lately they lack it, kept once one gives the PDB the assembly names, each that says it lacks it remembered;
    /// false when none gives it, or the session ended first (<paramref name="cancel"/>).</summary>
    public async Task<bool> FetchAsync(IReadOnlyList<Uri> servers, SymbolKey key, string name, Guid mvid, CancellationToken cancel)
    {
        await pruned.ConfigureAwait(false);
        List<Uri> asked = [];
        foreach (Uri server in servers)
        {
            if (Lacks(name, mvid, key, server, servers))
            {
                log?.Invoke($"Symbol cache: symbol server {server} said lately it has no {key.Name} of {name}: not asked again");
                continue;
            }
            asked.Add(server);
        }
        try
        {
            if (await key.FetchAsync(asked, said => log?.Invoke($"Symbol cache: {said}"), server => Remember(name, mvid, key, server, servers), cancel)
                .ConfigureAwait(false) is not { } pdb)
            {
                return false;
            }
            cache.Write(ServedPathOf(name, mvid), pdb);
            log?.Invoke($"Symbol cache: {key.Name} of {name} kept");
            return true;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            log?.Invoke($"Symbol cache: fetching {key.Name} of {name} was given up as the session ended");
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Symbol cache: {key.Name} of {name} was fetched but not kept: {error.Message}");
            return false;
        }
    }

    /// <summary>Keeps a symbol server's answer that it lacks an assembly version's PDB, so it is not asked again for a while.</summary>
    private void Remember(string name, Guid mvid, SymbolKey key, Uri server, IReadOnlyList<Uri> servers)
    {
        try
        {
            cache.Write(LackingPathOf(name, mvid, key, server, servers), []);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Symbol cache: that {server} has no {key.Name} of {name} was not kept, so it is asked again: {error.Message}");
        }
    }

    /// <summary>Deletes a PDB that did not load, so the next session asking makes it again rather than refusing it for good.</summary>
    public void Discard(string pdb)
    {
        if (!cache.Remove(pdb))
        {
            log?.Invoke($"Symbol cache: {pdb} did not load and could not be deleted");
        }
    }

    /// <summary>Decompiles an assembly into its entry once the prune has ended, on a thread of its own (CoreLib's takes many
    /// seconds), written whole as it is made. False when it could not be decompiled or the session ended first
    /// (<paramref name="cancel"/>), its temporary file then deleted.</summary>
    public async Task<bool> WriteAsync(string assemblyPath, string name, Guid mvid, IReadOnlyList<string> references, CancellationToken cancel)
    {
        await pruned.ConfigureAwait(false);
        // Not held, on a thread of its own: a decompile blocks it for seconds.
        return await Core.BackgroundWork.UnheldThread(() => Write(assemblyPath, name, mvid, references, cancel)).ConfigureAwait(false);
    }

    private bool Write(string assemblyPath, string name, Guid mvid, IReadOnlyList<string> references, CancellationToken cancel)
    {
        string pdb = PathOf(name, mvid);
        try
        {
            using PEFile file = new(assemblyPath, PEStreamOptions.PrefetchEntireImage);
            DecompilerSettings settings = new();
            DecompilerTypeSystem types = new(file, new DebuggingAssemblyResolver([.. references]), settings);
            PortablePdbWriter2 writer = new() { NoLogo = true, Progress = Held ? new HeldThreads(pdb, cancel, log) : null };
            cache.Write(pdb, stream => writer.WritePdb(file, types, settings, stream, cancellationToken: cancel));
            return true;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            log?.Invoke($"Symbol cache: decompiling {name} was given up as the session ended");
        }
        catch (Exception error)
        {
            log?.Invoke($"Symbol cache: {name} ({assemblyPath}) could not be decompiled: {error}");
        }
        return false;
    }

    /// <summary><see cref="Held"/>'s report of a file decompiled, which waits until the decompile is given up.</summary>
    private sealed class HeldThreads(string pdb, CancellationToken cancel, Action<string>? log) : IProgress<DecompilationProgress>
    {
        public void Report(DecompilationProgress value)
        {
            if (!cancel.IsCancellationRequested)
            {
                log?.Invoke($"Symbol cache: a thread decompiling for {pdb} is held until the session ends");
                cancel.WaitHandle.WaitOne();
            }
        }
    }
}
