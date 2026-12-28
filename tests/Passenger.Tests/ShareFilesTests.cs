using System.Collections.Concurrent;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Files on another machine's share opened by hand and saved, their host slow or away (#3542): a folder of this
/// machine's is taken for the share, or for a drive mapped to one, and what answers in its host's place keeps who asks
/// waiting until the test lets it. The window goes on working meanwhile, so each step types and opens in it as it waits.</summary>
public sealed class ShareFilesTests : IDisposable
{
    private const string Mine = "class Mine\n{\n    int one;\n}\n";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("share-folder-"));
    private readonly string state = TestFolders.Create("share-state-");
    private readonly string share = PathNames.Canonical(TestFolders.Create("share-host-"));
    private readonly ConcurrentQueue<(string Path, bool OnWindow)> asked = [];
    private readonly ManualResetEventSlim answers = new();
    private volatile bool away;

    /// <summary>Whether the steps' files lie on a drive mapped to the share, whose paths say nothing of it.</summary>
    private static bool mapped;

    public ShareFilesTests()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One;\n");
        File.WriteAllText(MinePath, Mine);
        File.WriteAllText(OtherPath, "class Other;\n");
        FoundPaths.StandInShare = mapped ? null : share;
        RemoteVolumes.StandIn = mapped ? share : null;
        ShareFiles.StandIn = path =>
        {
            asked.Enqueue((path, Avalonia.Threading.Dispatcher.UIThread.CheckAccess()));
            answers.Wait(TestContext.Current.CancellationToken);
            return away ? ShareAnswer.Unreached : File.Exists(path) ? ShareAnswer.There : ShareAnswer.Gone;
        };
    }

    public void Dispose()
    {
        answers.Set();
        ShareFiles.StandIn = null;
        FoundPaths.StandInShare = null;
        RemoteVolumes.StandIn = null;
        TestFolders.Delete(state);
        TestFolders.Delete(folder);
        TestFolders.Delete(share);
        answers.Dispose();
    }

    private string MinePath => Path.Combine(share, "Mine.cs");

    private string OtherPath => Path.Combine(share, "Other.cs");

    [AvaloniaFact]
    public void A_file_on_a_share_is_opened_and_saved_with_the_window_working_whatever_its_host_does() => Steps();

    [AvaloniaFact]
    public void A_file_on_a_drive_mapped_to_a_share_is_opened_and_saved_as_one_on_the_share()
    {
        mapped = true;
        try
        {
            Steps();
        }
        finally
        {
            mapped = false;
        }
    }

    private static void Steps()
    {
        Flow.StepApart<ShareFilesTests>("a host that is there has its file open at once as any others", t => t.A_host_that_is_there_has_its_file_open_at_once_as_any_others());
        Flow.StepApart<ShareFilesTests>("a file asked for comes in front at its place once the host answers, asked for once however often it is opened", t => t.A_file_asked_for_comes_in_front_at_its_place_once_the_host_answers_asked_for_once_however_often_it_is_opened());
        Flow.StepApart<ShareFilesTests>("a file that comes late stands behind what the person went on typing in", t => t.A_file_that_comes_late_stands_behind_what_the_person_went_on_typing_in());
        Flow.StepApart<ShareFilesTests>("a host that does not answer is said by name once for all the files asked of it", t => t.A_host_that_does_not_answer_is_said_by_name_once_for_all_the_files_asked_of_it());
        Flow.StepApart<ShareFilesTests>("Esc and Stop give up the wait and a window closed while it waits closes at once", t => t.Esc_and_Stop_give_up_the_wait_and_a_window_closed_while_it_waits_closes_at_once());
        Flow.StepApart<ShareFilesTests>("Back and Reopen Closed Tab bring a shares file back without asking its host on the windows thread", t => t.Back_and_Reopen_Closed_Tab_bring_a_shares_file_back_without_asking_its_host_on_the_windows_thread());
        Flow.StepApart<ShareFilesTests>("a save lands as the host answers, and one whose host is away leaves the text unsaved naming the share", t => t.A_save_lands_as_the_host_answers_and_one_whose_host_is_away_leaves_the_text_unsaved_naming_the_share());
        Flow.StepApart<ShareFilesTests>("a save over what another program wrote on the share asks which to keep", t => t.A_save_over_what_another_program_wrote_on_the_share_asks_which_to_keep());
        Flow.StepApart<ShareFilesTests>("a tab closed with its save under way comes back with its text where the host is away", t => t.A_tab_closed_with_its_save_under_way_comes_back_with_its_text_where_the_host_is_away());
        Flow.StepApart<ShareFilesTests>("a window closed with a save under way closes at once and the next start offers the text no host took", t => t.A_window_closed_with_a_save_under_way_closes_at_once_and_the_next_start_offers_the_text_no_host_took());
    }

    private MainWindow Opened()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
        window.OpenFile(Path.Combine(folder, "One.cs"));
        window.EditorArea.CodeEditor.Focus();
        Ui.Settle();
        return window;
    }

    private string Waiting => EditorWords.WaitingForShare(share).Shown;

    private void Came(MainWindow window, string name) =>
        Ui.WaitFor(() => window.EditorArea.Documents.Any(d => d.Name == name), () => $"{name} to come from the share ({window.Status}): {string.Join(", ", window.EditorArea.Documents.Select(d => d.Name))}");

    private void NeverOnTheWindow() => Assert.DoesNotContain(asked, a => a.OnWindow);

    private void A_host_that_is_there_has_its_file_open_at_once_as_any_others()
    {
        answers.Set();
        MainWindow window = Opened();
        Assert.Null(window.OpenFile(MinePath));
        Assert.Equal("Mine.cs", window.EditorArea.Active?.Name);
        window.NavigateTo(OtherPath, new TextPosition(0, 6));
        Assert.Equal(("Other.cs", new TextPosition(0, 6)), (window.EditorArea.Active?.Name, window.EditorArea.CodeEditor.CaretPosition));
        Assert.NotNull(window.OpenFile(Path.Combine(share, "Gone.cs")));
        NeverOnTheWindow();
        window.Close();
    }

    private void A_file_asked_for_comes_in_front_at_its_place_once_the_host_answers_asked_for_once_however_often_it_is_opened()
    {
        MainWindow window = Opened();
        Assert.NotNull(window.OpenFile(MinePath));
        window.NavigateTo(MinePath, new TextPosition(2, 8));
        Ui.WaitFor(() => window.Status == Waiting, () => $"the status bar to say which share it waits for: {window.Status}");
        Assert.Equal(["One.cs"], window.EditorArea.Documents.Select(d => d.Name));

        answers.Set();
        Came(window, "Mine.cs");
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Mine.cs", () => $"the file asked for in front, where {window.EditorArea.Active?.Name} is");
        Assert.Equal(new TextPosition(2, 8), window.EditorArea.CodeEditor.CaretPosition);
        Assert.Equal(Mine, window.EditorArea.Active!.Text.Snapshot.ToString());
        Assert.True(window.EditorArea.CodeEditor.IsFocused, "The file came without the keys, which nothing had taken meanwhile");
        Ui.WaitFor(() => window.Status != Waiting, "the status bar to stop saying it waits");
        Assert.Single(asked);
        NeverOnTheWindow();
        window.Close();
    }

    private void A_file_that_comes_late_stands_behind_what_the_person_went_on_typing_in()
    {
        MainWindow window = Opened();
        window.OpenFile(MinePath);
        Ui.WaitFor(() => window.Status == Waiting, () => $"the wait to be said: {window.Status}");
        window.KeyTextInput("a");
        answers.Set();
        Came(window, "Mine.cs");
        window.KeyTextInput("b");
        Ui.Settle();
        Assert.Equal("One.cs", window.EditorArea.Active?.Name);
        Assert.Equal("abclass One;\n", window.EditorArea.Active!.Text.Snapshot.ToString());
        Assert.Equal(Mine, window.EditorArea.Documents.Single(d => d.Name == "Mine.cs").Text.Snapshot.ToString());
        Assert.Equal(["One.cs", "Mine.cs"], window.EditorArea.TabDocuments.Select(d => d.Name));
        NeverOnTheWindow();
        window.Close();
    }

    private void A_host_that_does_not_answer_is_said_by_name_once_for_all_the_files_asked_of_it()
    {
        away = true;
        MainWindow window = Opened();
        window.OpenFile(MinePath);
        window.OpenFile(OtherPath);
        Ui.WaitFor(() => window.Status == Waiting, () => $"the wait to be said: {window.Status}");
        answers.Set();
        string said = WindowWords.ShareNotOpened(share: share, files: FewNames.Of(["Mine.cs", "Other.cs"])).Shown;
        Ui.WaitFor(() => window.Status == said, () => $"the status bar to name the share and both files: {window.Status}");
        Assert.Equal([MinePath], asked.Select(a => a.Path));
        Assert.Equal(["One.cs"], window.EditorArea.Documents.Select(d => d.Name));

        // Back again, it is asked anew; a file it has no more is said to be gone.
        away = false;
        window.OpenFile(Path.Combine(share, "Gone.cs"));
        Ui.WaitFor(() => window.Status == WindowWords.NotOpenedMissing(Passenger.App.Welcome.RecentRow.Home(Path.Combine(share, "Gone.cs"))).Shown, () => $"the file gone from the share to be said: {window.Status}");
        window.OpenFile(OtherPath);
        Came(window, "Other.cs");
        NeverOnTheWindow();
        window.Close();
    }

    private void Esc_and_Stop_give_up_the_wait_and_a_window_closed_while_it_waits_closes_at_once()
    {
        MainWindow window = Opened();
        string givenUp = WindowWords.ShareGivenUp(share).Shown;
        window.OpenFile(MinePath);
        Ui.WaitFor(() => window.Status == Waiting, () => $"the wait to be said: {window.Status}");
        Ui.Press(window, "ESCAPE");
        Assert.Equal(givenUp, window.Status);

        window.OpenFile(OtherPath);
        Ui.WaitFor(() => window.Status == Waiting, () => $"the second wait to be said: {window.Status}");
        Assert.Null(window.Actions.Run(AppActions.StopWork));
        Ui.WaitFor(() => window.Status == givenUp, () => $"Stop Background Work to give up the wait: {window.Status}");

        window.OpenFile(MinePath);
        Ui.Settle();
        window.Close();
        Assert.False(window.IsVisible, "The window stayed open for a host that does not answer");
        answers.Set();
        Ui.Settle();
        Assert.DoesNotContain(window.EditorArea.Documents, d => d.Name is "Mine.cs" or "Other.cs");
        NeverOnTheWindow();
    }

    private void Back_and_Reopen_Closed_Tab_bring_a_shares_file_back_without_asking_its_host_on_the_windows_thread()
    {
        answers.Set();
        MainWindow window = Opened();
        window.NavigateTo(MinePath, new TextPosition(2, 4));
        Came(window, "Mine.cs");
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Mine.cs", "the share's file in front");
        window.NavigateTo(Path.Combine(folder, "One.cs"), new TextPosition(0, 2));
        Assert.True(window.EditorArea.Close(window.EditorArea.Documents.Single(d => d.Name == "Mine.cs")));

        answers.Reset();
        Assert.Null(window.Actions.Run(AppActions.Back));
        Ui.WaitFor(() => window.Status == Waiting, () => $"Back to wait for the share: {window.Status}");
        answers.Set();
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Mine.cs" && window.EditorArea.CodeEditor.CaretPosition.Line == 2,
            () => $"Back to go to its line in the share's file: {window.EditorArea.Active?.Name} {window.EditorArea.CodeEditor.CaretPosition}");

        Assert.True(window.EditorArea.CloseTab(window.EditorArea.Groups.Single(), window.EditorArea.Active!));
        answers.Reset();
        Assert.Null(window.Actions.Run(AppActions.ReopenClosedTab));
        Ui.WaitFor(() => window.Status == Waiting, () => $"Reopen Closed Tab to wait for the share: {window.Status}");
        answers.Set();
        Came(window, "Mine.cs");
        NeverOnTheWindow();
        window.Close();
    }

    private void A_save_lands_as_the_host_answers_and_one_whose_host_is_away_leaves_the_text_unsaved_naming_the_share()
    {
        answers.Set();
        MainWindow window = Opened();
        window.OpenFile(MinePath);
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Mine.cs", "the share's file in front");
        OpenDocument mine = window.EditorArea.Active!;
        using HeldSaves held = new(this);
        try
        {
            window.KeyTextInput("// ");
            Ui.Run(window, AppActions.Save);
            Assert.True(mine.Landing is { IsCompleted: false } && File.ReadAllText(MinePath) == Mine, "The save did not wait for its host apart");
            window.OpenFile(Path.Combine(folder, "One.cs"));
            window.KeyTextInput("x");
            Assert.StartsWith("x", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
            held.Go.Set();
            Ui.WaitFor(() => FileText.Landings().Count == 0 && File.ReadAllText(MinePath) == "// " + Mine && !mine.IsModified, () => $"the save to land: {window.Status}");

            away = true;
            window.OpenFile(MinePath);
            window.KeyTextInput("// ");
            Ui.Run(window, AppActions.Save);
            string said = EditorWords.CouldNotBeSaved("Mine.cs", EditorWords.ShareAway(share)).Shown;
            Ui.WaitFor(() => mine.IsModified && window.Status == said, () => $"the save its host never took to be said, the text unsaved: {window.Status}");
            Assert.Equal("// " + Mine, File.ReadAllText(MinePath));
            away = false;
            Ui.Run(window, AppActions.Save);
            Ui.WaitFor(() => FileText.Landings().Count == 0 && File.ReadAllText(MinePath) == mine.Text.Snapshot.ToString() && !mine.IsModified, () => $"the next save to land: {window.Status}");
        }
        finally
        {
            away = false;
            held.Go.Set();
        }
        window.Close();
    }

    /// <summary>Holds each write of the share's file until it may go, which then fails as its host is <see cref="away"/>; one
    /// on the window's thread fails the test.</summary>
    private sealed class HeldSaves : IDisposable
    {
        private readonly ShareFilesTests test;
        private bool onWindow;

        public HeldSaves(ShareFilesTests test)
        {
            this.test = test;
            FileText.Writing += Hold;
        }

        public ManualResetEventSlim Go { get; } = new();

        private void Hold(string path)
        {
            if (!PathNames.Same(path, test.MinePath))
            {
                return;
            }
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                onWindow = true;
                return;
            }
            Go.Wait(TestContext.Current.CancellationToken);
            if (test.away)
            {
                throw new IOException("away", ShareFiles.AwayCodes[0]);
            }
        }

        public void Dispose()
        {
            Go.Set();
            FileText.Writing -= Hold;
            Assert.False(onWindow, "A share's file was written on the window's thread");
        }
    }

    private void A_tab_closed_with_its_save_under_way_comes_back_with_its_text_where_the_host_is_away()
    {
        answers.Set();
        MainWindow window = Opened();
        window.OpenFile(MinePath);
        using HeldSaves held = new(this);
        window.KeyTextInput("// ");
        Ui.Run(window, AppActions.Save);
        Assert.True(window.EditorArea.CloseTab(window.EditorArea.Groups.Single(), window.EditorArea.Active!));
        Assert.Equal(["One.cs"], window.EditorArea.TabDocuments.Select(d => d.Name));
        away = true;
        held.Go.Set();
        Ui.WaitFor(() => window.EditorArea.TabDocuments.Any(d => d.Name == "Mine.cs"), () => $"the tab whose save its host never took to come back: {window.Status}");
        OpenDocument mine = window.EditorArea.Documents.Single(d => d.Name == "Mine.cs");
        Assert.True(mine.IsModified && mine.Text.Snapshot.ToString() == "// " + Mine, $"The tab came back with, changed {mine.IsModified}:\n{mine.Text.Snapshot}");
        away = false;
        Ui.Run(window, AppActions.SaveAll);
        Ui.WaitFor(() => FileText.Landings().Count == 0 && File.ReadAllText(MinePath) == "// " + Mine, "the text saved once the host is back");
        window.Close();
    }

    /// <summary>A window on a state kept from one start to the next.</summary>
    private MainWindow Started()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    private void A_window_closed_with_a_save_under_way_closes_at_once_and_the_next_start_offers_the_text_no_host_took()
    {
        answers.Set();
        MainWindow window = Started();
        window.ApplySettings(window.Settings with { SaveWhenIdle = true, IdleSeconds = 1 });
        window.OpenFile(MinePath);
        window.EditorArea.CodeEditor.Focus();
        using (HeldSaves held = new(this))
        {
            // Saved with the last key, long before the pause after which Local History keeps a text by itself.
            window.KeyTextInput("// ");
            Ui.Run(window, AppActions.Save);
            window.Close();
            Assert.False(window.IsVisible, $"The window stayed open for a host that does not answer: [{string.Join(", ", window.OwnedWindows.Select(w => w.Title))}]");
            away = true;
            held.Go.Set();
            Ui.WaitFor(() => FileText.Landings().Count == 0, "the save to end");
        }
        Ui.Hold(TimeSpan.FromSeconds(1.5), "a window that is closed saving again once idle");
        Assert.Equal(Mine, File.ReadAllText(MinePath));

        window = Started();
        Ui.WaitFor(() => window.UnsavedSaid is not null, "the text no host took said at the next start, its host away still");
        Ui.ClickButton(window, EditorWords.CompareUnsaved.Shown);
        Passenger.App.History.HistoryTab history = window.LocalHistoryWindow.Shown!;
        Ui.WaitFor(() => history.Selected is { IsUnsaved: true } && history.Diff is not null, "the text shown beside no file");
        Assert.Equal("// " + Mine, history.Diff!.Left.Document.Snapshot.ToString());

        away = false;
        Assert.Null(window.OpenFile(MinePath));
        Ui.WaitFor(() => window.EditorArea.Active is { Name: "Mine.cs", LeftUnsaved.AsTyped: true }, () => $"the text offered over its file once the host is back ({window.EditorArea.Active?.Name}, {window.EditorArea.Active?.LeftUnsaved})");
        Ui.Click(window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == "PutUnsavedBackLink"));
        Ui.WaitFor(() => window.EditorArea.Active!.Text.Snapshot.ToString() == "// " + Mine, "the text put back");
        Ui.Run(window, AppActions.Save);
        Ui.WaitFor(() => FileText.Landings().Count == 0 && File.ReadAllText(MinePath) == "// " + Mine, "the text saved");
        window.Close();

        window = Started();
        Ui.Await(window.LocalHistory!.UnsavedAsync(), "the texts never saved");
        Ui.Hold(TimeSpan.FromMilliseconds(300), "a text offered though its save landed");
        Assert.Null(window.UnsavedSaid);
        window.Close();
    }

    private void A_save_over_what_another_program_wrote_on_the_share_asks_which_to_keep()
    {
        answers.Set();
        MainWindow window = Opened();
        window.OpenFile(MinePath);
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Mine.cs", "the share's file in front");
        List<OpenDocument> asks = [];
        window.EditorArea.SaveConflicted += (_, document) => asks.Add(document);
        File.WriteAllText(MinePath, "class Theirs;\n");
        window.KeyTextInput("// ");
        OpenDocument mine = window.EditorArea.Active!;
        Ui.Run(window, AppActions.Save, settle: false);
        Ui.WaitFor(() => asks.Contains(mine), () => $"the save to ask which version to keep: {window.Status}");
        Assert.Equal("class Theirs;\n", File.ReadAllText(MinePath));
        Assert.True(mine.IsModified, "The text no file took is taken for saved");
        foreach (Avalonia.Controls.Window dialog in window.OwnedWindows.ToList())
        {
            dialog.Close();
        }
        File.WriteAllText(MinePath, Mine);
        window.EditorArea.CloseDeleted(mine);
        window.Close();
    }
}
