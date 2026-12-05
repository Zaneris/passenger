using Passenger.App;
using Passenger.App.Bdd;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A feature's arguments and table columns checked as Reqnroll converts them at run time, with no build (the
/// Reqnroll solution of <see cref="ReqnrollProjects"/> with a shop's steps beside its calculator's): a step's argument its
/// definition's parameter cannot take, a table's column no member of the type its definition reads it into takes, and a
/// step giving fewer arguments than its definition takes parameters, each marked where it is written, saying what is
/// taken, and a definition whose expression captures other than its parameters marked in its code in the step's words.
/// Steps of <see cref="BddTests"/>' flow.</summary>
public sealed class BddArgumentTests : IDisposable
{
    private const string Steps =
        "namespace Calc.Specs.StepDefinitions;\n" +
        "\n" +
        "public enum Colour { Red, Green, DarkBlue }\n" +
        "\n" +
        "public sealed class Money { public decimal Amount { get; init; } }\n" +
        "\n" +
        "public sealed class Book { public string Title { get; set; } = \"\"; public int Pages { get; set; } }\n" +
        "\n" +
        "[Binding]\n" +
        "public sealed class ShopSteps\n" +
        "{\n" +
        "    [Given(\"I have {int} apples\")]\n" +
        "    public void GivenApples(int count) { }\n" +
        "\n" +
        "    [Given(@\"the shop opens on (.*)\")]\n" +
        "    public void GivenOpens(DateTime day) { }\n" +
        "\n" +
        "    [Given(\"the colour is {Colour}\")]\n" +
        "    public void GivenColour(Colour colour) { }\n" +
        "\n" +
        "    [Given(@\"the price is (.*)\")]\n" +
        "    public void GivenPrice(Money price) { }\n" +
        "\n" +
        "    [StepArgumentTransformation(@\"\\$(\\d+)\")]\n" +
        "    public Money ToMoney(int amount) => new() { Amount = amount };\n" +
        "\n" +
        "    [Given(\"these books\")]\n" +
        "    public void GivenBooks(Table table) { _ = table.CreateSet<Book>(); }\n" +
        "\n" +
        "    [Given(@\"the shop waits (\\d+) seconds\")]\n" +
        "    public void GivenWaits(int seconds, int extra) { }\n" +
        "\n" +
        "    [Given(@\"the shop closes at (\\d+):(\\d+)\")]\n" +
        "    public void GivenCloses(int hour) { }\n" +
        "\n" +
        "    [Given(@\"the shelf (\\w+) holds\")]\n" +
        "    public void GivenShelf(string name, Table books) { }\n" +
        "}\n";

    private const string Feature =
        "Feature: Shop\n" +
        "\n" +
        "Scenario: Shopping\n" +
        "  Given I have two apples\n" +
        "  And the shop opens on 31/01/2024\n" +
        "  And the colour is Purple\n" +
        "  And the price is twelve\n" +
        "  And these books\n" +
        "    | Title | Pagez |\n" +
        "    | Dune  | 412   |\n" +
        "  And I have 3 apples\n" +
        "  And the shop opens on 1/31/2024\n" +
        "  And the colour is dark blue\n" +
        "  And the price is $12\n" +
        "  And the shop waits 3 seconds\n";

    private readonly string folder;

    public BddArgumentTests(RestoredFolders folders)
    {
        folder = PathNames.Canonical(folders.Take("bdd-args-", made =>
        {
            string solution = ReqnrollProjects.Write(made);
            TestFolders.Write(made, "Calc.Specs/StepDefinitions/ShopSteps.cs", Steps);
            TestFolders.Write(made, "Calc.Specs/Features/Shop.feature", Feature);
            return solution;
        }));
    }

    public void Dispose() => TestFolders.Delete(folder);

    internal void An_int_a_date_an_enum_a_transformation_a_table_column_and_a_count_of_arguments_its_definition_cannot_take_are_each_marked_saying_what_it_takes()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Assert.Null(window.OpenFile(Path.Combine(folder, "Calc.Specs", "Features", "Shop.feature")));
            OpenDocument feature = window.EditorArea.Active!;
            Ui.WaitFor(() => feature.Markers.Count >= 6, () => $"the shop's arguments, column and count marked: {Said(feature)}", TimeSpan.FromMinutes(3));

            Assert.Equal((MarkerKind.Warning, FeatureAnalysis.Undefined), Kind(MarkOn(feature, "two")));
            Marker date = MarkOn(feature, "31/01/2024");
            Assert.Equal((MarkerKind.Error, FeatureAnalysis.Argument), Kind(date));
            Assert.Contains("as en-US writes one", date.Message, StringComparison.Ordinal);
            Assert.Equal((MarkerKind.Error, FeatureAnalysis.Argument), Kind(MarkOn(feature, "Purple")));
            Assert.Equal((MarkerKind.Error, FeatureAnalysis.Argument), Kind(MarkOn(feature, "twelve")));
            Assert.Equal((MarkerKind.Warning, FeatureAnalysis.Column), Kind(MarkOn(feature, "Pagez")));
            Marker waits = MarkOn(feature, "And the shop waits 3 seconds");
            Assert.Equal((MarkerKind.Error, FeatureAnalysis.Parameters), Kind(waits));
            Assert.EndsWith("ShopSteps.GivenWaits(Int32, Int32) takes 2 parameters, and the step gives 1: a run binds the step to it and fails there", waits.Message, StringComparison.Ordinal);

            Assert.True(feature.Markers.Count == 6, $"Only the six refused were to be marked, and a run takes the rest: {Said(feature)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A regular expression's step definition taking more or fewer parameters than its expression captures is marked
    /// in its C# file, on its expression, as an error in the words a step bound to it is marked with; one taking a step's table
    /// beside what it captures, and those taking as many as they capture, are not.</summary>
    internal void A_definition_taking_more_or_fewer_parameters_than_its_expression_captures_is_marked_on_it_in_its_steps_words()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Assert.Null(window.OpenFile(Path.Combine(folder, "Calc.Specs", "StepDefinitions", "ShopSteps.cs")));
            OpenDocument steps = window.EditorArea.Active!;
            Ui.WaitFor(() => Miscounted(steps).Count() >= 2, () => $"the shop's miscounted definitions marked: {Said(steps)}", TimeSpan.FromMinutes(3));

            Marker waits = MarkOn(steps, "@\"the shop waits (\\d+) seconds\"");
            Assert.Equal(MarkerKind.Error, waits.Kind);
            Assert.EndsWith("ShopSteps.GivenWaits(Int32, Int32) takes 2 parameters, and the step gives 1: a run binds the step to it and fails there", waits.Message, StringComparison.Ordinal);
            Marker closes = MarkOn(steps, "@\"the shop closes at (\\d+):(\\d+)\"");
            Assert.Equal(MarkerKind.Error, closes.Kind);
            Assert.EndsWith("ShopSteps.GivenCloses(Int32) takes 1 parameter, and the step gives 2: a run binds the step to it and fails there", closes.Message, StringComparison.Ordinal);

            Assert.True(Miscounted(steps).Count() == 2, $"Only the two miscounted definitions were to be marked, and a run binds the rest: {Said(steps)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A date in a project whose features are written in Austrian German is read as Reqnroll's run converts it, in
    /// de-AT, its configured feature language, where January is Jänner: "31. Jänner 2024" is taken, and "31. Januar 2024",
    /// which German as Germany writes it takes, is marked saying the culture it is read in.</summary>
    internal void A_date_in_a_project_whose_features_are_in_austrian_german_is_read_as_its_run_converts_it()
    {
        TestFolders.Write(folder, "Calc.Specs/reqnroll.json",
            "{\n  \"language\": { \"feature\": \"de-AT\" },\n  \"bindingAssemblies\": [ { \"assembly\": \"Calc.Steps\" } ]\n}\n");
        // Read as German, the English features would fail the project's load.
        TestFolders.Write(folder, "Calc.Specs/Features/Calculator.feature", "# language: en\n" + ReqnrollProjects.Feature);
        TestFolders.Write(folder, "Calc.Specs/Features/Shop.feature", "# language: en\n" + Feature);
        TestFolders.Write(folder, "Calc.Specs/Features/Laden.feature",
            "Funktionalität: Laden\n\nSzenario: Öffnen\n  Angenommen the shop opens on 31. Jänner 2024\n  Und the shop opens on 31. Januar 2024\n");
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Assert.Null(window.OpenFile(Path.Combine(folder, "Calc.Specs", "Features", "Laden.feature")));
            OpenDocument feature = window.EditorArea.Active!;
            Ui.WaitFor(() => feature.Markers.Count >= 1, () => $"the date de-AT does not read marked: {Said(feature)} "
                + $"(Calc.Specs' bindings: {window.Session.Steps.For(Path.Combine(folder, "Calc.Specs", "Calc.Specs.csproj"))?.Bindings.Count.ToString() ?? "none"}; {window.Status})",
                TimeSpan.FromMinutes(3));

            Marker januar = Assert.Single(feature.Markers);
            Assert.Equal(MarkOn(feature, "31. Januar 2024"), januar);
            Assert.Equal((MarkerKind.Error, FeatureAnalysis.Argument), (januar.Kind, januar.Code));
            Assert.Contains("as de-AT writes one", januar.Message, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    private static (MarkerKind, string?) Kind(Marker marker) => (marker.Kind, marker.Code);

    /// <summary>The marks of a C# file's definitions a run fails at for the count of their parameters.</summary>
    private static IEnumerable<Marker> Miscounted(OpenDocument steps) =>
        steps.Markers.Where(m => m.Message.EndsWith(": a run binds the step to it and fails there", StringComparison.Ordinal));

    /// <summary>The one mark over a text of the file's, where it is first written.</summary>
    private static Marker MarkOn(OpenDocument file, string text)
    {
        int at = file.Text.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal);
        return Assert.Single(file.Markers, m => m.Range.Start == at && m.Range.Length == text.Length);
    }

    private static string Said(OpenDocument file) =>
        string.Join("; ", file.Markers.Select(m => $"{file.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)}: {m.Message}"));
}
