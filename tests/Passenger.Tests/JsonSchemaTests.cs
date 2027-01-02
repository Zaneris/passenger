using System.Collections.Concurrent;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>The schemas Passenger carries reach the files they are for that name none themselves, through the JSON and
/// YAML servers, and what the tools they describe take is never marked; one a file names on the web is downloaded, as a
/// page's stylesheet is, once the folder is trusted; on files of a folder of the test's own with no C# language server; a test that cannot find Node.js skips, saying so.</summary>
public sealed class JsonSchemaTests
{
    /// <summary>A JSON file's schema takes what its tool takes: appsettings, tsconfig and a file-based program's
    /// run.json.</summary>
    [AvaloniaFact]
    public void A_jsons_schema_reads_its_values_as_their_tools_read_them()
    {
        Flow.Step(nameof(Appsettings_takes_serilogs_keys_in_any_case_as_dotnet_configuration_reads_them),
            Appsettings_takes_serilogs_keys_in_any_case_as_dotnet_configuration_reads_them);
        OpenWindows.CloseAll();
        Flow.Step(nameof(Tsconfig_takes_compiler_option_values_in_any_case_as_typescript_reads_them),
            Tsconfig_takes_compiler_option_values_in_any_case_as_typescript_reads_them);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_file_based_programs_run_json_is_checked_and_completed_by_the_launch_settings_schema),
            A_file_based_programs_run_json_is_checked_and_completed_by_the_launch_settings_schema);
    }

    /// <summary>A schema a JSON or YAML file names is read only from this machine's disk.</summary>
    [AvaloniaFact]
    public void A_schema_is_read_only_from_this_machine()
    {
        Flow.Step(nameof(A_schema_a_file_names_is_read_from_this_machines_disk_and_never_from_another_machines),
            A_schema_a_file_names_is_read_from_this_machines_disk_and_never_from_another_machines);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_schema_a_yaml_file_names_is_read_from_this_machines_disk_and_never_from_another_machines),
            A_schema_a_yaml_file_names_is_read_from_this_machines_disk_and_never_from_another_machines);
    }

    /// <summary>What a folder's files name on the web, a stand-in on this machine, is asked for only while the folder is
    /// trusted: a JSON file's schema and a YAML file's, each marked saying why until then and asked for once by the trust
    /// itself, and a page's stylesheet; an address only another folder's file names isn't; once the trust is taken back no other
    /// is.</summary>
    [AvaloniaFact]
    public void What_a_folders_files_name_on_the_web_is_downloaded_only_while_the_folder_is_trusted()
    {
        DockerFilesTests.Shop.SkipWithoutNode(yaml: true);
        string folder = PathNames.Canonical(TestFolders.Create("schema-web-"));
        ConcurrentQueue<string> fetched = [];
        using StandInHttp web = new(async exchange =>
        {
            fetched.Enqueue(exchange.Path);
            await (exchange.Path.EndsWith(".css", StringComparison.Ordinal) ? exchange.ReplyAsync(200, "text/css", ".from-web{color:red}")
                : exchange.ReplyAsync(200, "application/json", """{ "type": "object", "properties": { "name": { "type": "string" } } }"""));
        });
        string Address(string name) => $"http://schemas.invalid/{name}";
        foreach (string when in (string[])["before", "after"])
        {
            TestFolders.Write(folder, $"{when}.json", $"{{\n  \"$schema\": \"{Address($"{when}-json")}\",\n  \"name\": 5\n}}\n");
            TestFolders.Write(folder, $"{when}.yaml", $"# yaml-language-server: $schema={Address($"{when}-yaml")}\nname: 5\n");
            TestFolders.Write(folder, $"{when}.html", $"<html><head><link rel=\"stylesheet\" href=\"{web.Root}/{when}.css\"></head><body class=\"from-web\"></body></html>\n");
        }
        string? was = Environment.GetEnvironmentVariable(JsonSchemas.Variable);
        Environment.SetEnvironmentVariable(JsonSchemas.Variable, web.Root + "/");
        string other = PathNames.Canonical(TestFolders.Create("schema-other-"));
        using IDisposable asked = WorkspaceTrust.Ask(folder), askedOther = WorkspaceTrust.Ask(other);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ApplySettings(window.Settings with { DownloadStylesheets = true });
            Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
            Ui.ClickButton(window.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
            OpenDocument json = Withheld("before.json", Address("before-json")), yaml = Withheld("before.yaml", Address("before-yaml"));
            Assert.Equal([WebWords.NotDownloadedUntrusted($"{web.Root}/before.css")], Styles("before.html").Unread);
            Assert.True(fetched.IsEmpty, $"Before the folder was trusted, {string.Join(", ", fetched)} were asked of the web");

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            foreach (OpenDocument document in (OpenDocument[])[json, yaml])
            {
                Ui.WaitFor(() => document.Markers.Any(m => m.Message.Contains("Incorrect type", StringComparison.Ordinal)),
                    () => $"{document.Name} checked by its schema once the folder is trusted, where it has [{string.Join("; ", document.Markers.Select(m => m.Message))}]", TimeSpan.FromMinutes(2));
            }
            Assert.Contains("from-web", Styles("before.html").Classes.Keys);
            string[] once = ["/before-json", "/before-yaml", "/before.css"];
            Assert.Equal(once, fetched.Order(StringComparer.Ordinal));

            // A file of another folder is not trusted by this one's trust, until a file here names the same address.
            Withheld(TestFolders.Write(other, "far.json", $"{{\n  \"$schema\": \"{Address("far-json")}\",\n  \"name\": 5\n}}\n"), Address("far-json"));
            Assert.Equal(once, fetched.Order(StringComparer.Ordinal));
            File.Copy(Path.Combine(other, "far.json"), Path.Combine(folder, "near.json"));
            window.OpenFile(Path.Combine(folder, "near.json"));
            Ui.Settle();
            OpenDocument near = window.EditorArea.Active!;
            Ui.WaitFor(() => near.Markers.Any(m => m.Message.Contains("Incorrect type", StringComparison.Ordinal)),
                () => $"near.json checked by the schema refused to a file of another folder, where it has [{string.Join("; ", near.Markers.Select(m => m.Message))}]", TimeSpan.FromMinutes(2));
            once = [.. once, "/far-json"];
            Assert.Equal(once.Order(StringComparer.Ordinal), fetched.Order(StringComparer.Ordinal));

            WorkspaceTrust.TakeBack(folder);
            Ui.WaitFor(() => !window.Session.Trusted, "the folder's trust taken back");
            Withheld("after.json", Address("after-json"));
            Withheld("after.yaml", Address("after-yaml"));
            Assert.Equal([WebWords.NotDownloadedUntrusted($"{web.Root}/after.css")], Styles("after.html").Unread);
            Assert.Equal(once.Order(StringComparer.Ordinal), fetched.Order(StringComparer.Ordinal));
        }
        finally
        {
            window.Close();
            Environment.SetEnvironmentVariable(JsonSchemas.Variable, was);
        }

        // A file opened, once its server says that its schema waits for the folder's trust.
        OpenDocument Withheld(string name, string address)
        {
            window.OpenFile(Path.Combine(folder, name));
            Ui.Settle();
            OpenDocument document = window.EditorArea.Active!;
            Ui.WaitFor(() => document.Markers.Any(m => m.Message.Contains(WebWords.NotDownloadedUntrusted(address).English, StringComparison.Ordinal)),
                () => $"the mark saying {name}'s schema waits for the folder's trust, where it has [{string.Join("; ", document.Markers.Select(m => m.Message))}]", TimeSpan.FromMinutes(2));
            return document;
        }

        PageClasses Styles(string name) => Ui.Landed(window.Session.Stylesheets.ClassesAsync(Path.Combine(folder, name), CancellationToken.None), $"the classes {name} links");
    }

    /// <summary>A file-based program's app.run.json beside its app.cs, naming no schema, takes the launch settings' schema a
    /// project's launchSettings.json takes: a value of the wrong type is marked, and a profile completes its properties.</summary>
    private void A_file_based_programs_run_json_is_checked_and_completed_by_the_launch_settings_schema()
    {
        WebLanguagesTests.SkipWithoutNode();
        string folder = PathNames.Canonical(TestFolders.Create("run-json-"));
        TestFolders.Write(folder, "app.cs", "Console.WriteLine(args.Length);\n");
        TestFolders.Write(folder, "app.run.json", """
            {
              "profiles": {
                "greet": {
                  "commandName": "Project",
                  "launchBrowser": "yes"
                }
              }
            }

            """);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(Path.Combine(folder, "app.run.json"));
            Ui.Settle();
            OpenDocument document = window.EditorArea.Active!;
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Warning), "the warning where launchBrowser is not the boolean the launch settings' schema says");
            Marker warning = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Warning);
            Assert.Equal("\"yes\"", editor.Document.Snapshot.GetText(warning.Range.Start, warning.Range.Length));
            Assert.Contains("Incorrect type. Expected \"boolean\"", warning.Message, StringComparison.Ordinal);

            Ui.PlaceAfter(editor, "\"commandName\": \"Project\",");
            Ui.Press(window, "ENTER");
            window.KeyTextInput("\"");
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("commandLineArgs") && window.Assist.CompletionLabels.Contains("environmentVariables"),
                () => $"a launch profile's properties offered from the launch settings' schema, where completion offers [{string.Join(", ", window.Assist.CompletionLabels.Take(10))}]");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A schema a file names on this machine's disk (its <c>$schema</c> beside it) is read and checks the file; one
    /// naming another machine's file (<c>file://host/share/…</c>, which Windows would sign in to as the person) is never
    /// asked of the disk, by Passenger or the JSON server, its file marked saying why and left unchecked.</summary>
    private void A_schema_a_file_names_is_read_from_this_machines_disk_and_never_from_another_machines()
    {
        WebLanguagesTests.SkipWithoutNode();
        string folder = PathNames.Canonical(TestFolders.Create("schema-files-"));
        TestFolders.Write(folder, "named.schema.json", """{ "type": "object", "properties": { "name": { "type": "string" } } }""" + "\n");
        TestFolders.Write(folder, "near.json", "{\n  \"$schema\": \"./named.schema.json\",\n  \"name\": 5\n}\n");
        TestFolders.Write(folder, "far.json", "{\n  \"$schema\": \"file://far.invalid/share/named.schema.json\",\n  \"name\": 5\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(Path.Combine(folder, "near.json"));
            Ui.Settle();
            OpenDocument near = window.EditorArea.Active!;
            Ui.WaitFor(() => near.Markers.Any(m => m.Message.Contains("Incorrect type. Expected \"string\"", StringComparison.Ordinal)),
                () => $"the mark on the name the schema beside the file refuses, where near.json has [{string.Join("; ", near.Markers.Select(m => m.Message))}]");

            window.OpenFile(Path.Combine(folder, "far.json"));
            Ui.Settle();
            OpenDocument far = window.EditorArea.Active!;
            Ui.WaitFor(() => far.Markers.Any(m => m.Message.Contains("Passenger reads a schema's file only from this machine's own disks", StringComparison.Ordinal)),
                () => $"the mark saying another machine's schema is not read, where far.json has [{string.Join("; ", far.Markers.Select(m => m.Message))}]");
            Assert.True(!far.Markers.Any(m => m.Message.Contains("Incorrect type", StringComparison.Ordinal)),
                $"far.json was checked by a schema read from another machine: [{string.Join("; ", far.Markers.Select(m => m.Message))}]");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A schema a YAML file names on this machine's disk (its modeline's, beside it) is read and checks the file;
    /// one naming another machine's file (<c>file://host/share/…</c>) is never asked of the disk, by Passenger or the YAML
    /// server, which asks Passenger for each schema's file, its file marked saying why and left unchecked.</summary>
    private void A_schema_a_yaml_file_names_is_read_from_this_machines_disk_and_never_from_another_machines()
    {
        DockerFilesTests.Shop.SkipWithoutNode(yaml: true);
        string folder = PathNames.Canonical(TestFolders.Create("yaml-schema-files-"));
        TestFolders.Write(folder, "named.schema.json", """{ "type": "object", "properties": { "name": { "type": "string" } } }""" + "\n");
        TestFolders.Write(folder, "near.yaml", "# yaml-language-server: $schema=./named.schema.json\nname: 5\n");
        TestFolders.Write(folder, "far.yaml", "# yaml-language-server: $schema=file://far.invalid/share/named.schema.json\nname: 5\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(Path.Combine(folder, "near.yaml"));
            Ui.Settle();
            OpenDocument near = window.EditorArea.Active!;
            Ui.WaitFor(() => near.Markers.Any(m => m.Message.Contains("Incorrect type. Expected \"string\"", StringComparison.Ordinal)),
                () => $"the mark on the name the schema beside the file refuses, where near.yaml has [{string.Join("; ", near.Markers.Select(m => m.Message))}]");

            window.OpenFile(Path.Combine(folder, "far.yaml"));
            Ui.Settle();
            OpenDocument far = window.EditorArea.Active!;
            Ui.WaitFor(() => far.Markers.Any(m => m.Message.Contains("Passenger reads a schema's file only from this machine's own disks", StringComparison.Ordinal)),
                () => $"the mark saying another machine's schema is not read, where far.yaml has [{string.Join("; ", far.Markers.Select(m => m.Message))}]");
            Assert.True(!far.Markers.Any(m => m.Message.Contains("Incorrect type", StringComparison.Ordinal)),
                $"far.yaml was checked by a schema read from another machine: [{string.Join("; ", far.Markers.Select(m => m.Message))}]");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>.NET's configuration reads keys in any case, so Serilog's and Kestrel's do in appsettings.json: each is
    /// checked as its own spelling is (an argument's name that is none marked under lower-case keys), a key required in
    /// any case.</summary>
    private void Appsettings_takes_serilogs_keys_in_any_case_as_dotnet_configuration_reads_them()
    {
        List<(string Text, string Message)> marked = Marked("appsettings.json", """
            {
              "AllowedHosts": 5,
              "Serilog": {
                "minimumlevel": "Debug",
                "using": ["Serilog.Sinks.Console"],
                "enrich": ["FromLogContext"],
                "writeto": [{ "name": "Console", "args": { "outputTemplate": "{Message}", "1st": "x" } }]
              },
              "Kestrel": { "Endpoints": { "Http": { "url": "http://localhost:5000" } } }
            }

            """, "5");
        Assert.True(marked.Count == 1 && marked[0].Text == "\"1st\"", $"Keys Serilog and Kestrel read are marked as wrong, or an argument's name under "
            + $"lower-case keys is not, where the file has {Said(marked)}");
    }

    /// <summary>TypeScript reads a compiler option's named value in any case, so tsconfig.json marks none of them.</summary>
    private void Tsconfig_takes_compiler_option_values_in_any_case_as_typescript_reads_them()
    {
        List<(string Text, string Message)> marked = Marked("tsconfig.json", """
            {
              "compilerOptions": {
                "moduleResolution": "BUNDLER",
                "jsx": "REACT-JSX",
                "module": "NODE16",
                "newLine": "Lf",
                "moduleDetection": "Force",
                "strict": "yes"
              }
            }

            """, "\"yes\"");
        Assert.True(marked.Count == 0, $"Option values TypeScript reads are marked as wrong, where the file has {Said(marked)}");
    }

    /// <summary>The file written alone in a folder of its own and opened with no C# server, read once its server has checked
    /// it against its schema: what it marks, as the text marked and the message, but the one value the test gives it of the
    /// wrong type, <paramref name="wrong"/>, whose mark says the check is in.</summary>
    private static List<(string Text, string Message)> Marked(string name, string text, string wrong)
    {
        WebLanguagesTests.SkipWithoutNode();
        string folder = PathNames.Canonical(TestFolders.Create("schema-"));
        TestFolders.Write(folder, name, text);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(Path.Combine(folder, name));
            Ui.Settle();
            OpenDocument document = window.EditorArea.Active!;
            CodeEditor editor = window.EditorArea.CodeEditor;
            string Text(Marker marker) => editor.Document.Snapshot.GetText(marker.Range.Start, marker.Range.Length);
            Ui.WaitFor(() => document.Markers.Any(m => Text(m) == wrong), () => $"the mark on {wrong}, which the schema refuses, where {name} has {Said([.. document.Markers.Select(m => (Text(m), m.Message))])}");
            List<(string Text, string Message)> marked = [.. document.Markers.Select(m => (Text(m), m.Message))];
            Assert.Single(marked, m => m.Text == wrong);
            return [.. marked.Where(m => m.Text != wrong)];
        }
        finally
        {
            window.Close();
        }
    }

    private static string Said(List<(string Text, string Message)> marked) =>
        marked.Count == 0 ? "nothing marked" : $"{marked.Count} marked: {string.Join("; ", marked.Select(m => $"{m.Text}: {m.Message}"))}";
}
