using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Explorer;
using Passenger.App.Templates;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A Blazor Web App's mistakes that build and fail only as a page runs, known as they are written: a component run in
/// the browser from the server's project, a service the browser's program does not register, and a button on a page
/// nothing makes interactive, each with the way out of it; the row above a component saying where it runs and what sets
/// that; and nothing said of a component set some way that cannot be read. The app is the SDK's template, restored from
/// the package cache tests/BlazorGraphs fills, and never built.</summary>
public sealed class BlazorModesTests(BlazorModesApp app) : IClassFixture<BlazorModesApp>
{
    /// <summary>Each mistake is told where it is written and its fix undoes it, one that works some other way left alone.</summary>
    [AvaloniaFact]
    public void A_component_that_would_fail_only_as_its_page_runs_says_so_as_it_is_written()
    {
        MainWindow window = Ui.OpenFolder(app.Folder);
        try
        {
            Flow.Step(nameof(A_button_on_a_page_nothing_makes_interactive_is_faded_until_the_page_is_given_a_mode), () => A_button_on_a_page_nothing_makes_interactive_is_faded_until_the_page_is_given_a_mode(window));
            Flow.Step(nameof(A_button_a_static_layout_shows_is_faded_too), () => A_button_a_static_layout_shows_is_faded_too(window));
            Flow.Step(nameof(A_component_run_in_the_browser_from_the_servers_project_moves_to_the_client_and_back), () => A_component_run_in_the_browser_from_the_servers_project_moves_to_the_client_and_back(window));
            Flow.Step(nameof(A_service_the_browsers_program_lacks_is_told_until_it_registers_it), () => A_service_the_browsers_program_lacks_is_told_until_it_registers_it(window));
            Flow.Step(nameof(The_row_above_a_component_says_where_it_runs_and_goes_to_what_sets_it), () => The_row_above_a_component_says_where_it_runs_and_goes_to_what_sets_it(window));
            Flow.Step(nameof(The_browsers_project_is_told_apart_and_offered_what_works_there), () => The_browsers_project_is_told_apart_and_offered_what_works_there(window));
            Flow.Step(nameof(A_parameter_a_component_lacks_is_told_with_the_one_meant), () => A_parameter_a_component_lacks_is_told_with_the_one_meant(window));
            Flow.Step(nameof(A_form_a_static_page_cannot_receive_is_given_a_name), () => A_form_a_static_page_cannot_receive_is_given_a_name(window));
            Flow.Step(nameof(A_component_of_markup_alone_names_no_member_in_its_outline), () => A_component_of_markup_alone_names_no_member_in_its_outline(window));
            Flow.Step(nameof(Nothing_is_said_of_a_component_set_some_way_nobody_can_read), () => Nothing_is_said_of_a_component_set_some_way_nobody_can_read(window));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_button_on_a_page_nothing_makes_interactive_is_faded_until_the_page_is_given_a_mode(MainWindow window)
    {
        OpenDocument page = Open(window, BlazorModesApp.Baskets);
        Marker dead = Marked(window, page, AssistWords.NothingInteractiveOn(Words.Verbatim("/baskets")));
        Assert.True(dead.Kind == MarkerKind.Unnecessary && page.Text.Snapshot.GetText(dead.Range.Start, dead.Range.Length) == "Weigh",
            $"The button's handler is faded, no error as a parent may yet set a mode, where {dead.Kind} marks '{page.Text.Snapshot.GetText(dead.Range.Start, dead.Range.Length)}'");
        Fix(window, dead, AssistWords.AddRenderMode(Words.Code("@rendermode InteractiveServer")));
        Ui.WaitFor(() => Findings(window, page).Count == 0, () => $"the button to work once its page has a mode ({Told(window, page)})\n{page.Text.Snapshot}", TimeSpan.FromMinutes(1));
        Assert.StartsWith("@page \"/baskets\"\n@rendermode InteractiveServer\n", page.Text.Snapshot.ToString(), StringComparison.Ordinal);
    }

    private void A_button_a_static_layout_shows_is_faded_too(MainWindow window)
    {
        OpenDocument season = Open(window, BlazorModesApp.Season);
        Assert.Equal(MarkerKind.Unnecessary, Marked(window, season, AssistWords.NothingInteractive).Kind);
        RowSays(season, AssistWords.ComponentStatic);
        RowSays(Open(window, "Orchard/Components/Layout/MainLayout.razor"), AssistWords.ComponentStatic);
    }

    private void A_component_run_in_the_browser_from_the_servers_project_moves_to_the_client_and_back(MainWindow window)
    {
        OpenDocument page = Open(window, BlazorModesApp.Picking);
        Marker unsent = Marked(window, page, AssistWords.ComponentNotSent(component: Words.Code("PickButton"), project: Words.Verbatim("Orchard"), client: Words.Verbatim("Orchard.Client")));
        Assert.Equal("InteractiveWebAssembly", page.Text.Snapshot.GetText(unsent.Range.Start, unsent.Range.Length));
        string from = app.PathOf("Orchard/Components/PickButton.razor");
        string to = app.PathOf("Orchard.Client/PickButton.razor");
        Fix(window, unsent, AssistWords.MoveComponent(Words.Code("PickButton"), Words.Verbatim("Orchard.Client")));
        Ui.WaitFor(() => File.Exists(to) && File.Exists(to + ".css") && !File.Exists(from), () => $"the component and its stylesheet in the client ({window.Status})");
        Ui.WaitFor(() => Findings(window, page).Count == 0, () => $"the component sent to the browser from there ({Told(window, page)})", TimeSpan.FromMinutes(1));
        // Undo in the editor of a file the command left asks first, naming what it brings back.
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.Exists(from) && File.Exists(from + ".css") && !File.Exists(to), () => $"one Undo to take the move back ({window.Status})");
    }

    private void A_service_the_browsers_program_lacks_is_told_until_it_registers_it(MainWindow window)
    {
        OpenDocument page = Open(window, BlazorModesApp.Apples);
        Marker lacks = Marked(window, page, AssistWords.ServiceNotRegistered(client: Words.Verbatim("Orchard.Client"), program: Words.Verbatim("Program.cs"), service: Words.Code("IHarvest"), kind: "page"));
        Fix(window, lacks, AssistWords.OpenToRegister(program: Words.Verbatim("Program.cs"), service: Words.Code("IHarvest")));
        Ui.WaitFor(() => window.EditorArea.Active is { } shown && PathNames.Same(shown.Path, app.PathOf("Orchard.Client/Program.cs")), () => $"the client's program to open ({window.Status})");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.StartsWith("await builder.Build()", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line), StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.GetLineStart(editor.CaretPosition.Line), 0, "builder.Services.AddScoped<Orchard.Client.IHarvest, Orchard.Client.Harvest>();\n")]);
        Open(window, BlazorModesApp.Apples);
        Ui.WaitFor(() => Findings(window, page).Count == 0, () => $"the page to have its service once it is registered ({Told(window, page)})", TimeSpan.FromMinutes(1));
    }

    private void The_row_above_a_component_says_where_it_runs_and_goes_to_what_sets_it(MainWindow window)
    {
        OpenDocument page = Open(window, BlazorModesApp.Apples);
        RowSays(page, AssistWords.ComponentSetHere(AssistWords.ComponentInBrowser));
        // Shown by two pages alike, and by what it shows itself.
        RowSays(Open(window, BlazorModesApp.Branch), AssistWords.ComponentOnServer);
        OpenDocument shown = Open(window, BlazorModesApp.Crate);
        RowSays(shown, AssistWords.ComponentSetBy(AssistWords.ComponentInBrowser, Words.Verbatim("Apples.razor")));
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.Click(editor, editor.RowAbovePoint(0, 0, 0)!.Value);
        Ui.WaitFor(() => window.EditorArea.Active == page && page.Text.Snapshot.GetLineText(window.EditorArea.CodeEditor.CaretPosition.Line).StartsWith("@rendermode", StringComparison.Ordinal),
            () => $"a press on the row to go to the mode that sets it, where {window.EditorArea.Active?.Name} is shown");
        Open(window, BlazorModesApp.Crate);
        Ui.RightClick(editor, editor.RowAbovePoint(0, 0, 0));
        Ui.Choose(window.OpenContextMenu, Passenger.App.ToolWindows.ListMenus.GoToSource.Shown);
        Ui.WaitFor(() => window.EditorArea.Active == page, () => $"the row's menu to go to the mode that sets it, where {window.EditorArea.Active?.Name} is shown");
    }

    private void The_browsers_project_is_told_apart_and_offered_what_works_there(MainWindow window)
    {
        window.ExplorerView.Reveal(app.PathOf("Orchard.Client/Orchard.Client.csproj"));
        Ui.Settle();
        ExplorerNode client = window.ExplorerView.Tree.Rows.First(r => r.Kind == NodeKind.Project && r.Name == "Orchard.Client");
        Assert.True(client.ProjectKind == ProjectKind.BlazorClient && client.Detail?.Shown == ExplorerWords.InBrowser(Words.Verbatim(TestProjects.Framework)).Shown,
            $"The project that runs in the browser reads as {client.ProjectKind}, {client.Detail}");
        Ui.ClickRow(window, client);
        Ui.Run(window, AppActions.NewItem);
        Ui.WaitFor(() => window.OwnedWindows.OfType<NewItemDialog>().Any(d => d.IsVisible), "New Item to open");
        NewItemDialog dialog = window.OwnedWindows.OfType<NewItemDialog>().Single(d => d.IsVisible);
        Ui.WaitFor(() => dialog.TemplatesRead.IsCompleted, "dotnet new's templates to be read", TimeSpan.FromMinutes(3));
        Assert.True(dialog.Chosen?.ShortName == "razorcomponent" && dialog.Options.Editor("rendermode") is ComboBox { ItemCount: 3 }, $"A client's New Item opens on {dialog.Chosen?.Name}, not a component of the browser's two modes or none");
        dialog.Query = "razor page";
        Ui.Settle();
        Assert.Equal((TemplateWords.NeedsServer.Shown, false), (dialog.Problem, dialog.CreateButton.IsEnabled));
        dialog.Cancel();
        Ui.Settle();
    }

    private void A_parameter_a_component_lacks_is_told_with_the_one_meant(MainWindow window)
    {
        OpenDocument page = Open(window, BlazorModesApp.Strange);
        Marker lacks = Marked(window, page, AssistWords.ParameterUnknown(component: Words.Code("Plate"), name: Words.Code("Titel")));
        Assert.Equal("Titel", page.Text.Snapshot.GetText(lacks.Range.Start, lacks.Range.Length));
        Fix(window, lacks, AssistWords.ParameterMeant(Words.Code("Title")));
        Ui.WaitFor(() => Findings(window, page).Count == 0, () => $"the parameter meant to be taken ({Told(window, page)})\n{page.Text.Snapshot}", TimeSpan.FromMinutes(1));

        // Only what the component takes and the tag lacks is offered where another name would go.
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = SelectionSet.Single(page.Text.Snapshot.ToString().IndexOf(" />", StringComparison.Ordinal));
        window.KeyTextInput(" ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Depth"), () => $"the parameter left among [{string.Join(", ", window.Assist.CompletionLabels)}]", TimeSpan.FromMinutes(1));
        Assert.True(!window.Assist.CompletionLabels.Contains("class") && !window.Assist.CompletionLabels.Contains("Title"),
            $"A component's list offers what it would refuse, or has already: {string.Join(", ", window.Assist.CompletionLabels)}");
        Ui.Press(window, "ESCAPE");
    }

    private void A_form_a_static_page_cannot_receive_is_given_a_name(MainWindow window)
    {
        OpenDocument page = Open(window, BlazorModesApp.Sending);
        Fix(window, Marked(window, page, AssistWords.FormNameless(Words.Code("FormName"))), AssistWords.FormNameAdded(Words.Code("FormName")));
        Ui.WaitFor(() => Findings(window, page).Count == 1, () => $"the form named, and the plain one left ({Told(window, page)})\n{page.Text.Snapshot}", TimeSpan.FromMinutes(1));
        Fix(window, Marked(window, page, AssistWords.FormNameless(Words.Code("@formname"))), AssistWords.FormNameAdded(Words.Code("@formname")));
        Ui.WaitFor(() => Findings(window, page).Count == 0, () => $"both forms to have names ({Told(window, page)})\n{page.Text.Snapshot}", TimeSpan.FromMinutes(1));
        string text = page.Text.Snapshot.ToString();
        Assert.True(text.Contains("<EditForm FormName=\"sending\" Model", StringComparison.Ordinal) && text.Contains("<form @formname=\"sending-2\" method", StringComparison.Ordinal), $"Each form takes a name of its own from the page's:\n{text}");

        OpenDocument twice = Open(window, BlazorModesApp.Twice);
        Marker shared = Marked(window, twice, AssistWords.FormNameShared(Words.Code("both")));
        Assert.Equal(2, Findings(window, twice).Count);
        Fix(window, shared, AssistWords.FormNameChanged(Words.Code("both-2")));
        Ui.WaitFor(() => Findings(window, twice).Count == 0, () => $"two forms of two names ({Told(window, twice)})\n{twice.Text.Snapshot}", TimeSpan.FromMinutes(1));
    }

    private void A_component_of_markup_alone_names_no_member_in_its_outline(MainWindow window)
    {
        Assert.Equal(["open"], Named(BlazorModesApp.Branch));
        Assert.Empty(Named(BlazorModesApp.Twig));

        string[] Named(string file) => [.. Ui.Await(window.CSharpService!.For(Open(window, file))!.Lsp!.OutlineAsync(), $"{file}'s outline").Select(s => s.Name.Split(' ')[0])];
    }

    private void Nothing_is_said_of_a_component_set_some_way_nobody_can_read(MainWindow window)
    {
        foreach (string file in BlazorModesApp.Working)
        {
            OpenDocument document = Open(window, file);
            Ui.WaitFor(() => window.CSharpService?.For(document)?.Diagnostics is not null && !document.IsChecking, () => $"{file} to be checked", TimeSpan.FromMinutes(1));
            Assert.True(file != BlazorModesApp.Within || document.Decorations.RowsAbove.All(static r => r.Offset > 0), $"the row above {file} says where it runs, which the page around it has refused");
            Assert.True(Findings(window, document).Count == 0, $"{file} works as it is, and is told: {Told(window, document)}");
        }
    }

    private OpenDocument Open(MainWindow window, string file)
    {
        window.OpenFile(app.PathOf(file));
        Ui.Settle();
        return window.EditorArea.Active!;
    }

    private static IReadOnlyList<Passenger.Lsp.Diagnostic> Findings(MainWindow window, OpenDocument document) =>
        [.. (window.CSharpService?.For(document)?.Diagnostics ?? []).Where(d => d.Source == CSharpDocument.BlazorDiagnosticSource)];

    private static string Told(MainWindow window, OpenDocument document) => string.Join(" | ", Findings(window, document).Select(d => d.Message));

    private static Marker Marked(MainWindow window, OpenDocument document, Words said)
    {
        Ui.WaitFor(() => document.Markers.Any(m => m.Message == said.English),
            () => $"'{said.English}' among [{string.Join(" | ", document.Markers.Select(m => m.Message))}] ({window.Status})", TimeSpan.FromMinutes(3));
        return document.Markers.First(m => m.Message == said.English);
    }

    /// <summary>The fix of a mark, the first Show Fixes lists there with the light bulb lit, chosen.</summary>
    private static void Fix(MainWindow window, Marker mark, Words title)
    {
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(mark.Range.Start);
        Ui.ShowFixes(window);
        Ui.WaitFor(() => window.Assist.Offered.FirstOrDefault() == title.Shown, () => $"'{title.Shown}' first among [{string.Join(", ", window.Assist.Offered)}], as the answer to the mark there");
        Ui.Press(window, "ENTER");
    }

    private static void RowSays(OpenDocument document, Words said) =>
        Ui.WaitFor(() => document.Decorations.RowsAbove is [{ Offset: 0, Words: [{ Text: var text }] }, ..] && text == said.Shown,
            () => $"the row above {document.Name} to say '{said.Shown}', where it says {string.Join(", ", document.Decorations.RowsAbove.SelectMany(r => r.Words).Select(w => w.Text))}", TimeSpan.FromMinutes(1));
}

/// <summary>The Blazor Web App <see cref="BlazorModesTests"/> opens: the SDK's template with automatic interactivity a page at a
/// time, its mistakes and its working oddities written into it, restored once.</summary>
public sealed class BlazorModesApp : IAsyncLifetime
{
    public const string Baskets = "Orchard/Components/Pages/Baskets.razor";
    public const string Picking = "Orchard/Components/Pages/Picking.razor";
    public const string Apples = "Orchard.Client/Pages/Apples.razor";
    /// <summary>One given the browser's mode within a page that runs whole on the server, where nobody runs it in the browser.</summary>
    public const string Within = "Orchard.Client/Within.razor";
    public const string Season = "Orchard/Components/Layout/Season.razor";
    public const string Strange = "Orchard/Components/Pages/Strange.razor";
    public const string Sending = "Orchard/Components/Pages/Sending.razor";
    public const string Twice = "Orchard/Components/Pages/Twice.razor";
    public const string Twig = "Orchard/Components/Twig.razor";
    public const string Branch = "Orchard/Components/Branch.razor";
    public const string Crate = "Orchard.Client/Crate.razor";

    /// <summary>Files nothing is wrong with, or nobody can be sure of.</summary>
    public static readonly IReadOnlyList<string> Working =
    [
        "Orchard/Components/Pages/Ways.razor", "Orchard/Components/Dynamic.razor", "Orchard/Components/Fielded.razor", "Orchard/Components/Pages/Whole.razor",
        "Orchard/Components/Layout/MainLayout.razor", "Orchard.Client/Pages/Counter.razor", "Orchard.Client/Pages/Clocks.razor", Within, "Orchard/Components/Pages/Dishes.razor",
        "Orchard/Components/Pages/Quiet.razor", "Orchard/Components/Pages/Either.razor",
    ];

    public string Folder { get; private set; } = string.Empty;

    public string PathOf(string file) => Path.Combine(Folder, Path.Combine(file.Split('/')));

    public async ValueTask InitializeAsync()
    {
        string folder = PathNames.Canonical(TestFolders.Unowned("blazor-modes-"));
        await TestFolders.PrepareAsync(async () =>
        {
            ChildResult made = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(
                ["new", "blazor", "--output", folder, "--name", "Orchard", "--framework", TestProjects.Framework, "--interactivity", "Auto", "--no-https", "--no-restore"]), limit: TimeSpan.FromMinutes(3).Scaled());
            Assert.True(made.Succeeded, $"dotnet new blazor did not make the test's app (exit code {made.ExitCode}):\n{made.Output}{made.Error}");
            foreach ((string file, string text) in Files)
            {
                TestFolders.Write(folder, file, text);
            }
            TestFolders.Write(folder, "nuget.config", "<configuration>\n  <packageSources><clear /><add key=\"local\" value=\"feed\" /></packageSources>\n</configuration>\n");
            Directory.CreateDirectory(Path.Combine(folder, "feed"));
            await Restore.RunAsync(Path.Combine(folder, "Orchard", "Orchard.csproj"));
            Folder = folder;
        }, folder);
    }

    public ValueTask DisposeAsync()
    {
        if (Folder.Length > 0)
        {
            TestFolders.Delete(Folder);
        }
        return ValueTask.CompletedTask;
    }

    private static readonly (string File, string Text)[] Files =
    [
        (Baskets, "@page \"/baskets\"\n\n<p>@weight kg</p>\n<button @onclick=\"Weigh\">Weigh</button>\n\n@code {\n    private int weight;\n\n    private void Weigh() => weight++;\n}\n"),
        (Picking, "@page \"/picking\"\n\n<PickButton @rendermode=\"InteractiveWebAssembly\" />\n"),
        ("Orchard/Components/PickButton.razor", "<button @onclick=\"() => picked++\">Picked @picked</button>\n\n@code {\n    private int picked;\n}\n"),
        ("Orchard/Components/PickButton.razor.css", "button {\n    color: green;\n}\n"),
        ("Orchard/Components/_Imports.razor", "@using Microsoft.AspNetCore.Components.Forms\n@using Microsoft.AspNetCore.Components.Routing\n@using Microsoft.AspNetCore.Components.Web\n"
            + "@using static Microsoft.AspNetCore.Components.Web.RenderMode\n@using Orchard\n@using Orchard.Client\n@using Orchard.Components\n@using Orchard.Components.Layout\n"),
        (Apples, "@page \"/apples\"\n@rendermode InteractiveWebAssembly\n@inject IHarvest Harvest\n\n<p>@Harvest.Apples apples</p>\n<Crate />\n"),
        (Crate, "<button @onclick=\"() => full = !full\">@full</button>\n\n@code {\n    private bool full;\n}\n"),
        ("Orchard.Client/Harvest.cs", "namespace Orchard.Client;\n\npublic interface IHarvest\n{\n    int Apples { get; }\n}\n\npublic sealed class Harvest : IHarvest\n{\n    public int Apples => 3;\n}\n\n"
            + "public interface IClock;\n\npublic sealed class Clock : IClock;\n\npublic interface IMaybe;\n\npublic static class Services\n{\n"
            + "    public static IServiceCollection AddClocks(this IServiceCollection services) => services.AddSingleton<IClock, Clock>();\n}\n"),
        ("Orchard.Client/Program.cs", "using Microsoft.AspNetCore.Components.WebAssembly.Hosting;\nusing Orchard.Client;\n\nvar builder = WebAssemblyHostBuilder.CreateDefault(args);\nbuilder.Services.AddClocks();\n\nawait builder.Build().RunAsync();\n"),
        // Registered through a method of its own, asked for as one that may be missing, or all there are.
        ("Orchard.Client/Pages/Clocks.razor", "@page \"/clocks\"\n@rendermode InteractiveAuto\n@inject IClock Clock\n@inject IEnumerable<IMaybe> All\n\n<p>@Clock @All.Count()</p>\n"),
        (Within, "@rendermode InteractiveWebAssembly\n@inject IMaybe Maybe\n\n<p>@Maybe</p>\n"),
        ("Orchard/Components/Pages/Serving.razor", "@page \"/serving\"\n@rendermode InteractiveServer\n\n<Within />\n<Branch />\n"),
        ("Orchard/Components/Pages/Pruning.razor", "@page \"/pruning\"\n@rendermode InteractiveServer\n\n<Branch />\n"),
        ("Orchard/Components/Pages/Laid.razor", "@page \"/laid\"\n@layout RowsLayout\n\n<p>Laid</p>\n"),
        ("Orchard/Components/Layout/RowsLayout.razor", "@inherits LayoutComponentBase\n\n<Season />\n@Body\n"),
        (Season, "<button @onclick=\"() => { }\">Season</button>\n"),
        (Branch, "<button @onclick=\"() => open = !open\">Branch</button>\n@if (open)\n{\n    <Twig />\n}\n\n@code {\n    private bool open;\n}\n"),
        ("Orchard/PlateBase.cs", "using Microsoft.AspNetCore.Components;\n\nnamespace Orchard;\n\npublic class PlateBase : ComponentBase\n{\n    [Parameter]\n    public int Depth { get; set; }\n}\n"),
        ("Orchard/Components/Plate.razor", "@inherits PlateBase\n\n<p>@Title @Depth</p>\n\n@code {\n    [Parameter]\n    public string? Title { get; set; }\n}\n"),
        ("Orchard/Components/Bowl.razor", "<p @attributes=\"Others\">Bowl</p>\n\n@code {\n    [Parameter(CaptureUnmatchedValues = true)]\n    public Dictionary<string, object>? Others { get; set; }\n}\n"),
        ("Orchard/Components/Jug.razor", "<p>Jug</p>\n\n@code {\n    public override Task SetParametersAsync(ParameterView parameters) => base.SetParametersAsync(ParameterView.Empty);\n}\n"),
        (Strange, "@page \"/strange\"\n\n<Plate Titel=\"Soup\" />\n"),
        // A parameter of a base class, one with C# and a '>' in it, a class that takes any, one that sets its own and Blazor's.
        ("Orchard/Components/Pages/Dishes.razor", "@page \"/dishes\"\n\n@* <Plate Titel=\"no\" /> *@\n<Plate Title=\"@($\"a > {1}\")\" Depth=\"2\" />\n<Bowl class=\"wide\" anything=\"1\" />\n<Jug Extra=\"1\" />\n"
            + "<NavLink class=\"nav\" href=\"/\">Home</NavLink>\n"),
        (Sending, "@page \"/sending\"\n\n<EditForm Model=\"this\" OnValidSubmit=\"Save\"><button>Save</button></EditForm>\n<form method=\"post\" @onsubmit=\"Save\"><AntiforgeryToken /></form>\n\n"
            + "@code {\n    private void Save()\n    {\n    }\n}\n"),
        (Twice, "@page \"/twice\"\n\n<EditForm Model=\"this\" OnSubmit=\"Save\" FormName=\"both\"></EditForm>\n<EditForm Model=\"this\" OnSubmit=\"Save\" FormName=\"both\"></EditForm>\n\n"
            + "@code {\n    private void Save()\n    {\n    }\n}\n"),
        // Forms that need no name, or have one: on an interactive page, sent elsewhere, got, or one of two shown at a time.
        ("Orchard/Components/Pages/Quiet.razor", "@page \"/quiet\"\n@rendermode InteractiveServer\n\n<EditForm Model=\"this\" OnValidSubmit=\"Save\"></EditForm>\n\n@code {\n    private void Save()\n    {\n    }\n}\n"),
        ("Orchard/Components/Pages/Either.razor", "@page \"/either\"\n\n@if (first)\n{\n    <EditForm Model=\"this\" OnSubmit=\"Save\" FormName=\"one\"></EditForm>\n}\nelse\n{\n"
            + "    <EditForm Model=\"this\" OnSubmit=\"Save\" FormName=\"one\"></EditForm>\n}\n<form method=\"post\" action=\"/elsewhere\"><button>Go</button></form>\n<form method=\"get\"><input name=\"q\" /></form>\n"
            + "<EditForm Model=\"this\" OnValidSubmit=\"Save\" @attributes=\"given\"></EditForm>\n\n@code {\n    private bool first = true;\n    private readonly Dictionary<string, object> given = [];\n\n"
            + "    private void Save()\n    {\n    }\n}\n"),
        (Twig, "<Branch />\n"),
        // A form a static page posts, a script's own handler, a mode a field holds and a component named by its type.
        ("Orchard/Components/Pages/Ways.razor", "@page \"/ways\"\n\n<Fielded @rendermode=\"mode\" />\n<DynamicComponent Type=\"typeof(Dynamic)\" />\n"
            + "<form method=\"post\" @onsubmit=\"Save\" @formname=\"save\"><AntiforgeryToken /><button>Save</button></form>\n<button onclick=\"alert('hi')\">Script</button>\n\n"
            + "@code {\n    private static readonly IComponentRenderMode mode = new InteractiveServerRenderMode();\n\n    private void Save()\n    {\n    }\n}\n"),
        ("Orchard/Components/Fielded.razor", "<button @onclick=\"() => { }\">Fielded</button>\n"),
        ("Orchard/Components/Dynamic.razor", "<button @onclick=\"() => { }\">Dynamic</button>\n"),
        ("Orchard/Components/Pages/Whole.razor", "@page \"/whole\"\n@attribute [Whole]\n\n<button @onclick=\"() => { }\">Whole</button>\n"),
        ("Orchard/WholeAttribute.cs", "using Microsoft.AspNetCore.Components;\nusing Microsoft.AspNetCore.Components.Web;\n\nnamespace Orchard;\n\npublic sealed class WholeAttribute : RenderModeAttribute\n{\n"
            + "    public override IComponentRenderMode Mode => RenderMode.InteractiveServer;\n}\n"),
    ];
}
