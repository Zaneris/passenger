using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Passenger.Vcs;

/// <summary>What in Git's folder says the repository's state moved when it changes: HEAD, the index, packed refs, the
/// folders its refs are kept in, and what a merge, a rebase, a cherry-pick or a revert under way keeps. Named here once, for
/// what is watched there and for what it holds (<see cref="Held"/>).</summary>
public static class GitState
{
    /// <summary>With what git keeps of a merge, a cherry-pick, a revert or a rebase's stop: its start changes these alone where it
    /// changes no file, and its end takes them away last, or alone (git merge --quit).</summary>
    private static readonly string[] Files = ["HEAD", "index", "packed-refs", "MERGE_HEAD", "MERGE_MSG", "CHERRY_PICK_HEAD", "REVERT_HEAD", "REBASE_HEAD"];

    /// <summary>The loose refs', and a reftable repository's tables (Git 2.45's reftable, which writes nothing else as a commit
    /// or a checkout moves a ref).</summary>
    private static readonly string[] Folders = ["refs", "reftable"];

    /// <summary>A rebase's, by its backend.</summary>
    private static readonly string[] RebaseFolders = ["rebase-merge", "rebase-apply"];

    /// <summary>What of a rebase's folder says where it stands: its patches and its list of commits to come say nothing of it.</summary>
    private static readonly string[] RebaseFiles = ["head-name", "onto", "stopped-sha", "done"];

    /// <summary>What git ends a file's name with while it writes the next in its place.</summary>
    private const string Lock = ".lock";

    /// <summary>Whether a name in Git's folder is that of a folder its state is kept in: its refs, or a rebase under way.</summary>
    public static bool Keeps(ReadOnlySpan<char> name) => Names(Folders, name) || Names(RebaseFolders, name);

    /// <summary>Whether a name in Git's folder says Git's state moved when what it names changes.</summary>
    public static bool Moves(ReadOnlySpan<char> name) => Names(Files, name) || Keeps(name);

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
                IEnumerable<string> files = Files.Concat(RebaseFolders.SelectMany(kept => RebaseFiles.Select(name => Path.Combine(kept, name)))).Select(name => Path.Combine(folder, name)).Where(File.Exists);
                foreach (string file in files.Concat(Folders.Select(name => Path.Combine(folder, name)).Where(Directory.Exists).SelectMany(RefsIn)))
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

    /// <summary>When a name was last made, moved or taken away in each folder that Git's state is kept in, its linked worktrees'
    /// too, as a hash: git writes a file beside the one it replaces, so alike before and after a read, nothing of the state
    /// moved while it ran, not even there and back, which leaves what it holds (<see cref="Held"/>) as it was. Off the
    /// window's thread.</summary>
    internal static UInt128 Written(IEnumerable<string> gitFolders)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        EnumerationOptions every = new() { RecurseSubdirectories = true, AttributesToSkip = 0 };
        foreach (string folder in gitFolders)
        {
            string[] kept = [.. Folders.Concat(RebaseFolders).Append("worktrees").Select(name => Path.Combine(folder, name)).Where(Directory.Exists)];
            foreach (string each in kept.Concat(kept.SelectMany(own => Directory.EnumerateDirectories(own, "*", every))).Order(StringComparer.Ordinal).Prepend(folder))
            {
                Say(hash, each);
                Count(hash, Directory.GetLastWriteTimeUtc(each).Ticks);
            }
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
