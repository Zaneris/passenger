using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.UnitTests.Xaml;

/// <summary>Create from usage in XAML: the member a binding lacks made in the very type it binds, and a converter a
/// resource key names made as a class that compiles.</summary>
public class CreateFromUsageTests
{
    private const string ViewModels = """
        namespace A
        {
            public class MainViewModel
            {
                public string Title { get; set; }
            }
        }

        namespace B
        {
            public class MainViewModel
            {
                public string Title { get; set; }
            }
        }

        """;

    [Fact]
    public void A_property_or_converter_made_from_a_use_is_made_in_the_type_and_namespace_named_as_csharp_writes_them() => Cases.All(
        ("a property a binding lacks is made in the type of its full name where its file declares another of the same name", A_property_a_binding_lacks_is_made_in_the_type_of_its_full_name_where_its_file_declares_another_of_the_same_name),
        ("a comment after a member or a using stays on its line as another is made after it", A_comment_after_a_member_or_a_using_stays_on_its_line_as_another_is_made_after_it),
        ("a property is made in a type whose namespace has more parts than a stack holds", A_property_is_made_in_a_type_whose_namespace_has_more_parts_than_a_stack_holds),
        ("a converter made for a key that is a csharp keyword names its class as csharp escapes it and compiles", () => Cases.Each<(string, string)>(
        [
            ("class", "@class"),
        ], row => A_converter_made_for_a_key_that_is_a_csharp_keyword_names_its_class_as_csharp_escapes_it_and_compiles(row.Item1, row.Item2))),
        ("a converter writes no using a global using in another file of the project brings in", A_converter_writes_no_using_a_global_using_in_another_file_of_the_project_brings_in));

    private void A_property_a_binding_lacks_is_made_in_the_type_of_its_full_name_where_its_file_declares_another_of_the_same_name()
    {
        const string Window = """
            <Window xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    xmlns:vm="using:B" x:DataType="vm:MainViewModel">
                <TextBlock Text="{Binding Subtitle}" />
            </Window>
            """;
        XamlFile file = XamlFiles.Read("MainWindow.axaml", Window, AvaloniaDialect.Instance, ("MainViewModel.cs", ViewModels));
        ClrType owner = Assert.IsType<ClrType>(file.Types.Find("B.MainViewModel"));
        XmlAttribute text = file.Tree.Elements.Single(e => e.LocalName == "TextBlock").Attribute("Text")!;
        XamlFix fix = Assert.IsType<XamlFix>(CreateFromUsage.Property(file, owner, "Subtitle", text, last: true));
        Assert.Equal(XamlFiles.PathOf("MainViewModel.cs"), fix.Path);

        string made = XamlFiles.Applied(ViewModels, fix.Edits(ViewModels));
        string[] spaces = made.Split("namespace B", StringSplitOptions.None);
        Assert.True(spaces.Length == 2 && !spaces[0].Contains("Subtitle", StringComparison.Ordinal) && spaces[1].Contains("public object Subtitle { get; set; }", StringComparison.Ordinal),
            $"Create property for a binding of B.MainViewModel did not make it in B's class, the binding still finding nothing:\n{made}");
    }

    private void A_comment_after_a_member_or_a_using_stays_on_its_line_as_another_is_made_after_it()
    {
        const string Model = "using System; // for dates\n\nnamespace Shop;\n\npublic class Order\n{\n    public DateTime Made { get; set; } // when it came\n}\n";
        const string Window = "<Window xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:vm=\"using:Shop\" x:DataType=\"vm:Order\">\n"
            + "    <ItemsControl ItemsSource=\"{Binding Lines}\" />\n</Window>\n";
        XamlFile file = XamlFiles.Read("MainWindow.axaml", Window, AvaloniaDialect.Instance, ("Order.cs", Model),
            ("Items.cs", "namespace Avalonia.Controls;\n\npublic class ItemsControl : Control\n{\n    public System.Collections.IEnumerable? ItemsSource { get; set; }\n}\n"));
        XmlAttribute items = file.Tree.Elements.Single(e => e.LocalName == "ItemsControl").Attribute("ItemsSource")!;
        XamlFix fix = Assert.IsType<XamlFix>(CreateFromUsage.Property(file, Assert.IsType<ClrType>(file.Types.Find("Shop.Order")), "Lines", items, last: true));
        string made = XamlFiles.Applied(Model, fix.Edits(Model));
        string[] lines = made.Split('\n');
        Assert.True(lines.Contains("using System; // for dates") && lines.Contains("    public DateTime Made { get; set; } // when it came") && made.Contains(" Lines", StringComparison.Ordinal),
            $"The comments did not stay with the lines they speak of:\n{made}");
    }

    private void A_property_is_made_in_a_type_whose_namespace_has_more_parts_than_a_stack_holds()
    {
        string space = "a" + string.Concat(Enumerable.Repeat(".a", 30_000));
        string models = $"namespace {space}\n{{\n    public class Order\n    {{\n        public string Title {{ get; set; }}\n    }}\n}}\n";
        string window = $"<Window xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:vm=\"using:{space}\" x:DataType=\"vm:Order\">"
            + "<TextBlock Text=\"{Binding Subtitle}\" /></Window>";
        SmallStack.Run(() =>
        {
            XamlFile file = XamlFiles.Read("MainWindow.axaml", window, AvaloniaDialect.Instance, ("Models.cs", models));
            ClrType owner = Assert.IsType<ClrType>(file.Types.Find(space + ".Order"));
            XmlAttribute text = file.Tree.Elements.Single(e => e.LocalName == "TextBlock").Attribute("Text")!;
            XamlFix fix = Assert.IsType<XamlFix>(CreateFromUsage.Property(file, owner, "Subtitle", text, last: true));
            Assert.Contains("public object Subtitle { get; set; }", XamlFiles.Applied(models, fix.Edits(models)), StringComparison.Ordinal);
        });
    }

    private void A_converter_made_for_a_key_that_is_a_csharp_keyword_names_its_class_as_csharp_escapes_it_and_compiles(string key, string declared)
    {
        string window = "<Window xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">\n"
            + $"    <TextBlock Text=\"{{Binding Title, Converter={{StaticResource {key}}}}}\" />\n</Window>\n";
        XamlFile file = XamlFiles.Read("MainWindow.axaml", window, AvaloniaDialect.Instance);
        XamlFix fix = Assert.IsType<XamlFix>(CreateFromUsage.Converter(file, key));
        XamlFileChange made = Assert.Single(fix.Others);
        Assert.Equal(XamlFiles.PathOf(key + ".cs"), made.Path);
        Assert.Contains($"public class {declared} : IValueConverter", made.Made, StringComparison.Ordinal);
        IReadOnlyList<Diagnostic> errors = Errors(made.Made!);
        Assert.True(errors.Count == 0, $"The converter made for the key '{key}' does not compile:\n{string.Join("\n", errors)}\n{made.Made}");
        Assert.Contains($"<local:{key} x:Key=\"{key}\" />", XamlFiles.Applied(window, fix.Edits(window)), StringComparison.Ordinal);
    }

    /// <summary>A converter made in a project whose other file declares global usings of the namespaces it takes writes no
    /// using of its own for them, and compiles with the project's.</summary>
    private void A_converter_writes_no_using_a_global_using_in_another_file_of_the_project_brings_in()
    {
        const string Usings = "global using System;\nglobal using System.Globalization;\nglobal using Avalonia.Data.Converters;\n";
        string window = "<Window xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">\n"
            + "    <TextBlock Text=\"{Binding Title, Converter={StaticResource ShoutConverter}}\" />\n</Window>\n";
        XamlFile file = XamlFiles.Read("MainWindow.axaml", window, AvaloniaDialect.Instance, ("GlobalUsings.cs", Usings));
        string made = Assert.Single(Assert.IsType<XamlFix>(CreateFromUsage.Converter(file, "ShoutConverter")).Others).Made!;
        Assert.True(!made.Contains("using ", StringComparison.Ordinal),
            $"The converter wrote usings the project's other file brings in for every file, which the compiler marks unneeded:\n{made}");
        IReadOnlyList<Diagnostic> errors = Errors(made, Usings);
        Assert.True(errors.Count == 0, $"The converter made without the usings does not compile with the project's global ones:\n{string.Join("\n", errors)}\n{made}");
    }

    /// <summary>The errors a file of C# compiles with, Avalonia's IValueConverter declared beside it, and the project's other
    /// files' code when given.</summary>
    private static IReadOnlyList<Diagnostic> Errors(string code, string others = "")
    {
        CSharpCompilation compilation = Base.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code), CSharpSyntaxTree.ParseText(others));
        return [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)];
    }

    private static readonly CSharpCompilation Base = CSharpCompilation.Create("Made", [CSharpSyntaxTree.ParseText("""
            namespace Avalonia.Data.Converters
            {
                public interface IValueConverter
                {
                    object? Convert(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture);

                    object? ConvertBack(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture);
                }
            }
            """)], PlatformReferences.System, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
}
