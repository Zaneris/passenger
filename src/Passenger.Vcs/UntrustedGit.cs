using System.Diagnostics;
using System.Globalization;
using System.Text;
using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>How git runs in a folder the person has not trusted (<see cref="WorkspaceTrust"/>): on the folder's files alone,
/// and running no program the repository names. Its working tree is the folder its .git is in, whatever core.worktree
/// says. Each key whose value git runs that its configuration (or a file it includes) sets, or a submodule's checked out
/// in it, is given empty through git's environment, which keeps a key whole where -c splits it at its first '='. No
/// fsmonitor, hook or maintenance runs, no submodule is checked out, and no remote is reached. A configuration that can't be
/// answered for whole keeps git from running at all (<see cref="Overrides"/>). The person's own stands, but its hooks and
/// filters: a filter of theirs (git-lfs's) would run on the repository's files with its settings, so a file stored through
/// one is committed, stashed or written out only once the folder is trusted (<see cref="FilteredAsync"/>).</summary>
internal static class UntrustedGit
{
    /// <summary>The configuration every git in an untrusted folder runs with: no fsmonitor; hooks looked for where there are
    /// none; no submodule checked out, which would take a configuration from .git/modules that no listing read, nor any shown
    /// by a git started in it; and no maintenance after a commit or a merge, whose gc has hooks of its own.</summary>
    private static readonly (string Key, string Value)[] Always =
    [
        (GitConfigKeys.CoreFsmonitor, "false"),
        (GitConfigKeys.CoreHooksPath, OperatingSystem.IsWindows() ? "NUL" : "/dev/null"),
        (GitConfigKeys.SubmoduleRecurse, "false"),
        (GitConfigKeys.DiffSubmodule, "short"),
        (GitConfigKeys.StatusSubmoduleSummary, "false"),
        (GitConfigKeys.MaintenanceAuto, "false"),
        (GitConfigKeys.GcAuto, "0"),
    ];

    /// <summary>The most submodules checked out in an untrusted folder whose configuration is read before each git there, as
    /// the folder's is: two gits more for every one.</summary>
    private const int MostSubmodules = 64;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>Fits a git to run in an untrusted folder: its working tree the folder its .git is in, its settings given
    /// through its environment, after any given already, and no remote reached. Null once fitted, else why git is not run: a
    /// configuration not read or not answered for, a submodule's working tree named elsewhere, or a git before 2.31.</summary>
    /// <param name="writing">The command of a git that writes the working tree's files, and what follows it: the submodules of
    /// the commit it goes to are read as the index's are, as a git it starts may enter them (<see cref="Reached"/>).</param>
    public static async Task<Words?> FitAsync(ProcessStartInfo start, string git, string folder, IReadOnlyList<string>? writing = null)
    {
        // Before any git: each asks the disk of what these files name as it starts.
        if (await BackgroundWork.Run(() => GitPointers.Away(folder)) is { } away)
        {
            return Unanswered(folder, away);
        }
        if ((writing is null ? [] : Reached(writing)) is not { } reached)
        {
            return Unanswered(folder, $"git {writing![0]} goes where no commit named tells");
        }
        List<(string Key, string Value)> given = [.. Always];
        HashSet<string> read = new(PathNames.Comparer);
        Queue<string> repositories = new([folder]);
        foreach ((string[] names, bool must) in reached)
        {
            string? unnamed = null;
            bool named = false;
            foreach (string name in names)
            {
                try
                {
                    ChildResult tree = await ReadAsync(git, folder, OwnTop(folder), ["ls-tree", "-r", "-z", "--full-tree", "--end-of-options", name], bytes: true);
                    if (tree.Succeeded && Enter(tree.Output, folder) is { } inexact)
                    {
                        return Unanswered(folder, inexact);
                    }
                    named |= tree.Succeeded;
                    unnamed = ChildResult.FirstLineOf(tree.Error);
                }
                catch (Exception unread) when (ChildFailures.Of(unread))
                {
                    return Unread(folder, unread.Message);
                }
            }
            if (must && !named)
            {
                // As git would say it itself: there is no such commit.
                return Words.Verbatim(unnamed ?? names[^1]);
            }
        }
        while (repositories.TryDequeue(out string? repository))
        {
            if (!read.Add(PathNames.Canonical(repository)))
            {
                continue;
            }
            if (read.Count > MostSubmodules + 1)
            {
                return GitWords.UntrustedManySubmodules(MostSubmodules);
            }
            if (read.Count > 1 && await BackgroundWork.Run(() => GitPointers.Away(repository)) is { } astray)
            {
                return Unanswered(repository, astray);
            }
            ChildResult listed;
            ChildResult staged;
            string? named = null;
            try
            {
                listed = await ReadAsync(git, repository, OwnTop(repository), ["config", "--list", "--show-scope", "--name-only", "-z"], bytes: true);
                // A git that cannot read the index (or finds no repository) compares no submodule with it, so enters none.
                staged = listed.Succeeded ? await ReadAsync(git, repository, OwnTop(repository), ["ls-files", "--stage", "--full-name", "-z", ":/"], bytes: true) : listed;
                named = read.Count > 1 ? await WorkTreeNamedAsync(git, repository) : null;
            }
            catch (Exception unread) when (ChildFailures.Of(unread))
            {
                return Unread(repository, unread.Message);
            }
            if (named is not null)
            {
                return GitWords.UntrustedSubmoduleTree(Words.Verbatim(repository), Words.Verbatim(named));
            }
            if (!listed.Succeeded)
            {
                return Unread(repository, ChildResult.FirstLineOf(listed.Error));
            }
            if (Overrides(listed.Output, out string? unanswered) is not { } own)
            {
                return unanswered is null ? GitWords.UntrustedOldGit : Unanswered(repository, unanswered);
            }
            given.AddRange(own);
            if (staged.Succeeded && Enter(staged.Output, repository) is { } unexact)
            {
                return Unanswered(repository, unexact);
            }
        }
        Give(start.Environment, given);
        start.Environment[GitVariables.AllowProtocol] = string.Empty;
        if (OwnTop(folder) is { } top)
        {
            start.Environment[GitVariables.WorkTree] = top;
        }
        return null;

        // Has each submodule of a listing that lies on the disk read; the first one git finds by a path not to be made here alike.
        string? Enter(string listing, string repository)
        {
            string top = OwnTop(repository) ?? repository;
            foreach (string linked in Gitlinks(listing))
            {
                if (Exact(linked) is not { } path || path.Split('/').Any(step => step is "" or "." or ".."))
                {
                    return Shown(linked);
                }
                string at = Path.GetFullPath(path, top);
                if (Path.Exists(Path.Combine(at, ".git")))
                {
                    repositories.Enqueue(at);
                }
            }
            return null;
        }

        static Words Unread(string repository, string why) => GitWords.UntrustedConfigUnread(Words.Verbatim(repository), Words.Verbatim(why));
    }

    /// <summary>Fits a clone or an init to run as one in a folder not trusted would: no hook, fsmonitor or maintenance of the
    /// person's own runs in the repository it makes.</summary>
    public static void FitMaking(ProcessStartInfo start) => Give(start.Environment, Always);

    /// <summary>What a person is told where git can't be kept to the folder's files: that its trust is waited for, as of all else
    /// that does. What of <paramref name="repository"/> it is goes in the log.</summary>
    internal static Words Unanswered(string repository, string what)
    {
        PassengerLog.Write($"Git was not run in {repository}, which is not trusted: {what}");
        return WorkspaceTrust.Untrusted;
    }

    /// <summary>What a command that writes the working tree's files may bring into it: for each commit, the names any of which git
    /// may take it by, and whether it must be there. Null where that can't be told, or a list or a program that came with the
    /// folder is run through (a rebase's): it waits for the folder's trust.</summary>
    internal static IReadOnlyList<(string[] Names, bool Must)>? Reached(IReadOnlyList<string> command)
    {
        int ended = command.ToList().IndexOf("--end-of-options");
        string? to = ended >= 0 && ended + 1 < command.Count ? command[ended + 1] : null;
        (string[], bool) head = (["HEAD"], false);
        return command[0] switch
        {
            "rebase" or "merge" or "cherry-pick" or "revert" when command.Contains("--abort") => [head],
            // Git takes a branch of the name before a tag, as nothing else does; no name, where it only begins a branch.
            "switch" => to is null ? command.Contains("-c") ? [] : null : [([$"refs/heads/{to}", to], true)],
            "merge" or "cherry-pick" when to is not null => [([to], true)],
            // What a commit took away comes back, of the first one nothing.
            "revert" when to is not null => [([$"{to}^"], false)],
            "reset" => to is null ? [head] : [([to], true)],
            "stash" => command.ElementAtOrDefault(1) switch
            {
                "push" => [head],
                "pop" or "apply" when command.Count == 3 => [([command[2]], true), ([$"{command[2]}^2"], true)],
                "drop" or "store" => [],
                _ => null,
            },
            "restore" => [head],
            // Of the index, whose submodules are read.
            "checkout" when command.Skip(1).All(word => word is "--ours" or "--theirs" || word.StartsWith("--pathspec-", StringComparison.Ordinal)) => [],
            "rm" or "read-tree" => [],
            _ => null,
        };
    }

    /// <summary>The working tree a repository's own settings name (core.worktree) where it is not the folder its .git is
    /// in, as git names it; null where they name none, or that folder, or git cannot say.</summary>
    public static async Task<string?> WorkTreeNamedAsync(string git, string folder)
    {
        if (OwnTop(folder) is not { } own)
        {
            return null;
        }
        ChildResult top = await ReadAsync(git, folder, null, ["rev-parse", "--show-toplevel"]);
        string named = top.Output.TrimEnd('\n', '\r');
        return top.Succeeded && named.Length > 0 && !PathNames.Same(PathNames.Canonical(named), PathNames.Canonical(own)) ? PathNames.Unslashed(named) : null;
    }

    /// <summary>The folder a repository's .git (its folder, or a file naming one) is in, looked for from
    /// <paramref name="folder"/> up as git looks: the working tree git has of its own; null where there is none, or a bare
    /// repository is found first, which has none.</summary>
    internal static string? OwnTop(string folder)
    {
        for (string? at = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)); at is not null; at = Path.GetDirectoryName(at))
        {
            if (Path.Exists(Path.Combine(at, ".git")))
            {
                return at;
            }
            if (File.Exists(Path.Combine(at, "HEAD")) && Directory.Exists(Path.Combine(at, "objects")) && Directory.Exists(Path.Combine(at, "refs")))
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>The drivers of the filters a configuration gives a program (clean, smudge or process), none of which runs
    /// in a folder not trusted: a file one of them stores goes in, and is written out, as git keeps it, never as its
    /// filter would (git-lfs's pointer in place of the file). Null where git could not say.</summary>
    public static async Task<IReadOnlySet<string>?> DriversAsync(string git, string repository)
    {
        try
        {
            ChildResult listed = await ReadAsync(git, repository, OwnTop(repository), ["config", "--list", "--name-only", "-z"], bytes: true);
            if (!listed.Succeeded)
            {
                return null;
            }
            HashSet<string> drivers = new(StringComparer.Ordinal);
            foreach (string key in listed.Output.Split('\0'))
            {
                if (FilterOf(Parts(key)) is { } filter)
                {
                    if (Exact(filter) is not { } driver)
                    {
                        return null;
                    }
                    drivers.Add(driver);
                }
            }
            return drivers;
        }
        catch (Exception unread) when (ChildFailures.Of(unread))
        {
            return null;
        }
    }

    /// <summary>Which of <paramref name="names"/> (from the working tree's top, as git takes them on its input) git stores
    /// through a filter of <paramref name="drivers"/> (<see cref="DriversAsync"/>), by their place in the list, each with
    /// its filter's name, as git reads the attributes in the working tree, or, given <paramref name="source"/>, in that
    /// revision's tree (a check-attr from git 2.40). Null where git could not say.</summary>
    public static async Task<IReadOnlyDictionary<int, string>?> FilteredAsync(string git, string repository, IReadOnlyList<string> names, IReadOnlySet<string> drivers,
        string? source = null)
    {
        Dictionary<int, string> filtered = [];
        if (names.Count == 0 || drivers.Count == 0)
        {
            return filtered;
        }
        StringBuilder input = new();
        foreach (string name in names)
        {
            input.Append(name).Append('\0');
        }
        try
        {
            ChildResult attributes = await ReadAsync(git, repository, OwnTop(repository),
                ["check-attr", .. source is null ? Array.Empty<string>() : [$"--source={source}"], "-z", "--stdin", "filter"], input.ToString());
            // Each name's path, attribute and value, in the order given.
            string[] fields = attributes.Output.Split('\0');
            if (!attributes.Succeeded || fields.Length < (names.Count * 3) + 1)
            {
                return null;
            }
            for (int at = 0; at < names.Count; at++)
            {
                // Git's words for no filter, for -filter and for filter alone (unspecified, unset, set) may name a driver as well.
                if (fields[(at * 3) + 2] is { } driver && drivers.Contains(driver))
                {
                    filtered[at] = driver;
                }
            }
            return filtered;
        }
        catch (Exception unread) when (ChildFailures.Of(unread))
        {
            return null;
        }
    }

    /// <summary>Why a file is not stored in a folder not trusted: git would store it through its filter, which runs only
    /// once the folder is trusted.</summary>
    public static Words Unfiltered(string name, string filter) => GitWords.Unfiltered(Words.Verbatim(name), Words.Verbatim(filter));

    /// <summary>What a git that runs nothing of the repository's writes in it: given <see cref="Always"/>, its working tree
    /// <paramref name="workTree"/> where one is given, reaching no remote, every pathspec read as git reads one unless told
    /// otherwise (:/, the tree's top), <paramref name="input"/> written to it; with <paramref name="bytes"/>, each character
    /// of its output a byte of git's (<see cref="Exact"/>).</summary>
    private static async Task<ChildResult> ReadAsync(string git, string repository, string? workTree, IReadOnlyList<string> arguments, string? input = null,
        bool bytes = false)
    {
        ProcessStartInfo start = ChildProcesses.Command(git, arguments, repository);
        if (bytes)
        {
            start.StandardOutputEncoding = Encoding.Latin1;
        }
        Give(start.Environment, Always);
        if (workTree is not null)
        {
            start.Environment[GitVariables.WorkTree] = workTree;
        }
        start.Environment[GitVariables.AllowProtocol] = string.Empty;
        start.Environment[GitVariables.TerminalPrompt] = "0";
        start.Environment.Remove(GitVariables.LiteralPathspecs);
        // 128: no repository is there, or its index cannot be read.
        return await ChildProcesses.RunAsync(start, input, limit: Limit, answers: [128]);
    }

    /// <summary>The settings a configuration's listing (`git config --list --show-scope --name-only -z`, given
    /// <see cref="Always"/> through the environment; a character each of git's bytes) has given: each key of the repository's
    /// own whose value git runs, empty; wherever set, each filter's programs, empty, the filter not required, and each hook
    /// turned off. Null where git takes no setting from its environment, or, <paramref name="unanswered"/> naming it, where a
    /// key of the repository's own can't be answered (<see cref="Unanswerable"/>) or given back to git byte for byte.</summary>
    internal static IReadOnlyList<(string Key, string Value)>? Overrides(string listed, out string? unanswered)
    {
        string[] entries = listed.Split('\0');
        HashSet<string> commanded = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> given = new(StringComparer.Ordinal);
        List<(string Key, string Value)> overrides = [];
        unanswered = null;
        for (int at = 0; at + 1 < entries.Length; at += 2)
        {
            string raw = entries[at + 1];
            if (entries[at] is "command")
            {
                commanded.Add(raw);
            }
            // The system's, the person's and what Passenger was started with are theirs; any other is the repository's.
            bool own = entries[at] is not ("system" or "global" or "command");
            (string section, string? between, string name) = Parts(raw);
            bool filters = FilterOf((section, between, name)) is not null, hooks = section == "hook";
            if (own && Unanswerable(section, name) || (own || filters || hooks) && Exact(raw) is null)
            {
                unanswered = Shown(raw);
                return null;
            }
            // Any other of theirs, whatever it is written in, stands as it is.
            if (Exact(raw) is not { } key)
            {
                continue;
            }
            if (hooks)
            {
                // Turned off by its name as listed, which git tells apart by case, whichever of its keys is set.
                Set($"{key[..key.LastIndexOf('.')]}.enabled", "false");
            }
            else if (filters)
            {
                Set(key, string.Empty);
                Set($"{key[..key.LastIndexOf('.')]}.required", "false");
            }
            else if (own && Runs(section, name))
            {
                Set(key, string.Empty);
            }
        }
        return Always.All(setting => commanded.Contains(setting.Key)) ? overrides : null;

        void Set(string key, string value)
        {
            if (given.Add(key))
            {
                overrides.Add((key, value));
            }
        }
    }

    /// <summary>A key's parts as git takes them apart, at its first and its last dot: what lies between may be anything, empty
    /// or holding dots; null where there is none. Its section and its name are in small letters, as git tells no case there.</summary>
    private static (string Section, string? Between, string Name) Parts(string key)
    {
        int first = key.IndexOf('.', StringComparison.Ordinal), last = key.LastIndexOf('.');
        return first < 0 ? (key.ToLowerInvariant(), null, string.Empty)
            : (key[..first].ToLowerInvariant(), first == last ? null : key[(first + 1)..last], key[(last + 1)..].ToLowerInvariant());
    }

    /// <summary>The driver, maybe of no name, that a key of a filter's gives a program to; null for any other key.</summary>
    private static string? FilterOf((string Section, string? Between, string Name) key) =>
        key is ("filter", { } driver, "clean" or "smudge" or "process") ? driver : null;

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The text of bytes git wrote, a character each, that git is given back alike; null for those that are no text.</summary>
    private static string? Exact(string bytes)
    {
        try
        {
            return Strict.GetString(Encoding.Latin1.GetBytes(bytes));
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>Bytes git wrote as a refusal names them: one that is no plain character by its number (\xff).</summary>
    private static string Shown(string bytes) =>
        string.Concat(bytes.Select(c => c is >= ' ' and <= '~' ? c.ToString() : string.Create(CultureInfo.InvariantCulture, $"\\x{(int)c:x2}")));

    /// <summary>The paths of the submodules an index holds, as `git ls-files --stage -z` writes its entries (mode, object,
    /// stage, a tab and the path): those of mode 160000, each once.</summary>
    internal static IReadOnlyList<string> Gitlinks(string staged)
    {
        List<string> paths = [];
        foreach (string entry in staged.Split('\0'))
        {
            int tab = entry.IndexOf('\t', StringComparison.Ordinal);
            if (tab > 0 && entry.StartsWith("160000 ", StringComparison.Ordinal) && entry[(tab + 1)..] is { Length: > 0 } path && !paths.Contains(path))
            {
                paths.Add(path);
            }
        }
        return paths;
    }

    /// <summary>Settings given to git through its environment after those it gives already, which these outrank where both
    /// name a key; a count git could not read is replaced, as git would refuse it. Taken away: an inherited `git -c`'s
    /// settings, which git reads after these, and the file `git config` would read in place of every scope's, where a
    /// listing would miss these and the repository's own, which every other command reads.</summary>
    internal static void Give(IDictionary<string, string?> environment, IReadOnlyList<(string Key, string Value)> settings)
    {
        environment.Remove(GitVariables.ConfigParameters);
        environment.Remove(GitVariables.Config);
        int first = environment.TryGetValue(GitVariables.ConfigCount, out string? count) && int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out int given)
            ? given
            : 0;
        for (int at = 0; at < settings.Count; at++)
        {
            environment[GitVariables.ConfigKey(first + at)] = settings[at].Key;
            environment[GitVariables.ConfigValue(first + at)] = settings[at].Value;
        }
        environment[GitVariables.ConfigCount] = (first + settings.Count).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Whether no value given answers for a repository's own key: one that includes a file, as on another branch, in
    /// another working tree or once git wrote that file it may bring other settings than were listed; and one whose programs
    /// are a list, which an empty value only adds to.</summary>
    private static bool Unanswerable(string section, string name) => section is "include" or "includeif" || (section, name) is ("gc", "recentobjectshook");

    /// <summary>How the names of keys that name a program end, by which one that nobody here has heard of is taken for one.</summary>
    private static readonly string[] Endings = ["command", "cmd", "program", "prog", "helper", "driver", "textconv", "editor", "pager", "browser", "askpass", "hook"];

    /// <summary>Whether git runs a key's value as a program (git-config's own list, and those of git-archive, git-send-email and
    /// git-svn), or writes it into a list it runs (a rebase's format), or git-lfs runs it (its extensions and custom
    /// transfers, whose arguments a shell reads); but a remote's, which no git here reaches.</summary>
    private static bool Runs(string section, string name) => section != "remote" && ((section, name) is
        ("alias" or "pager", _) or ("diff", "external") or ("difftool" or "mergetool" or "browser" or "man", "path") or ("core", "gitproxy")
        or ("interactive", "difffilter") or ("rebase", "instructionformat") or ("submodule", "update") or ("instaweb", "httpd") or ("imap", "tunnel")
        or ("sendemail", "smtpserver") or ("lfs", "clean" or "smudge" or "path" or "args" or "standalonetransferagent")
        || Endings.Any(ending => name.EndsWith(ending, StringComparison.Ordinal)));
}
