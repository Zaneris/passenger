using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Passenger.Vcs;

/// <summary>What in Git's folder says the repository's state moved when it changes: HEAD, the index, packed refs, and the
/// folders its refs are kept in. Named here once, for what is watched there and for what it holds (<see cref="Held"/>).</summary>
public static class GitState
{
    private static readonly string[] Files = ["HEAD", "index", "packed-refs"];

    /// <summary>The loose refs', and a reftable repository's tables (Git 2.45's reftable, which writes nothing else as a commit
    /// or a checkout moves a ref).</summary>
    private static readonly string[] Folders = ["refs", "reftable"];

    /// <summary>What git ends a file's name with while it writes the next in its place.</summary>
    private const string Lock = ".lock";

    /// <summary>Whether a name in Git's folder is that of a folder its refs are kept in.</summary>
    public static bool HoldsRefs(ReadOnlySpan<char> name) => Names(Folders, name);

    /// <summary>Whether a name in Git's folder says Git's state moved when what it names changes.</summary>
    public static bool Moves(ReadOnlySpan<char> name) => Names(Files, name) || HoldsRefs(name);

    private static bool Names(string[] names, ReadOnlySpan<char> name)
    {
        foreach (string each in names)
        {
            if (name.SequenceEqual(each))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>What all of it holds in Git's folders (one, or a linked worktree's and its common one), as a hash of every file's
    /// name and bytes, never of its time or length alone, which a ref rewritten in one tick of the clock keeps; with what else
    /// says which repository it is and what it lists (<paramref name="besides"/>). Read without git and in no one's way, a
    /// file being written as it stood before. Off the window's thread.</summary>
    internal static UInt128 Held(IEnumerable<string> gitFolders, params IEnumerable<string> besides)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            foreach (string folder in gitFolders)
            {
                foreach (string file in Files.Select(name => Path.Combine(folder, name)).Where(File.Exists).Concat(Folders.Select(name => Path.Combine(folder, name)).Where(Directory.Exists).SelectMany(RefsIn)))
                {
                    Say(hash, file);
                    using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0, FileOptions.SequentialScan);
                    long length = 0;
                    for (int read; (read = stream.Read(buffer)) > 0; length += read)
                    {
                        hash.AppendData(buffer, 0, read);
                    }
                    Count(hash, length);
                }
            }
            foreach (string each in besides)
            {
                Say(hash, each);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
        return BinaryPrimitives.ReadUInt128LittleEndian(hash.GetHashAndReset());
    }

    /// <summary>The files a folder of refs holds, in one order; none git is about to put in another's place.</summary>
    private static IEnumerable<string> RefsIn(string folder) =>
        Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Where(file => !file.EndsWith(Lock, StringComparison.Ordinal)).Order(StringComparer.Ordinal);

    /// <summary>Words in the hash, their length after them, so no two of them read as one.</summary>
    private static void Say(IncrementalHash hash, string words)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(words);
        hash.AppendData(bytes);
        Count(hash, bytes.Length);
    }

    private static void Count(IncrementalHash hash, long length)
    {
        Span<byte> written = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(written, length);
        hash.AppendData(written);
    }
}
