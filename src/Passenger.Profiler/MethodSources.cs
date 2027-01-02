using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>A method's source, as its PDB says it: its file, and the line (from one) each stretch of its IL is of, by where the
/// stretch begins; no stretches where only its first line is known.</summary>
public sealed record MethodLines(string File, int[] Offsets, int[] Lines)
{
    /// <summary>The hash its PDB records of the file's text as it was built (<see cref="PortablePdbs.ChecksumOf"/>); null for none.</summary>
    public (string Algorithm, string Hash)? Checksum { get; init; }

    /// <summary>The line the method's code begins at.</summary>
    public int First => Lines[0];

    /// <summary>Whether its lines are told apart, so time can be told of each.</summary>
    public bool Exact => Offsets.Length > 0;

    /// <summary>The line an IL offset is of; the first where they are not told apart.</summary>
    public int LineAt(int offset) => Exact && offset >= 0 ? Lines[Math.Max(0, Sorted.FirstAfter<int>(Offsets, offset) - 1)] : First;

    /// <summary>The line the most of some samples were at, by the IL offsets they were at; the first for none.</summary>
    public int Costliest(IReadOnlyDictionary<int, int> samples) => !Exact || samples.Count == 0 ? First
        : samples.GroupBy(s => LineAt(s.Key), s => s.Value).OrderByDescending(g => g.Sum()).ThenBy(g => g.Key).First().Key;
}

/// <summary>Where profiled methods are written, from their modules' portable PDBs (beside the module or embedded in
/// it): a method's file and the line of its first sequence point. Each module is read once, and let go with
/// this.</summary>
public sealed class MethodSources : IDisposable
{
    private readonly Dictionary<string, (PEReader Module, MetadataReaderProvider? Pdb, Guid Build)?> read = new(StringComparer.Ordinal);

    /// <summary>The method's source file, as its PDB names it, and line; null where the module has no PDB that matches it
    /// (a framework's or a package's, or one built since) or the method no sequence point (a generated one).</summary>
    public (string File, int Line)? Find(MethodCode code) => Lines(code) is { } lines ? (lines.File, lines.First) : null;

    /// <summary>The method's file and the line each stretch of its IL is of, a hidden one's the line before it; null as
    /// <see cref="Find"/> answers it.</summary>
    public MethodLines? Lines(MethodCode code)
    {
        if ((code.Token >>> 24) != 0x06)
        {
            return null;
        }
        if (!read.TryGetValue(code.ModuleFile, out (PEReader Module, MetadataReaderProvider? Pdb, Guid Build)? opened))
        {
            read[code.ModuleFile] = opened = Open(code.ModuleFile);
        }
        // A module built since the trace has other methods by its tokens, and other lines.
        if (opened is not { Pdb: { } pdb, Build: var build } || (code.Build != default && build != default && build != code.Build))
        {
            return null;
        }
        try
        {
            MetadataReader reader = pdb.GetMetadataReader();
            MethodDefinitionHandle method = MetadataTokens.MethodDefinitionHandle(code.Token & 0xFFFFFF);
            if (MetadataTokens.GetRowNumber(method) > reader.MethodDebugInformation.Count)
            {
                return null;
            }
            DocumentHandle document = default;
            List<int> offsets = [];
            List<int> lines = [];
            foreach (SequencePoint point in reader.GetMethodDebugInformation(method).GetSequencePoints())
            {
                // A constructor may hold a field's initializer from another file of its type.
                if (!point.IsHidden && (document.IsNil || point.Document == document))
                {
                    document = point.Document;
                    offsets.Add(point.Offset);
                    lines.Add(point.StartLine);
                }
            }
            return lines.Count == 0 ? null : new MethodLines(reader.GetString(reader.GetDocument(document).Name), [.. offsets], [.. lines]) { Checksum = PortablePdbs.ChecksumOf(reader, document) };
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>The modules among some, by their files, whose PDBs name a file <paramref name="own"/> holds for the person's:
    /// built here, whatever build of them a trace ran. Reads each module's PDB.</summary>
    public static IReadOnlySet<string> OwnAmong(IEnumerable<string> modules, Func<string, bool> own)
    {
        HashSet<string> found = new(StringComparer.OrdinalIgnoreCase);
        foreach (string module in modules.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (Open(module) is not ({ } image, var pdb, _))
            {
                continue;
            }
            using (image)
            using (pdb)
            {
                try
                {
                    if (pdb?.GetMetadataReader() is { } reader && reader.Documents.Any(d => own(reader.GetString(reader.GetDocument(d).Name))))
                    {
                        found.Add(module);
                    }
                }
                catch (BadImageFormatException)
                {
                    // One that does not read names none of the person's.
                }
            }
        }
        return found;
    }

    /// <summary>Whether a module is the framework's own, in the folder a .NET installation keeps its shared frameworks in, or
    /// where Windows keeps .NET Framework's.</summary>
    internal static bool OfFramework(string module) => module.Replace('\\', '/') is var path && (path.Contains("/shared/Microsoft.", StringComparison.OrdinalIgnoreCase)
        || path.Contains("/Windows/Microsoft.NET/", StringComparison.OrdinalIgnoreCase) || path.Contains("/Windows/assembly/", StringComparison.OrdinalIgnoreCase));

    /// <summary>Where some of a snapshot's methods are written, line by line, those found: as <see cref="FindAsync"/> finds
    /// them, a program's in a container by its first line alone.</summary>
    public static async Task<IReadOnlyDictionary<MethodCode, MethodLines>> LinesAsync(Snapshot snapshot, IEnumerable<MethodCode> codes, CancellationToken cancel = default) =>
        snapshot.Place is null ? await ReadAsync([.. codes.Distinct()], static (sources, code) => sources.Lines(code), cancel).ConfigureAwait(false)
            : (await FindAsync(snapshot, codes, cancel).ConfigureAwait(false)).ToDictionary(f => f.Key, f => new MethodLines(f.Value.File, [], [f.Value.Line]));

    /// <summary>What is read of some methods from their modules on this machine, off the caller's thread, of those that have it.</summary>
    private static Task<Dictionary<MethodCode, T>> ReadAsync<T>(MethodCode[] asked, Func<MethodSources, MethodCode, T?> read, CancellationToken cancel) where T : class =>
        // Not held, and back on no thread of the caller's: whoever asked waits for what it finds.
        BackgroundWork.Unheld(() =>
        {
            using MethodSources sources = new();
            Dictionary<MethodCode, T> found = [];
            foreach (MethodCode code in asked)
            {
                if (read(sources, code) is { } its)
                {
                    found[code] = its;
                }
            }
            return found;
        }, cancel);

    /// <summary>Where some of a snapshot's methods are written, those found: from their modules' PDBs here, or, for a
    /// run of a program in a container (<see cref="Snapshot.Place"/>), there by Passenger's tools (<c>sources</c>),
    /// each document then made this machine's by the place's map. Off the caller's thread; a container gone, or tools
    /// that fail, find none.</summary>
    public static async Task<IReadOnlyDictionary<MethodCode, (string File, int Line)>> FindAsync(Snapshot snapshot, IEnumerable<MethodCode> codes,
        CancellationToken cancel = default)
    {
        MethodCode[] asked = [.. codes.Distinct()];
        Dictionary<MethodCode, (string File, int Line)> found = [];
        if (asked.Length == 0)
        {
            return found;
        }
        if (snapshot.Place is not { } place)
        {
            return (await ReadAsync(asked, static (sources, code) => sources.Lines(code), cancel).ConfigureAwait(false)).ToDictionary(f => f.Key, f => (f.Value.File, f.Value.First));
        }
        string input = string.Concat(asked.Select(c => $"{c.Token.ToString(CultureInfo.InvariantCulture)}\t{c.ModuleFile}\n"));
        ChildResult answered;
        try
        {
            // A line a method, its document's path and line: what a container sends beyond that is no answer, and is not read.
            answered = await ChildProcesses.RunAsync(place.Tools([ContainerToolsWords.Sources]), input, TimeSpan.FromSeconds(30), cancel,
                mostOutput: MostSources(asked.Length)).ConfigureAwait(false);
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            return found;
        }
        if (!answered.Succeeded)
        {
            return found;
        }
        string[] lines = answered.Output.Split('\n');
        for (int i = 0; i < asked.Length && i < lines.Length; i++)
        {
            string[] parts = lines[i].TrimEnd('\r').Split('\t');
            if (parts.Length == 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int line))
            {
                found[asked[i]] = (place.ToHost(parts[0]), line);
            }
        }
        return found;
    }

    /// <summary>The most read of the tools' <c>sources</c> answer, and of their errors, for so many methods: a path of a few
    /// thousand characters and its line each; past it the run is ended and nothing is found.</summary>
    private static int MostSources(int methods) => 64 * 1024 + methods * 4096;

    public void Dispose()
    {
        foreach ((PEReader Module, MetadataReaderProvider? Pdb, Guid Build)? opened in read.Values)
        {
            opened?.Pdb?.Dispose();
            opened?.Module.Dispose();
        }
        read.Clear();
    }

    private static (PEReader, MetadataReaderProvider?, Guid)? Open(string named)
    {
        if (OnDisk(named) is not { } module)
        {
            return null;
        }
        PEReader? pe = null;
        try
        {
            pe = new PEReader(File.OpenRead(module));
            PortablePdbs.TryOpenAssociated(pe, module, path => File.Exists(path) ? File.OpenRead(path) : null, out MetadataReaderProvider? pdb);
            Guid build = pe.ReadDebugDirectory().Where(e => e.Type == DebugDirectoryEntryType.CodeView).Select(e => pe.ReadCodeViewDebugDirectoryData(e).Guid).FirstOrDefault();
            return (pe, pdb, build);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            pe?.Dispose();
            return null;
        }
    }

    /// <summary>A module's file as it is on disk: the trace can name it in lower case (a container's /passenger/app/web.dll for
    /// Web.dll), which a file system that tells case apart (Linux's, a container's over it) does not find as named, so each
    /// part of the path is matched ignoring case where it is not there as written. Null when there is no such file, or the path
    /// may not be asked of the disk (<see cref="FoundPaths.Askable(string)"/>).</summary>
    internal static string? OnDisk(string path)
    {
        if (!FoundPaths.Askable(path))
        {
            return null;
        }
        if (File.Exists(path))
        {
            return path;
        }
        string? root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root))
        {
            return null;
        }
        string at = root;
        try
        {
            foreach (string part in path[root.Length..].Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
            {
                string exact = Path.Combine(at, part);
                at = Directory.Exists(exact) || File.Exists(exact) ? exact
                    : Directory.EnumerateFileSystemEntries(at).FirstOrDefault(e => string.Equals(Path.GetFileName(e), part, StringComparison.OrdinalIgnoreCase)) is { } found
                        ? found : string.Empty;
                if (at.Length == 0)
                {
                    return null;
                }
            }
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return File.Exists(at) ? at : null;
    }
}
