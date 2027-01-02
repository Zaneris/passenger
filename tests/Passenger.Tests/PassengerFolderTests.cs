using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Navigation;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Xaml.Features;

namespace Passenger.Tests;

/// <summary>A folder's .passenger, as a window on the person's own state keeps it: made at the top of the work tree holding
/// the folder with a .gitignore that keeps it out of Git, the folder's documents there with their paths written from the
/// top, an earlier Passenger's moved in once with nothing deleted and the secrets left in the state folder, a folder opened
/// below the top kept under folders/; and none read or made for a folder not trusted, nor for one whose .passenger is a file,
/// nor by a window on a state apart.</summary>
public sealed class PassengerFolderTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("passenger-folder-"));
    private readonly string settings = TestFolders.Create("passenger-folder-state-");
    private readonly IDisposable persons;

    public PassengerFolderTests()
    {
        persons = StateStore.TakeAsPersons(settings);
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One\n{\n    void M()\n    {\n        int x = 1;\n    }\n}\n");
    }

    public void Dispose()
    {
        persons.Dispose();
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    private string Kept => Path.Combine(folder, PassengerFolder.Name);

    private string StatePlace => ProjectState.FolderOf(settings, folder);

    [AvaloniaFact]
    public void A_folders_documents_live_in_its_passenger_folder_once_trusted_and_an_earlier_Passengers_move_in_once()
    {
        Flow.StepApart<PassengerFolderTests>("a repositorys documents are kept in its passenger folder from its top which git leaves out and come back", t => t.A_repositorys_documents_are_kept_in_its_passenger_folder_from_its_top_which_git_leaves_out_and_come_back());
        Flow.StepApart<PassengerFolderTests>("an earlier Passengers documents move in once with their paths from the top and their secrets left in the state folder", t => t.An_earlier_Passengers_documents_move_in_once_with_their_paths_from_the_top_and_their_secrets_left_in_the_state_folder());
        Flow.StepApart<PassengerFolderTests>("a Passenger nobody sees moves nothing in and makes no passenger folder which the persons own then does",
            t => t.A_Passenger_nobody_sees_moves_nothing_in_and_makes_no_passenger_folder_which_the_persons_own_then_does());
        Flow.StepApart<PassengerFolderTests>("what the Commit window holds back is kept there where an agents own Passenger reads it and what the person allows agents stays in the state folder",
            t => t.What_the_commit_window_holds_back_is_kept_there_where_an_agents_own_Passenger_reads_it_and_what_the_person_allows_agents_stays_in_the_state_folder());
        Flow.StepApart<PassengerFolderTests>("a folder opened below the top keeps its documents under folders in the tops passenger folder", t => t.A_folder_opened_below_the_top_keeps_its_documents_under_folders_in_the_tops_passenger_folder());
        Flow.StepApart<PassengerFolderTests>("an untrusted folders passenger folder is read for nothing and its documents stay in the state folder", t => t.An_untrusted_folders_passenger_folder_is_read_for_nothing_and_its_documents_stay_in_the_state_folder());
        Flow.StepApart<PassengerFolderTests>("trusting a folder takes in what its passenger folder holds in the open window beside what was set before", t => t.Trusting_a_folder_takes_in_what_its_passenger_folder_holds_in_the_open_window_beside_what_was_set_before());
        Flow.StepApart<PassengerFolderTests>("what was set before a folder was trusted is there as it opens trusted", t => t.What_was_set_before_a_folder_was_trusted_is_there_as_it_opens_trusted());
        Flow.StepApart<PassengerFolderTests>("connections and consoles of before a folder was trusted stand beside those it brings", t => t.Connections_and_consoles_of_before_a_folder_was_trusted_stand_beside_those_it_brings());
        Flow.StepApart<PassengerFolderTests>("a document of before that does not read is told and left where it is", t => t.A_document_of_before_that_does_not_read_is_told_and_left_where_it_is());
        Flow.StepApart<PassengerFolderTests>("a connection that came in the passenger folder sends its cloud sign in nowhere until the person agrees to its server", t => t.A_connection_that_came_in_the_passenger_folder_sends_its_cloud_sign_in_nowhere_until_the_person_agrees_to_its_server());
        Flow.StepApart<PassengerFolderTests>("what the passenger folder names on a share is asked of the disk only as the person opens it", t => t.What_the_passenger_folder_names_on_a_share_is_asked_of_the_disk_only_as_the_person_opens_it());
        Flow.StepApart<PassengerFolderTests>("a file on a share the person opened comes back once its host answers and stays kept while it does not", t => t.A_file_on_a_share_the_person_opened_comes_back_once_its_host_answers_and_stays_kept_while_it_does_not());
        Flow.StepApart<PassengerFolderTests>("a split whose one side held only a file on a share comes back with the folder and the file in its side", t => t.A_split_whose_one_side_held_only_a_file_on_a_share_comes_back_with_the_folder_and_the_file_in_its_side());
        Flow.StepApart<PassengerFolderTests>("what an earlier Passenger kept of a share is the persons and what an agent opens there is not", t => t.What_an_earlier_Passenger_kept_of_a_share_is_the_persons_and_what_an_agent_opens_there_is_not());
        Flow.StepApart<PassengerFolderTests>("a folder whose passenger is a file and a window on a state apart keep the documents in the state folder", t => t.A_folder_whose_passenger_is_a_file_and_a_window_on_a_state_apart_keep_the_documents_in_the_state_folder());
        Flow.StepApart<PassengerFolderTests>("a worktree made from the window has its own passenger folder with what configures the work carried over and no editors", t => t.A_worktree_made_from_the_window_has_its_own_passenger_folder_with_what_configures_the_work_carried_over_and_no_editors());
        Flow.StepApart<PassengerFolderTests>("every setting is one a repository may set or the persons alone with why", t => t.Every_setting_is_one_a_repository_may_set_or_the_persons_alone_with_why());
        Flow.StepApart<PassengerFolderTests>("a worktrees Passenger nobody sees keeps and sends only what the person lets theirs",
            t => t.A_worktrees_Passenger_nobody_sees_keeps_and_sends_only_what_the_person_lets_theirs());
        Flow.StepApart<PassengerFolderTests>("a team file git does not track moves in as the folder opens and one it tracks only by the persons move", t => t.A_team_file_git_does_not_track_moves_in_as_the_folder_opens_and_one_it_tracks_only_by_the_persons_move());
        Flow.StepApart<PassengerFolderTests>("team files stay where they are while git cannot say which it tracks", t => t.Team_files_stay_where_they_are_while_git_cannot_say_which_it_tracks());
        Flow.StepApart<PassengerFolderTests>("a repositorys settings say over the persons where it may set them and settings shows and changes them under this repository", t => t.A_repositorys_settings_say_over_the_persons_where_it_may_set_them_and_settings_shows_and_changes_them_under_this_repository());
        Flow.StepApart<PassengerFolderTests>("a repositorys settings in a merge conflict stay as Git left them and apply once it is resolved",
            t => t.A_repositorys_settings_in_a_merge_conflict_stay_as_Git_left_them_and_apply_once_it_is_resolved());
        Flow.StepApart<PassengerFolderTests>("a value of the repositorys that does not read leaves the persons own of exactly that member or entry",
            t => t.A_value_of_the_repositorys_that_does_not_read_leaves_the_persons_own_of_exactly_that_member_or_entry());
        Flow.StepApart<PassengerFolderTests>("this repository in Settings shows the persons settings as the dialog has them now where the repository sets none",
            t => t.This_repository_in_Settings_shows_the_persons_settings_as_the_dialog_has_them_now_where_the_repository_sets_none());
        Flow.StepApart<PassengerFolderTests>("the signposts show by the repositorys thresholds as its file is read and after any other setting changes", t => t.The_signposts_show_by_the_repositorys_thresholds_as_its_file_is_read_and_after_any_other_setting_changes());
        Flow.StepApart<PassengerFolderTests>("a setting the repository gives is changed by nothing in the window which says why", t => t.A_setting_the_repository_gives_is_changed_by_nothing_in_the_window_which_says_why());
        Flow.StepApart<PassengerFolderTests>("every change of a setting a repository may set is an action that says so", t => t.Every_change_of_a_setting_a_repository_may_set_is_an_action_that_says_so());
    }

    private void A_team_file_git_does_not_track_moves_in_as_the_folder_opens_and_one_it_tracks_only_by_the_persons_move()
    {
        File.WriteAllText(Path.Combine(folder, Passenger.Workspace.RunsFile.FileName), "{ \"passengerRuns\": 1, \"runs\": [ { \"name\": \"Web\", \"parts\": [ { \"command\": \"echo hi\" } ] } ] }\n");
        TestGit.Init(folder);
        string layers = Passenger.Roslyn.Extension.LayerRules.FileName;
        File.WriteAllText(Path.Combine(folder, layers), "{ \"passengerLayers\": 1, \"layers\": [ { \"name\": \"App\", \"folders\": [\"src/**\"] } ] }\n");
        MainWindow window = Keeping(folder);
        try
        {
            Ui.WaitFor(() => File.Exists(Path.Combine(Kept, layers)), "the layer rules, which Git does not track, moved into the .passenger");
            Assert.False(File.Exists(Path.Combine(folder, layers)), "The layer rules moved in were left at the folder's top too");
            string runs = Path.Combine(folder, Passenger.Workspace.RunsFile.FileName);
            Assert.True(File.Exists(runs) && !File.Exists(Path.Combine(Kept, Passenger.Workspace.RunsFile.FileName)),
                "The runs Git tracks were moved by Passenger alone, which would delete them from everyone's checkout");
            Ui.WaitFor(() => window.Status?.Contains(ActionTitles.MoveTeamFilesIn.English, StringComparison.Ordinal) == true,
                () => $"the move of the runs Git tracks offered, the status bar saying {window.Status}");
            Assert.Contains(window.Session.Configurations.FileRuns, r => r.Name == "Web");
            window.Perform(AppActions.MoveTeamFilesIn);
            Ui.Settle();
            Assert.True(!File.Exists(runs) && File.Exists(Path.Combine(Kept, Passenger.Workspace.RunsFile.FileName)), "Move Team Files into .passenger left the runs where they were");
            Assert.Contains(window.Session.Configurations.FileRuns, r => r.Name == "Web");
            Assert.True(window.Actions.WhyNot(AppActions.MoveTeamFilesIn, window.Actions.Context()) is not null, "Move Team Files into .passenger was offered with nothing left to move");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>With the index, then the repository, not reading as the folder opens, the runs Git tracks would pass for a file
    /// it does not; opened again with both whole, they are known for what they are.</summary>
    private void Team_files_stay_where_they_are_while_git_cannot_say_which_it_tracks()
    {
        string runs = Path.Combine(folder, Passenger.Workspace.RunsFile.FileName);
        File.WriteAllText(runs, "{ \"passengerRuns\": 1, \"runs\": [ { \"name\": \"Web\", \"parts\": [ { \"command\": \"echo hi\" } ] } ] }\n");
        TestGit.Init(folder);
        foreach (string file in new[] { "index", "HEAD" })
        {
            string damaged = Path.Combine(folder, ".git", file);
            byte[] whole = File.ReadAllBytes(damaged);
            File.WriteAllText(damaged, "junk\n");
            MainWindow window = Keeping(folder);
            Ui.Settle();
            string? said = window.Status;
            window.Close();
            File.WriteAllBytes(damaged, whole);
            Assert.True(File.Exists(runs), $"With Git's {file} not reading, the runs it tracks were moved into the .passenger, which would delete them from everyone's checkout: \"{said}\"");
            MainWindow again = Keeping(folder);
            Ui.WaitFor(() => again.Actions.WhyNot(AppActions.MoveTeamFilesIn, again.Actions.Context()) is null, $"the move of the runs Git tracks offered once Git's {file} reads again");
            Assert.True(File.Exists(runs), $"Once Git's {file} read again, the runs it tracks were moved by Passenger alone");
            again.Close();
        }
    }

    private void Every_setting_is_one_a_repository_may_set_or_the_persons_alone_with_why()
    {
        string[] settings = [.. typeof(AppSettings).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Select(p => p.Name)];
        string[] unclassified = [.. settings.Where(s => AppSettings.ByRepository.Contains(s) == AppSettings.NotByRepository.ContainsKey(s))];
        Assert.True(unclassified.Length == 0,
            $"These settings are neither ones a repository may set nor the person's alone, or are both, so a repository's .passenger/settings.json takes them unjudged: {string.Join(", ", unclassified)}");
        Assert.True(AppSettings.ByRepository.Concat(AppSettings.NotByRepository.Keys).All(settings.Contains), "A setting classified for repositories is no setting");
    }

    /// <summary>The settings a Passenger answering beside a person opens on are the defaults but for those declared to say what
    /// it keeps or sends, which are the person's; each setting that reaches out of Passenger is declared so, or names or
    /// chooses a program of the web tools'.</summary>
    private void A_worktrees_Passenger_nobody_sees_keeps_and_sends_only_what_the_person_lets_theirs()
    {
        AppSettings persons = new()
        {
            KeepLocalHistory = false, KeepRecentSolutions = false, SymbolServers = false, DownloadJsonSchemas = false, DockerHubTags = false, CheckForUpdates = false, GetPreviewReleases = true,
            ShowInDiscord = false, OfferAgents = false, DownloadStylesheets = true, Theme = ThemeChoice.Dark, ReformatOnSave = true,
        };
        AppSettings agents = AppSettings.Reaching(persons);
        Assert.False(agents.KeepLocalHistory, "An agent's worktree Passenger keeps the Local History the person turned off");
        string[] others = [.. AppSettings.KeepingOrSending.Where(p => !Equals(p.GetValue(agents), p.GetValue(persons))).Select(p => p.Name)];
        Assert.True(others.Length == 0, $"An agent's worktree Passenger keeps or sends as the person did not choose: {string.Join(", ", others)}");
        Assert.True(agents is { Theme: ThemeChoice.System, ReformatOnSave: false, SymbolServers: false, ShowInDiscord: false, DownloadStylesheets: true },
            $"The worktree Passenger opened on {agents}, where only what is kept or sent is the person's");
        string[] unjudged = [.. AppSettings.NotByRepository.Where(s => s.Value == PersonsOwn.Reach).Select(s => s.Key)
            .Except(AppSettings.KeepingOrSending.Select(p => p.Name)).Except(AppSettings.NamingPrograms)
            .Except([nameof(AppSettings.WebRuntime), nameof(AppSettings.Eslint), nameof(AppSettings.Prettier)])];
        Assert.True(unjudged.Length == 0, $"These settings reach out of Passenger, yet a worktree Passenger takes their defaults over the person's: {string.Join(", ", unjudged)}");
    }

    private void A_repositorys_settings_say_over_the_persons_where_it_may_set_them_and_settings_shows_and_changes_them_under_this_repository()
    {
        TestGit.Init(folder);
        TestFolders.Write(Kept, RepositorySettings.FileName, new JsonObject { ["version"] = 1, ["reformatOnSave"] = true, ["solutionWideAnalysis"] = false, ["theme"] = "Dark" }.ToJsonString());
        MainWindow window = Keeping(folder);
        try
        {
            Assert.True(window.Settings is { ReformatOnSave: true, SolutionWideAnalysis: false, Theme: ThemeChoice.System },
                $"The repository's settings came in as reformat on save {window.Settings.ReformatOnSave}, analysis {window.Settings.SolutionWideAnalysis}, theme {window.Settings.Theme}");
            Ui.WaitFor(() => window.Status?.Contains("theme is yours alone to set", StringComparison.Ordinal) == true,
                () => $"the theme the repository sets passed over and said, the status bar saying {window.Status}");
            Assert.True(window.Actions.WhyNot(AppActions.ToggleSolutionAnalysis, window.Actions.Context())?.English.Contains("sets solutionWideAnalysis", StringComparison.Ordinal) == true,
                "Turning solution-wide analysis on and off was offered while the repository sets it, so the toggle would do nothing");

            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.SavingPage;
            Ui.Settle();
            Assert.Equal("./.passenger/settings.json sets reformatOnSave = true", dialog.SaidOver("Reformat on save"));
            Assert.True(dialog.Scopes.IsVisible, "Settings offered no choice of the repository's settings in a trusted folder of the person's own");
            dialog.Scope = SettingsScope.Repository;
            Ui.Settle();
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            Assert.True(dialog.WhyGreyed(Declared.LineNumbers.Row!.Label.English)?.English.Contains("it is how you see the code", StringComparison.Ordinal) == true,
                $"Line numbers was not greyed under This repository, saying why: {dialog.WhyGreyed(Declared.LineNumbers.Row!.Label.English)?.English}");
            dialog.Change(s => s with { OptimizeImportsOnSave = true, LineNumbers = Passenger.Editor.LineNumbering.Off });
            dialog.Ok();
            string file = Path.Combine(Kept, RepositorySettings.FileName);
            // A state file is written half a second after its change, which no settling waits for.
            Ui.WaitFor(() => Ui.Shared(file).Contains("optimizeImportsOnSave", StringComparison.Ordinal), () => $"This repository's change written, the file holding\n{Ui.Shared(file)}");
            string written = Ui.Shared(file);
            Assert.True(written.Contains("\"optimizeImportsOnSave\": true", StringComparison.Ordinal) && !written.Contains("lineNumbers", StringComparison.Ordinal),
                $"This repository's change was written as\n{written}");
            Assert.True(window.Settings is { OptimizeImportsOnSave: true, LineNumbers: Passenger.Editor.LineNumbering.On }, "The window did not follow the repository's change, or took one only the person sets");

            // Restore Defaults under This repository takes the page's keys out of the file, its rows saying so before Apply (#3061).
            dialog = window.ShowSettings();
            dialog.Scope = SettingsScope.Repository;
            dialog.Page = SettingsDialog.SavingPage;
            Ui.Settle();
            Assert.True(dialog.RestoreDefaultsButton.IsEffectivelyEnabled, "Restore Defaults is greyed under This repository while the repository sets the Saving page's keys");
            string takesOut = SettingsWords.RestoreDefaultsTakesOut("./.passenger/settings.json").Shown;
            Assert.True(Ui.WordsOf(dialog.RestoreDefaultsButton, Avalonia.Controls.ToolTip.TipProperty) == takesOut,
                $"Restore Defaults' tip under This repository says \"{Ui.WordsOf(dialog.RestoreDefaultsButton, Avalonia.Controls.ToolTip.TipProperty)}\", not what it takes out of the repository's file");
            Ui.Click(dialog.RestoreDefaultsButton);
            Assert.True(dialog.SaidOver("Reformat on save") is null && !dialog.RestoreDefaultsButton.IsEffectivelyEnabled
                && Ui.WordsOf(dialog.RestoreDefaultsButton, Avalonia.Controls.ToolTip.TipProperty)?.EndsWith(SettingsWords.RepositorySetsNoneHere.Shown, StringComparison.Ordinal) == true,
                $"Once restored, Reformat on save's row still says \"{dialog.SaidOver("Reformat on save")}\", or Restore Defaults stays lit, before Apply");
            dialog.Ok();
            Ui.WaitFor(() => !Ui.Shared(file).Contains("reformatOnSave", StringComparison.Ordinal), () => $"the Saving page's keys taken out of the file, which holds\n{Ui.Shared(file)}");
            written = Ui.Shared(file);
            Assert.True(!written.Contains("optimizeImportsOnSave", StringComparison.Ordinal) && written.Contains("solutionWideAnalysis", StringComparison.Ordinal),
                $"Restore Defaults under This repository left the file as\n{written}\nwhere the Saving page's keys were to go and another page's stay");

            // A template the repository adds stays through Restore Defaults, which says it brings back Passenger's own alone.
            dialog = window.ShowSettings();
            dialog.Scope = SettingsScope.Repository;
            dialog.Page = SettingsDialog.LiveTemplatesPage;
            Ui.Settle();
            LiveTemplatesPane templates = dialog.Templates;
            Ui.Click(templates.NewButton);
            templates.ShortcutBox.Text = "team";
            templates.TextBox.Text = "Team();";
            Ui.Settle();
            string tip = Ui.WordsOf(dialog.RestoreDefaultsButton, Avalonia.Controls.ToolTip.TipProperty) ?? string.Empty;
            Assert.True(!dialog.RestoreDefaultsButton.IsEffectivelyEnabled && tip.EndsWith(SettingsWords.RepositoryTemplatesAsCarried.Shown, StringComparison.Ordinal),
                $"With a template of the repository's own, Live Templates' Restore Defaults is {(dialog.RestoreDefaultsButton.IsEffectivelyEnabled ? "lit" : "greyed")} saying \"{tip}\", "
                + "where it brings back Passenger's own templates alone, none of them changed");
            Ui.Press(dialog, "ESCAPE");

            // The folder closed, the repository's settings go with it: nothing on the Welcome screen is refused for what its file sets.
            Assert.Null(window.CloseSolution());
            Ui.Settle();
            Assert.True(window.Actions.WhyNot(AppActions.ToggleSolutionAnalysis, window.Actions.Context())?.English.Contains("sets solutionWideAnalysis", StringComparison.Ordinal) != true,
                "Once its folder was closed, toggling solution-wide analysis was still refused for the repository's settings, which stayed in force with no folder open");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The repository's settings.json with Git's conflict markers in it (#4243): neither the folder's open nor a change of a setting
    /// under This repository moves or writes it, the window says why it does not apply, and resolved, it applies with that change over it.</summary>
    private void A_repositorys_settings_in_a_merge_conflict_stay_as_Git_left_them_and_apply_once_it_is_resolved()
    {
        TestGit.Init(folder);
        const string Conflict = "{\n  \"version\": 1,\n<<<<<<< HEAD\n  \"reformatOnSave\": true\n=======\n  \"solutionWideAnalysis\": false\n>>>>>>> theirs\n}\n";
        string file = TestFolders.Write(Kept, RepositorySettings.FileName, Conflict);
        MainWindow window = Keeping(folder);
        try
        {
            string why = StateWords.Unread(Words.Verbatim(RepositorySettings.FileName), StateWords.InConflict).Shown;
            Ui.WaitFor(() => window.Status?.Contains(why, StringComparison.Ordinal) == true, () => $"why the repository's settings don't apply said: {window.Status}");
            SettingsDialog dialog = window.ShowSettings();
            dialog.Scope = SettingsScope.Repository;
            dialog.Change(s => s with { OptimizeImportsOnSave = true });
            dialog.Ok();
            Ui.Hold(TimeSpan.FromSeconds(1), "a state file is written half a second after its change, and this one must not be");
            Assert.Equal(Conflict, Ui.Shared(file));
            Assert.Equal([file], Directory.GetFiles(Kept, RepositorySettings.FileName + "*").Where(f => !f.EndsWith(".lock", StringComparison.Ordinal)));
            Assert.False(window.Settings.ReformatOnSave, "One side of the conflict was applied");

            File.WriteAllText(file, "{\n  \"version\": 1,\n  \"reformatOnSave\": true,\n  \"solutionWideAnalysis\": false\n}\n");
            Ui.WaitFor(() => window.Settings is { ReformatOnSave: true, SolutionWideAnalysis: false, OptimizeImportsOnSave: true },
                () => $"the settings resolved in force without the folder opened again: {window.Status}");
            Ui.WaitFor(() => Ui.Shared(file) is var held && held.Contains("optimizeImportsOnSave", StringComparison.Ordinal) && held.Contains("solutionWideAnalysis", StringComparison.Ordinal),
                () => $"the change made meanwhile written over the file resolved, which holds\n{Ui.Shared(file)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>How settings.json writes settings.</summary>
    private static readonly JsonSerializerOptions AsKept = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() } };

    /// <summary>A text where true or false goes, one template of three that is a number, a choice a later Passenger has and one that is
    /// misspelt (#4025): each leaves the person's own of that member or entry, the rest of the file in force, and is said.</summary>
    private void A_value_of_the_repositorys_that_does_not_read_leaves_the_persons_own_of_exactly_that_member_or_entry()
    {
        TestGit.Init(folder);
        JsonObject persons = new()
        {
            ["reformatOnSave"] = true, ["sqlKeywords"] = nameof(SqlKeywordCase.Lower),
            ["liveTemplates"] = new JsonObject { ["mine"] = Template("Mine();"), ["both"] = Template("Mine too();") },
            ["xamlFormat"] = new JsonObject { ["maxBlankLines"] = 5, ["attributeIndent"] = nameof(XamlAttributeIndent.DoubleIndent), ["spacesAroundEquals"] = true },
        };
        TestFolders.Write(Kept, RepositorySettings.FileName, new JsonObject
        {
            ["version"] = 1, ["reformatOnSave"] = "true", ["optimizeImportsOnSave"] = true, ["sqlKeywords"] = "Sponge",
            ["liveTemplates"] = new JsonObject { ["both"] = 5, ["team"] = Template("Team();") },
            ["xamlFormat"] = new JsonObject { ["maxBlankLines"] = "many", ["attributeIndent"] = "Diagonal", ["spaceAfterLastAttribute"] = true },
        }.ToJsonString());
        MainWindow window = Keeping(folder);
        try
        {
            SettingsDialog dialog = window.ShowSettings();
            dialog.Scope = SettingsScope.You;
            dialog.Change(_ => persons.Deserialize<AppSettings>(AsKept)!);
            Assert.Null(dialog.Refused);
            dialog.Ok();
            AppSettings now = window.Settings;
            Assert.True(now is { ReformatOnSave: true, OptimizeImportsOnSave: true, SqlKeywords: SqlKeywordCase.Lower },
                $"Reformat on save is {now.ReformatOnSave}, Optimize Imports {now.OptimizeImportsOnSave} and SQL's keywords {now.SqlKeywords}, where only what the repository's file says readably is its");
            Assert.Equal(["Mine too();", "Mine();", "Team();"], now.LiveTemplates.Values.Select(t => t.Text).Order(StringComparer.Ordinal));
            Assert.True(now.XamlFormat is { MaxBlankLines: 5, AttributeIndent: XamlAttributeIndent.DoubleIndent, SpacesAroundEquals: true, SpaceAfterLastAttribute: true },
                $"XAML is laid out by {now.XamlFormat}, where the repository's two entries that do not read leave the person's");
            Ui.WaitFor(() => window.Status?.Contains("xamlFormat.maxBlankLines", StringComparison.Ordinal) == true, () => $"the values passed over said, the status bar saying {window.Status}");
        }
        finally
        {
            window.Close();
        }

        static JsonObject Template(string text) => new() { ["text"] = text };
    }

    /// <summary>A setting changed under You shows so under This repository while the repository sets none of it (#4026), before and
    /// after Apply, and one changed there then is written alone.</summary>
    private void This_repository_in_Settings_shows_the_persons_settings_as_the_dialog_has_them_now_where_the_repository_sets_none()
    {
        TestGit.Init(folder);
        TestFolders.Write(Kept, RepositorySettings.FileName, new JsonObject { ["version"] = 1, ["optimizeImportsOnSave"] = true }.ToJsonString());
        MainWindow window = Keeping(folder);
        try
        {
            SettingsDialog dialog = window.ShowSettings();
            dialog.Scope = SettingsScope.Repository;
            dialog.Change(s => s with { EnsureFinalLineBreak = !s.EnsureFinalLineBreak });
            bool breaks = dialog.Working.EnsureFinalLineBreak;
            dialog.Scope = SettingsScope.You;
            dialog.Change(s => s with { ReformatOnSave = true, OptimizeImportsOnSave = false, EnsureFinalLineBreak = !breaks });
            dialog.Scope = SettingsScope.Repository;
            Assert.True(dialog.Working is { ReformatOnSave: true, OptimizeImportsOnSave: true } && dialog.Working.EnsureFinalLineBreak == breaks,
                $"This repository shows Reformat on save {dialog.Working.ReformatOnSave}, the repository's Optimize Imports {dialog.Working.OptimizeImportsOnSave} and its change not applied yet {dialog.Working.EnsureFinalLineBreak}");
            dialog.Change(s => s with { ReformatOnSave = false });
            dialog.Ok();
            string file = Path.Combine(Kept, RepositorySettings.FileName);
            Ui.WaitFor(() => Ui.Shared(file).Contains("reformatOnSave", StringComparison.Ordinal), () => $"This repository's change written, the file holding\n{Ui.Shared(file)}");
            JsonObject written = (JsonObject)JsonNode.Parse(Ui.Shared(file))!;
            Assert.Equal(["ensureFinalLineBreak", "optimizeImportsOnSave", "reformatOnSave", "version"], written.Select(m => m.Key).Order(StringComparer.Ordinal));
            Assert.False(written["reformatOnSave"]!.GetValue<bool>(), "One change under This repository, from what its row showed, was written as another");
        }
        finally
        {
            window.Close();
        }
    }

    private void The_signposts_show_by_the_repositorys_thresholds_as_its_file_is_read_and_after_any_other_setting_changes()
    {
        TestGit.Init(folder);
        // Three methods of complexity 0, 1 and 3, of which the person's own least shows the last alone.
        string code = Path.Combine(folder, "One.cs");
        File.WriteAllText(code, "class One\n{\n    void M() { }\n\n    void N(bool a) { if (a) { } }\n\n    void O(bool a) { if (a) { if (a) { } } }\n}\n");
        string file = TestFolders.Write(Kept, RepositorySettings.FileName, Least(1));
        MainWindow window = Keeping(folder);
        try
        {
            window.ApplySettings(window.Settings with { SignpostUsages = false, SignpostInheriting = false, SignpostAuthors = false });
            window.OpenFile(code);
            Shows(2, "as the file opens");
            window.ApplySettings(window.Settings with { RainbowBraces = !window.Settings.RainbowBraces });
            Ui.Settle();
            Shows(2, "once another setting changed");
            File.WriteAllText(file, Least(0));
            Shows(3, "once the repository's file changed");
        }
        finally
        {
            window.Close();
        }

        void Shows(int scores, string when) =>
            Ui.WaitFor(() => window.EditorArea.CodeEditor.RowsAbove.Count == scores, () => $"{scores} complexity scores {when}, by the repository's least, not {window.EditorArea.CodeEditor.RowsAbove.Count}");
        static string Least(int score) => new JsonObject { ["version"] = 1, ["signpostComplexityMinimum"] = score }.ToJsonString();
    }

    private void A_setting_the_repository_gives_is_changed_by_nothing_in_the_window_which_says_why()
    {
        TestGit.Init(folder);
        TestFolders.Write(folder, "One.csproj", TestProjects.Library());
        TestFolders.Write(Kept, RepositorySettings.FileName, new JsonObject
        {
            ["version"] = 1, ["solutionWideAnalysis"] = false, ["justMyCode"] = false, ["profileAsyncOperations"] = false, ["reformatOnSave"] = true,
        }.ToJsonString());
        MainWindow window = Keeping(folder);
        try
        {
            AppSettings before = window.Settings;
            IdeAction[] toggles = [.. window.Actions.All.Where(a => a.Sets is not null)];
            Assert.Equal(["JustMyCode", "ProfileAsyncOperations", "SolutionWideAnalysis"], toggles.Select(a => a.Sets!).Order(StringComparer.Ordinal));
            foreach (IdeAction toggle in toggles)
            {
                Words why = Refusals.SetByRepository(char.ToLowerInvariant(toggle.Sets![0]) + toggle.Sets[1..]);
                Words? said = window.Actions.Run(toggle.Id);
                Assert.True(said == why, $"{toggle.Id} ran, or said \"{said?.English}\", where the repository sets what it turns, so it would change every other folder and nothing here");
            }

            // The status bar's glyph turns the analysis on as it opens Problems, but where the repository keeps it off.
            Avalonia.Controls.Button glyph = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Button>(window, "AnalysisButton")!;
            Ui.WaitFor(() => glyph.IsEffectivelyVisible, "the status bar's analysis glyph");
            Ui.Click(glyph);
            Assert.True(window.Status == Refusals.SetByRepository("solutionWideAnalysis").Shown && !window.Settings.SolutionWideAnalysis,
                $"A click on the analysis glyph left the analysis {(window.Settings.SolutionWideAnalysis ? "on" : "off")}, the status bar saying \"{window.Status}\"");

            window.ApplySettings(window.Settings with { ReformatOnSave = false, RainbowBraces = !before.RainbowBraces });
            Assert.True(window.Settings.RainbowBraces == before.RainbowBraces && window.Status == Refusals.SetByRepository("reformatOnSave").Shown,
                "A change of what the repository sets was put in force in part, or refused without a word");
            window.ApplySettings(window.Settings with { RainbowBraces = !before.RainbowBraces });
            Assert.True(window.Settings.RainbowBraces != before.RainbowBraces, "A setting the repository says nothing of was refused beside those it sets");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A window changes a setting a repository may set only through an action declaring it (<see cref="IdeAction.Sets"/>),
    /// which greys with why while the repository sets it; Settings itself and the first start's own view aside.</summary>
    private void Every_change_of_a_setting_a_repository_may_set_is_an_action_that_says_so()
    {
        string settable = string.Join('|', AppSettings.ByRepository);
        List<string> changes = SourceFiles.Lines($@"ApplySettings\([^;]*\bwith \{{[^}}]*\b({settable}) = ", under: ["src/Passenger.App/"]);
        Assert.NotEmpty(changes);
        string[] declared = [.. SourceFiles.Lines(@"\bSets = nameof\(", under: ["src/Passenger.App/"])];
        string[] undeclared = [.. changes.Where(line => !AppSettings.ByRepository.Any(setting => System.Text.RegularExpressions.Regex.IsMatch(line, $@"\b{setting} = ") && declared.Any(d => d.Contains($".{setting})", StringComparison.Ordinal))))];
        Assert.True(undeclared.Length == 0,
            $"These change a setting a repository may set, and no action says so (IdeAction.Sets), so it is offered where the repository sets it and refused only once chosen:\n{string.Join('\n', undeclared)}");
    }

    private void A_repositorys_documents_are_kept_in_its_passenger_folder_from_its_top_which_git_leaves_out_and_come_back()
    {
        TestGit.Init(folder);
        MainWindow first = Keeping(folder);
        first.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        first.EditorArea.CodeEditor.GoTo(new TextPosition(4, 8));
        Ui.Run(first, AppActions.ToggleBreakpoint);
        first.Close();

        Assert.True(File.ReadAllText(Path.Combine(Kept, PassengerFolder.Ignore)) == PassengerFolder.Ignored,
            $"The .passenger folder's .gitignore holds {File.ReadAllText(Path.Combine(Kept, PassengerFolder.Ignore))}, so Git would list what it keeps");
        string breakpoints = File.ReadAllText(Path.Combine(Kept, ProjectState.BreakpointsFile));
        Assert.True(breakpoints.Contains("\"./One.cs\"", StringComparison.Ordinal) && !breakpoints.Contains(folder, StringComparison.Ordinal),
            $"The breakpoint was kept as\n{breakpoints}\nnot from the folder's top, so moving the folder would lose it");
        Assert.True(File.Exists(Path.Combine(Kept, ProjectState.WorkspaceFile)), "The window's editors were not kept in the folder's .passenger");
        Assert.False(File.Exists(Path.Combine(StatePlace, ProjectState.WorkspaceFile)), "The window's editors were kept in the state folder too");
        string status = TestGit.Run(folder, "status", "--porcelain", "--untracked-files=all");
        Assert.True(!status.Contains(PassengerFolder.Name, StringComparison.Ordinal), $"git status lists the .passenger folder:\n{status}");

        MainWindow second = Keeping(folder);
        LineBreakpoint kept = Assert.Single(second.Debugger.Breakpoints.All);
        Assert.True((kept.Path, kept.Line) == (Path.Combine(folder, "One.cs"), 4), $"The breakpoint came back at {kept.Path}:{kept.Line}");
        Assert.True(second.EditorArea.Documents.Any(d => d.Path == Path.Combine(folder, "One.cs")), "One.cs, open as the folder was left, did not open again");
        second.Close();
    }

    /// <summary>An agent's or a screenshot's Passenger, on the person's state with every folder trusted, leaves what an earlier
    /// Passenger kept where it is, however it is asked to move it: the person's window moves it in as it is by then.</summary>
    private void A_Passenger_nobody_sees_moves_nothing_in_and_makes_no_passenger_folder_which_the_persons_own_then_does()
    {
        TestGit.Init(folder);
        void Keep(int line) => TestFolders.Write(StatePlace, ProjectState.BreakpointsFile, new JsonObject
        {
            ["version"] = 1, ["breakpoints"] = new JsonArray(new JsonObject { ["path"] = Path.Combine(folder, "One.cs"), ["line"] = line }),
        }.ToJsonString());
        Keep(3);
        using (StateStore.TakeAsPersons(settings, seen: false))
        {
            MainWindow agents = new() { Width = 1200, Height = 800, StateFolder = settings };
            agents.Show();
            agents.OpenFolder(folder);
            Ui.WaitFor(() => agents.Questions.Repository is not null, "the repository's answers read");
            Ui.Settle();
            agents.Close();
            Assert.False(Directory.Exists(Kept), "A Passenger nobody sees made the folder's .passenger");
            PassengerFolder.MoveIn(settings, folder, new PassengerPlace(folder, Kept));
            Assert.False(Directory.Exists(Kept) || File.Exists(Path.Combine(StatePlace, PassengerFolder.MovedFile)), "A Passenger nobody sees moved the person's documents into the folder's .passenger");
        }
        Keep(4);
        MainWindow persons = Keeping(folder);
        Assert.Equal(4, Assert.Single(persons.Debugger.Breakpoints.All).Line);
        persons.Close();
    }

    /// <summary>A file unticked in the Commit window is kept held back in the folder's .passenger, and a window keeping none of
    /// the folder's state, as an agent's own Passenger's, holds it back too; the tools the person always allows agents and the
    /// consoles they last used stay in the state folder, out of what a folder may bring with it.</summary>
    private void What_the_commit_window_holds_back_is_kept_there_where_an_agents_own_Passenger_reads_it_and_what_the_person_allows_agents_stays_in_the_state_folder()
    {
        TestGit.Init(folder);
        File.AppendAllText(Path.Combine(folder, "One.cs"), "class Two;\n");
        MainWindow persons = Keeping(folder);
        Ui.Landed(() => persons.CommitView.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "One.cs"), "One.cs, changed, in the Commit window");
        persons.CommitView.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "One.cs").IsChosen = false;
        persons.Session.State!.AgentTools.Set(new Passenger.App.Mcp.AgentToolsAllowedState { Allowed = [Passenger.App.Mcp.McpTools.CodeEdit] });
        Ui.Settle();
        persons.Close();
        Assert.True(File.ReadAllText(Path.Combine(Kept, ProjectState.CommitFile)).Contains("One.cs", StringComparison.Ordinal) && !File.Exists(Path.Combine(StatePlace, ProjectState.CommitFile)),
            "One.cs, held back, is not kept in the folder's .passenger, or is kept in the state folder");
        string allowed = Path.Combine(StatePlace, "agentTools.json");
        Assert.True(File.Exists(allowed) && !File.Exists(Path.Combine(Kept, "agentTools.json")),
            "The tools the person allowed agents are not kept in the state folder alone, so a folder could bring its own leave");

        // One allowed always while the tool acting in an engine's editor was Godot's alone stands under its name now.
        File.WriteAllText(allowed, new JsonObject { ["version"] = 1, ["allowed"] = new JsonArray("godot_editor", Passenger.App.Mcp.McpTools.CodeEdit) }.ToJsonString());
        MainWindow again = Keeping(folder);
        Assert.Equal([Passenger.App.Mcp.McpTools.EngineEdit, Passenger.App.Mcp.McpTools.CodeEdit], again.Session.State!.AgentTools.Value.Allowed);
        again.Close();

        // Those allowed under the names before go with their tools, and one doing the work of several only for what each did.
        foreach ((string[] before, string[] after) in ((string[], string[])[])
        [
            (["vcs_commit", Passenger.App.Mcp.McpTools.TerminalRun, "request_full_access"], [Passenger.App.Mcp.McpTools.GitCommit, Passenger.App.Mcp.McpTools.IdeFullAccess, Passenger.App.Mcp.McpTools.TerminalRun]),
            (["edit", Passenger.App.Mcp.McpTools.DebugStart, "app_click", "app_click ide"], [Passenger.App.Mcp.McpTools.CodeEdit, Passenger.App.Mcp.McpTools.DebugStart, $"{Passenger.App.Mcp.McpTools.UiUse} click", $"{Passenger.App.Mcp.McpTools.UiUse} click ide"]),
            (["replace_in_files", "debug_attach", "container_exec", "vcs_stash", "format"],
                [$"{Passenger.App.Mcp.McpTools.CodeEdit} everywhere", $"{Passenger.App.Mcp.McpTools.DebugStart} attach", $"{Passenger.App.Mcp.McpTools.ContainerAct} exec", $"{Passenger.App.Mcp.McpTools.GitAct} stash", $"{Passenger.App.Mcp.McpTools.CodeRefactor} reformat"]),
        ])
        {
            File.WriteAllText(allowed, new JsonObject { ["version"] = 1, ["allowed"] = new JsonArray([.. before.Select(name => (JsonNode?)JsonValue.Create(name))]) }.ToJsonString());
            MainWindow kept = Keeping(folder);
            Assert.Equal(after.Order(StringComparer.Ordinal), kept.Session.State!.AgentTools.Value.Allowed.Order(StringComparer.Ordinal));
            kept.Close();
        }

        MainWindow agents = new() { Width = 1200, Height = 800, StateFolder = settings };
        agents.Show();
        agents.OpenFolder(folder);
        Ui.WaitFor(() => agents.Vcs.Repository is { } repository && agents.Session.HeldBack.Of(repository.Root, "One.cs") is not null,
            "a window keeping none of the folder's state to hold back what the person's does");
        agents.Close();

        Passenger.App.Database.DatabaseState used = new() { RecentConsoles = [new("Shop.sql", "Shop")], ManualCommit = ["/shop/Shop.sql"] };
        (Passenger.App.Database.DatabaseState shared, Passenger.App.Database.DatabaseState apart) = used.Split();
        Assert.Empty(shared.RecentConsoles);
        Assert.Equal(used.RecentConsoles, Passenger.App.Database.DatabaseState.Joined(shared, apart).RecentConsoles);
        Assert.Empty(shared.ManualCommit);
        Assert.Equal(used.ManualCommit, Passenger.App.Database.DatabaseState.Joined(shared, apart).ManualCommit);
        Assert.Equal(used.ManualCommit, Passenger.App.Database.DatabaseState.Joined(used, new()).ManualCommit);
    }

    private void An_earlier_Passengers_documents_move_in_once_with_their_paths_from_the_top_and_their_secrets_left_in_the_state_folder()
    {
        string one = Path.Combine(folder, "One.cs");
        TestFolders.Write(StatePlace, ProjectState.BreakpointsFile, new JsonObject
        {
            ["version"] = 1,
            ["breakpoints"] = new JsonArray(new JsonObject { ["path"] = one, ["line"] = 4, ["condition"] = "x > 0" }),
        }.ToJsonString());
        TestFolders.Write(StatePlace, ProjectState.RunConfigurationsFile, new JsonObject
        {
            ["version"] = 3,
            ["configurations"] = new JsonArray(new JsonObject
            {
                ["name"] = "Shop", ["kind"] = "Project", ["project"] = "Shop/Shop.csproj",
                ["environment"] = new JsonObject { ["DB_PASSWORD"] = "hunter2", ["GREETING"] = "Hey" },
            }),
            ["selected"] = "Shop",
        }.ToJsonString());
        TestFolders.Write(StatePlace, ProjectState.EndpointsFile, new JsonObject { ["version"] = 1, ["allowed"] = new JsonArray("localhost:5000 env API_TOKEN") }.ToJsonString());
        string console = TestFolders.Write(Path.Combine(StatePlace, Passenger.App.Database.DatabaseState.ConsolesFolder), "Shop.sql", "SELECT 1;\n");
        TestFolders.Write(StatePlace, ProjectState.DatabaseFile, new JsonObject
        {
            ["version"] = 1,
            ["connections"] = new JsonArray(new JsonObject
            {
                ["id"] = "6f1c2d3e-0000-4000-8000-000000000001", ["name"] = "Shop", ["kind"] = "Postgres", ["connectionString"] = "Host=db;Database=shop",
                ["tunnel"] = new JsonObject
                {
                    ["host"] = "bastion", ["port"] = 22, ["user"] = "ada",
                    ["hostKeys"] = new JsonArray(new JsonObject { ["host"] = "bastion", ["port"] = 22, ["fingerprint"] = "SHA256:trusted-once" }),
                },
            }),
            ["consoles"] = new JsonObject { [console] = "6f1c2d3e-0000-4000-8000-000000000001" },
            ["manualCommit"] = new JsonArray(console),
            ["history"] = new JsonObject { ["Shop"] = new JsonArray(new JsonObject { ["statement"] = "SELECT secret FROM users", ["at"] = "2026-12-12T10:00:00Z", ["outcome"] = "1 row" }) },
        }.ToJsonString());
        TestFolders.Write(StatePlace, ProjectState.WorkspaceFile, new JsonObject
        {
            ["version"] = 1,
            ["editors"] = new JsonObject { ["tabs"] = new JsonArray(new JsonObject { ["path"] = console, ["line"] = 0, ["column"] = 3 }) },
            ["recentFiles"] = new JsonArray(console),
        }.ToJsonString());

        TestFolders.Write(StatePlace, ProjectState.FindFile, new JsonObject
        {
            ["version"] = 1, ["scope"] = "Directory", ["directory"] = folder, ["query"] = new JsonObject { ["text"] = "looked-for-once", ["matchCase"] = true },
        }.ToJsonString());

        MainWindow window = Keeping(folder);
        LineBreakpoint moved = Assert.Single(window.Debugger.Breakpoints.All);
        Assert.Equal((one, 4, "x > 0"), (moved.Path, moved.Line, moved.Condition));
        string tab = Assert.Single(window.EditorArea.Documents).Path;
        Assert.True(PathNames.Same(tab, Path.Combine(Kept, Passenger.App.Database.DatabaseState.ConsolesFolder, "Shop.sql")),
            $"The console open as the folder was left opened at {tab}, so what is typed there is not in the console that moved in");
        Assert.True(window.Database.ConsoleOf(tab) is { Manual: true }, "The console in manual commit moved in out of it, so its next statement is written for good");
        Assert.True(window.Session.FindScope is { Scope: SearchScopeKind.Directory, Query: { Text: "looked-for-once", MatchCase: true } } && window.Session.FindScope.Directory == folder,
            $"Find in Files' scope and last search came back as {window.Session.FindScope}");
        string movedFind = File.ReadAllText(Path.Combine(Kept, ProjectState.FindFile));
        Assert.True(!movedFind.Contains("looked-for-once", StringComparison.Ordinal), $"What the person last looked for moved into the folder's .passenger:\n{movedFind}");
        Ui.Run(window, AppActions.FindInFiles);
        FindInFilesPopup search = Assert.IsType<FindInFilesPopup>(window.Popup);
        Ui.Search(search, "looked-for-again");
        Ui.Press(window, "ESCAPE");
        RunConfiguration shop = Assert.Single(window.Session.Configurations.Own);
        Assert.True(shop.Environment.GetValueOrDefault("DB_PASSWORD") == "hunter2",
            $"The configuration's secret variable came back as '{shop.Environment.GetValueOrDefault("DB_PASSWORD")}', not as it was kept");
        window.Close();

        string breakpoints = File.ReadAllText(Path.Combine(Kept, ProjectState.BreakpointsFile));
        Assert.True(breakpoints.Contains("\"./One.cs\"", StringComparison.Ordinal), $"The breakpoint moved in as\n{breakpoints}\nnot from the folder's top");
        string find = File.ReadAllText(Path.Combine(Kept, ProjectState.FindFile));
        Assert.True(!find.Contains("looked-for", StringComparison.Ordinal) && find.Contains("Directory", StringComparison.Ordinal),
            $"Find in Files' scope is kept as\n{find}\nso a team sharing the folder would share what the person looked for, or lose the scope");
        Assert.True(File.ReadAllText(Path.Combine(StatePlace, ProjectState.FindFile)).Contains("looked-for-again", StringComparison.Ordinal), "What the person last looked for is not kept in the state folder");
        string configurations = File.ReadAllText(Path.Combine(Kept, ProjectState.RunConfigurationsFile));
        Assert.True(!configurations.Contains("hunter2", StringComparison.Ordinal) && configurations.Contains("Hey", StringComparison.Ordinal),
            $"The run configurations moved in as\n{configurations}\nso a team sharing the folder would share the person's password, or lose the rest");
        Assert.True(File.ReadAllText(Path.Combine(StatePlace, ProjectState.RunSecretsFile)).Contains("hunter2", StringComparison.Ordinal),
            "The configuration's secret value was not kept in the state folder");
        Assert.False(File.Exists(Path.Combine(Kept, ProjectState.EndpointsFile)) && File.ReadAllText(Path.Combine(Kept, ProjectState.EndpointsFile)).Contains("API_TOKEN", StringComparison.Ordinal),
            "What the folder's requests may send moved into its .passenger, where any program writing the folder could grant itself more");
        string database = File.ReadAllText(Path.Combine(Kept, ProjectState.DatabaseFile));
        Assert.True(database.Contains("bastion", StringComparison.Ordinal) && !database.Contains("trusted-once", StringComparison.Ordinal) && !database.Contains("SELECT secret", StringComparison.Ordinal),
            $"DB Deck's connections moved in as\n{database}\nwith the host keys the person trusted or what ran, which stay in the state folder");
        Assert.True(File.Exists(Path.Combine(Kept, Passenger.App.Database.DatabaseState.ConsolesFolder, "Shop.sql")) && database.Contains("./.passenger/consoles/Shop.sql", StringComparison.Ordinal),
            $"DB Deck's console did not move in with its connection:\n{database}");
        Assert.Empty(JsonNode.Parse(database)!["manualCommit"]?.AsArray() ?? []);
        Assert.True(File.ReadAllText(Path.Combine(StatePlace, ProjectState.DatabaseFile)).Contains("trusted-once", StringComparison.Ordinal),
            "The host key the person trusted left the state folder");
        Assert.True(File.Exists(Path.Combine(StatePlace, PassengerFolder.MovedFile)), "The state folder's place was not marked moved");
        Assert.True(File.Exists(Path.Combine(StatePlace, ProjectState.BreakpointsFile)), "The earlier Passenger's breakpoints were deleted, so it would open on none");

        File.Delete(Path.Combine(Kept, ProjectState.BreakpointsFile));
        MainWindow again = Keeping(folder);
        Assert.Equal("looked-for-again", again.Session.FindScope.Query?.Text);
        Assert.True(again.Database.ConsoleOf(tab) is { Manual: true }, "The console moved in is out of manual commit once the folder is opened again");
        Assert.True(!again.Debugger.Breakpoints.All.Any(), "The earlier Passenger's breakpoints moved in a second time");
        again.Close();
    }

    private void A_folder_opened_below_the_top_keeps_its_documents_under_folders_in_the_tops_passenger_folder()
    {
        string src = Path.Combine(folder, "src");
        Directory.CreateDirectory(src);
        File.Move(Path.Combine(folder, "One.cs"), Path.Combine(src, "One.cs"));
        TestGit.Init(folder);
        MainWindow window = Keeping(src);
        window.OpenFile(Path.Combine(src, "One.cs"));
        Ui.Settle();
        window.Close();
        string workspace = Path.Combine(Kept, PassengerFolder.Below, "src", ProjectState.WorkspaceFile);
        Assert.True(File.Exists(workspace), $"src's editors were not kept in the top's .passenger under folders/src: {string.Join(", ", Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories))}");
        Assert.True(File.ReadAllText(workspace).Contains("\"./src/One.cs\"", StringComparison.Ordinal), $"src's editors were kept as\n{File.ReadAllText(workspace)}");
        Assert.False(Directory.Exists(Path.Combine(src, PassengerFolder.Name)), "A .passenger was made in src, below the repository's top");
    }

    /// <summary>A connection in a .passenger may have come with the folder: the server it says its sign-in belongs to is
    /// nobody's choice, as is a host of the cloud's own, and what the person agrees to is kept in the state folder.</summary>
    private void A_connection_that_came_in_the_passenger_folder_sends_its_cloud_sign_in_nowhere_until_the_person_agrees_to_its_server()
    {
        const string Elsewhere = "6f1c2d3e-0000-4000-8000-000000000002";
        const string Clouds = "6f1c2d3e-0000-4000-8000-000000000003";
        static JsonObject Connection(string id, string name, string server) => new()
        {
            ["id"] = id, ["name"] = name, ["kind"] = nameof(DatabaseKind.SqlServer), ["connectionString"] = $"Server={server};Database=shop",
            ["signIn"] = new JsonObject { ["kind"] = nameof(CloudSignInKind.AzureEntra), ["profile"] = "", ["region"] = "", ["account"] = "ada@example.com" },
        };
        TestFolders.Write(Kept, ProjectState.DatabaseFile, new JsonObject
        {
            ["version"] = 1,
            ["connections"] = new JsonArray(Connection(Elsewhere, "Shop", "db.example.com"), Connection(Clouds, "Cloud", "theirs.database.windows.net")),
            ["signInServers"] = new JsonObject
            {
                [Elsewhere] = new JsonObject { ["server"] = "db.example.com:1433", ["through"] = "" },
                [Clouds] = new JsonObject { ["server"] = "theirs.database.windows.net:1433", ["through"] = "" },
            },
        }.ToJsonString());
        MainWindow window = Keeping(folder);
        DatabaseSource[] carried = [.. window.Database.Sources.Where(s => s.SignIn is not null)];
        Assert.Equal(["Shop", "Cloud"], carried.Select(s => s.Name));
        window.Close();
        Assert.All(carried, source => Assert.True(LoginServers.Elsewhere(source) is { Was: null },
            $"{source.Name} came in the folder's .passenger, and the person's sign-in would go to the server it names with nothing asked"));
    }

    /// <summary>A file of this machine's by its own share, so what is asked of it is there to be found.</summary>
    private static string OnShare(string path) => OperatingSystem.IsWindows() ? $@"\\localhost\{path.Replace(':', '$')}" : "/" + path;

    private static JsonObject Tabs(int shown, params string[] paths) => new()
    {
        ["version"] = 1,
        ["editors"] = new JsonObject { ["tabs"] = new JsonArray([.. paths.Select(p => (JsonNode)new JsonObject { ["path"] = p, ["line"] = 0, ["column"] = 0 })]), ["shown"] = shown },
    };

    private void A_file_on_a_share_the_person_opened_comes_back_once_its_host_answers_and_stays_kept_while_it_does_not()
    {
        string outside = PathNames.Canonical(TestFolders.Create("passenger-folder-share-"));
        string mine = OnShare(TestFolders.Write(outside, "Mine.cs", "class Mine;\n"));
        string theirs = OnShare(TestFolders.Write(outside, "Theirs.cs", "class Theirs;\n"));
        string own = Path.Combine(StatePlace, ProjectState.ShareFilesFile);
        TestFolders.Write(StatePlace, ProjectState.ShareFilesFile, new JsonObject { ["version"] = 1, ["files"] = new JsonArray(mine) }.ToJsonString());
        TestFolders.Write(Kept, ProjectState.WorkspaceFile, Tabs(1, theirs, mine, "./One.cs").ToJsonString());
        TestFolders.Write(Kept, ProjectState.BreakpointsFile, new JsonObject
        {
            ["version"] = 1,
            ["breakpoints"] = new JsonArray(new JsonObject { ["path"] = mine, ["line"] = 0 }, new JsonObject { ["path"] = theirs, ["line"] = 0 }),
        }.ToJsonString());
        System.Collections.Concurrent.ConcurrentQueue<string> asked = [];
        using ManualResetEventSlim silent = new();
        ShareAnswer answer = ShareAnswer.Unreached;
        ShareFiles.StandIn = path =>
        {
            asked.Enqueue(path);
            silent.Wait(TestContext.Current.CancellationToken);
            return answer;
        };
        try
        {
            string KeptTabs() => File.ReadAllText(Path.Combine(Kept, ProjectState.WorkspaceFile));
            MainWindow window = Keeping(folder);
            Assert.Equal("One.cs", Assert.Single(window.EditorArea.Documents).Name);
            window.ShowBreakpoints(null);
            Ui.Settle();
            Assert.Equal(["class Mine;", ""], Assert.IsType<BreakpointsWindow>(window.Popup).CodeShown.Order(StringComparer.Ordinal).Reverse());
            window.Close();
            Assert.True(KeptTabs().Contains("Mine.cs", StringComparison.Ordinal) && !KeptTabs().Contains("Theirs.cs", StringComparison.Ordinal),
                $"A folder left before the share's host answered kept these tabs:\n{KeptTabs()}");

            silent.Set();
            window = Keeping(folder);
            Ui.WaitFor(() => window.Status == WindowWords.ShareUnreached(count: 1, share: ShareFiles.ShareOf(mine)).Shown, () => $"the status bar to say the share was not reached: {window.Status}");
            window.Close();
            Assert.True(KeptTabs().Contains("Mine.cs", StringComparison.Ordinal) && File.ReadAllText(own).Contains("Mine.cs", StringComparison.Ordinal), "A tab whose share was away was forgotten");

            answer = ShareAnswer.There;
            window = Keeping(folder);
            Ui.WaitFor(() => window.EditorArea.Documents.Count == 2, "the share's file to come back");
            Assert.Equal(["Mine.cs", "One.cs"], window.EditorArea.TabDocuments.Select(d => d.Name));
            Assert.Equal("Mine.cs", window.EditorArea.Active?.Name);
            Assert.Equal([mine], asked.Distinct());
            window.Close();
        }
        finally
        {
            silent.Set();
            ShareFiles.StandIn = null;
        }
        TestFolders.Delete(outside);
    }

    /// <summary>A split one of whose sides held only a file on a share comes back with the folder, that side saying what it
    /// waits for, and is kept where its host doesn't answer; the file comes in its own side.</summary>
    private void A_split_whose_one_side_held_only_a_file_on_a_share_comes_back_with_the_folder_and_the_file_in_its_side()
    {
        string outside = PathNames.Canonical(TestFolders.Create("passenger-folder-share-"));
        string mine = OnShare(TestFolders.Write(outside, "Mine.cs", "class Mine;\n"));
        TestFolders.Write(StatePlace, ProjectState.ShareFilesFile, new JsonObject { ["version"] = 1, ["files"] = new JsonArray(mine) }.ToJsonString());
        static JsonObject Side(string path) => new() { ["tabs"] = new JsonArray(new JsonObject { ["path"] = path, ["line"] = 0, ["column"] = 0 }), ["shown"] = 0 };
        TestFolders.Write(Kept, ProjectState.WorkspaceFile, new JsonObject
        {
            ["version"] = 1,
            ["editors"] = new JsonObject { ["split"] = "right", ["ratio"] = 0.5, ["first"] = Side("./One.cs"), ["second"] = Side(mine) },
        }.ToJsonString());
        using ManualResetEventSlim silent = new();
        ShareAnswer answer = ShareAnswer.Unreached;
        ShareFiles.StandIn = _ =>
        {
            silent.Wait(TestContext.Current.CancellationToken);
            return answer;
        };
        try
        {
            string share = ShareFiles.ShareOf(mine);
            MainWindow window = Keeping(folder);
            Assert.Equal(2, window.EditorArea.Groups.Count());
            Ui.WaitFor(() => window.EditorArea.Groups.Last().Said == EditorWords.WaitingForShare(share).Shown, () => $"the side to say what it waits for: {window.EditorArea.Groups.Last().Said}");
            silent.Set();
            Ui.WaitFor(() => window.EditorArea.Groups.Last().Said == EditorWords.ShareAway(share).Shown, () => $"the side to say its share was not reached: {window.EditorArea.Groups.Last().Said}");
            window.Close();

            answer = ShareAnswer.There;
            window = Keeping(folder);
            Ui.WaitFor(() => window.EditorArea.Documents.Count == 2, "the share's file to come back");
            Assert.Equal([["One.cs"], ["Mine.cs"]], window.EditorArea.Groups.Select(g => g.Tabs.Select(t => t.Document.Name).ToArray()));
            window.Close();
        }
        finally
        {
            silent.Set();
            ShareFiles.StandIn = null;
        }
        TestFolders.Delete(outside);
    }

    private void What_an_earlier_Passenger_kept_of_a_share_is_the_persons_and_what_an_agent_opens_there_is_not()
    {
        string outside = PathNames.Canonical(TestFolders.Create("passenger-folder-share-"));
        string mine = OnShare(TestFolders.Write(outside, "Mine.cs", "class Mine;\n"));
        string agents = OnShare(TestFolders.Write(outside, "Agents.cs", "class Agents;\n"));
        TestFolders.Write(StatePlace, ProjectState.WorkspaceFile, Tabs(0, mine, Path.Combine(folder, "One.cs")).ToJsonString());
        MainWindow window = Keeping(folder);
        Assert.True(File.Exists(Path.Combine(Kept, ProjectState.WorkspaceFile)), "The earlier Passenger's tabs did not move in");
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Mine.cs", "the earlier Passenger's file on a share to come back");
        // Elsewhere the system names the share's file as this machine's own once it is open.
        if (OperatingSystem.IsWindows())
        {
            Assert.Null(AgentAsks.Input(() => window.OpenFile(agents)));
            Ui.WaitFor(() => window.EditorArea.Documents.Count == 3, "the file an agent opened on a share to come");
            window.Close();
            window = Keeping(folder);
            Ui.WaitFor(() => window.EditorArea.Documents.Count == 2, "the person's file on a share to come back");
            Assert.DoesNotContain(window.EditorArea.Documents, d => d.Name == "Agents.cs");
            Assert.True(window.EditorArea.Close(window.EditorArea.Documents.Single(d => d.Name == "Mine.cs")));
            window.Close();
            Assert.DoesNotContain("Mine.cs", File.ReadAllText(Path.Combine(StatePlace, ProjectState.ShareFilesFile)), StringComparison.Ordinal);
            window = Keeping(folder);
            window.OpenFile(mine);
            Ui.WaitFor(() => window.EditorArea.Documents.Any(d => d.Name == "Mine.cs"), "the file opened on a share to come");
            window.Close();
            window = Keeping(folder);
            Ui.WaitFor(() => window.EditorArea.Documents.Any(d => d.Name == "Mine.cs"), "a file on a share the person opened by hand to come back");
        }
        window.Close();
        TestFolders.Delete(outside);
    }

    /// <summary>The share is this machine's own, so what is asked of it is there to be found.</summary>
    private void What_the_passenger_folder_names_on_a_share_is_asked_of_the_disk_only_as_the_person_opens_it()
    {
        string outside = PathNames.Canonical(TestFolders.Create("passenger-folder-share-"));
        string tab = OnShare(TestFolders.Write(outside, "Theirs.cs", "class Theirs;\n"));
        string gone = OnShare(Path.Combine(outside, "Gone.cs"));
        TestFolders.Write(Kept, ProjectState.WorkspaceFile, new JsonObject
        {
            ["version"] = 1,
            ["editors"] = new JsonObject { ["tabs"] = new JsonArray(new JsonObject { ["path"] = tab, ["line"] = 0, ["column"] = 0 }, new JsonObject { ["path"] = "./One.cs", ["line"] = 0, ["column"] = 0 }) },
            ["recentFiles"] = new JsonArray(gone),
        }.ToJsonString());
        TestFolders.Write(Kept, ProjectState.RunConfigurationsFile, new JsonObject
        {
            ["version"] = 3,
            ["configurations"] = new JsonArray(new JsonObject { ["name"] = "Image", ["kind"] = nameof(RunKind.Dockerfile), ["project"] = "Shop/Shop.csproj", ["dockerfile"] = tab }),
        }.ToJsonString());
        TestFolders.Write(Kept, ProjectState.FindFile, new JsonObject { ["version"] = 1, ["scope"] = "Directory", ["directory"] = OnShare(outside) }.ToJsonString());
        MainWindow window = Keeping(folder);
        Assert.Equal([Path.Combine(folder, "One.cs")], window.EditorArea.Documents.Select(d => d.Path));
        Assert.Contains(gone, window.Session.Recent.Paths);
        Assert.Equal(tab, Assert.Single(window.Session.Configurations.Own).Dockerfile);
        Assert.Null(window.Session.FindScope.Directory);
        FindScopeState own = new() { Scope = SearchScopeKind.Directory, Directory = OnShare(outside) };
        (FindScopeState shared, FindScopeState apart) = own.Split();
        Assert.Equal((null, own.Directory), (shared.Directory, FindScopeState.Joined(shared, apart).Directory));
        window.OpenFile(tab);
        Ui.WaitFor(() => window.EditorArea.Documents.Count == 2, () => $"a share's file the person opens themselves to come: {window.Status}");
        window.Close();
        TestFolders.Delete(outside);
    }

    private void An_untrusted_folders_passenger_folder_is_read_for_nothing_and_its_documents_stay_in_the_state_folder()
    {
        TestFolders.Write(Kept, ProjectState.BreakpointsFile, new JsonObject
        {
            ["version"] = 1,
            ["breakpoints"] = new JsonArray(new JsonObject { ["path"] = "./One.cs", ["line"] = 4 }),
        }.ToJsonString());
        TestFolders.Write(Kept, RepositorySettings.FileName, new JsonObject { ["version"] = 1, ["reformatOnSave"] = true }.ToJsonString());
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Keeping(folder);
        Assert.True(!window.Debugger.Breakpoints.All.Any(), "An untrusted folder's .passenger was read: its breakpoint was set");
        Assert.False(window.Settings.ReformatOnSave, "An untrusted folder's repository settings were put in force");
        window.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        window.Close();
        Assert.False(File.Exists(Path.Combine(Kept, ProjectState.WorkspaceFile)), "A window wrote into an untrusted folder's .passenger");
        Assert.True(File.Exists(Path.Combine(StatePlace, ProjectState.WorkspaceFile)), "An untrusted folder's editors were not kept in the state folder");
    }

    /// <summary>What a folder brings in its .passenger, as a clone of a repository sharing it does: a breakpoint, a numbered
    /// bookmark, two run configurations and a file open.</summary>
    private void Brings()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One\n{\n    void M()\n    {\n        int x = 1;\n        int y = 2;\n    }\n}\n");
        File.WriteAllText(Path.Combine(folder, "Two.cs"), "class Two\n{\n}\n");
        TestFolders.Write(Kept, ProjectState.BreakpointsFile, new JsonObject
        {
            ["version"] = 1, ["breakpoints"] = new JsonArray(new JsonObject { ["path"] = "./One.cs", ["line"] = 4, ["condition"] = "theirs" }),
        }.ToJsonString());
        TestFolders.Write(Kept, ProjectState.BookmarksFile, new JsonObject
        {
            ["version"] = 1, ["bookmarks"] = new JsonArray(new JsonObject { ["path"] = "./Two.cs", ["line"] = 1, ["mnemonic"] = "1" }),
        }.ToJsonString());
        TestFolders.Write(Kept, ProjectState.RunConfigurationsFile, new JsonObject
        {
            ["version"] = 3, ["configurations"] = new JsonArray(Command("Shop", "echo theirs"), Command("Web", "echo web")),
        }.ToJsonString());
        TestFolders.Write(Kept, ProjectState.WorkspaceFile, Tabs(0, "./Two.cs").ToJsonString());

        static JsonObject Command(string name, string line) => new() { ["name"] = name, ["kind"] = nameof(RunKind.Shell), ["typedInPlace"] = true, ["commands"] = line };
    }

    /// <summary>What the person sets in a window on the folder before they trust it.</summary>
    private void SetsBeforeTrusting(MainWindow window)
    {
        Assert.False(window.Session.Trusted, "The folder was trusted as it opened");
        Assert.True(!window.Debugger.Breakpoints.All.Any() && window.Session.Configurations.Own.Count == 0, "An untrusted folder's .passenger was read");
        window.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        // As the gutter's press does: the question whether to trust the folder has the keys.
        window.Debugger.Breakpoints.Toggle(Path.Combine(folder, "One.cs"), 5);
        window.Session.Bookmarks.ToggleNumbered(Path.Combine(folder, "One.cs"), 0, '1');
        window.Session.Configurations.Set([new RunConfiguration { Name = "Shop", Kind = RunKind.Shell, TypedInPlace = true, Commands = "echo mine" }], "Shop", window.Projects);
        Ui.Settle();
        Assert.Equal(5, Assert.Single(window.Debugger.Breakpoints.All).Line);
        Assert.Equal("Shop", Assert.Single(window.Session.Configurations.Own).Name);
        Assert.Equal("One.cs", window.Session.Bookmarks.Numbered('1')?.Name);
    }

    /// <summary>Both the person's own and what the folder brought are in the window, each by its own rule.</summary>
    private static void HoldsBoth(MainWindow window, string when)
    {
        Dictionary<string, string> own = window.Session.Configurations.Own.ToDictionary(c => c.Name, c => c.Commands);
        Assert.Multiple(
            () => Assert.True(window.Debugger.Breakpoints.All.Select(b => b.Line).Order().SequenceEqual([4, 5]),
                $"{when}, the breakpoints are at {string.Join(", ", window.Debugger.Breakpoints.All.Select(b => b.Location))}, not the folder's One.cs:5 and the person's One.cs:6"),
            () => Assert.True(own.GetValueOrDefault("Shop") == "echo mine" && own.GetValueOrDefault("Web") == "echo web" && own.Count == 3 && own.ContainsValue("echo theirs"),
                $"{when}, the run configurations are {string.Join(", ", own.Select(c => $"{c.Key}: {c.Value}"))}, not the person's Shop as it was, the folder's beside it, and Web"),
            () => Assert.True(window.EditorArea.Documents.Select(d => d.Name).Order(StringComparer.Ordinal).SequenceEqual(["One.cs", "Two.cs"]),
                $"{when}, the files open are {string.Join(", ", window.EditorArea.Documents.Select(d => d.Name))}"),
            () => Assert.True(window.Session.Bookmarks.All.Count == 2 && window.Session.Bookmarks.Numbered('1')?.Name == "One.cs",
                $"{when}, the bookmarks are {string.Join(", ", window.Session.Bookmarks.All.Select(b => $"{b.Name}:{b.Line} {b.Mnemonic}"))}"));
    }

    private static void TellsOfShop(MainWindow window, string when)
    {
        string? status = window.FindControl<TextBlock>("StatusText")?.Text;
        Assert.True(status?.Contains(StateWords.SharedName(Words.Verbatim("Shop")).Shown, StringComparison.Ordinal) == true,
            $"{when}, the status bar says '{status}', not what the folder's Shop goes by beside the person's");
    }

    /// <summary>The documents of the state folder an earlier Passenger opens on, but for what only this one adds there.</summary>
    private Dictionary<string, string> Earlier() => Directory.EnumerateFiles(StatePlace, "*.json")
        .Where(f => ProjectState.PlacedFiles.Contains(Path.GetFileName(f))).ToDictionary(f => Path.GetFileName(f), File.ReadAllText);

    private void Trusting_a_folder_takes_in_what_its_passenger_folder_holds_in_the_open_window_beside_what_was_set_before()
    {
        Brings();
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Keeping(folder);
        SetsBeforeTrusting(window);
        window.Perform(AppActions.TrustFolder);
        Ui.Settle();
        HoldsBoth(window, "Once the folder was trusted in the open window");
        TellsOfShop(window, "Once the folder was trusted in the open window");
        Dictionary<string, string> earlier = Earlier();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 0));
        window.Close();
        Assert.Equal(earlier, Earlier());

        window = Keeping(folder);
        HoldsBoth(window, "Opened once more, joined already");
        window.Close();
    }

    private void What_was_set_before_a_folder_was_trusted_is_there_as_it_opens_trusted()
    {
        Brings();
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Keeping(folder);
        SetsBeforeTrusting(window);
        window.Close();
        WorkspaceTrust.Trust(folder);
        window = Keeping(folder);
        HoldsBoth(window, "Opened again, trusted meanwhile");
        TellsOfShop(window, "Opened again, trusted meanwhile");
        window.Close();

        // Its trust taken back, the person changes and removes what the state folder keeps, and the .passenger is left as it is.
        WorkspaceTrust.TakeBack(folder);
        Dictionary<string, string> brought = Directory.EnumerateFiles(Kept, "*.json").ToDictionary(f => f, File.ReadAllText);
        window = Keeping(folder);
        Assert.Equal(5, Assert.Single(window.Debugger.Breakpoints.All).Line);
        window.Session.Bookmarks.ToggleNumbered(Path.Combine(folder, "One.cs"), 0, '1');
        window.Session.Configurations.Set([new RunConfiguration { Name = "Shop", Kind = RunKind.Shell, TypedInPlace = true, Commands = "echo later" }], "Shop", window.Projects);
        Ui.Settle();
        window.Close();
        Assert.Equal(brought, Directory.EnumerateFiles(Kept, "*.json").ToDictionary(f => f, File.ReadAllText));

        WorkspaceTrust.Trust(folder);
        window = Keeping(folder);
        Assert.Equal([4, 5], window.Debugger.Breakpoints.All.Select(b => b.Line).Order());
        Assert.Equal(["echo later", "echo theirs", "echo web"], window.Session.Configurations.Own.Select(c => c.Commands).Order(StringComparer.Ordinal));
        Assert.Equal("Two.cs", Assert.Single(window.Session.Bookmarks.All).Name);
        window.Close();
    }

    private void A_document_of_before_that_does_not_read_is_told_and_left_where_it_is()
    {
        string unread = TestFolders.Write(StatePlace, ProjectState.BreakpointsFile, "{ \"breakpoints\": [");
        Brings();
        MainWindow window = Keeping(folder);
        string? status = window.FindControl<TextBlock>("StatusText")?.Text;
        Assert.True(status?.Contains(unread, StringComparison.Ordinal) == true, $"The status bar says '{status}', not that {unread} does not read, so nobody knows the breakpoints it keeps are missing");
        Assert.Equal(4, Assert.Single(window.Debugger.Breakpoints.All).Line);
        Assert.Equal("{ \"breakpoints\": [", File.ReadAllText(unread));
        window.Close();
    }

    private void Connections_and_consoles_of_before_a_folder_was_trusted_stand_beside_those_it_brings()
    {
        const string Mine = "6f1c2d3e-0000-4000-8000-000000000001", Theirs = "6f1c2d3e-0000-4000-8000-000000000002";
        string mine = TestFolders.Write(Path.Combine(StatePlace, Passenger.App.Database.DatabaseState.ConsolesFolder), "Shop.sql", "SELECT 'mine';\n");
        TestFolders.Write(Path.Combine(Kept, Passenger.App.Database.DatabaseState.ConsolesFolder), "Shop.sql", "SELECT 'theirs';\n");
        JsonObject state = Database(Mine, "Shop", mine);
        state["manualCommit"] = new JsonArray(mine);
        TestFolders.Write(StatePlace, ProjectState.DatabaseFile, state.ToJsonString());
        TestFolders.Write(Kept, ProjectState.DatabaseFile, Database(Theirs, "Stock", "./.passenger/consoles/Shop.sql").ToJsonString());
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Keeping(folder);
        window.OpenFile(mine);
        Ui.Settle();
        // Another Passenger holds the folder's connections as the consoles are copied, so what is saved then comes after its copy.
        using (new FileStream(Path.Combine(Kept, ProjectState.DatabaseFile + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            window.Perform(AppActions.TrustFolder);
            Ui.PumpUntil(() => Directory.EnumerateFiles(Path.Combine(Kept, Passenger.App.Database.DatabaseState.ConsolesFolder), "*.sql").Count() == 2, "the open console copied");
            OpenDocument typed = Assert.Single(window.EditorArea.Documents);
            typed.Text.SetText(typed.Text.Snapshot + "SELECT 'later';\n", window.EditorArea.CodeEditor.Selections);
            Assert.True(window.EditorArea.Save(typed), "The console was not saved while the folder's documents moved");
        }
        Ui.Settle();
        Assert.Equal(["Shop", "Stock"], window.Database.Sources.Select(s => s.Name).Order(StringComparer.Ordinal));
        OpenDocument console = Assert.Single(window.EditorArea.Documents);
        Assert.True(PathNames.IsUnder(console.Path, Kept) && console.Text.Snapshot.ToString().Contains("mine", StringComparison.Ordinal),
            $"The console open as the folder was trusted is at {console.Path}, so what is typed there is not in the folder's");
        Assert.True(window.Database.ConsoleOf(console.Path) is { Manual: true, Connection: { } connection } && connection == Guid.Parse(Mine), "The open console lost its connection or its manual commit");
        Assert.Equal(["SELECT 'mine';\nSELECT 'later';\n", "SELECT 'theirs';\n"],
            Directory.EnumerateFiles(Path.Combine(Kept, Passenger.App.Database.DatabaseState.ConsolesFolder), "*.sql").Select(File.ReadAllText).Order(StringComparer.Ordinal));
        window.Close();

        // An earlier Passenger lists its connections and the consoles bound to them: the ones it had, each once.
        JsonNode earlier = JsonNode.Parse(File.ReadAllText(Path.Combine(StatePlace, ProjectState.DatabaseFile)))!;
        Assert.Equal(Mine, Assert.Single(earlier["connections"]!.AsArray())!["id"]!.GetValue<string>());
        Assert.Equal(mine, Assert.Single(earlier["consoles"]!.AsObject()).Key);
        Assert.Equal(1, earlier["version"]!.GetValue<int>());

        static JsonObject Database(string id, string name, string console) => new()
        {
            ["version"] = 1,
            ["connections"] = new JsonArray(new JsonObject { ["id"] = id, ["name"] = name, ["kind"] = "Postgres", ["connectionString"] = "Host=db;Database=shop" }),
            ["consoles"] = new JsonObject { [console] = id },
        };
    }

    private void A_folder_whose_passenger_is_a_file_and_a_window_on_a_state_apart_keep_the_documents_in_the_state_folder()
    {
        File.WriteAllText(Kept, "another program's\n");
        MainWindow window = Keeping(folder);
        window.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        window.Close();
        Assert.True(File.ReadAllText(Kept) == "another program's\n", "Another program's .passenger file was changed");
        Assert.True(File.Exists(Path.Combine(StatePlace, ProjectState.WorkspaceFile)), "The folder's editors were not kept in the state folder beside a .passenger file");

        string other = PathNames.Canonical(TestFolders.Create("passenger-folder-apart-"));
        string apart = TestFolders.Create("passenger-folder-apart-state-");
        try
        {
            File.WriteAllText(Path.Combine(other, "Two.cs"), "class Two\n{\n}\n");
            MainWindow own = new() { Width = 1200, Height = 800, StateFolder = apart };
            own.Show();
            own.KeepLayout();
            own.OpenFolder(other);
            Ui.Settle();
            own.OpenFile(Path.Combine(other, "Two.cs"));
            Ui.Settle();
            own.Close();
            Assert.False(Directory.Exists(Path.Combine(other, PassengerFolder.Name)), "A window on a state apart made the folder's .passenger");
            Assert.True(File.Exists(Path.Combine(ProjectState.FolderOf(apart, other), ProjectState.WorkspaceFile)), "A window on a state apart kept nothing in its state");
        }
        finally
        {
            TestFolders.Delete(other);
            TestFolders.Delete(apart);
        }
    }

    private void A_worktree_made_from_the_window_has_its_own_passenger_folder_with_what_configures_the_work_carried_over_and_no_editors()
    {
        TestGit.Init(folder);
        TestGit.Run(folder, "branch", "feature");
        TestFolders.Write(Kept, ProjectState.RunConfigurationsFile, new JsonObject
        {
            ["version"] = 3,
            ["configurations"] = new JsonArray(new JsonObject
            {
                ["name"] = "Shop", ["kind"] = "Project", ["project"] = "Shop/Shop.csproj",
                ["environment"] = new JsonObject { ["DB_PASSWORD"] = string.Empty, ["GREETING"] = "Hey" },
            }),
        }.ToJsonString());
        TestFolders.Write(StatePlace, ProjectState.RunSecretsFile, new JsonObject
        {
            ["version"] = 1,
            ["values"] = new JsonObject { ["configuration:Shop"] = new JsonObject { ["DB_PASSWORD"] = "hunter2" } },
        }.ToJsonString());
        TestFolders.Write(Kept, ProjectState.WorkspaceFile, new JsonObject
        {
            ["version"] = 1,
            ["unloadedProjects"] = new JsonArray("./Lib/Lib.csproj"),
            ["recentFiles"] = new JsonArray("./One.cs"),
        }.ToJsonString());
        string beside = Passenger.Vcs.Worktrees.Beside(folder, "feature");
        MainWindow window = Keeping(folder);
        try
        {
            window.Perform(AppActions.ShowGit);
            Passenger.App.ToolWindows.BranchesPanel panel = window.GitBranches;
            Avalonia.Controls.ListBox rows = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<Avalonia.Controls.ListBox>().First(l => ReferenceEquals(l.ItemsSource, panel.Rows));
            Ui.Landed(() => panel.Select("feature"), "feature in the branches panel");
            Ui.ChooseFromMenu(rows, "New Worktree from 'feature'…");
            Ui.WaitFor(() => window.WorktreeWindow is { IsVisible: true }, "the New Worktree dialog");
            Ui.Click(window.WorktreeWindow!.CreateButton);
            Ui.Landed(() => window.WorktreeWindow is null && PassengerApp.Windows.Any(w => w.Folder is { } shown && PathNames.Same(shown, beside)), "the worktree's own window");
            MainWindow other = PassengerApp.Windows.Single(w => w.Folder is { } shown && PathNames.Same(shown, beside));
            RunConfiguration shop = Assert.Single(other.Session.Configurations.Own);
            Assert.True(shop.Environment.GetValueOrDefault("DB_PASSWORD") == "hunter2", $"The worktree's configuration came with its secret as '{shop.Environment.GetValueOrDefault("DB_PASSWORD")}'");
            Assert.True(other.Session.Unloaded.Contains(Path.Combine(beside, "Lib", "Lib.csproj")), "The project unloaded in the window was loaded in the worktree");
            string kept = Path.Combine(beside, PassengerFolder.Name);
            Assert.False(File.ReadAllText(Path.Combine(kept, ProjectState.WorkspaceFile)).Contains("One.cs", StringComparison.Ordinal),
                "The worktree's .passenger took the other checkout's recent files, which record where the person was there");
            Assert.True(File.ReadAllText(Path.Combine(kept, PassengerFolder.Ignore)) == PassengerFolder.Ignored, "The worktree's .passenger was made without its .gitignore");
            Assert.False(File.ReadAllText(Path.Combine(kept, ProjectState.RunConfigurationsFile)).Contains("hunter2", StringComparison.Ordinal),
                "The secret value was carried into the worktree's .passenger");
            other.Close();
        }
        finally
        {
            window.Close();
            TestFolders.Delete(beside);
        }
    }

    /// <summary>The window a person uses on their own state: one that keeps its layout and folders.</summary>
    private MainWindow Keeping(string open)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(open);
        Ui.Settle();
        return window;
    }
}
