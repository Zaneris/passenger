using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Tests;

/// <summary>A read of git that failed is never taken for an answer (#3508): a method of Passenger.Vcs that runs git and
/// answers with anything but how git ended asks through the one way (GitAnswers.cs, <c>Sure</c>), or stands here with why a
/// failure read as "none" does no harm.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class GitAnswersRulesTests
{
    /// <summary>What runs git and gives how it ended.</summary>
    private static readonly string[] Runners = ["RunAsync", "OnFilesAsync", "OutputOfAsync", "BytesAsync", "RunSignedAsync"];

    private const string Throws = "a failure of git's is thrown, or answered with its words";
    private const string Unknown = "null says git could not tell, and what asks refuses or says so";
    private const string Shown = "it only shows: nothing is changed by an answer of none";
    private const string Tried = "it only foretells what git's own command then refuses or stops at";
    private const string Themes = "a theme's older copies, read to draw with: one that did not read is passed over or said with why, and nothing of the person's is changed by it";
    private const string Asked = "none is its answer only once something read says so (no commit yet, no such setting, a detached HEAD), else it throws";

    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        ["Git.cs: OpenAsync"] = Throws,
        ["Git.cs: StatusAsync"] = Throws,
        ["Git.cs: PrivateIndexAsync"] = Throws,
        ["GitWorktrees.cs: ListedAsync"] = Throws,
        ["GitSigning.cs: SigningAsync"] = Shown,
        ["Git.cs: DifferingAsync"] = Unknown,
        ["Git.cs: FilesOfAsync"] = Unknown,
        ["Git.cs: StashedAsync"] = Unknown,
        ["Git.cs: BlameAsync"] = Asked,
        ["Git.cs: DriversAsync"] = Unknown,
        ["Git.cs: LogDepthAsync"] = Unknown,
        ["Git.cs: DivergenceAsync"] = Unknown,
        ["GitIgnores.cs: IgnoreReadingAsync"] = Unknown,
        ["GitIgnores.cs: DecidingAsync"] = Unknown,
        ["GitIgnores.cs: IgnoredAsync"] = Throws,
        ["GitWorktrees.cs: WorktreeChangesAsync"] = Unknown,
        ["GitRebasing.cs: TwinAsync"] = Unknown,
        ["GitRebasing.cs: ConflictsAheadAsync"] = Tried,
        ["GitRebasing.cs: ReplayedAsync"] = Tried,
        ["GitRebasing.cs: OwnFilesAsync"] = Tried,
        ["Git.cs: TriedAsync"] = Tried,
        ["Git.cs: ParentOrEmptyAsync"] = Tried,
        ["Git.cs: MergeBaseAsync"] = Tried,
        ["Git.cs: BranchesNamedAsync"] = Tried,
        ["Git.cs: BreaksStoredAlikeAsync"] = "none says a file's separators are not known to be stored alike, which says their change",
        ["Git.cs: ComposedAsync"] = "a name looked for in a tree or the index asks it through the one way",
        ["Git.cs: StoredAsync"] = "a file its one git did not give is asked for through the one way",
        ["Git.cs: FilterAsync"] = "a file its batch did not give is read on its own through the one way",
        ["Git.cs: BytesAsync"] = "what it reads is a blob git has, and none refuses what asked",
        ["Git.cs: CommitOfAsync"] = "null says git finds no commit it can read by that name, which its own command then refuses, or the rebase says",
        ["Git.cs: HeadAsync"] = Asked,
        ["Git.cs: BranchAsync"] = Asked,
        ["Git.cs: UpstreamAsync"] = "before the first commit alone, where there is nothing yet to push or update",
        ["Git.cs: UpdatePlanAsync"] = Asked,
        ["Git.cs: LastMessageAsync"] = Asked,
        ["GitRebasing.cs: RebasePlanAsync"] = Throws,
        ["GitRebasing.cs: PersonsCommitAsync"] = Shown,
        ["Git.cs: UntrackedFoldersAsync"] = Shown,
        ["Git.cs: LeftOutUnderAsync"] = Shown,
        ["Git.cs: BinaryBlobsAsync"] = Shown,
        ["Git.cs: NameAsync"] = Shown,
        ["Git.cs: RefsAsync"] = Shown,
        ["Git.cs: LogAsync"] = Asked,
        ["Git.cs: CommitNamedAsync"] = Shown,
        ["Git.cs: HistoriesAsync"] = Asked,
        ["Git.cs: LostMovesAsync"] = Shown,
        ["Git.cs: IsMergedAsync"] = "a commit not known to be on the head is cherry-picked, which git finds empty",
        ["Git.cs: OnHeadAsync"] = Shown,
        ["Git.cs: AsStoredAsync"] = Shown,
        ["GitIgnores.cs: IgnoringAsync"] = Shown,
        ["GitTags.cs: RemoteTagsAsync"] = Shown,
        ["GitHistories.cs: FetchHistoryAsync"] = Themes,
        ["GitHistories.cs: CheckoutOfAsync"] = Themes,
        ["GitHistories.cs: CommitOfAsync"] = Themes,
        ["GitHistories.cs: ChangesOfAsync"] = Themes,
        ["GitHistories.cs: CopyAtAsync"] = Themes,
        ["GitHistories.cs: CommittedAsync"] = Themes,
        ["GitHistories.cs: TakenAsync"] = Themes,
        ["GitHistories.cs: TakeAsync"] = Themes,
        ["GitRemotes.cs: RemoteUrlsAsync"] = Asked,
        ["GitRemotes.cs: PushPreviewAsync"] = Throws,
        ["GitRepositories.cs: IsSubmoduleAsync"] = Shown,
        ["GitSignatures.cs: SignaturesAsync"] = Shown,
        ["GitSignatures.cs: HasAllowedSignersAsync"] = Shown,
        ["GitSigning.cs: PushHostAsync"] = Shown,
        ["GitLines.cs: CountLinesAsync"] = Throws,
        ["GitSubmodules.cs: SubmodulesAsync"] = Shown,
        ["GitSubmodules.cs: SubmoduleMoveAsync"] = Shown,
        ["GitTags.cs: TagOfAsync"] = Shown,
        ["GitTags.cs: CommitAtAsync"] = Shown,
    };

    [Fact]
    public void No_read_of_git_takes_a_failure_for_an_answer_but_those_that_say_why_they_may()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        SortedSet<string> found = new(StringComparer.Ordinal);
        foreach ((string relative, string file) in SourceFiles.CSharp())
        {
            if (!relative.StartsWith("src/Passenger.Vcs/", StringComparison.Ordinal) || relative.EndsWith("/GitAnswers.cs", StringComparison.Ordinal))
            {
                continue;
            }
            foreach (MethodDeclarationSyntax method in CSharpSyntaxTree.ParseText(File.ReadAllText(file), cancellationToken: cancel).GetRoot(cancel)
                .DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                string answers = method.ReturnType.ToString();
                if (!answers.Contains("GitResult", StringComparison.Ordinal) && !answers.Contains("GitOutput", StringComparison.Ordinal)
                    && method.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(Unsure))
                {
                    found.Add($"{Path.GetFileName(file)}: {method.Identifier.ValueText}");
                }
            }
        }
        string[] unsaid = [.. found.Where(f => !Allowed.ContainsKey(f))];
        Assert.True(unsaid.Length == 0, "These read git and answer with none where git failed, which what asks takes for \"not there\". "
            + "\"Not there\" comes only from something read whole that lacks it, never from an exit code or git's \"missing\". "
            + $"Ask through Git's one way (GitAnswers.cs: Sure, EntryAtAsync), or say here why none does no harm:\n{string.Join('\n', unsaid)}");
        string[] gone = [.. Allowed.Keys.Where(k => !found.Contains(k))];
        Assert.True(gone.Length == 0, $"These read git so no more, so they need no reason here:\n{string.Join('\n', gone)}");
    }

    /// <summary>A call that runs git, outside <c>Sure(…)</c>.</summary>
    private static bool Unsure(InvocationExpressionSyntax call) => Runners.Contains(NameOf(call))
        && !(call.Parent is AwaitExpressionSyntax { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax outer } } && NameOf(outer) == "Sure");

    private static string NameOf(InvocationExpressionSyntax call) => call.Expression switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText,
        // Another class's run of a program is not git's.
        _ => string.Empty,
    };
}
