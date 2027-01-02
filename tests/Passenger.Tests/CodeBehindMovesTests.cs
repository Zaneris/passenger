using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A Razor component's members go from its <c>@code</c> to the code-behind that is there, in its order and with the
/// using they need, or to one made and tidy where there is none; Move into @code is the way back, and nothing offers to name
/// a code-behind away from its markup.</summary>
public sealed class CodeBehindMovesTests(BlazorModesApp app) : IClassFixture<BlazorModesApp>
{
    private const string Form = "Orchard/Components/Pages/OrderForm.razor";
    private const string Plain = "Orchard/Components/Pages/NoteForm.razor";

    /// <summary>Razor's server's own title of the refactoring, by which a person finds it.</summary>
    private const string Extract = "Extract block to code behind";

    /// <summary>Fields whose types a folder's _Imports.razor gives the page, one above it, an alias there, and, as every file, a
    /// global using of C#'s and the SDK's own.</summary>
    private const string Fields = "    private EditContext? context;\n    private Order? last;\n    private Cult? culture;\n    private List<Item> items = [];\n";

    private const string FormMarkup = "@page \"/order-form\"\n\n<p>@Total @Note</p>\n\n@code {\n" + Fields + "\n    [Parameter]\n    public int Total { get; set; }\n}\n";

    private const string FormCode = "namespace Orchard.Components.Pages;\n\n/// <summary>An order.</summary>\npublic partial class OrderForm\n{\n    private readonly string note = string.Empty;\n\n"
        + "    private string Note => note;\n\n    private void Send()\n    {\n    }\n}\n";

    [AvaloniaFact]
    public void A_components_code_goes_to_its_code_behind_and_back()
    {
        TestFolders.Write(app.Folder, "Orchard/Kinds.cs", "namespace Orchard.Orders\n{\n    public sealed class Order;\n}\n\nnamespace Orchard.Stock\n{\n    public sealed class Item;\n}\n");
        TestFolders.Write(app.Folder, "Orchard/GlobalUsings.cs", "global using Orchard.Stock;\n");
        TestFolders.Write(app.Folder, "Orchard/Components/Pages/_Imports.razor", "@using Orchard.Orders\n@using Orchard.Stock\n@using Cult = System.Globalization.CultureInfo\n");
        TestFolders.Write(app.Folder, Form, FormMarkup);
        // Of other line breaks than its page, as each keeps its own.
        TestFolders.Write(app.Folder, Form + ".cs", FormCode.ReplaceLineEndings("\r\n"));
        TestFolders.Write(app.Folder, Plain, "@page \"/note-form\"\n\n<p>@note</p>\n\n@code {\n    private string note = string.Empty;\n}\n");
        MainWindow window = Ui.OpenFolder(app.Folder);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Flow.Step(nameof(Members_go_into_the_code_behind_that_is_there), () => MadeUndoneAndMadeAgain(window, Members_go_into_the_code_behind_that_is_there));
            Flow.Step(nameof(A_code_behinds_class_goes_back_into_code_and_is_never_named_away), () => MadeUndoneAndMadeAgain(window, A_code_behinds_class_goes_back_into_code_and_is_never_named_away));
            Flow.Step(nameof(A_code_behind_made_is_tidy_and_so_is_what_it_leaves), () => A_code_behind_made_is_tidy_and_so_is_what_it_leaves(window));
        }
        finally
        {
            window.Close();
        }
    }

    private void Members_go_into_the_code_behind_that_is_there(MainWindow window)
    {
        Choose(window, Form, "@code", Extract);
        Ui.WaitFor(() => Read(window, Form) == "@page \"/order-form\"\n\n<p>@Total @Note</p>\n", () => $"the block out of the page ({window.Status}):\n{Read(window, Form)}");
        Assert.False(File.Exists(app.PathOf("Orchard/Components/Pages/OrderForm1.razor.cs")), "A second code-behind was made beside the one that is there");
        Assert.Equal("using Microsoft.AspNetCore.Components;\nusing Microsoft.AspNetCore.Components.Forms;\nusing Orchard.Orders;\nusing Cult = System.Globalization.CultureInfo;\n\n"
            + FormCode.Replace("string.Empty;\n", "string.Empty;\n" + Fields, StringComparison.Ordinal).Replace("=> note;\n", "=> note;\n\n    [Parameter]\n    public int Total { get; set; }\n", StringComparison.Ordinal), Read(window, Form + ".cs"));
        OpenDocument shown = window.EditorArea.Active!;
        Assert.True(PathNames.Same(shown.Path, app.PathOf(Form + ".cs")) && LineAtCaret(window).Contains("context", StringComparison.Ordinal),
            $"The caret goes with the members, where it is in {shown.Name} on '{LineAtCaret(window)}'");
        Compiles(window, Form, Form + ".cs");
    }

    private void A_code_behinds_class_goes_back_into_code_and_is_never_named_away(MainWindow window)
    {
        Choose(window, Form + ".cs", "OrderForm", AssistWords.MoveIntoCode.Shown, offered =>
            Assert.True(offered.All(o => !o.Contains("OrderForm.cs", StringComparison.Ordinal)), $"A code-behind's file is offered a name apart from its markup's: {string.Join(", ", offered)}"));
        Ui.WaitFor(() => !File.Exists(app.PathOf(Form + ".cs")), () => $"the code-behind to go ({window.Status})");
        string markup = Read(window, Form);
        Assert.StartsWith("@page \"/order-form\"\n\n<p>@Total @Note</p>\n\n@code {\n", markup, StringComparison.Ordinal);
        Assert.EndsWith("    private void Send()\n    {\n    }\n}\n", markup, StringComparison.Ordinal);
        Assert.Contains("    [Parameter]\n    public int Total { get; set; }\n", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("@using", markup, StringComparison.Ordinal);
        Assert.True(PathNames.Same(window.EditorArea.Active!.Path, app.PathOf(Form)), $"The members' page is shown, where {window.EditorArea.Active.Name} is");
        Compiles(window, Form);
    }

    private void A_code_behind_made_is_tidy_and_so_is_what_it_leaves(MainWindow window)
    {
        Choose(window, Plain, "@code", Extract);
        Ui.WaitFor(() => File.Exists(app.PathOf(Plain + ".cs")), () => $"the code-behind made ({window.Status})");
        Assert.Equal("@page \"/note-form\"\n\n<p>@note</p>\n", Read(window, Plain));
        string code = Read(window, Plain + ".cs");
        Assert.True(code.EndsWith("}\n", StringComparison.Ordinal) && !code.EndsWith("\n\n", StringComparison.Ordinal) && !code.Contains("using ", StringComparison.Ordinal),
            $"The file made ends in one line break and has no using it doesn't need:\n{code}");
    }

    /// <summary>A move between the two files made, taken back by one Undo in the Solution view that leaves each the same to the
    /// byte, a code-behind out of the Trash among them, and made again for the step after.</summary>
    private void MadeUndoneAndMadeAgain(MainWindow window, Action<MainWindow> make)
    {
        string[] files = [app.PathOf(Form), app.PathOf(Form + ".cs")];
        Saved(window);
        byte[][] were = [.. files.Select(File.ReadAllBytes)];
        make(window);
        Saved(window);
        window.ExplorerView.Reveal(app.PathOf("Orchard/Program.cs"));
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == app.PathOf("Orchard/Program.cs")));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => files.All(File.Exists), () => $"one Undo to bring the code-behind back ({window.Status})");
        Saved(window);
        Ui.WaitFor(() => files.Zip(were).All(f => File.ReadAllBytes(f.First).AsSpan().SequenceEqual(f.Second)),
            () => $"one Undo to put both files back to the byte, where they are:\n{string.Join("\n---\n", files.Select(File.ReadAllText))}");
        make(window);
    }

    private void Compiles(MainWindow window, params string[] files)
    {
        foreach (string file in files)
        {
            window.OpenFile(app.PathOf(file));
            Ui.Settle();
            OpenDocument document = window.EditorArea.Active!;
            Ui.WaitFor(() => window.CSharpService?.For(document) is { Diagnostics: { } found } && !document.IsChecking && found.All(d => d.Severity != DiagnosticSeverity.Error),
                () => $"{file} to have no error, where it has {string.Join(" | ", (window.CSharpService?.For(document)?.Diagnostics ?? []).Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Message))}\n{document.Text.Snapshot}",
                TimeSpan.FromMinutes(3));
        }
    }

    private static void Saved(MainWindow window)
    {
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
    }

    /// <summary>Show Fixes with the caret on a text of a file, one of what it offers chosen once it is there.</summary>
    private void Choose(MainWindow window, string file, string at, string title, Action<IReadOnlyList<string>>? offered = null)
    {
        window.OpenFile(app.PathOf(file));
        Ui.Settle();
        Ui.WaitFor(() => window.CSharpService?.For(window.EditorArea.Active!)?.Diagnostics is not null && !window.EditorArea.Active!.IsChecking, () => $"{file} to be read", TimeSpan.FromMinutes(3));
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.ToString().IndexOf(at, StringComparison.Ordinal) + 1);
        Ui.Settle();
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains(title), () => $"'{title}' among [{string.Join(", ", window.Assist.Offered)}] ({window.Status})", TimeSpan.FromMinutes(1));
        offered?.Invoke([.. window.Assist.Offered]);
        for (int i = 0; i < window.Assist.Offered.ToList().IndexOf(title); i++)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
        Ui.Settle();
    }

    private static string LineAtCaret(MainWindow window) => window.EditorArea.CodeEditor.Document.Snapshot.GetLineText(window.EditorArea.CodeEditor.CaretPosition.Line);

    /// <summary>A file's text as its editor has it, or as it is on disk where none shows it.</summary>
    private string Read(MainWindow window, string file) =>
        (window.EditorArea.Find(app.PathOf(file))?.Text.Snapshot.ToString() ?? File.ReadAllText(app.PathOf(file))).ReplaceLineEndings("\n");
}
