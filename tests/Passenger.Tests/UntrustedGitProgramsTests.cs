using System.Diagnostics;
using System.Text;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>Each way a repository's own settings, or a repository or a rebase that came in its folder, can lead git to a program,
/// with real git: none runs one until the folder is trusted, and each does once it is, so it was there to run. Git's
/// everyday commands work in a folder not trusted where nothing leads it astray.</summary>
public sealed class UntrustedGitProgramsTests
{
    private const string Ran = "ran";

    /// <summary>A way to a program: how a repository is made with it, the program given as git's configuration takes one, and
    /// what of Passenger's then has git reach it; <paramref name="Clear"/> removes what no .NET program can name.</summary>
    private sealed record Way(string Name, Func<string, string, Task> Make, Func<Git, Task> Reach, Func<string, Task>? Clear = null);

    private static IReadOnlyList<Way> Ways =>
    [
        new("a filter of no name at a status", async (tree, program) =>
        {
            await TestGit.RunAsync(tree, "config", "filter..clean", program);
            Filtered(tree, ""u8);
        }, git => git.StatusAsync()),
        new("a filter whose name is no UTF-8 at a status", (tree, program) =>
        {
            Append(Path.Combine(tree, ".git", "config"), [.. "[filter \"a"u8, 0xff, .. "\"]\n\tclean = "u8, .. Encoding.UTF8.GetBytes(program), .. "\n"u8]);
            Filtered(tree, [(byte)'a', 0xff]);
            return Task.CompletedTask;
        }, git => git.StatusAsync()),
        new("the format of a rebase's list", async (tree, program) =>
        {
            await BranchAsync(tree, "other", "b.txt");
            await CommitAsync(tree, "c.txt");
            await TestGit.RunAsync(tree, "config", "rebase.instructionFormat", $"%s%nexec {program}");
        }, git => git.RebaseAsync("other")),
        new("a rebase that came with the folder", async (tree, program) =>
        {
            await StoppedRebaseAsync(tree);
            File.AppendAllText(Path.Combine(tree, ".git", "rebase-merge", "git-rebase-todo"), $"exec {program}\n");
        }, git => git.ContinueRebaseAsync()),
        new("the same as its commit is skipped", async (tree, program) =>
        {
            await StoppedRebaseAsync(tree);
            File.AppendAllText(Path.Combine(tree, ".git", "rebase-merge", "git-rebase-todo"), $"exec {program}\n");
        }, git => git.SkipRebaseAsync()),
        new("a repository in the tree that a switch makes a submodule", async (tree, program) =>
        {
            await PlantedAsync(tree, program);
            // A tag of the branch's name, which every command but a switch takes first, holds none.
            await TestGit.RunAsync(tree, "tag", "planted", "main");
        }, git => git.CheckoutAsync("planted")),
        new("one that an unstash makes a submodule", async (tree, program) =>
        {
            await PlantedAsync(tree, program);
            await TestGit.RunAsync(tree, "stash", "store", "-m", "Planted", await StashedAsync(tree));
        }, async git => await git.UnstashAsync((await git.StashesAsync())[0], pop: false)),
        new("one that an aborted merge's own stash makes a submodule", async (tree, program) =>
        {
            await PlantedAsync(tree, program);
            await BranchAsync(tree, "other", "b.txt");
            await TestGit.RunAsync(tree, "merge", "-q", "--no-commit", "--no-ff", "other");
            await TestGit.RunAsync(tree, "update-ref", "MERGE_AUTOSTASH", await StashedAsync(tree));
        }, git => git.AbortAsync(MergeOperation.Merge)),
        new("settings included on another branch, in a worktree of it", async (tree, program) =>
        {
            File.WriteAllText(Path.Combine(tree, ".gitattributes"), "* filter=x\n");
            await CommitAsync(tree, "b.txt");
            await TestGit.RunAsync(tree, "branch", "other");
            await TestGit.RunAsync(tree, "config", "--file", Path.Combine(tree, ".git", "more"), "filter.x.smudge", program);
            await TestGit.RunAsync(tree, "config", "includeIf.onbranch:other.path", "more");
        }, git => git.AddWorktreeAsync(new WorktreePlan(git.Root + "-other", "other", null))),
        new("another worktree's own settings as it is removed", async (tree, program) =>
        {
            string other = tree + "-other";
            await TestGit.RunAsync(tree, "config", "extensions.worktreeConfig", "true");
            await TestGit.RunAsync(tree, "worktree", "add", "-q", "-b", "other", other);
            await TestGit.RunAsync(other, "config", "--worktree", "filter.x.clean", program);
            Filtered(tree, "x"u8);
            UntrustedGitTests.Touch(Path.Combine(other, "a.txt"));
        }, git => git.ForgetWorktreeAsync(git.Root + "-other")),
        new("a submodule shown as a diff of its own", async (tree, program) =>
        {
            await PlantedAsync(tree, program);
            string sub = Path.Combine(tree, "sub");
            await TestGit.RunAsync(sub, "config", "diff.y.textconv", program);
            File.AppendAllText(Path.Combine(sub, ".git", "info", "attributes"), "* diff=y\n");
            await TestGit.RunAsync(sub, "-c", "filter.x.clean=", "commit", "-q", "-a", "--allow-empty", "-m", "Second");
            File.WriteAllText(Path.Combine(sub, "s.txt"), "three\n");
            await TestGit.RunAsync(sub, "-c", "filter.x.clean=", "commit", "-q", "-a", "-m", "Third");
            await TestGit.RunAsync(tree, "switch", "-q", "--detach", "refs/heads/planted");
            await TestGit.RunAsync(tree, "add", "sub");
            await TestGit.RunAsync(tree, "commit", "-q", "-m", "Moved");
            await TestGit.RunAsync(tree, "branch", "-f", "planted");
            await TestGit.RunAsync(tree, "switch", "-q", "main");
            await TestGit.RunAsync(tree, "config", GitConfigKeys.DiffSubmodule, "diff");
        }, git => FittedAsync(git.Root, ["log", "-p", "-1", "refs/heads/planted"])),
        .. OperatingSystem.IsLinux() ? new Way[]
        {
            new("a submodule whose path is no UTF-8 at a status", async (tree, program) =>
            {
                await PlantedAsync(tree, program);
                await ShellAsync(tree, "mv sub \"$(printf 'sub\\377')\" && git -c advice.addEmbeddedRepo=false add -A && git commit -q -m Moved");
            }, git => git.StatusAsync(), tree => ShellAsync(tree, "rm -rf sub*")),
        } : [],
    ];

    [Fact]
    public async Task No_way_to_a_program_is_taken_in_a_folder_not_trusted_and_each_is_once_it_is()
    {
        List<string> wrong = [];
        foreach (Way way in Ways)
        {
            string untrusted = await MadeAsync(way), trusted = await MadeAsync(way);
            try
            {
                using (WorkspaceTrust.Ask(untrusted))
                using (WorkspaceTrust.Ask(untrusted + "-other"))
                {
                    await TakenAsync(way, untrusted);
                }
                await TakenAsync(way, trusted);
            }
            finally
            {
                // Left behind, it would keep every later run on this machine from starting.
                if (way.Clear is { } clear)
                {
                    await clear(untrusted);
                    await clear(trusted);
                }
            }
            if (File.Exists(Path.Combine(untrusted + "-marks", Ran)))
            {
                wrong.Add($"In a folder not trusted git ran a program by {way.Name}");
            }
            if (!File.Exists(Path.Combine(trusted + "-marks", Ran)))
            {
                wrong.Add($"Nothing ran by {way.Name} once trusted either, so its row proves nothing of the folder not trusted");
            }
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    /// <summary>The two that a status reaches, in the window: the folder opened, its trust still asked for, Git's state read.</summary>
    [AvaloniaFact]
    public void A_folder_opened_runs_no_filter_of_its_own_while_its_trust_is_asked_for()
    {
        foreach (Way way in Ways.Take(2))
        {
            Flow.Step(way.Name, () =>
            {
                string folder = Ui.AwaitPumped(Waiting.Apart(() => MadeAsync(way)), "the repository made");
                string mark = Path.Combine(folder + "-marks", Ran);
                using IDisposable asked = WorkspaceTrust.Ask(folder);
                MainWindow window = Ui.OpenFolder(folder, languageServer: false);
                try
                {
                    Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
                    Ui.Await(window.Vcs.RefreshAsync(), "Git's state read as the question stands");
                    Assert.False(File.Exists(mark), $"With the question still open, git ran {way.Name}");
                    // Whether git runs but for a rebase, or, by a name that can't be given back to it, not at all.
                    Assert.Equal(Refusals.Untrusted.Shown, window.Vcs.WhyNotInteractiveRebase?.Shown);
                    Ui.ClickButton(window.AskingTrust!, WorkspaceTrustDialog.Trust);
                    Ui.WaitFor(() => window.Vcs.WhyNotInteractiveRebase is null, "a rebase offered once the folder is trusted");
                    Ui.WaitFor(() => File.Exists(mark), "the filter to run once the folder is trusted");
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }

    /// <summary>What no empty value answers for keeps git from running, said of the repository; the person's own includes don't.</summary>
    [Fact]
    public async Task Git_does_not_run_by_settings_it_cannot_be_kept_from_until_the_folder_is_trusted()
    {
        foreach ((string key, string value, bool runs) in ((string, string, bool)[])
        [
            ("include.path", "nothing-there", false), ("includeIf.gitdir:nowhere.path", "nothing-there", false), ("gc.recentObjectsHook", "nothing-there", false),
            // A share, which git would sign in to for the file as it starts: here this machine's own.
            ("core.excludesFile", "//127.0.0.1/none/x", false), ("core.excludesFile", "nothing-there", true), ("branch.main.description", "nothing-there", true),
        ])
        {
            string tree = await NewAsync();
            await TestGit.RunAsync(tree, "config", key, value);
            using (WorkspaceTrust.Ask(tree))
            {
                GitLookup found = await Git.OpenAsync(tree, TestContext.Current.CancellationToken);
                Assert.True((found.Tree is not null, found.Refused is null) == (runs, runs), $"With {key} of the repository's own git {(found.Tree is null ? "did not run" : "ran")}: {found.Refused}");
                Assert.True(runs || found.Refused == WorkspaceTrust.Untrusted, $"What {key} keeps git from is not said to wait for trust: {found.Refused}");
            }
            Assert.NotNull((await Git.OpenAsync(tree, TestContext.Current.CancellationToken)).Tree);
        }
    }

    /// <summary>Git's words for a file with no filter are names a driver may have as well: a file stored through it is told.</summary>
    [Fact]
    public async Task A_filter_named_as_git_says_that_there_is_none_is_a_filter()
    {
        string tree = await NewAsync();
        await TestGit.RunAsync(tree, "config", "filter.set.clean", "cat");
        File.WriteAllText(Path.Combine(tree, ".git", "info", "attributes"), "* filter=set\n");
        File.WriteAllText(Path.Combine(tree, "a.txt"), "two\n");
        using IDisposable asked = WorkspaceTrust.Ask(tree);
        Assert.Equal("set", Assert.Single((await (await UntrustedGitTests.OpenAsync(tree)).StatusAsync()).Changes).Filter);
    }

    [Fact]
    public async Task Git_moves_between_branches_and_commits_in_a_folder_not_trusted_but_for_a_rebase()
    {
        string tree = await NewAsync();
        await BranchAsync(tree, "other", "b.txt");
        await BranchAsync(tree, "third", "c.txt");
        await CommitAsync(tree, "d.txt");
        using IDisposable asked = WorkspaceTrust.Ask(tree);
        Git git = await UntrustedGitTests.OpenAsync(tree);
        string first = (await TestGit.RunAsync(tree, "rev-parse", "HEAD~1")).Trim(), third = (await TestGit.RunAsync(tree, "rev-parse", "third")).Trim();
        await DoneAsync("a merge", git.MergeAsync("other"));
        await DoneAsync("a cherry-pick", git.CherryPickAsync(third));
        await DoneAsync("a revert", git.RevertAsync((await TestGit.RunAsync(tree, "rev-parse", "HEAD")).Trim()));
        File.WriteAllText(Path.Combine(tree, "a.txt"), "changed\n");
        await DoneAsync("a stash", git.StashAsync("Set aside"));
        await DoneAsync("a checkout", git.CheckoutAsync("other"));
        await DoneAsync("an unstash", git.UnstashAsync((await git.StashesAsync())[0], pop: true));
        Assert.Equal("changed\n", File.ReadAllText(Path.Combine(tree, "a.txt")));
        await DoneAsync("a rollback", git.RollbackAsync((await git.StatusAsync()).Changes));
        await DoneAsync("a new branch", git.NewBranchAsync("new"));
        await DoneAsync("a new branch from a commit", git.NewBranchAtAsync("older", first));
        await DoneAsync("a checkout of a commit", git.CheckoutRevisionAsync(third));
        await DoneAsync("a reset", git.ResetAsync(first, ResetMode.Hard));
        await DoneAsync("a revert of the first commit", git.RevertAsync((await TestGit.RunAsync(tree, "rev-list", "--max-parents=0", "HEAD")).Trim()));
        Assert.False((await git.RebaseAsync("main")).Succeeded, "A rebase ran in a folder not trusted");

        static async Task DoneAsync(string what, Task<GitResult> run)
        {
            GitResult done = await run;
            Assert.True(done.Succeeded, $"In a folder not trusted, {what} failed: {done.Message}");
        }
    }

    private static async Task TakenAsync(Way way, string tree)
    {
        if ((await Git.OpenAsync(tree)).Tree is { } git)
        {
            await way.Reach(git);
        }
    }

    /// <summary>A repository made with a way to a program that marks that it ran in the folder beside it, and gives on what it reads.</summary>
    private static async Task<string> MadeAsync(Way way)
    {
        string tree = await NewAsync();
        string marks = Directory.CreateDirectory(tree + "-marks").FullName, program = Path.Combine(marks, "program.sh");
        File.WriteAllText(program, $"echo ran >> '{Path.Combine(marks, Ran).Replace('\\', '/')}'\nif [ -n \"$1\" ]; then cat \"$1\"; else cat; fi\n");
        await way.Make(tree, $"sh '{program.Replace('\\', '/')}'");
        return tree;
    }

    private static async Task<string> NewAsync()
    {
        string tree = Directory.CreateDirectory(Path.Combine(PathNames.Canonical(TestFolders.Create("untrusted-programs-")), "tree")).FullName;
        File.WriteAllText(Path.Combine(tree, "a.txt"), "one\n");
        await TestGit.InitAsync(tree);
        return tree;
    }

    /// <summary>Every file given a filter by its name's bytes, and one looking changed, so a status stores it to compare.</summary>
    private static void Filtered(string tree, ReadOnlySpan<byte> name)
    {
        Directory.CreateDirectory(Path.Combine(tree, ".git", "info"));
        Append(Path.Combine(tree, ".git", "info", "attributes"), [.. "* filter="u8, .. name, .. "\n"u8]);
        UntrustedGitTests.Touch(Path.Combine(tree, "a.txt"));
    }

    private static async Task ShellAsync(string folder, string command)
    {
        ChildResult done = await ChildProcesses.RunAsync(ChildProcesses.Command("sh", ["-c", command], folder));
        Assert.True(done.Succeeded, $"{command}: {done.Error}");
    }

    private static void Append(string file, ReadOnlySpan<byte> bytes)
    {
        using FileStream into = new(file, FileMode.Append);
        into.Write(bytes);
    }

    private static async Task CommitAsync(string tree, string file, string text = "one\n")
    {
        File.WriteAllText(Path.Combine(tree, file), text);
        await TestGit.RunAsync(tree, "add", file, ".");
        await TestGit.RunAsync(tree, "commit", "-q", "-m", file);
    }

    private static async Task BranchAsync(string tree, string branch, string file, string text = "one\n")
    {
        await TestGit.RunAsync(tree, "switch", "-q", "-c", branch);
        File.WriteAllText(Path.Combine(tree, file), text);
        await TestGit.RunAsync(tree, "add", file);
        await TestGit.RunAsync(tree, "commit", "-q", "-m", file);
        await TestGit.RunAsync(tree, "switch", "-q", "main");
    }

    /// <summary>A rebase stopped at a conflict, now resolved.</summary>
    private static async Task StoppedRebaseAsync(string tree)
    {
        await BranchAsync(tree, "other", "a.txt", "theirs\n");
        await CommitAsync(tree, "a.txt", "ours\n");
        ChildResult stopped = await ChildProcesses.RunAsync(ChildProcesses.Command("git", ["rebase", "other"], tree), answers: [1]);
        Assert.False(stopped.Succeeded, "The rebase to be stopped at a conflict went through");
        File.WriteAllText(Path.Combine(tree, "a.txt"), "both\n");
        await TestGit.RunAsync(tree, "add", "a.txt");
    }

    /// <summary>A repository in the tree with a filter of its own and a file looking changed, which the branch "planted" holds as a
    /// submodule and neither the index nor main does.</summary>
    private static async Task PlantedAsync(string tree, string program)
    {
        string sub = Directory.CreateDirectory(Path.Combine(tree, "sub")).FullName;
        File.WriteAllText(Path.Combine(sub, "a.txt"), "one\n");
        File.WriteAllText(Path.Combine(sub, "s.txt"), "one\n");
        await TestGit.InitAsync(sub);
        await TestGit.RunAsync(tree, "switch", "-q", "-c", "planted");
        await TestGit.RunAsync(tree, "-c", "advice.addEmbeddedRepo=false", "add", "sub");
        await TestGit.RunAsync(tree, "commit", "-q", "-m", "Planted");
        // Main, with the folder left as it lies.
        await TestGit.RunAsync(tree, "symbolic-ref", "HEAD", "refs/heads/main");
        await TestGit.RunAsync(tree, "read-tree", "HEAD");
        await TestGit.RunAsync(sub, "config", "filter.x.clean", program);
        Filtered(sub, "x"u8);
    }

    /// <summary>A stash whose files hold the planted repository as a submodule.</summary>
    private static async Task<string> StashedAsync(string tree)
    {
        string index = (await TestGit.RunAsync(tree, "commit-tree", "-p", "main", "-m", "index", "refs/heads/planted^{tree}")).Trim();
        return (await TestGit.RunAsync(tree, "commit-tree", "-p", "main", "-p", index, "-m", "Planted", "refs/heads/planted^{tree}")).Trim();
    }

    /// <summary>A git fitted as each of Passenger's is, for one that none of its calls runs.</summary>
    private static async Task FittedAsync(string tree, string[] arguments)
    {
        ProcessStartInfo start = ChildProcesses.Command("git", arguments, tree);
        if (WorkspaceTrust.Trusts(tree) || await UntrustedGit.FitAsync(start, "git", tree) is null)
        {
            await ChildProcesses.RunAsync(start, answers: [128]);
        }
    }
}
