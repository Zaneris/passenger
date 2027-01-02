using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>F# through the window, on a solution of a console program and the library it references: its files coloured
/// by their grammar, and the editor's help from FsAutoComplete, F#'s language server Passenger carries, which starts only
/// once the folder is trusted, on the folder's .NET.</summary>
public sealed class FSharpTests
{
    /// <summary>An F# solution in a folder not trusted is coloured and starts no server, saying why, until it is trusted;
    /// then a type error shows as it is typed, a member completes, Go to Declaration crosses into the library, a rename
    /// reaches both projects, and Reformat Code lays a line out through the folder's Fantomas.</summary>
    [AvaloniaFact]
    public void An_FSharp_solution_is_coloured_and_served_by_FsAutoComplete_once_its_folder_is_trusted()
    {
        string folder = PathNames.Canonical(TestFolders.Create("fsharp-shop-"));
        Restore.Run(FSharpShop.Write(folder));
        Ui.AwaitPumped(Waiting.Apart(() => FSharpShop.RestoreToolsAsync(folder)), "dotnet tool restore", Restore.Limit + TestFolders.Spare);
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
        Ui.ClickButton(window.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
        Flow.Step(nameof(An_FSharp_file_of_a_folder_not_trusted_is_coloured_and_says_why_no_server_answers),
            () => An_FSharp_file_of_a_folder_not_trusted_is_coloured_and_says_why_no_server_answers(window, folder));
        Flow.Step(nameof(Once_trusted_a_type_error_shows_as_it_is_typed_and_a_member_completes),
            () => Once_trusted_a_type_error_shows_as_it_is_typed_and_a_member_completes(window));
        Flow.Step(nameof(A_save_between_two_keys_loses_neither_at_the_server), () => A_save_between_two_keys_loses_neither_at_the_server(window));
        Flow.Step(nameof(A_file_closed_and_opened_again_shows_its_error), () => A_file_closed_and_opened_again_shows_its_error(window));
        Flow.Step(nameof(Go_to_Declaration_lands_in_the_library_and_a_rename_reaches_both_projects),
            () => Go_to_Declaration_lands_in_the_library_and_a_rename_reaches_both_projects(window, folder));
        Flow.Step(nameof(Reformat_Code_lays_a_line_out_through_the_folders_Fantomas), () => Reformat_Code_lays_a_line_out_through_the_folders_Fantomas(window));
        Flow.Step(nameof(A_file_no_project_compiles_is_marked_as_checked_by_nothing_until_a_project_lists_it),
            () => A_file_no_project_compiles_is_marked_as_checked_by_nothing_until_a_project_lists_it(window, folder));
        window.Close();
    }

    private static void An_FSharp_file_of_a_folder_not_trusted_is_coloured_and_says_why_no_server_answers(MainWindow window, string folder)
    {
        Assert.Null(window.OpenFile(Path.Combine(folder, "App", "Program.fs")));
        Ui.Settle();
        OpenDocument program = window.EditorArea.Active!;
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal(Passenger.Languages.Language.FSharp, program.Language);
        Assert.Equal(TokenKind.Keyword, GDScriptColoursTests.KindAt(editor, "open Shop", "open".Length));
        Assert.Equal(TokenKind.String, GDScriptColoursTests.KindAt(editor, "\"tea\"", "\"tea\"".Length));
        Assert.Equal(TokenKind.Number, GDScriptColoursTests.KindAt(editor, "3.5m", "3.5m".Length));
        Assert.True(window.Session.Web?.For(program) is { Serving: false } && window.Session.Web.CannotStart(program),
            "F#'s language server started, or waits to, in a folder not trusted, though it loads the folder's projects, which runs their code");
        // The window's banner says it, with Trust Folder; the status bar's hollow mark says nothing checks the file, as a C# file's does.
        Assert.Null(program.Notice);
        Ui.Settle();
        Assert.True(window.FileUncheckedShown == Refusals.Untrusted.Shown && window.LanguageShown == "F#",
            $"The status bar marks Program.fs \"{window.FileUncheckedShown}\" beside \"{window.LanguageShown}\", where it says nothing checks it as a C# file's does");
    }

    private static void Once_trusted_a_type_error_shows_as_it_is_typed_and_a_member_completes(MainWindow window)
    {
        OpenDocument program = window.EditorArea.Active!;
        Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
        Ui.WaitFor(() => window.Session.Web?.For(program) is { Lsp: not null }, "F#'s language server serving Program.fs once the folder is trusted", Limits.Server);
        Assert.Null(program.Notice);
        CodeEditor editor = window.EditorArea.CodeEditor;
        // The keys go back to the editor from the banner's button.
        editor.Focus();
        Ui.PlaceAfter(editor, "printfn \"%M\" sum");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("let broken: int = \"text\"");
        Ui.WaitFor(() => program.Markers.Any(m => m.Kind == MarkerKind.Error), () => $"the type error under the string given an int, among {Marks(program)}", Limits.Server);
        Marker error = program.Markers.First(m => m.Kind == MarkerKind.Error);
        Assert.Equal("\"text\"", editor.Document.Snapshot.GetText(error.Range.Start, error.Range.Length));
        Assert.Contains("string", error.Message, StringComparison.Ordinal);
        Answered(program);

        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.ToString().IndexOf("let broken", StringComparison.Ordinal), "let broken: int = \"text\"".Length, string.Empty)]);
        window.KeyTextInput("let first = Pricing");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("total"), () => $"the library's function after its module's dot, among {string.Join(", ", window.Assist.CompletionLabels)}", Limits.Server);
        window.KeyTextInput("tot");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "total", "the list narrowed to total");
        Ui.Press(window, "ENTER");
        Assert.Equal("let first = Pricing.total", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));
        Ui.WaitFor(() => !program.Markers.Any(m => m.Kind == MarkerKind.Error), () => $"no error left once the line is whole, among {Marks(program)}", Limits.Server);
        Answered(program);
    }

    /// <summary>The server's answer for the text as it stands was taken as it came, where a wait for it given up leaves it
    /// named as missing.</summary>
    private static void Answered(OpenDocument document)
    {
        Ui.Settle();
        Assert.True(document.Unanswered.Count == 0,
            $"{Path.GetFileName(document.Path)} still lacks the answer of {string.Join(", ", document.Unanswered)}, though it marked the text: the file's check, and an agent's diagnostics, wait out their limit after every edit");
    }

    /// <summary>The server takes a save and the change sent with it in any order, and would go on with the text the save found: the
    /// error after many such saves is still marked where it stands.</summary>
    private static void A_save_between_two_keys_loses_neither_at_the_server(MainWindow window)
    {
        OpenDocument program = window.EditorArea.Active!;
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "let first = Pricing.total");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("let sum2 = ");
        for (int round = 0; round < 12; round++)
        {
            window.KeyTextInput("1");
            Ui.Run(window, AppActions.SaveAll, settle: false);
            window.KeyTextInput("+");
        }
        window.KeyTextInput("\"text\"");
        // F# marks the string and the plus before it.
        string Marked() => string.Join(", ", program.Markers.Where(m => m.Kind == MarkerKind.Error).Select(m => editor.Document.Snapshot.GetText(m.Range.Start, m.Range.Length)));
        Ui.WaitFor(() => Marked() == "+, \"text\"", () => $"the string added to the numbers marked, where the marks stand on [{Marked()}]", Limits.Server);
        Answered(program);
        string added = "\nlet sum2 = " + string.Concat(Enumerable.Repeat("1+", 12)) + "\"text\"";
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.ToString().IndexOf(added, StringComparison.Ordinal), added.Length, string.Empty)]);
        Ui.WaitFor(() => Marked().Length == 0, () => $"no error left once its line is gone, among {Marks(program)}", Limits.Server);
    }

    /// <summary>The server takes a save, a close and an open in any order and says nothing of a version lower than the last it had,
    /// so either would leave the file opened again unmarked.</summary>
    private static void A_file_closed_and_opened_again_shows_its_error(MainWindow window)
    {
        OpenDocument first = window.EditorArea.Active!;
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "let first = Pricing.total");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("let again: int = \"text\"");
        Ui.WaitFor(() => first.Markers.Any(m => m.Kind == MarkerKind.Error), () => $"the type error typed, among {Marks(first)}", Limits.Server);
        Ui.Run(window, AppActions.SaveAll);
        Assert.True(window.EditorArea.Close(first));
        Ui.Settle();
        Assert.Null(window.OpenFile(first.Path));
        OpenDocument program = window.EditorArea.Active!;
        Assert.NotSame(first, program);
        Ui.WaitFor(() => program.Markers.Any(m => m.Kind == MarkerKind.Error),
            () => $"the error of the file opened again, which the server found at a version it takes as later than the last, among {Marks(program)}", Limits.Server);
        Answered(program);
        editor = window.EditorArea.CodeEditor;
        editor.Focus();
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.ToString().IndexOf("\nlet again", StringComparison.Ordinal), "\nlet again: int = \"text\"".Length, string.Empty)]);
        Ui.WaitFor(() => !program.Markers.Any(m => m.Kind == MarkerKind.Error), () => $"no error left once its line is gone, among {Marks(program)}", Limits.Server);
    }

    private static void Go_to_Declaration_lands_in_the_library_and_a_rename_reaches_both_projects(MainWindow window, string folder)
    {
        OpenDocument program = window.EditorArea.Active!;
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "let sum = Pricing.tot");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        string pricing = Path.Combine(folder, "Lib", "Pricing.fs");
        Ui.WaitFor(() => window.EditorArea.Active is { } shown && PathNames.Same(shown.Path, pricing), "Pricing.fs opened at the function the program calls", Limits.Server);
        OpenDocument library = window.EditorArea.Active!;
        Assert.Equal(new TextPosition(5, "    let ".Length), window.EditorArea.CodeEditor.CaretPosition);
        // The server names the namespace a module, as it names the module: the outline tells them apart by their declarations.
        string outline = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Outline(Path.Combine("Lib", "Pricing.fs")), "the library's outline");
        Assert.True(outline.Contains("Shop (namespace", StringComparison.Ordinal) && outline.Contains("Pricing (module", StringComparison.Ordinal),
            $"The library's namespace and module read as other kinds than they are:\n{outline}");

        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "total", "the rename box on the function");
        window.KeyTextInput("sumOf");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => program.Text.Snapshot.ToString().Contains("let sum = Pricing.sumOf items", StringComparison.Ordinal),
            () => $"the program's call renamed with the library's function, the program reading:\n{program.Text.Snapshot}", Limits.Server);
        Assert.Contains("let sumOf (items: Item list)", library.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("let first = Pricing.sumOf", program.Text.Snapshot.ToString(), StringComparison.Ordinal);
    }

    private static void Reformat_Code_lays_a_line_out_through_the_folders_Fantomas(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        // In the library's module, where a value may stand.
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.Length, 0, "\n    let  spaced=1+2\n")]);
        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("let spaced = 1 + 2", StringComparison.Ordinal),
            () => $"the line laid out by Fantomas, the file reading:\n{editor.Document.Snapshot}", Limits.Server);
    }

    /// <summary>The server says nothing of a file no project compiles, so the file waits for no word of it; listed in the project it
    /// is checked where it is open, and taken out again it keeps no mark of the check before.</summary>
    private static void A_file_no_project_compiles_is_marked_as_checked_by_nothing_until_a_project_lists_it(MainWindow window, string folder)
    {
        TestFolders.Write(folder, "App/Loose.fs", FSharpShop.Loose);
        Assert.Null(window.OpenFile(Path.Combine(folder, "App", "Loose.fs")));
        OpenDocument loose = window.EditorArea.Active!;
        string byNone = WebWords.CompiledByNoProject("Loose.fs").Shown;
        void SaidUnchecked() => Ui.WaitFor(() => window.FileUncheckedShown == byNone && !loose.IsChecking && loose.Markers.Count == 0,
            () => $"the status bar saying no project compiles Loose.fs, where it says \"{window.FileUncheckedShown}\", the file {(loose.IsChecking ? "still waiting for its check" : "waiting for none")}, its marks {Marks(loose)}", Limits.Server);
        SaidUnchecked();

        string project = Path.Combine(folder, "App", "App.fsproj");
        string without = File.ReadAllText(project);
        TestFolders.Write(folder, "App/App.fsproj", FSharpShop.WithLoose(without));
        Ui.WaitFor(() => loose.Markers.Any(m => m.Kind == MarkerKind.Error) && window.FileUncheckedShown is null,
            () => $"the type error of Loose.fs once its project compiles it, among {Marks(loose)}, the status bar saying \"{window.FileUncheckedShown}\"", Limits.Server);
        Answered(loose);

        TestFolders.Write(folder, "App/App.fsproj", without);
        SaidUnchecked();
    }

    private static string Marks(OpenDocument document) =>
        document.Markers.Count == 0 ? "none" : string.Join("; ", document.Markers.Select(m => $"{m.Kind} {m.Message}"));

    /// <summary>The waits on F#'s server, which loads both projects through MSBuild and checks what a file depends on first.</summary>
    private static class Limits
    {
        public static readonly TimeSpan Server = TimeSpan.FromMinutes(2);
    }
}

/// <summary>An F# solution of a console program (App) and the library it references (Lib), with a tool manifest naming the
/// Fantomas the tests' package cache holds (tests/FSharpGraphs), which F#'s server lays code out with.</summary>
internal static class FSharpShop
{
    public const string Pricing = """
        namespace Shop

        type Item = { Name: string; Price: decimal }

        module Pricing =
            let total (items: Item list) = items |> List.sumBy (fun item -> item.Price)

        """;

    public const string Program = """
        open Shop

        let items = [ { Name = "tea"; Price = 3.5m }; { Name = "cake"; Price = 4.0m } ]
        let sum = Pricing.total items
        printfn "%M" sum

        """;

    /// <summary>A file of the program's folder its project lists only in <see cref="WithLoose"/>, with a type error on its third line.</summary>
    public const string Loose = "module Loose\n\nlet bad: int = \"text\"\n";

    /// <summary>The program's project file with <see cref="Loose"/> among what it compiles, before the program itself.</summary>
    public static string WithLoose(string project) =>
        project.Replace("<Compile Include=\"Program.fs\" />", "<Compile Include=\"Loose.fs\" />\n    <Compile Include=\"Program.fs\" />", StringComparison.Ordinal);

    /// <summary>The folder's tool manifest restored, as a person does after a clone, from the package cache: Fantomas's
    /// package is there, but its command runs only once restored.</summary>
    public static async Task RestoreToolsAsync(string folder)
    {
        ChildResult restored = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["tool", "restore"], folder), limit: Restore.Limit.Scaled());
        Assert.True(restored.Succeeded, $"The F# folder's tools did not restore, so Fantomas cannot lay its code out: {restored.Output}{restored.Error}");
    }

    /// <summary>The solution written in <paramref name="folder"/>, whose path it gives, for its restore.</summary>
    public static string Write(string folder)
    {
        TestFolders.Write(folder, "Lib/Lib.fsproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="Pricing.fs" />
              </ItemGroup>
            </Project>

            """);
        TestFolders.Write(folder, "Lib/Pricing.fs", Pricing);
        TestFolders.Write(folder, "App/App.fsproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="Program.fs" />
              </ItemGroup>
              <ItemGroup>
                <ProjectReference Include="../Lib/Lib.fsproj" />
              </ItemGroup>
            </Project>

            """);
        TestFolders.Write(folder, "App/Program.fs", Program);
        TestFolders.Write(folder, ".config/dotnet-tools.json", $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "fantomas": { "version": "{{TestPackages.Fantomas}}", "commands": ["fantomas"] }
              }
            }

            """);
        return TestFolders.Write(folder, "Shop.slnx", """
            <Solution>
              <Project Path="App/App.fsproj" />
              <Project Path="Lib/Lib.fsproj" />
            </Solution>

            """);
    }
}
