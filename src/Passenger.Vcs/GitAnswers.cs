using System.Text;
using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>What git was asked of something that may not be there and could not say, in git's own words: never taken for
/// "not there", which only an answer says (<see cref="Git"/>'s ways of asking, in GitAnswers.cs). What was to act on the
/// answer refuses, changing nothing.</summary>
public sealed class GitUnreadException(Words why) : InvalidOperationException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A file's bytes at a revision: none where the revision has no such file, unless <see cref="Unread"/> says git
/// could not tell.</summary>
public sealed record GitBytes(byte[]? Bytes, GitUnreadException? Unread = null)
{
    /// <summary>The bytes, null only where the revision has no such file; thrown where git could not tell.</summary>
    public byte[]? Known => Unread is null ? Bytes : throw Unread;
}

/// <summary>The one way to ask git for what may not be there: it is there, it is not, or git could not say, which is thrown
/// (<see cref="GitUnreadException"/>). "Not there" comes only from something read whole that lacks it: a folder's tree
/// without the name, the index listed without the file. Never from an exit code or git's "missing": it exits 128, its batch
/// says "missing" and exits 0, and <c>rev-parse -q --verify</c> exits 1, for what it could not read too.</summary>
public sealed partial class Git
{
    /// <summary>git's answer, thrown where it gave none.</summary>
    private GitResult Sure(GitResult ran) => ran.Succeeded ? ran : throw NotRead(ran);

    /// <summary>Why git could not say, in its words, or that it did not say why (a git ended by the system, a branch it
    /// passes over); what it could not fetch into a clone that fetches as it is asked in Passenger's.</summary>
    private GitUnreadException NotRead(GitResult ran) => ran.Error.Contains("promisor", StringComparison.OrdinalIgnoreCase) ? new(NotFetched) :
        // It says the same of an object once for each try to read it, and of a broken ref as a warning.
        new(ran.Why ?? (OneLine(string.Join('\n', ran.Error.Split('\n').Distinct().Select(l => l.StartsWith("warning: ", StringComparison.Ordinal) ? l[9..] : l))) is { Length: > 0 } said ? Words.Verbatim(said) : GitWords.UnreadUnsaid));

    private Words NotFetched => WorkspaceTrust.Trusts(Root) ? GitWords.NotFetched : GitWords.NotFetchedUntrusted;

    /// <summary>Why git could not read the objects <paramref name="named"/> (a line each, as its batch takes them): a clone that
    /// fetches files as they are asked for (git clone --filter) has yet to fetch them and could not, or git's own words.</summary>
    private async Task<GitUnreadException> WhyUnreadAsync(GitResult ran, string named)
    {
        GitResult partial = await RunAsync(Root, ["config", "--type=bool", "--get-regexp", @"^remote\..*\.promisor$"], answers: [1]);
        if (!partial.Succeeded || !partial.Output.Contains("true", StringComparison.Ordinal))
        {
            return NotRead(ran);
        }
        // Told not to fetch, git finds them missing without an error; an older one tries again and fails, a damaged object is an error.
        GitResult here = await RunAsync(Root, ["cat-file", "--batch-check"], named, new Dictionary<string, string> { [GitVariables.NoLazyFetch] = "1" }, answers: [NotThere]);
        return here.Succeeded && (here.Error.Trim().Length > 0 || !here.Output.Contains(" missing\n", StringComparison.Ordinal)) ? NotRead(ran) : new(NotFetched);
    }

    /// <summary>What an operation came to, one that had to know what git could not say refused in those words.</summary>
    private static async Task<GitResult> RefusingUnreadAsync(Func<Task<GitResult>> operation)
    {
        try
        {
            return await operation();
        }
        catch (GitUnreadException unread)
        {
            return GitResult.Refusal(unread.Why);
        }
    }

    /// <summary>The file a revision has at a path (its mode and blob, a link's too), null where it has none there.</summary>
    private async Task<(string Mode, string Blob)?> EntryAtAsync(string revision, string path)
    {
        if (!IsInside(path))
        {
            return null;
        }
        string relative = Relative(path);
        if (relative.AsSpan().IndexOfAny('\n', '\r') >= 0)
        {
            // The batch takes a name a line, so this one is named on git's command line, where git composes it itself.
            string[] fields = Sure(await RunAsync(Root, ["ls-tree", "-z", "--full-tree", "--end-of-options", revision, relative])).Output.Split(' ', '\t');
            return fields is [{ } mode, "blob", { } blob, ..] ? (mode, blob) : null;
        }
        return await EntryNamedAsync(revision, GitForm(relative, await KnownComposesAsync(relative)));
    }

    /// <summary><see cref="EntryAtAsync"/> by the name from the tree's top as git writes it, which holds no line break.</summary>
    private async Task<(string Mode, string Blob)?> EntryNamedAsync(string revision, string name)
    {
        (Dictionary<string, (string Mode, string Blob)> found, HashSet<string> unread, GitUnreadException? why) = await EntriesAtAsync(revision, [name]);
        return unread.Contains(name) ? throw why! : found.TryGetValue(name, out (string Mode, string Blob) entry) ? entry : null;
    }

    /// <summary>The files a revision has at names from the tree's top as git writes them, none holding a line break, and the
    /// names git could not say of, with why: one git reads every folder over them.</summary>
    private async Task<(Dictionary<string, (string Mode, string Blob)> Found, HashSet<string> Unread, GitUnreadException? Why)> EntriesAtAsync(string revision,
        IReadOnlyCollection<string> names)
    {
        string[] folders = [.. names.SelectMany(TreeRead.FoldersOver).Distinct(StringComparer.Ordinal)];
        string input = string.Concat(folders.Select(f => f.Length == 0 ? $"{revision}^{{tree}}\n" : $"{revision}:{f}\n"));
        (GitResult ran, byte[]? output) = await RunAsync(Root, ["cat-file", "--batch"], WholeAsync, Encoding.UTF8.GetBytes(input));
        if (!ran.Succeeded || output is null)
        {
            throw await WhyUnreadAsync(ran, input);
        }
        IReadOnlyList<TreeBytes?> read = TreeRead.Trees(output, folders.Length);
        Dictionary<string, TreeBytes?> trees = new(StringComparer.Ordinal);
        for (int i = 0; i < folders.Length; i++)
        {
            trees[folders[i]] = read[i];
        }
        Dictionary<string, (string Mode, string Blob)> found = new(StringComparer.Ordinal);
        HashSet<string> unread = new(StringComparer.Ordinal);
        foreach (string name in names)
        {
            if (!TreeRead.TryFind(trees, name, out (string Mode, string Blob)? entry))
            {
                unread.Add(name);
            }
            else if (entry is { } there)
            {
                found[name] = there;
            }
        }
        if (unread.Count > 0 && revision == "HEAD" && await UnbornAsync())
        {
            // Before the first commit it has no file, which git says as it does of a commit it could not read.
            unread.Clear();
        }
        return (found, unread, unread.Count > 0 ? NotRead(ran) : null);
    }

    /// <summary>Whether HEAD names a branch with no commit yet; thrown where it does not read.</summary>
    private async Task<bool> UnbornAsync()
    {
        GitResult head = await RunAsync(Root, ["rev-parse", "-q", "--verify", "HEAD"], answers: [1]);
        if (head.Succeeded)
        {
            return false;
        }
        if (head.Code != 1)
        {
            throw NotRead(head);
        }
        // It exits 1 for a branch it could not read too, which HEAD's own reading then fails on.
        Sure(await RunAsync(Root, ["symbolic-ref", "-q", "HEAD"], answers: [NotThere]));
        return true;
    }

    /// <summary>What <paramref name="format"/> says of a ref by its full name, null where the repository has none of it.</summary>
    private async Task<string?> RefAsync(string full, string format = "%(objectname)")
    {
        GitResult listed = Sure(await RunAsync(Root, ["for-each-ref", $"--format=%(refname)%00{format}", "--end-of-options", full]));
        string? line = listed.Output.Split('\n').FirstOrDefault(l => l.StartsWith(full + "\0", StringComparison.Ordinal));
        // One it can't read is passed over with a warning.
        return line is not null ? line[(full.Length + 1)..] : listed.Error.Trim().Length > 0 ? throw NotRead(listed) : null;
    }

    /// <summary>A commit's parents by their hashes, none for a first commit.</summary>
    private async Task<IReadOnlyList<string>> ParentsAsync(string commit) =>
        [.. Sure(await RunAsync(Root, ["rev-list", "--parents", "--max-count=1", "--end-of-options", commit, "--"])).Output.Trim().Split(' ').Skip(1)];

    /// <summary>Whether a commit of any branch, or a stash, made since <paramref name="since"/> touches a file: Git then has it, or took it
    /// away.</summary>
    public async Task<bool> HeldSinceAsync(string path, DateTimeOffset since)
    {
        string from = since.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        GitResult found = Sure(await RunAsync(Root, ["rev-list", "--max-count=1", "--all", "--full-history", $"--since={from}", "--stdin"], input: $"--\n:(literal){Relative(path)}\n"));
        return found.Output.Trim().Length > 0;
    }

    /// <summary>The index's stage-0 entries by their names as git writes them.</summary>
    private Task<Dictionary<string, (string Mode, string Blob)>> StageZeroAsync() => StagedAtAsync(0);

    /// <summary>The index's entries at a stage (a conflicted file's 1 to 3) by their names as git writes them.</summary>
    private async Task<Dictionary<string, (string Mode, string Blob)>> StagedAtAsync(int stage)
    {
        Dictionary<string, (string Mode, string Blob)> held = new(StringComparer.Ordinal);
        string at = stage.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (string entry in Sure(await RunAsync(Root, ["ls-files", "--stage", "-z"])).Output.Split('\0'))
        {
            // "<mode> <blob> <stage>\t<name>"
            if (entry.IndexOf('\t') is > 0 and int tab && entry[..tab].Split(' ') is [{ } mode, { } blob, { } of] && of == at)
            {
                held[entry[(tab + 1)..]] = (mode, blob);
            }
        }
        return held;
    }

    /// <summary>One stage of a conflicted file as checking it out would write it, or as git keeps it when a filter it names
    /// cannot run here (git-lfs not installed); null when the stage has none.</summary>
    private async Task<byte[]?> StageAsync(int stage, string path)
    {
        string relative = Relative(path);
        return (await StagedAtAsync(stage)).TryGetValue(GitForm(relative, await KnownComposesAsync(relative)), out (string Mode, string Blob) entry)
            ? await BlobReadAsync(entry.Blob, relative, WholeAsync) : null;
    }

    /// <summary>Whether git takes a name composed (<see cref="ComposesAsync"/>), thrown where git could not say, as a name in the
    /// other form is not found where it is.</summary>
    private async Task<bool> KnownComposesAsync(string name)
    {
        if (Ascii.IsValid(name) || !OperatingSystem.IsMacOS())
        {
            return false;
        }
        GitResult set = await RunAsync(Root, ["config", "--type=bool", "core.precomposeunicode"], answers: [1]);
        // 1 says the setting is not there, having read every configuration.
        return set.Succeeded ? set.Output.Trim() == "true" : set.Code == 1 ? false : throw NotRead(set);
    }

    /// <summary>The blob the index holds at a path (<paramref name="name"/> from the tree's top), null where it holds none: asked
    /// for by its name, the whole index listed only where git says it is missing.</summary>
    private async Task<string?> StagedBlobAsync(string name)
    {
        string given = GitForm(name, await KnownComposesAsync(name));
        if (given.AsSpan().IndexOfAny('\n', '\r') < 0)
        {
            (GitResult ran, byte[]? check) = await RunAsync(Root, ["cat-file", "--batch-check"], WholeAsync, Encoding.UTF8.GetBytes($":{given}\n"));
            if (ran.Succeeded && Encoding.UTF8.GetString(check ?? []).TrimEnd('\n').Split(' ') is [{ } blob, "blob", _] && blob.All(char.IsAsciiHexDigit))
            {
                return blob;
            }
        }
        return (await StageZeroAsync()).TryGetValue(given, out (string Mode, string Blob) entry) ? entry.Blob : null;
    }

    /// <summary>What <paramref name="read"/> makes of a blob git has (named by a tree or the index), as checking it out at
    /// <paramref name="name"/> would write it, else as git keeps it where its filter fails.</summary>
    private async Task<T> BlobReadAsync<T>(string blob, string name, Func<Stream, Task<T>> read)
    {
        (GitResult filtered, T? answer) = await RunAsync(Root, ["cat-file", "--filters", $"--path={name}", blob], read, answers: [NotThere]);
        if (!filtered.Succeeded)
        {
            (GitResult kept, answer) = await RunAsync(Root, ["cat-file", "blob", blob], read);
            if (!kept.Succeeded)
            {
                throw await WhyUnreadAsync(kept, $"{blob}\n");
            }
        }
        return answer!;
    }
}

/// <summary>git's trees as its batch writes them, read apart from any git.</summary>
internal static class TreeRead
{
    /// <summary>The folders over a name, from the tree's top (the empty name) down.</summary>
    public static IEnumerable<string> FoldersOver(string name)
    {
        yield return string.Empty;
        for (int slash = name.IndexOf('/', StringComparison.Ordinal); slash > 0; slash = name.IndexOf('/', slash + 1))
        {
            yield return name[..slash];
        }
    }

    /// <summary>What <c>git cat-file --batch</c> wrote for each of so many objects asked for, in their order: a tree's
    /// entries, null for one it did not give, or that is no tree.</summary>
    public static IReadOnlyList<TreeBytes?> Trees(ReadOnlyMemory<byte> output, int asked)
    {
        TreeBytes?[] trees = new TreeBytes?[asked];
        for (int i = 0; i < asked && output.Span.IndexOf((byte)'\n') is >= 0 and int end; i++)
        {
            // "<object> <type> <size>", the object and a line break; or one line alone ("<name> missing").
            string[] header = Encoding.UTF8.GetString(output.Span[..end]).Split(' ');
            output = output[(end + 1)..];
            if (header is not [{ } id, { } type, { } size] || !id.All(char.IsAsciiHexDigit) || !int.TryParse(size, out int length))
            {
                continue;
            }
            if (length + 1 > output.Length)
            {
                break;
            }
            trees[i] = type == "tree" ? new TreeBytes(output[..length], id.Length / 2) : null;
            output = output[(length + 1)..];
        }
        return trees;
    }

    /// <summary>The file at a name through the trees of the folders over it, null where one of them lacks it, or it is a
    /// folder or a submodule; false where a tree on the way was not given, which says nothing of what it holds.</summary>
    public static bool TryFind(IReadOnlyDictionary<string, TreeBytes?> trees, string name, out (string Mode, string Blob)? entry)
    {
        entry = null;
        foreach (string folder in FoldersOver(name))
        {
            if (trees.GetValueOrDefault(folder) is not { } tree)
            {
                return false;
            }
            int from = folder.Length == 0 ? 0 : folder.Length + 1;
            int slash = name.IndexOf('/', from);
            if (!tree.TryFind(Encoding.UTF8.GetBytes(slash < 0 ? name[from..] : name[from..slash]), out (string Mode, string Blob)? held))
            {
                return false;
            }
            if (held is null)
            {
                return true;
            }
            if (slash < 0)
            {
                entry = held.Value.Mode is "40000" or "160000" ? null : held;
                return true;
            }
            if (held.Value.Mode != "40000")
            {
                return true;
            }
        }
        return true;
    }
}

/// <summary>A tree's entries as git keeps them, each a mode, a space, its name, a NUL and its object's hash of
/// <paramref name="HashLength"/> bytes.</summary>
internal readonly record struct TreeBytes(ReadOnlyMemory<byte> Entries, int HashLength)
{
    /// <summary>The entry of a name, null where the tree has none; false where the tree can't be read to its end.</summary>
    public bool TryFind(ReadOnlySpan<byte> name, out (string Mode, string Blob)? entry)
    {
        entry = null;
        ReadOnlySpan<byte> entries = Entries.Span;
        while (entries.Length > 0)
        {
            int space = entries.IndexOf((byte)' ');
            int end = entries.IndexOf((byte)0);
            if (space < 0 || end < space || end + 1 + HashLength > entries.Length)
            {
                return false;
            }
            if (entries[(space + 1)..end].SequenceEqual(name))
            {
                entry = (Encoding.ASCII.GetString(entries[..space]), Convert.ToHexStringLower(entries.Slice(end + 1, HashLength)));
                return true;
            }
            entries = entries[(end + 1 + HashLength)..];
        }
        return true;
    }
}
