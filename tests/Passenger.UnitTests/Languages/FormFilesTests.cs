using Passenger.App.WinForms;

namespace Passenger.UnitTests.Languages;

/// <summary>A form's designer file is found from either of its files, by the name it has: where the file system tells letter case apart, Form1.designer.cs is no
/// Form1.Designer.cs.</summary>
public sealed class FormFilesTests
{
    private const string Code = "namespace Shop; public partial class Form1 : Form { }", Designed = "namespace Shop; partial class Form1 { private void InitializeComponent() { } }",
        BasicCode = "Public Class Form1\nEnd Class", BasicDesigned = "Partial Class Form1\n    Private Sub InitializeComponent()\n    End Sub\nEnd Class";

    [Fact]
    public void A_forms_designer_file_is_found_by_the_name_it_has() => Cases.Each<(string Code, string Designer)>(
        [("Form1.cs", "Form1.Designer.cs"), ("Form1.cs", "Form1.designer.cs"), ("Form1.cs", "Form1.DESIGNER.cs"), ("Form1.vb", "Form1.Designer.vb"), ("Form1.vb", "Form1.designer.vb")],
        row =>
        {
            bool basic = row.Code.EndsWith("vb", StringComparison.Ordinal);
            string folder = Path.Combine(Path.GetTempPath(), "shop"), code = Path.Combine(folder, row.Code), designer = Path.Combine(folder, row.Designer);
            Dictionary<string, string> files = new(StringComparer.Ordinal) { [code] = basic ? BasicCode : Code, [designer] = basic ? BasicDesigned : Designed };
            // One spelled as nobody's designer spells it is found from itself alone.
            string[] from = row.Designer.Contains("DESIGNER", StringComparison.Ordinal) ? [designer] : [code, designer];
            Assert.All(from, path =>
            {
                FormFiles? found = FormFiles.Of(path, files.GetValueOrDefault);
                Assert.Equal((code, designer), (found?.Code, found?.Designer));
            });
        },
        row => row.Designer);
}
