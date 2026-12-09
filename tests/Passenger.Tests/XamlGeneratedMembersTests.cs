using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Workspace;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Xaml.Localization;

namespace Passenger.Tests;

/// <summary>XAML knows a view model's members and the app's classes as the build does, whichever source generator made
/// them, on an app from Avalonia's template whose view model uses ReactiveUI's generators (run in the language server),
/// whose own generator makes a class of the keys of its .resx, and whose other generator maps a design context's markup
/// extension into Avalonia's own namespace by an XmlnsDefinition of its code, as an AssemblyAttribute item of its
/// project maps its accent's: a binding to a <c>[Reactive]</c> field's property or a <c>[ReactiveCommand]</c> method's
/// command, an <c>x:Static</c> of the generated class and the extensions written with no prefix are not marked,
/// completion offers the members and the extensions, Go to Declaration and Find Usages lead between each binding and
/// the field or method it is made of, while a binding to a name nothing declares or generates is still marked; a
/// command typed into the open view model is known to a binding to it once the generators have made it, and a key
/// written into the .resx to an x:Static of it, whose Go to Declaration lands in the generator's code.</summary>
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
                x:DataType="vm:MainViewModel"
                Design.DataContext="{DesignContext}">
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

    /// <summary>Once the language server has loaded the app, the bindings to what ReactiveUI's generators make, the
    /// x:Static of the generator's class and the extensions a generator and an AssemblyAttribute map are not marked,
    /// the binding to a property nothing makes is, though the app was never built; completion offers the generated
    /// property and command and both extensions, Go to Declaration from each binding lands on the field or method it is
    /// made of, and Find Usages from the method lists the binding to its command.</summary>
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

        Ui.PlaceAfter(editor, "Design.DataContext=\"{");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("DesignContext"),
            () => $"the extension a generator maps into Avalonia's namespace offered with no prefix: [{string.Join(", ", window.Assist.CompletionLabels)}]");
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
        Assert.Contains("MainWindow.axaml:10 <Button Command=\"{Binding SaveCommand}\" />", XamlTests.FoundUsages(window));

        // The design-time build's AssemblyInfo.cs maps the accent's namespace as the project file's AssemblyAttribute says.
        window.OpenFile(project.PathOf("AccentStyles.axaml"));
        Ui.Settle();
        OpenDocument styles = window.EditorArea.Active!;
        Ui.WaitFor(() => styles.Markers.Select(m => m.Message).SequenceEqual(["Cannot resolve markup extension 'Hue'"]),
            () => $"only the extension nothing declares marked, the accent's mapped by an AssemblyAttribute item known: [{string.Join(", ", styles.Markers.Select(m => m.Message))}]");
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "Value=\"{");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Accent"),
            () => $"the extension an AssemblyAttribute item maps into Avalonia's namespace offered with no prefix: [{string.Join(", ", window.Assist.CompletionLabels)}]");
        Ui.Press(window, "ESCAPE");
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
    /// own (<see cref="TestProjects.WordsGenerator"/>) given its .resx; a view model of a <c>[Reactive]</c> field and a
    /// <c>[ReactiveCommand]</c> method, and a window binding both and a property nothing makes, and naming the class the app's
    /// generator makes.</summary>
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
                + "    <Analyzer Include=\"Generators/ShopWords.dll\" />\n    <Analyzer Include=\"Generators/ShopDesign.dll\" />\n"
                + "    <AdditionalFiles Include=\"Words.resx\" />\n    <AssemblyAttribute Include=\"Avalonia.Metadata.XmlnsDefinitionAttribute\">\n"
                + "      <_Parameter1>https://github.com/avaloniaui</_Parameter1>\n      <_Parameter2>Shop.Theme</_Parameter2>\n    </AssemblyAttribute>\n  </ItemGroup>\n</Project>",
                StringComparison.Ordinal));
            string generators = Directory.CreateDirectory(Path.Combine(folder, "Generators")).FullName;
            TestProjects.WordsGenerator(Path.Combine(generators, "ShopWords.dll"), "Shop.Words.Offers");
            TestProjects.CompileLibrary(Path.Combine(generators, "ShopDesign.dll"), DesignGenerator, "the design context's generator",
                typeof(Microsoft.CodeAnalysis.IIncrementalGenerator).Assembly.Location);
            Directory.CreateDirectory(Path.Combine(folder, "Theme"));
            File.WriteAllText(Path.Combine(folder, "Theme/AccentExtension.cs"), Accent);
            File.WriteAllText(Path.Combine(folder, "AccentStyles.axaml"), AccentStyles);
            Directory.CreateDirectory(Path.Combine(folder, "ViewModels"));
            File.WriteAllText(Path.Combine(folder, "ViewModels/MainViewModel.cs"), ViewModel);
            File.WriteAllText(Path.Combine(folder, "MainWindow.axaml"), Window);
            File.WriteAllText(Path.Combine(folder, "Words.resx"), Words);
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(Path.Combine(folder, "bin"));
        }

        /// <summary>A generator that maps its design context's internal markup extension into Avalonia's own namespace by an
        /// assembly attribute of its code.</summary>
        private const string DesignGenerator = """
            using Microsoft.CodeAnalysis;

            [Generator]
            public sealed class Design : IIncrementalGenerator
            {
                public void Initialize(IncrementalGeneratorInitializationContext context) =>
                    context.RegisterPostInitializationOutput(output => output.AddSource("DesignContext.g.cs",
                        "[assembly: global::Avalonia.Metadata.XmlnsDefinition(\"https://github.com/avaloniaui\", \"Shop.Design\")]\n\nnamespace Shop.Design;\n\n"
                        + "internal sealed class DesignContextExtension : global::Avalonia.Markup.Xaml.MarkupExtension\n{\n"
                        + "    public override object ProvideValue(global::System.IServiceProvider serviceProvider) => new global::Shop.ViewModels.MainViewModel();\n}\n"));
            }
            """;

        /// <summary>The shop's accent, a markup extension its project file maps into Avalonia's own namespace.</summary>
        private const string Accent = """
            namespace Shop.Theme;

            public sealed class AccentExtension : global::Avalonia.Markup.Xaml.MarkupExtension
            {
                public override object ProvideValue(global::System.IServiceProvider serviceProvider) => global::Avalonia.Media.Brushes.Teal;
            }

            """;

        /// <summary>Styles giving text the accent, and a hue nothing declares.</summary>
        private const string AccentStyles = """
            <Styles xmlns="https://github.com/avaloniaui">
                <Style Selector="TextBlock.accent">
                    <Setter Property="Foreground" Value="{Accent}" />
                    <Setter Property="Background" Value="{Hue}" />
                </Style>
            </Styles>

            """;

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
    }
}
