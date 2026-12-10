using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Roslyn;

/// <summary>Go to Declaration of a library's member a XAML file names, by its name and kind, finds it in the library's
/// metadata: one its type declares, or a static class's C# extension property, which its extension block alone declares.</summary>
public sealed class LibraryMembersTests
{
    private const string Library = """
        namespace Shelf;

        public class Label
        {
            public string Text { get; set; } = "";
        }

        public static class LabelExtensions
        {
            public static int Count;

            extension(Label label)
            {
                public string Badge
                {
                    get => label.Text;
                    set => label.Text = value;
                }
            }
        }
        """;

    [Fact]
    public void A_librarys_member_named_from_xaml_is_found_on_its_type_or_in_its_extension_blocks()
    {
        MetadataReference runtime = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
        CSharpCompilation library = CSharpCompilation.Create("Shelf", [CSharpSyntaxTree.ParseText(Library, cancellationToken: TestContext.Current.CancellationToken)], [runtime], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using MemoryStream image = new();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = library.Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitted.Success, $"The library does not compile: {string.Join("; ", emitted.Diagnostics)}");
        CSharpCompilation app = CSharpCompilation.Create("App", [], [runtime, MetadataReference.CreateFromImage(image.ToArray())]);
        INamedTypeSymbol extensions = app.GetTypeByMetadataName("Shelf.LabelExtensions")!;

        ISymbol? badge = LibraryMembers.Named(extensions, "Badge", "P");
        Assert.True(badge is IPropertySymbol { ContainingType: { IsExtension: true, ExtensionParameter.Type.Name: "Label" } },
            $"Go to Declaration of the library's extension property found {badge?.ToDisplayString() ?? "nothing"}, not the property its extension block declares");
        Assert.True(LibraryMembers.Named(extensions, "Count", "F") is IFieldSymbol, "The class's own field was not found by its name and kind");
        Assert.Null(LibraryMembers.Named(extensions, "Badge", "F"));
        Assert.Null(LibraryMembers.Named(app.GetTypeByMetadataName("Shelf.Label")!, "Badge", "P"));
    }
}
