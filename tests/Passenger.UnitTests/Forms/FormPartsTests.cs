using Passenger.App.WinForms;
using Passenger.Languages.WinForms;

namespace Passenger.UnitTests.Forms;

/// <summary>Where the designer finds a form's handler outside its own two files: in another file of its class, or in a form of the project it derives from, as the compiler would tell which.</summary>
public sealed class FormPartsTests
{
    private const string Main = "using Shop.Dialogs;\nnamespace Shop.Screens;\npublic partial class Main : BaseForm { }";

    private static string CSharpBase(string space, string method) => $"namespace {space};\npublic class BaseForm : System.Windows.Forms.Form\n{{\n    {method}\n}}";

    [Fact]
    public void A_handler_is_found_in_the_classs_files_and_in_the_form_the_file_means() => Cases.Each<(string Name, string Class, string? Root, string[] Usings, string[] Texts, int? Found)>(
        [
            ("another file of the class", "Shop.Screens.Main", null, [], [Main, "namespace Shop.Screens;\npartial class Main { private void Go() { } }"], 1),
            ("none", "Shop.Screens.Main", null, [], [Main, "namespace Shop.Screens;\npartial class Main { }"], null),
            ("another class of its name", "Shop.Screens.Main", null, [], [Main, "namespace Shop.Other;\npartial class Main { private void Go() { } }"], null),
            ("a base form by a using, where another has its name", "Shop.Screens.Main", null, [], [Main, CSharpBase("Shop.Forms", "protected void Go() { }"), CSharpBase("Shop.Dialogs", "protected void Go() { }")], 2),
            ("the one of that name that the file doesn't mean", "Shop.Screens.Main", null, [], [Main, CSharpBase("Shop.Forms", "protected void Go() { }"), CSharpBase("Shop.Dialogs", "protected void Other() { }")], null),
            ("the one in its own namespace before one used", "Shop.Screens.Main", null, [], [Main, CSharpBase("Shop.Dialogs", "protected void Go() { }"), CSharpBase("Shop", "protected void Go() { }")], 2),
            ("one of two that the project uses everywhere", "Shop.Screens.Main", null, ["Shop.Forms"], [Main, CSharpBase("Shop.Forms", "protected void Go() { }"), CSharpBase("Shop.Dialogs", "protected void Go() { }")], null),
            ("one nobody uses", "Shop.Screens.Main", null, [], [Main, CSharpBase("Other.Forms", "protected void Go() { }")], null),
            ("one named by its namespace", "Shop.Screens.Main", null, [], ["namespace Shop.Screens;\npublic partial class Main : Forms.BaseForm { }", CSharpBase("Shop.Dialogs", "protected void Go() { }"), CSharpBase("Shop.Forms", "protected void Go() { }")], 2),
            ("a base form's private one", "Shop.Screens.Main", null, [], [Main, CSharpBase("Shop.Dialogs", "private void Go() { }")], null),
            ("a base form's with nothing said of it", "Shop.Screens.Main", null, [], [Main, CSharpBase("Shop.Dialogs", "void Go() { }")], null),
            ("a base form's base form", "Shop.Screens.Main", null, [], [Main, "namespace Shop.Dialogs;\npublic class BaseForm : Deeper { }", "namespace Shop;\npublic class Deeper { internal void Go() { } }"], 2),
            ("Visual Basic's other file", "Main", "Ledger", [], ["Public Class Main\n    Inherits BaseForm\nEnd Class", "Partial Class MAIN\n    Private Sub go()\n    End Sub\nEnd Class"], 1),
            ("Visual Basic's base form below the project's own namespace", "Main", "Ledger", ["Ledger.Dialogs"], ["Public Class Main\n    Inherits BaseForm\nEnd Class", "Namespace Dialogs\n    Public Class BaseForm\n        Sub Go()\n        End Sub\n    End Class\nEnd Namespace"], 1),
        ],
        row =>
        {
            DesignerLanguage language = row.Root is null ? DesignerLanguage.CSharp : DesignerLanguage.VisualBasic;
            string[] files = [.. row.Texts.Select((_, i) => $"/app/File{i}{language.Extension}")];
            string? Text(string file) => row.Texts[Array.IndexOf(files, file)];
            (string File, string Class)[] declared = [.. files.SelectMany(file => language.Components(Text(file)!).Select(c => (file, c.FullName)))];
            FormParts parts = new(new FormFiles(files[0], "/app/Main.Designer" + language.Extension, row.Class),
                [.. FormParts.FilesOf(declared, language, row.Class, row.Usings, row.Root, Text).Where(p => p.File != files[0]).Select(p => new FormPart(p.File, p.Class, Text(p.File)!))]);
            Assert.Equal(row.Found is { } at ? files[at] : null, parts.Declaring("Go")?.Path);
        },
        row => row.Name);

    [Fact]
    public void What_another_files_methods_say_they_handle_is_the_forms()
    {
        FormParts parts = new(new FormFiles("/app/Main.vb", "/app/Main.Designer.vb", "Main"),
        [
            new FormPart("/app/Main.Events.vb", "Main", "Partial Class Main\n    Private Sub Saved(sender As Object, e As EventArgs) Handles Save.Click, Me.Load\n    End Sub\nEnd Class"),
            new FormPart("/app/BaseForm.vb", "BaseForm", "Class BaseForm\n    Protected Sub Other(sender As Object, e As EventArgs) Handles Me.Shown\n    End Sub\nEnd Class"),
        ]);
        Assert.Equal([("Save", "Click", "Saved"), (string.Empty, "Load", "Saved")], parts.Handled.Select(h => (h.Component, h.Event, h.Method)));
    }
}
