using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Visual Basic through the window, on a solution of a console program and the class library it references: its
/// files coloured by their grammar, and the editor's help from Roslyn's Visual Basic, which Passenger carries beside the C#
/// language server.</summary>
public sealed class VisualBasicTests
{
    /// <summary>A Visual Basic file is coloured, a type error shows as it is typed, a member completes, Go to Declaration
    /// lands in the library, a rename reaches both projects and Reformat Code lays a line out, each by the server.</summary>
    [AvaloniaFact]
    public void A_Visual_Basic_solution_has_the_editors_help_from_the_language_server()
    {
        string folder = PathNames.Canonical(TestFolders.Create("vb-shop-"));
        Restore.Run(VisualBasicShop.Write(folder));
        MainWindow window = Ui.OpenFolder(folder);
        Flow.Step(nameof(A_Visual_Basic_file_is_coloured_and_served_as_its_own_language),
            () => A_Visual_Basic_file_is_coloured_and_served_as_its_own_language(window, folder));
        Flow.Step(nameof(A_type_error_shows_as_it_is_typed_and_a_member_completes),
            () => A_type_error_shows_as_it_is_typed_and_a_member_completes(window));
        Flow.Step(nameof(Go_to_Declaration_lands_in_the_library_and_a_rename_reaches_both_projects),
            () => Go_to_Declaration_lands_in_the_library_and_a_rename_reaches_both_projects(window, folder));
        Flow.Step(nameof(Reformat_Code_lays_a_line_out), () => Reformat_Code_lays_a_line_out(window));
        window.Close();
    }

    private static void A_Visual_Basic_file_is_coloured_and_served_as_its_own_language(MainWindow window, string folder)
    {
        Assert.Null(window.OpenFile(Path.Combine(folder, "App", "Program.vb")));
        Ui.Settle();
        OpenDocument program = window.EditorArea.Active!;
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal(Passenger.Languages.Language.VisualBasic, program.Language);
        Assert.Null(program.Syntax);
        // Its grammar's colours at once, the server's over them once it answers: the module and the library's class it alone knows.
        Assert.Equal(TokenKind.Keyword, GDScriptColoursTests.KindAt(editor, "Sub Main", "Sub".Length));
        Assert.Equal(TokenKind.String, GDScriptColoursTests.KindAt(editor, "\"Total: \"", "\"Total: \"".Length));
        Ui.WaitFor(() => window.Session.CSharp?.For(program) is CSharpDocument { Lsp.IsVisualBasic: true, Contexts.Count: > 0 },
            "Program.vb opened in the language server as Visual Basic, in its project", Limits.Server);
        Ui.WaitFor(() => GDScriptColoursTests.KindAt(editor, "Module Program", "Module".Length) == TokenKind.Keyword
            && GDScriptColoursTests.KindAt(editor, "Pricing.Total", "Pricing".Length) == TokenKind.Class,
            () => $"the server's colours, Module a keyword and Pricing a class, where they are {GDScriptColoursTests.KindAt(editor, "Module Program", "Module".Length)} and {GDScriptColoursTests.KindAt(editor, "Pricing.Total", "Pricing".Length)}",
            Limits.Server);
    }

    private static void A_type_error_shows_as_it_is_typed_and_a_member_completes(MainWindow window)
    {
        OpenDocument program = window.EditorArea.Active!;
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Console.WriteLine(\"Total: \" & sum)");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("Dim broken As Date = 42");
        Ui.WaitFor(() => program.Markers.Any(m => m.Kind == MarkerKind.Error), () => $"the type error under the number given a date, among {Marks(program)}", Limits.Server);
        Marker error = program.Markers.First(m => m.Kind == MarkerKind.Error);
        Assert.Equal("42", editor.Document.Snapshot.GetText(error.Range.Start, error.Range.Length));
        Assert.Contains("Date", error.Message, StringComparison.Ordinal);

        int broken = editor.Document.Snapshot.ToString().IndexOf("Dim broken", StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(broken, "Dim broken As Date = 42".Length, string.Empty)]);
        window.KeyTextInput("Dim first = Pricing");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Total"), () => $"the library's function after its class's dot, among {string.Join(", ", window.Assist.CompletionLabels)}", Limits.Server);
        window.KeyTextInput("Tot");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Total", "the list narrowed to Total");
        Ui.Press(window, "ENTER");
        Assert.Equal("        Dim first = Pricing.Total", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));
        Ui.WaitFor(() => program.Markers.Any(m => m.Kind == MarkerKind.Error && m.Message.Contains("Total", StringComparison.Ordinal)),
            () => $"the call missing its argument marked, among {Marks(program)}", Limits.Server);
        window.KeyTextInput("({1D})");
        Ui.WaitFor(() => !program.Markers.Any(m => m.Kind == MarkerKind.Error), () => $"no error left once the line is whole, among {Marks(program)}", Limits.Server);
    }

    private static void Go_to_Declaration_lands_in_the_library_and_a_rename_reaches_both_projects(MainWindow window, string folder)
    {
        OpenDocument program = window.EditorArea.Active!;
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Dim sum As Decimal = Pricing.Tot");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        string pricing = Path.Combine(folder, "Shop", "Pricing.vb");
        Ui.WaitFor(() => window.EditorArea.Active is { } shown && PathNames.Same(shown.Path, pricing), "Pricing.vb opened at the function the program calls", Limits.Server);
        OpenDocument library = window.EditorArea.Active!;
        Assert.Equal(new TextPosition(1, "    Public Shared Function ".Length), window.EditorArea.CodeEditor.CaretPosition);

        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "Total", "the rename box on the function");
        window.KeyTextInput("SumOf");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => program.Text.Snapshot.ToString().Contains("Dim sum As Decimal = Pricing.SumOf(", StringComparison.Ordinal),
            () => $"the program's call renamed with the library's function, the program reading:\n{program.Text.Snapshot}", Limits.Server);
        Assert.Contains("Public Shared Function SumOf(", library.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("Dim first = Pricing.SumOf(", program.Text.Snapshot.ToString(), StringComparison.Ordinal);
    }

    private static void Reformat_Code_lays_a_line_out(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Dim sum As Decimal = 0");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("Dim   spaced=1+2");
        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("        Dim spaced = 1 + 2\n", StringComparison.Ordinal),
            () => $"the line laid out by the server, the file reading:\n{editor.Document.Snapshot}", Limits.Server);
    }

    private static string Marks(OpenDocument document) =>
        document.Markers.Count == 0 ? "none" : string.Join("; ", document.Markers.Select(m => $"{m.Kind} {m.Message}"));

    /// <summary>The waits on the language server, which loads both projects before it answers.</summary>
    private static class Limits
    {
        public static readonly TimeSpan Server = TimeSpan.FromMinutes(2);
    }
}

/// <summary>A Visual Basic solution of a console program (App), as <c>dotnet new console -lang VB</c> writes it, and the
/// class library it references (Shop), as <c>dotnet new classlib -lang VB</c> writes one.</summary>
internal static class VisualBasicShop
{
    public const string Pricing = """
        Public Class Pricing
            Public Shared Function Total(prices As Decimal()) As Decimal
                Dim sum As Decimal = 0
                For Each price In prices
                    sum += price
                Next
                Return sum
            End Function
        End Class

        """;

    public const string Program = """
        Imports System
        Imports Shop

        Module Program
            Sub Main(args As String())
                Dim sum As Decimal = Pricing.Total({3.5D, 4D})
                Console.WriteLine("Total: " & sum)
            End Sub
        End Module

        """;

    /// <summary>The solution written in <paramref name="folder"/>, whose path it gives, for its restore.</summary>
    public static string Write(string folder)
    {
        TestFolders.Write(folder, "Shop/Shop.vbproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">

              <PropertyGroup>
                <RootNamespace>Shop</RootNamespace>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
              </PropertyGroup>

            </Project>

            """);
        TestFolders.Write(folder, "Shop/Pricing.vb", Pricing);
        TestFolders.Write(folder, "App/App.vbproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">

              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <RootNamespace>App</RootNamespace>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
              </PropertyGroup>

              <ItemGroup>
                <ProjectReference Include="../Shop/Shop.vbproj" />
              </ItemGroup>

            </Project>

            """);
        TestFolders.Write(folder, "App/Program.vb", Program);
        return TestFolders.Write(folder, "Shop.slnx", """
            <Solution>
              <Project Path="App/App.vbproj" />
              <Project Path="Shop/Shop.vbproj" />
            </Solution>

            """);
    }
}
