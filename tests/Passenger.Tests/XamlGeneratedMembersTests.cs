using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Passenger.App;
using Passenger.App.Workspace;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Xaml.Localization;

namespace Passenger.Tests;

/// <summary>XAML knows a view model's members and the app's classes as the build does, whichever source generator made
/// them, on an app from Avalonia's template whose view model uses ReactiveUI's generators (their packages from the package
/// cache, running in the language server) and whose own generator makes a class of the keys of its .resx: a binding to a
/// <c>[Reactive]</c> field's property or a <c>[ReactiveCommand]</c> method's command and an <c>x:Static</c> of the generated
/// class are not marked, completion offers both members, Go to Declaration from each lands on the field or method it is
/// made of and Find Usages from that lists it, while a binding to a name nothing declares or generates is still marked; a
/// command typed into the open view model is known to a binding to it once the generators have made it, and a key written
/// into the .resx to an x:Static of it, whose Go to Declaration lands in the generator's code.</summary>
public sealed class XamlGeneratedMembersTests : IClassFixture<XamlGeneratedMembersTests.Reactive>
{
    private const string ViewModel = """
        using ReactiveUI;
        using ReactiveUI.SourceGenerators;

        namespace Shop.ViewModels;

        public partial class MainViewModel : ReactiveObject
        {
            [Reactive]
            private string _offer = "Tea";

            [ReactiveCommand]
            private void Save()
            {
            }
        }

        """;

    private const string Window = """
        <Window xmlns="https://github.com/avaloniaui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:vm="using:Shop.ViewModels"
                xmlns:words="using:Shop.Words"
                x:Class="Shop.MainWindow"
                x:DataType="vm:MainViewModel">
            <StackPanel>
                <TextBox Text="{Binding Offer}" />
                <Button Command="{Binding SaveCommand}" />
                <TextBlock Text="{Binding Price}" />
                <TextBlock Text="{x:Static words:Offers.Tea}" />
            </StackPanel>
        </Window>

        """;

    private readonly Reactive project;

    public XamlGeneratedMembersTests(Reactive project)
    {
        this.project = project;
        project.Reset();
    }

    private string ViewModelPath => project.PathOf("ViewModels/MainViewModel.cs");

    /// <summary>Bindings to what ReactiveUI's generators make are known, offered and lead to the field or method they
    /// are made of, a command typed into the open view model known once the generator has made it.</summary>
    [AvaloniaFact]
    public void Bindings_to_what_reactiveuis_generators_make_are_known_as_they_are_made()
    {
        Flow.StepApart("bindings to what ReactiveUI's generators make are known, offered and lead to the field or method they are made of", () => new XamlGeneratedMembersTests(project), t => t.Bindings_to_what_reactiveuis_generators_make_are_known_offered_and_lead_to_the_field_or_method_they_are_made_of());
        Flow.StepApart("a command typed into the open view model is known to a binding to it once the generator has made it", () => new XamlGeneratedMembersTests(project), t => t.A_command_typed_into_the_open_view_model_is_known_to_a_binding_to_it_once_the_generator_has_made_it());
        Flow.StepApart("a key written into the .resx the app's generator reads is known to an x:Static of it, which leads to the generator's code", () => new XamlGeneratedMembersTests(project), t => t.A_key_written_into_the_resx_the_apps_generator_reads_is_known_to_an_x_static_of_it_which_leads_to_the_generators_code());
    }

    /// <summary>Once the language server has loaded the app, the bindings to what ReactiveUI's generators make and the
    /// x:Static of the class the app's own generator makes are not marked, and the binding to a property nothing makes is,
    /// though the app was never built; completion in a binding offers the generated property and command, Go to
    /// Declaration from each binding lands on the field or method it is made of, and Find Usages from the method lists the
    /// binding to its command.</summary>
    private void Bindings_to_what_reactiveuis_generators_make_are_known_offered_and_lead_to_the_field_or_method_they_are_made_of()
    {
        MainWindow window = project.Open(project.PathOf("MainWindow.axaml"));
        OpenDocument view = window.EditorArea.Active!;
        CodeEditor editor = window.EditorArea.CodeEditor;

        Ui.WaitFor(() => view.Markers.Select(m => m.Message).SequenceEqual(["Cannot resolve property 'Price' on MainViewModel"]),
            () => $"only the binding to the property nothing declares or generates marked: [{string.Join(", ", view.Markers.Select(m => m.Message))}]");

        Ui.PlaceAfter(editor, "<TextBlock Text=\"{Binding ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("SaveCommand"), () => $"the generated command offered in a binding: [{string.Join(", ", window.Assist.CompletionLabels)}]");
        Assert.Contains("Offer", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "{Binding SaveComm");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "MainViewModel.cs", () => $"Go to Declaration of the command to open the view model: {window.Status}");
        Assert.Contains("private void |Save()", XamlTests.CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);

        window.OpenFile(project.PathOf("MainWindow.axaml"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "{Binding Off");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "MainViewModel.cs", () => $"Go to Declaration of the property to open the view model: {window.Status}");
        Assert.Contains("private string |_offer", XamlTests.CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);

        Ui.PlaceAfter(window.EditorArea.CodeEditor, "private void Sa");
        Assert.Contains("MainWindow.axaml:9 <Button Command=\"{Binding SaveCommand}\" />", XamlTests.FoundUsages(window));
        window.Close();
    }

    /// <summary>A binding to a command no method makes yet is marked; the method typed into the open view model, marked for
    /// ReactiveUI's generator, makes it known to the binding once typing pauses, nothing saved.</summary>
    private void A_command_typed_into_the_open_view_model_is_known_to_a_binding_to_it_once_the_generator_has_made_it()
    {
        MainWindow window = project.Open(project.PathOf("MainWindow.axaml"));
        OpenDocument view = window.EditorArea.Active!;
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "<TextBlock Text=\"{Binding Price}\" />");
        window.KeyTextInput("\n        <Button Command=\"{Binding ClearCommand}\" />");
        Ui.WaitFor(() => view.Markers.Any(m => m.Message == "Cannot resolve property 'ClearCommand' on MainViewModel"),
            () => $"the binding to a command nothing makes yet marked: [{string.Join(", ", view.Markers.Select(m => m.Message))}]");

        window.OpenFile(ViewModelPath);
        Ui.Settle();
        CodeEditor code = window.EditorArea.CodeEditor;
        int end = code.Document.Snapshot.ToString().LastIndexOf('}');
        code.ApplyEdits([new TextEdit(end, 0, "\n    [ReactiveCommand]\n    private void Clear()\n    {\n    }\n")]);

        Ui.WaitFor(() => view.Markers.Select(m => m.Message).SequenceEqual(["Cannot resolve property 'Price' on MainViewModel"]),
            () => $"the binding to the command typed into the view model no longer marked: [{string.Join(", ", view.Markers.Select(m => m.Message))}]");
        Assert.Equal(ViewModel, File.ReadAllText(ViewModelPath));
        window.Close();
    }

    /// <summary>An x:Static of a key the app's .resx lacks is marked; the key written into the .resx, as another editor saves
    /// it, makes it known once the generator has made its property, though the app was never built, and Go to Declaration
    /// from it lands on that property in the read-only copy of the generator's code.</summary>
    private void A_key_written_into_the_resx_the_apps_generator_reads_is_known_to_an_x_static_of_it_which_leads_to_the_generators_code()
    {
        MainWindow window = project.Open(project.PathOf("MainWindow.axaml"));
        OpenDocument view = window.EditorArea.Active!;
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "<TextBlock Text=\"{x:Static words:Offers.Tea}\" />");
        window.KeyTextInput("\n        <TextBlock Text=\"{x:Static words:Offers.Coffee}\" />");
        Ui.WaitFor(() => view.Markers.Any(m => m.Message.Contains("Coffee", StringComparison.Ordinal)),
            () => $"the x:Static of a key the .resx lacks marked: [{string.Join(", ", view.Markers.Select(m => m.Message))}]");

        string words = project.PathOf("Words.resx");
        File.WriteAllText(words, ResourceFiles.WithEntry(File.ReadAllText(words), "Coffee", "Coffee"));
        Ui.WaitFor(() => view.Markers.Select(m => m.Message).SequenceEqual(["Cannot resolve property 'Price' on MainViewModel"]),
            () => $"the x:Static of the key written into the .resx no longer marked: [{string.Join(", ", view.Markers.Select(m => m.Message))}]");

        Ui.PlaceAfter(window.EditorArea.CodeEditor, "Offers.Coff");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Offers.g.cs", () => $"Go to Declaration of the generated property to open the generator's code: {window.Status}");
        Assert.True(window.EditorArea.Active!.IsReadOnly, "the generator's code opened as a file to edit");
        Assert.Contains("public static string |Coffee", XamlTests.CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>The app from Avalonia's template with ReactiveUI and its source generators referenced, and a generator of its
    /// own (<see cref="ShopWords"/>) given its .resx; a view model of a <c>[Reactive]</c> field and a <c>[ReactiveCommand]</c>
    /// method, and a window binding both and a property nothing makes, and naming the class the app's generator makes.</summary>
    public sealed class Reactive : SharedProject
    {
        public Reactive()
            : base("xaml-generated-")
        {
        }

        public override async ValueTask InitializeAsync()
        {
            await TestFolders.PrepareAsync(() => MakeAsync(Folder), Folder);
            await PrepareAsync();
        }

        private static async Task MakeAsync(string folder)
        {
            await AvaloniaApp.CreateAsync(folder, "Shop");
            string project = Path.Combine(folder, "Shop.csproj");
            File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>",
                $"  <ItemGroup>\n    <PackageReference Include=\"ReactiveUI\" Version=\"{AvaloniaApp.Metadata("ReactiveUiVersion")}\" />\n"
                + $"    <PackageReference Include=\"ReactiveUI.SourceGenerators\" Version=\"{AvaloniaApp.Metadata("ReactiveUiGeneratorsVersion")}\" />\n"
                + "    <Analyzer Include=\"Generators/ShopWords.dll\" />\n    <AdditionalFiles Include=\"Words.resx\" />\n  </ItemGroup>\n</Project>",
                StringComparison.Ordinal));
            Compile(ShopWords, Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "Generators")).FullName, "ShopWords.dll"));
            Directory.CreateDirectory(Path.Combine(folder, "ViewModels"));
            File.WriteAllText(Path.Combine(folder, "ViewModels/MainViewModel.cs"), ViewModel);
            File.WriteAllText(Path.Combine(folder, "MainWindow.axaml"), Window);
            File.WriteAllText(Path.Combine(folder, "Words.resx"), Words);
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(Path.Combine(folder, "bin"));
        }

        /// <summary>The shop's words, of which its generator makes a class.</summary>
        private const string Words = """
            <?xml version="1.0" encoding="utf-8"?>
            <root>
              <resheader name="resmimetype">
                <value>text/microsoft-resx</value>
              </resheader>
              <data name="Tea" xml:space="preserve">
                <value>Tea</value>
              </data>
            </root>

            """;

        /// <summary>The app's own source generator, which makes a static class of the keys of the .resx files it is given in
        /// Shop.Words, each a property.</summary>
        private const string ShopWords = """
            using System.Text;
            using Microsoft.CodeAnalysis;

            [Generator]
            public sealed class ShopWords : IIncrementalGenerator
            {
                public void Initialize(IncrementalGeneratorInitializationContext context) =>
                    context.RegisterSourceOutput(context.AdditionalTextsProvider.Where(f => f.Path.EndsWith(".resx")).Collect(), (output, files) =>
                    {
                        StringBuilder keys = new();
                        foreach (AdditionalText file in files)
                        {
                            string text = file.GetText()?.ToString() ?? "";
                            for (int at = text.IndexOf("<data name=\""); at >= 0; at = text.IndexOf("<data name=\"", at + 1))
                            {
                                string key = text.Substring(at + 12, text.IndexOf('"', at + 12) - at - 12);
                                keys.Append("    public static string ").Append(key).Append(" => \"").Append(key).Append("\";\n");
                            }
                        }
                        output.AddSource("Offers.g.cs", "namespace Shop.Words;\n\npublic static class Offers\n{\n" + keys + "}\n");
                    });
            }
            """;

        /// <summary>A generator's assembly, compiled against the Roslyn the IDE carries, which is no newer than the SDK's
        /// compiler or Roslyn's server that load it.</summary>
        private static void Compile(string code, string path)
        {
            IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(p => Path.GetFileName(p) is { } name && (name.StartsWith("System.", StringComparison.Ordinal) || name is "netstandard.dll" or "mscorlib.dll"))
                .Append(typeof(IIncrementalGenerator).Assembly.Location)
                .Select(p => MetadataReference.CreateFromFile(p));
            CSharpCompilation compilation = CSharpCompilation.Create(Path.GetFileNameWithoutExtension(path), [CSharpSyntaxTree.ParseText(code)], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            EmitResult emitted = compilation.Emit(path);
            Assert.True(emitted.Success, $"the app's generator does not compile: {string.Join("; ", emitted.Diagnostics)}");
        }
    }
}
