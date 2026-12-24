using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Passenger.App;
using Passenger.App.Conversion;
using Passenger.App.Explorer;
using Passenger.App.ProjectProperties;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Host;
using Passenger.Workspace;
using W = Passenger.App.ProjectProperties.ProjectPropertiesWords;

namespace Passenger.Tests;

/// <summary>Properties… on a project, from its row's menu: each setting as MSBuild has it and the file that says so, a link to
/// its line; what is changed written as one command Undo takes back, only its own lines, or refused under its row with
/// nothing written; and what the form can't change greyed with a way on.</summary>
public sealed class ProjectPropertiesTests : IDisposable
{
    private const string Shop = $"<Project Sdk=\"Microsoft.NET.Sdk\">\r\n\r\n  <PropertyGroup>\r\n    <!-- What it is. -->\r\n    <OutputType>Exe</OutputType>\r\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\r\n"
        + "    <Version>$(VersionBase).7</Version>\r\n    <ImplicitUsings Condition=\"'$(Configuration)' == 'Debug'\">enable</ImplicitUsings>\r\n  </PropertyGroup>\r\n\r\n"
        + "  <PropertyGroup Condition=\"'$(Configuration)' == 'Release'\">\r\n    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>\r\n  </PropertyGroup>\r\n\r\n</Project>\r\n";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("project-properties-"));

    public ProjectPropertiesTests()
    {
        TestFolders.WriteAll(folder,
        [
            ("Shop.slnx", "<Solution>\n  <Project Path=\"Shop/Shop.csproj\" />\n  <Project Path=\"Many/Many.csproj\" />\n  <Project Path=\"Old/Old.csproj\" />\n</Solution>\n"),
            ("Directory.Build.props", "<Project>\n  <PropertyGroup>\n    <Nullable>enable</Nullable>\n    <Company>Acme</Company>\n    <VersionBase>2.1</VersionBase>\n  </PropertyGroup>\n</Project>\n"),
            ("Directory.Build.targets", "<Project>\n  <PropertyGroup>\n    <Copyright>Acme, 2026</Copyright>\n  </PropertyGroup>\n</Project>\n"),
            ("Shop/Shop.csproj", Shop),
            ("Shop/assets/shop.ico", "an icon"),
            ("Shop/Program.cs", "System.Console.WriteLine();\n"),
            ("Many/Many.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFrameworks>net9.0;{TestProjects.Framework}</TargetFrameworks>\n    <LangVersion Condition=\"'$(TargetFramework)' == 'net9.0'\">12</LangVersion>\n    <Description>One line\n    and another</Description>\n  </PropertyGroup>\n"
                + "  <ItemGroup>\n    <InternalsVisibleTo Include=\"Shop\" />\n  </ItemGroup>\n</Project>\n"),
            ("Old/Old.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n  </PropertyGroup>\n</Project>\n"),
        ]);
    }

    public void Dispose() => TestFolders.Delete(folder);

    private string ShopFile => Path.Combine(folder, "Shop", "Shop.csproj");

    [AvaloniaFact]
    public void A_projects_settings_are_shown_as_msbuild_has_them_and_changed_in_one_step_undo_takes_back()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        // Undo of a change to files no editor has open asks first.
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsEvaluated) == 3, () => $"the projects to be evaluated: {string.Join(", ", window.Session.Projects.Select(p => $"{p.Name} {p.Problem}"))}");
            Flow.Step("each row shows its value, whose it is and why it can't be changed here", () =>
            {
                ProjectPropertiesDialog form = DialogButtonsTests.Check(Opened(window, "Shop"));
                Assert.Equal(("Exe", null, null, null), (form[MSBuildNames.OutputType].Chosen, form[MSBuildNames.Nullable].Chosen, form[MSBuildNames.Company].Chosen, form[MSBuildNames.TreatWarningsAsErrors].Chosen));
                Assert.Equal(W.Sets(file: "./Directory.Build.props", setting: MSBuildNames.Nullable, value: "enable").Shown, form[MSBuildNames.Nullable].Said.Text);
                Assert.Equal((W.Default(W.On).Shown, "Acme"), (Ui.WordsOf((ComboBoxItem)Combo(form, MSBuildNames.Nullable).SelectedItem!), Field(form, MSBuildNames.Company).PlaceholderText));
                Assert.Equal(W.SetsAfter(file: "./Directory.Build.targets", setting: MSBuildNames.Copyright, value: "Acme, 2026").Shown, form[MSBuildNames.Copyright].Said.Text);
                Assert.Equal(W.Writes(file: "./Shop/Shop.csproj", setting: MSBuildNames.Version, value: ProjectSettingRow.Whole("$(VersionBase).7")).Shown, form[MSBuildNames.Version].Said.Text);
                Assert.Equal(W.SetsWhere(file: "./Shop/Shop.csproj", setting: MSBuildNames.ImplicitUsings, value: "enable", condition: ProjectSettingRow.Whole("'$(Configuration)' == 'Debug'")).Shown, form[MSBuildNames.ImplicitUsings].Said.Text);
                Assert.Equal(W.SetsWhere(file: "./Shop/Shop.csproj", setting: MSBuildNames.TreatWarningsAsErrors, value: "true", condition: ProjectSettingRow.Whole("'$(Configuration)' == 'Release'")).Shown, form[MSBuildNames.TreatWarningsAsErrors].Said.Text);
                Assert.Equal("2.1.7", Field(form, MSBuildNames.Version).Text);
                string[] greyed = [.. form.Settings.Where(r => !r.Keys.IsEnabled).Select(r => r.Setting.Name)];
                Assert.Equal([MSBuildNames.ImplicitUsings, MSBuildNames.Version, MSBuildNames.Copyright], greyed);
                Assert.True(form.Package.IsOpen, "The package's rows stay folded where the project sets its version");
                Assert.True(form[MSBuildNames.TargetFramework].Keys.IsKeyboardFocusWithin, "The keys did not start on the target framework");
                Ui.Press(form, "ESCAPE", settle: false);
                Ui.WaitFor(() => !form.IsVisible, "Escape to close the form");
                Assert.Equal(Shop, File.ReadAllText(ShopFile));
            });
            Flow.Step("a value the build would not take is refused under its row and nothing is written", () =>
            {
                ProjectPropertiesDialog form = Opened(window, "Shop");
                form[MSBuildNames.Authors].Chosen = "$(Nobody)";
                Ui.Click(form.OkButton);
                Ui.WaitFor(() => form[MSBuildNames.Authors].Refusal is not null, "the row to say why it is refused");
                Assert.Equal((W.MakesIt(Words.Verbatim("Shop")), false), (form[MSBuildNames.Authors].Refusal, form.OkButton.IsEnabled));
                Assert.Equal(Shop, File.ReadAllText(ShopFile));
                form.Close();
            });
            Flow.Step("the changed rows alone are written, as one step of Undo", () =>
            {
                ProjectPropertiesDialog form = Opened(window, "Shop");
                form[MSBuildNames.AssemblyName].Chosen = "Store";
                Ui.Settle();
                Assert.Equal(W.AssemblyFriends(name: "Shop", count: 1, projects: FewNames.Of(["Many"])), form[MSBuildNames.AssemblyName].Note);
                Ui.WaitFor(() => Field(form, MSBuildNames.Authors).PlaceholderText == "Store", "the authors' default to follow the assembly's name");
                window.PickFiles = (_, kinds, _) =>
                {
                    Assert.Equal<string>(["*.ico"], Assert.Single(kinds!).Patterns!);
                    return Task.FromResult<IReadOnlyList<string>>([Path.Combine(folder, "Shop", "assets", "shop.ico")]);
                };
                Ui.Click(((BrowseRow)form[MSBuildNames.ApplicationIcon].Row.Editor).Browse);
                form[MSBuildNames.Nullable].Chosen = "warnings";
                form[MSBuildNames.Description].Chosen = "Bits & pieces";
                Assert.Equal(4, form.Changes.Count);
                Ui.Click(form.OkButton);
                Ui.WaitFor(() => !form.IsVisible, () => $"OK to write and close: {form.Problem?.English}");
                Assert.Equal(Shop.Replace("enable</ImplicitUsings>\r\n",
                    "enable</ImplicitUsings>\r\n    <AssemblyName>Store</AssemblyName>\r\n    <ApplicationIcon>assets\\shop.ico</ApplicationIcon>\r\n    <Nullable>warnings</Nullable>\r\n    <Description>Bits &amp; pieces</Description>\r\n", StringComparison.Ordinal), File.ReadAllText(ShopFile));
                Assert.Equal(W.Done("Shop").Shown, window.Status);
                Ui.WaitFor(() => window.Session.Projects.First(p => p.Path == ShopFile).Evaluated?.AssemblyName == "Store", "the solution to follow the change");

                form = Opened(window, "Shop");
                Assert.Equal(("warnings", "Store"), (form[MSBuildNames.Nullable].Chosen, form[MSBuildNames.AssemblyName].Chosen));
                Assert.Equal(W.Default(W.On).Shown, Ui.WordsOf(Combo(form, MSBuildNames.Nullable).Items.OfType<ComboBoxItem>().First()));
                form.Close();
                Ui.Run(window, AppActions.FocusExplorer);
                Ui.Run(window, EditorActions.Undo);
                Ui.Await(window.EditorArea.Commands.WrittenAsync(), "Undo's write");
                Ui.WaitFor(() => File.ReadAllText(ShopFile) == Shop, () => $"one Undo to put the project back:\n{File.ReadAllText(ShopFile)}");
            });
            Flow.Step("a line's link closes a form nothing is changed in and goes there, or shows the place behind one with a change", () =>
            {
                ProjectPropertiesDialog form = Opened(window, "Shop");
                Ui.Click(Assert.Single(form[MSBuildNames.Nullable].Said.Links));
                Ui.WaitFor(() => !form.IsVisible, "the link to close the form");
                At(window, "Directory.Build.props", 3);
                Assert.True(window.EditorArea.CodeEditor.IsKeyboardFocusWithin, "The editor the link led to did not take the keys");

                form = Opened(window, "Shop");
                form[MSBuildNames.Company].Chosen = "Other";
                Ui.Click(Assert.Single(form[MSBuildNames.TreatWarningsAsErrors].Said.Links));
                Ui.Settle();
                At(window, "Shop.csproj", 12);
                Assert.True(form.IsVisible && form.Changes.Count == 1, "The link lost the change made in the form");
                form.Close();
            });
            Flow.Step("a project of several frameworks has a box for each, and a value of each where they differ", () =>
            {
                ProjectPropertiesDialog form = Opened(window, "Many");
                Assert.Contains("net9.0: 12", Field(form, MSBuildNames.LangVersion).Text, StringComparison.Ordinal);
                Assert.False(form[MSBuildNames.LangVersion].Keys.IsEnabled, "A value of each framework's own can be written over");
                Assert.Equal(W.Sets(file: "./Many/Many.csproj", setting: MSBuildNames.Description, value: "One line…").Shown, form[MSBuildNames.Description].Said.Text);
                CheckBox[] boxes = [.. ((StackPanel)form[MSBuildNames.TargetFrameworks].Row.Editor).Children.OfType<CheckBox>()];
                Assert.Equal(["net9.0", TestProjects.Framework], boxes.Where(b => b.IsChecked == true).Select(b => (string)b.Tag!));
                Ui.Click(boxes[0]);
                Ui.Click(boxes[1]);
                Assert.Equal((W.NoFramework, false), (form[MSBuildNames.TargetFrameworks].Refusal, form.OkButton.IsEnabled));
                Ui.Click(boxes[1]);
                Assert.Equal([new PropertyChange(MSBuildNames.TargetFrameworks, TestProjects.Framework)], form.Changes);
                Ui.Click(boxes[0]);
                Assert.Empty(form.Changes);
                form.Close();
            });
            Flow.Step("a project on .NET Framework is led to what upgrades it, and several projects to choosing one", () =>
            {
                ProjectPropertiesDialog form = Opened(window, "Old");
                Assert.False(form.Package.IsOpen, "A shared file's company opened the package's rows of a project that sets none itself");
                Assert.False(form[MSBuildNames.TargetFramework].Keys.IsEnabled, "The framework of a project on .NET Framework can be chosen here");
                Ui.Click(form[MSBuildNames.TargetFramework].Said.Links.First());
                Ui.WaitFor(() => window.OwnedWindows.OfType<SolutionStepDialog>().Any(d => d.IsVisible), "the upgrade to open");
                Assert.False(form.IsVisible, "The form stayed open under the upgrade");
                window.OwnedWindows.OfType<SolutionStepDialog>().Single(d => d.IsVisible).Close();
                Ui.Settle();

                Ui.ClickRow(window, Row(window, "Shop"));
                Ui.Click(Ui.Row(window.ExplorerView, Row(window, "Many")), modifiers: RawInputModifiers.Shift);
                ActionContext context = new(window.EditorArea.Active, window.EditorArea.CodeEditor, null, null, null) { ExplorerRow = Row(window, "Many") };
                Assert.Equal(Refusals.OneProjectAlone, window.Actions.WhyNot(AppActions.ProjectProperties, context));
            });
        }
        finally
        {
            window.Close();
        }
    }

    private static ProjectPropertiesDialog Opened(MainWindow window, string project)
    {
        Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsEvaluated) == 3, "the projects to be evaluated again");
        Ui.ChooseFromRowMenu(window, Row(window, project), ActionTitles.ProjectPropertiesInMenu.Shown);
        ProjectPropertiesDialog form = window.ProjectPropertiesDialog ?? throw new Xunit.Sdk.XunitException("Properties… opened no form");
        Ui.WaitFor(() => form.Settings.Count > 0 || form.Problem is not null, "the project's settings");
        Assert.True(form.Problem is null, $"The project was not read: {form.Problem?.English}");
        Ui.Settle();
        return form;
    }

    private static ExplorerNode Row(MainWindow window, string project) => window.ExplorerView.Tree.Rows.First(r => r.Kind == NodeKind.Project && Path.GetFileNameWithoutExtension(r.Path) == project);

    private static ComboBox Combo(ProjectPropertiesDialog form, string setting) => (ComboBox)form[setting].Row.Editor;

    private static TextBox Field(ProjectPropertiesDialog form, string setting) => (TextBox)form[setting].Row.Editor;

    private static void At(MainWindow window, string file, int line)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal((file, line), (Path.GetFileName(window.EditorArea.Active?.Path), editor.Document.Snapshot.GetLineFromOffset(editor.Selections.Primary.Caret) + 1));
    }
}
