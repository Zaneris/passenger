using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Bdd;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Workspace.Gherkin;

namespace Passenger.Tests;

/// <summary>The Step Library over a Reqnroll solution (<see cref="ReqnrollProjects"/>, with a definition scoped to a tag and a
/// feature using it): every definition listed under its kind with its phrase, slots, tags and how many feature steps use
/// it, the unused said so, the hooks with their tags; narrowed by words and @tags; a phrase written into the open feature
/// at the caret with its first slot chosen; and a definition written meanwhile listed, its uses counted as a feature's step
/// is typed.</summary>
public sealed class StepLibraryTests : IClassFixture<RestoredFolders>, IDisposable
{
    private const string Scoped =
        "namespace Calc.Specs.StepDefinitions;\n" +
        "\n" +
        "[Binding]\n" +
        "[Scope(Tag = \"display\")]\n" +
        "public sealed class DisplaySteps\n" +
        "{\n" +
        "    [Then(\"the display shows {string}\")]\n" +
        "    public void ThenTheDisplayShows(string shown)\n" +
        "    {\n" +
        "    }\n" +
        "}\n";

    private const string Display =
        "@display\n" +
        "Feature: Display\n" +
        "\n" +
        "Scenario: The sum is shown\n" +
        "  Given the first number is 1\n" +
        "  Then the display shows \"1\"\n";

    private readonly string folder;

    /// <summary>Where each step of a flow takes its own folder from.</summary>
    private readonly RestoredFolders folders;

    public StepLibraryTests(RestoredFolders folders)
    {
        this.folders = folders;
        folder = PathNames.Canonical(folders.Take("steplib-", made =>
        {
            string solution = ReqnrollProjects.Write(made);
            TestFolders.Write(made, "Calc.Specs/StepDefinitions/DisplaySteps.cs", Scoped);
            TestFolders.Write(made, "Calc.Steps/Features/Display.feature", Display);
            string project = Path.Combine(made, "Calc.Specs", "Calc.Specs.csproj");
            File.WriteAllText(project, File.ReadAllText(project).With("""
                  <ItemGroup>
                    <ReqnrollFeatureFile Include="../Calc.Steps/Features/Display.feature" Visible="false" />
                  </ItemGroup>
                """));
            return solution;
        }));
    }

    public void Dispose() => TestFolders.Delete(folder);

    private string FeatureFile => Path.Combine(folder, "Calc.Specs", "Features", "Calculator.feature");

    private string StepsFile => Path.Combine(folder, "Calc.Specs", "StepDefinitions", "CalculatorStepDefinitions.cs");

    /// <summary>The window on the solution with the Step Library shown, every definition listed and counted.</summary>
    private static StepLibraryView Shown(MainWindow window, bool linked = false)
    {
        Assert.True(window.Perform(AppActions.ShowStepLibrary), "Show Step Library was refused");
        StepLibraryView library = window.StepLibraryWindow;
        Ui.WaitFor(() => linked
                ? Uses("GivenTheFirstNumberIs", 1) && Uses("GivenTheSecondNumberIs", 1) && Uses("Clear", 2)
                : Uses("GivenTheFirstNumberIs", 3) && Uses("ThenTheDisplayShows", 1) && Uses("Clear", 1),
            () => $"every step definition listed and counted ({window.Status}): {library.Said} {string.Join(", ", library.Steps.Select(s => $"{s.Sample.Text} {s.Uses}"))}",
            TimeSpan.FromMinutes(3));
        return library;

        bool Uses(string method, int count) => library.Steps.Any(s => s.Binding.Method == method && s.Uses == count);
    }

    /// <summary>Every definition is listed under its kind with its uses and tags, and the filter narrows them by words
    /// and tags; a chosen definition's phrase is written at the caret with its first slot chosen to type over; a
    /// definition written meanwhile is listed unused and counted as a feature's step is typed.</summary>
    [AvaloniaFact]
    public void The_Step_Library_lists_each_definition_with_its_uses_and_writes_a_chosen_phrase_into_the_feature()
    {
        Flow.Step("the generator items alone decide which steps are checked, counted and found", The_generator_items_alone_decide_which_steps_are_checked_counted_and_found);
        Flow.StepApart<StepLibraryTests>("every definition is listed under its kind with its uses and tags and the filter narrows them by words and tags", () => new StepLibraryTests(folders), t =>
        {
            t.Every_definition_is_listed_under_its_kind_with_its_uses_and_tags_and_the_filter_narrows_them_by_words_and_tags();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<StepLibraryTests>("a chosen definition's phrase is written into the feature at the caret with its first slot chosen to type over", () => new StepLibraryTests(folders), t =>
        {
            t.A_chosen_definitions_phrase_is_written_into_the_feature_at_the_caret_with_its_first_slot_chosen_to_type_over();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<StepLibraryTests>("a definition written meanwhile is listed unused and counted as a feature's step is typed", () => new StepLibraryTests(folders), t =>
        {
            t.A_definition_written_meanwhile_is_listed_unused_and_counted_as_a_features_step_is_typed();
            OpenWindows.CloseAll();
        });
    }

    /// <summary>A feature the specs link from the library binds its steps there, each counted once and found from its
    /// definition, its scenarios the specs' tests; a step of one two projects compile that one of them lacks is marked
    /// naming that project; and one no project compiles is read in its folder's language, unmarked, its banner saying
    /// so, and read again as that folder's configuration changes.</summary>
    private void The_generator_items_alone_decide_which_steps_are_checked_counted_and_found()
    {
        string root = PathNames.Canonical(folders.Take("linked-", ReqnrollProjects.WriteLinked));
        MainWindow window = Ui.OpenFolder(root);
        try
        {
            string linked = Path.Combine(root, ReqnrollProjects.Linked);
            Assert.Null(window.OpenFile(linked));
            Shown(window, linked: true);
            Assert.Empty(window.EditorArea.Active!.Markers);
            Assert.Equal(Path.Combine(root, "Calc.Specs", "Calc.Specs.csproj"), Assert.Single(window.Session.Tests.Finder.ProjectsOf(linked)));

            Ui.PlaceAfter(window.EditorArea.CodeEditor, "Angenommen the first");
            Ui.Run(window, AppActions.GoToDeclaration);
            Ui.WaitFor(() => window.EditorArea.Active?.Path == Path.Combine(root, "Calc.Specs", "StepDefinitions", "CalculatorStepDefinitions.cs"),
                () => $"the linked step's definition in the test project ({window.Status})");
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "public void GivenTheFirst");
            Ui.FindUsagesAtCaret(window);
            Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage is not null), () => $"the linked step in Find ({window.Status})");
            Usage[] listed = [.. window.Find.Rows.Select(r => r.Usage).OfType<Usage>()];
            Assert.True(listed.Where(u => u.Kind != UsageKind.Declaration).Select(u => u.Path).SequenceEqual([linked]) && listed.Where(u => u.Kind == UsageKind.Declaration).Select(u => u.Path).SequenceEqual([window.EditorArea.Active!.Path]),
                $"Find lists {string.Join(" | ", listed.Select(u => $"{u.Kind} {Path.GetFileName(u.Path)}:{u.Line + 1} {u.LineText.Trim()}"))}, not the linked step once beside the method's own declaration");

            Assert.Null(window.OpenFile(Path.Combine(root, ReqnrollProjects.Both)));
            Ui.WaitFor(() => window.EditorArea.Active!.Markers.Any(m => m.Code == FeatureAnalysis.Undefined), "the step missing from the library marked");
            string message = Assert.Single(window.EditorArea.Active!.Markers).Message;
            Assert.True(message.EndsWith("No step definition in Calc.Steps binds this step", StringComparison.Ordinal), $"the mark names the library in a sentence: {message}");
            Assert.DoesNotContain("Calc.Specs", message, StringComparison.Ordinal);
            Assert.Null(window.EditorArea.ActiveGroup.BannerText);
            Assert.Null(window.OpenFile(Path.Combine(root, "Calc.Specs", "Features", "Calculator.feature")));
            window.ShowToolWindow(ToolWindowIds.Structure);
            Ui.WaitFor(() => window.StructureView.Rows.Any(r => r.Name == "Entfernt")
                && window.EditorArea.ActiveGroup.Navigation.Shown.Contains("Rechner"), "the excluded feature read in German");
            Assert.Empty(window.EditorArea.Active!.Markers);
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.BannerText == BddWords.CompiledByNone.Shown,
                () => $"the banner says no project compiles the excluded feature, so its unmarked steps are unchecked: {window.EditorArea.ActiveGroup.BannerText}");

            TestFolders.Write(root, "Calc.Specs/reqnroll.json", "{}");
            Ui.WaitFor(() => window.EditorArea.Active!.Markers.Any(m => m.Code == FeatureAnalysis.Language)
                && window.StructureView.Rows.Count == 0 && window.EditorArea.ActiveGroup.Navigation.Shown.Count == 0,
                "the open feature and its outline read again in English");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(root);
        }
    }

    private void Every_definition_is_listed_under_its_kind_with_its_uses_and_tags_and_the_filter_narrows_them_by_words_and_tags()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            StepLibraryView library = Shown(window);
            Assert.Equal(
                [
                    (BindingKind.Given, "the first number is [int]", 3, ""),
                    (BindingKind.Given, "the second number is [int]", 2, ""),
                    (BindingKind.When, "the two numbers are added", 2, ""),
                    (BindingKind.Then, "nothing is ever said", 0, ""),
                    (BindingKind.Then, "the display shows \"[string]\"", 1, "@display"),
                    (BindingKind.Then, "the result should be [int]", 2, ""),
                    (BindingKind.StepDefinition, "the calculator is cleared", 1, ""),
                ],
                library.Steps.Select(s => (s.Binding.Kind, s.Sample.Text, s.Uses ?? -1, string.Join(' ', s.Tags))));
            Assert.Equal(["Given", "When", "Then", "Any step", "Hooks"], library.Rows.OfType<StepLibraryView.Heading>().Select(h => h.Title.English));
            StepHook hook = Assert.Single(library.Hooks);
            Assert.Equal(("BeforeScenario", "@calc"), (hook.Kind, string.Join(' ', StepLibrary.TagsOf(hook.Scopes))));
            Ui.Settle();
            string[] shown = [.. library.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
            Assert.Contains("Unused", shown);
            Assert.Contains("@display", shown);
            Assert.Contains("Before each scenario", shown);
            Assert.Contains(library.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content as string == "3 uses");

            library.Filter = "second";
            Ui.Settle();
            Assert.Equal(["the second number is [int]"], library.Steps.Select(s => s.Sample.Text));
            Assert.Empty(library.Hooks);
            library.Filter = "number";
            Ui.Settle();
            Assert.Equal(["the first number is [int]", "the second number is [int]", "the two numbers are added"], library.Steps.Select(s => s.Sample.Text));
            library.Filter = "@disp";
            Ui.Settle();
            Assert.Equal(["the display shows \"[string]\""], library.Steps.Select(s => s.Sample.Text));
            Assert.True(library.Filters.Narrowed, "The filter's button is not pressed while a tag narrows the list");
            library.Filter = "@calc";
            Ui.Settle();
            Assert.Empty(library.Steps);
            Assert.Equal("Ready", Assert.Single(library.Hooks).Method);
            library.Filter = "";
            library.UnusedOnly = true;
            Ui.Settle();
            Assert.Equal(["nothing is ever said"], library.Steps.Select(s => s.Sample.Text));
            library.UnusedOnly = false;
            library.Filter = "nobody";
            Ui.Settle();
            Assert.Equal("No step definition fits the filter", library.Said);
        }
        finally
        {
            window.Close();
        }
    }

    private void A_chosen_definitions_phrase_is_written_into_the_feature_at_the_caret_with_its_first_slot_chosen_to_type_over()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Assert.Null(window.OpenFile(FeatureFile));
            StepLibraryView library = Shown(window);
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, "  Given a step nobody wrote");
            Ui.Click(InsertOf(library, "the second number is [int]"));
            Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("  Given a step nobody wrote\n  And the second number is [int]\n", StringComparison.Ordinal),
                () => $"the step written under the caret's, after And ({window.Status}): {editor.Document.Snapshot}");
            Assert.Equal("[int]", editor.Document.Snapshot.GetText(editor.Selections.Primary.Start, editor.Selections.Primary.Length));
            Assert.True(editor.IsKeyboardFocusWithin, "The editor was not given the keys to fill the slot");
            window.KeyTextInput("7");
            Assert.Contains("  And the second number is 7\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

            Ui.Press(window, "ENTER");
            window.KeyTextInput("Then ");
            Ui.Press(window, "ESCAPE");
            ListBoxItem result = RowOf(library, "the result should be [int]");
            Ui.Click(result, new Avalonia.Point(40, result.Bounds.Height / 2));
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("  And the second number is 7\n  Then the result should be [int]", StringComparison.Ordinal),
                () => $"the phrase written after the keyword alone on the caret's line ({window.Status}): {editor.Document.Snapshot}");
            Assert.Equal("[int]", editor.Document.Snapshot.GetText(editor.Selections.Primary.Start, editor.Selections.Primary.Length));

            Assert.Null(window.OpenFile(StepsFile));
            Ui.Settle();
            Assert.Equal(Refusals.NoFeature.Shown, window.Actions.WhyNot(AppActions.InsertStep, window.Actions.Context())?.Shown);
        }
        finally
        {
            window.Close();
        }
    }

    private void A_definition_written_meanwhile_is_listed_unused_and_counted_as_a_features_step_is_typed()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Assert.Null(window.OpenFile(FeatureFile));
            StepLibraryView library = Shown(window);
            Assert.Null(window.OpenFile(StepsFile));
            Ui.Settle();
            Typing.Replace(window, "    [Then(\"nothing is ever said\")]",
                "    [Then(\"the memory is empty\")]\npublic void ThenTheMemoryIsEmpty() { }\n\n[Then(\"nothing is ever said\")]");
            Ui.WaitFor(() => library.Steps.FirstOrDefault(s => s.Sample.Text == "the memory is empty") is { Uses: 0 },
                () => $"the definition typed listed unused ({window.Status}): {string.Join(", ", library.Steps.Select(s => $"{s.Sample.Text} {s.Uses}"))}",
                TimeSpan.FromMinutes(1));

            Assert.Null(window.OpenFile(FeatureFile));
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, "  Given a step nobody wrote");
            editor.Focus();
            Ui.Press(window, "ENTER");
            window.KeyTextInput("Then the memory is empty");
            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => library.Steps.FirstOrDefault(s => s.Sample.Text == "the memory is empty") is { Uses: 1 },
                () => $"the step typed counted ({window.Status}): {string.Join(", ", library.Steps.Select(s => $"{s.Sample.Text} {s.Uses}"))}");
            Assert.Equal(3, library.Steps.Single(s => s.Sample.Text == "the first number is [int]").Uses);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A definition's row as the list shows it.</summary>
    private static ListBoxItem RowOf(StepLibraryView library, string phrase)
    {
        ListBoxItem? row = null;
        Ui.WaitFor(() => (row = library.GetVisualDescendants().OfType<ListBoxItem>()
            .FirstOrDefault(r => r.IsEffectivelyVisible && r.DataContext is LibraryStep step && step.Sample.Text == phrase)) is not null,
            $"the row of '{phrase}' shown");
        return row!;
    }

    /// <summary>The Insert button of a definition's row as the list shows it.</summary>
    private static Button InsertOf(StepLibraryView library, string phrase)
    {
        Button? insert = null;
        Ui.WaitFor(() => (insert = library.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Name == "stepInsert" && b.IsEffectivelyVisible && b.DataContext is LibraryStep step && step.Sample.Text == phrase)) is not null,
            $"the row of '{phrase}' shown with its Insert");
        return insert!;
    }
}
