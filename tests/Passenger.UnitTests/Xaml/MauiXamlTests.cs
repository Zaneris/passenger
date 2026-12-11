using Microsoft.CodeAnalysis.CSharp;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.UnitTests.Xaml;

/// <summary>What MAUI's XAML reads that Avalonia's and WPF's do not: a file that declares no namespace has MAUI's
/// implicit ones (its default the global namespace, which maps MAUI's own and what the project maps to it; <c>x:</c>
/// XAML 2009's), bindings compile where an <c>x:DataType</c> names a type, a value in braces that starts with no markup
/// extension is a C# expression read and placed as MAUI's generator reads it, and the Windows head's WinUI XAML is no
/// MAUI XAML.</summary>
public sealed class MauiXamlTests
{
    private const string Page = """
        <ContentPage x:Class="App.MainPage" x:DataType="local:MainViewModel" xmlns:local="clr-namespace:App">
            <Label x:Name="Title" Text="{Binding Greeting}" />
            <VerticalStackLayout x:DataType="{x:Null}">
                <Label Text="{Binding Greeting}" />
            </VerticalStackLayout>
        </ContentPage>
        """;

    [Fact]
    public void Mauis_xaml_reads_its_implicit_namespaces_compiled_bindings_platforms_and_heads() => Cases.All(
        ("A file that declares no namespace reads xaml 2009s directives and mauis global namespace by default", A_file_that_declares_no_namespace_reads_xaml_2009s_directives_and_mauis_global_namespace_by_default),
        ("MAUI's global namespace maps its own namespaces and those the project maps to it", Mauis_global_namespace_maps_its_own_namespaces_and_those_the_project_maps_to_it),
        ("bindings compile where an x data type names a type and not below one of x null", Bindings_compile_where_an_x_data_type_names_a_type_and_not_below_one_of_x_null),
        ("a namespaces target platform is read and a project builds for it only where its framework names that platform", A_namespaces_target_platform_is_read_and_a_project_builds_for_it_only_where_its_framework_names_that_platform),
        ("the windows heads winui xaml is left out of mauis", The_windows_heads_winui_xaml_is_left_out_of_mauis),
        ("a csharp extension property is set by its name in the default namespace and through its class as mauis generator sets one", A_csharp_extension_property_is_set_by_its_name_in_the_default_namespace_and_through_its_class_as_mauis_generator_sets_one),
        ("a csharp extension property a referenced projects generator declares is set by its name where that projects generated code maps its class",
            A_csharp_extension_property_a_referenced_projects_generator_declares_is_set_by_its_name_where_that_projects_generated_code_maps_its_class),
        ("mauis hot reload patch passes over a change to a csharp extension property and over no other", () => Cases.Each<(string, string, bool)>(
        [
            ("Text=\"Hello\"", "Text=\"Hi\"", false),
            ("<VerticalStackLayout>", "<VerticalStackLayout>\n<BoxView />", false),
            ("Tag=\"a\"", "Tag=\"b\"", true),
            (" Tag=\"a\"", "", true),
            ("Text=\"Other\"", "Text=\"Other\" Note=\"c\"", true),
            ("<VerticalStackLayout>", "<VerticalStackLayout>\n<Label Tag=\"a\" />", true),
            ("x:Name=\"Title\"", "x:Name=\"Heading\"", true),
        ], row => Mauis_hot_reload_patch_passes_over_a_change_to_a_csharp_extension_property_and_over_no_other(row.Item1, row.Item2, row.Item3))),
        ("a csharp extension property is set only where the project resolves a maui whose generator sets one", () => Cases.Each<(string?, bool)>(
        [
            ("11.0.10", false),
            ("11.0.20", true),
            ("12.0.0-preview.1.26101.3", true),
            (null, true),
        ], row => A_csharp_extension_property_is_set_only_where_the_project_resolves_a_maui_whose_generator_sets_one(row.Item1, row.Item2))));

    private void A_file_that_declares_no_namespace_reads_xaml_2009s_directives_and_mauis_global_namespace_by_default()
    {
        XmlTree tree = XmlTree.Parse(Page);
        XmlElement root = tree.Root!;
        Assert.Equal(XamlDialect.Xaml2009Uri, XamlFile.DeclaredUri(root, "x"));
        Assert.Equal(MauiDialect.GlobalUri, XamlFile.DeclaredUri(root, string.Empty));
        Assert.Equal("App.MainPage", XamlFile.ClassAttribute(tree)?.Value);
        Assert.Equal("Title", XamlFile.NameAttribute(root.Children[0])?.Value);
        XamlFileSummary summary = XamlFileSummary.Of("MainPage.xaml", tree, (_, _) => null);
        Assert.Equal("App.MainPage", summary.Class);
        Assert.Equal("Title", Assert.Single(summary.Names).Name);
    }

    private void Mauis_global_namespace_maps_its_own_namespaces_and_those_the_project_maps_to_it()
    {
        const string Mapped = """
            [assembly: Microsoft.Maui.Controls.XmlnsDefinition("http://schemas.microsoft.com/dotnet/2021/maui", "App.Controls")]
            [assembly: Microsoft.Maui.Controls.XmlnsDefinition("http://schemas.microsoft.com/dotnet/maui/global", "App.Pages")]

            namespace App.Controls
            {
                public class Card
                {
                }
            }

            namespace App.Pages
            {
                public class Home
                {
                }
            }
            """;
        SourceTypes source = SourceTypes.Read(XamlFiles.PathOf("Mapped.cs"), Mapped, "App", CSharpParseOptions.Default);
        TypeSystem types = new([], [source], "App", implied: MauiDialect.Instance.ImpliedDefinitions("App"));
        Assert.Equal(["App.Controls", "App.Pages"], types.ClrNamespacesOf(MauiDialect.GlobalUri).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(types.XmlnsDefinitions, d => d.ClrNamespace.Contains("://", StringComparison.Ordinal));
    }

    private void Bindings_compile_where_an_x_data_type_names_a_type_and_not_below_one_of_x_null()
    {
        XamlFile file = XamlFiles.Read("MainPage.xaml", Page, MauiDialect.Instance);
        XmlElement[] labels = [.. file.Tree.Elements.Where(e => e.LocalName == "Label")];
        Assert.True(file.CompilesBindingsAt(labels[0]), "A binding under the page's x:DataType was read as not compiled");
        Assert.False(file.CompilesBindingsAt(labels[1]), "A binding under x:DataType=\"{x:Null}\" was read as compiled");
    }

    [Fact]
    public void A_value_in_braces_with_no_markup_extension_is_a_csharp_expression_read_and_placed_as_mauis_generator_reads_it() => Cases.All(
        ("a value in braces that starts with no markup extension is a csharp expression", () => Cases.Each<(string, bool)>(
        [
            ("{Greeting}", true),
            ("{(s, e) => Count++}", true),
            ("{Count GT 0}", true),
            ("{Binding Greeting}", false),
            ("{}{Literal}", false),
        ], row => A_value_in_braces_that_starts_with_no_markup_extension_is_a_csharp_expression(row.Item1, row.Item2))),
        ("an expression still being typed is read as far as it is written", () => An_expressions_code_is_read_as_mauis_source_generator_reads_it("{Owner.", "Owner.")),
        ("a prefixed type is written by its csharp name and an attached property read as its getters call", A_prefixed_type_is_written_by_its_csharp_name_and_an_attached_property_read_as_its_getters_call),
        ("a prefixed type in an interpolations hole is put in parentheses before its alignment or format", () => Cases.Each<(string, string)>(
        [
            ("{$'{local:Helper.Greeting}, {Name}'}", "$\"{(global::App.Helper.Greeting)}, {Name}\""),
            ("{$'{ local:Helper.Count :N0} of {Total,4}'}", "$\"{ (global::App.Helper.Count) :N0} of {Total,4}\""),
            ("{$'{local:Helper.Pick<int, string>(Count),6:x}'}", "$\"{(global::App.Helper.Pick<int, string>(Count)),6:x}\""),
            ("{$'{label.(local:Layout.Row)}'}", "$\"{(global::App.Layout.GetRow(label))}\""),
            ("{local:Helper.Greeting + $'{Name}'}", "global::App.Helper.Greeting + $\"{Name}\""),
        ], row => A_prefixed_type_in_an_interpolations_hole_is_put_in_parentheses_before_its_alignment_or_format(row.Item1, row.Item2))),
        ("a prefixed type is left as written where mauis generator reads it otherwise", () => Cases.Each<(string, string)>(
        [
            ("{Name + $'{local:Helper.Greeting + local:Helper.Greeting}'}", "Name + $\"{(global::App.Helper.Greeting + local):Helper.Greeting}\""),
            ("{$'{local:Helper.Twice(local:Helper.Seven)}'}", "$\"{(global::App.Helper.Twice(global::App.Helper.Seven))}\""),
            ("{(local:Helper.Seven) GT Count}", "(local:Helper.Seven) > Count"),
            ("{(tools:Numbers.Seven) GT Count}", "(global::App.Tools.Numbers.Seven) > Count"),
            ("{Math.Max(local:Helper.Seven, Count) GT 3}", "Math.Max(global::App.Helper.Seven, Count) > 3"),
            ("{A ? local:Helper.Greeting : Name}", "A ? global::App.Helper.Greeting : Name"),
            ("{local:Helper.Kept(local:Helper.Seven) GT Count}", "global::App.Helper.Kept(local:Helper.Seven) > Count"),
            ("{Math.Max(local:Helper.Twice(Count), Count) GT 3}", "Math.Max(global::App.Helper.Twice(Count), Count) > 3"),
            ("{(Count is int local AND $'{local:Helper.Seven}' != Name)}", "(Count is int local && $\"{local:Helper.Seven}\" != Name)"),
            ("{local:Nope.Seven GT Count}", "global::App.Nope.Seven > Count"),
        ], row => A_prefixed_type_is_left_as_written_where_mauis_generator_reads_it_otherwise(row.Item1, row.Item2))),
        ("a prefixed type no type has is named in its prefixs one namespace", A_prefixed_type_no_type_has_is_named_in_its_prefixs_one_namespace),
        ("each place of an expressions code is a place of its value as written", Each_place_of_an_expressions_code_is_a_place_of_its_value_as_written),
        ("a caret in an expression being typed finds it with the page its x data type and whether its first name is still open", A_caret_in_an_expression_being_typed_finds_it_with_the_page_its_x_data_type_and_whether_its_first_name_is_still_open));

    private void A_value_in_braces_that_starts_with_no_markup_extension_is_a_csharp_expression(string value, bool expression)
    {
        HashSet<string> extensions = ["Binding", "StaticResource"];
        Assert.Equal(expression, MauiDialect.Instance.IsExpression(value, extensions.Contains));
        Assert.False(WpfDialect.Instance.IsExpression(value, extensions.Contains), $"WPF read {value} as a C# expression");
    }

    private void An_expressions_code_is_read_as_mauis_source_generator_reads_it(string value, string code)
    {
        Assert.Equal(code, MauiExpressionCode.Of(value)?.Code);
    }

    private void A_prefixed_type_is_written_by_its_csharp_name_and_an_attached_property_read_as_its_getters_call()
    {
        Dictionary<string, string> types = new() { ["local:Helper"] = "global::App.Helper" };
        MauiExpressionCode code = MauiExpressionCode.Of("{local:Helper.Shout(Name) + label.(Grid.Row) + \"local:Helper\"}", types)!;
        Assert.Equal("global::App.Helper.Shout(Name) + Grid.GetRow(label) + \"local:Helper\"", code.Code);
        Assert.Equal(["local:Helper"], MauiExpressionCode.PrefixedNames(MauiExpressionCode.Of("{local:Helper.Shout(x:Null) + \"vm:Person\"}")!.Code));
        int row = code.Code.IndexOf("Row", StringComparison.Ordinal);
        Assert.Equal("{local:Helper.Shout(Name) + label.(Grid.Row)".IndexOf("Row", StringComparison.Ordinal), code.WrittenAt(row));
        int label = code.Code.IndexOf("label", StringComparison.Ordinal);
        Assert.Equal("{local:Helper.Shout(Name) + ".Length, code.WrittenAt(label));
        Assert.Equal("{local:".Length, code.WrittenAt(code.Code.IndexOf("Helper", StringComparison.Ordinal)));
        Assert.Equal("{this.(Grid.Row)}", "{" + MauiExpressionCode.Of("{this.(Grid.Row)}")!.Code.Replace("Grid.GetRow(this)", "this.(Grid.Row)", StringComparison.Ordinal) + "}");
    }

    private static void A_prefixed_type_in_an_interpolations_hole_is_put_in_parentheses_before_its_alignment_or_format(string value, string written)
    {
        Dictionary<string, string> types = new() { ["local:Helper"] = "global::App.Helper", ["local:Layout"] = "global::App.Layout" };
        MauiExpressionCode code = MauiExpressionCode.Of(value, types)!;
        Assert.Equal(written, code.Code);
        string own = value.Contains("Helper", StringComparison.Ordinal) ? "Helper" : "Layout";
        Assert.Equal(value.IndexOf(own, StringComparison.Ordinal), code.WrittenAt(code.Code.IndexOf(own, StringComparison.Ordinal)));
    }

    /// <summary>A page's project: its class and data type, a helper in its namespace, which C# reaches unqualified, and one in
    /// another, which it reaches only by its namespace.</summary>
    private const string PageCode = """
        namespace App
        {
            public partial class MainPage { }

            public class Model
            {
                public bool A { get; set; }
                public int Count { get; set; }
                public string Name { get; set; } = "";
            }

            public static class Helper
            {
                public static string Greeting => "hi";
                public static int Seven => 7;
                public static int Twice(int value) => value * 2;
                public static int Kept(int local) => local;
            }
        }

        namespace App.Tools
        {
            public static class Numbers
            {
                public static int Seven => 7;
            }
        }
        """;

    private static void A_prefixed_type_is_left_as_written_where_mauis_generator_reads_it_otherwise(string value, string written)
    {
        CSharpCompilation compilation = CSharpCompilation.Create("App", [Passenger.Languages.CSharp.CSharpParsing.Parse(PageCode)]);
        MauiExpressionScope scope = new(compilation, compilation.GetTypeByMetadataName("App.MainPage"), compilation.GetTypeByMetadataName("App.Model"));
        Dictionary<string, string> types = new()
        {
            ["local:Helper"] = "global::App.Helper",
            ["tools:Numbers"] = "global::App.Tools.Numbers",
            ["local:Nope"] = "global::App.Nope",
        };
        Assert.Equal(written, MauiExpressionCode.Of(value, types, scope)?.Code);
    }

    private void A_prefixed_type_no_type_has_is_named_in_its_prefixs_one_namespace()
    {
        const string Page = """
            <ContentPage x:Class="App.MainPage" x:DataType="local:Model" xmlns:local="clr-namespace:App">
                <Label Text="{local:Helper.Greeting + local:Nope.Greeting + Name}" />
            </ContentPage>
            """;
        XamlFile file = XamlFiles.Read("MainPage.xaml", Page, MauiDialect.Instance, ("MainPage.cs", PageCode));
        XamlExpression expression = Assert.Single(XamlExpressions.In(file));
        Assert.Equal("global::App.Helper", expression.Types["local:Helper"]);
        Assert.Equal("global::App.Nope", expression.Types["local:Nope"]);
    }

    private void Each_place_of_an_expressions_code_is_a_place_of_its_value_as_written()
    {
        MauiExpressionCode code = MauiExpressionCode.Of("{A &amp;&amp; B GT 'c'}")!;
        Assert.Equal("A && B > \"c\"", code.Code);
        Assert.Equal(1, code.Start);
        Assert.Equal(22, code.End);
        Assert.Equal(14, code.WrittenAt(code.Code.IndexOf('B', StringComparison.Ordinal)));
        Assert.Equal(code.Code.IndexOf('B', StringComparison.Ordinal), code.CodeAt(14));
        Assert.Equal(16, code.WrittenAt(code.Code.IndexOf('>', StringComparison.Ordinal)));
        Assert.Equal(code.Code.IndexOf('&', StringComparison.Ordinal), code.CodeAt(3));
        Assert.Null(MauiExpressionCode.Of("{}"));
        Assert.Null(MauiExpressionCode.Of("Plain"));
    }

    private void A_caret_in_an_expression_being_typed_finds_it_with_the_page_its_x_data_type_and_whether_its_first_name_is_still_open()
    {
        const string Typed = """
            <ContentPage x:Class="App.MainPage" x:DataType="local:MainViewModel" xmlns:local="clr-namespace:App" Title="{">
                <Label Text="{Owner.Na" Clicked="{(s, e) => Count++}" />
                <Label Text="{Gr}" />
                <Label Text="Plain" Style="{{StaticResource Headline}" />
            </ContentPage>
            """;
        const string Code = """
            namespace App
            {
                public partial class MainPage { }

                public class MainViewModel
                {
                    public string Greeting { get; set; } = "";
                }
            }
            """;
        XamlFile file = XamlFiles.Read("MainPage.xaml", Typed, MauiDialect.Instance, ("MainPage.cs", Code));
        (XamlExpression owner, bool ownerHead) = XamlExpressions.At(file, Typed.IndexOf("Owner.Na", StringComparison.Ordinal) + "Owner.Na".Length)!.Value;
        Assert.False(ownerHead, "A caret past the expression's first name was read as in it");
        Assert.Equal("Owner.Na", owner.Code.Code);
        Assert.Equal("App.MainPage", owner.RootType);
        Assert.Equal("App.MainViewModel", owner.DataType);
        (XamlExpression greeting, bool greetingHead) = XamlExpressions.At(file, Typed.IndexOf("{Gr", StringComparison.Ordinal) + 2)!.Value;
        Assert.True(greetingHead, "A caret in the expression's first name was read as past it");
        Assert.Equal("Gr", greeting.Code.Code);
        Assert.Null(XamlExpressions.At(file, Typed.IndexOf("Plain", StringComparison.Ordinal) + 2));
        Assert.Null(XamlExpressions.At(file, Typed.IndexOf("{StaticResource ", StringComparison.Ordinal) + "{StaticResource ".Length));
        (XamlExpression title, bool titleHead) = XamlExpressions.At(file, Typed.IndexOf("Title=\"{", StringComparison.Ordinal) + "Title=\"{".Length)!.Value;
        Assert.True(titleHead, "A caret right after an expression's brace was read as past its first name");
        Assert.Equal("App.MainViewModel", title.DataType);
        Assert.Equal(["{Gr}"], XamlExpressions.In(file).Select(e => e.Attribute.Value).Where(v => v.StartsWith("{G", StringComparison.Ordinal)));
    }

    /// <summary>MAUI's controls, the page, and three static classes of extension blocks: two in a namespace mapped to MAUI's
    /// own, one in a namespace no xmlns maps.</summary>
    internal const string Extended = """
        using Microsoft.Maui.Controls;

        [assembly: XmlnsDefinition("http://schemas.microsoft.com/dotnet/2021/maui", "Microsoft.Maui.Controls")]
        [assembly: XmlnsDefinition("http://schemas.microsoft.com/dotnet/2021/maui", "App.Extensions")]

        namespace Microsoft.Maui.Controls
        {
            public sealed class XmlnsDefinitionAttribute(string uri, string clr) : System.Attribute { }
            public class VisualElement { }
            public class View : VisualElement { }
            public class Label : View { public string Text { get; set; } = ""; }
            public class Button : View { }
            public class ContentPage : View { }
        }

        namespace App
        {
            public partial class MainPage : ContentPage { }
        }

        namespace App.Extensions
        {
            public static class LabelExtensions
            {
                extension(Label label)
                {
                    public string Tag { get => ""; set { } }
                    public string Text { get => ""; set { } }
                    public string Shown => "";
                    public string Inner { get => ""; internal set { } }
                    public static string Kind { get => ""; set { } }
                    public string Twice { get => ""; set { } }
                }

                extension(View view) { public string Note { get => ""; set { } } }

                extension(VisualElement element) { public string Note { get => ""; set { } } }

                extension<T>(T item) where T : Label { public string Generic { get => ""; set { } } }
            }

            public static class MoreExtensions
            {
                extension(Label label) { public string Twice { get => ""; set { } } }
            }
        }

        namespace App.Hidden
        {
            public static class HiddenExtensions
            {
                extension(Label label) { public string Secret { get => ""; set { } } }
            }
        }
        """;

    private void A_csharp_extension_property_is_set_by_its_name_in_the_default_namespace_and_through_its_class_as_mauis_generator_sets_one()
    {
        const string Page = """
            <ContentPage x:Class="App.MainPage" xmlns:local="clr-namespace:App.Extensions" xmlns:hidden="clr-namespace:App.Hidden">
                <Label Tag="a" Note="b" Text="c" hidden:HiddenExtensions.Secret="d" local:LabelExtensions.Tag="e" Secret="f" Shown="g" Inner="h" Kind="i" Generic="j" Twice="k" local:Tag="l">
                    <local:LabelExtensions.Tag>m</local:LabelExtensions.Tag>
                    <Label.Tag>n</Label.Tag>
                </Label>
                <Button Note="o" Tag="p" />
                <Label  />
            </ContentPage>
            """;
        XamlFile file = XamlFiles.Read("MainPage.xaml", Page, MauiDialect.Instance, ("Extended.cs", Extended));
        XmlElement label = file.Tree.Elements.First(e => e.LocalName == "Label");
        XmlElement button = file.Tree.Elements.First(e => e.LocalName == "Button");
        XamlProperty? Set(XmlElement element, string attribute) => file.MeaningOf(element.Attribute(attribute)!).Property;
        string ReceiverOf(XmlElement element, string attribute) => file.Types.Resolve(Set(element, attribute)?.ClrProperty?.Receiver)?.FullName ?? "none";
        XamlAttributeMeaning tag = file.MeaningOf(label.Attribute("Tag")!);
        Assert.Equal(XamlAttributeKind.Property, tag.Kind);
        Assert.Equal((XamlPropertyKind.Extension, "LabelExtensions", "Microsoft.Maui.Controls.Label"), (tag.Property?.Kind, tag.Property?.Owner.Name, ReceiverOf(label, "Tag")));
        Assert.Equal("Microsoft.Maui.Controls.View", ReceiverOf(label, "Note"));
        Assert.Equal("Microsoft.Maui.Controls.View", ReceiverOf(button, "Note"));
        Assert.Equal(XamlPropertyKind.Clr, Set(label, "Text")?.Kind);
        Assert.Equal("Microsoft.Maui.Controls.Label", ReceiverOf(label, "hidden:HiddenExtensions.Secret"));
        Assert.Equal("Microsoft.Maui.Controls.Label", ReceiverOf(label, "local:LabelExtensions.Tag"));
        Assert.Equal("Tag", file.PropertyElement(label.Children.First(c => c.Name == "local:LabelExtensions.Tag")).Property?.Name);
        Assert.Null(file.PropertyElement(label.Children.First(c => c.Name == "Label.Tag")).Property);
        // As MAUI's generator refuses each: unmapped, get-only, internal, static, generic, ambiguous, prefixed, Label's, Button's.
        string[] marked = [.. XamlDiagnostics.Of(file).Select(d => Page[d.Range.Start..d.Range.End])];
        Assert.Equal(["Secret", "Shown", "Inner", "Kind", "Generic", "Twice", "local:Tag", "Tag", "Tag"], marked);

        string[] offered = [.. XamlCompletion.At(file, Page.IndexOf("<Label  />", StringComparison.Ordinal) + "<Label ".Length)?.Items.Select(i => i.Label) ?? []];
        Assert.Equal(["Note", "Tag", "Text"], offered.Where(l => l is "Tag" or "Note" or "Text" or "Twice" or "Shown" or "Inner" or "Kind" or "Generic").Order(StringComparer.Ordinal));
        Assert.Contains("hidden:HiddenExtensions.Secret", offered);
        Assert.DoesNotContain(offered, l => l.Contains("LabelExtensions.", StringComparison.Ordinal));
        XamlTarget declared = XamlNavigation.At(file, Page.IndexOf("Tag=", StringComparison.Ordinal) + 1)!.Targets[0];
        Assert.Equal((XamlFiles.PathOf("Extended.cs"), Extended.Split('\n').ToList().FindIndex(l => l.Contains("public string Tag", StringComparison.Ordinal))),
            (declared.Place?.Path, declared.Place?.Line));

        XamlFile wpf = XamlFiles.Read("MainPage.xaml", Page, WpfDialect.Instance, ("Extended.cs", Extended));
        XmlElement wpfLabel = wpf.Tree.Elements.First(e => e.LocalName == "Label");
        Assert.True(wpf.MeaningOf(wpfLabel.Attribute("Tag")!).Kind == XamlAttributeKind.Unknown, "WPF's compiler sets no extension property, but Tag was read as set");
        Assert.Equal(XamlAttributeKind.Unknown, wpf.MeaningOf(wpfLabel.Attribute("hidden:HiddenExtensions.Secret")!).Kind);
    }

    /// <summary>A static class of an extension block a referenced project's source generator alone declares, with the
    /// XmlnsDefinition its generator declares mapping the class's namespace to MAUI's own, both of that project's assembly as
    /// the language server tells them: a Label sets the block's Badge by its name, which a class of the app's assembly would
    /// not, as the definition maps the namespace in the referenced project's assembly alone.</summary>
    private void A_csharp_extension_property_a_referenced_projects_generator_declares_is_set_by_its_name_where_that_projects_generated_code_maps_its_class()
    {
        const string Page = "<ContentPage x:Class=\"App.MainPage\"><Label Badge=\"new\" /></ContentPage>";
        SourceTypes controls = SourceTypes.Read(XamlFiles.PathOf("Extended.cs"), Extended, "App", CSharpParseOptions.Default);
        GeneratedAttribute mapped = new(new ClrAttribute("Microsoft.Maui.Controls.XmlnsDefinitionAttribute", ["http://schemas.microsoft.com/dotnet/2021/maui", "Tags"], []), "Tags");
        GeneratedMember badge = new("Badge", MemberKind.Property, TypeRef.Named("System.String"), false, true, [], [], [], null, TypeRef.Named("Microsoft.Maui.Controls.Label"));
        GeneratedShape shape = new("Tags", "LabelTags", null, ClrTypeKind.Class, TypeRef.Named("System.Object"), [], [], IsAbstract: false, IsStatic: true, HasDefaultConstructor: false, []);
        foreach ((string? assembly, XamlAttributeKind expected) in ((string?, XamlAttributeKind)[])[("Tags", XamlAttributeKind.Property), (null, XamlAttributeKind.Unknown)])
        {
            TypeSystem types = new([], [controls, SourceTypes.Attributing(XamlFiles.PathOf("App.csproj"), [mapped.Attribute], mapped.AssemblyName)], "App",
                implied: MauiDialect.Instance.ImpliedDefinitions("App"), generated: [new GeneratedPart("Tags.LabelTags", [], [badge], shape, assembly)]);
            XamlProject project = XamlFiles.Project(MauiDialect.Instance, ("Extended.cs", Extended));
            XamlFile file = new(XamlFiles.PathOf("MainPage.xaml"), XmlTree.Parse(Page),
                new XamlProject(project.Inputs, types, project.Dialect, project.Files, project.Assets, project.ThemeKeys, project.Referenced));
            XamlAttributeMeaning set = file.MeaningOf(file.Tree.Elements.First(e => e.LocalName == "Label").Attribute("Badge")!);
            Assert.True(set.Kind == expected && (expected == XamlAttributeKind.Unknown || set.Property is { Kind: XamlPropertyKind.Extension, Owner.FullName: "Tags.LabelTags" }),
                $"Badge, of LabelTags in {assembly ?? "the app's assembly"}, was read as {set.Kind} of {set.Property?.Owner.FullName}");
        }
    }

    /// <summary>A page's change, an edit of <paramref name="was"/> into <paramref name="made"/>: MAUI's patch of an open page
    /// sets no C# extension property, so one that sets, changes or takes one out, on an element kept, renamed or added, is
    /// passed over, and the page made again; one that leaves them as they were is not.</summary>
    private static void Mauis_hot_reload_patch_passes_over_a_change_to_a_csharp_extension_property_and_over_no_other(string was, string made, bool passed)
    {
        const string Page = """
            <ContentPage x:Class="App.MainPage">
                <VerticalStackLayout>
                    <Label x:Name="Title" Text="Hello" Tag="a" />
                    <Label Text="Other" />
                </VerticalStackLayout>
            </ContentPage>
            """;
        string edited = Page.Replace(was, made, StringComparison.Ordinal);
        Assert.NotEqual(Page, edited);
        XamlFile before = XamlFiles.Read("MainPage.xaml", Page, MauiDialect.Instance, ("Extended.cs", Extended));
        XamlFile now = XamlFiles.Read("MainPage.xaml", edited, MauiDialect.Instance, ("Extended.cs", Extended));
        Assert.True(MauiPatches.PassesOver(before, now) == passed, $"Editing {was} into {made} was {(passed ? "taken for one MAUI's patch brings an open page to" : "taken for one MAUI's patch passes over")}");
    }

    private static void A_csharp_extension_property_is_set_only_where_the_project_resolves_a_maui_whose_generator_sets_one(string? resolved, bool sets)
    {
        const string Page = "<ContentPage x:Class=\"App.MainPage\" xmlns:local=\"clr-namespace:App.Extensions\"><Label Tag=\"a\" local:LabelExtensions.Tag=\"b\" /></ContentPage>";
        XamlProject project = XamlFiles.Project(MauiDialect.Instance, ("Extended.cs", Extended));
        Dictionary<string, string> versions = new(StringComparer.OrdinalIgnoreCase);
        if (resolved is not null)
        {
            versions["Microsoft.Maui.Controls"] = resolved;
        }
        XamlProject restored = new(project.Inputs with { PackageVersions = versions }, project.Types, project.Dialect, project.Files, project.Assets, project.ThemeKeys, project.Referenced);
        XamlFile file = new(XamlFiles.PathOf("MainPage.xaml"), XmlTree.Parse(Page), restored);
        XmlElement label = file.Tree.Elements.First(e => e.LocalName == "Label");
        XamlAttributeKind expected = sets ? XamlAttributeKind.Property : XamlAttributeKind.Unknown;
        Assert.True(file.MeaningOf(label.Attribute("Tag")!).Kind == expected, $"Tag on MAUI {resolved ?? "unknown"} was read as {file.MeaningOf(label.Attribute("Tag")!).Kind}");
        Assert.Equal(sets ? XamlAttributeKind.Attached : XamlAttributeKind.Unknown, file.MeaningOf(label.Attribute("local:LabelExtensions.Tag")!).Kind);
    }

    private void A_namespaces_target_platform_is_read_and_a_project_builds_for_it_only_where_its_framework_names_that_platform()
    {
        Assert.Equal("Android", MauiDialect.Instance.TargetPlatformOf("clr-namespace:Android.Widget;assembly=Mono.Android;targetPlatform=Android"));
        Assert.Null(MauiDialect.Instance.TargetPlatformOf("clr-namespace:App.Views"));
        Assert.Null(WpfDialect.Instance.TargetPlatformOf("clr-namespace:Android.Widget;targetPlatform=Android"));
        Assert.True(MauiDialect.Instance.BuildsFor("net11.0-android", "Android"));
        Assert.True(MauiDialect.Instance.BuildsFor("net11.0-ios27.0", "iOS"));
        Assert.True(MauiDialect.Instance.BuildsFor("net11.0-windows10.0.19041.0", "WinUI"));
        Assert.False(MauiDialect.Instance.BuildsFor("net11.0-android", "iOS"));
        Assert.False(MauiDialect.Instance.BuildsFor("net11.0", "Android"));
        Assert.False(MauiDialect.Instance.BuildsFor(null, "Android"));
    }

    private void The_windows_heads_winui_xaml_is_left_out_of_mauis()
    {
        Assert.True(MauiDialect.Instance.LeavesOut("Platforms/Windows/App.xaml"));
        Assert.False(MauiDialect.Instance.LeavesOut("App.xaml"));
        Assert.False(MauiDialect.Instance.LeavesOut("Platforms/WindowsHelpers/Card.xaml"));
        Assert.False(WpfDialect.Instance.LeavesOut("Platforms/Windows/App.xaml"));
    }
}
