using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Xaml;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Projects;

namespace Passenger.UnitTests.Xaml;

/// <summary>What source generators add to a type of the project's C#, as the language server tells it, is part of that
/// type for its XAML: a binding to a generated member is checked as one to a member the C# declares. A type generated
/// code alone declares is the project's own, as the language server tells it, else as the project's last build holds it
/// beyond the files of its own folders; and so is an assembly attribute only generated code declares (an XmlnsDefinition),
/// and one MSBuild writes for it (an AssemblyAttribute item's, in the AssemblyInfo.cs its design-time build writes).</summary>
public sealed class GeneratedPartTests
{
    private const string ViewModel = """
        namespace App;

        public partial class MainViewModel
        {
            [Reactive]
            private string _offer = "Tea";

            [ObservableProperty]
            private string _price = "";

            private void Save()
            {
            }
        }
        """;

    private static readonly SourcePlace Offer = new(XamlFiles.PathOf("MainViewModel.cs"), 5, 19);
    private static readonly SourcePlace Save = new(XamlFiles.PathOf("MainViewModel.cs"), 10, 17);

    private static GeneratedMember Made(string name, string type, SourcePlace? place) =>
        new(name, MemberKind.Property, TypeRef.Named(type), false, true, [], [], [], place);

    private static TypeSystem Types(params GeneratedPart[] generated) =>
        new([], [SourceTypes.Read(XamlFiles.PathOf("MainViewModel.cs"), ViewModel, "App", CSharpParseOptions.Default)], "App", generated: generated);

    [Fact]
    public void A_generated_member_is_a_member_of_its_type_once_and_a_binding_path_reaches_it() => Cases.All(
        ("a generated property and command are members of the type placed where they are made of", A_generated_property_and_command_are_members_of_the_type_placed_where_they_are_made_of),
        ("a binding path reaches a generated member and stops at a name nothing makes", () => Cases.Each<(string, PathEnd)>(
        [
            ("SaveCommand", PathEnd.Whole),
            ("Missing", PathEnd.Missing),
        ], row => A_binding_path_reaches_a_generated_member_and_stops_at_a_name_nothing_makes(row.Item1, row.Item2))));

    private void A_generated_property_and_command_are_members_of_the_type_placed_where_they_are_made_of()
    {
        TypeSystem types = Types(new GeneratedPart("App.MainViewModel", [Offer.Path], [Made("Offer", "System.String", Offer), Made("SaveCommand", "System.Windows.Input.ICommand", Save)]));
        ClrType model = types.Find("App.MainViewModel")!;
        Assert.Equal(Offer, Assert.Single(model.Members, m => m.Name == "Offer").Place);
        Assert.Equal(Save, Assert.Single(model.Members, m => m.Name == "SaveCommand").Place);
        Assert.Equal([new SourcePlace(Offer.Path, 2, 21)], types.PlacesOf("App.MainViewModel"));
    }

    [Fact]
    public void A_type_generated_code_alone_declares_is_the_projects_own_as_its_compilation_holds_it() => Cases.All(
        ("a type the language server says generated code alone declares is the project's own with its members",
            A_type_the_language_server_says_generated_code_alone_declares_is_the_projects_own_with_its_members),
        ("a type the C# declares stands over one of its name generated code is said to declare", A_type_the_csharp_declares_stands_over_one_of_its_name_generated_code_is_said_to_declare),
        ("a build's types, members and xmlns definitions placed in no file of the project's own folders are its own until the language server tells what its generators make, "
            + "and an xmlns definition MSBuild writes for it is its own as long as its AssemblyInfo.cs says it",
            A_builds_types_members_and_xmlns_definitions_placed_in_no_file_of_the_projects_own_folders_are_its_own_until_the_language_server_tells_what_its_generators_make));

    private static GeneratedShape StaticClass(string name) =>
        new("App", name, null, ClrTypeKind.Class, TypeRef.Named("System.Object"), [], [], IsAbstract: false, IsStatic: true, HasDefaultConstructor: false, []);

    private void A_type_the_language_server_says_generated_code_alone_declares_is_the_projects_own_with_its_members()
    {
        TypeSystem types = Types(new GeneratedPart("App.Words", [], [Made("Tea", "System.String", null) with { IsStatic = true }], StaticClass("Words")));
        ClrType words = Assert.Single(types.InNamespace("App"), t => t.Name == "Words");
        Assert.Same(words, types.Find("App.Words"));
        Assert.Equal("App", words.Origin.AssemblyName);
        Assert.True(words.IsStatic, "the generated class is not static as generated");
        ClrMember tea = Assert.Single(words.Members);
        Assert.True(tea is { Name: "Tea", IsStatic: true, Place: null }, $"the generated member reads as {tea.Name}, static {tea.IsStatic}, at {tea.Place}");
    }

    private void A_type_the_csharp_declares_stands_over_one_of_its_name_generated_code_is_said_to_declare()
    {
        TypeSystem types = Types(new GeneratedPart("App.MainViewModel", [], [], StaticClass("MainViewModel")));
        ClrType model = types.Find("App.MainViewModel")!;
        Assert.False(model.IsStatic, "a shape said of a type the C# declares took its place");
        Assert.Equal([new SourcePlace(Offer.Path, 2, 21)], types.PlacesOf("App.MainViewModel"));
    }

    /// <summary>A WPF project whose build was compiled from a C# file of its own folders, one deleted from them since, and a
    /// generator's file under obj/ declaring a static class, an internal enum and a class of constants alone (whose PDB
    /// places them by the documents of a type with no method body), a property and an event of the own file's class, and an
    /// XmlnsDefinition mapping WPF's own namespace, its code embedded in the PDB as the compiler embeds a generator's; and an
    /// AssemblyInfo.cs its design-time build wrote under obj/ of an AssemblyAttribute item mapping another, as MSBuild writes it.</summary>
    private void A_builds_types_members_and_xmlns_definitions_placed_in_no_file_of_the_projects_own_folders_are_its_own_until_the_language_server_tells_what_its_generators_make()
    {
        string top = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);
        try
        {
            string folder = Directory.CreateDirectory(Path.Join(top, "App")).FullName;
            string project = Path.Join(folder, "App.csproj");
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <UseWPF>true</UseWPF>\n  </PropertyGroup>\n</Project>\n");
            const string Kept = "namespace App;\n\npublic partial class Kept\n{\n    public int Size { get; set; }\n}\n";
            File.WriteAllText(Path.Join(folder, "Kept.cs"), Kept);
            SyntaxTree[] trees =
            [
                Parse(Kept, Path.Join(folder, "Kept.cs")),
                Parse("namespace App;\n\npublic class Gone\n{\n    public int Size { get; set; }\n}\n", Path.Join(folder, "Gone.cs")),
                Parse($"[assembly: System.Windows.Markup.XmlnsDefinition(\"{Passenger.Xaml.Dialects.WpfDialect.Uri}\", \"App.Design\")]\n\n"
                    + "namespace App;\n\npublic static class Words\n{\n    public static string Tea => \"Tea\";\n}\n\ninternal enum Sizes\n{\n    Small,\n    Large,\n}\n\n"
                    + "public static class Names\n{\n    public const string Shop = \"Shop\";\n}\n\npublic partial class Kept\n{\n    public string Weight { get => \"Heavy\"; set { } }\n\n"
                    + "    public event System.EventHandler? Weighed { add { } remove { } }\n}\n", Path.Join(folder, "obj", "Debug", "net11.0", "Words", "Words.Generator", "Words.g.cs")),
                Parse("namespace System.Windows.Markup;\n\n[System.AttributeUsage(System.AttributeTargets.Assembly, AllowMultiple = true)]\n"
                    + "public sealed class XmlnsDefinitionAttribute : System.Attribute\n{\n    public XmlnsDefinitionAttribute(string uri, string clr)\n    {\n    }\n}\n",
                    Path.Join(folder, "obj", "Debug", "net11.0", "Words", "Words.Generator", "Markup.g.cs")),
            ];
            string output = Directory.CreateDirectory(Path.Join(folder, "bin", "Debug", "net11.0")).FullName;
            CSharpCompilation compilation = CSharpCompilation.Create("App", trees, [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using (FileStream assembly = File.Create(Path.Join(output, "App.dll")))
            using (FileStream pdb = File.Create(Path.Join(output, "App.pdb")))
            {
                EmitResult emitted = compilation.Emit(assembly, pdb, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb),
                    embeddedTexts: [.. trees.Skip(2).Select(t => EmbeddedText.FromSource(t.FilePath, t.GetText()))]);
                Assert.True(emitted.Success, string.Join("; ", emitted.Diagnostics));
            }
            File.WriteAllText(Path.Join(output, "App.deps.json"), "{}");

            string info = Path.Join(Directory.CreateDirectory(Path.Join(folder, "obj", "Debug", "net11.0")).FullName, "App.AssemblyInfo.cs");
            File.WriteAllText(info, AssemblyInfo("App.Written"));
            XamlProjectBuilder builder = XamlProjectBuilder.For(project, null, CSharpParseOptions.Default,
                evaluations: _ => new ProjectEvaluation(null, null, new Dictionary<string, string>()) { Made = [info] })!;
            TypeSystem types = builder.Load().Types;
            XmlnsDefinition written = new(Passenger.Xaml.Dialects.WpfDialect.Uri, "App.Written", "App");
            Assert.Contains(written, types.XmlnsDefinitions);
            Assert.True(types.Find("App.Words")?.Members.SingleOrDefault() is { Name: "Tea", IsStatic: true }, "the generated class is not read from the build");
            Assert.True(types.Find("App.Sizes")?.Members.Where(m => m.IsStatic).Select(m => m.Name).SequenceEqual(["Small", "Large"]), "the generated internal enum is not read from the build");
            Assert.True(types.Find("App.Names")?.Members.SingleOrDefault() is { Name: "Shop" }, "the generated class of constants alone is not read from the build");
            Assert.Null(types.Find("App.Gone"));
            ClrType kept = types.Find("App.Kept")!;
            Assert.NotNull(kept.Origin.Place);
            Assert.True(kept.Members.OrderBy(m => m.Name, StringComparer.Ordinal).Select(m => (m.Name, m.Kind, Placed: m.Place is not null))
                .SequenceEqual([("Size", MemberKind.Property, true), ("Weighed", MemberKind.Event, false), ("Weight", MemberKind.Property, false)]),
                $"the own class's members are not its own file's and the generator's: {string.Join(", ", kept.Members.Select(m => $"{m.Kind} {m.Name} at {m.Place}"))}");

            XmlnsDefinition design = new(Passenger.Xaml.Dialects.WpfDialect.Uri, "App.Design", "App");
            Assert.Contains(design, types.XmlnsDefinitions);

            TypeSystem told = builder.Generated([], files: null)!.Types;
            Assert.Null(told.Find("App.Words"));
            Assert.Equal(["Size"], told.Find("App.Kept")!.Members.Select(m => m.Name));
            Assert.DoesNotContain(design, told.XmlnsDefinitions);
            GeneratedAttribute declared = new(new ClrAttribute("System.Windows.Markup.XmlnsDefinitionAttribute", [design.Uri, design.ClrNamespace], []));
            Assert.Contains(design, builder.Generated([], files: null, [declared])!.Types.XmlnsDefinitions);
            Assert.Null(builder.Generated([], files: null, [declared]));
            Assert.Contains(design with { AssemblyName = "Words" }, builder.Generated([], files: null, [declared with { AssemblyName = "Words" }])!.Types.XmlnsDefinitions);
            Assert.Contains(written, told.XmlnsDefinitions);

            Assert.Null(builder.MadeWritten());
            File.WriteAllText(info, AssemblyInfo("App.Rewritten"));
            TypeSystem rewritten = builder.MadeWritten()!.Types;
            Assert.Contains(written with { ClrNamespace = "App.Rewritten" }, rewritten.XmlnsDefinitions);
            Assert.DoesNotContain(written, rewritten.XmlnsDefinitions);
        }
        finally
        {
            Directory.Delete(top, recursive: true);
        }
    }

    /// <summary>The AssemblyInfo.cs MSBuild writes of an AssemblyAttribute item mapping WPF's namespace to <paramref name="clr"/>.</summary>
    private static string AssemblyInfo(string clr) =>
        "//------------------------------------------------------------------------------\n// <auto-generated>\n// </auto-generated>\n"
        + "//------------------------------------------------------------------------------\n\nusing System;\nusing System.Reflection;\n\n"
        + $"[assembly: System.Windows.Markup.XmlnsDefinitionAttribute(\"{Passenger.Xaml.Dialects.WpfDialect.Uri}\", \"{clr}\")]\n"
        + "[assembly: System.Reflection.AssemblyCompanyAttribute(\"App\")]\n";

    /// <summary>A C# file's text as the compiler reads it from the file at a path, its encoding known for the PDB.</summary>
    private static SyntaxTree Parse(string text, string path) => CSharpSyntaxTree.ParseText(SourceText.From(text, System.Text.Encoding.UTF8), path: path);

    private void A_binding_path_reaches_a_generated_member_and_stops_at_a_name_nothing_makes(string path, PathEnd end)
    {
        TypeSystem types = Types(new GeneratedPart("App.MainViewModel", [Offer.Path], [Made("Offer", "System.String", Offer), Made("SaveCommand", "System.Windows.Input.ICommand", Save)]));
        BindingPath read = BindingPath.Read(types, types.Find("App.MainViewModel")!, path, 0, compiled: true, _ => null);
        Assert.True(read.End == end, $"'{path}' read as {read.End} where the build reads it {end}");
    }
}
