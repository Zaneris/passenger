using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Configuration known from what the app reads: appsettings.json and the project's secrets.json complete the
/// keys its options classes and reads name, Go to Declaration goes from a key to what reads it and back, a read of a
/// key nothing gives is warned of with its fixes, a library's against the programs that run it, Manage User Secrets
/// gives a project its secrets in the run's own folder, and a JSON file the code adds to its configuration takes comments
/// and trailing commas as .NET reads it.</summary>
public sealed class ConfigurationTests : IClassFixture<ConfigurationTests.Project>
{
    private readonly Project project;

    public ConfigurationTests(Project project)
    {
        this.project = project;
        project.Reset();
    }

    /// <summary>Appsettings complete from options classes and lead to and from where they are read, and a key nothing
    /// gives is warned of with its fixes.</summary>
    [AvaloniaFact]
    public void An_apps_settings_complete_lead_to_their_reads_and_are_checked()
    {
        Flow.Step(nameof(Appsettings_completes_a_section_s_keys_from_its_options_class_and_an_enum_s_names),
            Appsettings_completes_a_section_s_keys_from_its_options_class_and_an_enum_s_names);
        OpenWindows.CloseAll();
        project.Reset();
        Flow.Step(nameof(A_key_nothing_gives_is_warned_of_and_its_fixes_set_it_in_appsettings_or_user_secrets),
            A_key_nothing_gives_is_warned_of_and_its_fixes_set_it_in_appsettings_or_user_secrets);
        OpenWindows.CloseAll();
        project.Reset();
        Flow.Step(nameof(Manage_User_Secrets_gives_the_project_its_secrets_and_opens_them),
            Manage_User_Secrets_gives_the_project_its_secrets_and_opens_them);
        OpenWindows.CloseAll();
        project.Reset();
        Flow.Step(nameof(Go_to_Declaration_goes_from_a_key_to_its_property_and_from_a_read_to_where_it_is_given),
            Go_to_Declaration_goes_from_a_key_to_its_property_and_from_a_read_to_where_it_is_given);
        OpenWindows.CloseAll();
        project.Reset();
        Flow.Step(nameof(Go_to_Declaration_from_a_key_asks_no_other_language_once_the_text_is_made_shorter_before_the_answer),
            Go_to_Declaration_from_a_key_asks_no_other_language_once_the_text_is_made_shorter_before_the_answer);
        OpenWindows.CloseAll();
        project.Reset();
        Flow.Step(nameof(A_file_the_code_adds_to_its_configuration_takes_comments_and_trailing_commas_where_another_json_marks_them),
            A_file_the_code_adds_to_its_configuration_takes_comments_and_trailing_commas_where_another_json_marks_them);
    }

    /// <summary>A configuration read is checked against the programs that run its code, once their projects are
    /// evaluated.</summary>
    [AvaloniaFact]
    public void A_read_is_checked_against_the_programs_that_run_it()
    {
        Flow.Step(nameof(A_library_s_read_is_checked_against_the_programs_that_reference_it),
            A_library_s_read_is_checked_against_the_programs_that_reference_it);
        OpenWindows.CloseAll();
        project.Reset();
        Flow.Step(nameof(A_library_no_program_references_is_warned_of_no_key), A_library_no_program_references_is_warned_of_no_key);
        OpenWindows.CloseAll();
        project.Reset();
        project.Reset();
        Flow.Step(nameof(A_read_pulled_before_its_projects_are_evaluated_is_warned_of_once_they_are),
            A_read_pulled_before_its_projects_are_evaluated_is_warned_of_once_they_are);
        OpenWindows.CloseAll();
        project.Reset();
        Flow.Step(nameof(A_test_s_read_is_checked_against_the_settings_of_the_app_it_tests_too), A_test_s_read_is_checked_against_the_settings_of_the_app_it_tests_too);
        OpenWindows.CloseAll();
        project.Reset();
        Flow.Step(nameof(A_section_nothing_gives_is_added_with_its_options_names_and_no_warning_stays_where_code_gives_configuration),
            A_section_nothing_gives_is_added_with_its_options_names_and_no_warning_stays_where_code_gives_configuration);
        OpenWindows.CloseAll();
        project.Reset();
    }

    /// <summary>A test project reads what the app it tests is given: a key Shop's appsettings.json gives is warned of in no
    /// test of Shop's, one neither gives is.</summary>
    private void A_test_s_read_is_checked_against_the_settings_of_the_app_it_tests_too()
    {
        MainWindow window = project.Open(project.PathOf("Shop.Tests/Reads.cs"));
        try
        {
            Ui.WaitFor(() => Ungiven(window).SetEquals(["Shop:Nowhere"]), () => $"the key neither the test nor Shop is given, and only it, to be warned of: {Marked(window)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A section GetRequiredSection wants and nothing gives (#3640): its fix adds the options class's own names, asking
    /// nothing, a secret's to the user secrets and the rest to appsettings.json, one undo step; the warning goes then; a .env file above the program gives it too, by
    /// its names' <c>__</c>; and once the code adds a source of its own, or sets an environment variable, nothing is claimed.</summary>
    private void A_section_nothing_gives_is_added_with_its_options_names_and_no_warning_stays_where_code_gives_configuration()
    {
        const string Section = "ADMIN_USER_SEED_OPTIONS";
        string settings = project.PathOf("Seeder/appsettings.json");
        string env = project.PathOf(".env");
        string projectFile = project.PathOf("Seeder/Seeder.csproj");
        string writtenProject = File.ReadAllText(projectFile);
        string? secretsId = null;
        MainWindow window = project.Open(project.PathOf("Seeder/Program.cs"));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            void Warned(bool wanted, string when) =>
                Ui.WaitFor(() => Ungiven(window).SetEquals(wanted ? [Section] : []), () => $"the section {(wanted ? "to be warned of" : "not to be warned of")} {when}: {Marked(window)}");

            Warned(true, "while nothing gives it");
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "GetRequiredSection(\"ADMIN");
            Ui.Run(window, AppActions.QuickFix);
            string fix = Passenger.App.CSharp.AssistWords.AddSectionTo(section: Words.Verbatim(Section), where: Passenger.App.CSharp.AssistWords.SettingsAndSecretsFiles).English;
            Ui.WaitFor(() => window.Assist.Offered.Contains(fix), () => $"{fix} to be offered: {string.Join("; ", window.Assist.Offered)}");
            Assert.Equal(fix, window.Assist.Offered[0]);
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => File.Exists(settings), $"the section to be added to a new appsettings.json ({window.Status})");
            Assert.Equal("{\n  \"ADMIN_USER_SEED_OPTIONS\": {\n    \"USER_NAME\": \"\",\n    \"Retries\": 3,\n    \"Mail\": {\n      \"Host\": \"localhost\"\n    }\n  }\n}\n",
                File.ReadAllText(settings).ReplaceLineEndings("\n"));
            Ui.WaitFor(() => ProjectEditsPropertyIn(File.ReadAllText(projectFile)) is not null, "the program to be given a UserSecretsId for the password");
            secretsId = ProjectEditsPropertyIn(File.ReadAllText(projectFile))!;
            string secrets = Path.Combine(TestRun.UserSecrets, secretsId, "secrets.json");
            Ui.WaitFor(() => File.Exists(secrets), "the password's name to be kept in the user secrets");
            Assert.Equal([$"{Section}:Password="], ConfigurationKeys.Of(File.ReadAllText(secrets)).Select(k => $"{k.Key}={k.Value}"));
            TestRun.OnlyThePersons(secrets, folderToo: true);
            Assert.Equal(Passenger.App.CSharp.AssistWords.AddedKeyTo(Words.Verbatim(Section), Words.Verbatim("Seeder"), "both", "given").Shown, window.Status);
            Warned(false, "once appsettings.json and the user secrets hold it");
            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => !File.Exists(settings) && !File.Exists(secrets) && File.ReadAllText(projectFile) == writtenProject,
                "one undo to take away both files it made and the UserSecretsId");
            Warned(true, "once undo took it away");

            File.WriteAllText(env, "# kept out of Git\nexport ADMIN_USER_SEED_OPTIONS__USER_NAME='amy'\n");
            Warned(false, "once the solution's .env gives a key of it");
            File.Delete(env);
            Warned(true, "once the .env is gone");

            foreach (string given in new[] { "builder.Configuration.AddInMemoryCollection([]);", "Environment.SetEnvironmentVariable(\"SEED\", \"1\");", "builder.Configuration[\"Other\"] = \"1\";" })
            {
                CodeEditor editor = window.EditorArea.CodeEditor;
                string text = editor.Document.Snapshot.ToString();
                int at = text.IndexOf("var seed", StringComparison.Ordinal);
                editor.ApplyEdits([new TextEdit(at, 0, given + "\n")]);
                Warned(false, $"where the code gives configuration itself, by {given}");
                editor.ApplyEdits([new TextEdit(at, given.Length + 1, string.Empty)]);
                Warned(true, $"once {given} is gone");
            }
        }
        finally
        {
            window.Close();
            File.Delete(env);
            if (secretsId is not null && Directory.Exists(Path.Combine(TestRun.UserSecrets, secretsId)))
            {
                Directory.Delete(Path.Combine(TestRun.UserSecrets, secretsId), recursive: true);
            }
        }
    }

    /// <summary>Completion in appsettings.json lists a section's keys from the options class bound to it (its
    /// properties, a renamed one by its configuration name, a nested class's) and from the code's reads, leaving out
    /// those the object has, the first key's card beside the list as it opens; a bool's key goes in with its value, and an
    /// enum's value offers its names. A key's card says what the code reads it as, a comment begun above it (a lone '/' so
    /// far) leaving it read as ever.</summary>
    private void Appsettings_completes_a_section_s_keys_from_its_options_class_and_an_enum_s_names()
    {
        MainWindow window = project.Open(project.PathOf("Shop/appsettings.json"));
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            string card = Hover(window, "\"Region\"");
            Assert.True(card.Contains("Payments:Region: string (PaymentOptions.Region)", StringComparison.Ordinal), $"Region's card: {card}");
            card = Hover(window, "\"Mode\"");
            Assert.True(card.Contains("One of Test, Live", StringComparison.Ordinal), $"Mode's card: {card}");
            Ui.Press(window, "ESCAPE");
            Ui.PlaceAfter(editor, "\"Payments\": {");
            Ui.Run(window, AppActions.Complete);
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Enabled"), "the options class's keys to be offered in its section");
            (string first, string described) = Ui.FirstItemsCard(window);
            string read = window.Assist.CompletionDetails[0].Detail;
            Assert.True(described.Contains(read, StringComparison.Ordinal), $"{first}'s card as the list opened was to say what the code reads it as, {read}; it says {described}");
            IReadOnlyList<string> offered = window.Assist.CompletionLabels;
            foreach (string wanted in new[] { "Enabled", "Retry", "api_url", "ApiKey" })
            {
                Assert.True(offered.Contains(wanted), $"Payments' {wanted} was not offered: {string.Join(", ", offered)}");
            }
            foreach (string unwanted in new[] { "Region", "Mode", "Endpoints", "ApiUrl", "Banner", "Host" })
            {
                Assert.False(offered.Contains(unwanted), $"{unwanted} was offered in Payments, which has it already or never reads it: {string.Join(", ", offered)}");
            }
            Ui.Press(window, "ESCAPE");

            Ui.PlaceAfter(editor, "\"Mode\": ");
            Ui.Run(window, AppActions.Complete);
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Live"), "the enum's names to be offered as Mode's value");
            Assert.Contains("Test", window.Assist.CompletionLabels);
            Ui.Press(window, "ESCAPE");

            Ui.PlaceAfter(editor, "\"Mail\": {");
            Ui.Run(window, AppActions.Complete);
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Port"), "MailOptions' Port to be offered");
            Assert.DoesNotContain("Host", window.Assist.CompletionLabels);
            Ui.Press(window, "ENTER");
            Ui.Settle();
            Assert.Contains("\"Mail\": {\"Port\": 0,", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

            Ui.PlaceAfter(editor, "\"Payments\": {");
            Ui.Type(window, "SLASH", "/");
            card = Hover(window, "\"Region\"");
            Assert.True(card.Contains("Payments:Region: string", StringComparison.Ordinal), $"Region's card below a lone '/': {card}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Go to Declaration from a key in appsettings.json goes to the options property it sets, an agent's
    /// definition too, and from its section to where the section is bound; from a read in C# it goes to where
    /// appsettings.json gives the key.</summary>
    private void Go_to_Declaration_goes_from_a_key_to_its_property_and_from_a_read_to_where_it_is_given()
    {
        WebLanguagesTests.SkipWithoutNode();
        MainWindow window = project.Open(project.PathOf("Shop/appsettings.json"));
        try
        {
            GoesTo(window, "\"Ho", "Options.cs", "public string Host");
            window.OpenFile(project.PathOf("Shop/appsettings.json"));
            Ui.Settle();
            GoesTo(window, "\"Ma", "Program.cs", "BindConfiguration(\"Mail\")");
            window.OpenFile(project.PathOf("Shop/Program.cs"));
            Ui.Settle();
            GoesTo(window, "Configuration[\"Payments:Reg", "appsettings.json", "\"Region\": \"eu\"");

            int line = Project.Settings.Split('\n').ToList().FindIndex(l => l.Contains("\"Host\"", StringComparison.Ordinal)) + 1;
            Passenger.App.Mcp.PassengerTools agent = new(window);
            IReadOnlyList<Passenger.App.Mcp.Place> places = Ui.Await(agent.Definition("Shop/appsettings.json", line, 7), "an agent's definition of Mail:Host");
            Passenger.App.Mcp.Place place = Assert.Single(places);
            Assert.True(place.Path.EndsWith("Options.cs", StringComparison.Ordinal) && place.Text.Contains("public string Host", StringComparison.Ordinal),
                $"The agent's definition of Mail:Host went to {place.Path}:{place.Line}: {place.Text}");
        }
        finally
        {
            window.Close();
        }

        static void GoesTo(MainWindow window, string after, string file, string line)
        {
            Ui.PlaceAfter(window.EditorArea.CodeEditor, after);
            Ui.Run(window, AppActions.GoToDeclaration);
            Ui.WaitFor(() => window.EditorArea.Active?.Name == file, $"Go to Declaration on {after}… to open {file} ({window.Status})");
            CodeEditor editor = window.EditorArea.CodeEditor;
            string landed = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
            Assert.True(landed.Contains(line, StringComparison.Ordinal), $"Go to Declaration on {after}… landed on: {landed}");
        }
    }

    /// <summary>What a key's property is asked of C#'s server: the text cut short before it answers, the ask ends there, with
    /// no language after it asked of a place past the text's end, nothing said, nothing gone to and no error (#3528).</summary>
    private void Go_to_Declaration_from_a_key_asks_no_other_language_once_the_text_is_made_shorter_before_the_answer()
    {
        WebLanguagesTests.SkipWithoutNode();
        MainWindow window = project.Open(project.PathOf("Shop/appsettings.json"));
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, "\"Ho");
            Ui.Settle();
            Task held = window.CSharpService!.Session!.Server.HoldNextAnswer(Passenger.Lsp.LspMethods.DispatchExtensionMessage,
                parameters => parameters is Passenger.Lsp.RoslynExtension.DispatchWorkspaceMessageParams { MessageName: Passenger.Roslyn.Extension.Handlers.ConnectionReads }, answered.Task);
            Ui.Run(window, AppActions.GoToDeclaration, settle: false);
            Ui.PumpUntil(() => held.IsCompleted, "the server's answer of what reads the key to be held");
            (string? status, int errors) = (window.Status, IdeErrors.Errors.Count);
            editor.ApplyEdits([new TextEdit(2, editor.Document.Snapshot.Length - 2, string.Empty)]);
            answered.TrySetResult();
            Ui.Settle();
            Assert.True(window.Status == status && IdeErrors.Errors.Count == errors && window.EditorArea.Active?.Name == "appsettings.json",
                $"Go to Declaration asked of text since cut short went on: says \"{window.Status}\" where it said \"{status}\", shows {window.EditorArea.Active?.Name}; {string.Join("; ", IdeErrors.Errors.Skip(errors))}");
            Ui.Run(window, EditorActions.Undo);
        }
        finally
        {
            answered.TrySetResult();
            window.Close();
        }
    }

    /// <summary>logger.json, which Shop's code adds to its configuration (AddJsonFile), takes a comment and a trailing comma
    /// unmarked once the code is read, as .NET's configuration reads them, where data.json beside it, which nothing reads as
    /// configuration, marks both.</summary>
    private void A_file_the_code_adds_to_its_configuration_takes_comments_and_trailing_commas_where_another_json_marks_them()
    {
        WebLanguagesTests.SkipWithoutNode();
        MainWindow window = project.Open(project.PathOf("Shop/data.json"));
        try
        {
            OpenDocument data = window.EditorArea.Active!;
            Ui.WaitFor(() => data.Markers.Count >= 2, () => $"data.json's comment and trailing comma to be marked, where it has {Said(data)}");
            window.OpenFile(project.PathOf("Shop/logger.json"));
            Ui.Settle();
            OpenDocument logger = window.EditorArea.Active!;
            Ui.WaitFor(() => window.Session.Web?.For(logger) is { Configuration: true, Serving: true } && !logger.IsChecking && logger.Markers.Count == 0,
                () => $"logger.json, which Shop's code adds to its configuration, to be read as configuration ({window.Session.Web?.For(logger)?.LanguageId}) "
                    + $"with nothing marked, where it has {Said(logger)}");
            Assert.True(window.Session.Web?.For(data) is { Configuration: false } && data.Markers.Count >= 2,
                $"data.json, which nothing reads as configuration, was read as configuration or lost its marks: {Said(data)}");
        }
        finally
        {
            window.Close();
        }

        static string Said(OpenDocument document) => document.Markers.Count == 0 ? "nothing marked" : string.Join("; ", document.Markers.Select(m => m.Message));
    }

    /// <summary>A read of a key nothing the app runs with gives is warned of where the key is written; one with a default, one
    /// checked for null, a value type's, one a launch profile gives and one a file the code adds gives (logger.json) are not.
    /// Its fix sets it in appsettings.json, or for a secret's name (masked as typed) in user secrets (on macOS and Linux the
    /// person's alone), giving the project a UserSecretsId first, each one undo step leaving no folder it made; the warning goes
    /// once the key is given. An agent's code_actions lists the same fix first and apply_code_action makes it with the value given as name.</summary>
    private void A_key_nothing_gives_is_warned_of_and_its_fixes_set_it_in_appsettings_or_user_secrets()
    {
        string settings = project.PathOf("Shop/appsettings.json");
        string projectFile = project.PathOf("Shop/Shop.csproj");
        string writtenSettings = File.ReadAllText(settings);
        string writtenProject = File.ReadAllText(projectFile);
        MainWindow window = project.Open(project.PathOf("Shop/Program.cs"));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string? secretsId = null;
        try
        {
            Ui.WaitFor(() => Missing(window).SetEquals(["Payments:ApiKey", "Shop:Banner"]),
                $"the keys nothing gives, and only those, to be warned of: {string.Join(", ", Missing(window))}");

            Set(window, "Shop:Ban", "Add Shop:Banner to appsettings.json…", secret: false, "Welcome");
            Ui.WaitFor(() => File.ReadAllText(settings).Contains("\"Banner\": \"Welcome\"", StringComparison.Ordinal), "the key to be set in appsettings.json");
            Assert.Equal(writtenSettings.Replace("\"Host\": \"smtp.example\"\n  }\n", "\"Host\": \"smtp.example\"\n  },\n  \"Shop\": {\n    \"Banner\": \"Welcome\"\n  }\n",
                StringComparison.Ordinal), File.ReadAllText(settings));
            Ui.WaitFor(() => Missing(window).SetEquals(["Payments:ApiKey"]), "the warning to go once appsettings.json gives the key");
            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(settings) == writtenSettings, "undo to take the key back out of appsettings.json");

            Set(window, "\"Payments:ApiK", "Add Payments:ApiKey to user secrets…", secret: true, "s3cret-value");
            Ui.WaitFor(() => ProjectEditsPropertyIn(File.ReadAllText(projectFile)) is not null, "the project to be given a UserSecretsId");
            secretsId = ProjectEditsPropertyIn(File.ReadAllText(projectFile))!;
            string secrets = Path.Combine(TestRun.UserSecrets, secretsId, "secrets.json");
            Ui.WaitFor(() => File.Exists(secrets) && File.ReadAllText(secrets).Contains("\"Payments:ApiKey\": \"s3cret-value\"", StringComparison.Ordinal),
                "the secret to be kept in the project's user secrets, in the run's own folder");
            TestRun.OnlyThePersons(secrets, folderToo: true);
            // Shop:Banner's, which undo brought back, stays.
            Ui.WaitFor(() => Missing(window).SetEquals(["Shop:Banner"]), $"the secret's warning to go once user secrets give it: {string.Join(", ", Missing(window))}");
            Assert.DoesNotContain("s3cret-value", window.Status ?? string.Empty, StringComparison.Ordinal);
            string card = Hover(window, "Payments:ApiKey\"");
            Assert.True(card.Contains("user secrets = ••••••", StringComparison.Ordinal) && !card.Contains("s3cret-value", StringComparison.Ordinal),
                $"The read's card did not say the user secret masked: {card}");
            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(projectFile) == writtenProject && !File.Exists(secrets), "undo to take back the UserSecretsId and the secrets it made");
            Assert.False(Directory.Exists(Path.GetDirectoryName(secrets)), "Undo left the folder it made for the user secrets");

            Ui.WaitFor(() => Missing(window).Contains("Shop:Banner"), "the warning to come back once undo took the key away");
            Passenger.App.Mcp.PassengerTools agent = new(window);
            string text = File.ReadAllText(project.PathOf("Shop/Program.cs"));
            int at = text.IndexOf("Shop:Ban", StringComparison.Ordinal) + "Shop:Ban".Length;
            int line = text[..at].Count(c => c == '\n') + 1;
            int column = at - text.LastIndexOf('\n', at - 1);
            IReadOnlyList<string> actions = Ui.Await(agent.CodeActions("Shop/Program.cs", line, column), "the code actions an agent asks for");
            Assert.Equal("Add Shop:Banner to appsettings.json… [quickfix]", actions[0]);
            string applied = Ui.Await(agent.ApplyCodeAction("Shop/Program.cs", line, column, "Add Shop:Banner to appsettings.json…", name: "Hi"), "the agent's fix made");
            Assert.Equal("Added Shop:Banner to Shop's appsettings.json", applied);
            Assert.Contains("\"Banner\": \"Hi\"", File.ReadAllText(settings), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            if (secretsId is not null && Directory.Exists(Path.Combine(TestRun.UserSecrets, secretsId)))
            {
                Directory.Delete(Path.Combine(TestRun.UserSecrets, secretsId), recursive: true);
            }
        }
    }

    /// <summary>On Windows a key's fix whose write to appsettings.json, not open, waits for another program holding the file
    /// says meanwhile that it waits for that file, never that it added the key; once the program lets go the key is in the
    /// file and the fix says it added it.</summary>
    [AvaloniaFact]
    public void A_key_set_in_an_appsettings_json_another_program_holds_says_it_waits_and_added_once_the_file_is_let_go()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string settings = project.PathOf("Shop/appsettings.json");
        MainWindow window = project.Open(project.PathOf("Shop/Program.cs"));
        List<string> said = [];
        try
        {
            Ui.WaitFor(() => Missing(window).Contains("Shop:Banner"), "Shop:Banner, which nothing gives, to be warned of");
            using IDisposable following = Ui.FollowStatus(window, said);
            using (new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Set(window, "Shop:Ban", "Add Shop:Banner to appsettings.json…", secret: false, "Welcome", settle: false);
                Ui.PumpUntil(() => said.Any(s => s.StartsWith("Waiting", StringComparison.Ordinal) || s.StartsWith("Added", StringComparison.Ordinal)),
                    "the fix to say it waits for the held appsettings.json");
                Assert.DoesNotContain("Banner", File.ReadAllText(settings), StringComparison.Ordinal);
            }
            static bool Ended(string status) => status.StartsWith("Added", StringComparison.Ordinal) || status.Contains("could not be written", StringComparison.Ordinal);
            Ui.PumpUntil(() => said.Any(Ended), "the fix to say it added the key once appsettings.json was let go");
            Assert.Equal(["Waiting for appsettings.json to be saved…", "Added Shop:Banner to Shop's appsettings.json"],
                said.Where(s => s.StartsWith("Waiting", StringComparison.Ordinal) || Ended(s)));
            Assert.Contains("\"Banner\": \"Welcome\"", File.ReadAllText(settings), StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(settings)!, "*" + Passenger.Text.FileText.SaveSuffix));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A key's fix chosen at the code after <paramref name="after"/>, first of those offered unless said otherwise,
    /// its value typed into the box it asks with (masked for a secret) and given; settled after, unless asked not to.</summary>
    private static void Set(MainWindow window, string after, string fix, bool secret, string value, bool settle = true, bool first = true)
    {
        Ui.PlaceAfter(window.EditorArea.CodeEditor, after);
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains(fix), () => $"{fix} to be offered: {string.Join("; ", window.Assist.Offered)}");
        if (first)
        {
            Assert.Equal(fix, window.Assist.Offered[0]);
        }
        for (int down = window.Assist.Offered.ToList().IndexOf(fix); down > 0; down--)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), $"{fix} to ask for the value");
        ConfirmDialog dialog = DialogButtonsTests.Check(Assert.Single(window.OwnedWindows.OfType<ConfirmDialog>()));
        TextBox box = Assert.Single(dialog.GetVisualDescendants().OfType<TextBox>());
        Assert.True(secret == (box.PasswordChar != default), $"{fix}'s box {(secret ? "shows a secret as it is typed" : "masks a value that is no secret")}");
        dialog.KeyTextInput(value);
        Ui.Press(dialog, "ENTER", settle);
    }

    /// <summary>The keys the open file's reads are warned of as nothing the programs named running it giving them.</summary>
    private static HashSet<string> Missing(MainWindow window, string programs = "Shop") => [.. window.EditorArea.Active!.Markers
        .Where(m => m.Message.StartsWith($"Nothing {programs} runs with gives the configuration key '", StringComparison.Ordinal)).Select(m => m.Message.Split('\'')[1])];

    /// <summary>The keys the open C# file's configuration warnings say nothing gives, read from each warning's own data.</summary>
    private static HashSet<string> Ungiven(MainWindow window) => [.. window.CSharpService?.For(window.EditorArea.Active!)?.Diagnostics
        .Where(d => d.Source == "Passenger.Configuration" && d.Data is { ValueKind: JsonValueKind.Object })
        .Select(d => d.Data!.Value.GetProperty("Key").GetString()!) ?? []];

    /// <summary>The open file's markers, as a wait that gave up says them.</summary>
    private static string Marked(MainWindow window) => string.Join(" | ", window.EditorArea.Active?.Markers.Select(m => m.Message) ?? []);

    /// <summary>A library's read is checked against what runs it, Admin and Shop, never its own folder, each in the
    /// environment a run of it runs in: a key Shop's appsettings.json gives is not warned of, one neither gives is, naming
    /// both, Admin's appsettings.Development.json giving nothing as nothing runs Admin in Development. The given key's card
    /// and Go to Declaration go to Shop's appsettings.json, which completes the library's keys; the missing key's fixes
    /// offer each program's appsettings.json, and Shop's sets it there, after which the warning goes.</summary>
    private void A_library_s_read_is_checked_against_the_programs_that_reference_it()
    {
        string settings = project.PathOf("Shop/appsettings.json");
        MainWindow window = project.Open(project.PathOf("Catalog/CatalogSettings.cs"));
        try
        {
            Ui.WaitFor(() => Missing(window, "Admin or Shop").SetEquals(["Catalog:Sale"]),
                () => $"Catalog:Sale, which neither program gives in the environment it runs in (Admin's appsettings.Development.json aside, as nothing runs Admin in Development), "
                    + $"and only it, to be warned of, naming both: {Marked(window)}");
            string card = Hover(window, "Catalog:Title\"");
            Assert.True(card.Contains("Shop's appsettings.json = Spring", StringComparison.Ordinal), $"Catalog:Title's card: {card}");

            Ui.PlaceAfter(window.EditorArea.CodeEditor, "Catalog:Tit");
            Ui.Run(window, AppActions.GoToDeclaration);
            Ui.WaitFor(() => window.EditorArea.Active is { } shown && PathNames.Same(shown.Path, PathNames.Canonical(settings)),
                () => $"Go to Declaration on Catalog:Title to open Shop's appsettings.json ({window.EditorArea.Active?.Path}, {window.Status})");
            CodeEditor editor = window.EditorArea.CodeEditor;
            Assert.Contains("\"Title\": \"Spring\"", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line), StringComparison.Ordinal);

            Ui.PlaceAfter(editor, "\"Catalog\": {");
            Ui.Run(window, AppActions.Complete);
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Sale"), () => $"the library's Catalog:Sale to be offered in Shop's appsettings.json: {string.Join(", ", window.Assist.CompletionLabels)}");
            Assert.DoesNotContain("Title", window.Assist.CompletionLabels);
            Ui.Press(window, "ESCAPE");

            window.OpenFile(project.PathOf("Catalog/CatalogSettings.cs"));
            Ui.Settle();
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "Catalog:Sa");
            Ui.Run(window, AppActions.QuickFix);
            Ui.WaitFor(() => window.Assist.Offered.Contains("Add Catalog:Sale to Admin's appsettings.json…") && window.Assist.Offered.Contains("Add Catalog:Sale to Shop's appsettings.json…"),
                () => $"each program's fix to be offered: {string.Join("; ", window.Assist.Offered)}");
            Assert.DoesNotContain("Add Catalog:Sale to appsettings.json…", window.Assist.Offered);
            Ui.Press(window, "ESCAPE");
            Set(window, "Catalog:Sa", "Add Catalog:Sale to Shop's appsettings.json…", secret: false, "Summer", first: false);
            // Go to Declaration left Shop's appsettings.json open, so the fix changes it as the editor has it.
            OpenDocument shop = window.EditorArea.Documents.First(d => PathNames.Same(d.Path, PathNames.Canonical(settings)));
            Ui.WaitFor(() => shop.Text.Snapshot.ToString().Contains("\"Sale\": \"Summer\"", StringComparison.Ordinal), "the key to be set in Shop's appsettings.json");
            Assert.False(File.Exists(project.PathOf("Admin/appsettings.json")), "Admin was given an appsettings.json, though Shop's fix was chosen");
            Ui.WaitFor(() => Missing(window, "Admin or Shop").Count == 0, () => $"the warning to go once Shop's appsettings.json gives the key: {Marked(window)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A library no program of the folder references runs with no configuration Passenger can know, so a read of a
    /// key nothing gives is warned of nothing, its own folder never taken for a program's.</summary>
    private void A_library_no_program_references_is_warned_of_no_key()
    {
        MainWindow window = project.Open(project.PathOf("Tools/ToolSettings.cs"));
        try
        {
            Ui.WaitFor(() => window.EditorArea.Active!.Markers.Any(m => m.Message.Contains("CS0219", StringComparison.Ordinal)),
                () => $"the compiler's warning of the unused variable, pulled with Passenger's own: {Marked(window)}");
            string[] warned = [.. window.EditorArea.Active!.Markers.Select(m => m.Message).Where(m => m.Contains("the configuration key", StringComparison.Ordinal))];
            Assert.True(warned.Length == 0, $"A library no program runs was warned of a key, its own folder taken for a program's: {string.Join(" | ", warned)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A file pulled before the programs running its code are known, its projects not yet evaluated, is warned of the
    /// keys nothing gives once they are: the configuration's check runs again as the evaluations land, whether or not the
    /// server says its diagnostics moved, which a warm server whose projects loaded long since never does. The files the
    /// programs' code adds to its configuration are read again as the programs become known, so Program.cs's read of a key
    /// only logger.json gives is not warned of.</summary>
    private void A_read_pulled_before_its_projects_are_evaluated_is_warned_of_once_they_are()
    {
        TaskCompletionSource evaluated = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource checkedOnce = new(TaskCreationOptions.RunContinuationsAsynchronously);
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, WarmServer = project.Server };
        window.Show();
        window.OpenFolder(project.Folder);
        // Held before the first round asks the host, which it does only after its own work on the thread pool.
        Task held = window.Session.Models.HoldEvaluation(PathNames.Canonical(project.PathOf("Shop/Shop.csproj")), evaluated.Task);
        window.OpenFile(project.PathOf("Shop/Reader.Reads.cs"));
        try
        {
            Ui.PumpUntil(() => window.CSharpService is not null, "the window's C# service", TimeSpan.FromMinutes(1));
            window.CSharpService!.HoldRefreshes(checkedOnce.Task);
            // Pumped, not settled: the round held is the window's background work until let go.
            Ui.PumpUntil(() => held.IsCompleted, "the first round to hold Shop's evaluation", TimeSpan.FromMinutes(1));
            Ui.PumpUntil(() => Marked(window).Contains("CS0219", StringComparison.Ordinal), "the compiler's warning of the unused variable, pulled with Passenger's own",
                TimeSpan.FromMinutes(3));
            Assert.True(window.Session.Projects.All(p => p.Evaluated is null) && Missing(window).Count == 0,
                $"The file was pulled with its projects evaluated or a key warned of: {Marked(window)}");
            evaluated.SetResult();
            Ui.WaitFor(() => Missing(window).SetEquals(["Reader:Motto"]), () => $"the key nothing gives to be warned of once Shop is evaluated: {Marked(window)}");
            window.OpenFile(project.PathOf("Shop/Program.cs"));
            Ui.WaitFor(() => window.EditorArea.Active?.Name == "Program.cs" && Ungiven(window).SetEquals(["Payments:ApiKey", "Shop:Banner"]),
                () => $"the keys nothing gives, and not Logging:Level, which logger.json gives as Shop's code adds it, to be warned of once Shop is evaluated: {Marked(window)}");
        }
        finally
        {
            evaluated.TrySetResult();
            checkedOnce.TrySetResult();
            window.Close();
        }
    }

    /// <summary>Manage User Secrets on the project's row gives a project with none a UserSecretsId and opens its secrets.json,
    /// made in the run's own user secrets folder, never the person's, on macOS and Linux theirs alone; its keys complete there
    /// as appsettings.json's do; a key dotnet user-secrets keeps in a terminal takes its read's warning away and the open file
    /// takes its text; a save leaves the file the person's alone however it was left; and asked again it opens the same file,
    /// the project left as it is.</summary>
    private void Manage_User_Secrets_gives_the_project_its_secrets_and_opens_them()
    {
        string projectFile = project.PathOf("Shop/Shop.csproj");
        MainWindow window = project.Open(project.PathOf("Shop/Program.cs"));
        string? secretsId = null;
        try
        {
            window.ExplorerView.Reveal(PathNames.Canonical(projectFile));
            Ui.Settle();
            ExplorerNode row = window.ExplorerView.Tree.Rows.First(r => r.Kind == NodeKind.Project && r.Path == PathNames.Canonical(projectFile));
            Ui.ChooseFromRowMenu(window, row, "Manage User Secrets");
            Ui.WaitFor(() => window.EditorArea.Active?.Name == "secrets.json", $"the project's secrets.json to open ({window.Status})");
            secretsId = ProjectEditsPropertyIn(File.ReadAllText(projectFile));
            Assert.True(Guid.TryParse(secretsId, out _), $"The project was not given a GUID for its UserSecretsId: {secretsId}");
            string secrets = PathNames.Canonical(Path.Combine(TestRun.UserSecrets, secretsId!, "secrets.json"));
            Assert.True(PathNames.Same(secrets, window.EditorArea.Active!.Path), $"The secrets opened are not under the run's own folder: {window.EditorArea.Active.Path}");
            Assert.Equal("{\n}\n", File.ReadAllText(secrets));

            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, "{");
            Ui.Run(window, AppActions.Complete);
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Payments"), "the code's sections to be offered in the project's secrets.json");
            foreach (string wanted in new[] { "Mail", "Shop", "Greeting" })
            {
                Assert.Contains(wanted, window.Assist.CompletionLabels);
            }
            Ui.Press(window, "ESCAPE");
            TestRun.OnlyThePersons(secrets, folderToo: true);

            // dotnet user-secrets in a terminal keeps a key the code reads: its warning goes and the open file takes its text.
            window.OpenFile(project.PathOf("Shop/Program.cs"));
            Ui.WaitFor(() => Missing(window).Contains("Payments:ApiKey"), () => $"Payments:ApiKey, which nothing gives yet, to be warned of: {Marked(window)}");
            Ui.WaitFor(() => window.Session.Secrets.Files.Contains(secrets), () => $"the project's new secrets to be watched: {string.Join(", ", window.Session.Secrets.Files)}");
            TestRun.SetUserSecret(secretsId!, "Payments:ApiKey", "fr0m-the-cli");
            Ui.WaitFor(() => !Missing(window).Contains("Payments:ApiKey"), () => $"the key's warning to go once dotnet user-secrets set it: {Marked(window)}");
            Ui.WaitFor(() => window.EditorArea.Find(secrets)?.Text.Snapshot.ToString().Contains("fr0m-the-cli", StringComparison.Ordinal) == true,
                "the open secrets.json to take the text dotnet user-secrets wrote");
            TestRun.OnlyThePersons(secrets, folderToo: true);
            // One an earlier Passenger left for any user to read is the person's alone again once saved.
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(secrets, File.GetUnixFileMode(secrets) | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }
            window.OpenFile(secrets);
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "{");
            window.KeyTextInput(" ");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => File.ReadAllText(secrets).StartsWith("{ ", StringComparison.Ordinal), () => $"the secrets saved: {File.ReadAllText(secrets)}");
            TestRun.OnlyThePersons(secrets, folderToo: true);

            string given = File.ReadAllText(projectFile);
            window.OpenFile(project.PathOf("Shop/Program.cs"));
            Ui.Settle();
            Ui.Run(window, AppActions.FindAction);
            window.KeyTextInput("Manage User Secrets");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.EditorArea.Active?.Name == "secrets.json", $"the same secrets.json to open again ({window.Status})");
            Assert.True(PathNames.Same(secrets, window.EditorArea.Active!.Path), $"Asked again, another secrets.json opened: {window.EditorArea.Active.Path}");
            Assert.Equal(given, File.ReadAllText(projectFile));
        }
        finally
        {
            window.Close();
            if (secretsId is not null && Directory.Exists(Path.Combine(TestRun.UserSecrets, secretsId)))
            {
                Directory.Delete(Path.Combine(TestRun.UserSecrets, secretsId), recursive: true);
            }
        }
    }

    private static string? ProjectEditsPropertyIn(string text) => ProjectEdits.PropertyIn(text, "UserSecretsId");

    /// <summary>The card shown with the pointer resting on some text of the editor's.</summary>
    private static string Hover(MainWindow window, string text)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.Press(window, "ESCAPE");
        window.MouseMove(new Point(0, 0), RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is null, "the last card to go");
        int at = editor.Document.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal) + 1;
        Ui.RestOn(editor, at);
        Ui.WaitFor(() => window.Assist.HoverText is not null, $"the card on {text}");
        return window.Assist.HoverText!;
    }

    public sealed class Project : SharedProject
    {
        internal const string Program = """
            var builder = WebApplication.CreateBuilder(args);
            builder.Configuration.AddJsonFile("logger.json", optional: true);
            builder.Services.Configure<PaymentOptions>(builder.Configuration.GetSection("Payments"));
            builder.Services.AddOptions<MailOptions>().BindConfiguration("Mail");
            var region = builder.Configuration["Payments:Region"];
            var key = builder.Configuration.GetValue<string>("Payments:ApiKey");
            var banner = builder.Configuration["Shop:Banner"];
            var theme = builder.Configuration["Shop:Theme"];
            var greeting = builder.Configuration["Greeting"] ?? "Hello";
            var port = builder.Configuration.GetValue<int>("Shop:Port");
            var mode = builder.Configuration["Shop:Mode"];
            var level = builder.Configuration["Logging:Level"];
            if (mode is null)
            {
                mode = "plain";
            }
            var app = builder.Build();
            app.MapGet("/", () => $"{region}{key}{banner}{theme}{greeting}{port}{mode}{level}");
            app.Run();

            """;

        internal const string Options = """
            using Microsoft.Extensions.Configuration;

            public enum PaymentMode
            {
                Test,
                Live,
            }

            public sealed class PaymentOptions
            {
                public string Region { get; set; } = "";
                public bool Enabled { get; set; }
                public PaymentMode Mode { get; set; }
                public RetryOptions Retry { get; set; } = new();
                public List<EndpointOptions> Endpoints { get; set; } = [];
                [ConfigurationKeyName("api_url")]
                public string? ApiUrl { get; set; }
            }

            public sealed class RetryOptions
            {
                public int Count { get; set; }
            }

            public sealed class EndpointOptions
            {
                public string Url { get; set; } = "";
            }

            public sealed class MailOptions
            {
                public string Host { get; set; } = "";
                public int Port { get; set; }
            }

            """;

        internal const string Settings = """
            {
              "Payments": {
                "Region": "eu",
                "Mode": "Test",
                "Endpoints": [
                  { "Url": "https://pay.example" }
                ]
              },
              "Catalog": {
                "Title": "Spring"
              },
              "Mail": {
                "Host": "smtp.example"
              }
            }

            """;

        public Project() : base("configuration-")
        {
            TestFolders.Write(Folder, "Shop.slnx", "<Solution><Project Path=\"Shop/Shop.csproj\" /><Project Path=\"Admin/Admin.csproj\" />"
                + "<Project Path=\"Catalog/Catalog.csproj\" /><Project Path=\"Tools/Tools.csproj\" />"
                + "<Project Path=\"Seeder/Seeder.csproj\" /><Project Path=\"Shop.Tests/Shop.Tests.csproj\" /></Solution>");
            const string Catalog = "<ItemGroup><ProjectReference Include=\"../Catalog/Catalog.csproj\" /></ItemGroup>";
            TestFolders.Write(Folder, "Shop/Shop.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>", "<Nullable>enable</Nullable>").With(Catalog));
            // A library both programs run, reading a key Shop's appsettings.json gives and one nothing does.
            const string Configured = "<ItemGroup><FrameworkReference Include=\"Microsoft.AspNetCore.App\" /></ItemGroup>";
            TestFolders.Write(Folder, "Catalog/Catalog.csproj", TestProjects.Library("<Nullable>enable</Nullable>").With(Configured));
            TestFolders.Write(Folder, "Catalog/CatalogSettings.cs", """
                using Microsoft.Extensions.Configuration;

                public sealed class CatalogSettings(IConfiguration configuration)
                {
                    public string? Title => configuration["Catalog:Title"];

                    public string? Sale => configuration["Catalog:Sale"];
                }

                """);
            TestFolders.Write(Folder, "Admin/Admin.csproj", TestProjects.Console().With(Catalog));
            TestFolders.Write(Folder, "Admin/Program.cs", "System.Console.WriteLine(\"admin\");\n");
            // Admin, which no launch profile runs, runs in Production, the host's own default, so this gives it nothing.
            TestFolders.Write(Folder, "Admin/appsettings.Development.json", "{\n  \"Catalog\": {\n    \"Sale\": \"Winter\"\n  }\n}\n");
            // A library no program references.
            TestFolders.Write(Folder, "Tools/Tools.csproj", TestProjects.Library("<Nullable>enable</Nullable>").With(Configured));
            TestFolders.Write(Folder, "Tools/ToolSettings.cs", """
                using Microsoft.Extensions.Configuration;

                public sealed class ToolSettings(IConfiguration configuration)
                {
                    public string? Motto()
                    {
                        int unused = 0;
                        return configuration["Tools:Motto"];
                    }
                }

                """);
            // A program that wants a whole section, which nothing gives.
            TestFolders.Write(Folder, "Seeder/Seeder.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>", "<Nullable>enable</Nullable>"));
            TestFolders.Write(Folder, "Seeder/Program.cs", """
                var builder = WebApplication.CreateBuilder(args);
                var seed = builder.Configuration.GetRequiredSection("ADMIN_USER_SEED_OPTIONS").Get<SeedOptions>();
                Console.WriteLine(seed);

                public sealed class SeedOptions
                {
                    [ConfigurationKeyName("USER_NAME")]
                    public string UserName { get; set; } = null!;
                    public string Password { get; set; } = "";
                    public int Retries { get; set; } = 3;
                    public TimeSpan Wait { get; set; } = TimeSpan.FromSeconds(5);
                    public SeedMail Mail { get; set; } = new();
                }

                public sealed class SeedMail
                {
                    public string Host { get; set; } = "localhost";
                    public int? Port { get; set; }
                }

                """);
            // Tests of Shop, which reads what Shop is given.
            TestFolders.Write(Folder, "Shop.Tests/Shop.Tests.csproj", TestProjects.Library("<Nullable>enable</Nullable>", "<IsTestProject>true</IsTestProject>")
                .With(Configured + "<ItemGroup><ProjectReference Include=\"../Shop/Shop.csproj\" /></ItemGroup>"));
            TestFolders.Write(Folder, "Shop.Tests/Reads.cs", """
                using Microsoft.Extensions.Configuration;

                public sealed class Reads(IConfiguration configuration)
                {
                    public string? Region => configuration["Payments:Region"];

                    public string? Nowhere => configuration["Shop:Nowhere"];
                }

                """);
            TestFolders.Write(Folder, "Shop/Program.cs", Program);
            TestFolders.Write(Folder, "Shop/Options.cs", Options);
            // A partial class whose configuration one file holds and the other reads, never naming it.
            TestFolders.Write(Folder, "Shop/Reader.cs", "public sealed partial class Reader(IConfiguration given)\n{\n    private readonly IConfiguration _config = given;\n}\n");
            TestFolders.Write(Folder, "Shop/Reader.Reads.cs",
                "public sealed partial class Reader\n{\n    public string? Motto()\n    {\n        int unused = 0;\n        return _config[\"Reader:Motto\"];\n    }\n}\n");
            TestFolders.Write(Folder, "Shop/appsettings.json", Settings);
            // One JSON file the code adds to its configuration, one it doesn't, each with a comment and a trailing comma.
            TestFolders.Write(Folder, "Shop/logger.json", "{\n  // Read as configuration.\n  \"Logging\": { \"Level\": \"Debug\", },\n}\n");
            TestFolders.Write(Folder, "Shop/data.json", "{\n  // Read as data.\n  \"Items\": [1, 2,],\n}\n");
            // A launch profile's variable gives Shop:Theme.
            TestFolders.Write(Folder, "Shop/Properties/launchSettings.json", """
                {
                  "profiles": {
                    "http": {
                      "commandName": "Project",
                      "applicationUrl": "http://localhost:5180",
                      "environmentVariables": {
                        "ASPNETCORE_ENVIRONMENT": "Development",
                        "Shop__Theme": "dark"
                      }
                    }
                  }
                }

                """);
        }

        /// <summary>Restored by the real path, by which Shop's and Admin's references reach Catalog and the solution's restore
        /// would not, so Catalog is never restored by two spellings at once.</summary>
        public override ValueTask InitializeAsync() => new(PrepareAsync(byRealPath: true));
    }
}
