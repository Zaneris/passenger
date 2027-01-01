using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;
using Passenger.Workspace.CustomTools;

namespace Passenger.UnitTests.Workspace;

/// <summary>The code the custom tools of older projects make of a file, held to files Visual Studio's own tools wrote in public
/// repositories (CustomTools/, named in THIRD_PARTY_NOTICES.md): letter for letter, over the file there and with none.</summary>
public class CustomToolTests
{
    private static readonly string Folder = Path.GetFullPath(OperatingSystem.IsWindows() ? @"C:\work\App" : "/work/App");

    private static string Golden(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "CustomTools", name + ".txt")).ReplaceLineEndings("\n");

    private static async Task<IReadOnlyList<ToolFile>> MadeAsync(string file, string text, string root, string? space = null, string? last = null, bool isPublic = false, bool basic = false,
        params (string Path, string Text)[] there) => (await AnswerAsync(file, text, root, space, last, isPublic, basic, there)).Files;

    private static async Task<ToolMade> AnswerAsync(string file, string text, string root, string? space = null, string? last = null, bool isPublic = false, bool basic = false,
        params (string Path, string Text)[] there)
    {
        string At(string path) => Path.Combine([Folder, .. path.Split('/')]);
        EvaluatedItem item = new(MSBuildNames.None, At(file), Tool: new ItemTool(isPublic ? "PublicSettingsSingleFileGenerator" : "SettingsSingleFileGenerator", last, space));
        EvaluatedProject read = new()
        {
            Path = At(basic ? "App.vbproj" : "App.csproj"),
            OutputType = "Exe",
            Items = [item, .. there.Select(t => new EvaluatedItem(MSBuildNames.None, At(t.Path), Tool: t.Path.EndsWith(".settings", StringComparison.Ordinal) ? item.Tool : null))],
            Properties = new Dictionary<string, EvaluatedProperty> { [CarriedProperties.RootNamespace] = new(root, Own: true) },
        };
        ProjectModel project = ProjectModel.From(read.Path, read);
        Assert.Equal(item, CustomTool.ItemOf(project, item.Path));
        return await CustomTool.Of(item)!.MakeAsync(new ToolAsk(project, item, text, path => there.Where(t => At(t.Path) == path).Select(t => t.Text).FirstOrDefault()), TestContext.Current.CancellationToken);
    }

    /// <summary>Each file's class as Visual Studio wrote it, from its .settings file alone but for the versions it names, and the same
    /// again over it.</summary>
    [Fact]
    public Task Settings_make_the_class_Visual_Studio_makes_of_them() => Cases.EachAsync<(string Name, string Root, bool Basic)>(
        [
            ("ReportingServices", "Microsoft.Samples.ReportingServices.CustomSecurity", false),
            ("ReportSync", "ReportSync", false),
            ("ImOnlyResting", "Swensen.Ior", false),
            ("BulkCrapUninstaller", "BulkCrapUninstaller", false),
            ("BLToolkit", "Templates.VB", true),
            ("EasyLinkFileViewer", "", true),
        ],
        async row =>
        {
            string language = row.Basic ? "vb" : "cs";
            string file = row.Basic ? "My Project/Settings.settings" : "Properties/Settings.settings";
            string output = Path.ChangeExtension(file, $".Designer.{language}");
            string wanted = Golden($"{row.Name}.Designer.{language}");
            string? space = row.Basic ? "My" : null;
            IReadOnlyList<ToolFile> over = await MadeAsync(file, Golden($"{row.Name}.settings"), row.Root, space, "Settings.Designer." + language, wanted.Contains("public sealed", StringComparison.Ordinal), row.Basic, (output, wanted));
            Assert.Equal(wanted, Assert.Single(over).Text);
            Assert.Equal(Path.Combine([Folder, .. output.Split('/')]), over[0].Path);
            // With no file there it names a version of its own, and says what it says in English.
            IReadOnlyList<ToolFile> first = await MadeAsync(file, Golden($"{row.Name}.settings"), row.Root, space, null, wanted.Contains("public sealed", StringComparison.Ordinal), row.Basic);
            Assert.Equal(Code(wanted), Code(Assert.Single(first).Text));

            static IEnumerable<string> Code(string text) => text.Split('\n').Skip(9).Where(l => !l.Contains("GeneratedCodeAttribute", StringComparison.Ordinal) && !l.Contains("Sub AutoSaveSettings(", StringComparison.Ordinal));
        }, row => row.Name);

    /// <summary>As the settings': each class made again over the file as it was, and with none but where its words are another language's
    /// or a person changed them.</summary>
    [Fact]
    public Task Resources_make_the_class_Visual_Studio_makes_of_them() => Cases.EachAsync<(string Name, string Output, string Tool, string? Space, string Root, bool Anew)>(
        [
            ("MicroWin", "Properties/Resources.Designer.cs", "PublicResXFileCodeGenerator", null, "MicroWin", false),
            ("ReportSyncResources", "Properties/Resources.Designer.cs", "ResXFileCodeGenerator", null, "ReportSync", true),
            ("Cupscale", "Properties/Resources.Designer.cs", "PublicResXFileCodeGenerator", null, "Cupscale", true),
            ("EasyLinkFileViewerResources", "My Project/Resources.Designer.vb", "VbMyResourcesResXFileCodeGenerator", "My.Resources", "", true),
            ("AppDesigner", "Resources/Designer.Designer.vb", "ResXFileCodeGenerator", "My.Resources", "", false),
        ],
        async row =>
        {
            string wanted = Golden($"{row.Name}.Designer.{row.Output[^2..]}"), text = Golden(row.Name + ".resx").ReplaceLineEndings("\r\n");
            Assert.Equal(wanted, await MadeAsync(wanted));
            if (row.Anew)
            {
                Assert.Equal(Code(wanted), Code(await MadeAsync(null)));
            }

            async Task<string> MadeAsync(string? before)
            {
                string file = Path.Combine([Folder, .. row.Output.Replace(row.Output[row.Output.IndexOf(".Designer", StringComparison.Ordinal)..], ".resx", StringComparison.Ordinal).Split('/')]);
                EvaluatedItem item = new(MSBuildNames.EmbeddedResource, file, Tool: new ItemTool(row.Tool, Path.GetFileName(row.Output), row.Space));
                EvaluatedProject read = new()
                {
                    Path = Path.Combine(Folder, row.Output.EndsWith("vb", StringComparison.Ordinal) ? "App.vbproj" : "App.csproj"), Items = [item],
                    Properties = new Dictionary<string, EvaluatedProperty> { [CarriedProperties.RootNamespace] = new(row.Root, Own: true) },
                };
                string output = Path.Combine([Folder, .. row.Output.Split('/')]);
                ToolMade made = await CustomTool.Of(item)!.MakeAsync(new ToolAsk(ProjectModel.From(read.Path, read), item, text, path => path == output ? before
                    : path.EndsWith("shipped-files-version.txt", StringComparison.Ordinal) ? Golden("shipped-files-version").ReplaceLineEndings("\r\n") : null), TestContext.Current.CancellationToken);
                return Assert.Single(made.Files).Text;
            }

            static IEnumerable<string> Code(string text) => text.Split('\n').Skip(9).Where(l => !l.Contains("GeneratedCodeAttribute", StringComparison.Ordinal));
        }, row => row.Name);

    /// <summary>What .NET Framework's generator writes is put as Visual Studio leaves it, which the window's test holds whole on
    /// Windows: here its own additions are taken out of Visual Studio's file and put back.</summary>
    [Fact]
    public void A_data_sets_code_is_finished_as_Visual_Studio_finishes_it()
    {
        foreach ((string name, string language) in (ReadOnlySpan<(string, string)>)[("Staff", "cs"), ("Orders", "vb")])
        {
            string wanted = Golden($"{name}.Designer.{language}");
            string made = wanted.Replace("\n#pragma warning disable 1591\n", string.Empty, StringComparison.Ordinal).Replace("\n#pragma warning restore 1591", string.Empty, StringComparison.Ordinal);
            made = System.Text.RegularExpressions.Regex.Replace(made, "TypedDataSetGenerator\", \"[0-9.]+\"", "TypedDataSetGenerator\", \"4.0.0.0\"");
            Assert.NotEqual(wanted, made);
            Assert.Equal(wanted, DataSetTool.Finished(made, wanted, language == "vb"));
        }
    }

    private const string Head = "<?xml version='1.0' encoding='utf-8'?>\n<SettingsFile xmlns=\"http://schemas.microsoft.com/VisualStudio/2004/01/settings\" CurrentProfile=\"(Default)\">\n  <Settings>\n";

    private static string File_(params string[] settings) => Head + string.Concat(settings) + "  </Settings>\n</SettingsFile>";

    private static string Setting(string name, string value, string type = "System.String", string scope = "User", string more = "") =>
        $"    <Setting Name=\"{name}\"{more} Type=\"{type}\" Scope=\"{scope}\">\n      <Value Profile=\"(Default)\">{value}</Value>\n    </Setting>\n";

    [Fact]
    public Task What_the_project_says_of_the_file_and_what_can_not_be_code_is_heard() => Cases.AllAsync(
        ("the namespace asked for wins, else the project's and the folders', each a name code can have", async () =>
        {
            Assert.Contains("namespace Asked.For {", Assert.Single(await MadeAsync("Settings.settings", File_(), "App", "Asked.For")).Text);
            ToolFile made = Assert.Single(await MadeAsync("My-Files/2nd/App settings.settings", File_(), "App"));
            Assert.Contains("namespace App.My_Files._2nd {", made.Text);
            Assert.Contains("partial class App_settings :", made.Text);
            string older = Assert.Single(await MadeAsync("My Project/Settings.settings", File_(), "App", "My", basic: true)).Text;
            Assert.StartsWith("Namespace My\n", older[older.IndexOf("Namespace", StringComparison.Ordinal)..]);
            string bare = older.Replace("\nNamespace My\n    \n    <Global.System", "\n\n<Global.System", StringComparison.Ordinal);
            Assert.NotEqual(older, bare);
            string again = (await MadeAsync("My Project/Settings.settings", File_(), "App", basic: true, there: ("My Project/Settings.Designer.vb", bare)))[0].Text;
            Assert.Contains("\n\n\n<Global.System.Runtime.CompilerServices.CompilerGeneratedAttribute(),  _\n", again);
            Assert.Contains("Settings() As Global.App.Settings\n", again);
            Assert.Equal("App settings.Designer.cs", Path.GetFileName(made.Path));
        }),
        ("a description is the property's documentation and its attribute", async () =>
        {
            string made = Assert.Single(await MadeAsync("Settings.settings", File_(Setting("Title", "a", more: " Description=\"Over &lt;all&gt;\"")), "App")).Text;
            Assert.Contains("        /// <summary>\n        /// Over &lt;all&gt;\n        /// </summary>\n        [global::System.Configuration.UserScopedSettingAttribute()]\n"
                + "        [global::System.Configuration.SettingsDescriptionAttribute(\"Over <all>\")]\n", made);
        }),
        ("a long text breaks after its 81st character, and every 80th from there, a pair of surrogates kept whole and an empty part last where it ends there", async () =>
        {
            string first = new('a', 80), next = new('b', 80);
            foreach ((string value, string wanted) in new[]
            {
                (first + "a", $"\"{first}a\" +\n            \"\""),
                (first + "a" + next + "c", $"\"{first}a\" +\n            \"{next}\" +\n            \"c\""),
                (first + "\U0001F600" + "c", $"\"{first}\U0001F600\" +\n            \"c\""),
            })
            {
                string made = Assert.Single(await MadeAsync("Settings.settings", File_(Setting("Title", value)), "App")).Text;
                Assert.Contains($"DefaultSettingValueAttribute({wanted})]\n", made);
            }
        }),
        ("one that is no settings file, or has a setting code can't, makes nothing and says where", async () =>
        {
            foreach ((string text, Words why, int line) in new (string, Words, int)[]
                { ("<SettingsFile", CustomToolWords.NotXml, 1), ("<configuration />", CustomToolWords.NotSettings, 1), (File_(Setting("Two words", "a")), CustomToolWords.NoSettingName(Words.Code("Two words")), 4),
                  (File_(Setting("Title", "a"), Setting("title", "b")), CustomToolWords.SettingTwice(Words.Code("title")), 7) })
            {
                CustomToolFailure failed = await Assert.ThrowsAsync<CustomToolFailure>(() => MadeAsync("Settings.settings", text, "App"));
                Assert.Equal((why, line), (failed.Why, failed.Line));
            }
        }));

    [Fact]
    public Task The_configuration_s_sections_follow_the_settings() => Cases.AllAsync(
        ("the first settings of a configuration declare their sections before all else", async () =>
        {
            string made = await ConfiguredAsync("<configuration>\n  <startup />\n</configuration>\n", null,
                Setting("Title", "a&lt;b"), Setting("Home", "http://a", "(Web Service URL)", "Application"), Setting("Shop", "Data Source=.", "(Connection string)", "Application"));
            Assert.Equal("<configuration>\n  <configSections>\n"
                + "    <sectionGroup name=\"userSettings\" type=\"System.Configuration.UserSettingsGroup, System, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\">\n"
                + "      <section name=\"App.Settings\" type=\"System.Configuration.ClientSettingsSection, System, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\" allowExeDefinition=\"MachineToLocalUser\" requirePermission=\"false\" />\n"
                + "    </sectionGroup>\n"
                + "    <sectionGroup name=\"applicationSettings\" type=\"System.Configuration.ApplicationSettingsGroup, System, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\">\n"
                + "      <section name=\"App.Settings\" type=\"System.Configuration.ClientSettingsSection, System, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\" requirePermission=\"false\" />\n"
                + "    </sectionGroup>\n  </configSections>\n  <startup />\n"
                + "  <userSettings>\n    <App.Settings>\n      <setting name=\"Title\" serializeAs=\"String\">\n        <value>a&lt;b</value>\n      </setting>\n    </App.Settings>\n  </userSettings>\n"
                + "  <applicationSettings>\n    <App.Settings>\n      <setting name=\"Home\" serializeAs=\"String\">\n        <value>http://a</value>\n      </setting>\n    </App.Settings>\n  </applicationSettings>\n"
                + "  <connectionStrings>\n    <add name=\"App.Settings.Shop\" connectionString=\"Data Source=.\" />\n  </connectionStrings>\n</configuration>\n", made);
        }),
        ("a value the code stated moves with the file's, one written by hand stays, one gone goes and one that changed its scope moves", async () =>
        {
            string[] was = [Setting("Title", "a"), Setting("Hand", "a"), Setting("Gone", "a"), Setting("Moves", "a")];
            string configuration = await ConfiguredAsync("<configuration>\n  <startup />\n</configuration>\n", null, was);
            string edited = configuration.Replace("\"Hand\" serializeAs=\"String\">\n        <value>a<", "\"Hand\" serializeAs=\"String\">\n        <value>mine<", StringComparison.Ordinal);
            Assert.NotEqual(configuration, edited);
            string code = (await MadeAsync("Settings.settings", File_(was), "App"))[0].Text;
            string made = await ConfiguredAsync(edited, code, Setting("Title", "b"), Setting("Hand", "b"), Setting("Moves", "a", scope: "Application"));
            Assert.Contains("\"Title\" serializeAs=\"String\">\n        <value>b<", made);
            Assert.Contains("\"Hand\" serializeAs=\"String\">\n        <value>mine<", made);
            Assert.DoesNotContain("Gone", made);
            Assert.True(made.IndexOf("\"Moves\"", StringComparison.Ordinal) > made.IndexOf("<applicationSettings>", StringComparison.Ordinal));
        }),
        ("a class of another name than its code had keeps its values in the configuration, what a person wrote or took out there too", async () =>
        {
            string[] settings = [Setting("Title", "a"), Setting("Hand", "a"), Setting("Out", "a"), Setting("Rows", "20", "System.Int32", "Application"), Setting("Shop", "Data Source=.", "(Connection string)", "Application")];
            foreach ((bool basic, string code) in ((bool, string)[])[(false, "Settings.Designer.cs"), (true, "My Project/Settings.Designer.vb")])
            {
                string file = basic ? "My Project/Settings.settings" : "Settings.settings", was = basic ? "App.My.Settings" : "App.Settings", now = basic ? "Shop.My.Settings" : "Shop.Settings";
                IReadOnlyList<ToolFile> first = await MadeAsync(file, File_(settings), "App", basic ? "My" : null, basic: basic, there: [("App.config", "<configuration>\n  <startup />\n</configuration>\n")]);
                string edited = first[1].Text.Replace("\"Hand\" serializeAs=\"String\">\n        <value>a<", "\"Hand\" serializeAs=\"String\">\n        <value>mine<", StringComparison.Ordinal)
                    .Replace("      <setting name=\"Out\" serializeAs=\"String\">\n        <value>a</value>\n      </setting>\n", string.Empty, StringComparison.Ordinal);
                Assert.True(edited.Contains("mine", StringComparison.Ordinal) && !edited.Contains("\"Out\"", StringComparison.Ordinal) && edited.Contains(was, StringComparison.Ordinal), edited);
                IReadOnlyList<ToolFile> again = await MadeAsync(file, File_(settings), "Shop", basic ? "My" : null, basic: basic, there: [("App.config", edited), (code, first[0].Text)]);
                Assert.True(again.Count == 2, $"{now} finds nothing in the configuration, which still has all of it as {was}");
                Assert.Equal(edited.Replace(was, now, StringComparison.Ordinal), again[1].Text);
            }
        }),
        ("a settings file copied leaves the configuration of the one it was copied of, and has its own", async () =>
        {
            string[] settings = [Setting("Title", "a")];
            IReadOnlyList<ToolFile> first = await MadeAsync("Settings.settings", File_(settings), "App", there: [("App.config", "<configuration>\n  <startup />\n</configuration>\n")]);
            IReadOnlyList<ToolFile> copied = await MadeAsync("More/Settings.settings", File_(settings), "App",
                there: [("App.config", first[1].Text), ("Settings.settings", File_(settings)), ("Settings.Designer.cs", first[0].Text), ("More/Settings.Designer.cs", first[0].Text)]);
            Assert.True(copied.Count == 2, "The copy's own class finds nothing in the configuration");
            Assert.Contains("<App.Settings>", copied[1].Text, StringComparison.Ordinal);
            Assert.Contains("<App.More.Settings>\n      <setting name=\"Title\"", copied[1].Text, StringComparison.Ordinal);
        }),
        ("a program with no configuration is told of an application's setting added, once", async () =>
        {
            string added = File_(Setting("Rows", "20", "System.Int32", "Application"));
            ToolMade first = await AnswerAsync("Settings.settings", added, "App");
            Assert.Equal(CustomToolWords.NoConfiguration(project: "App", setting: Words.Code("Rows")), first.Note);
            Assert.Null((await AnswerAsync("Settings.settings", added, "App", there: [("Settings.Designer.cs", first.Files[0].Text)])).Note);
            Assert.Null((await AnswerAsync("Settings.settings", File_(Setting("Title", "a")), "App")).Note);
        }),
        ("a list of texts is kept as XML, and one in step already leaves the file alone", async () =>
        {
            string[] list = [Setting("Names", "&lt;?xml version=\"1.0\" encoding=\"utf-16\"?&gt;\n&lt;ArrayOfString&gt;\n  &lt;string&gt;a&lt;/string&gt;\n&lt;/ArrayOfString&gt;", "System.Collections.Specialized.StringCollection")];
            string configuration = await ConfiguredAsync("<configuration>\n  <startup />\n</configuration>\n", null, list);
            Assert.Contains("<setting name=\"Names\" serializeAs=\"Xml\">\n        <value>\n          <ArrayOfString>\n            <string>a</string>\n          </ArrayOfString>\n        </value>\n", configuration);
            string code = (await MadeAsync("Settings.settings", File_(list), "App"))[0].Text;
            Assert.Single(await MadeAsync("Settings.settings", File_(list), "App", there: [("App.config", configuration), ("Settings.Designer.cs", code)]));
        }));

    private static async Task<string> ConfiguredAsync(string configuration, string? code, params string[] settings) =>
        (await MadeAsync("Settings.settings", File_(settings), "App", there: [("App.config", configuration), .. code is null ? ((string, string)[])[] : [("Settings.Designer.cs", code)]]))[1].Text;
}
