using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.TypeSystem;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Metadata;

namespace Passenger.App.Xaml;

/// <summary>A library's type as code to read, for go to declaration from XAML: decompiled by ILSpy's decompiler from
/// the package's implementation assembly (its lib/ beside the ref/ a project compiles against; the runtime's own for
/// the framework's), written once per assembly version under the state folder's MetadataAsSource/, where the editor
/// shows it read-only. Each version's folder (an entry, Source Link's too) is kept while used, and pruned at each
/// process's first use.</summary>
public static partial class LibrarySources
{
    /// <summary>An entry unused this long is deleted: a package updated leaves its old version's behind.</summary>
    private static readonly TimeSpan UnusedFor = TimeSpan.FromDays(30);

    /// <summary>The most the entries may take, past which the least recently used go: a theme's PDB is a few MB.</summary>
    private const long MostBytes = 256L << 20;

    /// <summary>An entry used this recently is never deleted: another window or an agent's Passenger may be reading it.</summary>
    private static readonly TimeSpan InUse = TimeSpan.FromDays(1);

    /// <summary>A temporary file this old is a write that never finished; a younger one may still be written.</summary>
    private static readonly TimeSpan Abandoned = TimeSpan.FromHours(1);

    private static readonly Lock Pruning = new();
    private static bool pruned;

    /// <summary>Where the decompiled files are kept.</summary>
    public static string Folder => Path.Combine(StateStore.DefaultRoot, MetadataAsSource.Folder);

    /// <summary>Whether a file (a canonical path) is one kept here, Passenger's own copy of a library's code.</summary>
    public static bool Holds(string path) => PathNames.IsUnder(path, PathNames.Canonical(Folder));

    /// <summary>The entry a file kept here is in (a canonical path): its folder and the name it is kept under, the assembly's
    /// for a decompile and XAML's library files; null for a file kept nowhere here.</summary>
    public static (string Folder, string Name)? EntryOf(string path)
    {
        string root = PathNames.Canonical(Folder);
        return PathNames.Relative(path, root)?.Split('/') is [var kind, var name, var stamp, _, ..] ? (Path.Combine(root, kind, name, stamp), name) : null;
    }

    /// <summary>The cache at <see cref="Folder"/>, an entry a folder of one version's files (<c>kind/Name/stamp</c>).</summary>
    private static UsedCache Cache => new(Folder, UsedEntries.Folders(3), new UsedLimits(UnusedFor, InUse, MostBytes, Abandoned),
        static line => IdeErrors.Write($"Library sources: {line}"));

    /// <summary>A library type's decompiled file, and where in it a member (or the type itself) is declared; null when its
    /// assembly cannot be read.</summary>
    public static (string Path, TextPosition Position)? Decompile(ClrType type, ClrMember? member) =>
        type.Origin.AssemblyPath is { } reference
            ? Decompile(Implementation(reference), type.Origin.AssemblyName, type.FullName.Split('+')[0], member?.Name ?? type.Name,
                enumMember: member is { Kind: MemberKind.Field } && type.Kind == ClrTypeKind.Enum)
            : null;

    /// <summary>The decompiled file of a library's outermost type (by its metadata name, <c>System.Collections.Generic.List`1</c>)
    /// in an assembly with its code, one a type of each version, written once, and where a name it declares is declared in
    /// it (<paramref name="enumMember"/>, an enum's member); null when the assembly cannot be read. Every copy of a type
    /// Passenger decompiles for reading is this one, whatever leads to it.</summary>
    public static (string Path, TextPosition Position)? Decompile(string assembly, string assemblyName, string outermost, string name, bool enumMember)
    {
        if (Entry("Decompiled", assemblyName, assembly) is not { } folder || Inside(folder, outermost.Replace('`', '_') + ".cs") is not { } path)
        {
            return null;
        }
        if (!File.Exists(path))
        {
            try
            {
                CSharpDecompiler decompiler = new(assembly, new DecompilerSettings { ThrowOnAssemblyResolveErrors = false });
                WriteWhole(path, System.Text.Encoding.UTF8.GetBytes(decompiler.DecompileTypeAsString(new FullTypeName(outermost))));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException
                or ICSharpCode.Decompiler.Metadata.MetadataFileNotSupportedException or DecompilerException)
            {
                return null;
            }
        }
        string beside = path + OfAssembly;
        if (!File.Exists(beside))
        {
            WriteWhole(beside, System.Text.Encoding.UTF8.GetBytes(assembly));
        }
        string[] lines = File.ReadAllLines(path);
        return (path, Declaration(lines, name, enumMember));
    }

    /// <summary>What the file beside a decompiled file is named after it, which holds the path of the assembly it is of.</summary>
    private const string OfAssembly = ".assembly";

    /// <summary>The assembly a file decompiled here is of, where it is still there; null for any other file.</summary>
    public static string? AssemblyOf(string path) =>
        Holds(path) && File.Exists(path + OfAssembly) && File.ReadAllText(path + OfAssembly) is { Length: > 0 } assembly && File.Exists(assembly) ? assembly : null;

    /// <summary>The folder of one version of an assembly's files (<c>kind/Name/stamp</c>), marked as used now, the cache
    /// pruned first if this process has not yet; null for a name that is no plain folder name. Off the UI thread.</summary>
    public static string? Entry(string kind, string assemblyName, string assembly) => Plain(assemblyName) ? StampedEntry(kind, assemblyName, Stamp(assembly)) : null;

    /// <summary>An entry (<c>kind/Name/stamp</c>) whose stamp the caller gives, as <see cref="Entry"/> marks and prunes them.</summary>
    public static string? StampedEntry(string kind, string assemblyName, string stamp)
    {
        if (!Plain(assemblyName) || !Plain(stamp))
        {
            return null;
        }
        UsedCache cache = Cache;
        lock (Pruning)
        {
            if (!pruned)
            {
                pruned = true;
                cache.Prune(DateTime.UtcNow);
            }
        }
        string folder = Path.Combine(cache.Folder, kind, assemblyName, stamp);
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Pruned by another Passenger a moment ago, or not writable: the write that follows says which.
        }
        cache.Touch(folder);
        return folder;
    }

    private static bool Plain(string name) => name.Length > 0 && name is not ("." or "..") && name.IndexOfAny(['/', '\\', ':']) < 0;

    /// <summary>A path inside an entry, by its path from there; null when it would lead out of it (<c>../</c>, a rooted
    /// path, a link out), compared as canonical paths.</summary>
    public static string? Inside(string folder, string relative)
    {
        string root = PathNames.Canonical(folder);
        string path = PathNames.Canonical(Path.Combine(folder, relative.TrimStart('/', '\\')));
        return PathNames.IsUnder(path, root) ? path : null;
    }

    /// <summary>Writes a file whole or not at all, its folder made first (<see cref="UsedCache"/>), so a write cut short
    /// never leaves a truncated file that a later session takes for the whole.</summary>
    public static void WriteWhole(string path, byte[] bytes) => Cache.Write(path, bytes);

    /// <summary>The assembly with the code: a package's lib/ beside the ref/ compiled against, the running runtime's for
    /// the framework's reference pack, else the one given.</summary>
    public static string Implementation(string reference)
    {
        string separator = Path.DirectorySeparatorChar.ToString();
        string refFolder = $"{separator}ref{separator}";
        if (reference.Contains(refFolder, StringComparison.Ordinal))
        {
            string lib = reference.Replace(refFolder, $"{separator}lib{separator}", StringComparison.Ordinal);
            if (File.Exists(lib))
            {
                return lib;
            }
        }
        if (reference.Contains($"{separator}packs{separator}", StringComparison.Ordinal))
        {
            string runtime = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), Path.GetFileName(reference));
            if (File.Exists(runtime))
            {
                return runtime;
            }
        }
        return reference;
    }

    /// <summary>A folder name for one version of an assembly, so a package updated decompiles afresh: a hash of its path,
    /// time and length that every session works out alike (not HashCode's, seeded anew in each process).</summary>
    public static string Stamp(string assembly)
    {
        FileInfo file = new(assembly);
        return FileNames.Hash(string.Create(CultureInfo.InvariantCulture, $"{assembly}\n{file.LastWriteTimeUtc.Ticks}\n{file.Length}"), 16);
    }

    /// <summary>Where a name is declared in decompiled code: the first line declaring it with an access modifier (an enum's
    /// member, the line it starts), else its first mention, else the top.</summary>
    private static TextPosition Declaration(string[] lines, string name, bool enumMember)
    {
        Regex word = new($@"\b{Regex.Escape(name)}\b", RegexOptions.CultureInvariant);
        int mentioned = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            Match found = word.Match(lines[i]);
            if (!found.Success)
            {
                continue;
            }
            string trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }
            if ((enumMember && trimmed.StartsWith(name, StringComparison.Ordinal)) || (!enumMember && Modifier().IsMatch(trimmed)))
            {
                return new TextPosition(i, found.Index);
            }
            if (mentioned < 0)
            {
                mentioned = i;
            }
        }
        return mentioned < 0 ? new TextPosition(0, 0) : new TextPosition(mentioned, Math.Max(0, word.Match(lines[mentioned]).Index));
    }

    [GeneratedRegex(@"^(public|protected|internal)\b")]
    private static partial Regex Modifier();
}
