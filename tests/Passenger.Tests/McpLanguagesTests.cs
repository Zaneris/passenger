using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Agents using the code tools on every language Passenger serves, each answered by that language's own service:
/// Avalonia's and WPF's XAML through Passenger's own XAML (the galleries of XamlTests and WpfXamlTests, each in a folder
/// of the test's own, restored), the web languages through their servers with the project's own ESLint and Prettier
/// (skipped without a Node.js), a compose file and a Dockerfile through theirs, MSBuild files through Passenger's own
/// evaluation, and saying plainly what a language lacks. Its Passengers are processes of their own, so it runs beside the
/// window tests (<see cref="Beside"/>).</summary>
[Collection(Beside.Name)]
public sealed class McpLanguagesTests(McpLanguagesTests.Restored restored) : McpRig, IClassFixture<McpLanguagesTests.Restored>
{
    /// <summary>The user secrets of the Aspire test's AppHost, the run's own.</summary>
    private const string AspireSecretsId = "passenger-mcp-aspire-host";

    /// <summary>Avalonia and WPF XAML, deeply nested C# files and escaped project items through Passenger's own readers.</summary>
    [Fact]
    public Task An_agent_reads_navigates_and_renames_Avalonia_and_WPF_XAML_and_handles_deep_CSharp_files()
    {
        restored.Expect("mcpaxaml-", "mcpwxaml-");
        return Flow.ApartAllAsync(4, () => new McpLanguagesTests(restored),
            ("an agent is told a cs file nested past what passenger reads is left out while the rest of its project answers", t => t.An_agent_is_told_a_cs_file_nested_past_what_passenger_reads_is_left_out_while_the_rest_of_its_project_answers()),
            ("an agent reads navigates renames and refactors avalonia xaml through passengers own xaml and a library type decompiled once", t => t.An_agent_reads_navigates_renames_and_refactors_avalonia_xaml_through_passengers_own_xaml_and_a_library_type_decompiled_once()),
            ("an agent reads navigates renames and refactors wpf xaml through passengers own xaml", t => t.An_agent_reads_navigates_renames_and_refactors_wpf_xaml_through_passengers_own_xaml()),
            ("an item written escaped goes to the file it names", t => t.An_item_written_escaped_goes_to_the_file_it_names()));
    }

    /// <summary>Aspire resources, multi-targeted project frameworks, evaluated MSBuild files and config/Git hover cards.</summary>
    [Fact]
    public Task An_agent_reads_Aspire_resources_multi_targeted_frameworks_and_project_files()
    {
        restored.Expect("mcpaspire-", "mcppair-");
        return Flow.ApartAllAsync(4, () => new McpLanguagesTests(restored),
            ("an agent goes to sets and renames aspire resources as the window does", t => t.An_agent_goes_to_sets_and_renames_aspire_resources_as_the_window_does()),
            ("an agent chooses a multi targeted projects framework and workspace the preview and its build follow", t => t.An_agent_chooses_a_multi_targeted_projects_framework_and_workspace_the_preview_and_its_build_follow()),
            ("an agent reads a project files evaluated values and goes where each name is defined", t => t.An_agent_reads_a_project_files_evaluated_values_and_goes_where_each_name_is_defined()),
            ("an agent reads an editorconfig a gitattributes and a gitignore as their hover cards say", t => t.An_agent_reads_an_editorconfig_a_gitattributes_and_a_gitignore_as_their_hover_cards_say()));
    }

    /// <summary>Web routes, Razor components with configuration keys and Markdown outlines through Passenger's readers.</summary>
    [Fact]
    public Task An_agent_lists_routes_reads_Razor_and_configuration_keys_and_outlines_Markdown()
    {
        restored.Expect("mcproutes-", "mcp-blazor-");
        return Flow.ApartAllAsync(4, () => new McpLanguagesTests(restored),
            ("an agent lists a web apps routes read from its code", t => t.An_agent_lists_a_web_apps_routes_read_from_its_code()),
            ("an agent goes to a configuration keys value and names a razor component and its members by symbol", t => t.An_agent_goes_to_a_configuration_keys_value_and_names_a_razor_component_and_its_members_by_symbol()),
            ("an agents outline of a markdown file is its headings nested by level", t => t.An_agents_outline_of_a_markdown_file_is_its_headings_nested_by_level()));
    }

    /// <summary>An agent's web languages as one flow, every step needing Node.js and TypeScript's server, each in an
    /// instance of its own: the web languages read, navigated, renamed, fixed and formatted through their servers,
    /// ESLint and Prettier, TypeScript's refactorings made by its commands, a rename at an imported name, and
    /// diagnostics and ESLint fixes waiting for the checks of the text as it stands.</summary>
    [Fact]
    public async Task An_agent_works_the_web_languages_through_their_servers_TypeScripts_refactorings_ESLint_and_Prettier()
    {
        await WebLanguagesTests.SkipWithoutNodeAsync(typescript: true);
        await Flow.ApartAllAsync(2, () => new McpLanguagesTests(restored),
            ("an agent reads navigates renames fixes and formats the web languages through their servers eslint and prettier", t => t.An_agent_reads_navigates_renames_fixes_and_formats_the_web_languages_through_their_servers_eslint_and_prettier()),
            ("an agent applies typescripts refactorings which its server makes by commands of its own", t => t.An_agent_applies_typescripts_refactorings_which_its_server_makes_by_commands_of_its_own()),
            ("an agents typescript rename at an imported name renames it where it is declared and everywhere it is used", t => t.An_agents_typescript_rename_at_an_imported_name_renames_it_where_it_is_declared_and_everywhere_it_is_used()),
            ("an agents diagnostics and eslint fixes wait for the checks of the text as it stands", t => t.An_agents_diagnostics_and_eslint_fixes_wait_for_the_checks_of_the_text_as_it_stands()));
    }

    /// <summary>A C# file nested past what Passenger reads would end the C# language server, whose parser recurses past its
    /// stack: it is left out of its project and said to be, in the toolset an agent's first call of a fresh session reads
    /// once the server has loaded the project, an agent's call on it is refused saying why, and the rest of the project
    /// answers as ever. One 900 deep, past what a thread pool's stack holds, is the server's as any other.</summary>
    private async Task An_agent_is_told_a_cs_file_nested_past_what_passenger_reads_is_left_out_while_the_rest_of_its_project_answers()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-deep-cs-"));
        DeleteAtEnd(folder);
        TestFolders.Write(folder, "Deep.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Program.cs", "public static class Program\n{\n    public static int Twice(int value) => value * 2;\n\n"
            + "    public static void Main() => System.Console.WriteLine(Twice(21));\n}\n");
        TestFolders.Write(folder, "Deep.cs", Patterns("Deep", 2_000));
        TestFolders.Write(folder, "Deeper.cs", Patterns("Deeper", 900));
        await using McpClient client = await Start(["--mcp", folder]);
        JsonElement toolset = (await Call(client, McpTools.CodeProblems)).GetProperty("toolset");
        Assert.True(toolset.EnumerateArray().Any(f => f.GetProperty("message").GetString()!.StartsWith("Deep.cs is nested too deeply for the C# language server to read", StringComparison.Ordinal)),
            $"An agent's first folder-wide diagnostics did not wait for the language server's load to name the file it left out: {toolset}");
        Assert.Equal("Program.cs", Assert.Single((await Call(client, McpTools.CodeFindSymbol, new() { ["query"] = "Twice" })).EnumerateArray()).GetProperty("path").GetString());
        Assert.Equal("Deeper.cs", Assert.Single((await Call(client, McpTools.CodeFindSymbol, new() { ["query"] = "Deeper" })).EnumerateArray()).GetProperty("path").GetString());
        JsonElement note = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["path"] = "Deep.cs" })).EnumerateArray());
        Assert.Equal(("info", Passenger.App.CSharp.AssistWords.CSharpTooDeep.English, 3), (note.GetProperty("severity").GetString(), note.GetProperty("message").GetString(), note.GetProperty("line").GetInt32()));
        CallToolResult refused = await Result(client, McpTools.CodeSymbol, new() { ["path"] = "Deep.cs", ["line"] = 3, ["column"] = 24 });
        Assert.True(refused.IsError == true && Text(refused).Contains(Refusals.TooDeep("Deep.cs").English, StringComparison.Ordinal), $"code_symbol on a file too deep answered: {Text(refused)}");
        Assert.Equal("ready", (await Call(client, McpTools.IdeWorkspace)).GetProperty("languageServer").GetString());
    }

    /// <summary>The one file of a library's code among usages, which declares its symbol; null where there is none, or more.</summary>
    private static string? Declared(IReadOnlyList<(string Path, int Line, int Column, string Text)> used) =>
        used.Select(u => u.Path).Where(Passenger.Lsp.MetadataAsSource.Holds).Distinct(StringComparer.Ordinal).ToList() is [{ } only] ? only : null;

    /// <summary>A class whose one method's pattern nests <paramref name="deep"/> levels: 2 KB of the parser's stack each.</summary>
    private static string Patterns(string name, int deep) => $"public static class {name}\n{{\n    public static bool Is(object x) => x is "
        + string.Concat(Enumerable.Repeat("{ a: ", deep)) + "1" + string.Concat(Enumerable.Repeat(" }", deep)) + ";\n}\n";

    /// <summary>Avalonia's XAML, and a library type it names: with no language server, decompiled by Passenger once across
    /// sessions, another version's decompiled files unused for months pruned; with one, the server's code of it as from C#,
    /// and from the code-behind's C# too, on from a type that code names to that type's own decompiled file, with what it
    /// is, from the library's code, C# and XAML the gallery's own uses of it, its XAML among them, and from a call in that
    /// code on to what it calls, and a member's uses in it.</summary>
    private async Task An_agent_reads_navigates_renames_and_refactors_avalonia_xaml_through_passengers_own_xaml_and_a_library_type_decompiled_once()
    {
        string gallery = await Taken("mcpaxaml-");
        // Another version's decompiled files, which no session has used for two months.
        string stale = Path.Combine(OwnState, "MetadataAsSource", "Decompiled", "Avalonia.Controls", "0123456789abcdef");
        Directory.CreateDirectory(stale);
        File.WriteAllText(Path.Combine(stale, "Avalonia.Controls.StackPanel.cs"), "// Decompiled from a version long gone\n");
        Directory.SetLastWriteTimeUtc(stale, DateTime.UtcNow - TimeSpan.FromDays(60));
        string window = File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml"));
        string decompiled;
        await using (McpClient alone = await Start(["--mcp", gallery], languageServer: false))
        {
            decompiled = Assert.Single((await Call(alone, McpTools.CodeDefinition, At(window, "MainWindow.axaml", "<StackPan"))).EnumerateArray()).GetProperty("path").GetString()!;
        }
        Assert.EndsWith("Avalonia.Controls.StackPanel.cs", decompiled, StringComparison.Ordinal);
        Assert.False(Directory.Exists(stale), $"The decompiled files of a version unused for two months were kept: {stale}");
        DateTime written = File.GetLastWriteTimeUtc(decompiled);
        const string Starting = "using Avalonia;\n\nnamespace Gallery;\n\npublic static class Program\n{\n    public static void Main(string[] args) => AppBuilder.Configure<App>().StartWithClassicDesktopLifetime(args);\n}\n";
        File.WriteAllText(Path.Combine(gallery, "Program.cs"), Starting);

        McpClient client = await Start(["--mcp", gallery]);
        string panel = Assert.Single((await Call(client, McpTools.CodeDefinition, At(window, "MainWindow.axaml", "<StackPan"))).EnumerateArray()).GetProperty("path").GetString()!;
        Assert.True(panel.EndsWith($"{Path.DirectorySeparatorChar}StackPanel.cs", StringComparison.Ordinal) && !PathNames.IsUnder(panel, PathNames.Canonical(OwnState)),
            $"definition from XAML at a library type answered {panel}, not the language server's code of it, which it reads on from");
        JsonElement based = Assert.Single((await Call(client, McpTools.CodeDefinition, At(File.ReadAllText(panel), panel, "class StackPanel : Pan"))).EnumerateArray());
        Assert.True(based.GetProperty("path").GetString()!.EndsWith($"{Path.DirectorySeparatorChar}Panel.cs", StringComparison.Ordinal),
            $"definition of the type the StackPanel reached from XAML derives from answered {based.GetRawText()}, so an agent can't follow a library's code on from XAML");

        string library = Assert.Single((await Call(client, McpTools.CodeDefinition, At(File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml.cs")), "MainWindow.axaml.cs", " : Win")))
            .EnumerateArray()).GetProperty("path").GetString()!;
        Assert.EndsWith($"{Path.DirectorySeparatorChar}Window.cs", library, StringComparison.Ordinal);
        Dictionary<string, object?> derived = At(File.ReadAllText(library), library, "class Window : Win");
        JsonElement next = Assert.Single((await Call(client, McpTools.CodeDefinition, derived)).EnumerateArray());
        Assert.True(next.GetProperty("path").GetString()!.EndsWith($"{Path.DirectorySeparatorChar}WindowBase.cs", StringComparison.Ordinal)
            && next.GetProperty("text").GetString()!.Contains("class WindowBase", StringComparison.Ordinal),
            $"definition of the type the decompiled {library} derives from answered {next.GetRawText()}, so an agent can't follow a library's code on from it");
        string card = (await Call(client, McpTools.CodeSymbol, derived)).GetString()!;
        Assert.True(card.Contains("class Avalonia.Controls.WindowBase", StringComparison.Ordinal), $"code_symbol of the type the decompiled Window derives from answered: {card}");
        // A library type's usages list its XAML, declared in the file asked from, else where definition goes.
        Dictionary<string, object?>[] windowAt = [At(File.ReadAllText(library), library, "class Win"), At(File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml.cs")), "MainWindow.axaml.cs", " : Win")];
        foreach (Dictionary<string, object?> asked in windowAt)
        {
            JsonElement windowUses = await Call(client, McpTools.CodeUsages, asked);
            IReadOnlyList<(string Path, int Line, int Column, string Text)> used = Used(windowUses);
            Assert.True(windowUses.GetProperty("symbol").GetString() == "Window (class)" && used.Any(u => u.Path == "MainWindow.axaml.cs" && u.Line == 5)
                && used.Any(u => u.Path == "MainWindow.axaml" && u.Line == 1) && Declared(used) == library,
                $"usages of the decompiled Window from {asked["path"]} did not list the gallery's MainWindow deriving from it, its XAML's root and its declaration in {library}: {windowUses.GetRawText()}");
        }
        // From a call in the library's code as from the gallery's own: on to what it calls, and the uses of a member only it calls.
        string lifetime = Assert.Single((await Call(client, McpTools.CodeDefinition, At(Starting, "Program.cs", "StartWithClassicDesktopLif"))).EnumerateArray()).GetProperty("path").GetString()!;
        string lifetimeCode = File.ReadAllText(lifetime);
        JsonElement setUp = Assert.Single((await Call(client, McpTools.CodeDefinition, At(lifetimeCode, lifetime, "builder.SetupWithLif"))).EnumerateArray());
        Assert.True(setUp.GetProperty("path").GetString()!.EndsWith($"{Path.DirectorySeparatorChar}AppBuilder.cs", StringComparison.Ordinal)
            && setUp.GetProperty("text").GetString()!.Contains("SetupWithLifetime", StringComparison.Ordinal),
            $"definition of the call the decompiled {lifetime} makes of SetupWithLifetime answered {setUp.GetRawText()}, so an agent can't follow a library's code on from a call in it");
        int[] creating = [.. lifetimeCode.Split('\n').Select((text, i) => (Text: text, Line: i + 1)).Where(l => l.Text.Contains("CreateLifetime(", StringComparison.Ordinal)).Select(l => l.Line)];
        JsonElement created = await Call(client, McpTools.CodeUsages, At(lifetimeCode, lifetime, "= CreateLif"));
        Assert.True(Used(created).Where(u => u.Path == lifetime).Select(u => u.Line).Order().SequenceEqual(creating),
            $"usages of the library's own CreateLifetime from a call of it in {lifetime} did not list its declaration and each call there once, lines {string.Join(", ", creating)}: {created.GetRawText()}");
        JsonElement buttonUses = await Call(client, McpTools.CodeUsages, At(window, "MainWindow.axaml", "<Butt"));
        string button = Declared(Used(buttonUses)) ?? string.Empty;
        JsonElement goneTo = await Call(client, McpTools.CodeDefinition, At(window, "MainWindow.axaml", "<Butt"));
        Assert.True(Used(buttonUses).Any(u => u.Path == "MainWindow.axaml" && u.Line == 12) && goneTo.EnumerateArray().Any(d => d.GetProperty("path").GetString() == button),
            $"usages of the library's Button from XAML did not list the button and its declaration where definition goes, {goneTo.GetRawText()}: {buttonUses.GetRawText()}");
        buttonUses = await Call(client, McpTools.CodeUsages, At(File.ReadAllText(button), button, "class Butt"));
        Assert.True(Used(buttonUses).Any(u => u.Path == "MainWindow.axaml" && u.Line == 12) && Declared(Used(buttonUses)) == button,
            $"usages of the decompiled Button from its own code did not list the button its window's XAML names and its declaration in {button}: {buttonUses.GetRawText()}");

        string outline = (await Call(client, McpTools.CodeOutline, new() { ["path"] = "MainWindow.axaml" })).GetString()!;
        Assert.True(outline.StartsWith("Gallery.MainWindow: Window x:DataType=\"vm:MainViewModel\" (line 1)\n  StackPanel (line 10)\n", StringComparison.Ordinal)
            && outline.Contains("\n    Go: Button (line 12)", StringComparison.Ordinal), $"The window's outline is not its element tree as File Structure names it:\n{outline}");

        Assert.Equal("class Avalonia.Controls.Button : ContentControl", (await Call(client, McpTools.CodeSymbol, At(window, "MainWindow.axaml", "<Butt"))).GetString());
        JsonElement greeting = Assert.Single((await Call(client, McpTools.CodeDefinition, At(window, "MainWindow.axaml", "{Binding Gree"))).EnumerateArray());
        Assert.Equal((Path.Combine("ViewModels", "MainViewModel.cs"), 5), (greeting.GetProperty("path").GetString(), greeting.GetProperty("line").GetInt32()));
        Assert.Contains("public string Greeting", greeting.GetProperty("text").GetString(), StringComparison.Ordinal);
        JsonElement[] accents = [.. (await Call(client, McpTools.CodeDefinition, At(window, "MainWindow.axaml", "{StaticResource Acc"))).EnumerateArray()];
        Assert.Equal([(Path.Combine("Styles", "Palette.axaml"), 5), (Path.Combine("Styles", "Palette.axaml"), 9)],
            accents.Select(a => (a.GetProperty("path").GetString(), a.GetProperty("line").GetInt32())));

        string[] uses = [.. Used(await Call(client, McpTools.CodeUsages, At(window, "MainWindow.axaml", "Name=\"G"))).Select(u => $"{u.Path}:{u.Line}")];
        Assert.True(uses.Contains("MainWindow.axaml:12") && uses.Contains("MainWindow.axaml:13") && uses.Contains("MainWindow.axaml.cs:10"),
            $"The button's name was not found where its file and its code-behind use it: {string.Join(", ", uses)}");
        // A bound property and a handler have their XAML among their usages, which Safe Delete names before deleting either.
        string viewModel = Path.Combine("ViewModels", "MainViewModel.cs");
        Dictionary<string, object?> property = At(XamlTests.Gallery.MainViewModel, viewModel, "string Gree");
        Dictionary<string, object?>[] boundAt = [property, At(window, "MainWindow.axaml", "{Binding Gree")];
        foreach (Dictionary<string, object?> asked in boundAt)
        {
            string[] bound = [.. Used(await Call(client, McpTools.CodeUsages, asked)).Select(u => $"{u.Path}:{u.Line}")];
            Assert.True(bound.Contains("MainWindow.axaml:11") && bound.Contains($"{viewModel}:5"),
                $"The bound property's usages from {asked["path"]} are not its declaration and the binding: {string.Join(", ", bound)}");
        }
        // A named element's field in the code-behind goes to its name in the XAML, as Go to Declaration goes, not to the generated field.
        JsonElement field = Assert.Single((await Call(client, McpTools.CodeDefinition, At(XamlTests.Gallery.HandlingCodeBehind, "MainWindow.axaml.cs", "        G"))).EnumerateArray());
        Assert.Equal(("MainWindow.axaml", 12), (field.GetProperty("path").GetString(), field.GetProperty("line").GetInt32()));
        Dictionary<string, object?> handler = At(XamlTests.Gallery.HandlingCodeBehind, "MainWindow.axaml.cs", "void On");
        Assert.Contains("MainWindow.axaml:12", Used(await Call(client, McpTools.CodeUsages, handler)).Select(u => $"{u.Path}:{u.Line}"));
        JsonElement described = await Call(client, McpTools.CodeRefactor, new(property) { ["kind"] = "safe_delete", ["describe"] = true });
        Assert.Equal($"Safe Delete would take the property 'Greeting' out of {viewModel}, leaving 1 usage that would no longer compile",
            described.GetProperty("said").GetString());
        CallToolResult refused = await Result(client, McpTools.CodeRefactor, new(handler) { ["kind"] = "safe_delete" });
        Assert.True(refused.IsError == true && Text(refused).Contains("MainWindow.axaml:12: <Button Name=\"Go\" Content=\"Go\" Click=\"OnGo\"", StringComparison.Ordinal),
            $"Safe Delete of the handler did not refuse naming the XAML that uses it: {Text(refused)}");
        Assert.Contains("void OnGo", File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml.cs")), StringComparison.Ordinal);

        JsonElement missing = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["path"] = "MainWindow.axaml" })).EnumerateArray());
        Assert.Contains("'Subtitle'", missing.GetProperty("message").GetString(), StringComparison.Ordinal);
        Dictionary<string, object?> subtitle = At(window, "MainWindow.axaml", "{Binding Subt");
        Assert.Contains("Create property 'Subtitle' [quickfix]", Strings(await Call(client, McpTools.CodeFixes, subtitle)));
        await Call(client, McpTools.CodeApplyFix, new(subtitle) { ["title"] = "Create property 'Subtitle'" });
        Assert.Contains("public string? Subtitle { get; set; }", File.ReadAllText(Path.Combine(gallery, "ViewModels", "MainViewModel.cs")), StringComparison.Ordinal);
        // The view model written or edited, the window's XAML is read against it before its diagnostics answer.
        Assert.True(Problems(await Call(client, McpTools.CodeProblems, new() { ["path"] = "MainWindow.axaml" })) is [],
            "diagnostics at once after Create property still said the binding's property is missing");
        Dictionary<string, object?> renaming = new() { ["path"] = Path.Combine("ViewModels", "MainViewModel.cs"), ["oldText"] = "public string Greeting", ["newText"] = "public string Salutation" };
        await Call(client, McpTools.CodeEdit, renaming);
        string[] unbound = Problems(await Call(client, McpTools.CodeProblems, new() { ["path"] = "MainWindow.axaml" }));
        Assert.True(unbound is [{ } lacking] && lacking.Contains("'Greeting'", StringComparison.Ordinal),
            $"diagnostics at once after the view model's Greeting was renamed did not say the window binds a property it lacks: {string.Join(" | ", unbound)}");
        await Call(client, McpTools.CodeEdit, new(renaming) { ["oldText"] = renaming["newText"], ["newText"] = renaming["oldText"] });

        Dictionary<string, object?> margin = At(window, "MainWindow.axaml", "<StackPanel Margin=\"1");
        Assert.Equal(["Extract Resource… [refactor.extract], choices: MainWindow.axaml <Window.Resources>; App.axaml <Application.Resources>; Palette.axaml <ResourceDictionary>",
            "Extract Style… [refactor.extract], choices: MainWindow.axaml <Window.Styles>; App.axaml <Application.Styles>"], Strings(await Call(client, McpTools.CodeFixes, margin)));
        Assert.Equal("Extracted resource 'PanelMargin' to MainWindow.axaml <Window.Resources>", (await Call(client, McpTools.CodeApplyFix,
            new(margin) { ["title"] = "Extract Resource…", ["choice"] = "MainWindow.axaml <Window.Resources>", ["name"] = "PanelMargin" })).GetString());
        window = File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml"));
        Assert.True(window.Contains("<Thickness x:Key=\"PanelMargin\">12</Thickness>", StringComparison.Ordinal)
            && window.Contains("<StackPanel Margin=\"{StaticResource PanelMargin}\"", StringComparison.Ordinal), $"Extract Resource did not reach the file on disk:\n{window}");

        CallToolResult taken = await Result(client, McpTools.CodeRename, new(At(window, "MainWindow.axaml", "Name=\"G")) { ["newName"] = "OnGo" });
        Assert.True(taken.IsError == true && Text(taken).Contains("'OnGo' names a method of MainWindow already", StringComparison.Ordinal),
            $"Renaming the button to its handler's name answered: {Text(taken)}");
        string renamed = (await Call(client, McpTools.CodeRename, new(At(window, "MainWindow.axaml", "Name=\"G")) { ["newName"] = "Start" })).GetString()!;
        Assert.Equal("Renamed Go to Start in 2 files: MainWindow.axaml, MainWindow.axaml.cs", renamed);
        Assert.Contains("Start.Content = \"Start\";", File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml.cs")), StringComparison.Ordinal);
        Assert.Contains("{Binding #Start.Content}", File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml")), StringComparison.Ordinal);
        // The element's field renamed from the code-behind renames the element.
        string fromCode = (await Call(client, McpTools.CodeRename, new(At(File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml.cs")), "MainWindow.axaml.cs", "        Sta"))
            { ["newName"] = "Begin" })).GetString()!;
        Assert.True(fromCode == "Renamed in 2 files: MainWindow.axaml, MainWindow.axaml.cs", $"The field's rename from the code-behind, a moment after the element's, said: {fromCode}{Said()}");
        Assert.Contains("Begin.Content = \"Start\";", File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml.cs")), StringComparison.Ordinal);
        Assert.Contains("<Button Name=\"Begin\"", File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml")), StringComparison.Ordinal);
        // The element renamed at once from its XAML, the server yet to read what was just written there: its field's uses still follow.
        string atOnce = (await Call(client, McpTools.CodeRename, new(At(File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml")), "MainWindow.axaml", "Name=\"Beg")) { ["newName"] = "Go" })).GetString()!;
        Assert.True(atOnce == "Renamed Begin to Go in 2 files: MainWindow.axaml, MainWindow.axaml.cs" && File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml.cs")).Contains("Go.Content = \"Start\";", StringComparison.Ordinal),
            $"The element's rename a moment after the field's said {atOnce}, leaving the code-behind:\n{File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml.cs"))}");
        // A bound property renamed by its name takes the window's binding along.
        string followed = (await Call(client, McpTools.CodeRename, new() { ["symbol"] = "MainViewModel.Greeting", ["newName"] = "Salutation" })).GetString()!;
        Assert.True(followed.StartsWith("Renamed in 2 files: ", StringComparison.Ordinal)
            && followed["Renamed in 2 files: ".Length..].Split(", ").Order(StringComparer.Ordinal).SequenceEqual(new[] { viewModel, "MainWindow.axaml" }.Order(StringComparer.Ordinal)),
            $"The agent's rename of the bound property did not say it changed the view model and the window binding it: {followed}");
        Assert.Contains("Text=\"{Binding Salutation}\"", File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml")), StringComparison.Ordinal);
        Assert.Contains("public string Salutation", File.ReadAllText(Path.Combine(gallery, viewModel)), StringComparison.Ordinal);
        // Renamed from its binding, as from its declaration: the view model's property and the window's binding both.
        string fromXaml = (await Call(client, McpTools.CodeRename, new(At(File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml")), "MainWindow.axaml", "{Binding Salut"))
            { ["newName"] = "Greeting" })).GetString()!;
        Assert.True(fromXaml.StartsWith("Renamed in 2 files: ", StringComparison.Ordinal), $"The agent's rename from the binding answered: {fromXaml}");
        Assert.Contains("Text=\"{Binding Greeting}\"", File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml")), StringComparison.Ordinal);
        Assert.Contains("public string Greeting", File.ReadAllText(Path.Combine(gallery, viewModel)), StringComparison.Ordinal);
        await client.DisposeAsync();

        // Another session with no language server, as after a restart: the same version's file, not decompiled again.
        window = File.ReadAllText(Path.Combine(gallery, "MainWindow.axaml"));
        await using (McpClient again = await Start(["--mcp", gallery], languageServer: false))
        {
            string second = Assert.Single((await Call(again, McpTools.CodeDefinition, At(window, "MainWindow.axaml", "<StackPan"))).EnumerateArray()).GetProperty("path").GetString()!;
            Assert.True(decompiled == second, $"The second session decompiled the type again into another folder: {second}, the first's {decompiled}");
        }
        Assert.True(File.GetLastWriteTimeUtc(decompiled) == written, "The second session wrote the decompiled file again");
        Assert.Single(Directory.GetDirectories(Path.Combine(OwnState, "MetadataAsSource", "Decompiled", "Avalonia.Controls")));
    }

    /// <summary>Aspire's code help for an agent: a service's connection string to the AppHost line declaring the resource, an
    /// AppHost's parameter with no value marked and set through its fix with the value given as name (in the run's own user
    /// secrets, never said back), and a resource renamed in the AppHost and the service that reads it.</summary>
    private async Task An_agent_goes_to_sets_and_renames_aspire_resources_as_the_window_does()
    {
        string secrets = Path.Combine(TestRun.UserSecrets, AspireSecretsId, "secrets.json");
        string shop = await Taken("mcpaspire-");
        Directory.CreateDirectory(Path.GetDirectoryName(secrets)!);
        File.Delete(secrets);
        try
        {
            McpClient client = await Start(["--mcp", shop]);
            string api = File.ReadAllText(Path.Combine(shop, "Api", "Program.cs"));
            string host = File.ReadAllText(Path.Combine(shop, "Host", "Program.cs"));
            JsonElement declared = Assert.Single((await Call(client, McpTools.CodeDefinition, At(api, "Api/Program.cs", "GetConnectionString(\"conn"))).EnumerateArray());
            Assert.Equal((Path.Combine("Host", "Program.cs"), 4), (declared.GetProperty("path").GetString(), declared.GetProperty("line").GetInt32()));

            Assert.Contains((await Call(client, McpTools.CodeProblems, new() { ["path"] = "Host/Program.cs" })).EnumerateArray(),
                d => d.GetProperty("message").GetString()!.StartsWith("Parameter 'password' has no value", StringComparison.Ordinal));
            Dictionary<string, object?> password = At(host, "Host/Program.cs", "AddParameter(\"pass");
            const string fix = "Set password in the AppHost's user secrets…";
            Assert.Contains($"{fix} [quickfix]", Strings(await Call(client, McpTools.CodeFixes, password)));
            CallToolResult unvalued = await Result(client, McpTools.CodeApplyFix, new(password) { ["title"] = fix });
            Assert.True(unvalued.IsError == true && Text(unvalued).Contains("give it as name", StringComparison.Ordinal), $"The fix was made with no value: {Text(unvalued)}");
            string set = (await Call(client, McpTools.CodeApplyFix, new(password) { ["title"] = fix, ["name"] = "agent-secret" })).GetString()!;
            Assert.Equal("Set password in the AppHost's user secrets", set);
            Assert.Contains("\"Parameters:password\": \"agent-secret\"", File.ReadAllText(secrets), StringComparison.Ordinal);

            string renamed = (await Call(client, McpTools.CodeRename, new(At(api, "Api/Program.cs", "GetConnectionString(\"conn")) { ["newName"] = "store" })).GetString()!;
            Assert.StartsWith("Renamed connected to store in 2 files", renamed, StringComparison.Ordinal);
            Assert.Contains("builder.AddConnectionString(\"store\")", File.ReadAllText(Path.Combine(shop, "Host", "Program.cs")), StringComparison.Ordinal);
            Assert.Contains("GetConnectionString(\"store\")", File.ReadAllText(Path.Combine(shop, "Api", "Program.cs")), StringComparison.Ordinal);
            await client.DisposeAsync();
        }
        finally
        {
            File.Delete(secrets);
        }
    }

    private async Task An_agent_reads_navigates_renames_and_refactors_wpf_xaml_through_passengers_own_xaml()
    {
        string gallery = await Taken("mcpwxaml-");
        await using McpClient client = await Start(["--mcp", gallery]);
        string window = File.ReadAllText(Path.Combine(gallery, "MainWindow.xaml"));

        string outline = (await Call(client, McpTools.CodeOutline, new() { ["path"] = "MainWindow.xaml" })).GetString()!;
        Assert.True(outline.StartsWith("Gallery.MainWindow: Window (line 1)\n  Window.Resources (line 10)\n    Button: Style (line 11)\n", StringComparison.Ordinal)
            && outline.Contains("\n    Go: Button (line 30)", StringComparison.Ordinal), $"The window's outline is not its element tree as File Structure names it:\n{outline}");
        Assert.Equal("class System.Windows.Controls.TextBlock : FrameworkElement",
            (await Call(client, McpTools.CodeSymbol, At(window, "MainWindow.xaml", "<StackPanel Margin=\"12\">\n        <TextBl"))).GetString());
        JsonElement accent = Assert.Single((await Call(client, McpTools.CodeDefinition, At(window, "MainWindow.xaml", "{StaticResource Acc"))).EnumerateArray());
        Assert.Equal((Path.Combine("Themes", "Brushes.xaml"), 4), (accent.GetProperty("path").GetString(), accent.GetProperty("line").GetInt32()));
        JsonElement library = Assert.Single((await Call(client, McpTools.CodeDefinition, At(window, "MainWindow.xaml", "<StackPanel Margin=\"12\">\n        <TextBl"))).EnumerateArray());
        string textBlock = library.GetProperty("path").GetString()!;
        Assert.True(textBlock.EndsWith($"{Path.DirectorySeparatorChar}TextBlock.cs", StringComparison.Ordinal) && !PathNames.IsUnder(textBlock, PathNames.Canonical(OwnState)),
            $"definition from WPF's XAML at a library type answered {textBlock}, not the language server's code of it, which it reads on from");

        string[] keyed = [.. Used(await Call(client, McpTools.CodeUsages, At(window, "MainWindow.xaml", "{StaticResource Acc"))).Select(u => $"{u.Path}:{u.Line}")];
        Assert.True(keyed.Contains("App.xaml:12") && keyed.Contains("MainWindow.xaml:30") && keyed.Contains($"{Path.Combine("Themes", "Brushes.xaml")}:4"),
            $"The brush's key was not found where the project's XAML uses and defines it: {string.Join(", ", keyed)}");
        string[] named = [.. Used(await Call(client, McpTools.CodeUsages, At(window, "MainWindow.xaml", "x:Name=\"G"))).Select(u => u.Text)];
        Assert.True(named.Any(u => u.Contains("Go.Content = \"Start\";", StringComparison.Ordinal)) && named.Any(u => u.Contains("ElementName=Go", StringComparison.Ordinal)),
            $"The button's name was not found where its file and its code-behind use it: {string.Join(" | ", named)}");
        // A binding WPF resolves at run time is found where the XAML says its data context's type: here its d:DataContext.
        string[] bound = [.. Used(await Call(client, McpTools.CodeUsages, At(WpfXamlTests.Gallery.MainViewModel, Path.Combine("ViewModels", "MainViewModel.cs"), "string Gree")))
            .Select(u => $"{u.Path}:{u.Line}")];
        Assert.True(bound.Contains("MainWindow.xaml:29"), $"The property bound under the window's design-time data context was not found where it is bound: {string.Join(", ", bound)}");
        Assert.Contains("MainWindow.xaml:30", Used(await Call(client, McpTools.CodeUsages, At(WpfXamlTests.Gallery.CodeBehind, "MainWindow.xaml.cs", "void On"))).Select(u => $"{u.Path}:{u.Line}"));

        Dictionary<string, object?> margin = At(window, "MainWindow.xaml", "<StackPanel Margin=\"1");
        Assert.Contains("Extract Resource… [refactor.extract], choices: MainWindow.xaml <Window.Resources>; App.xaml <Application.Resources>; Brushes.xaml <ResourceDictionary>",
            Strings(await Call(client, McpTools.CodeFixes, margin)));
        CallToolResult nowhere = await Result(client, McpTools.CodeApplyFix, new(margin) { ["title"] = "Extract Resource…", ["choice"] = "Elsewhere" });
        Assert.True(nowhere.IsError == true && Text(nowhere).Contains("it can go in: MainWindow.xaml <Window.Resources>", StringComparison.Ordinal),
            $"Extract Resource to a place it does not offer answered: {Text(nowhere)}");
        Dictionary<string, object?> button = At(window, "MainWindow.xaml", "<Butt");
        Assert.Equal("Extracted 2 properties of Button (Content, Background) to style 'ButtonStyle' in MainWindow.xaml <Window.Resources>",
            (await Call(client, McpTools.CodeApplyFix, new(button) { ["title"] = "Extract Style…", ["choice"] = "MainWindow.xaml <Window.Resources>" })).GetString());
        Assert.Contains("<Style x:Key=\"ButtonStyle\" TargetType=\"Button\">", File.ReadAllText(Path.Combine(gallery, "MainWindow.xaml")), StringComparison.Ordinal);

        string renamed = (await Call(client, McpTools.CodeRename, new(At(File.ReadAllText(Path.Combine(gallery, "MainWindow.xaml")), "MainWindow.xaml", "x:Name=\"G")) { ["newName"] = "Start" })).GetString()!;
        Assert.Equal("Renamed Go to Start in 2 files: MainWindow.xaml, MainWindow.xaml.cs", renamed);
        Assert.Contains("Start.Content = \"Start\";", File.ReadAllText(Path.Combine(gallery, "MainWindow.xaml.cs")), StringComparison.Ordinal);
        Assert.Contains("ElementName=Start", File.ReadAllText(Path.Combine(gallery, "MainWindow.xaml")), StringComparison.Ordinal);
        // A property bound under the window's d:DataContext renamed by its name takes the binding along.
        string followed = (await Call(client, McpTools.CodeRename, new() { ["symbol"] = "MainViewModel.Greeting", ["newName"] = "Salutation" })).GetString()!;
        Assert.Contains("MainWindow.xaml", followed, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding Salutation}\"", File.ReadAllText(Path.Combine(gallery, "MainWindow.xaml")), StringComparison.Ordinal);
    }

    /// <summary>A script, a stylesheet and a package.json, with the project's own ESLint and Prettier (the tests' packages
    /// copied into its node_modules): each tool through the file's language server, ESLint's fix first among the actions,
    /// Prettier formatting what it covers, and JSON's Go to Declaration and Rename, which its server lacks, Passenger's own;
    /// its lack of usages said plainly.</summary>
    private async Task An_agent_reads_navigates_renames_fixes_and_formats_the_web_languages_through_their_servers_eslint_and_prettier()
    {
        await WebLanguagesTests.SkipWithoutNodeAsync(typescript: true);
        await EslintPrettierTests.Project.SkipWithoutNodeAsync();
        string web = Made("mcpweb-", made =>
        {
            CopyPackages(made);
            File.WriteAllText(Path.Combine(made, "package.json"), "{\n  \"name\": \"shop-client\",\n  \"version\": \"1.0.0\",\n  \"private\": true,\n  \"type\": \"module\",\n"
                + "  \"scripts\": {\n    \"build\": \"node src/app.js\",\n    \"all\": \"npm run build\"\n  },\n"
                + $"  \"devDependencies\": {{\n    \"eslint\": \"{EslintPrettierTests.Project.VersionOf("eslint")}\",\n    \"prettier\": \"{EslintPrettierTests.Project.VersionOf("prettier")}\"\n  }}\n}}\n");
            File.WriteAllText(Path.Combine(made, "eslint.config.js"), EslintPrettierTests.Project.Config);
            File.WriteAllText(Path.Combine(made, ".prettierrc"), "{ \"semi\": false, \"singleQuote\": true }\n");
            Directory.CreateDirectory(Path.Combine(made, "src"));
            File.WriteAllText(Path.Combine(made, "src", "app.js"), "function greet(name) {\n  return `Hello, ${name}`\n}\nlet total = greet('Ada')\nconsole.log(total)\n");
            File.WriteAllText(Path.Combine(made, "src", "format.js"), EslintPrettierTests.Project.Format);
            Directory.CreateDirectory(Path.Combine(made, "styles"));
            File.WriteAllText(Path.Combine(made, "styles", "site.css"), ":root {\n  --accent: #3574f0;\n}\n\n.cart {\n  color: var(--accent);\n}\n");
        });
        await using McpClient client = await Start(["--mcp", web], languageServer: false);
        string app = Path.Combine("src", "app.js");
        string script = File.ReadAllText(Path.Combine(web, app));

        string outline = (await Call(client, McpTools.CodeOutline, new() { ["path"] = app })).GetString()!;
        Assert.True(outline.Contains("greet (function, line 1)", StringComparison.Ordinal) && outline.Contains("total (variable, line 4)", StringComparison.Ordinal),
            $"The script's outline is not its server's:\n{outline}");
        Dictionary<string, object?> call = At(script, app, "let total = gre");
        Assert.Contains("function greet(name: any): string", (await Call(client, McpTools.CodeSymbol, call)).GetString(), StringComparison.Ordinal);
        JsonElement declared = Assert.Single((await Call(client, McpTools.CodeDefinition, call)).EnumerateArray());
        Assert.Equal((app, 1), (declared.GetProperty("path").GetString(), declared.GetProperty("line").GetInt32()));
        Assert.Equal([1, 4], Used(await Call(client, McpTools.CodeUsages, call)).Select(u => u.Line).Order());

        JsonElement problem = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["path"] = app })).EnumerateArray(),
            d => d.GetProperty("message").GetString()!.Contains("(prefer-const)", StringComparison.Ordinal));
        Assert.Equal(("error", 4), (problem.GetProperty("severity").GetString(), problem.GetProperty("line").GetInt32()));
        Dictionary<string, object?> let = At(script, app, "let t");
        string[] actions = Strings(await Call(client, McpTools.CodeFixes, let));
        Assert.True(actions.Length > 0 && actions[0].StartsWith("ESLint: Fix 'prefer-const'", StringComparison.Ordinal), $"ESLint's fix is not first among the line's actions: {string.Join(" | ", actions)}");
        Assert.Equal($"Applied 'ESLint: Fix 'prefer-const'' to {app}", (await Call(client, McpTools.CodeApplyFix, new(let) { ["title"] = "ESLint: Fix 'prefer-const'" })).GetString());
        Assert.Contains("const total = greet('Ada')", File.ReadAllText(Path.Combine(web, app)), StringComparison.Ordinal);

        string renamed = (await Call(client, McpTools.CodeRename, new(At(script, app, "function gre")) { ["newName"] = "welcome" })).GetString()!;
        Assert.Equal($"Renamed in 1 file: {app}", renamed);
        string written = File.ReadAllText(Path.Combine(web, app));
        Assert.True(written.Contains("function welcome(name)", StringComparison.Ordinal) && written.Contains("welcome('Ada')", StringComparison.Ordinal),
            $"The rename did not reach the script on disk:\n{written}");

        Assert.StartsWith("Prettier: formatted ", (await Call(client, McpTools.CodeRefactor, new() { ["kind"] = "reformat", ["path"] = Path.Combine("src", "format.js") })).GetProperty("said").GetString(), StringComparison.Ordinal);
        Assert.Equal("const label = { name: 'tea', price: 3 }\nconsole.log(label)\n", File.ReadAllText(Path.Combine(web, "src", "format.js")));

        string css = Path.Combine("styles", "site.css");
        string sheet = File.ReadAllText(Path.Combine(web, css));
        Assert.Equal(2, Assert.Single((await Call(client, McpTools.CodeDefinition, At(sheet, css, "var(--acc"))).EnumerateArray()).GetProperty("line").GetInt32());
        await Call(client, McpTools.CodeRename, new(At(sheet, css, "var(--acc")) { ["newName"] = "--brand" });
        Assert.Equal(":root {\n  --brand: #3574f0;\n}\n\n.cart {\n  color: var(--brand);\n}\n", File.ReadAllText(Path.Combine(web, css)));

        // The CSS server's card without its Baseline icon's image, whose data an agent cannot read.
        string color = (await Call(client, McpTools.CodeSymbol, At(sheet, css, ".cart {\n  col"))).GetString()!;
        Assert.True(color.Contains("color", StringComparison.Ordinal) && !color.Contains("data:", StringComparison.Ordinal) && !color.Contains("![", StringComparison.Ordinal),
            $"code_symbol on a CSS property gave an image's data as text:\n{color}");

        string manifest = File.ReadAllText(Path.Combine(web, "package.json"));
        Assert.Equal("Nothing is known about this position", (await Call(client, McpTools.CodeSymbol, At(manifest, "package.json", "\"bui"))).GetString());
        CallToolResult none = await Result(client, McpTools.CodeUsages, At(manifest, "package.json", "\"bui"));
        Assert.True(none.IsError == true && Text(none).Contains("JSON has no usages", StringComparison.Ordinal), $"usages in package.json answered: {Text(none)}");
        JsonElement package = Assert.Single((await Call(client, McpTools.CodeDefinition, At(manifest, "package.json", "\"esl"))).EnumerateArray());
        Assert.Equal(Path.Combine("node_modules", "eslint", "package.json"), package.GetProperty("path").GetString());
        Assert.Equal("Renamed build to compile in package.json, and in 1 script that runs it",
            (await Call(client, McpTools.CodeRename, new(At(manifest, "package.json", "\"bui")) { ["newName"] = "compile" })).GetString());
        manifest = File.ReadAllText(Path.Combine(web, "package.json"));
        Assert.True(manifest.Contains("\"compile\": \"node src/app.js\"", StringComparison.Ordinal) && manifest.Contains("\"all\": \"npm run compile\"", StringComparison.Ordinal),
            $"The script's rename did not reach package.json on disk:\n{manifest}");
    }

    /// <summary>TypeScript's refactorings, which its server makes by commands of its own that hand Passenger their edits: an
    /// agent extracts a call into a function, told the name it was given and where, and moves a class to a new file, which
    /// the file that used it then imports it from, every file written. Skipped without a Node.js.</summary>
    private async Task An_agent_applies_typescripts_refactorings_which_its_server_makes_by_commands_of_its_own()
    {
        await WebLanguagesTests.SkipWithoutNodeAsync(typescript: true);
        string web = Made("mcptsref-", made =>
        {
            Directory.CreateDirectory(Path.Combine(made, "src"));
            File.WriteAllText(Path.Combine(made, "tsconfig.json"), "{\n  \"compilerOptions\": { \"target\": \"ES2022\", \"module\": \"ES2022\", \"strict\": true },\n  \"include\": [\"src\"]\n}\n");
            File.WriteAllText(Path.Combine(made, "src", "shapes.ts"), Shapes);
            File.WriteAllText(Path.Combine(made, "src", "main.ts"), "import { Circle, total } from \"./shapes\";\n\nconst shapes = [new Circle(1), new Circle(2)];\nconsole.log(total(shapes));\n");
        });
        await using McpClient client = await Start(["--mcp", web], languageServer: false);
        string main = Path.Combine("src", "main.ts");
        string shapes = Path.Combine("src", "shapes.ts");
        string script = File.ReadAllText(Path.Combine(web, main));

        Dictionary<string, object?> call = At(script, main, "console.log(");
        Dictionary<string, object?> callEnd = At(script, main, "console.log(total(shapes)");
        string extracted = (await Call(client, McpTools.CodeApplyFix, new(call)
            { ["endLine"] = callEnd["line"], ["endColumn"] = callEnd["column"], ["title"] = "Extract to function in module scope" })).GetString()!;
        Assert.StartsWith($"Applied 'Extract to function in module scope' to {main}, naming what it made newFunction at {main}:4:", extracted, StringComparison.Ordinal);
        string written = File.ReadAllText(Path.Combine(web, main));
        Assert.True(written.Contains("console.log(newFunction());", StringComparison.Ordinal) && written.Contains("return total(shapes);", StringComparison.Ordinal),
            $"The call was not extracted into a function on disk:\n{written}");

        string moved = (await Call(client, McpTools.CodeApplyFix, new(At(Shapes, shapes, "export class Cir")) { ["title"] = "Move to a new file" })).GetString()!;
        string circle = Path.Combine("src", "Circle.ts");
        Assert.True(moved.StartsWith("Applied 'Move to a new file' to ", StringComparison.Ordinal) && moved.EndsWith($", making {circle}", StringComparison.Ordinal),
            $"Move to a new file answered: {moved}");
        Assert.Contains("export class Circle implements Shape", File.ReadAllText(Path.Combine(web, circle)), StringComparison.Ordinal);
        Assert.DoesNotContain("class Circle", File.ReadAllText(Path.Combine(web, shapes)), StringComparison.Ordinal);
        Assert.Contains("from \"./Circle\";", File.ReadAllText(Path.Combine(web, main)), StringComparison.Ordinal);
    }

    /// <summary>An agent's TypeScript rename at an imported name, and at a use of another, renames each where it is declared
    /// and everywhere it is used, every file written, never an alias in the importing file alone. Skipped without a Node.js.</summary>
    private async Task An_agents_typescript_rename_at_an_imported_name_renames_it_where_it_is_declared_and_everywhere_it_is_used()
    {
        await WebLanguagesTests.SkipWithoutNodeAsync(typescript: true);
        string web = Made("mcptsrename-", made =>
        {
            Directory.CreateDirectory(Path.Combine(made, "src"));
            File.WriteAllText(Path.Combine(made, "tsconfig.json"), "{\n  \"compilerOptions\": { \"target\": \"ES2022\", \"module\": \"ES2022\", \"strict\": true },\n  \"include\": [\"src\"]\n}\n");
            File.WriteAllText(Path.Combine(made, "src", "shapes.ts"), Shapes);
            File.WriteAllText(Path.Combine(made, "src", "main.ts"), "import { Circle, total } from \"./shapes\";\n\nconst shapes = [new Circle(1), new Circle(2)];\nconsole.log(total(shapes));\n");
        });
        await using McpClient client = await Start(["--mcp", web], languageServer: false);
        string main = Path.Combine("src", "main.ts");
        string shapes = Path.Combine("src", "shapes.ts");

        string imported = (await Call(client, McpTools.CodeRename, new(At(File.ReadAllText(Path.Combine(web, main)), main, "import { Circle, tot")) { ["newName"] = "sumOf" })).GetString()!;
        Assert.True(imported.StartsWith("Renamed in 2 files: ", StringComparison.Ordinal) && imported.Contains(shapes, StringComparison.Ordinal), $"The rename at the import answered: {imported}");
        Assert.Contains("export function sumOf(shapes: Shape[]): number", File.ReadAllText(Path.Combine(web, shapes)), StringComparison.Ordinal);
        string script = File.ReadAllText(Path.Combine(web, main));
        Assert.True(script.Contains("import { Circle, sumOf } from \"./shapes\";", StringComparison.Ordinal) && script.Contains("console.log(sumOf(shapes));", StringComparison.Ordinal),
            $"The importing file was not renamed with the function:\n{script}");

        await Call(client, McpTools.CodeRename, new(At(script, main, "new Cir")) { ["newName"] = "Round" });
        Assert.Contains("export class Round implements Shape", File.ReadAllText(Path.Combine(web, shapes)), StringComparison.Ordinal);
        script = File.ReadAllText(Path.Combine(web, main));
        Assert.True(script.Contains("import { Round, sumOf } from \"./shapes\";", StringComparison.Ordinal) && script.Contains("[new Round(1), new Round(2)]", StringComparison.Ordinal),
            $"The importing file was not renamed with the class:\n{script}");
    }

    /// <summary>The module of shapes McpLanguagesTests' TypeScript refactors and renames.</summary>
    private const string Shapes = "export interface Shape {\n  area(): number;\n}\n\nexport class Circle implements Shape {\n  constructor(public radius: number) {}\n"
        + "  area(): number {\n    return Math.PI * this.radius * this.radius;\n  }\n}\n\nexport function total(shapes: Shape[]): number {\n"
        + "  return shapes.reduce((sum, s) => sum + s.area(), 0);\n}\n";

    /// <summary>An agent's diagnostics and ESLint's fixes answer from the checks of the text as it stands: TypeScript's problem
    /// in a file just opened, then the edited text's own, ESLint's in its first call as its server starts, and ESLint's fix
    /// listed, then applied, each in a file let go since the call before (as a pause lets it go). Skipped without a Node.js.</summary>
    private async Task An_agents_diagnostics_and_eslint_fixes_wait_for_the_checks_of_the_text_as_it_stands()
    {
        await WebLanguagesTests.SkipWithoutNodeAsync(typescript: true);
        await EslintPrettierTests.Project.SkipWithoutNodeAsync();
        string web = Made("mcpchecks-", made =>
        {
            CopyPackages(made);
            File.WriteAllText(Path.Combine(made, "package.json"), EslintPrettierTests.Project.Package);
            File.WriteAllText(Path.Combine(made, "eslint.config.js"), EslintPrettierTests.Project.Config);
            Directory.CreateDirectory(Path.Combine(made, "src"));
            File.WriteAllText(Path.Combine(made, "src", "app.js"), "let total = 1\nconsole.log(total)\n");
            File.WriteAllText(Path.Combine(made, "src", "main.ts"), "const count: number = \"two\";\nconsole.log(count);\n");
        });
        await using McpClient client = await Start(["--mcp", web], languageServer: false);
        string app = Path.Combine("src", "app.js");
        string main = Path.Combine("src", "main.ts");

        string[] linted = Problems(await Call(client, McpTools.CodeProblems, new() { ["path"] = app }));
        Assert.True(linted.Any(p => p.Contains("(prefer-const)", StringComparison.Ordinal)), $"ESLint's first call, its server starting, missed its problem: {string.Join(" | ", linted)}");

        string[] opened = Problems(await Call(client, McpTools.CodeProblems, new() { ["path"] = main }));
        Assert.True(opened is ["1: TS2322: Type 'string' is not assignable to type 'number'."], $"diagnostics of a TypeScript file just opened: {string.Join(" | ", opened)}");
        await Call(client, McpTools.CodeEdit, new() { ["path"] = main, ["oldText"] = "const count: number = \"two\";", ["newText"] = "const count: number = 2;\nconst label: string = count;" });
        string[] edited = Problems(await Call(client, McpTools.CodeProblems, new() { ["path"] = main }));
        Assert.True(edited is ["2: TS2322: Type 'number' is not assignable to type 'string'."], $"diagnostics right after an edit did not answer the edited text: {string.Join(" | ", edited)}");

        Dictionary<string, object?> let = At(File.ReadAllText(Path.Combine(web, app)), app, "let t");
        string[] actions = Strings(await Call(client, McpTools.CodeFixes, let));
        Assert.True(actions.Contains("ESLint: Fix 'prefer-const' [quickfix]"), $"ESLint's fix was not listed in a file let go: {string.Join(" | ", actions)}");
        await Call(client, McpTools.CodeProblems, new() { ["path"] = main });
        Assert.Equal($"Applied 'ESLint: Fix 'prefer-const'' to {app}", (await Call(client, McpTools.CodeApplyFix, new(let) { ["title"] = "ESLint: Fix 'prefer-const'" })).GetString());
        Assert.StartsWith("const total = 1", File.ReadAllText(Path.Combine(web, app)), StringComparison.Ordinal);
    }

    /// <summary>A project whose property comes from its Directory.Build.props and whose target another names: what MSBuild's
    /// evaluation makes of each name, where each is defined (the SDK's own files among them, and a target below a lone
    /// '\r', which ends a line for MSBuild alone), the file's elements, the commands MSBuild files lack said plainly, and an
    /// XML file reformatted.</summary>
    private async Task An_agent_reads_a_project_files_evaluated_values_and_goes_where_each_name_is_defined()
    {
        string shop = Made("mcpmsbuild-", made =>
        {
            File.WriteAllText(Path.Combine(made, "Directory.Build.props"), "<Project>\n  <PropertyGroup>\n    <Company>Passenger</Company>\n  </PropertyGroup>\n</Project>\n");
            File.WriteAllText(Path.Combine(made, "Directory.Build.targets"), "<Project>\n  <!-- Pasted:\ra\rb -->\n  <Target Name=\"Bow\" />\n"
                + "  <Target Name=\"Curtsy\" DependsOnTargets=\"Bow\" />\n</Project>\n");
            File.WriteAllText(Path.Combine(made, "Shop.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
                + "    <Product>$(Company) Shop</Product>\n  </PropertyGroup>\n  <Target Name=\"Greet\" AfterTargets=\"Build\">\n    <Message Text=\"$(Product)\" />\n  </Target>\n"
                + "  <Target Name=\"Wave\" DependsOnTargets=\"Greet\" />\n</Project>\n");
        });
        // MSBuild files' help asks nothing of C#'s server.
        await using McpClient client = await Start(["--mcp", shop], languageServer: false);
        string project = File.ReadAllText(Path.Combine(shop, "Shop.csproj"));

        Dictionary<string, object?> company = At(project, "Shop.csproj", "$(Comp");
        // The hover card's lines end as the system's do (Windows' "\r\n").
        string said = (await Call(client, McpTools.CodeSymbol, company)).GetString()!.ReplaceLineEndings("\n");
        Assert.True(said.StartsWith("Company = Passenger\nMSBuild property, set in Directory.Build.props, line 3", StringComparison.Ordinal),
            $"code_symbol on a property did not say its evaluated value and where it was set: {said}");
        JsonElement set = Assert.Single((await Call(client, McpTools.CodeDefinition, company)).EnumerateArray());
        Assert.Equal(("Directory.Build.props", 3), (set.GetProperty("path").GetString(), set.GetProperty("line").GetInt32()));
        Assert.Equal("<Company>Passenger</Company>", set.GetProperty("text").GetString());
        JsonElement target = Assert.Single((await Call(client, McpTools.CodeDefinition, At(project, "Shop.csproj", "DependsOnTargets=\"Gre"))).EnumerateArray());
        Assert.Equal(("Shop.csproj", 6), (target.GetProperty("path").GetString(), target.GetProperty("line").GetInt32()));
        JsonElement bow = Assert.Single((await Call(client, McpTools.CodeDefinition,
            At(File.ReadAllText(Path.Combine(shop, "Directory.Build.targets")), "Directory.Build.targets", "DependsOnTargets=\"Bo"))).EnumerateArray());
        Assert.True((bow.GetProperty("path").GetString(), bow.GetProperty("line").GetInt32()) == ("Directory.Build.targets", 3),
            $"Go to Declaration of a target below a lone '\\r' led to another line: {bow}");
        string[] sdk = [.. (await Call(client, McpTools.CodeDefinition, At(project, "Shop.csproj", "Sdk=\"Microsoft.NE"))).EnumerateArray().Select(p => p.GetProperty("path").GetString()!)];
        Assert.True(sdk.Length > 0 && sdk.All(Path.IsPathRooted) && sdk.Any(p => p.EndsWith("Sdk.props", StringComparison.Ordinal)),
            $"The SDK's definition is not its own files: {string.Join(", ", sdk)}");

        string outline = (await Call(client, McpTools.CodeOutline, new() { ["path"] = "Shop.csproj" })).GetString()!;
        Assert.Equal($"Project Sdk=\"Microsoft.NET.Sdk\" (line 1)\n  PropertyGroup (line 2)\n    TargetFramework = {TestProjects.Framework} (property, line 3)\n"
            + "    Product = $(Company) Shop (property, line 4)\n  Target Name=\"Greet\" (target, line 6)\n    Message (task, line 7)\n  Target Name=\"Wave\" (target, line 9)", outline);

        foreach ((string tool, Dictionary<string, object?> arguments) in new (string, Dictionary<string, object?>)[]
        {
            (McpTools.CodeUsages, company),
            (McpTools.CodeRename, new(company) { ["newName"] = "Maker" }),
            (McpTools.CodeFixes, company),
        })
        {
            CallToolResult lacking = await Result(client, tool, arguments);
            Assert.True(lacking.IsError == true && Text(lacking).Contains("MSBuild files have no ", StringComparison.Ordinal)
                && Text(lacking).Contains("definition goes to where a property", StringComparison.Ordinal), $"{tool} on a project file answered: {Text(lacking)}");
        }

        // An XML file's lines laid out as Reformat Code lays them, a comment's lines as written, and saved.
        string spec = Path.Combine(shop, "Shop.nuspec");
        File.WriteAllText(spec, "<package>\n  <metadata>\n      <id>Shop</id>\n  <!-- Pasted:\ra\rb -->\n  </metadata>\n</package>\n");
        Assert.Equal("Reformatted", (await Call(client, McpTools.CodeRefactor, new() { ["kind"] = "reformat", ["path"] = "Shop.nuspec" })).GetProperty("said").GetString());
        Assert.Equal("<package>\n  <metadata>\n    <id>Shop</id>\n    <!-- Pasted:\ra\rb -->\n  </metadata>\n</package>\n", File.ReadAllText(spec));
    }

    /// <summary>A web app's routes, read from its code: the workspace with routes lists each route the Endpoints window does,
    /// at the same address, with its handler, parameters and place, and without them says nothing of routes.</summary>
    private async Task An_agent_lists_a_web_apps_routes_read_from_its_code()
    {
        string shop = await Taken("mcproutes-");
        await using McpClient client = await Start(["--mcp", shop]);

        Assert.False((await Call(client, McpTools.IdeWorkspace)).TryGetProperty("routes", out JsonElement unasked) && unasked.ValueKind != JsonValueKind.Null,
            "The workspace listed routes unasked");
        JsonElement routes = (await Call(client, McpTools.IdeWorkspace, new() { ["routes"] = true })).GetProperty("routes");
        string[] listed = [.. routes.EnumerateArray().Select(r => r.GetProperty("route").GetString()!)];
        string[] declared = [.. WebRoutesTests.Declared.Select(d => d.Title)];
        Assert.True(listed.Order(StringComparer.Ordinal).SequenceEqual(declared.Order(StringComparer.Ordinal)),
            $"The agent's routes are not those the Endpoints window lists: they lack {string.Join(", ", declared.Except(listed))} and add {string.Join(", ", listed.Except(declared))}, of {string.Join(", ", listed)}");
        JsonElement todo = routes.EnumerateArray().First(r => r.GetProperty("route").GetString() == "GET /api/todos/{id:int}");
        Assert.Equal(("Minimal API", "lambda", "Program.cs", 12), (todo.GetProperty("kind").GetString(), todo.GetProperty("handler").GetString(),
            todo.GetProperty("path").GetString(), todo.GetProperty("line").GetInt32()));
        Assert.Equal(["id:int (route)"], Strings(todo.GetProperty("parameters")));
        JsonElement order = routes.EnumerateArray().First(r => r.GetProperty("route").GetString() == "PUT /orders/{id:guid}");
        Assert.Equal(("Orders.Update", "Order"), (order.GetProperty("handler").GetString(), order.GetProperty("body").GetString()));
        // A service registered for the app is no body, and a nullable type says once that it may be left out.
        Assert.Equal(["id:guid (route)", "book: OrderBook (services)", "order: Order (body)", "note: string? (query)"], Strings(order.GetProperty("parameters")));
    }

    /// <summary>The tests' own npm packages (eslint and prettier) copied into a folder's node_modules.</summary>
    private static void CopyPackages(string made)
    {
        string packages = Path.Combine(AppContext.BaseDirectory, "node-packages", "node_modules");
        foreach (string file in Directory.EnumerateFiles(packages, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(made, "node_modules", Path.GetRelativePath(packages, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    /// <summary>An agent's outline of a Markdown file: its headings, nested by level, each with its line, read by Passenger
    /// with no server; a heading inside a fenced block is none.</summary>
    private async Task An_agents_outline_of_a_markdown_file_is_its_headings_nested_by_level()
    {
        string notes = Made("mcpmarkdown-", made => File.WriteAllText(Path.Combine(made, "NOTES.md"),
            "# Notes\n\nWhat they are.\n\n## Building\n\n```sh\n# not a heading\n```\n\n### On **macOS**\n\n## Running\n"));
        await using McpClient client = await Start(["--mcp", notes], languageServer: false);
        string outline = (await Call(client, McpTools.CodeOutline, new() { ["path"] = "NOTES.md" })).GetString()!;
        Assert.Equal("Notes (heading, line 1)\n  Building (heading, line 5)\n    On macOS (heading, line 11)\n  Running (heading, line 13)", outline);
    }

    /// <summary>A file's errors and warnings as diagnostics lists them, each as "line: message", its code before the
    /// message where it has one ("1: TS2322: Type…").</summary>
    private static string[] Problems(JsonElement found) =>
        [.. found.EnumerateArray().Select(d => $"{d.GetProperty("line").GetInt32()}: "
            + $"{(d.TryGetProperty("code", out JsonElement code) && code.ValueKind == JsonValueKind.String ? $"{code.GetString()}: " : string.Empty)}{d.GetProperty("message").GetString()}")];

    /// <summary>A folder of the test's own, written by <paramref name="write"/>, removed with the test.</summary>
    private string Made(string name, Action<string> write)
    {
        string made = PathNames.Canonical(TestFolders.Create(name));
        DeleteAtEnd(made);
        TestFolders.Prepare(() => write(made), made);
        return made;
    }

    /// <summary>A Blazor app's C#, as the window's code help reads it: a configuration key's read goes to where appsettings.json
    /// gives it and its card says the value, and a Razor component and a member of its <c>@code</c> are named by symbol as a
    /// C# type and its members are.</summary>
    private async Task An_agent_goes_to_a_configuration_keys_value_and_names_a_razor_component_and_its_members_by_symbol()
    {
        string shop = await Taken("mcp-blazor-");
        await using McpClient client = await Start(["--mcp", shop]);
        string program = File.ReadAllText(Path.Combine(shop, "Program.cs"));
        Assert.Contains("[\"Greeting:Text\"]", program, StringComparison.Ordinal);

        Dictionary<string, object?> key = At(program, "Program.cs", "[\"Greeting:Te");
        JsonElement given = Assert.Single((await Call(client, McpTools.CodeDefinition, key)).EnumerateArray());
        Assert.Equal(("appsettings.json", 4, "\"Text\": \"hi\""), (given.GetProperty("path").GetString(), given.GetProperty("line").GetInt32(), given.GetProperty("text").GetString()));
        string card = (await Call(client, McpTools.CodeSymbol, key)).GetString()!.ReplaceLineEndings("\n");
        Assert.True(card.Contains("System.String", StringComparison.Ordinal) && card.Contains("Greeting:Text:\nappsettings.json = hi", StringComparison.Ordinal),
            $"code_symbol on a configuration key's read did not say where its value is given, as the hover card does:\n{card}");

        string razor = Path.Combine("Components", "Salutation.razor");
        JsonElement member = Assert.Single((await Call(client, McpTools.CodeFindSymbol, new() { ["query"] = "Clicked", ["exact"] = true })).EnumerateArray());
        Assert.Equal((razor, 6, 18, "M:Shop.Components.Salutation.Clicked"),
            (member.GetProperty("path").GetString(), member.GetProperty("line").GetInt32(), member.GetProperty("column").GetInt32(), member.GetProperty("id").GetString()));
        JsonElement declared = Assert.Single((await Call(client, McpTools.CodeDefinition, new() { ["symbol"] = "Salutation.Clicked" })).EnumerateArray());
        Assert.Equal((razor, 6), (declared.GetProperty("path").GetString(), declared.GetProperty("line").GetInt32()));
        Assert.Equal([1, 6], Used(await Call(client, McpTools.CodeUsages, new() { ["symbol"] = "Salutation.Clicked" })).Select(u => u.Line).Order());
        string component = (await Call(client, McpTools.CodeSymbol, new() { ["symbol"] = "Salutation" })).GetString()!;
        Assert.StartsWith($"Salutation (class) at {razor}:1:1, T:Shop.Components.Salutation", component, StringComparison.Ordinal);
    }

    /// <summary>A multi-targeted project's framework chosen by an agent through Target Framework, as the XAML file's switcher
    /// chooses it: workspace names the first, then the one chosen; the XAML file's preview says it waits for that framework's
    /// build, and Build for XAML Preview builds that framework alone, the other's never built.</summary>
    private async Task An_agent_chooses_a_multi_targeted_projects_framework_and_workspace_the_preview_and_its_build_follow()
    {
        string pair = await Taken("mcppair-");
        string second = MultiTargetedXamlTests.Second;
        await using McpClient client = await Start(["--mcp", pair], languageServer: false);
        Assert.Equal(TestProjects.Framework, Chosen(await Call(client, McpTools.IdeWorkspace)));
        await Call(client, McpTools.IdeOpen, new() { ["path"] = "MainWindow.axaml" });
        await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.XamlPreview });

        string chose = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.TargetFramework, ["input"] = second }));
        Assert.StartsWith($"Pair's framework is {second}", chose, StringComparison.Ordinal);
        Assert.Equal(second, Chosen(await Call(client, McpTools.IdeWorkspace)));
        string waits = $"to preview its XAML for {second}";
        string tree = string.Empty;
        await Waiting.UntilAsync(async () => (tree = Text(await Call(client, McpTools.UiTree, new() { ["app"] = "ide" }))).Contains(waits, StringComparison.Ordinal),
            TimeSpan.FromSeconds(30), Cancel, TimeSpan.FromMilliseconds(200));
        Assert.True(tree.Contains(waits, StringComparison.Ordinal), $"The preview did not say it waits for {second}'s build once the agent chose it:\n{tree}");

        string built = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.BuildForPreview }));
        string bin = Path.Combine(pair, "bin", "Debug");
        Assert.True(File.Exists(Path.Combine(bin, second, "Pair.dll")), $"Build for XAML Preview did not build {second}, the framework chosen: {built}");
        Assert.False(File.Exists(Path.Combine(bin, TestProjects.Framework, "Pair.dll")), $"Build for XAML Preview built {TestProjects.Framework} too, which the preview never draws: {built}");
    }

    /// <summary>The framework workspace says is chosen for the folder's one project.</summary>
    private static string? Chosen(JsonElement workspace) =>
        Assert.Single(workspace.GetProperty("projects").EnumerateArray()).TryGetProperty("chosenFramework", out JsonElement chosen) ? chosen.GetString() : null;

    /// <summary>The test's own restored folder (<see cref="Restored"/>), removed with the test.</summary>
    private async Task<string> Taken(string name)
    {
        string taken = await restored.Take(name);
        DeleteAtEnd(taken);
        return taken;
    }

    /// <summary>The class's restored folders, restored lazily per kind on demand or pre-warmed in parallel via
    /// <see cref="Expect"/> so tests that use other languages never restore unused project kinds. Each test takes its
    /// own; those no test took go with the class.</summary>
    public sealed class Restored : IAsyncLifetime
    {
        private static readonly Dictionary<string, Func<string, Task>> Builders = new(StringComparer.Ordinal)
        {
            ["mcpaxaml-"] = Avalonia,
            ["mcpaspire-"] = Aspire,
            ["mcpwxaml-"] = Wpf,
            ["mcproutes-"] = Routes,
            ["mcppair-"] = Pair,
            ["mcp-blazor-"] = Blazor,
        };

        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Task<string>>> folders = new(StringComparer.Ordinal);
        private readonly HashSet<string> taken = new(StringComparer.Ordinal);

        public ValueTask InitializeAsync() => ValueTask.CompletedTask;

        /// <summary>Starts creating and restoring the named project kinds in parallel ahead of tests that will take them.</summary>
        public void Expect(params string[] kinds)
        {
            foreach (string kind in kinds)
            {
                _ = Start(kind);
            }
        }

        private Task<string> Start(string kind) =>
            folders.GetOrAdd(kind, static name => new Lazy<Task<string>>(
                () => Waiting.Apart(() => CreateAndRestoreAsync(name)),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;

        private static async Task<string> CreateAndRestoreAsync(string kind)
        {
            string folder = PathNames.Canonical(TestFolders.Unowned(kind));
            try
            {
                await Builders[kind](folder);
                await Restore.RunAsync(folder);
                return folder;
            }
            catch
            {
                TestFolders.Delete(folder);
                throw;
            }
        }

        public async Task<string> Take(string name)
        {
            string folder = await Start(name);
            lock (taken)
            {
                taken.Add(name);
            }
            return folder;
        }

        /// <summary>Once any started restores have ended, the folders no test took go; one that failed took its folder
        /// with it, and each test that took one failed saying why.</summary>
        public async ValueTask DisposeAsync()
        {
            foreach ((string kind, Lazy<Task<string>> entry) in folders)
            {
                if (!entry.IsValueCreated)
                {
                    continue;
                }
                Task<string> task = entry.Value;
                await Task.WhenAny(task);
                if (task.IsCompletedSuccessfully)
                {
                    string folder = await task;
                    bool wasTaken;
                    lock (taken)
                    {
                        wasTaken = taken.Contains(kind);
                    }
                    if (!wasTaken)
                    {
                        TestFolders.Delete(folder);
                    }
                }
            }
        }

        private static Task Avalonia(string made)
        {
            File.WriteAllText(Path.Combine(made, "Gallery.csproj"), AvaloniaApp.HeadlessProject());
            Directory.CreateDirectory(Path.Combine(made, "ViewModels"));
            Directory.CreateDirectory(Path.Combine(made, "Styles"));
            File.WriteAllText(Path.Combine(made, "ViewModels", "MainViewModel.cs"), XamlTests.Gallery.MainViewModel);
            File.WriteAllText(Path.Combine(made, "Styles", "Palette.axaml"), XamlTests.Gallery.Palette);
            File.WriteAllText(Path.Combine(made, "App.axaml"), XamlTests.Gallery.AppXaml);
            File.WriteAllText(Path.Combine(made, "App.axaml.cs"),
                "using Avalonia;\nusing Avalonia.Markup.Xaml;\n\nnamespace Gallery;\n\npublic partial class App : Application\n{\n    public override void Initialize() => AvaloniaXamlLoader.Load(this);\n}\n");
            File.WriteAllText(Path.Combine(made, "Program.cs"), "namespace Gallery;\n\npublic static class Program\n{\n    public static void Main()\n    {\n    }\n}\n");
            // The gallery's window, its button's Click handled, with a caption bound to a property its view model lacks.
            File.WriteAllText(Path.Combine(made, "MainWindow.axaml"), XamlTests.Gallery.Handled(XamlTests.Gallery.Window).Replace(
                "<TextBlock Text=\"{Binding #Go.Content}\" />", "<TextBlock Text=\"{Binding #Go.Content}\" />\n        <TextBlock Text=\"{Binding Subtitle}\" />", StringComparison.Ordinal));
            File.WriteAllText(Path.Combine(made, "MainWindow.axaml.cs"), XamlTests.Gallery.HandlingCodeBehind);
            return Task.CompletedTask;
        }

        private static Task Aspire(string made)
        {
            AspireCodeHelpTests.Project.WriteTo(made, AspireSecretsId);
            File.WriteAllText(Path.Combine(made, "Host", "Program.cs"), AspireCodeHelpTests.Project.Host.Replace("builder.Build().Run();",
                "var password = builder.AddParameter(\"password\", secret: true);\nbuilder.Build().Run();", StringComparison.Ordinal));
            AspireApp.UseFeed(made);
            return Task.CompletedTask;
        }

        private static Task Wpf(string made) => WpfXamlTests.Gallery.MakeAsync(made);

        /// <summary>Avalonia's app of two frameworks, its window the marker alone (<see cref="MultiTargetedXamlTests.Pair"/>).</summary>
        private static async Task Pair(string made)
        {
            await AvaloniaApp.CreateAsync(made, "Pair");
            MultiTargetedXamlTests.TargetBoth(Path.Combine(made, "Pair.csproj"), TestProjects.Framework, TestProjects.Framework, MultiTargetedXamlTests.Second);
            File.WriteAllText(Path.Combine(made, "Marker.cs"), MultiTargetedXamlTests.AvaloniaMarker);
            File.WriteAllText(Path.Combine(made, "MainWindow.axaml"), MultiTargetedXamlTests.AvaloniaWindow);
        }

        private static Task Routes(string made)
        {
            WebRoutesTests.WriteShop(made, 5557);
            return Task.CompletedTask;
        }

        private static async Task Blazor(string made)
        {
            const string Salutation = "<button @onclick=\"Clicked\">Click</button>\n\n@code {\n    private int count;\n\n    private void Clicked() => count++;\n}\n";
            await BlazorApp.CreateAsync(made);
            string start = File.ReadAllText(Path.Combine(made, "Program.cs"));
            File.WriteAllText(Path.Combine(made, "Program.cs"), start.Replace("var builder = WebApplication.CreateBuilder(args);",
                "var builder = WebApplication.CreateBuilder(args);\nstring? greeting = builder.Configuration[\"Greeting:Text\"];", StringComparison.Ordinal));
            File.WriteAllText(Path.Combine(made, "appsettings.json"), "{\n  \"AllowedHosts\": \"*\",\n  \"Greeting\": {\n    \"Text\": \"hi\"\n  }\n}\n");
            File.WriteAllText(Path.Combine(made, "Components", "Salutation.razor"), Salutation);
        }
    }

    private async Task An_item_written_escaped_goes_to_the_file_it_names()
    {
        string folder = TestFolders.Create("mcp-escaped-item-");
        DeleteAtEnd(folder);
        TestFolders.Write(folder, "per%cent/notes.txt", "Notes\n");
        string project = $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n"
            + "  <ItemGroup>\n    <None Include=\"per%25cent/notes.txt\" />\n  </ItemGroup>\n</Project>\n";
        TestFolders.Write(folder, "Shop.csproj", project);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);

        JsonElement found = Assert.Single((await Call(client, McpTools.CodeDefinition, At(project, "Shop.csproj", "Include=\"per"))).EnumerateArray());

        Assert.EndsWith("notes.txt", found.GetProperty("path").GetString()!, StringComparison.Ordinal);
    }

    private static string[] Strings(JsonElement list) => [.. list.EnumerateArray().Select(e => e.GetString()!)];

    /// <summary>An agent's code_symbol in an .editorconfig, a .gitattributes and a .gitignore says what the window's hover
    /// card says of a key, an attribute and a line, definition from an .editorconfig section lists the files its glob
    /// matches as Go to Declaration does, and a tool these files have no answer for says what they have.</summary>
    private async Task An_agent_reads_an_editorconfig_a_gitattributes_and_a_gitignore_as_their_hover_cards_say()
    {
        const string EditorConfig = "root = true\n\n[*.md]\nindent_style = space\n";
        const string Attributes = "*.sh text eol=lf\n";
        string folder = Made("mcpconfig-", made =>
        {
            File.WriteAllText(Path.Combine(made, ".editorconfig"), EditorConfig);
            File.WriteAllText(Path.Combine(made, ".gitattributes"), Attributes);
            File.WriteAllText(Path.Combine(made, ".gitignore"), "*.log\n");
            File.WriteAllText(Path.Combine(made, "README.md"), "# Notes\n");
            File.WriteAllText(Path.Combine(made, "notes.md"), "Kept\n");
            File.WriteAllText(Path.Combine(made, "build.log"), "Built\n");
        });
        await TestGit.InitAsync(folder);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);

        string key = (await Call(client, McpTools.CodeSymbol, At(EditorConfig, ".editorconfig", "indent_sty"))).GetString()!;
        Assert.True(key.Contains("Whether a line is indented with tabs or spaces.", StringComparison.Ordinal) && key.Contains("Takes tab or space", StringComparison.Ordinal),
            $"code_symbol on an .editorconfig key did not say what its card says: {key}");
        string attribute = (await Call(client, McpTools.CodeSymbol, At(Attributes, ".gitattributes", "eo"))).GetString()!;
        Assert.True(attribute.Contains("The line break Git writes the file with in the working tree", StringComparison.Ordinal),
            $"code_symbol on a .gitattributes attribute did not say what its card says: {attribute}");
        string line = (await Call(client, McpTools.CodeSymbol, new() { ["path"] = ".gitignore", ["line"] = 1, ["column"] = 2 })).GetString()!;
        Assert.True(line.Contains("Ignores 1 path here: build.log", StringComparison.Ordinal), $"code_symbol on a .gitignore line did not say what git ignores by it: {line}");

        string[] matched = [.. (await Call(client, McpTools.CodeDefinition, At(EditorConfig, ".editorconfig", "[*.m"))).EnumerateArray()
            .Select(p => $"{p.GetProperty("path").GetString()}:{p.GetProperty("line").GetInt32()}")];
        Assert.True(matched.SequenceEqual(["README.md:1", "notes.md:1"]), $"definition from an .editorconfig section did not list the files its glob matches: {string.Join(", ", matched)}");
        CallToolResult lacking = await Result(client, McpTools.CodeUsages, new() { ["path"] = ".gitignore", ["line"] = 1, ["column"] = 2 });
        Assert.True(lacking.IsError == true && Text(lacking).Contains("have no Find Usages", StringComparison.Ordinal)
            && Text(lacking).Contains("code_symbol says what an .editorconfig's key", StringComparison.Ordinal), $"usages in a .gitignore answered: {Text(lacking)}");
    }

    /// <summary>An agent on a compose file and a Dockerfile: their servers' outline and problems, Passenger's own declarations
    /// in the compose file (a service's, a build's Dockerfile), an image's registry page said, Passenger's own Rename of a
    /// service (a name taken refused) and the YAML server's layout, saved. Skipped without a Node.js that runs the YAML
    /// server.</summary>
    [Fact]
    public async Task An_agent_reads_a_compose_files_declarations_and_problems_renames_a_service_and_formats_it_through_the_yaml_server()
    {
        await DockerFilesTests.Shop.SkipWithoutNodeAsync(yaml: true);
        const string Compose = "services:\n  web:\n    image:   nginx:1.27\n    ports: [ \"8080:80\" ]\n    depends_on:   [api]\n  api:\n    build: .\n";
        string compose = Made("mcpcompose-", made =>
        {
            File.WriteAllText(Path.Combine(made, "compose.yaml"), Compose);
            File.WriteAllText(Path.Combine(made, "Dockerfile"), "FROM alpine:3.20\nFROMM nothing\nENTRYPOINT [\"sh\"]\n");
        });
        await using McpClient client = await Start(["--mcp", compose], languageServer: false);

        JsonElement service = Assert.Single((await Call(client, McpTools.CodeDefinition, At(Compose, "compose.yaml", "[ap"))).EnumerateArray());
        Assert.Equal(("compose.yaml", 6, 3), (service.GetProperty("path").GetString(), service.GetProperty("line").GetInt32(), service.GetProperty("column").GetInt32()));
        JsonElement dockerfile = Assert.Single((await Call(client, McpTools.CodeDefinition, At(Compose, "compose.yaml", "build: ."))).EnumerateArray());
        Assert.Equal(("Dockerfile", 1), (dockerfile.GetProperty("path").GetString(), dockerfile.GetProperty("line").GetInt32()));
        CallToolResult image = await Result(client, McpTools.CodeDefinition, At(Compose, "compose.yaml", "image:   ngi"));
        Assert.True(image.IsError == true && Text(image).Contains("https://hub.docker.com/_/nginx", StringComparison.Ordinal), $"definition on an image answered: {Text(image)}");

        string outline = (await Call(client, McpTools.CodeOutline, new() { ["path"] = "compose.yaml" })).GetString()!;
        Assert.True(outline.Contains("web (", StringComparison.Ordinal) && outline.Contains("depends_on (", StringComparison.Ordinal), $"The compose file's outline is not its server's:\n{outline}");
        JsonElement problem = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["path"] = "Dockerfile" })).EnumerateArray());
        Assert.Contains("Unknown instruction: FROMM", problem.GetProperty("message").GetString(), StringComparison.Ordinal);

        Assert.Equal("web is its name already", (await Call(client, McpTools.CodeRename, new(At(Compose, "compose.yaml", "  we")) { ["newName"] = "web" })).GetString());
        Assert.Equal(Compose, File.ReadAllText(Path.Combine(compose, "compose.yaml")));
        string renamed = (await Call(client, McpTools.CodeRename, new(At(Compose, "compose.yaml", "[ap")) { ["newName"] = "backend" })).GetString()!;
        Assert.Equal("Renamed the service api to backend in 1 file: compose.yaml", renamed);
        string written = Compose.Replace("api", "backend", StringComparison.Ordinal);
        Assert.Equal(written, File.ReadAllText(Path.Combine(compose, "compose.yaml")));
        CallToolResult taken = await Result(client, McpTools.CodeRename, new(At(written, "compose.yaml", "  back")) { ["newName"] = "web" });
        Assert.True(taken.IsError == true && Text(taken) == "compose.yaml has a service named web already", $"A rename to a name taken answered: {Text(taken)}");

        Assert.StartsWith("Reformatted", (await Call(client, McpTools.CodeRefactor, new() { ["kind"] = "reformat", ["path"] = "compose.yaml" })).GetProperty("said").GetString(), StringComparison.Ordinal);
        Assert.Equal("services:\n  web:\n    image: nginx:1.27\n    ports: [\"8080:80\"]\n    depends_on: [backend]\n  backend:\n    build: .\n", File.ReadAllText(Path.Combine(compose, "compose.yaml")));
    }
}
