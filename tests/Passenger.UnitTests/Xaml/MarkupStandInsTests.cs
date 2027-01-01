using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;

namespace Passenger.UnitTests.Xaml;

/// <summary>The half of a WPF page's class made where its markup compiler made none: it compiles beside the page's own code, and
/// has the members that code uses.</summary>
public class MarkupStandInsTests
{
    private const string Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private static string Window(string content, string more = "") => $"<Window x:Class=\"Shop.MainWindow\" xmlns=\"{Presentation}\"\n    xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:c=\"clr-namespace:Shop.Controls;assembly=Shop.Controls\" {more}>\n{content}\n</Window>\n";

    private static string? Of(string xaml, bool application = false) => MarkupStandIns.Of(xaml, "../../MainWindow.xaml", application,
        (space, name) => space == Presentation && name is "Window" or "Grid" or "TextBlock" ? "System.Windows." + name : null);

    private static IReadOnlyList<string> Fields(string xaml) =>
        [.. CSharpSyntaxTree.ParseText(Of(xaml)!, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken)
            .DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax>().Select(f => f.WithoutTrivia().NormalizeWhitespace().ToString())];

    [Fact]
    public void A_pages_named_elements_are_its_fields() => Cases.All(
        ("a control of a project that isn't built, by its namespace", () => Assert.Equal(["internal global::Shop.Controls.StockBox Stock;"], Fields(Window("<c:StockBox x:Name=\"Stock\" />")))),
        ("WPF's own, by what its assemblies map, named either way", () => Assert.Equal(["internal global::System.Windows.Grid Rows;", "internal global::System.Windows.TextBlock Title;"],
            Fields(Window("<Grid Name=\"Rows\"><TextBlock x:Name=\"Title\" /></Grid>")))),
        ("one whose type nothing tells is dynamic", () => Assert.Equal(["internal dynamic Chart;"], Fields(Window("<m:Chart xmlns:m=\"urn:charts\" x:Name=\"Chart\" />")))),
        ("one shown otherwise, and one named by a word of C#", () => Assert.Equal(["public global::System.Windows.Grid @checked;"], Fields(Window("<Grid x:Name=\"checked\" x:FieldModifier=\"public\" />")))),
        ("a name given twice is one field", () => Assert.Single(Fields(Window("<Grid><c:Item Name=\"Tea\" /><c:Item Name=\"Tea\" /></Grid>")))),
        ("one below more levels than a stack has room for", () => Assert.Equal(["internal global::System.Windows.Grid Deep;"],
            Fields(Window(string.Concat(Enumerable.Repeat("<Grid>", 50_000)) + "<Grid x:Name=\"Deep\" />" + string.Concat(Enumerable.Repeat("</Grid>", 50_000)))))),
        ("a template's parts are none", () => Assert.Empty(Fields(Window("<Window.Resources><DataTemplate><Grid x:Name=\"Row\" /></DataTemplate></Window.Resources>")))));

    [Fact]
    public void What_names_no_class_or_does_not_read_gets_none() => Cases.All(
        ("a dictionary", () => Assert.Null(Of($"<ResourceDictionary xmlns=\"{Presentation}\" />"))),
        ("XAML half typed", () => Assert.Null(Of(Window("<Grid>")))));

    [Fact]
    public void It_compiles_beside_the_pages_own_code()
    {
        const string wpf = "namespace System.Windows { public class Window { } public class Grid { } }\nnamespace Shop.Controls { public class StockBox { public void Show() { } } }\n";
        const string own = "namespace Shop { public partial class MainWindow : System.Windows.Window { public MainWindow() { InitializeComponent(); Stock.Show(); } } }\n";
        string code = Of(Window("<Grid><c:StockBox x:Name=\"Stock\" /></Grid>"), application: true)!;
        CSharpCompilation compiled = CSharpCompilation.Create("Shop", [.. ((string[])[wpf, own, code]).Select(c => CSharpSyntaxTree.ParseText(c, cancellationToken: TestContext.Current.CancellationToken))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.ConsoleApplication));
        Assert.Empty(compiled.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity >= DiagnosticSeverity.Warning));
    }
}
