using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Roslyn;

/// <summary>The C# extension properties a MAUI page's generated code sets are read from its calls of each one's setter on its
/// class, as MAUI's generator writes them, whether the class is the app's own or a library's, so XAML Hot Reload makes the
/// page again where MAUI's patch would leave them out; a call of another static method, or a property set, is none.</summary>
public sealed class ExtensionSettersTests
{
    private const string Controls = """
        namespace Shelf;

        public class View
        {
        }

        public class Label : View
        {
            public string Text { get; set; } = "";
        }

        public static class LabelExtensions
        {
            extension(Label label)
            {
                public string Tag
                {
                    get => label.Text;
                    set => label.Text = value;
                }
            }

            extension(View view)
            {
                public double Wide { get => 0; set { } }
            }

            public static void set_Other(Label label, int value)
            {
            }
        }
        """;

    private const string Page = """
        namespace App;

        public partial class MainPage
        {
            private void InitializeComponent()
            {
                var label1 = new global::Shelf.Label();
                label1.Text = "Hello";
                global::Shelf.LabelExtensions.set_Tag(label1, "greeting");
                global::Shelf.LabelExtensions.set_Wide(label1, (double)(300D));
                global::Shelf.LabelExtensions.set_Other(label1, 1);
            }
        }
        """;

    [Fact]
    public void A_pages_generated_code_sets_the_extension_properties_whose_setters_it_calls() => Cases.Each<bool>([false, true], library =>
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        MetadataReference runtime = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
        SyntaxTree page = CSharpSyntaxTree.ParseText(Page, cancellationToken: cancel);
        CSharpCompilation app;
        if (library)
        {
            CSharpCompilation shelf = CSharpCompilation.Create("Shelf", [CSharpSyntaxTree.ParseText(Controls, cancellationToken: cancel)], [runtime],
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using MemoryStream image = new();
            Assert.True(shelf.Emit(image, cancellationToken: cancel).Success, "The controls do not compile");
            app = CSharpCompilation.Create("App", [page], [runtime, MetadataReference.CreateFromImage(image.ToArray())], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        }
        else
        {
            app = CSharpCompilation.Create("App", [page, CSharpSyntaxTree.ParseText(Controls, cancellationToken: cancel)], [runtime], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        }
        Assert.Empty(app.GetDiagnostics(cancel).Where(d => d.Severity == DiagnosticSeverity.Error));
        List<(string Set, ITypeSymbol Element)> sets = ExtensionSetters.In(app.GetSemanticModel(page), page.GetRoot(cancel), cancel);
        Assert.Equal(["Shelf.LabelExtensions.set_Tag(\"greeting\")", "Shelf.LabelExtensions.set_Wide((double)(300D))"], sets.Select(s => s.Set));
        Assert.Equal(["Label", "View"], sets.Select(s => s.Element.Name));
    });
}
