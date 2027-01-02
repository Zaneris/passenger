using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.State;
using Passenger.App.ToolWindows;
using Passenger.App.WinForms;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A form of Microsoft's own Visual Basic template (<c>dotnet new winforms -lang VB</c>) designed in the window as a C# one is:
/// a control from the Toolbox, its handler by Handles, its rename, and its end with what handled it (#2822).</summary>
public sealed class VisualBasicFormsTests
{
    [AvaloniaFact]
    public void A_visual_basic_form_takes_a_button_its_handler_a_new_name_and_loses_them_again()
    {
        string folder = PathNames.Canonical(TestFolders.Create("vbforms-"));
        Ui.Await(WpfApp.CreateWindowsFormsAsync(folder, "Ledger", "VB"), "the template's app", TimeSpan.FromMinutes(3));
        string project = Path.Combine(folder, "Ledger.vbproj"), designer = Path.Combine(folder, "Form1.Designer.vb"), code = Path.Combine(folder, "Form1.vb");
        File.WriteAllText(project, File.ReadAllText(project).Replace("<UseWindowsForms>", "<EnableWindowsTargeting>true</EnableWindowsTargeting>\n    <UseWindowsForms>", StringComparison.Ordinal));
        // The project's own picture, as its My.Resources gives one: a member of its assembly alone.
        File.WriteAllText(Path.Combine(folder, "Pictures.vb"), "Friend Module Pictures\n    Friend ReadOnly Property Mark As Image = New Bitmap(8, 8)\nEnd Module\n");
        File.WriteAllText(designer, File.ReadAllText(designer).Replace("        ClientSize = ", "        BackgroundImage = Global.Ledger.Pictures.Mark\n        ClientSize = ", StringComparison.Ordinal));
        AvaloniaApp.UseFeed(folder);
        Restore.Run(project);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.WaitFor(() => window.CSharpService is { IsReady: true }, () => $"the project loaded ({window.CSharpService?.State})", TimeSpan.FromMinutes(3));
            Builds();
            Assert.Null(window.OpenFile(code));
            FormDesignPane pane = WinFormsDesignerTests.Drawn(window);
            string Designer() => (window.EditorArea.TextOf(designer)?.ToString() ?? File.ReadAllText(designer)).ReplaceLineEndings("\n");
            string Code() => (window.EditorArea.TextOf(code)?.ToString() ?? File.ReadAllText(code)).ReplaceLineEndings("\n");
            string wasCode = Code();

            WinFormsDesignerTests.AddFromToolbox(window, "Button");
            Ui.WaitFor(() => pane.Chosen?.Field == "Button1", () => $"the new button chosen in the design, not {pane.Chosen?.Field ?? "nothing"} ({window.Status})");
            string added = Designer();
            Assert.Contains("        Button1 = New Button()\n        SuspendLayout()\n        ' \n        ' Button1\n        ' \n        Button1.Location = New Point(", added, StringComparison.Ordinal);
            Assert.Contains("        Button1.UseVisualStyleBackColor = True\n        ' \n        ' Form1\n        ' \n", added, StringComparison.Ordinal);
            Assert.Contains("    Friend WithEvents Button1 As Button\nEnd Class", added, StringComparison.Ordinal);

            // The arrows move it a unit, one Undo each.
            DesignedBox stood = WinFormsDesignerTests.Component(pane, "Button1");
            pane.Focus();
            Ui.Press(window, "RIGHT");
            Ui.WaitFor(() => Designer() != added && WinFormsDesignerTests.Component(pane, "Button1").X > stood.X, () => $"the button moved ({window.Status})");

            // With Shift they size it.
            DesignedBox small = WinFormsDesignerTests.Component(pane, "Button1");
            string sized = Designer().Split('\n').Single(l => l.Contains("Button1.Size = New Size(", StringComparison.Ordinal));
            Ui.Press(window, "shift RIGHT");
            Ui.WaitFor(() => !Designer().Contains(sized, StringComparison.Ordinal) && WinFormsDesignerTests.Component(pane, "Button1").Width > small.Width, () => $"the button made wider ({window.Status}):\n{Designer()}");
            Assert.Contains("        Button1.Size = New Size(", Designer(), StringComparison.Ordinal);

            DesignedBox button = WinFormsDesignerTests.Component(pane, "Button1");
            Ui.DoubleClick(pane.Frame, new Point(button.X + (button.Width / 2), button.Y + (button.Height / 2)));
            Ui.WaitFor(() => window.EditorArea.LayoutOf(PaneKind.Form).View == PaneView.Editor, () => $"a double click to show the button's handler ({window.Status})");
            string handled = Code();
            Assert.Contains("    Private Sub Button1_Click(sender As Object, e As EventArgs) Handles Button1.Click\n        \n    End Sub\n", handled, StringComparison.Ordinal);
            Assert.Equal(Array.FindIndex(handled.Split('\n'), l => l.Contains("Handles Button1.Click", StringComparison.Ordinal)) + 1, window.EditorArea.CodeEditor.CaretPosition.Line);
            // A second one goes to the same.
            Ui.Press(window, "shift F7");
            pane = WinFormsDesignerTests.Drawn(window);
            Ui.Click(pane.Frame, new Point(button.X + (button.Width / 2), button.Y + (button.Height / 2)));
            window.ShowToolWindow(ToolWindowIds.Structure);
            FormProperties properties = window.FormProperties ?? throw new Xunit.Sdk.XunitException("The Properties window shows no properties of the button");
            properties.ShowsEvents = true;
            Ui.WaitFor(() => properties.Rows.FirstOrDefault(r => r.Name == "Click")?.Event?.Handler == "Button1_Click",
                () => $"Click listed with its handler, not {properties.Rows.FirstOrDefault(r => r.Name == "Click")?.Event?.Handler ?? "none"} (\"{properties.Said}\")");

            // A handler in another file of the class is gone to there, by what it says it handles, or by its name, which then says so; the form's code gets no second one.
            string events = Path.Combine(folder, "Form1.Events.vb");
            File.WriteAllText(events, "Partial Public Class Form1\n    Private Sub Entered(sender As Object, e As EventArgs) Handles Button1.MouseEnter\n    End Sub\n\n    Private Sub Button1_MouseLeave(sender As Object, e As EventArgs)\n    End Sub\nEnd Class\n");
            string Events() => (window.EditorArea.TextOf(events)?.ToString() ?? File.ReadAllText(events)).ReplaceLineEndings("\n");
            foreach (string raised in new[] { "MouseEnter", "MouseLeave" })
            {
                Ui.WaitFor(() => properties.Rows.Any(r => r.Name == raised), () => $"{raised} listed, not \"{properties.Said}\"");
                properties.Choose(raised);
                Ui.Settle();
                ListBox rows = properties.GetVisualDescendants().OfType<ListBox>().First();
                Ui.DoubleClick((Control)rows.ContainerFromItem(properties.Chosen!)!, new Point(20, 8));
                Ui.WaitFor(() => window.EditorArea.ActiveFile is { } shown && PathNames.Same(shown.Path, events), () => $"{raised}'s handler gone to in its file ({window.Status})");
                window.OpenFile(code);
                Ui.Settle();
                Ui.Press(window, "shift F7");
                pane = WinFormsDesignerTests.Drawn(window);
                Ui.Click(pane.Frame, new Point(button.X + (button.Width / 2), button.Y + (button.Height / 2)));
                properties.ShowsEvents = true;
            }
            Assert.Contains("    Private Sub Button1_MouseLeave(sender As Object, e As EventArgs) Handles Button1.MouseLeave\n", Events(), StringComparison.Ordinal);
            Assert.Equal(handled, Code());
            properties.ShowsEvents = false;

            // A value typed is written in Visual Basic, and a name goes to the code's Handles too.
            Ui.WaitFor(() => properties.Rows.Any(r => r.Name == "Text"), () => $"the button's properties, not \"{properties.Said}\"");
            WinFormsDesignerTests.Type(window, properties, "Text", "Add \"up\"");
            Ui.WaitFor(() => Designer().Contains("        Button1.Text = \"Add \"\"up\"\"\"\n", StringComparison.Ordinal), () => $"the text written ({window.Status}):\n{Designer()}");
            WinFormsDesignerTests.Type(window, properties, "Name", "Adds");
            Ui.WaitFor(() => Code().Contains("Handles Adds.Click", StringComparison.Ordinal) && pane.Chosen?.Field == "Adds", () => $"the button renamed ({window.Status}):\n{Code()}", TimeSpan.FromMinutes(2));
            Assert.Contains("        ' \n        ' Adds\n        ' \n", Designer(), StringComparison.Ordinal);
            Assert.Contains("        Adds.Name = \"Adds\"\n", Designer(), StringComparison.Ordinal);
            Assert.DoesNotContain("Button1", Designer(), StringComparison.Ordinal);

            // With several chosen, a value is given to each (#3773), and one Undo takes it from each.
            WinFormsDesignerTests.AddFromToolbox(window, "Label");
            Ui.WaitFor(() => pane.Chosen?.Field == "Label1", () => $"the new label chosen ({window.Status})");
            // Beside the button chosen before it, never over it.
            Assert.True(WinFormsDesignerTests.Component(pane, "Label1").X > WinFormsDesignerTests.Component(pane, "Adds").X, "The label was put at the button's own left edge");
            pane.Focus();
            Ui.Press(window, Ui.Shortcut(EditorActions.SelectAll));
            Ui.WaitFor(() => pane.Design.InspectedTogether.Count == 2 && properties.Rows.Any(r => r.Name == "Text"), () => $"what the two share listed, not {string.Join(", ", pane.Design.InspectedTogether)}'s");
            string apart = Designer();
            void GivenToBoth()
            {
                WinFormsDesignerTests.Type(window, properties, "Text", "Both");
                Ui.WaitFor(() => Designer().Contains("        Adds.Text = \"Both\"\n", StringComparison.Ordinal) && Designer().Contains("        Label1.Text = \"Both\"\n", StringComparison.Ordinal) && !pane.Design.Editing,
                    () => $"the text given to both ({window.Status}):\n{Designer()}");
            }
            GivenToBoth();
            pane.Focus();
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.WaitFor(() => Designer() == apart && !pane.Design.Editing, () => $"one Undo to take the text from both ({window.Status}):\n{Designer()}");
            Ui.WaitFor(() => !properties.Waits && properties.Rows.Any(r => r.Name == "Text"), "what the two share listed again");
            GivenToBoth();

            Builds();

            // One of several chosen keeps the rest.
            pane.Choose(string.Empty);
            pane.Choose("Adds");
            Ui.WaitFor(() => pane.AllChosen.Count == 1 && pane.Chosen?.Field == "Adds", "the button alone chosen");
            string named = Code();
            pane.Focus();
            Ui.Press(window, "DELETE");
            Ui.WaitFor(() => pane.Design.Components.All(c => c.Field != "Adds"), () => $"the button gone from the design ({window.Status})");
            Assert.DoesNotContain("Adds", Designer(), StringComparison.Ordinal);
            Assert.Contains("    Private Sub Button1_Click(sender As Object, e As EventArgs)\n", Code(), StringComparison.Ordinal);
            Assert.DoesNotContain("Handles", Events(), StringComparison.Ordinal);
            window.Confirm = (_, _, _) => Task.FromResult(true);
            pane.Focus();
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => Code() == named && Designer().Contains("WithEvents Adds", StringComparison.Ordinal), () => $"one Undo to bring the button and its handler back ({window.Status}):\n{Code()}");
            Assert.NotEqual(wasCode, named);

            // The last build has a Label1, but the form has none any more, so the name is free.
            pane.Choose("Label1");
            pane.Focus();
            Ui.Press(window, "DELETE");
            Ui.WaitFor(() => pane.Design.Components.All(c => c.Field != "Label1") && !pane.Design.Editing, () => $"the label gone from the design ({window.Status})");
            WinFormsDesignerTests.AddFromToolbox(window, "Label");
            Ui.WaitFor(() => pane.Chosen?.Field.StartsWith("Label", StringComparison.Ordinal) == true, () => $"another label chosen ({window.Status})");
            Assert.Equal("Label1", pane.Chosen?.Field);
        }
        finally
        {
            window.Close();
        }

        void Builds() => Assert.True(Ui.Await(window.BuildAsync(), "the build", TimeSpan.FromMinutes(5)).Succeeded, window.BottomPanel.Build.Document.Snapshot.ToString());
    }
}
