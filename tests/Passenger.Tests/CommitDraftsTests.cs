using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>What is typed and chosen for a repository's next commit is that commit's alone (#4168, #4169): a commit takes what stood at its
/// press and leaves what was typed since, and each repository of the folder keeps its own message, Amend and boxes.</summary>
public sealed class CommitDraftsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("commit-drafts-"));
    private readonly string outside = PathNames.Canonical(TestFolders.Create("commit-drafts-beside-"));

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(outside);
    }

    [AvaloniaFact]
    public void A_commit_takes_what_stood_at_its_press_and_each_repository_keeps_what_is_typed_for_it()
    {
        Flow.StepApart<CommitDraftsTests>("a message typed while a commit runs stays and the history has the one committed",
            t => t.A_message_typed_while_a_commit_runs_stays_and_the_history_has_the_one_committed());
        Flow.StepApart<CommitDraftsTests>("another repository chosen while a commit runs keeps its own message and the commit is the first's",
            t => t.Another_repository_chosen_while_a_commit_runs_keeps_its_own_message_and_the_commit_is_the_firsts());
        Flow.StepApart<CommitDraftsTests>("a message typed while the push runs stays and Amend ticked then is of the commit made",
            t => t.A_message_typed_while_the_push_runs_stays_and_Amend_ticked_then_is_of_the_commit_made());
        Flow.StepApart<CommitDraftsTests>("a commit that fails keeps its repository's message whichever is shown",
            t => t.A_commit_that_fails_keeps_its_repositorys_message_whichever_is_shown());
        Flow.StepApart<CommitDraftsTests>("each repository keeps its message its Amend and its new files' boxes as another is looked at",
            t => t.Each_repository_keeps_its_message_its_Amend_and_its_new_files_boxes_as_another_is_looked_at());
        Flow.StepApart<CommitDraftsTests>("the message Amend gave follows a commit made elsewhere",
            t => t.The_message_Amend_gave_follows_a_commit_made_elsewhere());
        Flow.StepApart<CommitDraftsTests>("Amend is of the commit it was ticked for and ends as another branch is checked out",
            t => t.Amend_is_of_the_commit_it_was_ticked_for_and_ends_as_another_branch_is_checked_out());
    }

    private void A_message_typed_while_a_commit_runs_stays_and_the_history_has_the_one_committed()
    {
        string one = Repository("one");
        string go = Held(one, "pre-commit");
        (MainWindow window, CommitView view) = Opened(1);
        view.Message = "First written";
        Task<bool> made = view.CommitAsync(push: false);
        Ui.PumpUntil(() => window.Vcs.IsBusy, "the commit under way");
        view.Message = "Typed meanwhile";
        File.WriteAllText(go, string.Empty);
        Assert.True(Ui.Await(made, "the commit"), $"The commit was refused: {window.Status}");
        Assert.Equal("First written", Last(one));
        Assert.True(view.Message == "Typed meanwhile", $"What was typed while the commit ran was replaced by '{view.Message}'");
        Assert.Equal(["First written"], window.Session.CommitMessages.Of(one));
        window.Close();
    }

    private void Another_repository_chosen_while_a_commit_runs_keeps_its_own_message_and_the_commit_is_the_firsts()
    {
        string one = Repository("one"), two = Repository("two");
        string go = Held(one, "pre-commit");
        (MainWindow window, CommitView view) = Opened(2);
        Show(window, one);
        view.Message = "For one";
        view.Amend = false;
        Task<bool> made = view.CommitAsync(push: false);
        Ui.PumpUntil(() => Git(window, one).IsBusy, "the commit under way");
        Show(window, two);
        Assert.Equal(string.Empty, view.Message);
        view.Message = "For two";
        File.WriteAllText(go, string.Empty);
        Assert.True(Ui.Await(made, "the commit"), $"The commit was refused: {window.Status}");
        Assert.Equal("For one", Last(one));
        Assert.Equal("First", Last(two));
        Assert.True(view.Message == "For two", $"The message typed for the other repository became '{view.Message}'");
        Assert.Equal(["For one"], window.Session.CommitMessages.Of(one));
        Assert.Empty(window.Session.CommitMessages.Of(two));
        Show(window, one);
        Assert.True(view.Message.Length == 0, $"The message committed stands in its repository's box still: '{view.Message}'");
        window.Close();
    }

    private void A_message_typed_while_the_push_runs_stays_and_Amend_ticked_then_is_of_the_commit_made()
    {
        string one = Repository("one");
        string remote = Path.Combine(outside, "remote.git");
        TestGit.Run(outside, "init", "-q", "--bare", "-b", "main", remote);
        TestGit.Run(one, "remote", "add", "origin", remote);
        TestGit.Run(one, "push", "-q", "-u", "origin", "main");
        string go = Held(remote, "pre-receive", bare: true);
        (MainWindow window, CommitView view) = Opened(1);
        view.Message = "Pushed slowly";
        Task<bool> made = view.CommitAsync(push: true);
        Ui.PumpUntil(() => Last(one) == "Pushed slowly" && view.Message.Length == 0, "the box emptied as the commit is made, its push still to end");
        Assert.False(made.IsCompleted, "The push ended before its remote answered, so this shows nothing");
        view.Amend = true;
        Ui.PumpUntil(() => view.Message.Length > 0, "the last commit's message for Amend");
        Assert.Equal("Pushed slowly", view.Message);
        File.WriteAllText(go, string.Empty);
        Ui.Await(made, "the push");
        Assert.True(view.Amend && view.Message == "Pushed slowly", $"The push's end left Amend {view.Amend} and the message '{view.Message}'");
        view.Amend = false;
        Assert.True(view.Message.Length == 0, "Amend unticked left its message");
        window.Close();
    }

    private void A_commit_that_fails_keeps_its_repositorys_message_whichever_is_shown()
    {
        string one = Repository("one"), two = Repository("two");
        string go = Held(one, "pre-commit", ends: 1);
        (MainWindow window, CommitView view) = Opened(2);
        Show(window, one);
        view.Message = "Refused by its hook";
        Task<bool> made = view.CommitAsync(push: false);
        Ui.PumpUntil(() => Git(window, one).IsBusy, "the commit under way");
        Show(window, two);
        File.WriteAllText(go, string.Empty);
        Assert.False(Ui.Await(made, "the commit the hook refuses"), "The hook refused the commit and it was made");
        Assert.Equal(string.Empty, view.Message);
        Show(window, one);
        Assert.Equal("Refused by its hook", view.Message);
        Assert.Empty(window.Session.CommitMessages.Of(one));
        window.Close();
    }

    private void Each_repository_keeps_its_message_its_Amend_and_its_new_files_boxes_as_another_is_looked_at()
    {
        string one = Repository("one"), two = Repository("two");
        (MainWindow window, CommitView view) = Opened(2);
        Show(window, two);
        view.Message = "For two";
        Show(window, one);
        Row(view, "New.cs").IsChosen = true;
        Row(view, "Order.cs").IsChosen = false;
        view.Amend = true;
        Ui.WaitFor(() => view.Message == "First", "the last commit's message for Amend");

        Show(window, two);
        Assert.True(!view.Amend && view.Message == "For two", $"The other repository's tab shows Amend {view.Amend} and '{view.Message}', so its last commit would be amended with this one's message");
        Assert.False(Row(view, "New.cs").IsChosen, "A new file of the other repository is ticked as one of the first's was");
        Show(window, one);
        Assert.True(view.Amend && view.Message == "First", $"The first repository's Amend came back {view.Amend} with '{view.Message}'");
        Assert.True(Row(view, "New.cs").IsChosen && !Row(view, "Order.cs").IsChosen, "The first repository's boxes were forgotten as the other was looked at");
        view.Amend = false;
        Assert.Equal(string.Empty, view.Message);
        window.Close();
    }

    private void The_message_Amend_gave_follows_a_commit_made_elsewhere()
    {
        string one = Repository("one"), two = Repository("two");
        (MainWindow window, CommitView view) = Opened(2);
        Show(window, one);
        view.Amend = true;
        Ui.WaitFor(() => view.Message == "First", "the last commit's message for Amend");
        TestGit.Run(one, "commit", "-q", "--allow-empty", "-m", "An agent's");
        Ui.Await(Git(window, one).RefreshAsync(), "the status read again");
        Ui.WaitFor(() => view.Message == "An agent's", () => $"the message of the commit Amend would change now, where the box has '{view.Message}'");

        Show(window, two);
        TestGit.Run(one, "commit", "-q", "--allow-empty", "-m", "Another");
        Show(window, one);
        Ui.WaitFor(() => view.Amend && view.Message == "Another", () => $"the message of a commit made while the other tab was shown, where the box has '{view.Message}'");
        view.Message = "Mine";
        TestGit.Run(one, "commit", "-q", "--allow-empty", "-m", "One more");
        Ui.Await(Git(window, one).RefreshAsync(), "the status read again");
        Ui.Settle();
        Assert.Equal("Mine", view.Message);
        window.Close();
    }

    /// <summary>Amend ticked, then another branch checked out: the box is unticked and what was typed before it comes back, or
    /// what was typed over its message stays; so it is with its repository's tab not shown, and from one commit to another
    /// with no branch. A branch made at the same commit leaves it (#4255).</summary>
    private void Amend_is_of_the_commit_it_was_ticked_for_and_ends_as_another_branch_is_checked_out()
    {
        string one = Repository("one"), two = Repository("two");
        string main = TestGit.Run(one, "branch", "--show-current").Trim();
        TestGit.Run(one, "checkout", "-q", "-b", "other");
        TestGit.Run(one, "commit", "-q", "--allow-empty", "-m", "Of the other");
        TestGit.Run(one, "checkout", "-q", main);
        (MainWindow window, CommitView view) = Opened(2);
        Show(window, one);
        Tick("First");
        Moved("checkout", "-q", "-b", "same");
        Assert.True(view.Amend && view.Message == "First", "A branch made at the commit unticked Amend, which is of that commit still");
        Moved("checkout", "-q", "other");
        Ui.WaitFor(() => !view.Amend && view.Message.Length == 0, () => $"Amend unticked on the other branch, where it is {view.Amend} with '{view.Message}'");

        Tick("Of the other");
        view.Message = "Mine";
        Moved("checkout", "-q", main);
        Ui.WaitFor(() => !view.Amend && view.Message == "Mine", () => $"Amend unticked and what was typed kept, where it is {view.Amend} with '{view.Message}'");
        view.Message = string.Empty;

        Tick("First");
        Show(window, two);
        Moved("checkout", "-q", "other");
        Show(window, one);
        Ui.WaitFor(() => !view.Amend && view.Message.Length == 0, () => $"Amend unticked as its tab is shown again, where it is {view.Amend} with '{view.Message}'");

        Moved("checkout", "-q", "--detach");
        Tick("Of the other");
        Moved("checkout", "-q", "--detach", main);
        Ui.WaitFor(() => !view.Amend, "Amend unticked as another commit is checked out with no branch");
        window.Close();

        void Tick(string message)
        {
            view.Amend = true;
            Ui.WaitFor(() => view.Message == message, () => $"the last commit's message for Amend, where the box has '{view.Message}'");
        }

        void Moved(params string[] git)
        {
            TestGit.Run(one, git);
            Ui.Await(Git(window, one).RefreshAsync(), "the status read again");
            Ui.Settle();
        }
    }

    /// <summary>A repository with a first commit, a changed file and a new one.</summary>
    private string Repository(string name)
    {
        string made = Path.Combine(folder, name);
        TestFolders.Write(made, "Order.cs", "class Order;\n");
        TestGit.Init(made);
        TestFolders.Write(made, "Order.cs", "class Order { }\n");
        TestFolders.Write(made, "New.cs", "class New;\n");
        return made;
    }

    /// <summary>Has a repository's hook wait for a file, whose path this is, before it ends with <paramref name="ends"/>.</summary>
    private string Held(string repository, string name, int ends = 0, bool bare = false)
    {
        string go = Path.Combine(outside, $"{Path.GetFileName(repository)}-{name}");
        string hook = Path.Combine(repository, bare ? "hooks" : Path.Combine(".git", "hooks"), name);
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        // Git runs a hook in the repository's top folder, so the path from there is the hook's on every system.
        string wait = Path.GetRelativePath(repository, go).Replace('\\', '/');
        File.WriteAllText(hook, $"#!/bin/sh\ni=0\nwhile [ ! -f '{wait}' ] && [ $i -lt 600 ]; do sleep 0.1; i=$((i + 1)); done\nexit {ends}\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return go;
    }

    private (MainWindow Window, CommitView View) Opened(int repositories)
    {
        MainWindow window = Ui.OpenFolder(repositories == 1 ? Path.Combine(folder, "one") : folder, languageServer: false);
        Ui.WaitFor(() => window.Session.Repositories.Count == repositories && window.Session.Repositories.All(r => r.Changes.Count == 2),
            () => $"{repositories} repositories found with their changes, where {window.Session.Repositories.Count} are");
        window.Perform(AppActions.ShowCommit);
        Ui.Settle();
        return (window, window.CommitView);
    }

    private static VcsController Git(MainWindow window, string repository) => window.Session.VcsFor(Path.Combine(repository, "Order.cs"));

    /// <summary>A repository's tab chosen, its files listed.</summary>
    private static void Show(MainWindow window, string repository)
    {
        window.CommitView.Bind(Git(window, repository));
        Ui.PumpUntil(() => window.CommitView.Vcs == Git(window, repository), $"{Path.GetFileName(repository)}'s tab");
    }

    private static CommitRow Row(CommitView view, string name) => view.Rows.OfType<CommitRow>().Single(r => r.Change.Name == name);

    private static string Last(string repository) => TestGit.Run(repository, "log", "-1", "--format=%s").Trim();
}
