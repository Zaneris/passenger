using Avalonia.Headless.XUnit;
using Avalonia.Input;
using ModelContextProtocol.Client;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Tests.Debugging.Helpers;
using Passenger.Workspace;
using Passenger.Workspace.CustomTools;

namespace Passenger.Tests;

/// <summary>The code an older project's custom tools make of a file, in the window: made again as the file is saved, with no Visual
/// Studio, its project building it as before.</summary>
public sealed class CustomToolsTests : FileColoursFolder
{
    internal const string Project = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n"
        + "  <PropertyGroup>\n    <Configuration Condition=\" '$(Configuration)' == '' \">Debug</Configuration>\n    <OutputType>Exe</OutputType>\n    <RootNamespace>Shop</RootNamespace>\n"
        + "    <AssemblyName>Shop</AssemblyName>\n    <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>\n    <OutputPath>bin\\</OutputPath>\n  </PropertyGroup>\n"
        + "  <ItemGroup>\n    <Reference Include=\"System\" />\n    <Reference Include=\"System.Configuration\" />\n  </ItemGroup>\n"
        + "  <ItemGroup>\n    <Compile Include=\"Program.cs\" />\n  </ItemGroup>\n"
        + "  <ItemGroup>\n    <None Include=\"App.config\" />\n    <None Include=\"Properties\\Settings.settings\">\n      <Generator>SettingsSingleFileGenerator</Generator>\n    </None>\n  </ItemGroup>\n"
        + "  <Import Project=\"$(MSBuildToolsPath)\\Microsoft.CSharp.targets\" />\n</Project>\n";

    internal const string Settings = "<?xml version='1.0' encoding='utf-8'?>\n<SettingsFile xmlns=\"http://schemas.microsoft.com/VisualStudio/2004/01/settings\" CurrentProfile=\"(Default)\">\n  <Profiles />\n"
        + "  <Settings>\n    <Setting Name=\"Title\" Type=\"System.String\" Scope=\"User\">\n      <Value Profile=\"(Default)\">Shop</Value>\n    </Setting>\n  </Settings>\n</SettingsFile>\n";

    /// <summary>Reads each setting through the class made of it.</summary>
    private const string Program = "internal static class Program\n{\n    private static void Main()\n    {\n        Shop.Properties.Settings read = Shop.Properties.Settings.Default;\n"
        + "        System.Console.WriteLine(\"read \" + read.Title + \"|\" + read.ListRows + \"|\" + read.Till);\n    }\n}\n";

    private const string Row = "    <Setting Name=\"ListRows\" Type=\"System.Int32\" Scope=\"Application\">\n      <Value Profile=\"(Default)\">20</Value>\n    </Setting>\n";

    private const string Connection = "    <Setting Name=\"Till\" Type=\"(Connection string)\" Scope=\"Application\">\n      <Value Profile=\"(Default)\">Data Source=.</Value>\n    </Setting>\n";

    /// <summary>The program built and run, which reads what its configuration says, a value written there by hand among it.</summary>
    private static void Reads(MainWindow window, string expected)
    {
        BuildOutcome built = Ui.Await(window.BuildAsync(), "the project's build", TimeSpan.FromMinutes(5));
        Assert.True(built.Succeeded, $"{built.Message.English}\n{string.Join("\n", built.Output)}");
        Ui.Launched(window, window.RunAsync(), "Run of the program", TimeSpan.FromMinutes(2));
        Ui.WaitFor(() => !window.Runner.IsRunning, "the program to end");
        Assert.Contains($"read {expected}", window.BottomPanel.Run.Document.Snapshot.ToString(), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void Settings_make_their_class_and_the_configuration_again_as_they_are_saved()
    {
        TestFolders.Write(folder, "Shop.csproj", Project);
        TestFolders.Write(folder, "Program.cs", Program);
        TestFolders.Write(folder, "App.config", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n  <!-- ours -->\n  <startup />\n</configuration>\n");
        TestFolders.Write(folder, "Properties/Settings.settings", Settings);
        string top = PathNames.Canonical(folder);
        string file = Path.Combine(top, "Properties", "Settings.settings"), code = Path.Combine(top, "Properties", "Settings.Designer.cs"), configuration = Path.Combine(top, "App.config"), project = Path.Combine(top, "Shop.csproj");
        using IDisposable hang = Limits.BeginHang();
        MainWindow window = Ui.OpenFolder(project, languageServer: false, autosaves: false);
        try
        {
            Ui.WaitFor(() => window.Session.Workspace?.Projects is [{ Evaluated: not null }], "the project read");
            window.OpenFile(file);
            Ui.Settle();
            OpenDocument document = window.EditorArea.Active!;
            Flow.Step("the first save makes the class, in its project under its file, and the configuration's section, everything else of both as it was", () =>
            {
                Saved("<Value Profile=\"(Default)\">Shop</Value>", "<Value Profile=\"(Default)\">Till</Value>");
                Assert.Contains("DefaultSettingValueAttribute(\"Till\")]\n        public string Title {", File.ReadAllText(code), StringComparison.Ordinal);
                Assert.Contains("<setting name=\"Title\" serializeAs=\"String\">\n        <value>Till</value>", File.ReadAllText(configuration), StringComparison.Ordinal);
                Assert.Contains("  <!-- ours -->\n", File.ReadAllText(configuration), StringComparison.Ordinal);
                Assert.Contains("<Compile Include=\"Properties\\Settings.Designer.cs\" DependentUpon=\"Settings.settings\" />", File.ReadAllText(project), StringComparison.Ordinal);
                Ui.WaitFor(() => window.Session.Workspace!.Projects[0].Evaluated!.Items.Any(i => i.Type == MSBuildNames.Compile && PathNames.Same(i.Path, code)), "the class among the project's code");
            });
            Flow.Step("a setting added is a property, and no other line of the class changes", () =>
            {
                string before = File.ReadAllText(code);
                Saved("  </Settings>\n", "    <Setting Name=\"Rows\" Type=\"System.Int32\" Scope=\"Application\">\n      <Value Profile=\"(Default)\">20</Value>\n    </Setting>\n  </Settings>\n");
                string after = File.ReadAllText(code);
                Assert.StartsWith(before[..^"    }\n}\n".Length], after, StringComparison.Ordinal);
                Assert.Contains("return ((int)(this[\"Rows\"]));", after, StringComparison.Ordinal);
            });
            Flow.Step("one code can't have leaves the class as it was and says why, until it is mended", () =>
            {
                string before = File.ReadAllText(code);
                Saved("Name=\"Rows\"", "Name=\"The rows\"");
                Assert.NotNull(window.WhyNotMade(file));
                Assert.Equal(before, File.ReadAllText(code));
                Saved("Name=\"The rows\"", "Name=\"PageRows\"");
                Assert.Null(window.WhyNotMade(file));
                Assert.Contains("public int PageRows {", File.ReadAllText(code), StringComparison.Ordinal);
                Assert.DoesNotContain("name=\"Rows\"", File.ReadAllText(configuration), StringComparison.Ordinal);
            });
            Flow.Step("a file another program wrote keeps its code until Run Custom Tool, on its row or on the file shown", () =>
            {
                string before = File.ReadAllText(code);
                File.WriteAllText(file, File.ReadAllText(file).Replace("PageRows", "ListRows", StringComparison.Ordinal));
                Ui.WaitFor(() => document.Text.Snapshot.ToString().Contains("ListRows", StringComparison.Ordinal), "the settings as written outside");
                Ui.Await(window.EditorArea.MadeOnSaveAsync(CancellationToken.None), "nothing made");
                Assert.Equal(before, File.ReadAllText(code));
                Assert.Null(window.Actions.Run(AppActions.RunCustomTool)?.English);
                Ui.WaitFor(() => File.ReadAllText(code).Contains("public int ListRows {", StringComparison.Ordinal), "the class made by the action");
                window.OpenFile(Path.Combine(top, "Program.cs"));
                Ui.Settle();
                Assert.Equal(Refusals.NoCustomTool("Program.cs"), window.Actions.WhyNot(AppActions.RunCustomTool, window.Actions.Context()));
            });
            Flow.Step("the program builds with them, and on Windows reads what a person wrote into its configuration", () =>
            {
                window.OpenFile(file);
                Ui.Settle();
                Saved("  </Settings>\n", Connection + "  </Settings>\n");
                File.WriteAllText(configuration, File.ReadAllText(configuration).Replace("<value>20<", "<value>35<", StringComparison.Ordinal));
                Saved("(Default)\">Till<", "(Default)\">Desk<");
                Assert.Contains("<value>35<", File.ReadAllText(configuration), StringComparison.Ordinal);
                if (OperatingSystem.IsWindows())
                {
                    Reads(window, "Desk|35|Data Source=.");
                    return;
                }
                BuildOutcome built = Ui.Await(window.BuildAsync(), "the project's build", TimeSpan.FromMinutes(5));
                Assert.True(built.Succeeded, $"{built.Message.English}\n{string.Join("\n", built.Output)}");
            });

            void Saved(string from, string to)
            {
                Typing.Replace(window, from, to);
                Ui.Run(window, AppActions.Save);
                Ui.Await(window.EditorArea.MadeOnSaveAsync(CancellationToken.None), "the code made of the settings");
                Ui.Settle();
                Assert.False(document.IsModified);
            }
        }
        finally
        {
            window.Close();
        }
    }
    /// <summary>A project of the SDK that kept its settings has them made the same, and its program reads them on .NET.</summary>
    [AvaloniaFact]
    public void Settings_of_a_project_of_the_SDK_are_made_and_read_on_NET()
    {
        string library = Path.Combine(AppContext.BaseDirectory, "System.Configuration.ConfigurationManager.dll"), secrets = Path.Combine(AppContext.BaseDirectory, "System.Security.Cryptography.ProtectedData.dll");
        TestFolders.Write(folder, "Shop.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n"
            + $"  <ItemGroup>\n    <Reference Include=\"{library}\" />\n    <Reference Include=\"{secrets}\" />\n    <None Update=\"Properties\\Settings.settings\">\n      <Generator>PublicSettingsSingleFileGenerator</Generator>\n    </None>\n"
            + "    <EmbeddedResource Update=\"Properties\\Words.resx\">\n      <Generator>ResXFileCodeGenerator</Generator>\n      <LastGenOutput>Words.Designer.cs</LastGenOutput>\n    </EmbeddedResource>\n  </ItemGroup>\n</Project>\n");
        TestFolders.Write(folder, "Properties/Words.resx", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n  <resheader name=\"resmimetype\">\n    <value>text/microsoft-resx</value>\n  </resheader>\n  <resheader name=\"version\">\n    <value>2.0</value>\n  </resheader>\n"
            + "  <resheader name=\"reader\">\n    <value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>\n  </resheader>\n"
            + "  <resheader name=\"writer\">\n    <value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>\n  </resheader>\n"
            + "  <data name=\"Greeting\" xml:space=\"preserve\">\n    <value>good day</value>\n  </data>\n</root>\n");
        TestFolders.Write(folder, "Program.cs", Program.Replace("read.Till", "read.Till + \"|\" + Shop.Properties.Words.Greeting", StringComparison.Ordinal));
        TestFolders.Write(folder, "App.config", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n</configuration>\n");
        TestFolders.Write(folder, "Properties/Settings.settings", Settings.Replace("  </Settings>\n", Row + "  </Settings>\n", StringComparison.Ordinal));
        string top = PathNames.Canonical(folder), file = Path.Combine(top, "Properties", "Settings.settings"), configuration = Path.Combine(top, "App.config");
        using IDisposable hang = Limits.BeginHang();
        MainWindow window = Ui.OpenFolder(Path.Combine(top, "Shop.csproj"), languageServer: false, autosaves: false);
        try
        {
            Ui.WaitFor(() => window.Session.Workspace?.Projects is [{ Evaluated: not null }], "the project read");
            string project = File.ReadAllText(Path.Combine(top, "Shop.csproj"));
            window.OpenFile(file);
            Ui.Settle();
            Typing.Replace(window, "  </Settings>\n", Connection + "  </Settings>\n");
            Ui.Run(window, AppActions.Save);
            Ui.Await(window.EditorArea.MadeOnSaveAsync(CancellationToken.None), "the code made of the settings");
            Assert.Contains("public sealed partial class Settings", File.ReadAllText(Path.Combine(top, "Properties", "Settings.Designer.cs")), StringComparison.Ordinal);
            Assert.Equal(project, File.ReadAllText(Path.Combine(top, "Shop.csproj")));
            File.WriteAllText(configuration, File.ReadAllText(configuration).Replace("<value>20<", "<value>35<", StringComparison.Ordinal).Replace("Data Source=.", "Data Source=till", StringComparison.Ordinal));
            // The two chosen together in the Explorer, one of them with no class yet.
            string resources = Path.Combine(top, "Properties", "Words.resx"), words = Path.Combine(top, "Properties", "Words.Designer.cs"), settings = Path.Combine(top, "Properties", "Settings.Designer.cs");
            File.Delete(settings);
            window.ExplorerView.Reveal(resources);
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.Single(r => r.Path == resources));
            Ui.Click(Ui.Row(window.ExplorerView, window.ExplorerView.Tree.Rows.Single(r => r.Path == file)), modifiers: (RawInputModifiers)Keystroke.Command);
            Assert.Null(window.Actions.Run(AppActions.RunCustomTool)?.English);
            Ui.WaitFor(() => File.Exists(words) && File.Exists(settings), "both classes made");
            Assert.Contains("internal static string Greeting {", File.ReadAllText(words), StringComparison.Ordinal);
            Reads(window, "Shop|35|Data Source=till|good day");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A typed DataSet's code is made again as its schema is saved, on Windows, and is what Visual Studio wrote of it, in either
    /// language, the project building with it; elsewhere it stays as it is, and why is said.</summary>
    [AvaloniaFact]
    public void A_data_sets_code_is_made_again_on_Windows_and_said_to_be_its_alone_elsewhere()
    {
        using IDisposable hang = Limits.BeginHang();
        foreach ((string name, string language, string space, string settings) in new (string, string, string, string)[]
        {
            // Each with the class of the settings its connection is among.
            ("Staff", "cs", "Next", "namespace Next.Properties\n{\n    internal sealed class Settings\n    {\n        internal static readonly Settings Default = new Settings();\n\n        internal string next_dbConnectionString => string.Empty;\n    }\n}\n"),
            ("Orders", "vb", "scep", "Namespace My\n    Friend Class MySettings\n        Friend Shared ReadOnly [Default] As New MySettings()\n        Friend ReadOnly Property db_scepConnectionString As String = \"\"\n    End Class\nEnd Namespace\n"),
        })
        {
            string files = Path.Combine(Debuggees.Root, "tests", "Passenger.UnitTests", "Workspace", "CustomTools");
            string theirs = File.ReadAllText(Path.Combine(files, $"{name}.Designer.{language}.txt")), top = PathNames.Canonical(Path.Combine(folder, language));
            TestFolders.Write(folder, $"{language}/{space}.{language}proj", OldFrameworkProjectsTests.Project(space, "Library", ["System", "System.Core", "System.Configuration", "System.Data", "System.Data.DataSetExtensions", "System.Xml"],
                $"<Compile Include=\"{name}.Designer.{language}\"><DependentUpon>{name}.xsd</DependentUpon></Compile>", $"<Compile Include=\"Settings.{language}\" />",
                $"<None Include=\"{name}.xsd\"><Generator>MSDataSetGenerator</Generator></None>").Replace("CSharp.targets", language == "vb" ? "VisualBasic.targets" : "CSharp.targets", StringComparison.Ordinal));
            TestFolders.Write(folder, $"{language}/{name}.xsd", File.ReadAllText(Path.Combine(files, name + ".xsd.txt")));
            TestFolders.Write(folder, $"{language}/Settings.{language}", settings);
            string code = Path.Combine(top, $"{name}.Designer.{language}"), old = theirs.Replace("ClearBeforeFill", "ClearsBefore", StringComparison.Ordinal);
            Assert.NotEqual(theirs, old);
            File.WriteAllText(code, old);
            MainWindow window = Ui.OpenFolder(Path.Combine(top, $"{space}.{language}proj"), languageServer: false, autosaves: false);
            try
            {
                Ui.WaitFor(() => window.Session.Workspace?.Projects is [{ Evaluated: not null }], "the project read");
                string file = Path.Combine(top, name + ".xsd");
                window.OpenFile(file);
                Ui.Settle();
                Typing.Replace(window, "</xs:schema>", "</xs:schema> ");
                Ui.Run(window, AppActions.Save);
                Ui.Await(window.EditorArea.MadeOnSaveAsync(CancellationToken.None), "the DataSet's code", TimeSpan.FromMinutes(2));
                if (OperatingSystem.IsWindows())
                {
                    Assert.True(window.WhyNotMade(file) is null, window.WhyNotMade(file)?.English);
                    Assert.Equal(theirs.TrimStart('\uFEFF').ReplaceLineEndings("\n"), File.ReadAllText(code).TrimStart('\uFEFF').ReplaceLineEndings("\n"));
                    BuildOutcome built = Ui.Await(window.BuildAsync(), "the project's build", TimeSpan.FromMinutes(5));
                    Assert.True(built.Succeeded, $"{built.Message.English}\n{string.Join("\n", built.Output)}");
                }
                else
                {
                    Assert.Equal(WindowWords.CodeNotMade(file: name + ".xsd", why: CustomToolWords.DataSetOnWindows), window.WhyNotMade(file));
                    Assert.Equal(old, File.ReadAllText(code));
                }
            }
            finally
            {
                window.Close();
            }
        }
    }

    /// <summary>A folder not trusted has no code made of its files, saved or asked for, by a tool that starts a program over them (the
    /// DataSet's) or by one that doesn't, and why is said; once it is trusted, it has.</summary>
    [AvaloniaFact]
    public void A_folder_not_trusted_has_no_code_made_of_its_files_until_it_is()
    {
        string schema = File.ReadAllText(Path.Combine(Debuggees.Root, "tests", "Passenger.UnitTests", "Workspace", "CustomTools", "Staff.xsd.txt"));
        TestFolders.Write(folder, "Shop.csproj", Project.Replace("    <None Include=\"App.config\" />\n", "    <None Include=\"App.config\" />\n    <None Include=\"Staff.xsd\">\n      <Generator>MSDataSetGenerator</Generator>\n    </None>\n", StringComparison.Ordinal));
        TestFolders.Write(folder, "Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n    }\n}\n");
        TestFolders.Write(folder, "App.config", "<configuration>\n</configuration>\n");
        TestFolders.Write(folder, "Staff.xsd", schema);
        TestFolders.Write(folder, "Properties/Settings.settings", Settings);
        string top = PathNames.Canonical(folder), project = File.ReadAllText(Path.Combine(top, "Shop.csproj")), code = Path.Combine(top, "Properties", "Settings.Designer.cs");
        using IDisposable hang = Limits.BeginHang();
        using IDisposable asked = WorkspaceTrust.Ask(top);
        MainWindow window = Ui.OpenFolder(top, languageServer: false, autosaves: false);
        try
        {
            Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
            Ui.ClickButton(window.AskingTrust!, WorkspaceTrustDialog.Untrusted);
            Ui.Settle();
            foreach ((string file, string end) in new[] { (Path.Combine(top, "Staff.xsd"), "</xs:schema>"), (Path.Combine(top, "Properties", "Settings.settings"), "</SettingsFile>") })
            {
                Assert.Null(window.OpenFile(file));
                Ui.Settle();
                Typing.Replace(window, end, end + " ");
                Ui.Run(window, AppActions.Save);
                Ui.Await(window.EditorArea.MadeOnSaveAsync(CancellationToken.None), "nothing made as the file is saved");
                Assert.Equal(Refusals.Untrusted, window.Actions.WhyNot(AppActions.RunCustomTool, window.Actions.Context()));
                Assert.Equal(Refusals.Untrusted, window.Actions.Run(AppActions.RunCustomTool));
            }
            Assert.Empty(Directory.EnumerateFiles(top, "*.Designer.cs", SearchOption.AllDirectories));
            Assert.Equal(project, File.ReadAllText(Path.Combine(top, "Shop.csproj")));

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.WaitFor(() => window.Actions.WhyNot(AppActions.RunCustomTool, window.Actions.Context()) is null, "the settings' class offered once the folder is trusted", TimeSpan.FromMinutes(2));
            Assert.Null(window.Actions.Run(AppActions.RunCustomTool)?.English);
            Ui.WaitFor(() => File.Exists(code), "the class made once the folder is trusted");
        }
        finally
        {
            window.Close();
        }
    }
}

/// <summary>An agent's edit of a file code is made of: the code is made once the edit is answered, and the answer says why where it
/// isn't. Its Passenger is a process of its own, so it runs beside the window tests (<see cref="Beside"/>).</summary>
[Collection(Beside.Name)]
public sealed class CustomToolsMcpTests : McpRig
{
    [Fact]
    public async Task An_agents_edit_of_settings_makes_their_class_or_says_why_not()
    {
        string folder = PathNames.Canonical(TestFolders.Create("tools-"));
        DeleteAtEnd(folder);
        TestFolders.Write(folder, "Shop.csproj", CustomToolsTests.Project);
        TestFolders.Write(folder, "Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n    }\n}\n");
        TestFolders.Write(folder, "App.config", "<configuration>\n</configuration>\n");
        TestFolders.Write(folder, "Properties/Settings.settings", CustomToolsTests.Settings);
        string file = Path.Combine("Properties", "Settings.settings"), code = Path.Combine(folder, "Properties", "Settings.Designer.cs");
        McpClient client = await Start(["--mcp", folder], languageServer: false);
        await Call(client, McpTools.Workspace);
        await Call(client, McpTools.Edit, new() { ["path"] = file, ["oldText"] = "Name=\"Title\"", ["newText"] = "Name=\"Heading\"" });
        Assert.Contains("public string Heading {", await File.ReadAllTextAsync(code, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        string refused = Text(await Result(client, McpTools.Edit, new() { ["path"] = file, ["oldText"] = "Name=\"Heading\"", ["newText"] = "Name=\"The heading\"" }));
        Assert.Contains(CustomToolWords.NoSettingName(Words.Code("The heading")).English, refused, StringComparison.Ordinal);
        Assert.Contains("public string Heading {", await File.ReadAllTextAsync(code, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }
}
