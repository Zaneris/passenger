using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The questions Passenger asks of its own accord, over a new person's sessions of edits, saves, commits and a
/// reformat: none at a first save or commit, one at the first Reformat Code of a C# file, over the editors; said no to or
/// left unanswered, not asked again, in that window or the next; one gone with its window before anyone read it asked at
/// its next moment; one at a time; and none asked whose setting is on or decided by the file's .editorconfig or the
/// repository's own settings.</summary>
public sealed class FirstTimeQuestionsTests : IDisposable
{
    private const string Messy = "class Shop\n{\n      int count;\n}\n";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("first-questions-"));
    private readonly string state = PathNames.Canonical(TestFolders.Create("first-questions-state-"));

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(state);
    }

    [AvaloniaFact]
    public void A_question_comes_at_its_moment_over_what_it_is_about_and_never_again()
    {
        Shop();
        MainWindow window = Open();
        window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, "// saved\n")]);
        Ui.Run(window, AppActions.Save);
        Ui.WaitFor(() => !window.EditorArea.Active!.IsModified, "Shop.cs saved");
        Commit(window, "A first commit");
        Assert.True(UnpromptedQuestion.Showing is null, $"A first save or commit was asked about: {Said(window)}");

        // Its window closed under it before anyone could read it, so it was not asked.
        QuestionPlace asked = Reformatted(window);
        Assert.Same(window.EditorArea.CodeEditor, window.FocusManager?.GetFocusedElement());
        Assert.True(asked.IsInSight && asked.Settings.IsVisible, "The question stands nowhere the person sees, or without the way to its page");
        UnpromptedQuestion.Showing!.HoldUnread();
        window.Close();
        Ui.Settle();
        Assert.Null(UnpromptedQuestion.Showing);

        MainWindow next = Open();
        QuestionPlace again = Reformatted(next);
        // Another's moment meanwhile passes without a word.
        Assert.False(next.Questions.WouldAsk(Declared.RunWithHotReload), "A second question would be asked beside the one showing");
        AppSettings before = next.Settings;
        Ui.Click(again.No);
        Ui.Settle();
        Words place = SettingsDialog.PlaceOf(SettingsDialog.SavingPage);
        Assert.Equal(((string?)null, SettingsWords.QuestionLeft(place).Shown, (string?)SettingsWords.OpenPage(place).Shown), (again.Asked, next.Status!, next.StatusPlace?.Name.Shown));
        Assert.True(next.Questions.WasAsked(Declared.SaveFormatting) && next.Settings == before, "A question said no to was not kept as asked, or changed what it asked about");
        Reformat(next);
        Assert.Null(next.Questions.Showing(Declared.SaveFormatting));
        next.Close();

        MainWindow last = Open();
        Reformat(last);
        Assert.Null(last.Questions.Showing(Declared.SaveFormatting));
        last.Close();
    }

    [AvaloniaFact]
    public void A_question_left_standing_counts_as_asked_and_a_yes_turns_its_setting_on()
    {
        Shop();
        MainWindow window = Open();
        QuestionPlace asked = Reformatted(window);
        Ui.WaitFor(() => window.Questions.WasAsked(Declared.SaveFormatting), "a question left standing to count as asked");
        Assert.NotNull(asked.Asked);
        Ui.Click(asked.Yes);
        Assert.True(window.Settings.ReformatOnSave && asked.Asked is null, "Yes did not turn on what was asked, or left the question standing");
        window.ApplySettings(new AppSettings());
        window.Close();
    }

    /// <summary>What a file's .editorconfig or the repository's own settings set is not the person's to turn on there.</summary>
    [AvaloniaFact]
    public void A_question_something_else_decides_is_not_asked()
    {
        Shop();
        Directory.CreateDirectory(Path.Combine(folder, PassengerFolder.Name));
        string settings = Path.Combine(folder, PassengerFolder.Name, RepositorySettings.FileName);
        File.WriteAllText(settings, "{ \"reformatOnSave\": false }\n");
        MainWindow window = Open();
        Reformat(window);
        Assert.True(window.Questions.Showing(Declared.SaveFormatting) is null && !window.Questions.WasAsked(Declared.SaveFormatting),
            "A question the repository's own settings decide was asked, or kept as asked");
        window.Close();

        File.Delete(settings);
        MainWindow next = Open();
        next.ApplySettings(next.Settings with { ReformatOnSave = true });
        Reformat(next);
        Assert.Null(next.Questions.Showing(Declared.SaveFormatting));
        next.ApplySettings(new AppSettings());
        next.Close();
    }

    /// <summary>A window keeping no state (an agent's own Passenger, a screenshot) takes the person's answers as they are and
    /// writes nothing where they are, whether they read or not, in the state folder and in the folder's .passenger; an answer
    /// given there is that window's alone.</summary>
    [AvaloniaFact]
    public void A_window_keeping_no_state_reads_the_answers_and_writes_nothing_beside_them() => Cases.Each<(string Name, bool InFolder, bool Reads)>(
        [
            ("answers that read, in the state folder", false, true),
            ("answers that do not read, in the state folder", false, false),
            ("answers that read, in the folder's .passenger", true, true),
            ("answers that do not read, in the folder's .passenger", true, false),
        ],
        row =>
        {
            using FirstTimeQuestionsTests own = new();
            own.Reads_alone(row.InFolder, row.Reads);
        }, row => row.Name);

    private void Reads_alone(bool inFolder, bool reads)
    {
        Shop();
        using IDisposable? persons = inFolder ? StateStore.TakeAsPersons(state) : null;
        string place = inFolder ? PassengerFolder.DocumentsOf(folder, folder) : ProjectState.FolderOf(state, folder);
        Directory.CreateDirectory(place);
        Directory.CreateDirectory(Path.Combine(folder, PassengerFolder.Name));
        string answers = reads ? "{ \"version\": 1, \"answers\": { \"continuousTesting\": true } }\n" : "{ broken";
        File.WriteAllText(Path.Combine(place, ProjectState.FirstTimeAnswersFile), answers);
        File.WriteAllText(Path.Combine(state, ProjectState.FirstTimeAnswersFile), answers);
        File.WriteAllText(Path.Combine(folder, PassengerFolder.Name, RepositorySettings.FileName), reads ? "{ \"reformatOnSave\": true }\n" : "{ broken");
        string[] before = Kept();

        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        Assert.True(window.Questions.IsOn(Declared.ContinuousTesting) == reads, $"The answer kept, {answers.Trim()}, was taken as {window.Questions.IsOn(Declared.ContinuousTesting)}");
        window.Questions.Set(Declared.ContinuousTesting, !reads);
        Assert.True(window.Questions.IsOn(Declared.ContinuousTesting) == !reads, "An answer given in the window did not hold there");
        window.Close();
        Ui.Settle();
        StateStore.LandWaiting();
        Assert.Equal(before, Kept());

        // Every file of the state and of the .passenger but what any window keeps: Local History and the logs.
        string[] Kept() => [.. new[] { state, Path.Combine(folder, PassengerFolder.Name) }.SelectMany(top => Directory.EnumerateFiles(top, "*", SearchOption.AllDirectories))
            .Where(f => !f.Contains("localHistory", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}logs{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(f => $"{f}: {File.ReadAllText(f)}")];
    }

    private void Shop()
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Messy);
        File.WriteAllText(Path.Combine(folder, "Shop.csproj"), TestProjects.Library());
        File.WriteAllText(Path.Combine(folder, ".gitignore"), "bin/\nobj/\n");
        TestGit.Init(folder);
    }

    /// <summary>A window the person sees on the folder, its state kept between windows, Shop.cs open in it with the keys.</summary>
    private MainWindow Open()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state, Unseen = false };
        window.Show();
        window.KeepLayout();
        window.ApplySettings(window.Settings with { OfferAgents = false });
        window.OpenFolder(folder);
        Ui.Settle();
        window.OpenFile(Path.Combine(folder, "Shop.cs"));
        Ui.Settle();
        window.EditorArea.CodeEditor.Focus();
        return window;
    }

    private static string? Said(MainWindow window) => Declared.Questions.Select(q => window.Questions.Showing(q)?.Asked).FirstOrDefault(said => said is not null);

    private static QuestionPlace Reformatted(MainWindow window)
    {
        Reformat(window);
        return window.Questions.Showing(Declared.SaveFormatting) ?? throw new Xunit.Sdk.XunitException($"The first Reformat Code of a C# file asked nothing; the status bar says \"{window.Status}\"");
    }

    /// <summary>Shop.cs written out of shape, then Reformat Code on the whole of it.</summary>
    private static void Reformat(MainWindow window)
    {
        TextDocument text = window.EditorArea.Active!.Text;
        window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, text.Snapshot.Length, Messy)]);
        Ui.WaitFor(() => window.Actions.WhyNot(AppActions.Reformat, window.Actions.Context()) is null, () => $"the language server to lay out Shop.cs: {window.Actions.WhyNot(AppActions.Reformat, window.Actions.Context())}");
        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.Reformat) is null && !text.Snapshot.ToString().Contains("      int count", StringComparison.Ordinal),
            () => $"Shop.cs laid out by Reformat Code, where the status bar says \"{window.Status}\"");
        Ui.Settle();
    }

    /// <summary>Shop.cs's change committed by the Commit window's button, git signing nothing.</summary>
    private void Commit(MainWindow window, string message)
    {
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        window.Perform(AppActions.CommitRefresh);
        Ui.Landed(() => commit.Chosen.Count > 0, "Shop.cs's change listed");
        commit.Message = message;
        Ui.ClickButton(commit, "Commit");
        Ui.Landed(() => TestGit.Run(folder, "log", "-1", "--format=%s").Trim() == message, $"the commit \"{message}\", where the status bar says \"{window.Status}\"");
        window.EditorArea.CodeEditor.Focus();
    }
}
