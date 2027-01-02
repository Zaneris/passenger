using System.Text.Json;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.App;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>Agents making the window's refactorings through refactor, attached to a person's window, which asks before the
/// first: each kind's dialog described first and then applied with its options, on a small shop of files that call each
/// other, every caller following; what the agent reads back and what is on disk after, the project still building after
/// the member moves and the server's refactorings, and the person's Undo taking each change back whole.</summary>
[Collection(Beside.Name)]
public sealed class McpRefactorTests : McpRig, IClassFixture<RestoredFolders>
{
    /// <summary>The fixture each step of a flow takes for an instance of its own.</summary>
    private readonly RestoredFolders restored;

    public McpRefactorTests(RestoredFolders folders)
        : base(folders) => restored = folders;

    private const string Calc = "namespace Shop;\n\npublic static class Calc\n{\n    public static int Scale(int value, int factor, int unused) => value * factor;\n\n"
        + "    public static int Twice(int value) => Scale(value, 2, 0);\n\n    /// <summary>Never called.</summary>\n    public static int Unused(int value) => value + 1;\n}\n";

    private const string Till = "namespace Shop;\n\npublic static class Till\n{\n    public static int Total() => Calc.Scale(2, 3, 9) + Calc.Scale(4, factor: 5, unused: 1);\n}\n";

    private const string Report = "using Shop;\n\nnamespace Shop.Reports;\n\npublic static class Report\n{\n    public static int Of(Order order) => order.Total + Calc.Scale(1, 1, 1);\n}\n";

    private const string Order = "namespace Shop;\n\npublic class Order\n{\n    public int Total { get; private set; }\n\n    public void Add(int amount) => Total += Calc.Twice(amount);\n\n"
        + "    public string Describe() => $\"{Total}\";\n}\n";

    private const string OrderBook = "namespace Shop;\n\npublic static class OrderBook\n{\n    public static Order Open() => new Order();\n}\n";

    private const string Shapes = "namespace Shop;\n\npublic class Circle\n{\n    public double Area(double radius) => Math.PI * radius * radius;\n}\n\n"
        + "public class Square\n{\n    public int Side;\n}\n";

    private const string Animal = "namespace Shop;\n\npublic class Animal\n{\n    public string Name = \"\";\n\n    public virtual string Sound() => \"...\";\n}\n";

    private const string Dog = "using System.Text;\n\nnamespace Shop;\n\npublic class Dog : Animal\n{\n    public int Legs => 4;\n\n    public string Describe()\n    {\n"
        + "        StringBuilder text = new();\n        text.Append(Name).Append(' ').Append(Legs);\n        return text.ToString();\n    }\n}\n";

    private const string Cat = "namespace Shop;\n\npublic class Cat : Animal\n{\n    public bool Purrs => true;\n}\n";

    private const string ScaleText = "namespace Shop;\n\npublic static class Kilo\n{\n    public static int Of(int value)\n    {\n        return value * 1024;\n    }\n\n"
        + "    public static int Two() => Of(2);\n}\n";

    private const string Counter = "namespace Shop;\n\npublic class Counter\n{\n    public int count;\n\n    public void Add() => count++;\n}\n";

    private const string Summer = "namespace Shop;\n\npublic static class Summer\n{\n    public static int Sum(string label, params ReadOnlySpan<int> values) => values.Length;\n}\n";

    private const string Totals = "namespace Shop;\n\npublic static class Totals\n{\n    public static int All() => Summer.Sum(\"a\", 1, 2, 3) + Summer.Sum(\"b\", [4, 5]) + Summer.Sum(\"c\");\n}\n";

    private const string Coins = "namespace Shop;\n\npublic class Coin\n{\n    public int Value;\n\n    /// <summary>A coin, as <see cref=\"Mint(int, string)\"/> makes it.</summary>\n"
        + "    public static Coin Mint(int value, string metal = \"gold\") => new() { Value = value };\n\n    public void OnDropped(object? sender, EventArgs e)\n    {\n    }\n}\n";

    private const string Purse = "namespace Shop;\n\npublic static class Purse\n{\n    public static event EventHandler? Dropped;\n\n    public static int Fill()\n    {\n"
        + "        Func<int, string, Coin> mint = Coin.Mint;\n        Dropped += new Coin().OnDropped;\n        return Coin.Mint(1).Value + mint(2, \"silver\").Value;\n    }\n}\n";

    /// <summary>Signature changes and pull-up/push-down refactorings on one warm language server session, called from
    /// <see cref="McpRefactorMembersTests"/>.</summary>
    internal async Task RunSignatureChangesAndMemberMovesAsync()
    {
        await TakeFolderAsync();
        (string program, string helper) = SnapshotSum();
        Shop(("Calc.cs", Calc), ("Till.cs", Till), ("Report.cs", Report));
        await using McpClient client = await Start(["--mcp", Folder]);

        await An_agent_that_writes_a_file_and_at_once_changes_a_signature_or_renames_what_it_calls_has_the_change_made_in_what_it_wrote(client);
        ResetShop(program, helper, ("Summer.cs", Summer), ("Totals.cs", Totals), ("Coins.cs", Coins), ("Purse.cs", Purse));
        await An_agent_changing_a_signature_has_every_params_collection_call_changed_and_hears_of_each_method_group_left_as_it_was(client);
        await An_agent_changing_a_signature_onto_another_members_or_nested_too_deeply_is_refused_saying_why_and_a_change_counts_the_files_it_changed(client, program, helper);
        await An_agent_changing_how_a_parameter_is_passed_has_every_callers_argument_passed_so(client, program, helper);
        await An_agent_making_an_out_parameter_ref_or_by_value_hears_of_each_call_whose_local_may_have_no_value_yet(client, program, helper);
        await An_agent_swapping_two_parameters_keeps_the_order_the_calls_passed_to_them_run_in(client, program, helper);

        await An_agent_pushing_down_an_overload_or_pulling_up_one_of_two_fields_finds_each_where_it_went(client, program, helper);
        await An_agent_pulling_up_an_override_or_a_member_using_one_left_behind_finds_it_in_place_or_refused(client, program, helper);
        await An_agent_pushing_down_a_member_still_used_where_it_would_be_gone_finds_it_refused(client, program, helper);
        await An_agent_pushing_down_a_member_implementing_an_interface_finds_it_refused_unless_kept_abstract(client, program, helper);
        await An_agent_pulling_up_an_override_kept_abstract_finds_it_still_an_override_and_the_project_building(client, program, helper);
        await An_agent_pulling_up_a_member_abstract_where_a_class_beside_would_lack_it_finds_it_refused_naming_each(client, program, helper);
        await An_agent_pulling_members_up_to_a_generic_base_finds_them_written_as_the_base_names_its_types_and_the_project_building(client, program, helper);
        await An_agent_making_a_class_abstract_that_code_makes_finds_it_refused_naming_each_place(client, program, helper);
    }

    /// <summary>Renames and extractions as one parallel flow, sharing one warm language server session across compatible steps.</summary>
    [Fact]
    public async Task An_agents_renames_and_extractions_each_land_as_one_named_change_on_the_files_as_they_stand()
    {
        restored.Expect(2);
        await Flow.ApartAllAsync(3, () => new McpRefactorTests(restored),
            ("local history renames extractions clones and git changes on one warm session", async t =>
            {
                await t.TakeFolderAsync();
                (string program, string helper) = t.SnapshotSum();
                t.Shop(("Calc.cs", Calc), ("Till.cs", Till), ("Report.cs", Report), ("Order.cs", Order), ("OrderBook.cs", OrderBook), ("Shapes.cs", Shapes),
                    ("shelf.cs", "namespace Shop;\n\npublic class shelf\n{\n}\n"), ("Stock.cs", "namespace Shop;\n\npublic static class Stock\n{\n    public static shelf Open() => new shelf();\n}\n"));
                await using McpClient client = await t.Start(["--mcp", t.Folder]);

                await t.An_agents_rename_refactorings_and_code_action_each_land_in_local_history_as_one_change_set_named_for_what_it_did(client);
                await t.An_agents_rename_to_the_name_a_symbol_has_says_it_has_it_and_changes_nothing(client, program, helper);
                await t.An_agents_code_action_renaming_a_class_takes_its_file_along_and_one_renaming_a_file_in_letter_case_renames_it(client, program, helper);
                await t.An_agent_extracting_an_interface_has_it_declare_every_type_parameter_its_constraints_name(client, program, helper);
                await t.An_agent_extracts_an_indexer_into_an_interface_and_is_told_a_name_with_a_space_is_no_identifier(client, program, helper);
                await t.An_agent_that_writes_a_new_class_and_its_caller_and_at_once_renames_it_or_asks_its_usages_has_the_caller_counted(client, program, helper);
                await t.An_agent_finds_exact_and_renamed_code_clones_across_the_solution_and_those_of_the_lines_it_names(client, program, helper);
                await t.An_agent_refactoring_right_after_git_changed_and_deleted_files_finds_it_acting_on_the_files_as_they_are(client, program, helper);
            }),
            ("an agent's refactoring that makes a file in a project that names its files gives it its item",
                t => t.An_agents_refactoring_that_makes_a_file_in_a_project_that_names_its_files_gives_it_its_item()),
            ("usages answer at once without a file another project has yet to load and a rename waits for it",
                t => t.Usages_answer_at_once_without_a_file_another_project_has_yet_to_load_and_a_rename_waits_for_it()));
    }

    /// <summary>clones answers each group of the solution's clones, the most code first, exact or renamed with how alike, each
    /// clone's lines and member; within narrows it to a file, and a path's lines find their statements' clones anywhere.</summary>
    private async Task An_agent_finds_exact_and_renamed_code_clones_across_the_solution_and_those_of_the_lines_it_names(McpClient client, string program, string helper)
    {
        const string Notice = "        lines.Add(\"Shop report\");\n        lines.Add(\"===========\");\n        lines.Add(DateTime.Today.ToShortDateString());\n"
            + "        lines.Add(\"Thank you for your custom\");\n        lines.Add(\"Please pay within thirty days\");\n        lines.Add(\"Goods sold are not returned\");\n";
        const string Loop = "        int {0} = 0;\n        foreach (int {1} in {2})\n        {{\n            if ({1} > {3})\n            {{\n                {0} += {1} * 9 / 10;\n            }}\n"
            + "            else\n            {{\n                {0} += {1};\n            }}\n        }}\n        return {0};\n";
        ResetShop(program, helper, ("Ledger.cs", "using System;\nusing System.Collections.Generic;\n\nnamespace Shop;\n\npublic static class Ledger\n{\n    public static int Total(int[] prices)\n    {\n"
                + string.Format(System.Globalization.CultureInfo.InvariantCulture, Loop, "total", "price", "prices", 100)
                + "    }\n\n    public static void Header(List<string> lines)\n    {\n" + Notice + "    }\n}\n"),
            ("Tally.cs", "using System;\nusing System.Collections.Generic;\n\nnamespace Shop;\n\npublic static class Tally\n{\n    public static int Sum(int[] amounts)\n    {\n"
                + string.Format(System.Globalization.CultureInfo.InvariantCulture, Loop, "sum", "amount", "amounts", 250)
                + "    }\n\n    public static void Footer(List<string> lines)\n    {\n" + Notice + "    }\n}\n"));

        JsonElement found = await Call(client, McpTools.CodeDuplicates, new() { ["tokens"] = 30 });
        Assert.Equal(["exact 100: Ledger.cs:27-32 Ledger.Header, Tally.cs:27-32 Tally.Footer", "renamed 75: Ledger.cs:10-22 Ledger.Total, Tally.cs:10-22 Tally.Sum"], Groups(found));
        Assert.Empty(Groups(await Call(client, McpTools.CodeDuplicates, new() { ["tokens"] = 30, ["within"] = "Tally.cs" })));
        Assert.Equal(["exact 100: Tally.cs:27-32 Tally.Footer, Ledger.cs:27-32 Ledger.Header"],
            Groups(await Call(client, McpTools.CodeDuplicates, new() { ["path"] = "Tally.cs", ["line"] = 27, ["endLine"] = 32 })));

        static List<string> Groups(JsonElement groups) => [.. groups.EnumerateArray().Select(g => $"{g.GetProperty("kind").GetString()} {g.GetProperty("alike").GetInt32()}: "
            + string.Join(", ", g.GetProperty("clones").EnumerateArray().Select(c => $"{c.GetProperty("path").GetString()}:{c.GetProperty("line").GetInt32()}-{c.GetProperty("endLine").GetInt32()} {c.GetProperty("member").GetString()}")))];
    }

    /// <summary>The person's language put in force starts the C# server again in it, as it carries German: the window offers
    /// the server's actions in German, Introduce Parameter finding its own among them, and Optimize Imports and Code Cleanup
    /// find the server's Remove Unnecessary Usings and Sort Usings by its German titles; an agent attached to that window
    /// reads the server's actions and messages in English, as every word reaches it, and names them so; and a rename after
    /// each change of the project file waits for the server's load of it, said in German, and is made.</summary>
    internal void A_person_reading_German_has_the_servers_actions_in_German_its_own_still_found_and_an_attached_agent_reads_them_in_English()
    {
        const string Messy = "using System.Text;\nusing System.Collections.Generic;\n\nnamespace Shop;\n\npublic static class Messy\n{\n    public static int Count( )\n    {\n"
            + "        List<string> names = [];\n        return   names.Count;\n    }\n}\n";
        const string Tidy = "using System.Text;\nusing System;\n\nnamespace Shop;\n\npublic static class Tidy\n{\n    public static int Length() => Console.Title.Length;\n}\n";
        const string Broken = "namespace Shop;\n\npublic static class Broken\n{\n    public static int Count() => \"none\";\n}\n";
        Shop(("Kilo.cs", ScaleText), ("Messy.cs", Messy), ("Tidy.cs", Tidy), ("Broken.cs", Broken));
        MainWindow window = AgentsWindow(Folder);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            UiLanguage.Put(UiLanguage.Of("de", Passenger.App.Settings.LanguageSetting.Carried)!);
            Ui.WaitFor(() => window.CSharpService?.Session?.Server.Locale == "de" && window.CSharpService.IsReady,
                () => $"the C# language server to start again in German, where it speaks {window.CSharpService?.Session?.Server.Locale}: {window.Status}");
            window.OpenFile(PathOf("Kilo.cs"));
            Ui.Settle();
            // Go to Symbol names a member's type and a type's project as the German server words its containers.
            Ui.Run(window, AppActions.GoToSymbol);
            Passenger.App.Navigation.SymbolPopup symbols = Assert.IsType<Passenger.App.Navigation.SymbolPopup>(window.Popup);
            window.KeyTextInput("Kilo");
            Ui.WaitFor(() => symbols.IsSettled && symbols.Rows.Any(r => r.Name == "Kilo"), () => $"Kilo among the symbols: {string.Join(", ", symbols.Rows.Select(r => $"{r.Name} {r.Detail?.Shown}"))}");
            Assert.True(symbols.Rows.Single(r => r.Name == "Kilo").Detail?.Shown == "Sum",
                $"Go to Symbol in German named Kilo's container [{symbols.Rows.Single(r => r.Name == "Kilo").Detail?.Shown}], where it is the project Sum's");
            symbols.Query = "Two";
            Ui.WaitFor(() => symbols.IsSettled && symbols.Rows.Any(r => r.Name.StartsWith("Two", StringComparison.Ordinal)),
                () => $"Kilo's Two among the symbols: {string.Join(", ", symbols.Rows.Select(r => $"{r.Name} {r.Detail?.Shown}"))}");
            Assert.True(symbols.Rows.First(r => r.Name.StartsWith("Two", StringComparison.Ordinal)).Detail?.Shown == "Kilo",
                $"Go to Symbol in German named Two's container [{symbols.Rows.First(r => r.Name.StartsWith("Two", StringComparison.Ordinal)).Detail?.Shown}], where it is Kilo's");
            Ui.Press(window, "ESCAPE");
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.Focus();
            CodeEditsTests.Choose(editor, "1024");
            Ui.Run(window, AppActions.IntroduceParameter);
            Ui.WaitFor(() => window.Assist.Offered.Count > 0, () => $"Introduce Parameter's actions, found among the server's German ones: {window.Status}");
            Assert.Contains("Parameter für \"1024\" einführen", window.Assist.Offered);
            Ui.Press(window, "ESCAPE");

            (int line, int column) = LineColumn(ScaleText, "1024", ScaleText.IndexOf("1024", StringComparison.Ordinal));
            List<string> listed = [.. Await(Waiting.Apart(() => Call(client, McpTools.CodeFixes, new() { ["path"] = "Kilo.cs", ["line"] = line, ["column"] = column, ["endLine"] = line,
                ["endColumn"] = column + 4 })), "the agent's code actions").EnumerateArray().Select(a => a.GetString()!)];
            Assert.True(listed.Any(a => a.StartsWith("Introduce parameter for '1024'", StringComparison.Ordinal)) && !listed.Any(a => a.Contains("einführen", StringComparison.Ordinal)),
                $"The agent's code actions over 1024 are not the server's in English: {string.Join(" | ", listed)}");
            JsonElement broken = Await(Waiting.Apart(() => Call(client, McpTools.CodeProblems, new() { ["path"] = "Broken.cs" })), "the agent's diagnostics of Broken.cs");
            Assert.Contains(broken.EnumerateArray(), d => d.GetProperty("code").GetString() == "CS0029"
                && d.GetProperty("message").GetString() == "Cannot implicitly convert type 'string' to 'int'");

            Task<JsonElement> optimizing = Waiting.Apart(() => Call(client, McpTools.CodeRefactor, new() { ["kind"] = "optimize_imports", ["path"] = "Tidy.cs" }));
            Press(Question(window, "the question for the agent's refactoring"), McpWords.AllowUntilClose.Shown);
            Assert.Equal(["Tidy.cs changed"], Files(Await(optimizing, "Optimize Imports on a file, the server speaking German")));
            string tidied = File.ReadAllText(PathOf("Tidy.cs"));
            Assert.True(!tidied.Contains("using", StringComparison.Ordinal), $"Optimize Imports, the server speaking German, left Tidy.cs so:\n{tidied}");
            Assert.Contains("Messy.cs changed", Files(Refactor(client, new() { ["kind"] = "code_cleanup", ["path"] = "Messy.cs" })));
            string cleanedUp = File.ReadAllText(PathOf("Messy.cs"));
            Assert.True(!cleanedUp.Contains("using", StringComparison.Ordinal) && cleanedUp.Contains("        return names.Count;\n", StringComparison.Ordinal),
                $"Code Cleanup, the server speaking German, left Messy.cs so:\n{cleanedUp}");
            // Each change of the project file is a load again the server's log says in German, which a rename waits for (#3418).
            string project = PathOf("Sum.csproj");
            string written = File.ReadAllText(project);
            try
            {
                foreach ((int again, string after, string name) in ((int, string, string)[])[(1, "int Of", "Times"), (2, "int Times", "Scaled")])
                {
                    TestFolders.Write(Folder, "Sum.csproj", written.Replace("</Project>", $"  <PropertyGroup>\n    <Description>Changed {again}</Description>\n  </PropertyGroup>\n</Project>",
                        StringComparison.Ordinal));
                    Ui.PumpUntil(() => window.CSharpService!.Arriving, $"the window to ask the server to load Sum.csproj again, the {again}. time it changed");
                    window.OpenFile(PathOf("Kilo.cs"));
                    CodeEditor kilo = window.EditorArea.CodeEditor;
                    Ui.PlaceAfter(kilo, after);
                    kilo.Focus();
                    Ui.Run(window, AppActions.Rename);
                    Ui.Settle();
                    window.KeyTextInput(name);
                    Ui.Press(window, "ENTER");
                    Ui.WaitFor(() => kilo.Document.Snapshot.ToString().Contains($"int {name}(int value)", StringComparison.Ordinal),
                        () => $"the rename to {name} after Sum.csproj changed the {again}. time, the server speaking German, to be made; the status bar says: {window.Status}");
                }
            }
            finally
            {
                TestFolders.Write(Folder, "Sum.csproj", written);
            }
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
            Leave(client, window);
        }
    }

    /// <summary>Runs the three English window-attached refactoring checks on one warm window and attached agent, resetting
    /// the shop files between steps.</summary>
    internal void RunEnglishWindowRefactorings()
    {
        (string program, string helper) = SnapshotSum();
        const string Ledger = "namespace Shop;\n\npublic partial class Ledger\n{\n    public Order First() => new Order();\n}\n";
        const string LedgerLines = "namespace Shop;\n\npublic partial class Ledger\n{\n    public int Lines => 0;\n}\n";
        Shop(("Calc.cs", Calc), ("Till.cs", Till), ("Report.cs", Report), ("Order.cs", Order), ("OrderBook.cs", OrderBook), ("Shapes.cs", Shapes),
            ("Ledger.cs", Ledger), ("Ledger.Lines.cs", LedgerLines));
        MainWindow window = AgentsWindow(Folder);
        List<string> asked = AnswerUndo(window);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Flow.Step("an agent changes a signature for every caller moves types and extracts an interface each undone whole by the person",
                () => An_agent_changes_a_signature_for_every_caller_moves_types_and_extracts_an_interface_each_undone_whole_by_the_person(window, client, asked, Ledger, LedgerLines));
            CloseAllEditors(window);
            asked.Clear();
            Flow.Step("an agent safe deletes only what nothing uses unless told moves members up and down and makes the servers refactorings",
                () => An_agent_safe_deletes_only_what_nothing_uses_unless_told_moves_members_up_and_down_and_makes_the_servers_refactorings(window, client, asked, program, helper));
            CloseAllEditors(window);
            asked.Clear();
            Flow.Step("an agent optimizes imports and cleans up a file a project and the solution and hears what other files have",
                () => An_agent_optimizes_imports_and_cleans_up_a_file_a_project_and_the_solution_and_hears_what_other_files_have(window, client, asked, program, helper));
            CloseAllEditors(window);
            Flow.Step("a refactoring takes in what was written in open files the folders watcher has yet to hear of",
                () => A_refactoring_takes_in_what_was_written_in_open_files_the_folders_watcher_has_yet_to_hear_of(window, client, program, helper));
        }
        finally
        {
            Leave(client, window);
        }
    }

    /// <summary>Files another program wrote in place while Passenger holds them open, one kept from an agent's call before and one
    /// in the person's tab, the folder's watcher yet to hear of either (held back, as on a loaded machine): an agent's Push Members
    /// Down changes both as they now stand, and so does the person's Rename, neither leaving one out for what it held before.</summary>
    private void A_refactoring_takes_in_what_was_written_in_open_files_the_folders_watcher_has_yet_to_hear_of(MainWindow window, McpClient client, string program, string helper)
    {
        const string Shape = "namespace Shop;\n\npublic class Shape\n{\n    public virtual string Describe() => \"shape\";\n\n    public int Sides() => 0;\n}\n";
        static string Derived(string name, string body) => $"namespace Shop;\n\npublic class {name} : Shape\n{{\n{body}}}\n";
        const string Own = "    public override string Describe() => \"its own\";\n";
        const string Typed = "using  System.Text; ";
        const string Uses = "    public int Twice() => Sides() * 2;\n";
        ResetShop(program, helper, ("Shape.cs", Shape), ("Square.cs", Derived("Square", Own)), ("Circle.cs", Derived("Circle", Own)));
        Await(Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = "Square.cs" })), "the agent reading Square.cs");
        window.OpenFile(PathOf("Circle.cs"));
        Ui.Settle();
        Assert.All(["Square.cs", "Circle.cs"], name => Assert.Contains(Own, window.EditorArea.Documents.Single(d => d.Name == name).Text.Snapshot.ToString(), StringComparison.Ordinal));

        using (window.FolderWatcher!.HoldBack())
        {
            Write("Square.cs", Derived("Square", string.Empty));
            Write("Circle.cs", Derived("Circle", string.Empty));
            JsonElement pushed = Refactor(client, Place("push_members_down", "Shape.cs", Shape, "class Sha",
                new { targets = new[] { "Square", "Circle" }, members = new[] { "Describe" }, @abstract = new[] { "Describe" } }));
            Assert.True(Files(pushed).SequenceEqual(["Circle.cs changed", "Shape.cs changed", "Square.cs changed"]),
                $"A member pushed down into two classes just written without it, their files open, left one out: {pushed.GetRawText()}");
        }
        window.EditorArea.SaveAll();
        Builds("a member was pushed down into classes just written");

        using (window.FolderWatcher!.HoldBack())
        {
            // A second write of the same length in the file's clock tick keeps its time: one still to come, so never past it.
            DateTime tick = DateTime.UtcNow + TimeSpan.FromMinutes(1);
            foreach (string written in new[] { "    // one\n", "    // two\n" })
            {
                Write("Square.cs", Derived("Square", written));
                File.SetLastWriteTimeUtc(PathOf("Square.cs"), tick);
                string read = Text(Await(Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = "Square.cs" })), "the agent reading Square.cs again"));
                Assert.True(read.Contains(written.Trim(), StringComparison.Ordinal), $"Square.cs, written with \"{written.Trim()}\" at the time it had, is read as:\n{read}");
            }

            // Unsaved changes stand over what another program wrote, and the agent hears once that the disk has another text.
            window.Autosaves = false;
            window.OpenFile(PathOf("Circle.cs"));
            window.EditorArea.CodeEditor.Focus();
            window.KeyTextInput(Typed);
            Ui.Settle();
            Write("Circle.cs", Derived("Circle", Uses));
            CallToolResult[] reads = [.. Enumerable.Range(0, 2).Select(_ => Await(Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = "Circle.cs" })), "the agent reading Circle.cs, unsaved"))];
            Assert.All(reads, read => Assert.True(Said(read, 0).Contains(Typed, StringComparison.Ordinal) && !Said(read, 0).Contains("Twice", StringComparison.Ordinal),
                $"Circle.cs, its changes unsaved as another program wrote it, is read as:\n{Text(read)}"));
            Assert.True(reads[0].Content.Count == 2 && Said(reads[0], 1).Contains("Circle.cs", StringComparison.Ordinal) && reads[1].Content.Count == 1,
                $"The agent is to hear once that the disk has another Circle.cs than the one it is answered of: {string.Join("\n--\n", reads.Select(Text))}");

            // A change that reaches it is made in no file, as its save would hold back and leave the rest on disk without it.
            window.AskConflict = _ => Task.FromResult<bool?>(null);
            string[] reached = ["Shape.cs", "Square.cs", "Circle.cs"];
            string[] stood = [.. reached.Select(name => File.ReadAllText(PathOf(name)))];
            string typed = window.EditorArea.Documents.Single(d => d.Name == "Circle.cs").Text.Snapshot.ToString();
            CallToolResult refused = Await(Waiting.Apart(() => Result(client, McpTools.CodeRefactor, Place("push_members_down", "Shape.cs", stood[0], "class Sha",
                new { targets = new[] { "Square", "Circle" }, members = new[] { "Sides" } }))), "the agent's push down into a file that can't be saved");
            Assert.True(refused.IsError == true && Said(refused, 0).Contains("Circle.cs", StringComparison.Ordinal), $"A push down into a file another program wrote under unsaved changes answered: {Text(refused)}");
            Assert.Equal(stood, reached.Select(name => File.ReadAllText(PathOf(name))));
            Assert.Equal(typed, window.EditorArea.Documents.Single(d => d.Name == "Circle.cs").Text.Snapshot.ToString());

            // One beside it is made; and one of it alone stays unsaved, never written over the disk's text, and the agent is told.
            CallToolResult beside = Await(Waiting.Apart(() => Result(client, McpTools.CodeRefactor, Place("push_members_down", "Shape.cs", stood[0], "class Sha",
                new { targets = new[] { "Square" }, members = new[] { "Sides" } }))), "the agent's push down beside a file that can't be saved");
            Assert.True(beside.IsError != true && beside.Content.Count == 1 && !File.ReadAllText(PathOf("Shape.cs")).Contains("Sides", StringComparison.Ordinal),
                $"A push down beside a file another program wrote under unsaved changes answered: {Text(beside)}");
            Task<CallToolResult> layingOut = Waiting.Apart(() => Result(client, McpTools.CodeRefactor, new() { ["kind"] = "reformat", ["path"] = "Circle.cs" }));
            Press(Question(window, "the question for the agent's reformat"), McpWords.AllowUntilClose.English);
            CallToolResult laidOut = Await(layingOut, "the agent's reformat of a file that can't be saved");
            Assert.True(laidOut.IsError != true && laidOut.Content.Count == 2 && Said(laidOut, 1).Contains("Circle.cs", StringComparison.Ordinal),
                $"The agent is to hear that the file it reformatted was left unsaved: {Text(laidOut)}");
            Assert.Equal(Derived("Circle", Uses), File.ReadAllText(PathOf("Circle.cs")));
            window.EditorArea.Documents.Single(d => d.Name == "Circle.cs").Reload(overUnsaved: true);
            window.Autosaves = true;
        }

        CloseAllEditors(window);
        ResetShop(program, helper, ("Shape.cs", Shape), ("Square.cs", Derived("Square", string.Empty)), ("Circle.cs", Derived("Circle", string.Empty)));
        window.OpenFile(PathOf("Circle.cs"));
        window.OpenFile(PathOf("Shape.cs"));
        Ui.Settle();
        using (window.FolderWatcher!.HoldBack())
        {
            Write("Circle.cs", Derived("Circle", Uses));
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "int Sid");
            window.EditorArea.CodeEditor.Focus();
            Ui.Run(window, AppActions.Rename);
            Ui.WaitFor(() => window.Assist.Renaming is not null, "Rename's box");
            window.KeyTextInput("Corners");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.EditorArea.Active!.Text.Snapshot.ToString().Contains("int Corners()", StringComparison.Ordinal), "the person's Rename to be made");
            string circle = window.EditorArea.Documents.Single(d => d.Name == "Circle.cs").Text.Snapshot.ToString();
            Assert.True(circle == Derived("Circle", Uses.Replace("Sides", "Corners", StringComparison.Ordinal)),
                $"The person's Rename left out a use just written in a file their other tab holds:\n{circle}");
        }

        static string Said(CallToolResult read, int part) => ((TextContentBlock)read.Content[part]).Text;
    }

    private void An_agent_changes_a_signature_for_every_caller_moves_types_and_extracts_an_interface_each_undone_whole_by_the_person(
        MainWindow window, McpClient client, List<string> asked, string Ledger, string LedgerLines)
    {
        Task<JsonElement> describing = Waiting.Apart(() => Call(client, McpTools.CodeRefactor, Place("change_signature", "Calc.cs", Calc, "int Sca")));
        Press(Question(window, "the question for the agent's refactoring"), McpWords.AllowUntilClose.English);
        JsonElement dialog = Await(describing, "Change Signature described").GetProperty("dialog");
        Assert.Equal("public static int Scale(int value, int factor, int unused)", dialog.GetProperty("preview").GetString());
        Assert.Equal(["value", "factor", "unused"], dialog.GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString()));
        Assert.Equal(["value", "factor", "unused"], dialog.GetProperty("options").GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("from").GetString()));
        Assert.Equal(Calc, File.ReadAllText(PathOf("Calc.cs")));

        JsonElement changed = Refactor(client, Place("change_signature", "Calc.cs", Calc, "int Sca", new
        {
            parameters = new object[] { new { from = "factor" }, new { from = "value", name = "amount" }, new { type = "int", name = "offset", callValue = "0" } },
        }));
        Assert.StartsWith("Changed the signature of Calc.Scale in 3 files", changed.GetProperty("said").GetString(), StringComparison.Ordinal);
        Assert.Equal(["Calc.cs changed", "Report.cs changed", "Till.cs changed"], Files(changed));
        string calc = Calc.Replace("Scale(int value, int factor, int unused) => value * factor", "Scale(int factor, int amount, int offset) => amount * factor", StringComparison.Ordinal)
            .Replace("Scale(value, 2, 0)", "Scale(2, value, 0)", StringComparison.Ordinal);
        Assert.Equal(calc, File.ReadAllText(PathOf("Calc.cs")));
        Assert.Equal(Till.Replace("Calc.Scale(2, 3, 9) + Calc.Scale(4, factor: 5, unused: 1)", "Calc.Scale(3, 2, 0) + Calc.Scale(factor: 5, 4, 0)", StringComparison.Ordinal),
            File.ReadAllText(PathOf("Till.cs")));
        Assert.Equal(Report.Replace("Calc.Scale(1, 1, 1)", "Calc.Scale(1, 1, 0)", StringComparison.Ordinal), File.ReadAllText(PathOf("Report.cs")));

        UndoInEditor(window, "Calc.cs");
        string question = Assert.Single(asked);
        Assert.True(question.StartsWith("Undo Change Signature? It changes ", StringComparison.Ordinal) && new[] { "Calc.cs", "Report.cs", "Till.cs" }.All(f => question.Contains(f, StringComparison.Ordinal)),
            $"The person's Undo asked: {question}");
        Assert.Equal(Calc, window.EditorArea.Active?.Text.Snapshot.ToString());
        Assert.Equal(Till, File.ReadAllText(PathOf("Till.cs")));
        Assert.Equal(Report, File.ReadAllText(PathOf("Report.cs")));
        window.EditorArea.SaveAll();

        JsonElement source = Refactor(client, Place("extract_interface", "Order.cs", Order, "class Ord")).GetProperty("dialog");
        Assert.Equal(("IOrder", "IOrder.cs"), (source.GetProperty("options").GetProperty("name").GetString(), source.GetProperty("options").GetProperty("file").GetString()));
        Assert.Equal(["Total: int", "Add(int): void", "Describe(): string"], source.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("text").GetString()));
        JsonElement extracted = Refactor(client, Place("extract_interface", "Order.cs", Order, "class Ord", new { members = new[] { "Total", "Add" } }));
        Assert.Equal("Extracted the interface IOrder from Order to IOrder.cs", extracted.GetProperty("said").GetString());
        Assert.Equal(["IOrder.cs created", "Order.cs changed"], Files(extracted));
        Assert.Equal("namespace Shop;\n\npublic interface IOrder\n{\n    int Total { get; }\n\n    void Add(int amount);\n}\n", File.ReadAllText(PathOf("IOrder.cs")).ReplaceLineEndings("\n"));
        Assert.Equal(Order.Replace("public class Order", "public class Order : IOrder", StringComparison.Ordinal), File.ReadAllText(PathOf("Order.cs")));

        JsonElement move = Refactor(client, Place("move", "Shapes.cs", Shapes, "class Circ")).GetProperty("dialog");
        Assert.Equal(("Circle.cs", "Shop", 2), (move.GetProperty("options").GetProperty("file").GetString(), move.GetProperty("options").GetProperty("namespace").GetString(),
            move.GetProperty("typesInFile").GetInt32()));
        JsonElement spaced = Refactor(client, Place("move", "OrderBook.cs", OrderBook, "class OrderBo", new { @namespace = "Sales" }));
        Assert.StartsWith("Moved class OrderBook to namespace Sales", spaced.GetProperty("said").GetString(), StringComparison.Ordinal);
        Assert.Equal("using Shop;\n\n" + OrderBook.Replace("namespace Shop;", "namespace Sales;", StringComparison.Ordinal), File.ReadAllText(PathOf("OrderBook.cs")));
        // A partial type moves whole: left behind, its other part would be another class of the same name.
        Refactor(client, Place("move", "Ledger.cs", Ledger, "class Ledg", new { @namespace = "Sales" }));
        Assert.Equal("using Shop;\n\n" + Ledger.Replace("namespace Shop;", "namespace Sales;", StringComparison.Ordinal), File.ReadAllText(PathOf("Ledger.cs")));
        Assert.Equal(LedgerLines.Replace("namespace Shop;", "namespace Sales;", StringComparison.Ordinal), File.ReadAllText(PathOf("Ledger.Lines.cs")));
        JsonElement filed = Refactor(client, Place("move", "Shapes.cs", Shapes, "class Circ", new { file = "Circle.cs" }));
        Assert.Equal(["Circle.cs created", "Shapes.cs changed"], Files(filed));
        Assert.Equal("namespace Shop;\n\npublic class Circle\n{\n    public double Area(double radius) => Math.PI * radius * radius;\n}\n", File.ReadAllText(PathOf("Circle.cs")).ReplaceLineEndings("\n"));
        Assert.Equal("namespace Shop;\n\npublic class Square\n{\n    public int Side;\n}\n", File.ReadAllText(PathOf("Shapes.cs")));

        CallToolResult both = Await(Waiting.Apart(() => Result(client, McpTools.CodeRefactor, Place("move", "Shapes.cs", File.ReadAllText(PathOf("Shapes.cs")), "class Squ", new { file = "Squares.cs", @namespace = "Shop.Shapes" }))), "a move to a file and a namespace at once");
        Assert.True(both.IsError == true && Text(both).Contains("one at a time", StringComparison.Ordinal), $"A move to a file and a namespace at once answered: {Text(both)}");

        UndoInSolutionView(window, "Shapes.cs");
        Assert.Equal("Undo Move to Another File? It changes Shapes.cs, and deletes Circle.cs.", asked[^1]);
        Assert.False(File.Exists(PathOf("Circle.cs")), "Undo left the file Move to Another File made");
        Assert.Equal(Shapes, window.EditorArea.Documents.First(d => d.Name == "Shapes.cs").Text.Snapshot.ToString());
    }

    private void An_agent_safe_deletes_only_what_nothing_uses_unless_told_moves_members_up_and_down_and_makes_the_servers_refactorings(
        MainWindow window, McpClient client, List<string> asked, string program, string helper)
    {
        ResetShop(program, helper, ("Calc.cs", Calc), ("Till.cs", Till), ("Animal.cs", Animal), ("Dog.cs", Dog), ("Cat.cs", Cat), ("Kilo.cs", ScaleText),
            ("Mega.cs", ScaleText.Replace("Kilo", "Mega", StringComparison.Ordinal)), ("Counter.cs", Counter));
        CallToolResult refused = Await(Waiting.Apart(() => Result(client, McpTools.CodeRefactor, Place("safe_delete", "Calc.cs", Calc, "int Sca"))), "Safe Delete of a used method");
        // Each use on a line of its own, so a statement's own ';' never runs into what parts two uses.
        Assert.True(refused.IsError == true && Text(refused).Contains("has 3 usages that would no longer compile", StringComparison.Ordinal)
            && Text(refused).Contains("once it is deleted:\n  Calc.cs:7: public static int Twice(int value) => Scale(value, 2, 0);\n  Till.cs:5: public static int Total()", StringComparison.Ordinal)
            && Text(refused).Contains("unused: 1);\nFix them first, or give options {\"deleteAnyway\": true}", StringComparison.Ordinal),
            $"Safe Delete of a used method answered: {Text(refused)}");
        Assert.Equal(Calc, File.ReadAllText(PathOf("Calc.cs")));
        JsonElement usages = Refactor(client, Place("safe_delete", "Calc.cs", Calc, "int Sca"), describe: true).GetProperty("usages");
        Assert.Equal(["Calc.cs:7", "Till.cs:5", "Till.cs:5"], usages.EnumerateArray().Select(u => $"{u.GetProperty("path").GetString()}:{u.GetProperty("line").GetInt32()}"));

        JsonElement deleted = Refactor(client, Place("safe_delete", "Calc.cs", Calc, "int Unu"));
        Assert.Equal("Deleted the method 'Unused'", deleted.GetProperty("said").GetString());
        Assert.Equal(Calc.Replace("\n\n    /// <summary>Never called.</summary>\n    public static int Unused(int value) => value + 1;", string.Empty, StringComparison.Ordinal),
            File.ReadAllText(PathOf("Calc.cs")));

        JsonElement hierarchy = Refactor(client, Place("pull_members_up", "Dog.cs", Dog, "class Do")).GetProperty("dialog");
        Assert.Equal("Animal", hierarchy.GetProperty("options").GetProperty("target").GetString());
        Assert.Equal(["Legs: int", "Describe(): string"], hierarchy.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("text").GetString()));
        JsonElement pulled = Refactor(client, Place("pull_members_up", "Dog.cs", Dog, "class Do", new { members = new[] { "Legs", "Describe(): string" } }));
        Assert.Equal("Pulled 2 members of Dog up to Animal", pulled.GetProperty("said").GetString());
        Assert.Equal("using System.Text;\n\nnamespace Shop;\n\npublic class Dog : Animal\n{\n}\n", File.ReadAllText(PathOf("Dog.cs")));
        string animal = File.ReadAllText(PathOf("Animal.cs")).ReplaceLineEndings("\n");
        Assert.True(animal.StartsWith("using System.Text;\n", StringComparison.Ordinal) && animal.Contains("    public int Legs => 4;", StringComparison.Ordinal),
            $"Animal.cs after the pull up:\n{animal}");

        JsonElement pushed = Refactor(client, Place("push_members_down", "Animal.cs", animal, "class Anim", new { members = new[] { "Sound" }, @abstract = new[] { "Sound" } }));
        Assert.Equal("Pushed 1 member of Animal down to 2 classes", pushed.GetProperty("said").GetString());
        Assert.Contains("    public abstract string Sound();", File.ReadAllText(PathOf("Animal.cs")), StringComparison.Ordinal);
        Assert.Contains("public override string Sound() => \"...\";", File.ReadAllText(PathOf("Cat.cs")), StringComparison.Ordinal);
        Assert.Contains("public override string Sound() => \"...\";", File.ReadAllText(PathOf("Dog.cs")), StringComparison.Ordinal);

        Dictionary<string, object?> constant = Selection("introduce_field", "Kilo.cs", ScaleText, "1024");
        JsonElement offered = Refactor(client, constant, describe: true).GetProperty("dialog").GetProperty("actions");
        string[] fieldChoices = [.. offered.EnumerateArray().SelectMany(a => a.GetProperty("choices").EnumerateArray()).Select(c => c.GetString()!)];
        Assert.True(fieldChoices.Contains("Introduce constant for '1024'") && !fieldChoices.Any(c => c.Contains("local", StringComparison.OrdinalIgnoreCase)),
            $"Introduce Field's choices for a constant: {string.Join("; ", fieldChoices)}");
        string fieldAction = offered.EnumerateArray().First(a => a.GetProperty("choices").EnumerateArray().Any(c => c.GetString() == "Introduce constant for '1024'")).GetProperty("title").GetString()!;
        JsonElement field = Refactor(client, With(constant, new { action = fieldAction, choice = "Introduce constant for '1024'" }));
        Assert.Equal(["Kilo.cs changed"], Files(field));
        Assert.Matches(@"\n    private const int \w+ = 1024;\n", File.ReadAllText(PathOf("Kilo.cs")));

        string mega = ScaleText.Replace("Kilo", "Mega", StringComparison.Ordinal);
        Dictionary<string, object?> expression = Selection("introduce_parameter", "Mega.cs", mega, "1024");
        JsonElement actions = Refactor(client, expression, describe: true).GetProperty("dialog").GetProperty("actions");
        JsonElement one = actions.EnumerateArray().First(a => a.GetProperty("title").GetString() == "Introduce parameter for '1024'");
        string calls = one.GetProperty("choices").EnumerateArray().Select(c => c.GetString()!).First(c => c.Contains("call sites", StringComparison.Ordinal));
        Refactor(client, With(expression, new { action = "Introduce parameter for '1024'", choice = calls }));
        string introduced = File.ReadAllText(PathOf("Mega.cs"));
        Assert.True(introduced.Contains("Of(2, 1024)", StringComparison.Ordinal) && !introduced.Contains("value * 1024", StringComparison.Ordinal), $"Mega.cs after Introduce Parameter:\n{introduced}");
        JsonElement encapsulated = Refactor(client, Place("encapsulate_field", "Counter.cs", Counter, "public int cou", new { action = "Encapsulate field: 'count' (and use property)" }));
        Assert.Equal(["Counter.cs changed"], Files(encapsulated));
        string counter = File.ReadAllText(PathOf("Counter.cs"));
        Assert.True(counter.Contains("public int Count", StringComparison.Ordinal) && counter.Contains("public void Add() => Count++;", StringComparison.Ordinal), $"Counter.cs after Encapsulate Field:\n{counter}");
        Builds("Safe Delete, the member moves and the server's refactorings");

        UndoInSolutionView(window, "Cat.cs");
        Assert.StartsWith("Undo Push Members Down?", asked[^1], StringComparison.Ordinal);
        Assert.DoesNotContain("override string Sound", File.ReadAllText(PathOf("Cat.cs")), StringComparison.Ordinal);
    }

    /// <summary>An agent's rename, refactorings and code action each land in Local History as one change set named for what
    /// it did, holding every file it changed, moved, made or saved, as a refactoring run from the window does, where each
    /// file's write and each move made a set of its own, unnamed; and Move's options, described in the shape it takes, move
    /// the type where the one changed says, or as described into a file of its name.</summary>
    private async Task An_agents_rename_refactorings_and_code_action_each_land_in_local_history_as_one_change_set_named_for_what_it_did(McpClient client)
    {
        // What is nested under the class's file goes with it, as in the window.
        File.WriteAllText(PathOf("Calc.resx"), "<root />\n");
        await Call(client, McpTools.CodeRename, new() { ["symbol"] = "Shop.Calc", ["newName"] = "Calculator" });
        Assert.True(File.Exists(PathOf("Calculator.resx")) && !File.Exists(PathOf("Calc.resx")), "An agent's rename of a class left its .resx under the old name");
        await Call(client, McpTools.CodeRefactor, Place("change_signature", "Calculator.cs", File.ReadAllText(PathOf("Calculator.cs")), "int Sca", new
        {
            parameters = new object[] { new { from = "factor" }, new { from = "value" }, new { from = "unused" } },
        }));
        JsonElement spaced = (await Call(client, McpTools.CodeRefactor, Place("move", "OrderBook.cs", OrderBook, "class OrderBo"))).GetProperty("dialog").GetProperty("options");
        Assert.Equal(("OrderBook.cs", "Shop"), (spaced.GetProperty("file").GetString(), spaced.GetProperty("namespace").GetString()));
        await Call(client, McpTools.CodeRefactor, Place("move", "OrderBook.cs", OrderBook, "class OrderBo", new { file = "OrderBook.cs", @namespace = "Sales" }));
        Assert.Equal("using Shop;\n\n" + OrderBook.Replace("namespace Shop;", "namespace Sales;", StringComparison.Ordinal), File.ReadAllText(PathOf("OrderBook.cs")));
        JsonElement filed = (await Call(client, McpTools.CodeRefactor, Place("move", "Shapes.cs", Shapes, "class Circ"))).GetProperty("dialog").GetProperty("options");
        await Call(client, McpTools.CodeRefactor, Place("move", "Shapes.cs", Shapes, "class Circ", filed));
        Assert.True(File.Exists(PathOf("Circle.cs")) && !File.ReadAllText(PathOf("Shapes.cs")).Contains("Circle", StringComparison.Ordinal),
            $"Move's options sent back as described left Shapes.cs so:\n{File.ReadAllText(PathOf("Shapes.cs"))}");
        await Call(client, McpTools.CodeApplyFix, new() { ["path"] = "shelf.cs", ["line"] = 3, ["column"] = 14, ["title"] = "Fix name violation: Shelf" });

        JsonElement[] sets = [.. (await Call(client, McpTools.HistoryList)).GetProperty("rows").EnumerateArray().Take(5)];
        string listed = string.Join("\n", sets.Select(s => s.GetRawText()));
        Assert.True(sets.Select(s => s.GetProperty("title").GetString()).SequenceEqual(
            ["Fix name violation: Shelf", "Move Circle", "Move OrderBook", "Change Signature of Scale", "Rename Calc to Calculator"]), $"Local History's newest sets:\n{listed}");
        Assert.True(sets.Skip(1).Select(s => string.Join(", ", s.GetProperty("files").EnumerateArray().Select(f => f.GetString()).Order(StringComparer.Ordinal))).SequenceEqual(
            ["Circle.cs, Shapes.cs", "OrderBook.cs", "Calculator.cs, Till.cs", "Calc.cs, Calculator.cs, Calculator.resx, Order.cs, Report.cs, Till.cs"]), $"Local History's newest sets:\n{listed}");
        List<string> fixedFiles = [.. sets[0].GetProperty("files").EnumerateArray().Select(f => f.GetString()!)];
        Assert.True(fixedFiles.Contains("Stock.cs") && fixedFiles.All(f => f is "Stock.cs" || f.Equals("Shelf.cs", StringComparison.OrdinalIgnoreCase)),
            $"Local History's newest sets:\n{listed}");
    }

    /// <summary>An agent's rename of a symbol to the name it has says so and changes nothing, never "Renamed".</summary>
    private async Task An_agents_rename_to_the_name_a_symbol_has_says_it_has_it_and_changes_nothing(McpClient client, string program, string helper)
    {
        ResetShop(program, helper, ("Calc.cs", Calc), ("Till.cs", Till));
        string said = (await Call(client, McpTools.CodeRename, new() { ["symbol"] = "Shop.Calc.Scale", ["newName"] = "Scale" })).GetString()!;
        Assert.True(said == "Scale is its name already: nothing was renamed", $"A rename of Scale to Scale answered: {said}");
        Assert.Equal(Till, File.ReadAllText(Path.Combine(Folder, "Till.cs")));
    }

    /// <summary>An agent's Fix name violation on a class named like its file renames the file with it, in letter case alone,
    /// as Rename does, and Rename file to Crate.cs renames a file in letter case, each answer naming the rename, where the file
    /// kept its name under an answer saying it was applied; the language server takes each file under its new name, offering
    /// to rename it no more, where its project's load failed for good on the name it held already.</summary>
    private async Task An_agents_code_action_renaming_a_class_takes_its_file_along_and_one_renaming_a_file_in_letter_case_renames_it(McpClient client, string program, string helper)
    {
        ResetShop(program, helper, ("shelf.cs", "namespace Shop;\n\npublic class shelf\n{\n}\n"), ("Stock.cs", "namespace Shop;\n\npublic static class Stock\n{\n    public static shelf Open() => new shelf();\n}\n"),
            ("crate.cs", "namespace Shop;\n\npublic class Crate\n{\n}\n"));

        string named = (await Call(client, McpTools.CodeApplyFix, new() { ["path"] = "shelf.cs", ["line"] = 3, ["column"] = 14, ["title"] = "Fix name violation: Shelf" })).GetString()!;
        Assert.Equal("Applied 'Fix name violation: Shelf' to 2 files, renaming shelf.cs to Shelf.cs", named);
        string moved = (await Call(client, McpTools.CodeApplyFix, new() { ["path"] = "crate.cs", ["line"] = 3, ["column"] = 14, ["title"] = "Rename file to Crate.cs" })).GetString()!;
        Assert.Equal("Applied 'Rename file to Crate.cs', renaming crate.cs to Crate.cs", moved);

        Assert.Equal(["Crate.cs", "Shelf.cs"], Directory.GetFiles(Folder, "*.cs").Select(Path.GetFileName).OfType<string>()
            .Where(n => n.Equals("shelf.cs", StringComparison.OrdinalIgnoreCase) || n.Equals("crate.cs", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal));
        Assert.Equal("namespace Shop;\n\npublic class Shelf\n{\n}\n", File.ReadAllText(PathOf("Shelf.cs")));
        Assert.Contains("public static Shelf Open() => new Shelf();", File.ReadAllText(PathOf("Stock.cs")), StringComparison.Ordinal);
        foreach (string file in new[] { "Shelf.cs", "Crate.cs" })
        {
            List<string> offered = [];
            Assert.True(await Waiting.UntilAsync(async () =>
            {
                offered = [.. (await Call(client, McpTools.CodeFixes, new() { ["path"] = file, ["line"] = 3, ["column"] = 14 })).EnumerateArray().Select(a => a.GetString()!)];
                return !offered.Any(a => a.StartsWith("Rename file", StringComparison.Ordinal));
            }, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"The language server still holds {file} by its old name, offering: {string.Join("; ", offered)}{Said()}");
        }
    }

    private async Task An_agent_that_writes_a_file_and_at_once_changes_a_signature_or_renames_what_it_calls_has_the_change_made_in_what_it_wrote(McpClient client)
    {
        // Described first, so the server has read the files as the agent found them.
        await Call(client, McpTools.CodeRefactor, Place("change_signature", "Calc.cs", Calc, "int Sca"));

        // The agent's own write, then at once the change: the language server has yet to read the file again.
        string written = "// Written by the agent\n// a moment ago\n"
            + Report.Replace("Calc.Scale(1, 1, 1)", "Calc.Scale(1, 1, 1) * Calc.Scale(7, 8, 9)", StringComparison.Ordinal);
        File.WriteAllText(PathOf("Report.cs"), written);
        CallToolResult changing = await Result(client, McpTools.CodeRefactor, Place("change_signature", "Calc.cs", Calc, "int Sca", new
        {
            parameters = new object[] { new { from = "factor" }, new { from = "value" }, new { from = "unused" } },
        }));
        Assert.True(changing.IsError != true, $"Change Signature right after the agent wrote Report.cs answered: {Text(changing)}");
        Assert.Equal(written.Replace("Calc.Scale(7, 8, 9)", "Calc.Scale(8, 7, 9)", StringComparison.Ordinal), File.ReadAllText(PathOf("Report.cs")));

        string rewritten = "// And again\n" + File.ReadAllText(PathOf("Report.cs"));
        File.WriteAllText(PathOf("Report.cs"), rewritten);
        (int line, int column) = LineColumn(Calc, "Scale", Calc.IndexOf("Scale", StringComparison.Ordinal));
        CallToolResult renaming = await Result(client, McpTools.CodeRename, new() { ["path"] = "Calc.cs", ["line"] = line, ["column"] = column, ["newName"] = "Times" });
        Assert.True(renaming.IsError != true, $"A rename right after the agent wrote Report.cs answered: {Text(renaming)}");
        Assert.Equal(rewritten.Replace("Calc.Scale(", "Calc.Times(", StringComparison.Ordinal), File.ReadAllText(PathOf("Report.cs")));
        Assert.DoesNotContain("Scale", File.ReadAllText(PathOf("Till.cs")), StringComparison.Ordinal);
    }

    /// <summary>Change Signature passes a new parameter's value in every call of a method taking a params collection, the
    /// values spread out or passed as one, gives a cref the new parameters, and names each method group it cannot change
    /// with why (a delegate's, an event handler's): the delegate it makes no longer fits, which the agent would otherwise
    /// hear of only as the build breaks.</summary>
    private async Task An_agent_changing_a_signature_has_every_params_collection_call_changed_and_hears_of_each_method_group_left_as_it_was(McpClient client)
    {
        JsonElement summed = await Call(client, McpTools.CodeRefactor, Place("change_signature", "Summer.cs", Summer, "int Su", new
        {
            parameters = new object[] { new { type = "int", name = "start", callValue = "0" }, new { from = "label" }, new { from = "values" } },
        }));
        await Changed(client, ["Summer.cs changed", "Totals.cs changed"], summed);
        Assert.Empty(summed.GetProperty("notApplied").EnumerateArray());
        Assert.Equal(Totals.Replace("Summer.Sum(\"a\", 1, 2, 3) + Summer.Sum(\"b\", [4, 5]) + Summer.Sum(\"c\")",
            "Summer.Sum(0, \"a\", 1, 2, 3) + Summer.Sum(0, \"b\", [4, 5]) + Summer.Sum(0, \"c\")", StringComparison.Ordinal), File.ReadAllText(PathOf("Totals.cs")));

        JsonElement minted = await Call(client, McpTools.CodeRefactor, Place("change_signature", "Coins.cs", Coins, "Coin Mi", new
        {
            parameters = new object[] { new { from = "value" }, new { type = "int", name = "year", callValue = "2026" }, new { from = "metal" } },
        }));
        (int line, int column) = LineColumn(Purse, "Mint;", Purse.IndexOf("Mint;", StringComparison.Ordinal));
        const string why = "Coin.Mint as a Func<int, string, Coin>, which the new signature no longer fits";
        Assert.Equal([$"Purse.cs:{line}:{column}: {why}, so it was left as it is"], minted.GetProperty("notApplied").EnumerateArray().Select(n => n.GetString()));
        Assert.Equal($"Changed the signature of Coin.Mint in 2 files, but left 1 use as it was: Purse.cs:{line}, {why}", minted.GetProperty("said").GetString());
        Assert.Equal(Purse.Replace("Coin.Mint(1)", "Coin.Mint(1, 2026)", StringComparison.Ordinal), File.ReadAllText(PathOf("Purse.cs")));
        string coins = Coins.Replace("Mint(int, string)", "Mint(int, int, string)", StringComparison.Ordinal)
            .Replace("Mint(int value, string metal", "Mint(int value, int year, string metal", StringComparison.Ordinal);
        Assert.Equal(coins, File.ReadAllText(PathOf("Coins.cs")));

        JsonElement handled = await Call(client, McpTools.CodeRefactor, Place("change_signature", "Coins.cs", coins, "void OnDro", new { parameters = new object[] { new { from = "sender" } } }));
        (line, column) = LineColumn(Purse, "OnDropped;", Purse.IndexOf("OnDropped;", StringComparison.Ordinal));
        Assert.Equal([$"Purse.cs:{line}:{column}: Coin.OnDropped as an EventHandler, which the new signature no longer fits, so it was left as it is"],
            handled.GetProperty("notApplied").EnumerateArray().Select(n => n.GetString()));
        await Changed(client, ["Coins.cs changed"], handled);
    }

    /// <summary>Change Signature onto another member's name and parameter types (an overload's, or a parameter retyped to
    /// match one) is refused naming that member, nothing changed, and a change made says its files: else the build breaks. A
    /// type or value nested past what the parser is given is refused, the server answering on; a parameter renamed leaves its
    /// documentation's words as written, the tags following the new order, a removed one's gone and a new one's made, and a
    /// removed parameter the body still reads is said as left.</summary>
    private async Task An_agent_changing_a_signature_onto_another_members_or_nested_too_deeply_is_refused_saying_why_and_a_change_counts_the_files_it_changed(McpClient client, string program, string helper)
    {
        const string Tally = "namespace Shop;\n\npublic class Tally\n{\n    /// <summary>Adds b to a.</summary>\n    /// <param name=\"a\">The first.</param>\n"
            + "    /// <param name=\"b\">The second.</param>\n    public int Add(int a, int b)\n    {\n        return a + b;\n    }\n\n"
            + "    public int Multiply(int a, int b) => a * b;\n\n    public int Multiply(long a, int b) => (int)a * b;\n\n    public int Count;\n}\n";
        ResetShop(program, helper, ("Calc.cs", Calc), ("Till.cs", Till), ("Report.cs", Report), ("Tally.cs", Tally));

        CallToolResult renamed = await Result(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", Tally, "int Ad", new { name = "Multiply" }));
        Assert.True(renamed.IsError == true && Text(renamed).Contains("Tally already has Tally.Multiply(int a, int b), whose name and parameter types the new signature of method 'Tally.Add' would take", StringComparison.Ordinal),
            $"Change Signature renaming Add(int, int) to Multiply beside Multiply(int, int) answered: {Text(renamed)}");
        CallToolResult retyped = await Result(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", Tally, "int Multiply(int", new
        {
            parameters = new object[] { new { from = "a", type = "long" }, new { from = "b" } },
        }));
        Assert.True(retyped.IsError == true && Text(retyped).Contains("Tally already has Tally.Multiply(long a, int b)", StringComparison.Ordinal),
            $"Change Signature retyping Multiply(int, int)'s first parameter to long beside Multiply(long, int) answered: {Text(retyped)}");
        CallToolResult field = await Result(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", Tally, "int Ad", new { name = "Count" }));
        Assert.True(field.IsError == true && Text(field).Contains("Tally already has the field Tally.Count, whose name the new signature of method 'Tally.Add' would take", StringComparison.Ordinal),
            $"Change Signature renaming Add to Count beside the field Count answered: {Text(field)}");
        string deepType = string.Concat(Enumerable.Repeat("List<", 1100)) + "int" + new string('>', 1100);
        CallToolResult deep = await Result(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", Tally, "int Ad", new
        {
            parameters = new object[] { new { from = "a", type = deepType }, new { from = "b" } },
        }));
        Assert.True(deep.IsError == true && Text(deep).Contains("A parameter's type is nested too deeply to read", StringComparison.Ordinal),
            $"Change Signature retyping a parameter to a type nested 1100 deep, which would end the language server, answered: {Text(deep)}");
        CallToolResult deepValue = await Result(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", Tally, "int Ad", new
        {
            parameters = new object[] { new { from = "a" }, new { from = "b", defaultValue = new string('(', 1100) + "1" + new string(')', 1100) } },
        }));
        Assert.True(deepValue.IsError == true && Text(deepValue).Contains("A parameter's value is nested too deeply to read", StringComparison.Ordinal),
            $"Change Signature giving a parameter a default value nested 1100 deep answered: {Text(deepValue)}");
        // As deep as the server reads a type, which the parameter's declaration takes a level deeper.
        string limitType = string.Concat(Enumerable.Repeat("List<", 1000)) + "int" + new string('>', 1000);
        CallToolResult atLimit = await Result(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", Tally, "int Ad", new
        {
            parameters = new object[] { new { from = "a", type = limitType }, new { from = "b" } },
        }));
        Assert.True(atLimit.IsError == true && Text(atLimit).Contains("A parameter is nested too deeply to read", StringComparison.Ordinal)
            && !Text(atLimit).Contains("failed", StringComparison.Ordinal),
            $"Change Signature retyping a parameter to a type nested 1000 deep, which its declaration takes past what the parser is given, answered: {Text(atLimit)}");
        // A parameter's row is checked as it reads: its type before its name.
        CallToolResult unwritten = await Result(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", Tally, "int Ad", new
        {
            parameters = new object[] { new { from = "a" }, new { from = "b" }, new { type = "int[", name = "2nd", callValue = "0" } },
        }));
        Assert.True(unwritten.IsError == true && Text(unwritten).Contains("A parameter has an invalid type", StringComparison.Ordinal),
            $"Change Signature adding a parameter whose type and name are both wrong answered: {Text(unwritten)}");
        Assert.Equal(Tally, File.ReadAllText(PathOf("Tally.cs")));
        const string Twins = "namespace Shop;\n\npublic class Twins\n{\n    public int Of(int a) => a;\n\n    public int Of(int b) => b;\n}\n";
        Write("Twins.cs", Twins);
        CallToolResult twin = await Result(client, McpTools.CodeRefactor, Place("change_signature", "Twins.cs", Twins, "int Of(int b", new
        {
            parameters = new object[] { new { from = "b", name = "c" } },
        }));
        Assert.True(twin.IsError == true && Text(twin).Contains("Twins already has Twins.Of(int a) with the parameter types of method 'Twins.Of': Change Signature cannot tell the two apart", StringComparison.Ordinal),
            $"Change Signature of one of two methods declared alike answered: {Text(twin)}");
        Assert.Equal(Twins, File.ReadAllText(PathOf("Twins.cs")));

        JsonElement changed = await Call(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", Tally, "int Ad", new
        {
            name = "Sum",
            parameters = new object[] { new { from = "b", name = "second" }, new { from = "a", name = "first" } },
        }));
        await Changed(client, ["Tally.cs changed"], changed);
        Assert.Equal("Changed the signature of Tally.Sum in 1 file", changed.GetProperty("said").GetString());
        string summed = File.ReadAllText(PathOf("Tally.cs"));
        // The comment's words stay as written, as Rename leaves them: only its tags name the parameters, in their new order.
        Assert.Contains("    /// <summary>Adds b to a.</summary>\n    /// <param name=\"second\">The second.</param>\n    /// <param name=\"first\">The first.</param>\n"
            + "    public int Sum(int second, int first)\n    {\n        return first + second;", summed, StringComparison.Ordinal);

        // A parameter removed takes its tag with it and a new one gets one, its read in the body said as left, as a call left is.
        JsonElement removed = await Call(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", summed, "int Su", new
        {
            parameters = new object[] { new { from = "second" }, new { type = "int", name = "third", callValue = "0" } },
        }));
        (int line, int column) = LineColumn(summed, "first + second", summed.IndexOf("first + second", StringComparison.Ordinal));
        const string why = "a use of the parameter 'first', which the new signature of Tally.Sum removes";
        Assert.Equal([$"Tally.cs:{line}:{column}: {why}, so it was left as it is"], removed.GetProperty("notApplied").EnumerateArray().Select(n => n.GetString()));
        Assert.Equal($"Changed the signature of Tally.Sum in 1 file, but left 1 use as it was: Tally.cs:{line}, {why}", removed.GetProperty("said").GetString());
        Assert.Contains("    /// <summary>Adds b to a.</summary>\n    /// <param name=\"second\">The second.</param>\n    /// <param name=\"third\"></param>\n"
            + "    public int Sum(int second, int third)\n", File.ReadAllText(PathOf("Tally.cs")), StringComparison.Ordinal);
    }

    /// <summary>Push Members Down gives a method to a derived class that declares only another overload of it, and Pull
    /// Members Up takes one variable of a field declaring two as a field of its own, the other staying: no member is lost
    /// on the way, so the project still builds.</summary>
    private async Task An_agent_pushing_down_an_overload_or_pulling_up_one_of_two_fields_finds_each_where_it_went(McpClient client, string program, string helper)
    {
        const string Shape = "namespace Shop;\n\npublic class Shape\n{\n    public string Name(string prefix) => prefix + \"shape\";\n}\n";
        const string Square = "namespace Shop;\n\npublic class Square : Shape\n{\n    public int a, b;\n\n    public string Name(int sides) => $\"{sides}\";\n}\n";
        ResetShop(program, helper, ("Shape.cs", Shape), ("Square.cs", Square));

        JsonElement pushed = await Call(client, McpTools.CodeRefactor, Place("push_members_down", "Shape.cs", Shape, "class Sha", new { members = new[] { "Name(string): string" } }));
        await Changed(client, ["Shape.cs changed", "Square.cs changed"], pushed);
        string square = File.ReadAllText(PathOf("Square.cs"));
        Assert.True(square.Contains("    public string Name(string prefix) => prefix + \"shape\";\n", StringComparison.Ordinal)
            && square.Contains("    public string Name(int sides) => $\"{sides}\";\n", StringComparison.Ordinal),
            $"Pushing Name(string) down into a class declaring Name(int) left it so:\n{square}");
        Assert.DoesNotContain("Name(", File.ReadAllText(PathOf("Shape.cs")), StringComparison.Ordinal);

        JsonElement pulled = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Square.cs", square, "class Squ", new { members = new[] { "a" } }));
        await Changed(client, ["Shape.cs changed", "Square.cs changed"], pulled);
        string shape = File.ReadAllText(PathOf("Shape.cs"));
        square = File.ReadAllText(PathOf("Square.cs"));
        Assert.True(shape.Contains("    public int a;\n", StringComparison.Ordinal) && square.Contains("    public int b;\n", StringComparison.Ordinal)
            && !square.Contains(" a,", StringComparison.Ordinal), $"Pulling a of 'int a, b;' up left Shape.cs so:\n{shape}\nand Square.cs so:\n{square}");
        await Compiles(client, "the members moved");
    }

    /// <summary>Pull Members Up of an override of the base's abstract member puts it in place of that declaration, made
    /// virtual, the other class's override standing; one the base declares with a body of its own, or one using what stays
    /// below, is refused with why, nothing changed, and goes once pulled up with what it uses, the project building.</summary>
    private async Task An_agent_pulling_up_an_override_or_a_member_using_one_left_behind_finds_it_in_place_or_refused(McpClient client, string program, string helper)
    {
        const string Shape = "namespace Shop;\n\npublic abstract class Shape\n{\n    public abstract string Label();\n\n    public virtual string Kind() => \"shape\";\n}\n";
        const string Square = "namespace Shop;\n\npublic class Square : Shape\n{\n    public double Side { get; set; }\n\n    /// <summary>The square's label.</summary>\n"
            + "    public override string Label() => \"square\";\n\n    public override string Kind() => \"square\";\n\n    public double Half() => Side / 2;\n}\n";
        const string Circle = "namespace Shop;\n\npublic class Circle : Shape\n{\n    public override string Label() => \"circle\";\n}\n";
        ResetShop(program, helper, ("Shape.cs", Shape), ("Square.cs", Square), ("Circle.cs", Circle));

        foreach ((string member, string said) in new[]
        {
            ("Kind", "'Shape' already declares Kind(): string"),
            ("Half", "'Half' uses 'Side', which stays in 'Square': pull it up with 'Half'"),
        })
        {
            CallToolResult refused = await Result(client, McpTools.CodeRefactor, Place("pull_members_up", "Square.cs", Square, "class Squ", new { members = new[] { member } }));
            Assert.True(refused.IsError == true && Text(refused).Contains(said, StringComparison.Ordinal), $"Pulling {member} up into Shape answered: {Text(refused)}");
            Assert.Equal(Shape, File.ReadAllText(PathOf("Shape.cs")));
            Assert.Equal(Square, File.ReadAllText(PathOf("Square.cs")));
        }

        JsonElement replaced = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Square.cs", Square, "class Squ", new { members = new[] { "Label" } }));
        await Changed(client, ["Shape.cs changed", "Square.cs changed"], replaced);
        string shape = File.ReadAllText(PathOf("Shape.cs"));
        string square = File.ReadAllText(PathOf("Square.cs"));
        Assert.True(shape == Shape.Replace("    public abstract string Label();", "    /// <summary>The square's label.</summary>\n    public virtual string Label() => \"square\";", StringComparison.Ordinal)
            && square == Square.Replace("    /// <summary>The square's label.</summary>\n    public override string Label() => \"square\";\n\n", string.Empty, StringComparison.Ordinal),
            $"Pulling up Square's override of the abstract Label left Shape.cs so:\n{shape}\nand Square.cs so:\n{square}");

        JsonElement pulled = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Square.cs", square, "class Squ", new { members = new[] { "Side", "Half" } }));
        await Changed(client, ["Shape.cs changed", "Square.cs changed"], pulled);
        shape = File.ReadAllText(PathOf("Shape.cs"));
        square = File.ReadAllText(PathOf("Square.cs"));
        Assert.True(shape.Contains("    public double Side { get; set; }\n", StringComparison.Ordinal) && shape.Contains("    public double Half() => Side / 2;\n", StringComparison.Ordinal)
            && !square.Contains("Side", StringComparison.Ordinal), $"Pulling Half up with the Side it uses left Shape.cs so:\n{shape}\nand Square.cs so:\n{square}");
        await Compiles(client, "an override and a member with what it uses were pulled up");
    }

    /// <summary>Push Members Down of a member the base's own code still calls, one a class not chosen calls as its own, or one
    /// reached through the base's type (in top-level statements too, named as the Debug window names them), is refused
    /// naming each use, nothing changed; members nothing left behind uses go, the chosen class's override of one becoming
    /// its own virtual member, and the project builds.</summary>
    private async Task An_agent_pushing_down_a_member_still_used_where_it_would_be_gone_finds_it_refused(McpClient client, string program, string helper)
    {
        const string Shape = "namespace Shop;\n\npublic class Shape\n{\n    public virtual string Describe() => \"shape\";\n\n    public string Summary() => Describe() + \"!\";\n\n"
            + "    public string Label() => \"label\";\n\n    public int Corners() => 0;\n\n    public virtual int Sides() => 0;\n\n    public string Badge() => \"badge\";\n\n"
            + "    public string Name() => \"shape\";\n}\n";
        const string Square = "namespace Shop;\n\npublic class Square : Shape\n{\n    public override string Describe() => \"square\";\n\n    public override int Sides() => 4;\n\n"
            + "    public string Tag() => Badge() + Sides();\n}\n";
        const string Circle = "namespace Shop;\n\npublic class Circle : Shape\n{\n    public string Show(Shape other) => Label() + other.Corners();\n}\n";
        const string Program = "Console.WriteLine(new Shop.Shape().Name());\n";
        ResetShop(program, helper, ("Shape.cs", Shape), ("Square.cs", Square), ("Circle.cs", Circle), ("Program.cs", Program));

        foreach ((string member, string said) in new[]
        {
            ("Describe", "'Describe' would be gone from code still using it: Shape.Summary in Shape.cs, through 'Shape'"),
            ("Label", "'Label' would be gone from code still using it: Circle.Show in Circle.cs, through 'Circle': push it down to 'Circle' too"),
            ("Corners", "'Corners' would be gone from code still using it: Circle.Show in Circle.cs, through 'Shape'"),
            ("Name", "'Name' would be gone from code still using it: Program (top-level statements) in Program.cs, through 'Shape'"),
        })
        {
            CallToolResult refused = await Result(client, McpTools.CodeRefactor, Place("push_members_down", "Shape.cs", Shape, "class Sha", new { targets = new[] { "Square" }, members = new[] { member } }));
            Assert.True(refused.IsError == true && Text(refused).Contains(said, StringComparison.Ordinal), $"Pushing {member} down into Square answered: {Text(refused)}");
            Assert.Equal(Shape, File.ReadAllText(PathOf("Shape.cs")));
            Assert.Equal(Square, File.ReadAllText(PathOf("Square.cs")));
            Assert.Equal(Circle, File.ReadAllText(PathOf("Circle.cs")));
        }

        JsonElement pushed = await Call(client, McpTools.CodeRefactor, Place("push_members_down", "Shape.cs", Shape, "class Sha", new { targets = new[] { "Square" }, members = new[] { "Sides", "Badge" } }));
        await Changed(client, ["Shape.cs changed", "Square.cs changed"], pushed);
        string shape = File.ReadAllText(PathOf("Shape.cs"));
        string square = File.ReadAllText(PathOf("Square.cs"));
        Assert.True(!shape.Contains("Sides", StringComparison.Ordinal) && !shape.Contains("Badge", StringComparison.Ordinal)
            && square.Contains("    public virtual int Sides() => 4;\n", StringComparison.Ordinal) && square.Contains("    public string Badge() => \"badge\";\n", StringComparison.Ordinal),
            $"Pushing Sides and Badge down into Square left Shape.cs so:\n{shape}\nand Square.cs so:\n{square}");
        await Compiles(client, "members nothing left behind uses were pushed down");
    }

    /// <summary>Push Members Down of a member the base implements an interface with, or a class not chosen does, is refused
    /// naming the interface, nothing changed; kept abstract in the base, which becomes abstract, it goes, and the project
    /// builds.</summary>
    private async Task An_agent_pushing_down_a_member_implementing_an_interface_finds_it_refused_unless_kept_abstract(McpClient client, string program, string helper)
    {
        const string Shape = "namespace Shop;\n\npublic interface IDescribable\n{\n    string Describe();\n}\n\npublic interface INamed\n{\n    string Name();\n}\n\n"
            + "public class Shape : IDescribable\n{\n    public string Describe() => \"shape\";\n\n    public string Name() => \"name\";\n}\n";
        const string Square = "namespace Shop;\n\npublic class Square : Shape\n{\n}\n";
        const string Circle = "namespace Shop;\n\npublic class Circle : Shape, INamed\n{\n}\n";
        ResetShop(program, helper, ("Shape.cs", Shape), ("Square.cs", Square), ("Circle.cs", Circle));

        foreach ((string member, string[] targets, string said) in new[]
        {
            ("Describe", new[] { "Square", "Circle" }, "'Shape' implements IDescribable with Describe(): string, which it would no longer have: keep it abstract in 'Shape'"),
            ("Name", new[] { "Square" }, "'Circle' implements INamed with Name(): string, which it would no longer have: push it down to 'Circle' too"),
        })
        {
            CallToolResult refused = await Result(client, McpTools.CodeRefactor, Place("push_members_down", "Shape.cs", Shape, "class Sha", new { targets, members = new[] { member } }));
            Assert.True(refused.IsError == true && Text(refused).Contains(said, StringComparison.Ordinal), $"Pushing {member} down answered: {Text(refused)}");
            Assert.Equal(Shape, File.ReadAllText(PathOf("Shape.cs")));
            Assert.Equal(Square, File.ReadAllText(PathOf("Square.cs")));
            Assert.Equal(Circle, File.ReadAllText(PathOf("Circle.cs")));
        }

        JsonElement pushed = await Call(client, McpTools.CodeRefactor, Place("push_members_down", "Shape.cs", Shape, "class Sha",
            new { targets = new[] { "Square", "Circle" }, members = new[] { "Describe" }, @abstract = new[] { "Describe" } }));
        await Changed(client, ["Circle.cs changed", "Shape.cs changed", "Square.cs changed"], pushed);
        string shape = File.ReadAllText(PathOf("Shape.cs"));
        string square = File.ReadAllText(PathOf("Square.cs"));
        Assert.True(shape.Contains("public abstract class Shape : IDescribable", StringComparison.Ordinal) && shape.Contains("    public abstract string Describe();\n", StringComparison.Ordinal)
            && square.Contains("    public override string Describe() => \"shape\";\n", StringComparison.Ordinal),
            $"Pushing Describe down kept abstract left Shape.cs so:\n{shape}\nand Square.cs so:\n{square}");
        await Compiles(client, "a member implementing an interface was pushed down kept abstract");
    }

    /// <summary>Pull Members Up of an override of an abstract member, kept abstract in a class between, declares it there
    /// as an abstract override, the class below keeping its body, and the project builds.</summary>
    private async Task An_agent_pulling_up_an_override_kept_abstract_finds_it_still_an_override_and_the_project_building(McpClient client, string program, string helper)
    {
        const string Shape = "namespace Shop;\n\npublic abstract class Shape\n{\n    public abstract double Area();\n}\n";
        const string Polygon = "namespace Shop;\n\npublic abstract class Polygon : Shape\n{\n}\n\npublic class Square : Polygon\n{\n    public override double Area() => 4;\n}\n";
        ResetShop(program, helper, ("Shape.cs", Shape), ("Polygon.cs", Polygon));

        JsonElement pulled = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Polygon.cs", Polygon, "class Squ",
            new { target = "Polygon", members = new[] { "Area" }, @abstract = new[] { "Area" } }));
        await Changed(client, ["Polygon.cs changed"], pulled);
        string polygon = File.ReadAllText(PathOf("Polygon.cs"));
        Assert.True(polygon == Polygon.Replace("Shape\n{\n}", "Shape\n{\n    public abstract override double Area();\n}", StringComparison.Ordinal),
            $"Pulling Square's override of Shape's abstract Area up to Polygon kept abstract left Polygon.cs so:\n{polygon}");
        Assert.Equal(Shape, File.ReadAllText(PathOf("Shape.cs")));
        await Compiles(client, "an override was pulled up kept abstract");
    }

    /// <summary>Pull Members Up that would declare a member abstract in a class, kept abstract or abstract already, is refused
    /// naming each class below it, not abstract, that would lack it, nothing changed; where none would, an abstract member
    /// moved makes the class abstract, one kept abstract stays an abstract override below, and the project builds.</summary>
    private async Task An_agent_pulling_up_a_member_abstract_where_a_class_beside_would_lack_it_finds_it_refused_naming_each(McpClient client, string program, string helper)
    {
        const string Shape = "namespace Shop;\n\npublic abstract class Shape\n{\n}\n\npublic class Solid : Shape\n{\n}\n";
        const string Square = "namespace Shop;\n\npublic class Square : Shape\n{\n    public double Area() => 4;\n}\n\npublic class Cube : Square\n{\n}\n";
        const string Circle = "namespace Shop;\n\npublic class Circle : Shape\n{\n}\n\npublic abstract class Curve : Shape\n{\n}\n\npublic class Oval : Curve\n{\n}\n";
        const string Polygon = "namespace Shop;\n\npublic abstract class Polygon : Shape\n{\n    public abstract double Perimeter();\n}\n\n"
            + "public class Hexagon : Polygon\n{\n    public override double Perimeter() => 6;\n}\n";
        const string Prism = "namespace Shop;\n\npublic abstract class Prism : Solid\n{\n    public abstract int Faces();\n\n    public abstract double Volume();\n}\n\n"
            + "public class Box : Prism\n{\n    public override int Faces() => 6;\n\n    public override double Volume() => 8;\n}\n";
        (string Name, string Text)[] files = [("Shape.cs", Shape), ("Square.cs", Square), ("Circle.cs", Circle), ("Polygon.cs", Polygon), ("Prism.cs", Prism)];
        ResetShop(program, helper, files);

        foreach ((string file, string text, string at, object options, string said) in new (string, string, string, object, string)[]
        {
            ("Square.cs", Square, "class Squ", new { target = "Shape", members = new[] { "Area" }, @abstract = new[] { "Area" } },
                "'Box', 'Circle', 'Hexagon', 'Oval' and 'Solid' would not implement Area(): double, kept abstract in 'Shape'"),
            ("Polygon.cs", Polygon, "class Pol", new { target = "Shape", members = new[] { "Perimeter" } },
                "'Box', 'Circle', 'Cube', 'Oval', 'Solid' and 'Square' would not implement Perimeter(): double, abstract in 'Shape'"),
        })
        {
            CallToolResult refused = await Result(client, McpTools.CodeRefactor, Place("pull_members_up", file, text, at, options));
            Assert.True(refused.IsError == true && Text(refused).Contains(said, StringComparison.Ordinal), $"Pulling up from {file} answered: {Text(refused)}");
            foreach ((string name, string written) in files)
            {
                Assert.True(File.ReadAllText(PathOf(name)) == written, $"Pulling up from {file}, refused, changed {name}:\n{File.ReadAllText(PathOf(name))}");
            }
        }

        JsonElement moved = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Prism.cs", Prism, "class Pri", new { target = "Solid", members = new[] { "Faces" } }));
        await Changed(client, ["Prism.cs changed", "Shape.cs changed"], moved);
        string prism = File.ReadAllText(PathOf("Prism.cs"));
        JsonElement kept = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Prism.cs", prism, "class Pri",
            new { target = "Solid", members = new[] { "Volume" }, @abstract = new[] { "Volume" } }));
        await Changed(client, ["Prism.cs changed", "Shape.cs changed"], kept);
        string shape = File.ReadAllText(PathOf("Shape.cs"));
        prism = File.ReadAllText(PathOf("Prism.cs"));
        Assert.True(shape.Contains("public abstract class Solid : Shape\n{\n    public abstract int Faces();\n", StringComparison.Ordinal)
            && shape.Contains("public abstract double Volume();", StringComparison.Ordinal),
            $"Pulling Prism's abstract Faces and Volume up to the class Solid left Shape.cs so:\n{shape}");
        Assert.True(prism.Contains("public abstract override double Volume();", StringComparison.Ordinal) && !prism.Contains("Faces();", StringComparison.Ordinal),
            $"Pulling Prism's abstract Faces and Volume up to Solid left Prism.cs so:\n{prism}");
        await Compiles(client, "abstract members were pulled up");
    }

    /// <summary>Pull Members Up to a generic base as the class names it, an interface or a class given a type of its own or
    /// one of the class's type parameters: the member goes there with the class's type parameters written as the base's
    /// own, and the project builds; an override of the base's abstract member it gives another type is refused, nothing
    /// changed.</summary>
    private async Task An_agent_pulling_members_up_to_a_generic_base_finds_them_written_as_the_base_names_its_types_and_the_project_building(McpClient client, string program, string helper)
    {
        const string Contracts = "namespace Shop;\n\npublic interface IShape<T>\n{\n}\n\npublic interface IMeasured<T>\n{\n}\n\npublic class Base<T>\n{\n}\n\n"
            + "public abstract class Store<T>\n{\n    public abstract T Get();\n}\n";
        const string Tile = "namespace Shop;\n\npublic class Tile : Base<string>, IShape<int>\n{\n    public int Area() => 1;\n\n"
            + "    public string Label(string name) => name.ToUpperInvariant();\n}\n\npublic class Shelf : Store<string>\n{\n    public override string Get() => \"tin\";\n}\n";
        const string Box = "namespace Shop;\n\npublic class Box<U> : Base<U>, IMeasured<U>\n{\n    public U Kept(U value) => value;\n\n    public U Measure() => default!;\n}\n";
        (string Name, string Text)[] files = [("Contracts.cs", Contracts), ("Tile.cs", Tile), ("Box.cs", Box)];
        ResetShop(program, helper, files);

        JsonElement described = (await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Tile.cs", Tile, "class Til"))).GetProperty("dialog");
        Assert.Equal(["Base<string>", "IShape<int>"], described.GetProperty("bases").EnumerateArray().Select(b => b.GetProperty("text").GetString()));
        CallToolResult refused = await Result(client, McpTools.CodeRefactor, Place("pull_members_up", "Tile.cs", Tile, "class She", new { target = "Store<string>", members = new[] { "Get" } }));
        Assert.True(refused.IsError == true && Text(refused).Contains("'Get' overrides Get(): T as 'Store<string>' gives it", StringComparison.Ordinal),
            $"Pulling Shelf's Get up to Store<string> answered: {Text(refused)}");
        foreach ((string name, string written) in files)
        {
            Assert.True(File.ReadAllText(PathOf(name)) == written, $"Pulling Shelf's Get up to Store<string>, refused, changed {name}:\n{File.ReadAllText(PathOf(name))}");
        }

        JsonElement shaped = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Tile.cs", Tile, "class Til", new { target = "IShape<int>", members = new[] { "Area" } }));
        await Changed(client, ["Contracts.cs changed"], shaped);
        JsonElement labelled = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Tile.cs", Tile, "class Til", new { target = "Base<string>", members = new[] { "Label" } }));
        await Changed(client, ["Contracts.cs changed", "Tile.cs changed"], labelled);
        JsonElement kept = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Box.cs", Box, "class Bo", new { target = "Base<U>", members = new[] { "Kept" } }));
        await Changed(client, ["Box.cs changed", "Contracts.cs changed"], kept);
        JsonElement measured = await Call(client, McpTools.CodeRefactor, Place("pull_members_up", "Box.cs", File.ReadAllText(PathOf("Box.cs")), "class Bo",
            new { target = "IMeasured<U>", members = new[] { "Measure" } }));
        await Changed(client, ["Contracts.cs changed"], measured);
        string contracts = File.ReadAllText(PathOf("Contracts.cs"));
        string pulled = Contracts.Replace("IShape<T>\n{\n}", "IShape<T>\n{\n    int Area();\n}", StringComparison.Ordinal)
            .Replace("IMeasured<T>\n{\n}", "IMeasured<T>\n{\n    T Measure();\n}", StringComparison.Ordinal)
            .Replace("Base<T>\n{\n}", "Base<T>\n{\n    public string Label(string name) => name.ToUpperInvariant();\n\n    public T Kept(T value) => value;\n}", StringComparison.Ordinal);
        Assert.True(contracts == pulled, $"Pulling members up to IShape<int>, Base<string>, Base<U> and IMeasured<U> left Contracts.cs so:\n{contracts}");
        await Compiles(client, "members were pulled up to generic bases");
    }

    /// <summary>Pull Members Up of an abstract member into a class that is not abstract, or Push Members Down of one kept
    /// abstract there, is refused where code makes that class, naming each member that does, nothing changed.</summary>
    private async Task An_agent_making_a_class_abstract_that_code_makes_finds_it_refused_naming_each_place(McpClient client, string program, string helper)
    {
        const string Shape = "namespace Shop;\n\npublic class Shape\n{\n    public virtual int Sides() => 0;\n}\n";
        const string Polygon = "namespace Shop;\n\npublic abstract class Polygon : Shape\n{\n    public abstract double Perimeter();\n}\n\n"
            + "public class Hexagon : Polygon\n{\n    public override double Perimeter() => 6;\n}\n";
        const string Use = "namespace Shop;\n\npublic static class Use\n{\n    public static Shape Made() => new Shape();\n\n"
            + "    public static Shape Typed()\n    {\n        Shape shape = new();\n        return shape;\n    }\n\n"
            + "    public static T Make<T>() where T : new() => new T();\n\n    public static Shape Given() => Make<Shape>();\n}\n";
        (string Name, string Text)[] files = [("Shape.cs", Shape), ("Polygon.cs", Polygon), ("Use.cs", Use)];
        ResetShop(program, helper, files);

        foreach ((string kind, string file, string text, string at, object options) in new (string, string, string, string, object)[]
        {
            ("pull_members_up", "Polygon.cs", Polygon, "class Pol", new { target = "Shape", members = new[] { "Perimeter" } }),
            ("push_members_down", "Shape.cs", Shape, "class Sha", new { members = new[] { "Sides" }, @abstract = new[] { "Sides" } }),
        })
        {
            CallToolResult refused = await Result(client, McpTools.CodeRefactor, Place(kind, file, text, at, options));
            Assert.True(refused.IsError == true && Text(refused).Contains("'Shape' would be made abstract, but code makes one: Use.Given in Use.cs; Use.Made in Use.cs; Use.Typed in Use.cs",
                StringComparison.Ordinal), $"{kind} from {file} answered: {Text(refused)}");
            foreach ((string name, string written) in files)
            {
                Assert.True(File.ReadAllText(PathOf(name)) == written, $"{kind} from {file}, refused, changed {name}:\n{File.ReadAllText(PathOf(name))}");
            }
        }
    }

    /// <summary>A refactoring made a moment after Git changed or deleted files outside the IDE acts on the files as they are on
    /// disk: Push Members Down again right after a reset put its files back gives each class the member the reset took from
    /// it, and a rename right after a file using the member was deleted renames it everywhere else, the project building.</summary>
    private async Task An_agent_refactoring_right_after_git_changed_and_deleted_files_finds_it_acting_on_the_files_as_they_are(McpClient client, string program, string helper)
    {
        const string Shape = "namespace Shop;\n\npublic abstract class Shape\n{\n    public abstract double Area();\n}\n";
        const string Polygon = "namespace Shop;\n\npublic abstract class Polygon : Shape\n{\n    public override double Area() => 0;\n}\n";
        const string Square = "namespace Shop;\n\npublic class Square : Polygon\n{\n}\n";
        const string Hexagon = "namespace Shop;\n\npublic class Hexagon : Polygon\n{\n}\n";
        const string Circle = "namespace Shop;\n\npublic class Circle : Polygon\n{\n    public override double Area() => 3;\n}\n";
        ResetShop(program, helper, ("Shape.cs", Shape), ("Polygon.cs", Polygon), ("Square.cs", Square), ("Hexagon.cs", Hexagon), ("Circle.cs", Circle), (".gitignore", "bin/\nobj/\n"));
        await TestGit.InitAsync(Folder);
        Dictionary<string, object?> push = Place("push_members_down", "Polygon.cs", Polygon, "class Pol", new { targets = new[] { "Square", "Hexagon" }, members = new[] { "Area" } });
        string[] pushed = ["Hexagon.cs changed", "Polygon.cs changed", "Square.cs changed"];
        Assert.Equal(pushed, Files(await Call(client, McpTools.CodeRefactor, push)));
        // The server reads Square.cs as pushed, so the reset is what it has yet to hear.
        string uses = string.Empty;
        Assert.True(await Waiting.UntilAsync(async () => (uses = Text(await Call(client, McpTools.CodeUsages, new() { ["symbol"] = "Shape.Area" }))).Contains("Square.cs", StringComparison.Ordinal),
            TimeSpan.FromSeconds(30), Cancel, TimeSpan.FromMilliseconds(100)), $"The language server never read the Area pushed down into Square.cs: {uses}");

        await TestGit.RunAsync(Folder, "reset", "-q", "--hard");
        JsonElement again = await Call(client, McpTools.CodeRefactor, push);
        string square = File.ReadAllText(PathOf("Square.cs"));
        Assert.True(Files(again).SequenceEqual(pushed) && square == Square.Replace("{\n}", "{\n    public override double Area() => 0;\n}", StringComparison.Ordinal),
            $"Pushing Area down right after git reset --hard put the files back answered {again}, leaving Square.cs so:\n{square}");

        await TestGit.RunAsync(Folder, "rm", "-q", "Circle.cs");
        (int line, int column) = LineColumn(Shape, "Area", Shape.IndexOf("Area", StringComparison.Ordinal));
        CallToolResult renamed = await Result(client, McpTools.CodeRename, new() { ["path"] = "Shape.cs", ["line"] = line, ["column"] = column, ["newName"] = "Size" });
        string hexagon = File.ReadAllText(PathOf("Hexagon.cs"));
        Assert.True(renamed.IsError != true && !File.Exists(PathOf("Circle.cs")) && File.ReadAllText(PathOf("Shape.cs")).Contains("abstract double Size();", StringComparison.Ordinal)
            && hexagon.Contains("override double Size() => 0;", StringComparison.Ordinal),
            $"Renaming Area right after git rm Circle.cs answered: {Text(renamed)}, Circle.cs {(File.Exists(PathOf("Circle.cs")) ? "there again" : "gone")} and Hexagon.cs so:\n{hexagon}");
        await Compiles(client, "refactorings right after git changed and deleted files");
    }

    /// <summary>Extract Interface from a class whose type parameter a member uses is constrained by another the members do
    /// not name: the interface declares both, so the constraint it copies names a type parameter of its own.</summary>
    private async Task An_agent_extracting_an_interface_has_it_declare_every_type_parameter_its_constraints_name(McpClient client, string program, string helper)
    {
        const string Holder = "namespace Shop;\n\npublic class Holder<T, U, V> where T : U\n{\n    public T Keep(T value) => value;\n\n    public V Other(V value) => value;\n}\n";
        ResetShop(program, helper, ("Holder.cs", Holder));

        JsonElement extracted = await Call(client, McpTools.CodeRefactor, Place("extract_interface", "Holder.cs", Holder, "class Hol", new { members = new[] { "Keep" } }));
        await Changed(client, ["Holder.cs changed", "IHolder.cs created"], extracted);
        Assert.Equal("namespace Shop;\n\npublic interface IHolder<T, U> where T : U\n{\n    T Keep(T value);\n}\n", File.ReadAllText(PathOf("IHolder.cs")).ReplaceLineEndings("\n"));
        Assert.Equal(Holder.Replace("Holder<T, U, V> where", "Holder<T, U, V> : IHolder<T, U> where", StringComparison.Ordinal), File.ReadAllText(PathOf("Holder.cs")));
        await Compiles(client, "the interface was extracted");
    }

    /// <summary>Extract Interface and Move in a project that names its files one by one give the file each makes its item, so
    /// the project builds with the interface and the type in it (#3154).</summary>
    private async Task An_agents_refactoring_that_makes_a_file_in_a_project_that_names_its_files_gives_it_its_item()
    {
        await TakeFolderAsync();
        string project = Assert.Single(Directory.GetFiles(Folder, "*.csproj"));
        string names = string.Concat(Directory.GetFiles(Folder, "*.cs").Select(Path.GetFileName).Concat(["Order.cs", "Shapes.cs", "Calc.cs"]).Distinct().Order(StringComparer.Ordinal).Select(n => $"    <Compile Include=\"{n}\" />\n"));
        string listing = File.ReadAllText(project).Replace("</Project>", $"  <PropertyGroup>\n    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>\n  </PropertyGroup>\n\n  <ItemGroup>\n{names}  </ItemGroup>\n</Project>", StringComparison.Ordinal);
        File.WriteAllText(project, listing);
        Shop(("Order.cs", Order), ("Shapes.cs", Shapes), ("Calc.cs", Calc));
        await using McpClient client = await Start(["--mcp", Folder]);

        await Call(client, McpTools.CodeRefactor, Place("extract_interface", "Order.cs", Order, "class Ord", new { members = new[] { "Total" } }));
        await Call(client, McpTools.CodeRefactor, Place("move", "Shapes.cs", Shapes, "class Circ", new { file = "Circle.cs" }));
        string last = names[names.LastIndexOf("    <", StringComparison.Ordinal)..];
        Assert.Equal(listing.Replace(last, last + "    <Compile Include=\"IOrder.cs\" />\n    <Compile Include=\"Circle.cs\" />\n", StringComparison.Ordinal), File.ReadAllText(project));
        await Compiles(client, "an interface and a type went to files of their own");
    }

    /// <summary>Extract Interface offers a class's indexer among its members and declares it in the interface, the project
    /// building; and a rename to a name that is no C# identifier is refused, saying so, the file unchanged.</summary>
    private async Task An_agent_extracts_an_indexer_into_an_interface_and_is_told_a_name_with_a_space_is_no_identifier(McpClient client, string program, string helper)
    {
        const string Shelf = "namespace Shop;\n\npublic class Shelf\n{\n    private readonly string[] items = [\"a\", \"b\"];\n\n"
            + "    public string this[int index] => items[index];\n\n    public int Count => items.Length;\n}\n";
        ResetShop(program, helper, ("Shelf.cs", Shelf));

        JsonElement dialog = (await Call(client, McpTools.CodeRefactor, Place("extract_interface", "Shelf.cs", Shelf, "class She"))).GetProperty("dialog");
        Assert.Equal(["this[int]: string", "Count: int"], dialog.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("text").GetString()));
        JsonElement extracted = await Call(client, McpTools.CodeRefactor, Place("extract_interface", "Shelf.cs", Shelf, "class She", new { members = new[] { "this[int]: string" } }));
        await Changed(client, ["IShelf.cs created", "Shelf.cs changed"], extracted);
        Assert.Equal("namespace Shop;\n\npublic interface IShelf\n{\n    string this[int index] { get; }\n}\n", File.ReadAllText(PathOf("IShelf.cs")).ReplaceLineEndings("\n"));
        await Compiles(client, "an interface of the indexer was extracted");

        string shelf = File.ReadAllText(PathOf("Shelf.cs"));
        (int line, int column) = LineColumn(shelf, "Count", shelf.IndexOf("Count", StringComparison.Ordinal));
        CallToolResult renaming = await Result(client, McpTools.CodeRename, new() { ["path"] = "Shelf.cs", ["line"] = line, ["column"] = column, ["newName"] = "Bad Name" });
        Assert.True(renaming.IsError == true && Text(renaming).Contains("'Bad Name' is not a C# identifier", StringComparison.Ordinal),
            $"Renaming Count to 'Bad Name' answered: {Text(renaming)}");
        Assert.Equal(shelf, File.ReadAllText(PathOf("Shelf.cs")));
    }

    /// <summary>Change Signature of a parameter's ref kind gives each call's argument the keyword it now takes: ref to in,
    /// in to none, none to ref before a variable, each leaving the project building; a value that cannot be passed by
    /// ref is named among the uses left, its call as it was.</summary>
    private async Task An_agent_changing_how_a_parameter_is_passed_has_every_callers_argument_passed_so(McpClient client, string program, string helper)
    {
        const string Tally = "namespace Shop;\n\npublic static class Tally\n{\n    public static int Add(ref int total, int amount) => total + amount;\n}\n";
        const string Counting = "namespace Shop;\n\npublic static class Counting\n{\n    public static int Count()\n    {\n        int total = 1;\n        int amount = 2;\n"
            + "        return Tally.Add(ref total, amount) + Tally.Add(ref total, 3);\n    }\n}\n";
        ResetShop(program, helper, ("Tally.cs", Tally), ("Counting.cs", Counting));

        string tally = Tally;
        foreach ((string modifier, string calls) in new[] { ("in", "Tally.Add(in total, amount) + Tally.Add(in total, 3)"), ("", "Tally.Add(total, amount) + Tally.Add(total, 3)") })
        {
            JsonElement changed = await Call(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", tally, "int Ad", new
            {
                parameters = new object[] { new { from = "total", modifier }, new { from = "amount" } },
            }));
            await Changed(client, ["Counting.cs changed", "Tally.cs changed"], changed);
            Assert.Empty(changed.GetProperty("notApplied").EnumerateArray());
            tally = File.ReadAllText(PathOf("Tally.cs"));
            Assert.Contains($"Add({(modifier.Length > 0 ? modifier + " " : string.Empty)}int total, int amount)", tally, StringComparison.Ordinal);
            Assert.Equal(Counting.Replace("Tally.Add(ref total, amount) + Tally.Add(ref total, 3)", calls, StringComparison.Ordinal), File.ReadAllText(PathOf("Counting.cs")));
            await Compiles(client, $"total was made a parameter passed {(modifier.Length > 0 ? "as " + modifier : "by value")}");
        }

        JsonElement byRef = await Call(client, McpTools.CodeRefactor, Place("change_signature", "Tally.cs", tally, "int Ad", new
        {
            parameters = new object[] { new { from = "total" }, new { from = "amount", modifier = "ref" } },
        }));
        string counting = Counting.Replace("Tally.Add(ref total, amount) + Tally.Add(ref total, 3)", "Tally.Add(total, amount) + Tally.Add(total, 3)", StringComparison.Ordinal);
        Assert.Equal(counting.Replace("Add(total, amount)", "Add(total, ref amount)", StringComparison.Ordinal), File.ReadAllText(PathOf("Counting.cs")));
        (int line, int column) = LineColumn(counting, "Add(total, 3)", counting.IndexOf("Add(total, 3)", StringComparison.Ordinal));
        Assert.Equal([$"Counting.cs:{line}:{column}: a call of Tally.Add whose argument 3 cannot be passed by ref to 'amount', so it was left as it is"],
            byRef.GetProperty("notApplied").EnumerateArray().Select(n => n.GetString()));
    }

    /// <summary>Change Signature of an out parameter to ref or by value: a call passing a local with a value follows, and
    /// one passing a local that may have none yet, which the new passing would read, is left as it was and named among
    /// the uses left; once the agent gives each such local a value, the project builds.</summary>
    private async Task An_agent_making_an_out_parameter_ref_or_by_value_hears_of_each_call_whose_local_may_have_no_value_yet(McpClient client, string program, string helper)
    {
        const string Meter = "namespace Shop;\n\npublic static class Meter\n{\n    public static void Read(out int steps) => steps = 3;\n\n    public static void Count(out int steps) => steps = 4;\n}\n";
        const string Reading = "namespace Shop;\n\npublic static class Reading\n{\n    public static int Run(bool twice)\n    {\n        int counted = 1;\n        Meter.Read(out counted);\n"
            + "        int fresh;\n        Meter.Read(out fresh);\n        int maybe;\n        if (twice)\n        {\n            maybe = 2;\n        }\n        Meter.Count(out maybe);\n"
            + "        Meter.Count(out counted);\n        return counted + fresh + maybe;\n    }\n}\n";
        ResetShop(program, helper, ("Meter.cs", Meter), ("Reading.cs", Reading));

        string meter = Meter;
        string reading = Reading;
        foreach ((string method, string modifier, string was, string followed, string left, string passing) in new[]
        {
            ("void Rea", "ref", "Meter.Read(out counted)", "Meter.Read(ref counted)", "Read(out fresh)", "by ref"),
            ("void Cou", "", "Meter.Count(out counted)", "Meter.Count(counted)", "Count(out maybe)", "by value"),
        })
        {
            JsonElement changed = await Call(client, McpTools.CodeRefactor, Place("change_signature", "Meter.cs", meter, method, new
            {
                parameters = new object[] { new { from = "steps", modifier } },
            }));
            string name = left[..left.IndexOf('(', StringComparison.Ordinal)];
            string local = left[(left.IndexOf(' ', StringComparison.Ordinal) + 1)..^1];
            (int line, int column) = LineColumn(reading, left, reading.IndexOf(left, StringComparison.Ordinal));
            Assert.Equal([$"Reading.cs:{line}:{column}: a call of Meter.{name} whose argument {local} may have no value yet, which 'steps' passed {passing} would read, so it was left as it is"],
                changed.GetProperty("notApplied").EnumerateArray().Select(n => n.GetString()));
            reading = reading.Replace(was, followed, StringComparison.Ordinal);
            Assert.Equal(reading, File.ReadAllText(PathOf("Reading.cs")));
            meter = File.ReadAllText(PathOf("Meter.cs"));
        }
        Assert.Equal(Meter.Replace("Read(out int steps)", "Read(ref int steps)", StringComparison.Ordinal).Replace("Count(out int steps)", "Count(int steps)", StringComparison.Ordinal), meter);

        foreach ((string oldText, string newText) in new[]
        {
            ("int fresh;\n        Meter.Read(out fresh);", "int fresh = 0;\n        Meter.Read(ref fresh);"),
            ("int maybe;", "int maybe = 0;"),
            ("Meter.Count(out maybe);", "Meter.Count(maybe);"),
        })
        {
            await Call(client, McpTools.CodeEdit, new() { ["path"] = "Reading.cs", ["oldText"] = oldText, ["newText"] = newText });
        }
        await Compiles(client, "out was made ref and by value, and each local left was given a value");
    }

    /// <summary>Change Signature swapping two parameters of a method called with a call for each, and with plain values:
    /// the calls keep the order they run in, each named, so Open still runs before Read; the plain values move with their
    /// parameters.</summary>
    private async Task An_agent_swapping_two_parameters_keeps_the_order_the_calls_passed_to_them_run_in(McpClient client, string program, string helper)
    {
        const string Pipe = "namespace Shop;\n\npublic static class Pipe\n{\n    public static string Copy(string from, string to) => from + to;\n\n"
            + "    public static string Open() => \"open\";\n\n    public static string Read() => \"read\";\n}\n";
        const string Copying = "namespace Shop;\n\npublic static class Copying\n{\n    public static string Run() => Pipe.Copy(Pipe.Open(), Pipe.Read()) + Pipe.Copy(\"a\", \"b\");\n}\n";
        ResetShop(program, helper, ("Pipe.cs", Pipe), ("Copying.cs", Copying));

        JsonElement swapped = await Call(client, McpTools.CodeRefactor, Place("change_signature", "Pipe.cs", Pipe, "string Cop", new
        {
            parameters = new object[] { new { from = "to" }, new { from = "from" } },
        }));
        await Changed(client, ["Copying.cs changed", "Pipe.cs changed"], swapped);
        Assert.Empty(swapped.GetProperty("notApplied").EnumerateArray());
        Assert.Contains("Copy(string to, string from)", File.ReadAllText(PathOf("Pipe.cs")), StringComparison.Ordinal);
        string copying = File.ReadAllText(PathOf("Copying.cs"));
        Assert.True(copying == Copying.Replace("Pipe.Copy(Pipe.Open(), Pipe.Read()) + Pipe.Copy(\"a\", \"b\")",
            "Pipe.Copy(from: Pipe.Open(), to: Pipe.Read()) + Pipe.Copy(\"b\", \"a\")", StringComparison.Ordinal),
            $"Swapping Copy's parameters ran Read before Open, or moved the plain values otherwise:\n{copying}");
        await Compiles(client, "Copy's parameters were swapped");
    }

    private async Task An_agent_that_writes_a_new_class_and_its_caller_and_at_once_renames_it_or_asks_its_usages_has_the_caller_counted(McpClient client, string program, string helper)
    {
        ResetShop(program, helper, ("Calc.cs", Calc));
        // The projects loaded first, so the files written next come after.
        await Call(client, McpTools.CodeProblems, new() { ["path"] = "Calc.cs" });

        // Both new, then at once the rename: the language server has yet to take either into the project.
        const string Triangle = "namespace Shop;\n\npublic class Triangle\n{\n    public static Triangle Make() => new();\n}\n";
        const string UseTriangle = "namespace Shop;\n\npublic static class UseTriangle\n{\n    public static Triangle Run() => Triangle.Make();\n}\n";
        File.WriteAllText(PathOf("Triangle.cs"), Triangle);
        File.WriteAllText(PathOf("UseTriangle.cs"), UseTriangle);
        (int line, int column) = LineColumn(Triangle, "Make", Triangle.IndexOf("Make", StringComparison.Ordinal));
        CallToolResult renaming = await Result(client, McpTools.CodeRename, new() { ["path"] = "Triangle.cs", ["line"] = line, ["column"] = column, ["newName"] = "Build" });
        Assert.True(renaming.IsError != true, $"A rename right after the agent wrote Triangle.cs and its caller answered: {Text(renaming)}");
        Assert.Equal(Triangle.Replace("Make()", "Build()", StringComparison.Ordinal), File.ReadAllText(PathOf("Triangle.cs")));
        Assert.True(File.ReadAllText(PathOf("UseTriangle.cs")) == UseTriangle.Replace("Triangle.Make()", "Triangle.Build()", StringComparison.Ordinal),
            $"The rename ({Text(renaming)}) left the caller the agent had just written calling a method that is no longer there:\n{File.ReadAllText(PathOf("UseTriangle.cs"))}");

        const string Square = "namespace Shop;\n\npublic class Square\n{\n    public static Square Make() => new();\n}\n";
        const string UseSquare = "namespace Shop;\n\npublic static class UseSquare\n{\n    public static Square Run() => Square.Make();\n}\n";
        File.WriteAllText(PathOf("Square.cs"), Square);
        File.WriteAllText(PathOf("UseSquare.cs"), UseSquare);
        (line, column) = LineColumn(Square, "Make", Square.IndexOf("Make", StringComparison.Ordinal));
        JsonElement usages = await Call(client, McpTools.CodeUsages, new() { ["path"] = "Square.cs", ["line"] = line, ["column"] = column });
        Assert.True(Used(usages).Select(u => u.Path).Order(StringComparer.Ordinal).SequenceEqual(["Square.cs", "UseSquare.cs"]),
            $"usages right after the agent wrote Square.cs and its caller missed the caller, so a change made by it would leave the caller behind: {Text(usages)}");
    }

    /// <summary>App references Lib, and a caller of Lib's method is written into App while App's design-time build is
    /// held, so the language server cannot take it in: usages of the method answer at once, saying they went without the
    /// caller, where they waited for App and refused; a rename of it waits for App, naming the caller, the first to come,
    /// though two new files of Lib's were waited for and let go together before, and renames the caller there too once
    /// App's build is let go.</summary>
    private async Task Usages_answer_at_once_without_a_file_another_project_has_yet_to_load_and_a_rename_waits_for_it()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-reach-"));
        DeleteAtEnd(folder);
        TestFolders.Write(folder, "Shapes.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Lib/Lib.csproj", TestProjects.Library());
        const string Shape = "namespace Lib;\n\npublic static class Shape\n{\n    public static int Make() => 1;\n}\n";
        TestFolders.Write(folder, "Lib/Shape.cs", Shape);
        TestFolders.Write(folder, "App/App.csproj", TestProjects.Library().With("  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "App/Start.cs", "namespace App;\n\npublic static class Start\n{\n    public static int Go() => 0;\n}\n");
        // App's design-time builds, which the language server loads it from, held while App/hold is there until App/released is.
        TestFolders.Write(folder, "App/Directory.Build.targets", """
            <Project>
              <Target Name="HeldLoad" BeforeTargets="CoreCompile" Condition="'$(DesignTimeBuild)' == 'true'">
                <Exec Condition="'$(OS)' != 'Windows_NT' and Exists('$(MSBuildProjectDirectory)/hold')" Command="for i in `seq 3000`; do test -f released &amp;&amp; break; sleep 0.1; done" />
                <Exec Condition="'$(OS)' == 'Windows_NT' and Exists('$(MSBuildProjectDirectory)/hold')" Command="powershell -NoProfile -Command &quot;for (%24i = 0; %24i -lt 3000 -and -not (Test-Path released); %24i++) { Start-Sleep -Milliseconds 100 }&quot;" />
              </Target>
            </Project>
            """);
        await Restore.RunAsync(Path.Combine(folder, "Shapes.slnx"));
        await using McpClient client = await Start(["--mcp", folder]);
        // The projects loaded first, so the file written next comes after.
        await Call(client, McpTools.CodeProblems, new() { ["path"] = "Lib/Shape.cs" });
        // Waits let go of before the caller comes, as for an agent's files written earlier.
        TestFolders.Write(folder, "Lib/Circle.cs", "namespace Lib;\n\npublic static class Circle\n{\n}\n");
        TestFolders.Write(folder, "Lib/Square.cs", "namespace Lib;\n\npublic static class Square\n{\n}\n");
        await Call(client, McpTools.CodeProblems, new() { ["path"] = "Lib/Circle.cs" });

        TestFolders.Write(folder, "App/hold", string.Empty);
        const string Caller = "namespace App;\n\npublic static class Caller\n{\n    public static int Call() => Lib.Shape.Make();\n}\n";
        TestFolders.Write(folder, "App/Caller.cs", Caller);
        (int line, int column) = LineColumn(Shape, "Make", Shape.IndexOf("Make", StringComparison.Ordinal));
        Dictionary<string, object?> make = new() { ["path"] = "Lib/Shape.cs", ["line"] = line, ["column"] = column };
        Heard heard = new();
        CallToolResult asked = await Result(client, McpTools.CodeUsages, make, heard: heard);
        Assert.True(asked.IsError != true, $"usages of Lib's method, while App's build was held with a new file in it, did not answer: {Text(asked)}");
        string caller = Path.Combine("App", "Caller.cs");
        Assert.True(!heard.Told.Any(t => t.Message?.Contains("Caller.cs", StringComparison.Ordinal) == true),
            $"usages waited for App, whose build was held, to load its new caller: {string.Join(" | ", heard.Told.Select(t => t.Message))}");
        using JsonDocument usages = JsonDocument.Parse(Text(asked));
        Assert.Equal([Path.Combine("Lib", "Shape.cs")], Used(usages.RootElement).Select(u => u.Path));
        Assert.True(usages.RootElement.TryGetProperty("note", out JsonElement note) && note.GetString()!.Contains(caller, StringComparison.Ordinal),
            $"usages answered without App's new caller and did not say so, so an agent takes the method for used nowhere else: {Text(asked)}");

        Task<CallToolResult> renaming = Result(client, McpTools.CodeRename, new(make) { ["newName"] = "Build" });
        string status = string.Empty;
        Assert.True(await Waiting.UntilAsync(async () => renaming.IsCompleted
                || (status = Text(await Call(client, McpTools.UiTree, new() { ["app"] = "ide", ["filter"] = "#StatusText" }))).Contains("to load Caller.cs into its project", StringComparison.Ordinal),
            TimeSpan.FromSeconds(30), Cancel, TimeSpan.FromMilliseconds(100)),
            $"The rename did not say it waited for App to load its new caller: {status}");
        if (renaming.IsCompleted)
        {
            Assert.Fail($"The rename did not wait for App, whose build was held, to load its new caller ({status}): {Text(await renaming)}");
        }
        TestFolders.Write(folder, "App/released", string.Empty);
        CallToolResult renamed = await renaming;
        Assert.True(renamed.IsError != true, $"The rename, once App's build was let go, answered: {Text(renamed)}");
        Assert.Equal(Shape.Replace("Make()", "Build()", StringComparison.Ordinal), File.ReadAllText(Path.Combine(folder, "Lib", "Shape.cs")));
        Assert.True(File.ReadAllText(Path.Combine(folder, "App", "Caller.cs")) == Caller.Replace("Shape.Make()", "Shape.Build()", StringComparison.Ordinal),
            $"The rename ({Text(renamed)}) left App's new caller calling a method that is no longer there:\n{File.ReadAllText(Path.Combine(folder, "App", "Caller.cs"))}");
    }

    private void An_agent_optimizes_imports_and_cleans_up_a_file_a_project_and_the_solution_and_hears_what_other_files_have(
        MainWindow window, McpClient client, List<string> asked, string program, string helper)
    {
        const string messy = "using System.Text;\nusing System.Collections.Generic;\n\nnamespace Shop;\n\npublic static class Messy\n{\n    public static int Count( )\n    {\n"
            + "        List<string> names = [];\n        return   names.Count;\n    }\n}\n";
        const string tidy = "using System.Text;\nusing System;\n\nnamespace Shop;\n\npublic static class Tidy\n{\n    public static int Length() => Console.Title.Length;\n}\n";
        ResetShop(program, helper, ("Messy.cs", messy), ("Tidy.cs", tidy), ("Notes.txt", "notes\n"));
        // System is the project's implicit using, so nothing needs it.
        JsonElement optimized = Refactor(client, new() { ["kind"] = "optimize_imports", ["path"] = "Tidy.cs" });
        Assert.Equal(["Tidy.cs changed"], Files(optimized));
        string tidied = File.ReadAllText(PathOf("Tidy.cs"));
        Assert.True(!tidied.Contains("using", StringComparison.Ordinal) && tidied.Contains("public static int Length() => Console.Title.Length;", StringComparison.Ordinal),
            $"Optimize Imports left Tidy.cs so:\n{tidied}");

        JsonElement described = Refactor(client, new() { ["kind"] = "code_cleanup", ["path"] = "Sum.csproj", ["options"] = new { scope = "project" } }, describe: true);
        Assert.Contains("Messy.cs unchanged", Files(described));
        Assert.Equal(messy, File.ReadAllText(PathOf("Messy.cs")));
        JsonElement cleaned = Refactor(client, new() { ["kind"] = "code_cleanup", ["path"] = "Sum.csproj", ["options"] = new { scope = "project" } });
        Assert.Contains("Messy.cs changed", Files(cleaned));
        string cleanedUp = File.ReadAllText(PathOf("Messy.cs"));
        Assert.True(!cleanedUp.Contains("using", StringComparison.Ordinal) && cleanedUp.Contains("public static int Count()\n", StringComparison.Ordinal)
            && cleanedUp.Contains("        return names.Count;\n", StringComparison.Ordinal), $"Code Cleanup left Messy.cs, which is not open, so:\n{cleanedUp}");
        Assert.DoesNotContain(window.EditorArea.Documents, d => d.Name == "Messy.cs");
        UndoInSolutionView(window, "Messy.cs");
        Assert.Equal("Undo Code Cleanup? It changes Messy.cs.", asked[^1]);
        Assert.Equal(messy, File.ReadAllText(PathOf("Messy.cs")));

        JsonElement solution = Refactor(client, new() { ["kind"] = "optimize_imports", ["options"] = new { scope = "solution" } });
        Assert.Equal(["Messy.cs changed"], Files(solution));
        Assert.DoesNotContain("using", File.ReadAllText(PathOf("Messy.cs")), StringComparison.Ordinal);

        foreach ((Dictionary<string, object?> arguments, string said) in new (Dictionary<string, object?>, string)[]
        {
            (new() { ["kind"] = "change_signature", ["path"] = "Sum.csproj", ["line"] = 1, ["column"] = 2 }, "MSBuild files have no Change Signature in Passenger"),
            (new() { ["kind"] = "safe_delete", ["path"] = "Notes.txt", ["line"] = 1, ["column"] = 1 }, "Passenger has no code help for"),
            (new() { ["kind"] = "inline_everything", ["path"] = "Tidy.cs", ["line"] = 1, ["column"] = 1 }, "there are change_signature, safe_delete, move"),
        })
        {
            CallToolResult refused = Await(Waiting.Apart(() => Result(client, McpTools.CodeRefactor, arguments)), $"refactor {arguments["kind"]} on {arguments["path"]}");
            Assert.True(refused.IsError == true && Text(refused).Contains(said, StringComparison.Ordinal), $"refactor {JsonSerializer.Serialize(arguments)} answered: {Text(refused)}");
        }
    }

    /// <summary>Saves and closes every open tab in <paramref name="window"/> so the next step starts on a clean editor area.</summary>
    private static void CloseAllEditors(MainWindow window)
    {
        window.EditorArea.SaveAll();
        foreach (Passenger.App.Workspace.OpenDocument document in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.Close(document);
        }
        Ui.Settle();
    }

    /// <summary>Resets top-level source files in <see cref="Folder"/> back to Sum defaults and writes <paramref name="files"/>.</summary>
    private void ResetShop(string program, string helper, params (string Name, string Text)[] files) =>
        ResetSum(program, helper, files);

    /// <summary>Writes the shop's files into the test's project, before its window opens.</summary>
    private void Shop(params (string Name, string Text)[] files)
    {
        foreach ((string name, string text) in files)
        {
            Write(name, text);
        }
    }

    private string PathOf(string name) => Path.Combine(Folder, name);

    /// <summary>refactor's arguments at the end of some text in a file, with its options when given.</summary>
    private static Dictionary<string, object?> Place(string kind, string path, string text, string after, object? options = null)
    {
        (int line, int column) = LineColumn(text, after, text.IndexOf(after, StringComparison.Ordinal) + after.Length);
        Dictionary<string, object?> arguments = new() { ["kind"] = kind, ["path"] = path, ["line"] = line, ["column"] = column };
        if (options is not null)
        {
            arguments["options"] = options;
        }
        return arguments;
    }

    /// <summary>refactor's arguments over the first occurrence of some text in a file, as a selection.</summary>
    private static Dictionary<string, object?> Selection(string kind, string path, string text, string chosen)
    {
        int at = text.IndexOf(chosen, StringComparison.Ordinal);
        (int line, int column) = LineColumn(text, chosen, at);
        (int endLine, int endColumn) = LineColumn(text, chosen, at + chosen.Length);
        return new() { ["kind"] = kind, ["path"] = path, ["line"] = line, ["column"] = column, ["endLine"] = endLine, ["endColumn"] = endColumn };
    }

    private static Dictionary<string, object?> With(Dictionary<string, object?> arguments, object options) => new(arguments) { ["options"] = options };

    private static (int Line, int Column) LineColumn(string text, string what, int offset)
    {
        Assert.True(offset >= 0 && text.Contains(what, StringComparison.Ordinal), $"'{what}' is not in the file");
        int line = text[..offset].Count(c => c == '\n');
        return (line + 1, offset - (text.LastIndexOf('\n', Math.Max(0, offset - 1)) + 1) + 1);
    }

    /// <summary>A refactoring the agent makes (or has described), within its time, failing with its words.</summary>
    private JsonElement Refactor(McpClient client, Dictionary<string, object?> arguments, bool describe = false)
    {
        Dictionary<string, object?> sent = new(arguments);
        if (describe)
        {
            sent["describe"] = true;
        }
        return Await(Waiting.Apart(() => Call(client, McpTools.CodeRefactor, sent)), $"refactor {arguments["kind"]}");
    }

    /// <summary>Each file a refactoring answered, as "path change".</summary>
    private static string[] Files(JsonElement answer) =>
        [.. answer.GetProperty("files").EnumerateArray().Select(f => $"{f.GetProperty("path").GetString()} {f.GetProperty("change").GetString()}").Order(StringComparer.Ordinal)];

    /// <summary>Holds a refactoring's answer to the files it changes, each named with its change; where it names others, the failure says the
    /// whole answer, which projects the language server had loaded and what the files hold, as another run may not show it.</summary>
    private async Task Changed(McpClient client, string[] files, JsonElement answer)
    {
        if (!Files(answer).SequenceEqual(files, StringComparer.Ordinal))
        {
            JsonElement workspace = await Call(client, McpTools.IdeWorkspace);
            Assert.Fail($"The refactoring changed [{string.Join(", ", Files(answer))}], where it changes [{string.Join(", ", files)}]. It answered: {answer.GetRawText()}\n"
                + $"The workspace then: {workspace.GetRawText()}\n"
                + string.Join('\n', Directory.GetFiles(Folder, "*.cs").Select(file => $"{Path.GetFileName(file)}:\n{File.ReadAllText(file)}")));
        }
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

    /// <summary>The person's Undo in the editor of a file the agent changed.</summary>
    private static void UndoInEditor(MainWindow window, string name)
    {
        window.OpenFile(window.EditorArea.Documents.First(d => d.Name == name).Path);
        Ui.Settle();
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
    }

    /// <summary>The person's Undo in the Solution view, a file's row chosen, which takes back the last command of files.</summary>
    private void UndoInSolutionView(MainWindow window, string file)
    {
        window.ExplorerView.Reveal(PathNames.Canonical(PathOf(file)));
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(r => r.Name == file), $"the Solution view to list {file}");
        Ui.Settle();
        Passenger.App.Explorer.ExplorerNode row = Assert.Single(window.ExplorerView.Tree.Rows, r => r.Name == file);
        Ui.ClickRow(window, row);
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
    }

    /// <summary>Saves the files and builds the project with the .NET command line, as a person would check it.</summary>
    private void Builds(string after)
    {
        ChildResult built = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", Folder, "--no-restore", "-nologo", "-v:q"]), limit: TimeSpan.FromMinutes(3)),
            "the project to build", TimeSpan.FromMinutes(4));
        Assert.True(built.Succeeded, $"The project does not build after {after}:\n{built.Output}{built.Error}");
    }

    /// <summary>The agent's build of the project, as an agent checks what a refactoring left.</summary>
    private async Task Compiles(McpClient client, string after)
    {
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The project does not build after {after}: {built}");
    }

    /// <summary>The agent goes, then the window closes.</summary>
    private void Leave(McpClient client, MainWindow window)
    {
        Gone(client);
        window.Close();
    }
}

/// <summary>Signature-change and member-movement refactorings of <see cref="McpRefactorTests"/>, run beside renames
/// and extractions in parallel workers.</summary>
[Collection(Beside.Name)]
public sealed class McpRefactorMembersTests(RestoredFolders restored) : IClassFixture<RestoredFolders>
{
    /// <summary>Signature changes and pull-up/push-down refactorings on one warm language server session.</summary>
    [Fact]
    public async Task An_agent_changes_signatures_and_moves_members_up_and_down_as_every_caller_follows()
    {
        restored.Expect(1);
        await Flow.StepApartAsync("signature changes and pull up or push down on one warm session",
            () => new McpRefactorTests(restored),
            t => t.RunSignatureChangesAndMemberMovesAsync());
    }
}

/// <summary>The attached-window refactorings of <see cref="McpRefactorTests"/>, kept in the window collection while
/// <see cref="McpRefactorTests"/> runs in <see cref="Beside"/>.</summary>
public sealed class McpRefactorWindowTests(RestoredFolders restored) : IClassFixture<RestoredFolders>
{
    /// <summary>Solution-wide refactorings an attached agent makes in the person's window, each undone whole by the
    /// person.</summary>
    [AvaloniaFact]
    public void An_agents_solution_wide_refactorings_in_the_persons_window_are_each_undone_whole_by_the_person()
    {
        restored.Expect(2);
        Flow.StepApart("english solution-wide refactorings on one warm attached window", () => new McpRefactorTests(restored), t => t.RunEnglishWindowRefactorings());
        Flow.StepApart("a person reading German has the servers actions in German its own still found and an attached agent reads them in English", () => new McpRefactorTests(restored), t => t.A_person_reading_German_has_the_servers_actions_in_German_its_own_still_found_and_an_attached_agent_reads_them_in_English());
    }
}
