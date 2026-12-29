using Microsoft.CodeAnalysis.VisualBasic;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.TestTables;
using Passenger.Text;
using Passenger.Workspace.WinForms;

namespace Passenger.UnitTests.Languages;

/// <summary>A Windows Forms design in Visual Basic: read into the same model a C# form is and written back as its designer writes it,
/// .NET's and .NET Framework's, with what its methods handle said by their Handles.</summary>
public sealed class BasicFormsTests
{
    [Fact]
    public void A_visual_basic_form_is_designed_as_a_c_sharp_one_is() => Cases.All(
        ("every statement of a C# form is Visual Basic that reads back as the very same statement", Alike),
        ("a form of either designer is written back as it stood", WrittenAgain),
        ("a control added, moved, renamed after and deleted is written as the designer writes it, its first letter a capital", Edited),
        ("a method handles an event by its Handles, made where there is none, and no more once it is taken off or the control is gone", Handled),
        ("names are told whatever their letters' case, a text joined of parts is one", Forgiving));

    private static readonly (string Text, string Class)[] Forms =
    [
        (DesignedForms.Every, "Shop.EveryControl"), (DesignedForms.Scattered, "FormsTreeApp.Scattered"), (DesignedForms.Items, "FormsTreeApp.Items"), (DesignedForms.Ranged, "FormsTreeApp.Ranged"),
    ];

    private static void Alike()
    {
        foreach ((string text, string cls) in Forms)
        {
            DesignerSource source = DesignerCode.Read(text, cls) ?? throw new InvalidOperationException($"{cls} was not read");
            FormModel basic = new(source.Statements, source.Fields, source.Layout.Qualified, basic: true);
            string made = Class("Every", basic, source.Statements);
            Assert.Empty(VisualBasicSyntaxTree.ParseText(made, cancellationToken: TestContext.Current.CancellationToken).GetDiagnostics(TestContext.Current.CancellationToken));
            DesignerSource again = BasicDesignerCode.Read(made, "Every") ?? throw new InvalidOperationException($"{cls} in Visual Basic was not read:\n{made}");
            Assert.Equal(source.Layout.Qualified, again.Layout.Qualified);
            FormCode plain = source.Model().Code;
            // Compared as C# writes each, which is what is known of it, a handler by its method.
            Assert.Equal(source.Statements.Select(s => Said(plain, s)), again.Statements.Select(s => Said(plain, s)));
            Assert.Equal(source.Fields.Select(FormCode.Field), again.Fields.Select(FormCode.Field));
            Assert.Equal(source.Model().Components, again.Model().Components);
        }
    }

    private static string Said(FormCode code, DesignerStatement statement) => statement is { Act: DesignerAct.Hook, Value: { } handler }
        ? $"{statement.Target}.{statement.Member} += {(handler.Arguments is [{ Name: { } method }] ? method : handler.Name)}" : $"{statement.Section}: {code.Statement(statement)}";

    /// <summary>A class in Visual Basic of a design's statements.</summary>
    private static string Class(string name, FormModel model, IReadOnlyList<DesignerStatement> statements)
    {
        IReadOnlyList<string> lines = model.Code.Method(statements) ?? throw new InvalidOperationException("A statement no designer writes");
        return $"Partial Class {name}\n    Inherits System.Windows.Forms.Form\n\n    Private Sub InitializeComponent()\n{string.Concat(lines.Select(l => $"        {l}\n"))}    End Sub\n\n"
            + $"{string.Concat(model.Fields.Select(f => $"    {model.Code.Declaration(f)}\n"))}End Class\n";
    }

    private static void WrittenAgain()
    {
        foreach (string text in (string[])[Modern, Older])
        {
            DesignerSource source = Read(text);
            IReadOnlyList<string> lines = source.Model().Code.Body(source.Statements) ?? throw new InvalidOperationException("A statement no designer writes");
            Assert.Equal(text, TextEdit.Applied(text, [DesignerWriter.Body(text, source, lines)]));
            foreach ((DesignerField field, (int start, int end, _, _)) in source.Fields.Zip(source.Layout.Fields).Where(f => f.First.Name != FormModel.Container))
            {
                Assert.Equal(text[start..end], source.Model().Code.Declaration(field));
            }
        }
    }

    private static DesignerSource Read(string text) => BasicDesignerCode.Read(text, "Form1") ?? throw new InvalidOperationException("The form was not read");

    private static string Changed(string text, Func<FormModel, IReadOnlyList<DesignerChange>?> edit) => Read(text) is var source
        ? TextEdit.Applied(text, DesignerWriter.Edits(text, source, edit(source.Model()) ?? throw new InvalidOperationException("The model left the edit to the drawing"))) : text;

    private static void Edited()
    {
        Assert.Equal(Modern.Replace("New Point(12, 12)", "New Point(15, 11)", StringComparison.Ordinal), Changed(Modern, m => FormEdits.Move(m, ["Button1"], 3, -1)));
        Assert.Equal(Older.Replace("Drawing.Point(12, 12)", "Drawing.Point(15, 11)", StringComparison.Ordinal), Changed(Older, m => FormEdits.Move(m, ["Button1"], 3, -1)));

        FormKind button = FormKinds.Named("System.Windows.Forms.Button") ?? throw new InvalidOperationException("No button");
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        string added = Changed(Modern, m => FormEdits.Add(m, button, string.Empty, 40, 50, modern)?.Changes);
        Assert.Contains("        Button2 = New Button()\n        SuspendLayout()\n", added, StringComparison.Ordinal);
        Assert.Contains("        ' \n        ' Button2\n        ' \n        Button2.Location = New Point(40, 50)\n        Button2.Name = \"Button2\"\n", added, StringComparison.Ordinal);
        Assert.Contains("    Friend WithEvents Button2 As Button\n", added, StringComparison.Ordinal);
        Assert.Equal(Modern, Changed(added, m => FormEdits.Delete(m, ["Button2"])?.Changes));
        string older = Changed(Older, m => FormEdits.Add(m, button, string.Empty, 40, 50, FormKinds.Spelling(true, []))?.Changes);
        Assert.Contains("        '\n        'Button2\n        '\n        Me.Button2.Location = New System.Drawing.Point(40, 50)\n", older, StringComparison.Ordinal);
        Assert.Contains("    Friend WithEvents Button2 As System.Windows.Forms.Button\n", older, StringComparison.Ordinal);
        Assert.Equal(Older, Changed(older, m => FormEdits.Delete(m, ["Button2"])?.Changes));
        // The first control's field stands before the class's end.
        string bare = Changed(Bare, m => FormEdits.Add(m, button, string.Empty, 1, 2, modern)?.Changes);
        Assert.EndsWith("    End Sub\n\n    Friend WithEvents Button1 As Button\nEnd Class\n", bare, StringComparison.Ordinal);
        Assert.Empty(VisualBasicSyntaxTree.ParseText(bare, cancellationToken: TestContext.Current.CancellationToken).GetDiagnostics(TestContext.Current.CancellationToken));

        // What is copied is C#, so it goes into a form of either.
        string copied = FormEdits.Copied(Read(Modern).Model(), "Button1") ?? throw new InvalidOperationException("Nothing copied");
        Assert.Contains("Button1.Location = new Point(12, 12);", copied, StringComparison.Ordinal);
        FormModel copy = (DesignerCode.Read(copied, FormEdits.Copies) ?? throw new InvalidOperationException("The copy was not read")).Model();
        string pasted = Changed(Modern, m => FormEdits.Pasting(m, copy, string.Empty, (400, 300)) is { } paste ? FormEdits.Pasted(m, copy, paste, "Button1", string.Empty) : null);
        Assert.Contains("    Friend WithEvents Button2 As Button\n", pasted, StringComparison.Ordinal);

        foreach ((DesignerSource source, string name) in new[] { (Read(Modern), "Save"), (Read(Older), "Save") })
        {
            string text = source.Layout.Qualified ? Older : Modern, renamed = TextEdit.Applied(text, DesignerWriter.Renamed(text, source, "Button1", name));
            Assert.Contains($".Name = \"{name}\"", renamed, StringComparison.Ordinal);
            Assert.Contains(source.Layout.Qualified ? $"        '{name}\n" : $"        ' {name}\n", renamed, StringComparison.Ordinal);
        }
    }

    private static void Handled()
    {
        const string Code = "Public Class Form1\n    Private Sub Press(sender As Object, e As EventArgs) Handles Button1.Click, MyBase.Load ' both\n        Close()\n    End Sub\nEnd Class\n";
        Assert.Equal([new FormHandled("Button1", "Click", "Press"), new FormHandled(string.Empty, "Load", "Press")], BasicDesignerCode.Handled(Code, "Form1"));
        string Handling(string text, FormHandled[] gone, FormHandled[] come, string? declaration = null) => TextEdit.Applied(text, BasicDesignerCode.Handle(text, "Form1", gone, come, declaration));
        FormHandled click = new("Button1", "Click", "Press"), load = new(string.Empty, "Load", "press"), enter = new("SplitContainer1.Panel1", "Paint", "Press");
        Assert.Equal(Code.Replace("Button1.Click, ", string.Empty, StringComparison.Ordinal), Handling(Code, [click], []));
        string none = Handling(Code, [click, load], []);
        Assert.Equal(Code.Replace(" Handles Button1.Click, MyBase.Load", string.Empty, StringComparison.Ordinal), none);
        Assert.Equal(Code.Replace("Button1.Click, MyBase.Load", "SplitContainer1.Panel1.Paint", StringComparison.Ordinal), Handling(none, [], [enter]));

        string declaration = BasicDesignerCode.Declaration("void", "Button1_Click", "object? sender, EventArgs e");
        Assert.Equal("Private Sub Button1_Click(sender As Object, e As EventArgs)", declaration);
        const string Empty = "Public Class Form1\n\nEnd Class\n";
        string made = Handling(Empty, [], [new FormHandled("Button1", "Click", "Button1_Click"), new FormHandled("Button2", "Click", "Button1_Click")], declaration);
        Assert.Equal("Public Class Form1\n\n    Private Sub Button1_Click(sender As Object, e As EventArgs) Handles Button1.Click, Button2.Click\n        \n    End Sub\nEnd Class\n", made);
        Assert.Equal(["Button1_Click"], BasicDesignerCode.Handling(made, "Form1", "void", "object? sender, EventArgs e"));
        Assert.Equal(["Button1_Click"], BasicDesignerCode.Handling(made, "Form1", "void", "object? sender, KeyEventArgs e"));
        Assert.Empty(BasicDesignerCode.Handling(made, "Form1", "void", "object? sender"));
    }

    private static void Forgiving()
    {
        string text = Modern.Replace("Button1.Location = New Point(12, 12)", "me.BUTTON1.Location = new POINT(12, 12)", StringComparison.Ordinal)
            .Replace("\"Go\"", "\"One \" & vbCrLf & ChrW(8220) & \"two\" & ChrW(8221) & Global.Microsoft.VisualBasic.ChrW(9) & ControlChars.Quote", StringComparison.Ordinal);
        FormModel model = Read(text).Model();
        Assert.Equal((12, 12), FormModel.PairOf(model.ValueOf("Button1", "Location")));
        Assert.Equal("One \r\n“two”\t\"", model.ValueOf("Button1", "Text")?.Text);
        Assert.True(BasicDesignerCode.Declares(text, "form1") && BasicDesignerCode.Designed(text) is ["Form1"]);
        Assert.Equal("System.Windows.Forms.Form", BasicDesignerCode.BaseOf(text, "Form1")?.Base);
        string rewritten = model.Code.Value(new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = "One \r\n“two”\t\"" });
        Assert.Equal("\"One \" & vbCrLf & ChrW(8220) & \"two\" & ChrW(8221) & vbTab & \"\"\"\"", rewritten);
    }

    /// <summary>A form as .NET's designer writes one.</summary>
    private static readonly string Modern = DesignedForms.AsWritten("""
        <Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
        Partial Class Form1
            Inherits System.Windows.Forms.Form

            'Required by the Windows Form Designer
            Private components As System.ComponentModel.IContainer

            <System.Diagnostics.DebuggerStepThrough()>
            Private Sub InitializeComponent()
                Button1 = New Button()
                SuspendLayout()
                ' 
                ' Button1
                ' 
                Button1.Anchor = AnchorStyles.Top Or AnchorStyles.Right
                Button1.Location = New Point(12, 12)
                Button1.Name = "Button1"
                Button1.Size = New Size(75, 23)
                Button1.TabIndex = 0
                Button1.Text = "Go"
                Button1.UseVisualStyleBackColor = True
                ' 
                ' Form1
                ' 
                AutoScaleDimensions = New SizeF(7F, 15F)
                AutoScaleMode = AutoScaleMode.Font
                ClientSize = New Size(800, 450)
                Controls.Add(Button1)
                Name = "Form1"
                Text = "Form1"
                ResumeLayout(False)
            End Sub

            Friend WithEvents Button1 As Button
        End Class

        """);

    /// <summary>The same as .NET Framework's designer writes it, with a grid.</summary>
    private static readonly string Older = DesignedForms.AsWritten("""
        <Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()> _
        Partial Class Form1
            Inherits System.Windows.Forms.Form

            Private components As System.ComponentModel.IContainer

            <System.Diagnostics.DebuggerStepThrough()> _
            Private Sub InitializeComponent()
                Me.components = New System.ComponentModel.Container()
                Dim resources As System.ComponentModel.ComponentResourceManager = New System.ComponentModel.ComponentResourceManager(GetType(Form1))
                Me.Button1 = New System.Windows.Forms.Button()
                Me.Grid = New System.Windows.Forms.DataGridView()
                Me.Timer1 = New System.Windows.Forms.Timer(Me.components)
                CType(Me.Grid, System.ComponentModel.ISupportInitialize).BeginInit()
                Me.SuspendLayout()
                '
                'Button1
                '
                Me.Button1.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Bottom) _
                    Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
                Me.Button1.BackColor = System.Drawing.Color.FromArgb(CType(CType(255, Byte), Integer), CType(CType(128, Byte), Integer), CType(CType(0, Byte), Integer))
                Me.Button1.Font = New System.Drawing.Font("Microsoft Sans Serif", 9.75!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(0, Byte))
                Me.Button1.Location = New System.Drawing.Point(12, 12)
                Me.Button1.Name = "Button1"
                Me.Button1.Size = New System.Drawing.Size(75, 23)
                Me.Button1.TabIndex = 0
                Me.Button1.Text = "Go"
                Me.Button1.UseVisualStyleBackColor = True
                '
                'Grid
                '
                Me.Grid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize
                Me.Grid.Location = New System.Drawing.Point(12, 50)
                Me.Grid.Name = "Grid"
                Me.Grid.Size = New System.Drawing.Size(240, 150)
                Me.Grid.TabIndex = 1
                '
                'Form1
                '
                Me.AutoScaleDimensions = New System.Drawing.SizeF(6.0!, 13.0!)
                Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font
                Me.ClientSize = New System.Drawing.Size(284, 262)
                Me.Controls.Add(Me.Grid)
                Me.Controls.Add(Me.Button1)
                Me.Icon = CType(resources.GetObject("$this.Icon"), System.Drawing.Icon)
                Me.Name = "Form1"
                Me.Text = "Form1"
                CType(Me.Grid, System.ComponentModel.ISupportInitialize).EndInit()
                Me.ResumeLayout(False)

            End Sub

            Friend WithEvents Button1 As System.Windows.Forms.Button
            Friend WithEvents Grid As System.Windows.Forms.DataGridView
            Friend WithEvents Timer1 As System.Windows.Forms.Timer
        End Class

        """);

    /// <summary>A form holding nothing, laid out by its designer.</summary>
    private static readonly string Bare = DesignedForms.AsWritten("""
        Partial Class Form1
            Inherits System.Windows.Forms.Form

            Private Sub InitializeComponent()
                SuspendLayout()
                ' 
                ' Form1
                ' 
                ClientSize = New Size(800, 450)
                Name = "Form1"
                ResumeLayout(False)
            End Sub

        End Class

        """);
}
