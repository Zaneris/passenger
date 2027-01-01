using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

public sealed class AspireCodeHelpTests : IClassFixture<AspireCodeHelpTests.Project>
{
    private readonly Project project;

    public AspireCodeHelpTests(Project project)
    {
        this.project = project;
        project.Reset();
    }

    /// <summary>Code help over an AppHost's resources as one flow sharing a single warm window:
    /// AddProject and an identifier going to their declarations, a connection string to its AppHost line, a resource renamed
    /// everywhere under one Undo, parameters with no value marked and set where the AppHost reads them, a C# AppHost's names
    /// checked by the rule every AppHost's language takes, a TypeScript AppHost's resource names completed, checked and
    /// followed, and its parameter set in its Aspire secrets and its resource renamed with its service's reads.</summary>
    [AvaloniaFact]
    public void An_AppHosts_resources_are_navigated_renamed_and_their_parameters_set_where_the_AppHost_reads_them_undoably()
    {
        Flow.Step("a parameter set where its key is there with no value is written in its place and read as one key",
            A_parameter_set_where_its_key_is_there_with_no_value_is_written_in_its_place_and_read_as_one_key);
        MainWindow window = project.Open(project.PathOf("Host/Program.cs"));
        try
        {
            Flow.Step("addProject navigates to the real project but a resource identifier to its declaration", () =>
            {
                AddProject_navigates_to_the_real_project_but_a_resource_identifier_to_its_declaration(window);
                ResetWindow(window);
            });
            Flow.Step("a service s connection string or discovered service goes to the AppHost line declaring it", () =>
            {
                A_service_s_connection_string_or_discovered_service_goes_to_the_AppHost_line_declaring_it(window);
                ResetWindow(window);
            });
            Flow.Step("renaming a resource renames it in the AppHost and the services that read it and one undo takes it back", () =>
            {
                Renaming_a_resource_renames_it_in_the_AppHost_and_the_services_that_read_it_and_one_undo_takes_it_back(window);
                RewriteInWindow(window, ("Host/Program.cs", Project.Host), ("Api/Program.cs", Project.Service), ("Worker/Program.cs", Project.Worker));
            });
            Flow.Step("a parameter with no value is marked and its fix sets it in user secrets or appsettings and undo takes it back", () =>
            {
                A_parameter_with_no_value_is_marked_and_its_fix_sets_it_in_user_secrets_or_appsettings_and_undo_takes_it_back(window);
                ResetWindow(window);
            });
            Flow.Step("a parameter s value typed in appsettings and not saved takes its mark away", () =>
            {
                A_parameter_s_value_typed_in_appsettings_and_not_saved_takes_its_mark_away(window);
                ResetWindow(window);
            });
            Flow.Step("a parameter only settings files the AppHost never reads give is marked", () =>
            {
                A_parameter_only_settings_files_the_AppHost_never_reads_give_is_marked(window);
                ResetWindow(window);
            });
            Flow.Step("a parameter made optional or given by Aspire s secrets of its environment is not marked", () =>
            {
                A_parameter_made_optional_or_given_by_Aspire_s_secrets_of_its_environment_is_not_marked(window);
                ResetWindow(window);
            });
            Flow.Step("a C# AppHost warns of a name added twice where both run once and leaves a name Aspire refuses to Aspire s analyzer", () =>
            {
                A_CSharp_AppHost_warns_of_a_name_added_twice_where_both_run_once_and_leaves_a_name_Aspire_refuses_to_Aspire_s_analyzer(window);
                ResetWindow(window);
            });
            Flow.Step("a secret parameters fix gives an AppHost with no UserSecretsId one and keeps the value in its secrets", () =>
            {
                A_secret_parameters_fix_gives_an_AppHost_with_no_UserSecretsId_one_and_keeps_the_value_in_its_secrets(window);
                ResetWindow(window);
            });
            Flow.Step("a TypeScript AppHosts parameter is set in its Aspire secrets and a resource renamed with its services reads under one undo", () =>
                A_TypeScript_AppHosts_parameter_is_set_in_its_Aspire_secrets_and_a_resource_renamed_with_its_services_reads_under_one_undo(window));
        }
        finally
        {
            window.Close();
        }
        Flow.Step("an AppHost's file in an older 8-bit encoding names a project with letters outside ASCII", An_AppHosts_file_in_an_older_8_bit_encoding_names_a_project_with_letters_outside_ASCII);
        Flow.Step("a TypeScript AppHosts resource names are completed checked changed and followed",
            A_TypeScript_AppHosts_resource_names_are_completed_checked_changed_and_followed);
    }

    /// <summary>Connections as one flow sharing a single warm window: completion offering only
    /// connected resources and a warning's reference fix undone whole, in a C# AppHost and in TypeScript, a connection string
    /// no resource names warned of unless settings give it, a direct HttpClient address warned of with a stale fix writing
    /// nothing, an ambiguous AppHost or an unknown mutation accusing no service, generic and reordered AddProject calls sharing
    /// one graph, and a typing pause in a file no AppHost involves costing nothing of Aspire.</summary>
    [AvaloniaFact]
    public void A_services_connections_are_completed_and_warned_of_by_the_AppHosts_graph_never_accusing_a_service_it_cannot_read()
    {
        MainWindow window = project.Open(project.PathOf("Api/Program.cs"));
        try
        {
            Flow.Step("connection completion offers only connected resources and a connection warning offers a native reference fix undo takes back", () =>
            {
                Connection_completion_offers_only_connected_resources_and_a_connection_warning_offers_a_native_reference_fix_undo_takes_back(window);
                RewriteInWindow(window, ("OtherHost/Program.cs", Project.OtherHost));
            });
            Flow.Step("a C# service of a TypeScript AppHost has its connections completed warned of and its reference written in TypeScript", () =>
            {
                A_CSharp_service_of_a_TypeScript_AppHost_has_its_connections_completed_warned_of_and_its_reference_written_in_TypeScript(window);
                ResetWindow(window);
            });
            Flow.Step("a connection string no resource names is warned of unless settings give it and changed to the declared name near it", () =>
            {
                A_connection_string_no_resource_names_is_warned_of_unless_settings_give_it_and_changed_to_the_declared_name_near_it(window);
                RewriteInWindow(window, ("Api/Program.cs", Project.Service));
            });
            Flow.Step("a direct HttpClient address has a warning but a stale fix does not overwrite the AppHost", () =>
            {
                A_direct_HttpClient_address_has_a_warning_but_a_stale_fix_does_not_overwrite_the_AppHost(window);
                RewriteInWindow(window, ("Host/Program.cs", Project.Host));
            });
            Flow.Step("an ambiguous AppHost or unknown graph mutation does not accuse the service (false)", () =>
            {
                An_ambiguous_AppHost_or_unknown_graph_mutation_does_not_accuse_the_service(window, false);
                RewriteInWindow(window, ("OtherHost/Program.cs", Project.OtherHost));
            });
            Flow.Step("an ambiguous AppHost or unknown graph mutation does not accuse the service (true)", () =>
            {
                An_ambiguous_AppHost_or_unknown_graph_mutation_does_not_accuse_the_service(window, true);
                RewriteInWindow(window, ("Host/Program.cs", Project.Host));
            });
            Flow.Step("configuration resources share the semantic graph for generic and reordered named constant AddProject calls", () =>
            {
                Configuration_resources_share_the_semantic_graph_for_generic_and_reordered_named_constant_AddProject_calls(window);
                RewriteInWindow(window, ("Host/Program.cs", Project.Host));
            });
            Flow.Step("a typing pause in a file no AppHost involves costs nothing of Aspire", () =>
                A_typing_pause_in_a_file_no_AppHost_involves_costs_nothing_of_Aspire(window));
        }
        finally
        {
            window.Close();
        }
    }

    private void AddProject_navigates_to_the_real_project_but_a_resource_identifier_to_its_declaration(MainWindow window)
    {
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "AddProject<Projects.Ap");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Api.csproj", "AddProject to open Api.csproj, not generated metadata");
        Assert.True(PathNames.Same(PathNames.Canonical(project.PathOf("Api/Api.csproj")), window.EditorArea.Active!.Path));

        window.OpenFile(project.PathOf("Host/Program.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "WithReference(connec");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("Program.cs", window.EditorArea.Active!.Name);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Contains("var connected =", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line), StringComparison.Ordinal);
    }

    /// <summary>A connection string a service reads, by GetConnectionString or a ConnectionStrings: key, and a service
    /// it discovers, by an https+http:// address or a services: key, go to the AppHost line that declares the resource,
    /// at its name.</summary>
    private void A_service_s_connection_string_or_discovered_service_goes_to_the_AppHost_line_declaring_it(MainWindow window)
    {
        OpenEdited(window, "Api/Program.cs", Project.Service.Replace("builder.Build().Run();",
            "var keyed = builder.Configuration[\"ConnectionStrings:connected\"];\nvar section = builder.Configuration.GetSection(\"services:worker:http:0\");\nbuilder.Build().Run();", StringComparison.Ordinal));
        GoesTo(window, "GetConnectionString(\"conn", "var connected = builder.AddConnectionString(\"", "connected");
        GoesTo(window, "ConnectionStrings:conn", "var connected = builder.AddConnectionString(\"", "connected");
        GoesTo(window, "services:wor", "var worker = builder.AddProject<Projects.Worker>(\"", "worker");
        window.OpenFile(project.PathOf("Worker/Program.cs"));
        Ui.Settle();
        GoesTo(window, "https+http://ap", "var api = builder.AddProject<Projects.Api>(\"", "api");

        void GoesTo(MainWindow window, string after, string declaring, string name)
        {
            string from = window.EditorArea.Active!.Path;
            Ui.PlaceAfter(window.EditorArea.CodeEditor, after);
            Ui.Run(window, AppActions.GoToDeclaration);
            Ui.WaitFor(() => PathNames.Same(window.EditorArea.Active!.Path, PathNames.Canonical(project.PathOf("Host/Program.cs"))),
                $"Go to Declaration on {after}… to open the AppHost");
            CodeEditor editor = window.EditorArea.CodeEditor;
            string line = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
            Assert.True(line.StartsWith(declaring, StringComparison.Ordinal) && editor.CaretPosition.Column == declaring.Length
                && line[declaring.Length..].StartsWith(name, StringComparison.Ordinal),
                $"Go to Declaration on {after}… did not land at {name} where the AppHost declares it, but at column {editor.CaretPosition.Column + 1} of: {line}");
            window.OpenFile(from);
            Ui.Settle();
        }
    }

    /// <summary>Rename on a resource's name, where a service reads it or where the AppHost declares it, renames it in the
    /// AppHost and in every service that reads it (a connection string's name, a ConnectionStrings: key, a discovered
    /// service's address), and global undo takes the whole rename back; another resource's names stay as they were.</summary>
    private void Renaming_a_resource_renames_it_in_the_AppHost_and_the_services_that_read_it_and_one_undo_takes_it_back(MainWindow window)
    {
        RewriteInWindow(window, ("Worker/Program.cs", Project.Worker.Replace("builder.Build().Run();",
            "var store = builder.Configuration[\"ConnectionStrings:connected\"];\nbuilder.Build().Run();", StringComparison.Ordinal)));
        string[] files = ["Host/Program.cs", "Api/Program.cs", "Worker/Program.cs"];
        Dictionary<string, string> before = files.ToDictionary(f => f, f => File.ReadAllText(project.PathOf(f)));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        // Open, as a person works on them, so the server reads each edit as it is made rather than from the disk.
        window.OpenFile(project.PathOf("Host/Program.cs"));
        window.OpenFile(project.PathOf("Worker/Program.cs"));
        window.OpenFile(project.PathOf("Api/Program.cs"));
        Ui.Settle();
        Rename(window, "GetConnectionString(\"conn", "connected", "store");
        Ui.Run(window, AppActions.SaveAll);
        Assert.Contains("builder.AddConnectionString(\"store\")", File.ReadAllText(project.PathOf("Host/Program.cs")), StringComparison.Ordinal);
        Assert.Contains("GetConnectionString(\"store\")", File.ReadAllText(project.PathOf("Api/Program.cs")), StringComparison.Ordinal);
        Assert.Contains("GetConnectionString(\"db\")", File.ReadAllText(project.PathOf("Api/Program.cs")), StringComparison.Ordinal);
        Assert.Contains("[\"ConnectionStrings:store\"]", File.ReadAllText(project.PathOf("Worker/Program.cs")), StringComparison.Ordinal);

        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.Run(window, AppActions.SaveAll);
        foreach (string file in files)
        {
            Assert.True(File.ReadAllText(project.PathOf(file)) == before[file], $"Undo of the rename left {file} changed:\n{File.ReadAllText(project.PathOf(file))}");
        }

        window.OpenFile(project.PathOf("Host/Program.cs"));
        Ui.Settle();
        Rename(window, "AddProject<Projects.Api>(\"a", "api", "backend");
        Ui.Run(window, AppActions.SaveAll);
        Assert.Contains("AddProject<Projects.Api>(\"backend\")", File.ReadAllText(project.PathOf("Host/Program.cs")), StringComparison.Ordinal);
        Assert.Contains("\"https+http://backend\"", File.ReadAllText(project.PathOf("Worker/Program.cs")), StringComparison.Ordinal);
    }

    /// <summary>Rename at the caret placed after some text, from the resource <paramref name="old"/> to <paramref name="name"/>,
    /// held to having renamed it.</summary>
    private static void Rename(MainWindow window, string after, string old, string name)
    {
        Ui.PlaceAfter(window.EditorArea.CodeEditor, after);
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == old, $"Rename's box on the resource {old}");
        // Heard as said: a project the class's shared server loads again may say its warning over the rename's words.
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        window.KeyTextInput(name);
        Ui.Press(window, "ENTER");
        bool Told(string words) => words.Contains($"{old} to {name}", StringComparison.Ordinal)
            || words.StartsWith(Refusals.NotRenamed(old, string.Empty).Shown, StringComparison.Ordinal);
        Ui.WaitFor(() => said.Any(Told), () => $"the rename of {old} to {name} to be made, or say why not; the status bar said: {string.Join(" | ", said)}");
        string told = said.First(Told);
        Assert.True(told.StartsWith($"Renamed {old} to {name}", StringComparison.Ordinal), $"The rename of {old} to {name} was not made: {told}");
    }

    /// <summary>A parameter with no value of its own is marked until its configuration has one; its fix asks for the value
    /// (masked for a secret) and sets it in the AppHost's user secrets (the run's own; on macOS and Linux the person's alone) or
    /// appsettings.json, other values kept, the mark going, the value never said; global undo takes each back, and dotnet
    /// user-secrets in a terminal takes the mark away again. A parameter appsettings.json gives a value, or one with a value
    /// of its own, is not marked.</summary>
    private void A_parameter_with_no_value_is_marked_and_its_fix_sets_it_in_user_secrets_or_appsettings_and_undo_takes_it_back(MainWindow window)
    {
        string secrets = Path.Combine(TestRun.UserSecrets, Project.SecretsId, "secrets.json");
        string settings = project.PathOf("Host/appsettings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(secrets)!);
        File.Delete(secrets);
        string written = "{\n  \"Logging\": { \"LogLevel\": { \"Default\": \"Information\" } },\n  \"Parameters\": {\n    \"given\": \"set\"\n  }\n}\n";
        File.WriteAllText(settings, written);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            OpenEdited(window, "Host/Program.cs", Project.Host.Replace("builder.Build().Run();",
                "var password = builder.AddParameter(\"password\", secret: true);\nvar mode = builder.AddParameter(\"mode\");\n"
                + "var given = builder.AddParameter(\"given\");\nvar valued = builder.AddParameter(\"valued\", \"own\");\nbuilder.Build().Run();", StringComparison.Ordinal));
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["password", "mode"]), "the parameters with no value, and only those, to be marked");

            List<string> said = [];
            using (Ui.FollowStatus(window, said))
            {
                SetParameter(window, "AddParameter(\"pass", "Set password in the AppHost's user secrets…", secret: true, "s3cret-value");
                Ui.WaitFor(() => File.Exists(secrets) && File.ReadAllText(secrets).Contains("\"Parameters:password\": \"s3cret-value\"", StringComparison.Ordinal),
                    "the secret to be set in the AppHost's user secrets");
                // Made in a folder others may enter, as dotnet user-secrets leaves its own, the file is still the person's alone.
                TestRun.OnlyThePersons(secrets, folderToo: false);
                Ui.WaitFor(() => UnsetParameters(window).SetEquals(["mode"]), "the secret's mark to go once it has a value");
            }
            // A project the class's shared server reloads may say its load warning over the status bar after the secret is set.
            Assert.True(said.Contains("Set password in the AppHost's user secrets"), $"Setting the secret said: {string.Join(" | ", said)}");

            SetParameter(window, "AddParameter(\"mo", "Set mode in the AppHost's appsettings.json…", secret: false, "fast");
            Ui.WaitFor(() => File.ReadAllText(settings).Contains("\"mode\": \"fast\"", StringComparison.Ordinal), "the value to be set in appsettings.json");
            Assert.Equal(written.Replace("\"given\": \"set\"\n", "\"given\": \"set\",\n    \"mode\": \"fast\"\n", StringComparison.Ordinal), File.ReadAllText(settings));
            Ui.WaitFor(() => UnsetParameters(window).Count == 0, "every mark to go once each parameter has a value");

            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(settings) == written, "undo to take the value back out of appsettings.json");
            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.Settle();
            Assert.False(File.Exists(secrets), $"Undo did not take back the user secrets it made: {window.Status}");
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["password", "mode"]), () => $"both marks to come back once Undo took their values away: {string.Join(", ", UnsetParameters(window))}");

            // dotnet user-secrets in a terminal, outside Passenger: the mark goes as it keeps the value, the file as private as Passenger's.
            TestRun.SetUserSecret(Project.SecretsId, "Parameters:password", "fr0m-the-cli");
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["mode"]), () => $"the secret's mark to go once dotnet user-secrets set it: {string.Join(", ", UnsetParameters(window))}");
            TestRun.OnlyThePersons(secrets, folderToo: false);
        }
        finally
        {
            File.Delete(secrets);
            File.Delete(settings);
        }
    }

    /// <summary>A secret parameter of an AppHost with no UserSecretsId: its fix gives the AppHost one (a GUID in its project
    /// file) and keeps the value in those user secrets, the run's own, in one command, the mark going once they give it;
    /// undo takes back both.</summary>
    private void A_secret_parameters_fix_gives_an_AppHost_with_no_UserSecretsId_one_and_keeps_the_value_in_its_secrets(MainWindow window)
    {
        string projectFile = project.PathOf("OtherHost/OtherHost.csproj");
        string writtenProject = File.ReadAllText(projectFile);
        Assert.Null(ProjectEdits.PropertyIn(writtenProject, "UserSecretsId"));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string? id = null;
        try
        {
            OpenEdited(window, "OtherHost/Program.cs", "using Aspire.Hosting;\nvar builder = DistributedApplication.CreateBuilder(args);\n"
                + "var token = builder.AddParameter(\"token\", secret: true);\nbuilder.Build().Run();\n");
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["token"]), "the secret parameter with no value to be marked");
            List<string> said = [];
            using IDisposable following = Ui.FollowStatus(window, said);
            SetParameter(window, "AddParameter(\"tok", "Set token in the AppHost's user secrets…", secret: true, "t0ken-value");
            Ui.WaitFor(() => ProjectEdits.PropertyIn(File.ReadAllText(projectFile), "UserSecretsId") is not null,
                () => $"the AppHost to be given a UserSecretsId ({window.Status})");
            id = ProjectEdits.PropertyIn(File.ReadAllText(projectFile), "UserSecretsId")!;
            Assert.True(Guid.TryParse(id, out _), $"The AppHost was not given a GUID for its UserSecretsId: {id}");
            string secrets = Path.Combine(TestRun.UserSecrets, id, "secrets.json");
            Ui.WaitFor(() => File.Exists(secrets) && File.ReadAllText(secrets).Contains("\"Parameters:token\": \"t0ken-value\"", StringComparison.Ordinal),
                "the secret to be kept in the AppHost's new user secrets, in the run's own folder");
            // The project read anew for its new id may say its own load's warning after.
            Assert.True(said.Contains("Set token in the AppHost's user secrets, giving it a UserSecretsId"), $"Setting the secret said: {string.Join(" | ", said)}");
            Ui.WaitFor(() => UnsetParameters(window).Count == 0, "the secret's mark to go once the AppHost's new user secrets give it");

            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(projectFile) == writtenProject && !File.Exists(secrets), "undo to take back the UserSecretsId and the secrets it made");
        }
        finally
        {
            if (id is not null && Directory.Exists(Path.Combine(TestRun.UserSecrets, id)))
            {
                Directory.Delete(Path.Combine(TestRun.UserSecrets, id), recursive: true);
            }
        }
    }

    /// <summary>A parameter whose key a configuration file has with no value (null), flat or in its Parameters object, in
    /// another letter case or with underscores for its dashes, is set in that key's place, appsettings.json and user secrets
    /// alike: .NET's JSON configuration reads the file, one key giving the value, where a second key would fail its read.</summary>
    private void A_parameter_set_where_its_key_is_there_with_no_value_is_written_in_its_place_and_read_as_one_key()
    {
        (string Was, string Name, bool Secret, string Key, string Written)[] cases =
        [
            ("{\"Parameters:City\": null}", "City", false, "Parameters:City", "\"Parameters:City\": \"Oslo\""),
            ("{\n  \"Parameters:city\": null,\n  \"Parameters\": {\n    \"Other\": \"x\"\n  }\n}\n", "City", true, "Parameters:city", "\"Parameters:city\": \"Oslo\""),
            ("{\n  \"parameters\": {\n    \"home_city\": null\n  }\n}\n", "home-city", false, "parameters:home_city", "\"home_city\": \"Oslo\""),
        ];
        foreach ((string was, string name, bool secret, string key, string written) in cases)
        {
            (string? text, Words? problem) = Passenger.App.Aspire.AspireParameters.Setting("appsettings.json", was, name, secret, "Oslo");
            Assert.True(text is not null, problem?.English);
            Microsoft.Extensions.Configuration.IConfigurationRoot read;
            try
            {
                read = Microsoft.Extensions.Configuration.JsonConfigurationExtensions.AddJsonStream(new Microsoft.Extensions.Configuration.ConfigurationBuilder(),
                    new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text))).Build();
            }
            catch (FormatException refused)
            {
                throw new Xunit.Sdk.XunitException($"Setting {name} in {was} wrote a file .NET's configuration refuses, so the AppHost would not start: {refused.Message}\n{text}");
            }
            Assert.Equal("Oslo", read[key]);
            Assert.Single(Microsoft.Extensions.Configuration.ConfigurationExtensions.AsEnumerable(read), pair => pair.Value == "Oslo");
            Assert.True(text.Contains(written, StringComparison.Ordinal), $"Setting {name} in {was} wrote it elsewhere than its key:\n{text}");
        }
    }

    /// <summary>A parameter's value typed into the AppHost's appsettings.json is its value before it is saved: the mark on the
    /// parameter goes once typing pauses, read from the text the editor has, as its fix reads it, and the file on disk stays
    /// as it was.</summary>
    private void A_parameter_s_value_typed_in_appsettings_and_not_saved_takes_its_mark_away(MainWindow window)
    {
        string program = PathNames.Canonical(project.PathOf("Host/Program.cs"));
        string settings = PathNames.Canonical(project.PathOf("Host/appsettings.json"));
        string written = "{\n  \"Parameters\": {\n    \"given\": \"set\"\n  }\n}\n";
        File.WriteAllText(settings, written);
        try
        {
            OpenEdited(window, "Host/Program.cs", Project.Host.Replace("builder.Build().Run();", "var mode = builder.AddParameter(\"mode\");\nbuilder.Build().Run();", StringComparison.Ordinal));
            Ui.WaitFor(() => Unset().SetEquals(["mode"]), "the parameter with no value to be marked");
            window.OpenFile(settings);
            Ui.Settle();
            Typing.Replace(window, "\"given\": \"set\"", "\"mode\": \"fast\"");
            Ui.WaitFor(() => Unset().Count == 0, () => $"the mark to go once appsettings.json in the editor gives mode a value, saved or not: {string.Join(", ", Unset())}");
            Assert.True(window.EditorArea.Find(settings)?.IsModified == true, "appsettings.json was saved, so the test no longer shows the editor's text is read");
            Assert.Equal(written, File.ReadAllText(settings));
        }
        finally
        {
            if (window.EditorArea.Find(settings) is { } open)
            {
                window.EditorArea.CloseDeleted(open);
            }
            File.Delete(settings);
        }

        HashSet<string> Unset() => [.. window.EditorArea.Find(program)!.Markers
            .Where(m => m.Message.StartsWith("Parameter '", StringComparison.Ordinal)).Select(m => m.Message.Split('\'')[1])];
    }

    /// <summary>An AppHost's parameters take their values from the settings files it reads as it runs, those of the
    /// environment its launch profiles run it in (Development, where none says): a value in appsettings.Development.json
    /// is one, where appsettings.Production.json, of an environment it never runs in, and appsettings-old.json, no settings
    /// file at all, give none, so those parameters are marked.</summary>
    private void A_parameter_only_settings_files_the_AppHost_never_reads_give_is_marked(MainWindow window)
    {
        string development = project.PathOf("Host/appsettings.Development.json");
        string production = project.PathOf("Host/appsettings.Production.json");
        string old = project.PathOf("Host/appsettings-old.json");
        File.WriteAllText(development, "{\n  \"Parameters\": {\n    \"developed\": \"yes\"\n  }\n}\n");
        File.WriteAllText(production, "{\n  \"Parameters\": {\n    \"staged\": \"yes\"\n  }\n}\n");
        File.WriteAllText(old, "{\n  \"Parameters\": {\n    \"old\": \"yes\"\n  }\n}\n");
        try
        {
            OpenEdited(window, "Host/Program.cs", Project.Host.Replace("builder.Build().Run();",
                "var developed = builder.AddParameter(\"developed\");\nvar staged = builder.AddParameter(\"staged\");\nvar old = builder.AddParameter(\"old\");\nbuilder.Build().Run();",
                StringComparison.Ordinal));
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["staged", "old"]),
                () => $"the parameters only files the AppHost never reads give, and only those, to be marked: {string.Join(", ", UnsetParameters(window))}");
        }
        finally
        {
            File.Delete(development);
            File.Delete(production);
            File.Delete(old);
        }
    }

    /// <summary>A parameter made optional (Aspire's AsOptional called on it last, in its chain or on the local it is kept in) is
    /// not marked, as its AppHost asks for none, where one made required again is; nor is one Aspire's secrets of the
    /// environment the AppHost runs in give (what aspire secret set writes, its file named in any letter case), where one
    /// only another environment's secrets give is marked.</summary>
    private void A_parameter_made_optional_or_given_by_Aspire_s_secrets_of_its_environment_is_not_marked(MainWindow window)
    {
        string secrets = Path.Combine(TestRun.AspireSecrets, Project.SecretsId);
        Directory.CreateDirectory(secrets);
        File.WriteAllText(Path.Combine(secrets, "development.json"), "{\n  \"Parameters:kept\": \"k3pt\"\n}\n");
        File.WriteAllText(Path.Combine(secrets, "Production.json"), "{\n  \"Parameters:shipped\": \"sh1pped\"\n}\n");
        try
        {
            OpenEdited(window, "Host/Program.cs", Project.Host.Replace("builder.Build().Run();",
                "var maybe = builder.AddParameter(\"maybe\").AsOptional();\nvar later = builder.AddParameter(\"later\");\nlater.AsOptional();\n"
                + "var again = builder.AddParameter(\"again\").AsOptional().AsRequired();\nvar kept = builder.AddParameter(\"kept\", secret: true);\n"
                + "var shipped = builder.AddParameter(\"shipped\", secret: true);\nbuilder.Build().Run();", StringComparison.Ordinal));
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["again", "shipped"]),
                () => $"the parameter made required again and the one only Production's secrets give, and only those, to be marked: {string.Join(", ", UnsetParameters(window))}");
        }
        finally
        {
            Directory.Delete(secrets, recursive: true);
        }
    }

    /// <summary>A C# AppHost's names checked by the rule a TypeScript AppHost's are: a name added again, letter case aside,
    /// where both run once is warned of in Aspire's words, one added again inside a branch is not, and a name Aspire's rule
    /// refuses is marked once, by Aspire's own analyzer (ASPIRE006), which the AppHost's package carries.</summary>
    private void A_CSharp_AppHost_warns_of_a_name_added_twice_where_both_run_once_and_leaves_a_name_Aspire_refuses_to_Aspire_s_analyzer(MainWindow window)
    {
        OpenEdited(window, "Host/Program.cs", Project.Host.Replace("builder.Build().Run();",
            "builder.AddConnectionString(\"API\");\nbuilder.AddConnectionString(\"my_db\");\nif (args.Length > 0)\n{\n    builder.AddConnectionString(\"db\");\n}\nbuilder.Build().Run();",
            StringComparison.Ordinal));
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => Marked(editor, "ASPIRE006").Length == 1 && Marked(editor, null).Length == 1,
            () => $"the name added twice and the one Aspire refuses, each marked once: {string.Join("; ", editor.Markers.Select(m => $"{m.Code}: {m.Message}"))}");
        Assert.Equal(("API", "The AppHost has a resource named API already"), Marked(editor, null)[0]);
        Assert.Equal("\"my_db\"", Marked(editor, "ASPIRE006")[0].Name);

        static (string Name, string Message)[] Marked(CodeEditor editor, string? code) =>
            [.. editor.Markers.Where(m => m.Code == code && m.Kind is MarkerKind.Warning or MarkerKind.Error)
                .Select(m => (editor.Document.Snapshot.GetText(m.Range.Start, m.Range.Length), m.Said))];
    }

    /// <summary>A single-file AppHost saved in Latin-1, as older editors wrote one, is read as the editor and the compiler read it (#4309).</summary>
    private static void An_AppHosts_file_in_an_older_8_bit_encoding_names_a_project_with_letters_outside_ASCII()
    {
        string root = PathNames.Canonical(TestFolders.Create("latin-apphost-"));
        string folder = Directory.CreateDirectory(Path.Combine(root, "App")).FullName;
        string service = PathNames.Canonical(TestFolders.Write(root, "App/Z\u00e4hler/Z\u00e4hler.csproj", TestProjects.Library()));
        File.WriteAllText(Path.Combine(folder, "apphost.cs"), $"#:sdk Aspire.AppHost.Sdk@{AspireApp.TemplatesVersion}\n\nvar builder = DistributedApplication.CreateBuilder(args);\n"
            + "builder.AddDotnetProject(\"svc\", \"Z\u00e4hler/Z\u00e4hler.csproj\");\nbuilder.Build().Run();\n", System.Text.Encoding.Latin1);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.Await(window.Session.AspireFiles.Read, "the folder's first read for its AppHosts");
            Ui.WaitFor(() => window.Session.AspireFiles.AppHostsRunning(service).Count > 0, "the project the AppHost names to be one it runs");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A TypeScript AppHost, Aspire 17's apphost.mts its aspire.config.json names, read by the SDK the aspire CLI
    /// generates beside it (here its lines that matter): a string waitForResourceHealthy takes completes the AppHost's
    /// resources, a name no resource has is warned of and changed to the one near it as one step of Undo, a name Aspire's
    /// rule refuses is warned of in its words, and Go to Declaration goes from a name to the resource that adds it and
    /// from a .NET project's path to the project. Read by Passenger alone, so with no language server.</summary>
    private void A_TypeScript_AppHosts_resource_names_are_completed_checked_changed_and_followed()
    {
        const string Sdk = """
                addContainer(name: string, image: string | AddContainerOptions): ContainerResourcePromise;
                addProject(name: string, projectPath: string, options?: AddProjectOptions): ProjectResourcePromise;
                addHealthCheck(name: string, check: (arg: HealthCheckContext) => Promise<HealthCheckResult>): DistributedApplicationBuilderPromise;
                waitForResourceHealthy(resourceName: string): Promise<ResourceEventDto>;
            """;
        const string Host = """
            import { createBuilder } from './.aspire/modules/aspire.mjs';

            const builder = await createBuilder();
            const cache = await builder.addContainer("cache", "redis:latest");
            const api = await builder.addProject("api", "../Api/Api.csproj").withReference(cache);
            await builder.addContainer("my_db", "postgres");
            await builder.addHealthCheck("alive", async () => ({ status: "healthy" }));
            await builder.subscribeBeforeStart(async (e) => {
                const notes = await e.services().getResourceNotificationService();
                await notes.waitForResourceHealthy("cahce");
                await notes.waitForResourceHealthy("");
            });
            await builder.build().run();
            """;
        string folder = PathNames.Canonical(TestFolders.Create("ts-apphost-"));
        TestFolders.WriteAll(folder, [
            ("TsHost/aspire.config.json", "{ \"appHost\": { \"path\": \"apphost.mts\", \"language\": \"typescript/nodejs\" } }\n"),
            ("TsHost/.aspire/modules/aspire.mts", Sdk),
            ("TsHost/apphost.mts", Host),
            ("Api/Api.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n")]);
        string appHost = Path.Combine(folder, "TsHost", "apphost.mts");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
        try
        {
            Ui.Await(window.Session.AspireFiles.Read, "the folder's first read for its AppHosts");
            Ui.WaitFor(() => window.Session.Configurations.SingleFileAppHosts.Contains(appHost, PathNames.Comparer), "the TypeScript AppHost its aspire.config.json names");
            window.OpenFile(appHost);
            CodeEditor editor = window.EditorArea.CodeEditor;
            string[] warned = ["A resource's name has only letters, digits and dashes", "No resource of the AppHost is named 'cahce'. Did you mean 'cache'?"];
            Ui.WaitFor(() => Warned(window).SequenceEqual(warned), () => $"the name Aspire refuses and the one no resource has, and only those, to be warned of: {string.Join("; ", Warned(window))}");

            Ui.PlaceAfter(editor, "waitForResourceHealthy(\"cahce\");\n    await notes.waitForResourceHealthy(\"");
            Ui.Run(window, AppActions.Complete);
            Ui.WaitFor(() => window.Assist.CompletionLabels.SequenceEqual(["api", "cache", "my_db"]), () => $"the AppHost's resources, and no health check, to be offered: {string.Join(", ", window.Assist.CompletionLabels)}");
            window.KeyTextInput("ca");
            Ui.Press(window, "ENTER");
            Assert.Contains("await notes.waitForResourceHealthy(\"cache\");\n});", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

            Ui.PlaceAfter(editor, "(\"cah");
            Ui.Run(window, AppActions.QuickFix);
            Ui.WaitFor(() => window.Assist.Offered.Contains("Change to cache"), "the resource near the name no resource has, offered");
            Assert.Equal(("Change to cache", "a resource the AppHost declares"), (window.Assist.Offered[0], window.Assist.OfferedDetails[0]));
            Ui.Press(window, "ENTER");
            Assert.DoesNotContain("cahce", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
            Ui.WaitFor(() => Warned(window).SequenceEqual(warned[..1]), "the warning to go once the name is a resource's");
            Ui.Run(window, EditorActions.Undo);
            Assert.Contains("waitForResourceHealthy(\"cahce\")", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

            Ui.PlaceAfter(editor, "waitForResourceHealthy(\"cac");
            Ui.Run(window, AppActions.GoToDeclaration);
            int declared = editor.Document.Snapshot.ToString().IndexOf("\"cache\"", StringComparison.Ordinal) + 1;
            Ui.WaitFor(() => editor.Selections.Primary.Caret == declared, () => $"Go to Declaration to go from the name to the resource that adds it, not to line {editor.CaretPosition.Line + 1}");
            Ui.PlaceAfter(editor, "../Api/Ap");
            Ui.Run(window, AppActions.GoToDeclaration);
            Ui.WaitFor(() => window.EditorArea.Active?.Name == "Api.csproj", "Go to Declaration to go from the project's path to the project");
        }
        finally
        {
            window.Close();
        }

        static IEnumerable<string> Warned(MainWindow window) =>
            window.EditorArea.Documents.First(d => d.Name == "apphost.mts").Markers.Where(m => m.Kind == MarkerKind.Warning && m.Code is null).Select(m => m.Message);
    }

    /// <summary>A TypeScript AppHost's parameter with no value is marked until its Aspire secrets (the run's) give it one: its fix
    /// keeps the value as <c>aspire secret set</c> writes it (on macOS and Linux the person's alone, in a folder only they enter),
    /// Undo and Redo taking it back, folder too, and making it again, the mark following; in a file the CLI left, even where its
    /// watcher's word that Undo took the folder away came late, it keeps their other secrets and form, Undo putting it back byte
    /// for byte and its mark, and aspire secret set takes the mark away. A resource renamed is renamed in its service, one Undo.</summary>
    private void A_TypeScript_AppHosts_parameter_is_set_in_its_Aspire_secrets_and_a_resource_renamed_with_its_services_reads_under_one_undo(MainWindow window)
    {
        string appHost = PathNames.Canonical(project.PathOf("TsHost/apphost.mts"));
        string host = Project.TypeScriptHost.Replace("const shop", "const key = await builder.addParameter(\"key\", { secret: true });\n"
            + "const mode = await builder.addParameter(\"mode\");\nawait builder.addParameter(\"given\", { value: \"set\" });\nconst shop", StringComparison.Ordinal);
        string secrets = Path.Combine(TestRun.AspireSecrets, Passenger.App.Aspire.AspireSecrets.IdOf(appHost), "Development.json");
        string service = File.ReadAllText(project.PathOf("Orders/Program.cs"));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            OpenEdited(window, "TsHost/apphost.mts", host);
            Ui.Run(window, AppActions.SaveAll);
            Ui.Settle();
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["key", "mode"]), () => $"the parameters with no value, and only those, to be marked: {string.Join(", ", UnsetParameters(window))}");
            List<string> said = [];
            const string Made = "{\n  \"Parameters:key\": \"s3cret-value\"\n}";
            using (Ui.FollowStatus(window, said))
            {
                SetParameter(window, "addParameter(\"ke", "Set key in the AppHost's Aspire secrets…", secret: true, "s3cret-value");
                Ui.WaitFor(() => File.Exists(secrets) && File.ReadAllText(secrets) == Made, () => $"the secret to be kept where the aspire CLI keeps the AppHost's secrets, "
                    + $"as it writes a new file: {(File.Exists(secrets) ? File.ReadAllText(secrets) : "none")}");
                TestRun.OnlyThePersons(secrets, folderToo: true);
                Ui.WaitFor(() => UnsetParameters(window).SetEquals(["mode"]), "the secret's mark to go once it has a value");
            }
            Assert.True(said.Contains("Set key in the AppHost's Aspire secrets (Development)"), $"Setting the secret said: {string.Join(" | ", said)}");
            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.Settle();
            Assert.False(File.Exists(secrets), $"Undo did not take back the Aspire secrets it made: {window.Status}");
            Assert.False(Directory.Exists(Path.GetDirectoryName(secrets)), $"Undo left the folder it made for the Aspire secrets: {window.Status}");
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["key", "mode"]), () => $"key's mark to come back once Undo took its secret away: {string.Join(", ", UnsetParameters(window))}");
            Ui.Run(window, EditorActions.Redo);
            Ui.Settle();
            Assert.True(File.Exists(secrets) && File.ReadAllText(secrets) == Made, $"Redo did not make the Aspire secrets again as they were: {window.Status}");
            TestRun.OnlyThePersons(secrets, folderToo: true);
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["mode"]), () => $"key's mark to go once Redo made its secret again: {string.Join(", ", UnsetParameters(window))}");

            // The file as the aspire CLI leaves it after setting two other secrets: its entries and its form are the person's.
            byte[] cli = System.Text.Encoding.UTF8.GetBytes("{\n  \"Parameters:other\": \"k\u00e9pt+&'\",\n  \"Azure:Location\": \"eastus\"\n}");
            // A loaded machine's watcher may say Undo took the folder away only once the CLI made it again: deaf, its failure heard after.
            Passenger.App.Workspace.WatchedFile watch = window.Session.Secrets.WatchOf(PathNames.Canonical(secrets))
                ?? throw new InvalidOperationException($"The AppHost's Aspire secrets are not watched: {string.Join(", ", window.Session.Secrets.Files)}");
            using (watch.Deaf())
            {
                Ui.Run(window, EditorActions.Undo);
                Ui.Settle();
                Assert.False(File.Exists(secrets), $"Undo did not take back the Aspire secrets Redo made: {window.Status}");
                Assert.False(Directory.Exists(Path.GetDirectoryName(secrets)), $"Undo left the folder Redo made for the Aspire secrets: {window.Status}");
                CliWrites(secrets, cli);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(secrets, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }
            }
            watch.Fail();
            SetParameter(window, "addParameter(\"mo", "Set mode in the AppHost's Aspire secrets…", secret: false, "fast");
            string kept = System.Text.Encoding.UTF8.GetString(cli)[..^2] + ",\n  \"Parameters:mode\": \"fast\"\n}";
            Ui.WaitFor(() => File.ReadAllText(secrets) == kept, () => $"the value to be added to the Aspire secrets the CLI wrote, their other entries and form kept: {File.ReadAllText(secrets)}");
            TestRun.OnlyThePersons(secrets, folderToo: false);
            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.Settle();
            Assert.True(File.ReadAllBytes(secrets).AsSpan().SequenceEqual(cli), $"Undo did not put the Aspire secrets back as the CLI left them: {File.ReadAllText(secrets)}");
            TestRun.OnlyThePersons(secrets, folderToo: false);
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["key", "mode"]), () => $"mode's mark to come back once Undo took its value away: {string.Join(", ", UnsetParameters(window))}");
            // aspire secret set in a terminal, outside Passenger: the mark goes as the CLI writes the file.
            CliWrites(secrets, System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(cli)[..^2] + ",\n  \"Parameters:mode\": \"slow\"\n}"));
            Ui.WaitFor(() => UnsetParameters(window).SetEquals(["key"]), () => $"mode's mark to go once aspire secret set gave it a value: {string.Join(", ", UnsetParameters(window))}");
            // A check held once it read the secrets without mode's value never shows its marks over a newer one's (#2668).
            using (Passenger.App.Workspace.CheckHold held = window.Session.HoldNextAppHostCheck())
            {
                CliWrites(secrets, cli);
                Ui.PumpUntil(() => held.Reached, "the check of the secrets without mode's value to have read them");
                CliWrites(secrets, System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(cli)[..^2]
                    + ",\n  \"Parameters:mode\": \"slow\",\n  \"Parameters:key\": \"k3y\"\n}"));
                Ui.PumpUntil(() => UnsetParameters(window).Count == 0, "both marks to go once the newer check read the secrets giving key and mode values");
            }
            Ui.Settle();
            Assert.True(UnsetParameters(window).Count == 0,
                $"Once the check begun before the secrets gave key and mode values ended, they are marked {string.Join(", ", UnsetParameters(window))}: an older check's marks stood over the newer one's");
            CliWrites(secrets, cli);

            window.OpenFile(project.PathOf("Orders/Program.cs"));
            window.OpenFile(appHost);
            Ui.Settle();
            Rename(window, "addConnectionString(\"ord", "orders", "store-db");
            Ui.Run(window, AppActions.SaveAll);
            Assert.Contains("addConnectionString(\"store-db\")", File.ReadAllText(appHost), StringComparison.Ordinal);
            Assert.Contains("GetConnectionString(\"store-db\")", File.ReadAllText(project.PathOf("Orders/Program.cs")), StringComparison.Ordinal);
            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.Run(window, AppActions.SaveAll);
            Assert.Equal(host, File.ReadAllText(appHost));
            Assert.Equal(service, File.ReadAllText(project.PathOf("Orders/Program.cs")));
        }
        finally
        {
            File.Delete(secrets);
        }
    }

    /// <summary>A secrets file written as <c>aspire secret set</c> writes one, outside Passenger: its folder made only the
    /// person's to enter where it is not there, the file written beside it only theirs to read and moved into its place.</summary>
    private static void CliWrites(string file, byte[] bytes)
    {
        string folder = Path.GetDirectoryName(file)!;
        string written = Path.Combine(folder, $".{Path.GetFileName(file)}.{Guid.NewGuid():N}.tmp");
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(written, bytes);
        }
        else
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllBytes(written, bytes);
            File.SetUnixFileMode(written, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        AtomicFile.Move(written, file);
    }

    /// <summary>A parameter's fix chosen at the caret placed after some text, its value typed into the box it asks with
    /// (masked for a secret); what the window says after never holds the value.</summary>
    internal static void SetParameter(MainWindow window, string after, string fix, bool secret, string value)
    {
        Ui.PlaceAfter(window.EditorArea.CodeEditor, after);
        Ui.Run(window, AppActions.QuickFix);
        Choose(window, fix);
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), $"{fix} to ask for the value");
        ConfirmDialog dialog = DialogButtonsTests.Check(Assert.Single(window.OwnedWindows.OfType<ConfirmDialog>()));
        TextBox box = Assert.Single(dialog.GetVisualDescendants().OfType<TextBox>());
        Assert.True(secret == (box.PasswordChar != default), $"{fix}'s box {(secret ? "shows a secret as it is typed" : "masks a value that is no secret")}");
        dialog.KeyTextInput(value);
        Ui.Press(dialog, "ENTER");
        Ui.Settle();
        Assert.DoesNotContain(value, window.Status ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>The parameters the AppHost's file shown marks as having no value.</summary>
    internal static HashSet<string> UnsetParameters(MainWindow window) => [.. window.EditorArea.Active!.Markers
        .Where(m => m.Message.StartsWith("Parameter '", StringComparison.Ordinal)).Select(m => m.Message.Split('\'')[1])];

    private void Connection_completion_offers_only_connected_resources_and_a_connection_warning_offers_a_native_reference_fix_undo_takes_back(MainWindow window)
    {
        string host = File.ReadAllText(project.PathOf("Host/Program.cs"));
        string service = File.ReadAllText(project.PathOf("Api/Program.cs"));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        WaitForMissing(window, "api", "db");

        Ui.PlaceAfter(window.EditorArea.CodeEditor, "GetConnectionString(\"");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("connected"), "the connected database name to be offered");
        Assert.DoesNotContain("db", window.Assist.CompletionLabels);
        Assert.DoesNotContain("worker", window.Assist.CompletionLabels);
        Assert.Equal(Passenger.App.CSharp.AssistWords.AspireResourceDetail.Shown, Ui.FirstItemsCard(window).Card);
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(window.EditorArea.CodeEditor, "GetConnectionString(\"d");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("Add WithReference(db) to api"), "the native reference fix to be offered");
        Assert.Equal("Add WithReference(db) to api", window.Assist.Offered[0]);
        Assert.True(window.Assist.Offered.Count > 1, $"Only the Aspire fix was offered, without the language server's actions: {string.Join("; ", window.Assist.Offered)}");
        // Another file of the solution changes while the fix is offered.
        TaskCompletionSource refreshed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler heard = (_, _) => refreshed.TrySetResult();
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        server.DiagnosticsRefreshRequested += heard;
        File.WriteAllText(project.PathOf("OtherHost/Program.cs"), "System.Console.WriteLine(\"Still no graph\");\n");
        Ui.WaitFor(() => refreshed.Task.IsCompleted, "the language server to ask for diagnostics again once another file changed");
        server.DiagnosticsRefreshRequested -= heard;
        Choose(window, "Add WithReference(db) to api");
        // Its refusals all name the Aspire reference, which its success does not.
        Ui.WaitFor(() => File.ReadAllText(project.PathOf("Host/Program.cs")).Contains("api.WithReference(db);", StringComparison.Ordinal)
            || window.Status?.Contains("Aspire reference", StringComparison.Ordinal) == true, "the native fix to add the missing AppHost edge, or say why not");
        Assert.True(File.ReadAllText(project.PathOf("Host/Program.cs")).Contains("api.WithReference(db);", StringComparison.Ordinal),
            $"The native fix chosen after another file changed added nothing to the AppHost: {window.Status}");
        Ui.WaitFor(() => !HasMissing(window), "the service warning to clear after adding its reference");
        Assert.Equal(service, window.EditorArea.CodeEditor.Document.Snapshot.ToString());
        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(project.PathOf("Host/Program.cs")) == host, "global undo to restore the AppHost");
        Assert.Equal(service, File.ReadAllText(project.PathOf("Api/Program.cs")));
        window.OpenFile(project.PathOf("Api/Program.cs"));
        Ui.Settle();
        Assert.Equal(service, window.EditorArea.CodeEditor.Document.Snapshot.ToString());
        WaitForMissing(window, "api", "db");
    }

    /// <summary>A C# service only a TypeScript AppHost runs (its addProject's path) gets the help a C# AppHost's service gets,
    /// by the graph Passenger reads of that AppHost and hands the extension: completion offers only the connection strings
    /// its AppHost references for it, a connection string it reads that it is not given is warned of, and the warning's fix
    /// writes the reference in TypeScript into the AppHost, closed, as one command Undo takes back whole; Go to Declaration
    /// goes from the name it reads to the line of the AppHost that adds it.</summary>
    private void A_CSharp_service_of_a_TypeScript_AppHost_has_its_connections_completed_warned_of_and_its_reference_written_in_TypeScript(MainWindow window)
    {
        string appHost = project.PathOf("TsHost/apphost.mts");
        window.OpenFile(project.PathOf("Orders/Program.cs"));
        Ui.Settle();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        WaitForMissing(window, "shop", "db");
        Assert.Contains(window.EditorArea.Active!.Markers, m => m.Message == "AppHost resource 'shop' does not reference 'db'. Add withReference(db) to 'shop'."
            && m.Worded?.In(UiLanguage.Of("de", Passenger.App.Settings.LanguageSetting.Carried)!) is { } german && german != m.Message);

        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "GetConnectionString(\"or");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("orders"), "the connection string the TypeScript AppHost gives the service, offered");
        Assert.DoesNotContain("db", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "GetConnectionString(\"d");
        Ui.Run(window, AppActions.QuickFix);
        Choose(window, "Add withReference(db) to shop");
        Ui.WaitFor(() => File.ReadAllText(appHost).Contains(".withReference(store);\nawait shop.withReference(db);\n", StringComparison.Ordinal),
            () => $"the reference written in TypeScript after the service's statement: {window.Status}\n{File.ReadAllText(appHost)}");
        Ui.WaitFor(() => !HasMissing(window), "the service's warning to go once its AppHost gives the reference");
        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(appHost) == Project.TypeScriptHost, "global undo to put the AppHost back");
        window.OpenFile(project.PathOf("Orders/Program.cs"));
        WaitForMissing(window, "shop", "db");

        Ui.PlaceAfter(window.EditorArea.CodeEditor, "GetConnectionString(\"or");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "apphost.mts", "Go to Declaration to go from the name the service reads to the AppHost that adds it");
        int declared = window.EditorArea.CodeEditor.Document.Snapshot.ToString().IndexOf("\"orders\"", StringComparison.Ordinal) + 1;
        Ui.WaitFor(() => window.EditorArea.CodeEditor.Selections.Primary.Caret == declared, "the caret on the name the AppHost adds the connection string by");
    }

    /// <summary>A connection string a service reads by a name no resource of its AppHost has, by GetConnectionString or a
    /// ConnectionStrings: key, is warned of on the name unless something the service runs with gives it, read as a
    /// configuration key's warning reads it (its appsettings, its launch profile); Show Fixes and Refactorings there offers
    /// Passenger's own Change to the declared name near it first, one edit Undo takes back, and its warning goes once the name
    /// is a resource's. An agent's code_fixes lists the same fix first and code_apply_fix makes it, saved.</summary>
    private void A_connection_string_no_resource_names_is_warned_of_unless_settings_give_it_and_changed_to_the_declared_name_near_it(MainWindow window)
    {
        string service = Project.Service.Replace("builder.Build().Run();", "var typo = builder.Configuration.GetConnectionString(\"conected\");\n"
            + "var keyed = builder.Configuration[\"ConnectionStrings:connectd\"];\nvar given = builder.Configuration.GetConnectionString(\"settled\");\n"
            + "var profiled = builder.Configuration.GetConnectionString(\"profiled\");\nbuilder.Build().Run();",
            StringComparison.Ordinal);
        string settings = project.PathOf("Api/appsettings.json");
        string properties = project.PathOf("Api/Properties");
        Directory.CreateDirectory(properties);
        File.WriteAllText(settings, "{\n  \"ConnectionStrings\": {\n    \"settled\": \"Host=localhost;Database=settled\"\n  }\n}\n");
        File.WriteAllText(Path.Combine(properties, "launchSettings.json"),
            "{\"profiles\":{\"Api\":{\"commandName\":\"Project\",\"environmentVariables\":{\"ConnectionStrings__profiled\":\"Host=localhost;Database=profiled\"}}}}\n");
        try
        {
            RewriteInWindow(window, ("Api/Program.cs", service));
            window.OpenFile(project.PathOf("Api/Program.cs"));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.WaitFor(() => Unknown(window).SetEquals(["conected", "connectd"]), $"the names no resource has, and only those, to be warned of: {string.Join(", ", Unknown(window))}");
            Assert.Contains(window.EditorArea.Active!.Markers, m => m.Kind == MarkerKind.Warning && m.Message
                == "No resource of the AppHost is named 'conected', and nothing the service runs with gives a connection string of that name. Did you mean 'connected'?");

            Ui.PlaceAfter(editor, "GetConnectionString(\"cone");
            Ui.Run(window, AppActions.QuickFix);
            Ui.WaitFor(() => window.Assist.Offered.Contains("Change to connected"), "the declared name near the one no resource has, offered");
            Assert.Equal(("Change to connected", "a resource the AppHost declares"), (window.Assist.Offered[0], window.Assist.OfferedDetails[0]));
            Ui.Press(window, "ENTER");
            Assert.Equal(service.Replace("(\"conected\")", "(\"connected\")", StringComparison.Ordinal), editor.Document.Snapshot.ToString());
            Ui.WaitFor(() => Unknown(window).SetEquals(["connectd"]), "the warning to go once the name is a resource's");
            Ui.Run(window, EditorActions.Undo);
            Assert.Equal(service, editor.Document.Snapshot.ToString());

            Passenger.App.Mcp.PassengerTools agent = new(window);
            int at = service.IndexOf("ConnectionStrings:conn", StringComparison.Ordinal) + "ConnectionStrings:conn".Length;
            int line = service[..at].Count(c => c == '\n') + 1;
            int column = at - service.LastIndexOf('\n', at - 1);
            IReadOnlyList<string> actions = Ui.Await(agent.CodeActions("Api/Program.cs", line, column), "the code actions an agent asks for");
            Assert.Equal("Change to connected [quickfix]", actions[0]);
            string applied = Ui.Await(agent.ApplyCodeAction("Api/Program.cs", line, column, "Change to connected"), "the agent's fix made");
            Assert.Equal($"Applied 'Change to connected' to {Path.Combine("Api", "Program.cs")}", applied);
            Assert.Equal(service.Replace("ConnectionStrings:connectd", "ConnectionStrings:connected", StringComparison.Ordinal), File.ReadAllText(project.PathOf("Api/Program.cs")));
        }
        finally
        {
            File.Delete(settings);
            if (Directory.Exists(properties))
            {
                TestFolders.Delete(properties);
            }
        }

        static HashSet<string> Unknown(MainWindow window) => [.. window.EditorArea.Active!.Markers
            .Where(m => m.Message.StartsWith("No resource of the AppHost is named '", StringComparison.Ordinal)).Select(m => m.Message.Split('\'')[1])];
    }

    private void A_direct_HttpClient_address_has_a_warning_but_a_stale_fix_does_not_overwrite_the_AppHost(MainWindow window)
    {
        window.OpenFile(project.PathOf("Worker/Program.cs"));
        Ui.Settle();
        WaitForMissing(window, "worker", "api");
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "https+http://ap");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("Add WithReference(api) to worker"), "the service-discovery reference fix");
        string changed = File.ReadAllText(project.PathOf("Host/Program.cs")).Replace("builder.Build().Run();",
            "worker.WithReference(api);\nbuilder.Build().Run();\n// Changed after the fix was offered.\n", StringComparison.Ordinal);
        File.WriteAllText(project.PathOf("Host/Program.cs"), changed);
        Ui.WaitFor(() => !HasMissing(window), "the editor to observe the changed AppHost before accepting the stale offer");
        Choose(window, "Add WithReference(api) to worker");
        Ui.Settle();
        Assert.Equal(changed, File.ReadAllText(project.PathOf("Host/Program.cs")));
        Assert.Contains("changed", window.Status!, StringComparison.OrdinalIgnoreCase);
    }

    private void An_ambiguous_AppHost_or_unknown_graph_mutation_does_not_accuse_the_service(MainWindow window, bool mutation)
    {
        if (mutation)
        {
            RewriteInWindow(window, ("Host/Program.cs", Project.Host.Replace("builder.Build().Run();", "builder.Services.Clear();\nbuilder.Build().Run();", StringComparison.Ordinal)));
        }
        else
        {
            RewriteInWindow(window, ("OtherHost/Program.cs", Project.Host));
        }
        window.OpenFile(project.PathOf("Api/Program.cs"));
        Ui.Settle();
        Assert.False(HasMissing(window), "An unproven graph must not produce a missing-reference warning");
        Assert.DoesNotContain(window.EditorArea.Active!.Markers, m => m.Message.Contains("does not reference", StringComparison.Ordinal));
    }

    private void Configuration_resources_share_the_semantic_graph_for_generic_and_reordered_named_constant_AddProject_calls(MainWindow window)
    {
        RewriteInWindow(window, ("Host/Program.cs", Project.Host.Replace("var worker = builder.AddProject<Projects.Worker>(\"worker\");", """
            const string WorkerName = "worker";
            const string WorkerProject = "../Worker/Worker.csproj";
            builder.AddProject(projectPath: WorkerProject, name: WorkerName).WithReference(api);
            """, StringComparison.Ordinal)));
        window.OpenFile(project.PathOf("Host/Program.cs"));
        Ui.Settle();
        Ui.WaitFor(() => window.Configurations.Any(configuration => PathNames.Same(configuration.Project, PathNames.Canonical(project.PathOf("Host/Host.csproj")))),
            "the semantic AppHost configuration");
        RunConfiguration host = window.Configurations.First(configuration => PathNames.Same(configuration.Project, PathNames.Canonical(project.PathOf("Host/Host.csproj"))));
        Assert.True(window.SelectConfiguration(host.Name));
        Ui.Run(window, AppActions.FindAction);
        window.KeyTextInput("Edit Configurations");
        Ui.Press(window, "ENTER");
        RunConfigurationsDialog dialog = Assert.IsType<RunConfigurationsDialog>(window.RunConfigurationsDialog);
        Ui.WaitFor(() => dialog.AspireTable.Rows.Count == 2, "generic and unassigned named-argument project resources");
        Assert.Equal(["api", "worker"], dialog.AspireTable.Rows.Select(row => row.Service).Order(StringComparer.Ordinal));
        Assert.Contains(dialog.AspireTable.Rows, row => Equals(row.Project.SelectedItem, "Api"));
        Assert.Contains(dialog.AspireTable.Rows, row => Equals(row.Project.SelectedItem, "Worker"));
        DialogButtonsTests.Check(dialog);
        Assert.True(dialog.AspireTable.Classes.Contains(StyleClasses.Framed), "The Aspire resources are not the framed services table Compose's are");
        ComboBox worker = dialog.AspireTable.Rows.Single(row => row.Service == "worker").Action;
        Assert.Equal(["Run", "Debug", "Don't start"], Assert.IsType<ComposeServicesTable.Choice[]>(worker.ItemsSource).Select(c => c.Said.English));
        Assert.False(dialog.AspireTable.Rows.Single(row => row.Service == "worker").Project.IsEnabled, "A resource's project was offered as a choice, where its AppHost names it");
        Ui.Click(worker);
        Ui.Press(dialog, "END");
        Ui.Press(dialog, "ENTER");
        Ui.Click(dialog.OkButton);
        RunConfiguration kept = window.Configurations.First(configuration => configuration.Name == host.Name);
        Assert.Equal(ServiceStart.DontStart, kept.ServiceActions["worker"]);
        Assert.Equal(ServiceStart.Run, kept.ServiceActions["api"]);
        Assert.True(PathNames.Same(PathNames.Canonical(project.PathOf("Worker/Worker.csproj")), kept.ServiceProjects["worker"]),
            $"The worker's project was kept as {kept.ServiceProjects.GetValueOrDefault("worker")}");
    }

    /// <summary>A file no AppHost involves pays nothing for the AppHost in the folder: a key typed in it and its pause
    /// allocate on the UI thread under 8 bytes a line more with the open AppHost 5,000 lines longer; the AppHost's run
    /// icons stand through it, read again only as its own text changes; and the file's completion, context actions and
    /// declarations are the server's, Passenger's extension never asked.</summary>
    private void A_typing_pause_in_a_file_no_AppHost_involves_costs_nothing_of_Aspire(MainWindow window)
    {
        const int Notes = 5000;
        window.OpenFile(project.PathOf("Host/Program.cs"));
        Ui.Settle();
        OpenDocument host = window.EditorArea.Active!;
        int[] declared = [.. host.Text.Snapshot.ToString().Split('\n').Select((text, line) => (text, line))
            .Where(l => l.text.Contains("AddProject", StringComparison.Ordinal)).Select(l => l.line)];
        Ui.WaitFor(() => host.RunMarks.Select(m => m.Line).SequenceEqual(declared), "the AppHost's run icons beside its AddProject lines");
        window.OpenFile(project.PathOf("Plain/Notes.cs"));
        Ui.Settle();
        IReadOnlyList<RunMark> marks = host.RunMarks;
        long few = UiBytesPerPause(window);
        Assert.True(ReferenceEquals(marks, host.RunMarks), "Keys in a file no AppHost involves made the AppHost's run icons again");

        window.OpenFile(project.PathOf("Host/Program.cs"));
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.Length);
        Task copied = window.Clipboard!.SetTextAsync(string.Concat(Enumerable.Range(0, Notes).Select(i => $"\n// Note {i} of what the AppHost runs, which makes its text long.")));
        Ui.WaitFor(() => copied.IsCompleted, "the clipboard to take the notes");
        Ui.Press(window, Ui.Shortcut(EditorActions.Paste));
        Ui.WaitFor(() => host.Text.Snapshot.LineCount > Notes && !ReferenceEquals(marks, host.RunMarks) && host.RunMarks.Select(m => m.Line).SequenceEqual(declared),
            "the AppHost's run icons read again for its own text");
        window.OpenFile(project.PathOf("Plain/Notes.cs"));
        Ui.Settle();
        marks = host.RunMarks;
        long many = UiBytesPerPause(window);
        Assert.True(ReferenceEquals(marks, host.RunMarks), "Keys in a file no AppHost involves made the long AppHost's run icons again");
        long each = (many - few) / Notes;
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"A typing pause in a plain file allocated {many:N0} bytes on the UI thread with the open AppHost {Notes:N0} lines longer, {few:N0} without: {each} bytes a line.");
        Assert.True(each < 8, $"A typing pause in a file no AppHost involves allocated {many / 1024:N0} KB on the UI thread with the open AppHost {Notes:N0} lines longer, {few / 1024:N0} KB without: {each} bytes for each of its lines, which the pause read");

        editor = window.EditorArea.CodeEditor;
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        // Seen, never held: an ask of Aspire's handlers goes on as it would.
        Task asked = server.HoldNext(ExtensionMessage, AsksAspire, Task.CompletedTask);
        Ui.PlaceAfter(editor, "return ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("value"), "the server's completion in a file no AppHost involves");
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(editor, "Twi");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("Generate method 'Twice'"), "the server's fix in a file no AppHost involves");
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(editor, "Twice(val");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).Contains("int value", StringComparison.Ordinal),
            "Go to Declaration to reach the local in a file no AppHost involves");
        Assert.False(asked.IsCompleted, "Completion, Show Fixes and Refactorings or Go to Declaration in a file no AppHost involves asked Passenger's extension for Aspire's help");
    }

    /// <summary>How Passenger's extension is asked about a document.</summary>
    private const string ExtensionMessage = Passenger.Lsp.LspMethods.DispatchDocumentExtensionMessage;

    /// <summary>Passenger's extension's handlers of Aspire's help.</summary>
    private static readonly HashSet<string> AspireHandlers =
        [Handlers.AspireProjectDeclaration, Handlers.AspireCodeHelp, Handlers.AspireReferenceFix, Handlers.AspireRunResources, Handlers.AspireRename, Handlers.AspireParameters];

    /// <summary>Whether a message to Passenger's extension about a document asks one of Aspire's handlers.</summary>
    private static bool AsksAspire(object parameters) =>
        parameters is Passenger.Lsp.RoslynExtension.DispatchExtensionMessageParams { MessageName: { } handler } && AspireHandlers.Contains(handler);

    /// <summary>What a key typed in the plain file's comment and its pause allocate on the UI thread, the least of a few.</summary>
    private static long UiBytesPerPause(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "// Typed here:");
        editor.Focus();
        Ui.Settle();
        long least = long.MaxValue;
        for (int i = 0; i < 5; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.KeyTextInput("a");
            Ui.Settle();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return least;
    }

    private static bool HasMissing(MainWindow window) => window.CSharpService!.For(window.EditorArea.Active!)!.Diagnostics
        .Any(d => d.Source == "Passenger.Aspire");

    private static void WaitForMissing(MainWindow window, string service, string resource)
    {
        try
        {
            Ui.WaitFor(() => HasMissing(window), $"the missing {service} to {resource} reference warning");
        }
        catch (TimeoutException timeout)
        {
            Passenger.App.CSharp.CSharpDocument current = window.CSharpService!.For(window.EditorArea.Active!)!;
            string evidence;
            try
            {
                AspireHelp help = Ui.Await(current.Lsp!.ExtensionAsync<AspireHelp>(Handlers.AspireCodeHelp, new AspireHelpRequest(null, Explain: true)),
                    "semantic Aspire failure evidence", TimeSpan.FromSeconds(10));
                evidence = help.Evidence ?? "The semantic handler returned no evidence";
            }
            catch (Exception failed)
            {
                evidence = $"Semantic evidence request failed: {failed}";
            }
            string diagnostics = string.Join("\n", current.Diagnostics.Take(10).Select(d => $"{d.Source}: {d.Message}"));
            throw new TimeoutException($"{timeout.Message}\nStatus: {window.Status}\nDiagnostics:\n{diagnostics}\nAspire semantic evidence:\n{evidence}", timeout);
        }
        Assert.Contains(window.EditorArea.Active!.Markers, m => m.Kind == MarkerKind.Warning
            && m.Message.Contains($"'{service}' does not reference '{resource}'", StringComparison.Ordinal));
    }

    private static void Choose(MainWindow window, string label)
    {
        Ui.WaitFor(() => window.Assist.Offered.Contains(label), $"the native '{label}' action");
        int index = window.Assist.Offered.ToList().IndexOf(label);
        for (int i = 0; i < index; i++)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
    }

    /// <summary>Opens a project file and replaces its editor buffer in memory without saving to disk.</summary>
    private void OpenEdited(MainWindow window, string relative, string text)
    {
        window.OpenFile(project.PathOf(relative));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        string current = editor.Document.Snapshot.ToString();
        if (current != text)
        {
            editor.ApplyEdits([new TextEdit(0, current.Length, text)]);
            Ui.Settle();
        }
    }

    /// <summary>Dismisses popups, clears Confirm, closes all open tabs without saving and waits for Roslyn to hold disk text.</summary>
    private void ResetWindow(MainWindow window)
    {
        window.Confirm = null!;
        window.MouseMove(new Point(1, 1), RawInputModifiers.None);
        window.Assist.Dismiss(window);
        for (int i = 0; i < 4 && (window.IsPopupOpen || window.Assist.IsCompletionOpen || window.Assist.HoverCard is not null
            || window.Assist.SignatureCard is not null || window.Assist.Offered.Count > 0 || window.Assist.Renaming is not null); i++)
        {
            Ui.Press(window, "ESCAPE");
        }
        List<(string Path, string Text)> dirty = [];
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            if (open.Text.IsModified && open.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                && PathNames.IsUnder(open.Path, project.Folder) && File.Exists(open.Path))
            {
                dirty.Add((open.Path, File.ReadAllText(open.Path)));
            }
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        Ui.Settle();
        if (dirty.Count > 0 && window.CSharpService is { IsReady: true, Session: not null })
        {
            WaitHeld(window, dirty);
        }
    }

    /// <summary>Rewrites C# files on disk through the shared window, closes tabs and waits for Roslyn to hold them.</summary>
    private void RewriteInWindow(MainWindow window, params (string Relative, string Text)[] files)
    {
        ResetWindow(window);
        foreach ((string relative, string text) in files)
        {
            OpenEdited(window, relative, text);
        }
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        Ui.Settle();
        if (window.CSharpService is { IsReady: true, Session: not null } service)
        {
            Ui.Await(service.TakeInWrittenAsync(TimeSpan.FromSeconds(30), null, TestContext.Current.CancellationToken),
                "the language server to take in the rewritten files");
            WaitHeld(window, [.. files.Select(f => (project.PathOf(f.Relative), f.Text))]);
        }
    }

    /// <summary>Waits until Roslyn holds each given file at the exact text provided.</summary>
    private static void WaitHeld(MainWindow window, IReadOnlyList<(string Path, string Text)> files)
    {
        Dictionary<string, string> hashes = files.ToDictionary(
            f => PathNames.Canonical(f.Path),
            f => TextHash.Of(f.Text),
            PathNames.Comparer);
        string[] served = [.. hashes.Keys];
        Task<IReadOnlyList<TextHeld>>? asking = null;
        Ui.WaitFor(() =>
        {
            if (asking is { IsCompletedSuccessfully: true } done
                && hashes.All(want => done.Result.FirstOrDefault(h => PathNames.SameFile(h.Path, want.Key))?.Hash == want.Value))
            {
                return true;
            }
            if (asking is null || asking.IsCompleted)
            {
                asking = window.CSharpService!.Session!.HeldTextsAsync(served);
            }
            return false;
        }, $"the language server to hold {string.Join(", ", files.Select(f => Path.GetFileName(f.Path)))} as written");
    }

    public sealed class Project : SharedProject
    {
        internal const string OtherHost = "System.Console.WriteLine(\"No graph\");\n";

        internal const string Host = """
            using Aspire.Hosting;
            var builder = DistributedApplication.CreateBuilder(args);
            var db = builder.AddConnectionString("db");
            var connected = builder.AddConnectionString("connected");
            var api = builder.AddProject<Projects.Api>("api").WithReference(connected);
            var worker = builder.AddProject<Projects.Worker>("worker");
            builder.Build().Run();
            """;

        /// <summary>The Host's UserSecretsId: its user secrets are kept under the run's own folder (TestRun.UserSecrets).</summary>
        internal const string SecretsId = "passenger-aspire-help-host";

        internal const string Worker = "var builder = WebApplication.CreateBuilder(args);\nvar client = new HttpClient();\nclient.BaseAddress = new Uri(\"https+http://api\");\nbuilder.Build().Run();\n";

        internal const string Service = "var builder = WebApplication.CreateBuilder(args);\nvar missing = builder.Configuration.GetConnectionString(\"db\");\nvar known = builder.Configuration.GetConnectionString(\"connected\");\nbuilder.Build().Run();\n";

        /// <summary>A TypeScript AppHost (Aspire 17's apphost.mts) running the Orders service, which reads one connection string
        /// it is given and one it is not.</summary>
        internal const string TypeScriptHost = """
            import { createBuilder } from './.aspire/modules/aspire.mjs';

            const builder = await createBuilder();
            const db = await builder.addConnectionString("db");
            const store = await builder.addConnectionString("orders");
            const shop = await builder.addProject("shop", "../Orders/Orders.csproj")
                .withReference(store);
            await builder.build().run();

            """;

        /// <summary>The lines of the SDK the aspire CLI generates beside a TypeScript AppHost that its graph is read by.</summary>
        private const string TypeScriptSdk = """
                addConnectionString(name: string, options?: AddConnectionStringOptions): ResourceWithConnectionStringPromise;
                addProject(name: string, projectPath: string, options?: AddProjectOptions): ProjectResourcePromise;
                addParameter(name: string, options?: AddParameterOptions): ParameterResourcePromise;
                waitForResourceHealthy(resourceName: string): Promise<ResourceEventDto>;
            export interface ResourceWithConnectionString {
                withConnectionProperty(name: string, value: string | ReferenceExpression): ResourceWithConnectionStringPromise;
            }
            export interface ProjectResource {
                withReference(source: ProjectResource | ResourceWithConnectionString | string, options?: WithReferenceOptions): ProjectResourcePromise;
            }
            """;

        public Project() : base("aspire-help-")
        {
            WriteTo(Folder, SecretsId);
            // A service only a TypeScript AppHost runs.
            Put(Folder, "Shop.slnx", "<Solution><Project Path=\"Api/Api.csproj\" /><Project Path=\"Worker/Worker.csproj\" /><Project Path=\"Host/Host.csproj\" /><Project Path=\"OtherHost/OtherHost.csproj\" /><Project Path=\"Plain/Plain.csproj\" /><Project Path=\"Orders/Orders.csproj\" /></Solution>");
            Put(Folder, "Orders/Orders.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
            Put(Folder, "Orders/Program.cs", "var builder = WebApplication.CreateBuilder(args);\nvar orders = builder.Configuration.GetConnectionString(\"orders\");\nvar db = builder.Configuration.GetConnectionString(\"db\");\nbuilder.Build().Run();\n");
            Put(Folder, "TsHost/aspire.config.json", "{ \"appHost\": { \"path\": \"apphost.mts\", \"language\": \"typescript/nodejs\" } }\n");
            Put(Folder, "TsHost/.aspire/modules/aspire.mts", TypeScriptSdk);
            Put(Folder, "TsHost/apphost.mts", TypeScriptHost);
            // The AppHosts' graph is the starter's, in the package cache the test project's restore filled: never nuget.org.
            AspireApp.UseFeed(Folder);
        }

        public override ValueTask InitializeAsync() => new(PrepareAsync(byRealPath: true));

        /// <summary>The solution's files written into a folder, the Host's user secrets kept under <paramref name="secretsId"/>:
        /// this class's and an agent's test of the same code help (McpLanguagesTests).</summary>
        internal static void WriteTo(string folder, string secretsId)
        {
            Put(folder, "Shop.slnx", "<Solution><Project Path=\"Api/Api.csproj\" /><Project Path=\"Worker/Worker.csproj\" /><Project Path=\"Host/Host.csproj\" /><Project Path=\"OtherHost/OtherHost.csproj\" /><Project Path=\"Plain/Plain.csproj\" /></Solution>");
            // A project no AppHost references, whose files Aspire's help leaves alone.
            Put(folder, "Plain/Plain.csproj", TestProjects.Library());
            Put(folder, "Plain/Notes.cs", "namespace Plain;\n\npublic static class Notes\n{\n    // Typed here:\n    public static int Count()\n    {\n        int value = 1;\n        return Twice(value);\n    }\n}\n");
            foreach (string name in new[] { "Api", "Worker" })
            {
                Put(folder, $"{name}/{name}.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
            }
            Put(folder, "Api/Program.cs", Service);
            Put(folder, "Worker/Program.cs", Worker);
            foreach (string name in new[] { "Host", "OtherHost" })
            {
                Put(folder, $"{name}/{name}.csproj", $"""
                    <Project Sdk="Microsoft.NET.Sdk">
                      <Sdk Name="Aspire.AppHost.Sdk" Version="{AspireApp.TemplatesVersion}" />
                      <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>{TestProjects.Framework}</TargetFramework><ImplicitUsings>enable</ImplicitUsings><IsAspireHost>true</IsAspireHost>{(name == "Host" ? $"<UserSecretsId>{secretsId}</UserSecretsId>" : "")}</PropertyGroup>
                      <ItemGroup><PackageReference Include="Aspire.Hosting.AppHost" Version="{AspireApp.TemplatesVersion}" /><ProjectReference Include="../Api/Api.csproj" /><ProjectReference Include="../Worker/Worker.csproj" /></ItemGroup>
                    </Project>
                    """);
            }
            Put(folder, "Host/Program.cs", Host);
            Put(folder, "OtherHost/Program.cs", OtherHost);
        }

        private static void Put(string folder, string name, string text) => TestFolders.Write(folder, name, text);
    }
}
