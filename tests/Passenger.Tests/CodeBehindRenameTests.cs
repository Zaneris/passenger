using System.Text.Json;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Mcp;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A class renamed from its code-behind takes the markup it is made with along, in the window and for an agent
/// attached to it: a Razor component's .razor file and its scoped style, which Razor names the class after, and an Avalonia
/// window's x:Class with its .axaml file; and the markup's file renamed in the Solution view takes its class along the
/// same way. A component with no code-behind is renamed whole from its file, its uses in C# and its tags. The person's
/// Undo takes each rename back whole, and the project builds after every rename.</summary>
public sealed class CodeBehindRenameTests(CodeBehindRenameTests.Prepared prepared) : McpRig, IClassFixture<CodeBehindRenameTests.Prepared>
{
    private const string Greeting = "<p class=\"greeting\">Hello, @Name!</p>\n";

    private const string GreetingCode = "using Microsoft.AspNetCore.Components;\n\nnamespace Shop.Components;\n\npublic partial class Greeting\n{\n"
        + "    [Parameter]\n    public string Name { get; set; } = \"\";\n}\n";

    private const string GreetingStyle = ".greeting {\n    color: teal;\n}\n";

    private const string GreetingAlone = Greeting + "\n@code {\n    [Parameter]\n    public string Name { get; set; } = \"\";\n}\n";

    private const string Home = "@page \"/\"\n\n<Greeting Name=\"Ada\" />\n";

    private const string Registry = "namespace Shop.Components;\n\npublic static class Registry\n{\n    public static Type Shown => typeof(Greeting);\n}\n";

    private const string Window = "<Window xmlns=\"https://github.com/avaloniaui\"\n        xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n"
        + "        x:Class=\"Gallery.MainWindow\"\n        Title=\"Gallery\">\n    <TextBlock x:Name=\"Heading\" />\n</Window>\n";

    private const string WindowCode = "using Avalonia.Controls;\n\nnamespace Gallery;\n\npublic partial class MainWindow : Window\n{\n    public MainWindow()\n    {\n"
        + "        InitializeComponent();\n        Heading.Text = \"Hello\";\n    }\n}\n";

    private const string Card = "<UserControl xmlns=\"https://github.com/avaloniaui\"\n             xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n"
        + "             x:Class=\"Gallery.Tile\" />\n";

    private const string CardCode = "using Avalonia.Controls;\n\nnamespace Gallery;\n\npublic partial class Tile : UserControl\n{\n    public Tile()\n    {\n"
        + "        InitializeComponent();\n    }\n}\n";

    private const string App = "<Application xmlns=\"https://github.com/avaloniaui\"\n             xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n"
        + "             x:Class=\"Gallery.App\">\n    <Application.Styles>\n        <FluentTheme />\n    </Application.Styles>\n</Application>\n";

    private const string AppCode = "using Avalonia;\nusing Avalonia.Controls;\nusing Avalonia.Markup.Xaml;\n\nnamespace Gallery;\n\npublic partial class App : Application\n{\n"
        + "    public override void Initialize() => AvaloniaXamlLoader.Load(this);\n\n    public static Window Open() => new MainWindow();\n}\n";

    private const string Routes = "<p>Where to?</p>\n";

    private const string PhoneShell = "<Routes />\n<p>@Settings.Caption</p>\n\n@code {\n    private Phone.Settings Settings { get; } = new();\n}\n";

    private const string PhoneSettings = "namespace Phone;\n\npublic class Settings\n{\n    public string Caption { get; set; } = \"Hello\";\n}\n";

    /// <summary>MAUI's page as its Blazor template writes it, over <see cref="WebView"/>.</summary>
    private const string PhonePage = """
        <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                     xmlns:phone="clr-namespace:Phone"
                     xmlns:local="clr-namespace:Phone.Components"
                     x:Class="Phone.MainPage"
                     x:DataType="phone:Settings"
                     Title="{Binding Caption}">
            <phone:BlazorWebView HostPage="wwwroot/index.html">
                <phone:BlazorWebView.RootComponents>
                    <phone:RootComponent Selector="#app" ComponentType="{x:Type local:Routes}" />
                </phone:BlazorWebView.RootComponents>
            </phone:BlazorWebView>
        </ContentPage>

        """;

    private const string DeskWindow = """
        <Window x:Class="Desk.MainWindow"
                xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:desk="clr-namespace:Desk"
                xmlns:local="clr-namespace:Desk.Components">
            <desk:BlazorWebView HostPage="wwwroot/index.html">
                <desk:BlazorWebView.RootComponents>
                    <desk:RootComponent Selector="#app" ComponentType="{x:Type local:Routes}" />
                </desk:BlazorWebView.RootComponents>
            </desk:BlazorWebView>
        </Window>

        """;

    /// <summary>What a page writes of the BlazorWebView of a framework's package, which the test projects carry none of, as a
    /// control of the project's own over <paramref name="control"/>.</summary>
    private static string WebView(string space, string control) => $$"""
        using System.Collections.ObjectModel;

        namespace {{space}};

        public class BlazorWebView : {{control}}
        {
            public string HostPage { get; set; } = "";

            public ObservableCollection<RootComponent> RootComponents { get; } = [];
        }

        public class RootComponent
        {
            public string Selector { get; set; } = "";

            public Type? ComponentType { get; set; }
        }

        """;

    /// <summary>A Razor component renamed from its code-behind, its file in the solution view, its typeof or its tag:
    /// its .razor file, code-behind and scoped style renamed with it, in the window and for an agent, and one Undo
    /// putting it back.</summary>
    [AvaloniaFact]
    public void A_razor_component_renamed_from_its_code_behind_file_typeof_or_tag_takes_its_files_along_and_one_undo_puts_it_back()
    {
        MainWindow window = Opened(prepared.RazorRename, "Components/Greeting.razor.cs");
        try
        {
            Flow.Step("renaming a Razor component's class from its code-behind moves its .razor file and scoped style with it, in the window and for an agent",
                () => Renaming_a_razor_components_class_from_its_code_behind_moves_its_razor_file_and_scoped_style_with_it_in_the_window_and_for_an_agent(window, prepared.RazorRename));
            SwitchTo(window, prepared.RazorFileRename, "Program.cs");
            Flow.Step("renaming a Razor component's file in the solution view renames its class with its uses and code-behind, and one Undo puts it back",
                () => Renaming_a_razor_components_file_in_the_solution_view_renames_its_class_with_its_uses_and_code_behind_and_one_undo_puts_it_back(window, prepared.RazorFileRename));
            SwitchTo(window, prepared.RazorAloneRename, "Components/Registry.cs");
            Flow.Step("renaming a Razor component with no code-behind from its file, its typeof or its tag renames it whole, and one Undo puts it back",
                () => Renaming_a_razor_component_with_no_code_behind_from_its_file_its_typeof_or_its_tag_renames_it_whole_and_one_undo_puts_it_back(window, prepared.RazorAloneRename));
            SwitchTo(window, prepared.HybridRename, "Phone/Components/Shell.razor");
            Flow.Step("a Razor component a MAUI or a WPF page's BlazorWebView shows takes the page along however its rename begins, as a member does its bindings",
                () => A_razor_component_a_pages_blazor_web_view_shows_takes_the_page_along_however_its_rename_begins_as_a_member_does_its_bindings(window, prepared.HybridRename));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An Avalonia window's class renamed from its code-behind, or its .axaml in the solution view: its
    /// x:Class changed and its .axaml renamed, in the window and for an agent, and one Undo putting it back.</summary>
    [AvaloniaFact]
    public void An_avalonia_windows_class_renamed_from_its_code_behind_or_its_axaml_takes_the_other_along_and_one_undo_puts_it_back()
    {
        MainWindow window = Opened(prepared.XamlRename, "MainWindow.axaml.cs");
        try
        {
            Flow.Step("renaming an Avalonia window's class from its code-behind changes its x:Class and renames its .axaml, in the window and for an agent",
                () => Renaming_an_avalonia_windows_class_from_its_code_behind_changes_its_x_class_and_renames_its_axaml_in_the_window_and_for_an_agent(window, prepared.XamlRename));
            SwitchTo(window, prepared.XamlFileRename, "Program.cs");
            Flow.Step("renaming an Avalonia window's .axaml in the solution view offers to rename its class, and one Undo puts it back",
                () => Renaming_an_avalonia_windows_axaml_in_the_solution_view_offers_to_rename_its_class_and_one_undo_puts_it_back(window, prepared.XamlFileRename));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A component's class renamed from its code-behind in the window moves its .razor file and scoped style with
    /// it and changes the tag that uses it, and the app builds; the person's Undo puts all of it back at once; an agent's
    /// rename does the same, saying each file it moved; and so does the code-behind's file renamed with its class in the
    /// Solution view, the app building after each.</summary>
    private void Renaming_a_razor_components_class_from_its_code_behind_moves_its_razor_file_and_scoped_style_with_it_in_the_window_and_for_an_agent(MainWindow window, string folder)
    {
        string components = Path.Combine(folder, "Components");
        List<string> asked = AnswerUndo(window);
        McpClient? client = null;
        try
        {
            RenameAt(window, "class Gree", "Salute");
            Assert.True(Names(components).SequenceEqual(["Home.razor", "Salute.razor", "Salute.razor.cs", "Salute.razor.css"]),
                $"The component's files after its class was renamed from its code-behind: [{string.Join(", ", Names(components))}], {window.Status}");
            Assert.Equal(Greeting, File.ReadAllText(Path.Combine(components, "Salute.razor")));
            Assert.Equal(GreetingStyle, File.ReadAllText(Path.Combine(components, "Salute.razor.css")));
            Assert.Equal(Home.Replace("<Greeting", "<Salute", StringComparison.Ordinal), File.ReadAllText(Path.Combine(components, "Home.razor")));
            Assert.Equal("Salute.razor.cs", window.EditorArea.Active?.Name);
            Builds(window, folder, "the component's class was renamed in the window");

            UndoInEditor(window);
            Assert.True(asked.Count == 1 && asked[0].StartsWith("Undo Rename Greeting to Salute? It changes ", StringComparison.Ordinal), $"The person's Undo asked: {string.Join(" | ", asked)}");
            Assert.True(Names(components).SequenceEqual(["Greeting.razor", "Greeting.razor.cs", "Greeting.razor.css", "Home.razor"]),
                $"Undo did not put the component's files back: [{string.Join(", ", Names(components))}], {window.Status}");
            Assert.Equal(Home, File.ReadAllText(Path.Combine(components, "Home.razor")));
            Assert.Equal(GreetingCode, window.EditorArea.Active?.Text.Snapshot.ToString());
            window.EditorArea.SaveAll();

            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
            string said = Text(Allowed(window, client, McpTools.CodeRename, At(GreetingCode, "Components/Greeting.razor.cs", "class Gree", "Welcome")));
            string moved = string.Join(", ", new[] { "Greeting.razor.cs", "Greeting.razor", "Greeting.razor.css" }
                .Select(f => $"{Path.Combine("Components", f)} to {Path.Combine("Components", f.Replace("Greeting", "Welcome", StringComparison.Ordinal))}"));
            Assert.True(said.EndsWith($"; renamed {moved}", StringComparison.Ordinal), $"The agent's rename answered: {said}");
            Assert.True(Names(components).SequenceEqual(["Home.razor", "Welcome.razor", "Welcome.razor.cs", "Welcome.razor.css"]),
                $"The component's files after the agent renamed its class: [{string.Join(", ", Names(components))}]");
            Assert.Equal(Home.Replace("<Greeting", "<Welcome", StringComparison.Ordinal), File.ReadAllText(Path.Combine(components, "Home.razor")));
            Builds(window, folder, "the agent renamed the component's class");

            Choose(window, Path.Combine(components, "Welcome.razor.cs"));
            Ui.Run(window, AppActions.Rename);
            NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
            Assert.True(popup.Option?.IsChecked == true, "Renaming Welcome.razor.cs in the Solution view did not offer to rename the class Welcome with it");
            window.KeyTextInput("Greeting");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => !window.IsPopupOpen, $"the rename to finish: {popup.Problem}");
            Assert.True(Names(components).SequenceEqual(["Greeting.razor", "Greeting.razor.cs", "Greeting.razor.css", "Home.razor"]),
                $"The component's files after its code-behind was renamed with its class in the Solution view: [{string.Join(", ", Names(components))}], {window.Status}");
            Assert.Equal(Home, File.ReadAllText(Path.Combine(components, "Home.razor")));
            Builds(window, folder, "the code-behind was renamed with its class in the Solution view");
        }
        finally
        {
            if (client is not null)
            {
                Gone(client);
            }
        }
    }

    /// <summary>A window's class renamed from its code-behind in the window changes the markup's x:Class and renames the
    /// .axaml file with the code-behind, and the app builds; the person's Undo puts all of it back at once; then an agent's
    /// rename with renameFiles false changes the x:Class alone of the markup, the files keeping their names, and the app
    /// builds again.</summary>
    private void Renaming_an_avalonia_windows_class_from_its_code_behind_changes_its_x_class_and_renames_its_axaml_in_the_window_and_for_an_agent(MainWindow window, string folder)
    {
        List<string> asked = AnswerUndo(window);
        McpClient? client = null;
        try
        {
            RenameAt(window, "class MainWin", "MainView");
            Assert.True(Names(folder, "*.axaml*").SequenceEqual(["App.axaml", "App.axaml.cs", "MainView.axaml", "MainView.axaml.cs"]),
                $"The window's files after its class was renamed from its code-behind: [{string.Join(", ", Names(folder, "*.axaml*"))}], {window.Status}");
            Assert.Equal(Window.Replace("Gallery.MainWindow", "Gallery.MainView", StringComparison.Ordinal), File.ReadAllText(Path.Combine(folder, "MainView.axaml")));
            Assert.Equal(AppCode.Replace("new MainWindow()", "new MainView()", StringComparison.Ordinal), File.ReadAllText(Path.Combine(folder, "App.axaml.cs")));
            Builds(window, folder, "the window's class was renamed in the window");

            UndoInEditor(window);
            Assert.True(asked.Count == 1 && asked[0].StartsWith("Undo Rename MainWindow to MainView? It changes ", StringComparison.Ordinal), $"The person's Undo asked: {string.Join(" | ", asked)}");
            Assert.True(Names(folder, "*.axaml*").SequenceEqual(["App.axaml", "App.axaml.cs", "MainWindow.axaml", "MainWindow.axaml.cs"]),
                $"Undo did not put the window's files back: [{string.Join(", ", Names(folder, "*.axaml*"))}], {window.Status}");
            Assert.Equal(Window, File.ReadAllText(Path.Combine(folder, "MainWindow.axaml")));
            Assert.Equal(AppCode, File.ReadAllText(Path.Combine(folder, "App.axaml.cs")));
            window.EditorArea.SaveAll();

            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
            Dictionary<string, object?> arguments = At(WindowCode, "MainWindow.axaml.cs", "class MainWin", "Shell");
            arguments["renameFiles"] = false;
            string said = Text(Allowed(window, client, McpTools.CodeRename, arguments));
            const string Changed = "Renamed in 3 files: ";
            Assert.True(said.StartsWith(Changed, StringComparison.Ordinal)
                && said[Changed.Length..].Split(", ").Order(StringComparer.Ordinal).SequenceEqual(["App.axaml.cs", "MainWindow.axaml", "MainWindow.axaml.cs"]),
                $"The agent's rename with renameFiles false did not say it changed the code-behind, its use and the markup, and moved nothing: {said}");
            Assert.True(Names(folder, "*.axaml*").SequenceEqual(["App.axaml", "App.axaml.cs", "MainWindow.axaml", "MainWindow.axaml.cs"]),
                $"A rename with renameFiles false renamed files: [{string.Join(", ", Names(folder, "*.axaml*"))}]");
            Assert.Equal(Window.Replace("Gallery.MainWindow", "Gallery.Shell", StringComparison.Ordinal), File.ReadAllText(Path.Combine(folder, "MainWindow.axaml")));
            Assert.Contains("public partial class Shell : Window", File.ReadAllText(Path.Combine(folder, "MainWindow.axaml.cs")), StringComparison.Ordinal);
            Builds(window, folder, "the agent renamed the window's class with renameFiles false");
        }
        finally
        {
            if (client is not null)
            {
                Gone(client);
            }
        }
    }

    /// <summary>A component's .razor file renamed in the Solution view offers to rename its class with it, as a C# file named
    /// after its type does: taken, the code-behind's partial class, the tag and the typeof that use it follow, the
    /// code-behind and the scoped style are renamed with it, and the app builds; one Undo puts all of it back.</summary>
    private static void Renaming_a_razor_components_file_in_the_solution_view_renames_its_class_with_its_uses_and_code_behind_and_one_undo_puts_it_back(MainWindow window, string folder)
    {
        string components = Path.Combine(folder, "Components");
        List<string> asked = AnswerUndo(window);
        RenameInSolutionView(window, Path.Combine(components, "Greeting.razor"), "Salute", "Greeting");
        Assert.True(Names(components).SequenceEqual(["Home.razor", "Registry.cs", "Salute.razor", "Salute.razor.cs", "Salute.razor.css"]),
            $"The component's files after Greeting.razor was renamed with its class in the Solution view: [{string.Join(", ", Names(components))}], {window.Status}");
        Assert.Equal(Greeting, File.ReadAllText(Path.Combine(components, "Salute.razor")));
        Assert.Equal(GreetingCode.Replace("class Greeting", "class Salute", StringComparison.Ordinal), File.ReadAllText(Path.Combine(components, "Salute.razor.cs")));
        Assert.Equal(GreetingStyle, File.ReadAllText(Path.Combine(components, "Salute.razor.css")));
        Assert.Equal(Home.Replace("<Greeting", "<Salute", StringComparison.Ordinal), File.ReadAllText(Path.Combine(components, "Home.razor")));
        Assert.Equal(Registry.Replace("typeof(Greeting)", "typeof(Salute)", StringComparison.Ordinal), File.ReadAllText(Path.Combine(components, "Registry.cs")));
        Builds(window, folder, "the component's file was renamed with its class in the Solution view");

        UndoInSolutionView(window, Path.Combine(components, "Salute.razor"));
        Assert.True(asked.Count == 1 && asked[0].StartsWith("Undo Rename Greeting to Salute? It changes ", StringComparison.Ordinal), $"The person's Undo asked: {string.Join(" | ", asked)}");
        Assert.True(Names(components).SequenceEqual(["Greeting.razor", "Greeting.razor.cs", "Greeting.razor.css", "Home.razor", "Registry.cs"]),
            $"One Undo did not put the component's files back: [{string.Join(", ", Names(components))}], {window.Status}");
        Assert.Equal(GreetingCode, File.ReadAllText(Path.Combine(components, "Greeting.razor.cs")));
        Assert.Equal(Home, File.ReadAllText(Path.Combine(components, "Home.razor")));
        Assert.Equal(Registry, File.ReadAllText(Path.Combine(components, "Registry.cs")));
    }

    /// <summary>A component with no code-behind, used by a tag in another component and by typeof in C#, renamed from its
    /// .razor file in the Solution view, from the typeof and from the tag: each time its file and scoped style move, the tag
    /// and the typeof follow, and the app builds, and one Undo puts all of it back. An agent attached finds its usages by
    /// its name and renames it by its name the same way. The folder's _Imports.razor offers no class to rename.</summary>
    private void Renaming_a_razor_component_with_no_code_behind_from_its_file_its_typeof_or_its_tag_renames_it_whole_and_one_undo_puts_it_back(MainWindow window, string folder)
    {
        string components = Path.Combine(folder, "Components");
        List<string> asked = AnswerUndo(window);
        McpClient? client = null;
        try
        {
            Choose(window, Path.Combine(folder, "_Imports.razor"));
            Ui.Run(window, AppActions.Rename);
            NamePopup imports = Assert.IsType<NamePopup>(window.Popup);
            Assert.True(imports.Option is null, $"Renaming _Imports.razor, which makes no component, offered: {imports.Option?.Content}");
            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => !window.IsPopupOpen, "the rename popup to close");

            RenameInSolutionView(window, Path.Combine(components, "Greeting.razor"), "Salute", "Greeting");
            RenamedWhole(window, folder, "Salute", "Greeting.razor was renamed with its class in the Solution view");
            UndoInSolutionView(window, Path.Combine(components, "Salute.razor"));
            PutBack(window, folder, asked, 1, "the Solution view's rename of Greeting.razor");

            window.OpenFile(Path.Combine(components, "Registry.cs"));
            Ui.Settle();
            RenameAt(window, "typeof(Gree", "Salute", offersFiles: false);
            RenamedWhole(window, folder, "Salute", "the component was renamed from its typeof");
            UndoInEditor(window);
            PutBack(window, folder, asked, 2, "the rename from the typeof");

            window.OpenFile(Path.Combine(components, "Home.razor"));
            Ui.Settle();
            RenameAt(window, "<Gree", "Salute", offersFiles: false);
            RenamedWhole(window, folder, "Salute", "the component was renamed from its tag");
            UndoInEditor(window);
            PutBack(window, folder, asked, 3, "the rename from the tag");
            window.EditorArea.SaveAll();

            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
            JsonElement uses = Await(Waiting.Apart(() => Call(client, McpTools.CodeUsages, new() { ["symbol"] = "Greeting" })), "the agent's usages of the component");
            string[] found = [.. uses.GetProperty("files").EnumerateArray()
                .SelectMany(f => f.GetProperty("places").EnumerateArray().Select(p => $"{f.GetProperty("path").GetString()}:{p.GetString()!.Split(' ')[0]}"))];
            string[] expected = [Path.Combine("Components", "Home.razor") + ":3:2", Path.Combine("Components", "Registry.cs") + ":5:40"];
            Assert.True(expected.All(found.Contains), $"The agent's usages of the component by its name: {Text(uses)}");
            string said = Text(Allowed(window, client, McpTools.CodeRename, new() { ["symbol"] = "Greeting", ["newName"] = "Welcome" }));
            Assert.True(said.Contains($"{Path.Combine("Components", "Greeting.razor")} to {Path.Combine("Components", "Welcome.razor")}", StringComparison.Ordinal),
                $"The agent's rename of the component by its name answered: {said}");
            RenamedWhole(window, folder, "Welcome", "the agent renamed the component by its name");
        }
        finally
        {
            if (client is not null)
            {
                Gone(client);
            }
        }
    }

    /// <summary>A component with no code-behind that a page names as its BlazorWebView's root (<c>ComponentType="{x:Type
    /// local:Routes}"</c>), in MAUI and in WPF, renamed from its file in the Solution view, from its tag in another component and
    /// from its own file by an agent: the page follows each time, one Undo putting it back (#3750). A C# member the page
    /// binds and a component's code reads, renamed in that code, takes the binding along, and both projects build.</summary>
    private void A_razor_component_a_pages_blazor_web_view_shows_takes_the_page_along_however_its_rename_begins_as_a_member_does_its_bindings(MainWindow window, string folder)
    {
        List<string> asked = AnswerUndo(window);
        McpClient? client = null;
        try
        {
            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
            foreach ((string project, string page, string shown) in (IEnumerable<(string, string, string)>)[("Phone", "MainPage.xaml", PhonePage), ("Desk", "MainWindow.xaml", DeskWindow)])
            {
                string components = Path.Combine(folder, project, "Components");
                string view = Path.Combine(folder, project, page);
                void Follows(string name, string after) =>
                    Assert.True(File.ReadAllText(view) == shown.Replace("local:Routes", $"local:{name}", StringComparison.Ordinal) && File.Exists(Path.Combine(components, name + RazorFiles.Component)),
                        $"{project}'s page did not follow its component renamed {name} {after} ({window.Status}):\n{File.ReadAllText(view)}");

                RenameInSolutionView(window, Path.Combine(components, "Routes.razor"), "Pages", "Routes");
                Follows("Pages", "with its file in the Solution view");
                UndoInSolutionView(window, Path.Combine(components, "Pages.razor"));
                Follows("Routes", "back by Undo in the Solution view");

                window.OpenFile(Path.Combine(components, "Shell.razor"));
                Ui.Settle();
                RenameAt(window, "<Rou", "Places", offersFiles: false);
                Follows("Places", "from its tag");
                UndoInEditor(window);
                Follows("Routes", "back by Undo in the editor");
                window.EditorArea.SaveAll();

                Dictionary<string, object?> file = new() { ["path"] = Path.Combine(project, "Components", "Routes.razor"), ["line"] = 1, ["column"] = 1, ["newName"] = "Ways" };
                // Allowed until the window closes, the next is asked about no more.
                string said = Text(project == "Phone" ? Allowed(window, client, McpTools.CodeRename, file)
                    : Await(Waiting.Apart(() => Call(client, McpTools.CodeRename, file)), "the agent's second rename"));
                Follows("Ways", $"by an agent from its own file ({said})");
            }

            string phone = Path.Combine(folder, "Phone", "MainPage.xaml");
            window.OpenFile(Path.Combine(folder, "Phone", "Components", "Shell.razor"));
            Ui.Settle();
            RenameAt(window, "Settings.Cap", "Heading", offersFiles: false);
            Assert.True(File.ReadAllText(phone).Contains("{Binding Heading}", StringComparison.Ordinal),
                $"The page binding a property did not follow its rename in a component's code ({window.Status}):\n{File.ReadAllText(phone)}");
            Builds(window, folder, "its components and a property were renamed");
        }
        finally
        {
            if (client is not null)
            {
                Gone(client);
            }
        }
    }

    /// <summary>The component named Greeting with no code-behind renamed to <paramref name="name"/> whole: its file and scoped
    /// style moved as they were, the tag and the typeof that use it renamed, and the app building.</summary>
    private static void RenamedWhole(MainWindow window, string folder, string name, string after)
    {
        string components = Path.Combine(folder, "Components");
        string[] files = [.. new[] { "Home.razor", "Registry.cs", name + RazorFiles.Component, $"{name}.razor.css" }.Order(StringComparer.Ordinal)];
        Assert.True(Names(components).SequenceEqual(files), $"The component's files after {after}: [{string.Join(", ", Names(components))}], {window.Status}");
        Assert.Equal(GreetingAlone, File.ReadAllText(Path.Combine(components, name + RazorFiles.Component)));
        Assert.Equal(GreetingStyle, File.ReadAllText(Path.Combine(components, $"{name}.razor.css")));
        Assert.Equal(Home.Replace("<Greeting", $"<{name}", StringComparison.Ordinal), Shown(window, Path.Combine(components, "Home.razor")));
        Assert.Equal(Registry.Replace("typeof(Greeting)", $"typeof({name})", StringComparison.Ordinal), Shown(window, Path.Combine(components, "Registry.cs")));
        Builds(window, folder, after);
    }

    /// <summary>One Undo of a rename of the component named Greeting with no code-behind, the person's <paramref name="undone"/>th,
    /// asked about and putting its files, its tag and its typeof back as they were.</summary>
    private static void PutBack(MainWindow window, string folder, List<string> asked, int undone, string rename)
    {
        string components = Path.Combine(folder, "Components");
        Assert.True(asked.Count == undone && asked[^1].StartsWith("Undo Rename Greeting to Salute? It changes ", StringComparison.Ordinal),
            $"The person's Undo of {rename} asked: {string.Join(" | ", asked)}");
        Assert.True(Names(components).SequenceEqual(["Greeting.razor", "Greeting.razor.css", "Home.razor", "Registry.cs"]),
            $"One Undo of {rename} did not put the component's files back: [{string.Join(", ", Names(components))}], {window.Status}");
        Assert.Equal(GreetingAlone, File.ReadAllText(Path.Combine(components, "Greeting.razor")));
        Assert.Equal(Home, Shown(window, Path.Combine(components, "Home.razor")));
        Assert.Equal(Registry, Shown(window, Path.Combine(components, "Registry.cs")));
    }

    /// <summary>A file's text as the window shows it: its editor's where it is open, else the disk's.</summary>
    private static string Shown(MainWindow window, string path) =>
        window.EditorArea.Find(path)?.Text.Snapshot.ToString() ?? File.ReadAllText(path);

    /// <summary>A window's .axaml file renamed in the Solution view offers to rename its class, which its x:Class names after
    /// the file: taken, the x:Class, the code-behind's class and file and the code that makes the window follow, and the
    /// app builds; one Undo puts all of it back. A XAML file whose class is named otherwise offers nothing.</summary>
    private static void Renaming_an_avalonia_windows_axaml_in_the_solution_view_offers_to_rename_its_class_and_one_undo_puts_it_back(MainWindow window, string folder)
    {
        List<string> asked = AnswerUndo(window);
        Choose(window, Path.Combine(folder, "Card.axaml"));
        Ui.Run(window, AppActions.Rename);
        NamePopup other = Assert.IsType<NamePopup>(window.Popup);
        Assert.True(other.Option is null, $"Renaming Card.axaml, whose class is Tile, offered: {other.Option?.Content}");
        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => !window.IsPopupOpen, "the rename popup to close");

        RenameInSolutionView(window, Path.Combine(folder, "MainWindow.axaml"), "MainView", "MainWindow");
        Assert.True(Names(folder, "*.axaml*").SequenceEqual(["App.axaml", "App.axaml.cs", "Card.axaml", "Card.axaml.cs", "MainView.axaml", "MainView.axaml.cs"]),
            $"The window's files after MainWindow.axaml was renamed with its class in the Solution view: [{string.Join(", ", Names(folder, "*.axaml*"))}], {window.Status}");
        Assert.Equal(Window.Replace("Gallery.MainWindow", "Gallery.MainView", StringComparison.Ordinal), File.ReadAllText(Path.Combine(folder, "MainView.axaml")));
        Assert.Equal(WindowCode.Replace("MainWindow", "MainView", StringComparison.Ordinal), File.ReadAllText(Path.Combine(folder, "MainView.axaml.cs")));
        Assert.Equal(AppCode.Replace("new MainWindow()", "new MainView()", StringComparison.Ordinal), File.ReadAllText(Path.Combine(folder, "App.axaml.cs")));
        Builds(window, folder, "the window's .axaml was renamed with its class in the Solution view");

        UndoInSolutionView(window, Path.Combine(folder, "MainView.axaml"));
        Assert.True(asked.Count == 1 && asked[0].StartsWith("Undo Rename MainWindow to MainView? It changes ", StringComparison.Ordinal), $"The person's Undo asked: {string.Join(" | ", asked)}");
        Assert.True(Names(folder, "*.axaml*").SequenceEqual(["App.axaml", "App.axaml.cs", "Card.axaml", "Card.axaml.cs", "MainWindow.axaml", "MainWindow.axaml.cs"]),
            $"One Undo did not put the window's files back: [{string.Join(", ", Names(folder, "*.axaml*"))}], {window.Status}");
        Assert.Equal(Window, File.ReadAllText(Path.Combine(folder, "MainWindow.axaml")));
        Assert.Equal(WindowCode, File.ReadAllText(Path.Combine(folder, "MainWindow.axaml.cs")));
        Assert.Equal(AppCode, File.ReadAllText(Path.Combine(folder, "App.axaml.cs")));
    }

    /// <summary>Rename on a file's row in the Solution view, the type it is named after offered with it and left checked,
    /// the type's new name typed over the type's name the box selects and Enter pressed, until the popup closes.</summary>
    internal static void RenameInSolutionView(MainWindow window, string path, string name, string type)
    {
        Choose(window, path);
        Ui.Run(window, AppActions.Rename);
        NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
        Assert.True(popup.Option is { IsChecked: true } option && (string?)option.Content == $"Rename type '{type}' to match the new file name",
            $"Renaming {Path.GetFileName(path)} in the Solution view did not offer to rename its class {type} with it: {popup.Option?.Content}");
        window.KeyTextInput(name);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => !window.IsPopupOpen, $"the rename to finish: {popup.Problem}");
        Ui.Settle();
    }

    /// <summary>The person's Undo with a file's row chosen in the Solution view.</summary>
    internal static void UndoInSolutionView(MainWindow window, string path)
    {
        Choose(window, path);
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
    }

    /// <summary>A window over the folder that lets agents in, a file of it open, once the C# language server has loaded it.</summary>
    private static MainWindow Opened(string folder, string file)
    {
        MainWindow window = AgentsWindow(folder);
        window.OpenFile(Path.Combine(folder, file));
        Ui.Settle();
        Assert.True(window.CSharpService?.IsReady, window.CSharpService?.State.English);
        return window;
    }

    /// <summary>Closes open tabs, resets prompts, switches the shared agent window to <paramref name="folder"/> and opens <paramref name="file"/>.</summary>
    private static void SwitchTo(MainWindow window, string folder, string file)
    {
        foreach (Passenger.App.Workspace.OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        Ui.ResetPrompts(window);
        Ui.SwitchFolder(window, folder, "the next rename folder to open");
        Assert.True(window.AgentSocket is not null, $"The window does not listen for agents: {window.Status}");
        window.OpenFile(Path.Combine(folder, file));
        Ui.Settle();
        Assert.True(window.CSharpService?.IsReady, window.CSharpService?.State.English);
    }

    /// <summary>Rename at the end of a piece of the active file, the new name typed into its box once it is open (and has
    /// offered the files named after the type, when <paramref name="offersFiles"/>), and Enter pressed.</summary>
    private static void RenameAt(MainWindow window, string after, string name, bool offersFiles = true)
    {
        Ui.PlaceAfter(window.EditorArea.CodeEditor, after);
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => offersFiles ? window.Assist.RenameOffersFiles.Count > 0 : window.Assist.Renaming is not null,
            offersFiles ? "the rename box to offer the files named after the class" : "the rename box to open");
        window.KeyTextInput(name);
        Ui.Press(window, "ENTER");
        Ui.Settle();
    }

    /// <summary>Clicks a file's row in the Solution view, its folders opened down to it, as a person chooses it before a key.</summary>
    private static void Choose(MainWindow window, string path)
    {
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        ExplorerNode row = window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Path == path)
            ?? throw new Xunit.Sdk.XunitException($"The Solution view does not show {path}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => r.Name))}]");
        Ui.ClickRow(window, row);
    }

    /// <summary>The person's Undo in the editor of the file the rename was made in.</summary>
    private static void UndoInEditor(MainWindow window)
    {
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
    }

    /// <summary>Agrees to every Undo the person is asked about, keeping each question's text.</summary>
    private static List<string> AnswerUndo(MainWindow window)
    {
        List<string> asked = [];
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(true);
        };
        return asked;
    }

    /// <summary>An agent's call the person allows when the window asks them first; its answer.</summary>
    private JsonElement Allowed(MainWindow window, McpClient client, [IdentifierOf(typeof(McpTools))] string tool, Dictionary<string, object?> arguments)
    {
        Task<JsonElement> calling = Waiting.Apart(() => Call(client, tool, arguments));
        Press(Question(window, $"the question for the agent's {tool}"), McpWords.AllowUntilClose.English);
        return Await(calling, $"the agent's {tool}");
    }

    /// <summary>A rename's arguments for the place at the end of a piece of a file's text.</summary>
    private static Dictionary<string, object?> At(string text, string path, string after, string name)
    {
        int at = text.IndexOf(after, StringComparison.Ordinal);
        Assert.True(at >= 0, $"{path} has no {after}");
        at += after.Length;
        int line = text[..at].Count(c => c == '\n');
        return new() { ["path"] = path, ["line"] = line + 1, ["column"] = at - text.LastIndexOf('\n', at - 1), ["newName"] = name };
    }

    /// <summary>The names of a folder's files, in order.</summary>
    private static string[] Names(string folder, string pattern = "*") =>
        [.. Directory.GetFiles(folder, pattern).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];

    /// <summary>The open files saved and the project built with the .NET command line, as a person would check it.</summary>
    internal static void Builds(MainWindow window, string folder, string after)
    {
        window.EditorArea.SaveAll();
        ChildResult built = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", folder, "--no-restore", "-nologo", "-v:q"]), limit: Restore.Limit.Scaled())),
            "the project to build", Restore.Limit.Scaled() + TestFolders.Spare);
        Assert.True(built.Succeeded, $"The project does not build after {after}:\n{built.Output}{built.Error}");
    }

    /// <summary>All six folders for <see cref="CodeBehindRenameTests"/> written up front and restored in parallel.</summary>
    public sealed class Prepared : IAsyncLifetime
    {
        private readonly List<string> owned = [];

        public string RazorRename { get; }

        public string RazorFileRename { get; }

        public string RazorAloneRename { get; }

        /// <summary>A MAUI and a WPF project whose page shows a component of its own.</summary>
        public string HybridRename { get; }

        public string XamlRename { get; }

        public string XamlFileRename { get; }

        public Prepared()
        {
            RazorRename = Make("razor-rename-");
            WriteRazor(RazorRename, Greeting, withCodeBehind: true, withRegistry: false);

            RazorFileRename = Make("razor-file-rename-");
            WriteRazor(RazorFileRename, Greeting, withCodeBehind: true, withRegistry: true);

            RazorAloneRename = Make("razor-alone-rename-");
            WriteRazor(RazorAloneRename, GreetingAlone, withCodeBehind: false, withRegistry: true);

            HybridRename = Make("hybrid-rename-");
            WriteHybrid(HybridRename);

            XamlRename = Make("xaml-rename-");
            WriteXaml(XamlRename, withCard: false);

            XamlFileRename = Make("xaml-file-rename-");
            WriteXaml(XamlFileRename, withCard: true);
        }

        public ValueTask InitializeAsync() => new(TestFolders.PrepareAsync(async () =>
        {
            CancellationToken cancel = TestContext.Current.CancellationToken;
            using SemaphoreSlim slots = new(4, 4);
            await Task.WhenAll(owned.Select(async folder =>
            {
                await slots.WaitAsync(cancel);
                try
                {
                    await Restore.RunAsync(folder);
                }
                finally
                {
                    slots.Release();
                }
            }));
        }, [.. owned]));

        public ValueTask DisposeAsync()
        {
            foreach (string folder in owned)
            {
                TestFolders.Delete(folder);
            }
            return ValueTask.CompletedTask;
        }

        private string Make(string prefix)
        {
            string folder = PathNames.Canonical(TestFolders.Unowned(prefix));
            owned.Add(folder);
            return folder;
        }

        private static void WriteRazor(string folder, string greeting, bool withCodeBehind, bool withRegistry)
        {
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Web("<Nullable>enable</Nullable>", "<ImplicitUsings>enable</ImplicitUsings>"));
            TestFolders.Write(folder, "Program.cs", "var builder = WebApplication.CreateBuilder(args);\nvar app = builder.Build();\napp.Run();\n");
            TestFolders.Write(folder, "_Imports.razor", "@using Microsoft.AspNetCore.Components\n@using Microsoft.AspNetCore.Components.Web\n@using Shop.Components\n");
            TestFolders.Write(folder, "Components/Greeting.razor", greeting);
            if (withCodeBehind)
            {
                TestFolders.Write(folder, "Components/Greeting.razor.cs", GreetingCode);
            }
            TestFolders.Write(folder, "Components/Greeting.razor.css", GreetingStyle);
            TestFolders.Write(folder, "Components/Home.razor", Home);
            if (withRegistry)
            {
                TestFolders.Write(folder, "Components/Registry.cs", Registry);
            }
        }

        private static void WriteHybrid(string folder)
        {
            const string Blazor = "  <ItemGroup>\n    <FrameworkReference Include=\"Microsoft.AspNetCore.App\" />\n  </ItemGroup>\n";
            TestFolders.Write(folder, "Hybrid.slnx", "<Solution>\n  <Project Path=\"Phone/Phone.csproj\" />\n  <Project Path=\"Desk/Desk.csproj\" />\n</Solution>\n");
            TestFolders.Write(folder, "Phone/Phone.csproj", TestProjects.Web("<Nullable>enable</Nullable>", "<ImplicitUsings>enable</ImplicitUsings>")
                .Replace("Microsoft.NET.Sdk.Web", "Microsoft.NET.Sdk.Razor", StringComparison.Ordinal)
                // MAUI's packages are for the newest .NET alone.
                .Replace($"<TargetFramework>{TestProjects.Framework}<", $"<TargetFramework>{WpfApp.Framework}<", StringComparison.Ordinal)
                .With(Blazor + $"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.Maui.Controls\" Version=\"{AvaloniaApp.Metadata("MauiVersion")}\" />\n  </ItemGroup>\n"));
            TestFolders.Write(folder, "Phone/WebView.cs", WebView("Phone", "Microsoft.Maui.Controls.ContentView"));
            TestFolders.Write(folder, "Phone/Settings.cs", PhoneSettings);
            TestFolders.Write(folder, "Phone/MainPage.xaml", PhonePage);
            TestFolders.Write(folder, "Phone/MainPage.xaml.cs", "namespace Phone;\n\npublic partial class MainPage : Microsoft.Maui.Controls.ContentPage\n{\n"
                + "    public MainPage()\n    {\n        InitializeComponent();\n        BindingContext = new Settings();\n    }\n}\n");

            string desk = WpfApp.Project(Directory.CreateDirectory(Path.Combine(folder, "Desk")).FullName, "Desk");
            File.WriteAllText(desk, File.ReadAllText(desk).Replace("\"Microsoft.NET.Sdk\"", "\"Microsoft.NET.Sdk.Razor\"", StringComparison.Ordinal)
                .Replace("WinExe", "Library", StringComparison.Ordinal).With(Blazor));
            TestFolders.Write(folder, "Desk/WebView.cs", WebView("Desk", "System.Windows.Controls.ContentControl"));
            TestFolders.Write(folder, "Desk/MainWindow.xaml", DeskWindow);
            TestFolders.Write(folder, "Desk/MainWindow.xaml.cs", "namespace Desk;\n\npublic partial class MainWindow : System.Windows.Window\n{\n"
                + "    public MainWindow()\n    {\n        InitializeComponent();\n    }\n}\n");
            foreach ((string project, string shell) in (IEnumerable<(string, string)>)[("Phone", PhoneShell), ("Desk", "<Routes />\n")])
            {
                TestFolders.Write(folder, $"{project}/_Imports.razor", $"@using Microsoft.AspNetCore.Components\n@using {project}.Components\n");
                TestFolders.Write(folder, $"{project}/Components/Routes.razor", Routes);
                TestFolders.Write(folder, $"{project}/Components/Shell.razor", shell);
            }
        }

        private static void WriteXaml(string folder, bool withCard)
        {
            TestFolders.Write(folder, "Gallery.csproj", AvaloniaApp.HeadlessProject());
            TestFolders.Write(folder, "Program.cs", "namespace Gallery;\n\npublic static class Program\n{\n    public static void Main()\n    {\n    }\n}\n");
            TestFolders.Write(folder, "App.axaml", App);
            TestFolders.Write(folder, "App.axaml.cs", AppCode);
            TestFolders.Write(folder, "MainWindow.axaml", Window);
            TestFolders.Write(folder, "MainWindow.axaml.cs", WindowCode);
            if (withCard)
            {
                TestFolders.Write(folder, "Card.axaml", Card);
                TestFolders.Write(folder, "Card.axaml.cs", CardCode);
            }
        }
    }
}
