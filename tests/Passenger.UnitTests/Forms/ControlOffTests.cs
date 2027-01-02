using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;
using Passenger.WindowsForms.Analyzers;
using Passenger.WindowsForms.Fixes;

namespace Passenger.UnitTests.Forms;

/// <summary>A button whose handler works on Windows alone is turned off elsewhere, in the form's constructor, its events given to their methods in the designer's own file.</summary>
public sealed class ControlOffTests
{
    private const string Control = "Control", Once = "locks.Click += locks_Click;";

    private static readonly string Form = """
        using System;
        using System.Runtime.InteropServices;

        public partial class Form1 : System.Windows.Forms.Control
        {
            [DllImport("user32.dll")] static extern bool PassengerAnswersNoSuchFunction(bool on);

            public Form1()
            {
                InitializeComponent();
                Other();
            }

            private void Other()
            {
            }

            private void locks_Click(object sender, EventArgs e)
            {
                PassengerAnswersNoSuchFunction(true);
            }
        }
        """.ReplaceLineEndings("\n");

    private static readonly string Changed = """
        using System;
        using System.Runtime.InteropServices;

        public partial class Form1 : System.Windows.Forms.Control
        {
            [DllImport("user32.dll")] static extern bool PassengerAnswersNoSuchFunction(bool on);

            public Form1()
            {
                InitializeComponent();
                if (!OperatingSystem.IsWindows())
                {
                    locks.Enabled = false;
                }

                Other();
            }

            private void Other()
            {
            }

            [System.Runtime.Versioning.SupportedOSPlatform("windows")]
            private void locks_Click(object sender, EventArgs e)
            {
                PassengerAnswersNoSuchFunction(true);
            }
        }
        """.ReplaceLineEndings("\n");

    /// <summary>In Visual Basic a method names what it handles itself, and a form has the constructor its compiler makes until one is written.</summary>
    private const string InBasic = """
        Imports System

        Public Partial Class Form1
            Inherits System.Windows.Forms.Control

            Declare Auto Function PassengerAnswersNoSuchFunction Lib "user32" (ByVal flag As Boolean) As Boolean

            Private Sub locks_Click(sender As Object, e As EventArgs) Handles locks.Click
                PassengerAnswersNoSuchFunction(True)
            End Sub
        End Class
        """, Constructor = "    Public Sub New()\n        InitializeComponent()\n    End Sub\n\n";

    [Fact]
    public Task A_button_of_visual_basics_can_be_off_elsewhere_with_a_constructor_or_without() => Cases.EachAsync<(string What, string Form, bool IsOffered)>([
        ("a form that has a constructor", InBasic.ReplaceLineEndings("\n").Replace("    Private Sub", Constructor + "    Private Sub", StringComparison.Ordinal), true),
        ("a form that has none", InBasic.ReplaceLineEndings("\n"), true),
        ("a method that handles two buttons", InBasic.ReplaceLineEndings("\n").Replace("Handles locks.Click", "Handles locks.Click, other.Click", StringComparison.Ordinal), false),
        ("one of a thing that can't be off", InBasic.ReplaceLineEndings("\n").Replace("Handles locks.Click", "Handles timer.Tick", StringComparison.Ordinal), false),
    ], async row =>
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Document form = WindowsFixesTests.Added(workspace, row.Form, isCSharp: false);
        form = form.Project.AddDocument("App.Designer.vb", SourceText.From("""
            Imports System
            Partial Class Form1
                Friend WithEvents locks As New System.Windows.Forms.Button()
                Friend WithEvents other As New System.Windows.Forms.Button()
                Friend WithEvents timer As New System.Windows.Forms.Ticker()
                Private Sub InitializeComponent()
                End Sub
            End Class
            Namespace System.Windows.Forms
                Public Class Control
                    Public Property Enabled As Boolean
                    Public Event Click As EventHandler
                End Class
                Public Class Button
                    Inherits Control
                End Class
                Public Class Ticker
                    Public Event Tick As EventHandler
                End Class
            End Namespace
            """)).Project.GetDocument(form.Id)!;
        CodeAction? off = await OfferedAsync(form);
        Assert.Equal(row.IsOffered, off is not null);
        if (off is not null)
        {
            Document after = await AfterAsync(off, form);
            string text = (await after.GetTextAsync(TestContext.Current.CancellationToken)).ToString().ReplaceLineEndings("\n");
            // Its formatter stands a block apart by an empty line.
            int from = text.IndexOf("Public Sub New", StringComparison.Ordinal);
            Assert.Equal("Public Sub New()\n        InitializeComponent()\n        If Not OperatingSystem.IsWindows() Then\n            locks.Enabled = False\n        End If\n    ", text[from..text.IndexOf("End Sub", from, StringComparison.Ordinal)].Replace("\n\n", "\n", StringComparison.Ordinal));
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, @"Sub New\(\)"));
        }
    }, row => row.What);

    private static async Task<CodeAction?> OfferedAsync(Document form)
    {
        Diagnostic told = Assert.Single(await WindowsFixesTests.ToldAsync(form, new WindowsCalls()));
        List<CodeAction> offered = [];
        await new OnlyOnWindows().RegisterCodeFixesAsync(new CodeFixContext(form, told, (action, _) => offered.Add(action), TestContext.Current.CancellationToken));
        return offered.SingleOrDefault(action => action.EquivalenceKey == Control);
    }

    /// <summary>The form as a change leaves it, of which nothing is told any more.</summary>
    private static async Task<Document> AfterAsync(CodeAction off, Document form, string control = "locks")
    {
        Assert.Contains(control, off.Title, StringComparison.Ordinal);
        ApplyChangesOperation change = Assert.IsType<ApplyChangesOperation>(Assert.Single(await off.GetOperationsAsync(TestContext.Current.CancellationToken)));
        Document after = change.ChangedSolution.GetDocument(form.Id)!;
        Assert.Empty(await WindowsFixesTests.ToldAsync(after, new WindowsCalls()));
        return after;
    }

    private static readonly (string What, string Given, string Form, bool IsOffered)[] Rows =
    [
        ("one button's", Once, Form, true),
        ("a button's that the designer has off until the program needs it", "locks.Enabled = false; " + Once, Form, true),
        ("a timer's", "clock.Tick += locks_Click;", Form, true),
        ("two buttons'", Once + " other.Click += locks_Click;", Form, false),
        ("a button's, and called besides", Once, Form.Replace("Other();\n", "locks_Click(this, EventArgs.Empty);\n", StringComparison.Ordinal), false),
        ("one of a thing that can't be off", "timer.Tick += locks_Click;", Form, false),
        ("nobody's", string.Empty, Form, false),
        ("a button's of a form made by one expression", Once, Form.Replace("public Form1()\n    {\n        InitializeComponent();\n        Other();\n    }", "public Form1() => InitializeComponent();", StringComparison.Ordinal), false),
    ];

    [Fact]
    public Task A_button_whose_handler_works_on_Windows_alone_can_be_off_elsewhere() => Cases.EachAsync(Rows, async row =>
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Document form = WindowsFixesTests.Added(workspace, row.Form, isCSharp: true);
        form = form.Project.AddDocument("App.Designer.cs", SourceText.From($$"""
            partial class Form1
            {
                private System.Windows.Forms.Button locks = new(), other = new();
                private System.Windows.Forms.Ticker timer = new();
                private System.Windows.Forms.Timer clock = new();
                private void InitializeComponent() { {{row.Given}} }
            }
            namespace System.Windows.Forms
            {
                public class Control { public bool Enabled { get; set; } public event System.EventHandler? Click; }
                public class Button : Control { }
                public class Ticker { public event System.EventHandler? Tick; }
                public class Timer { public bool Enabled { get; set; } public event System.EventHandler? Tick; }
            }
            """)).Project.GetDocument(form.Id)!;
        CodeAction? off = await OfferedAsync(form);
        Assert.Equal(row.IsOffered, off is not null);
        if (off is not null)
        {
            string control = row.Given.StartsWith("clock", StringComparison.Ordinal) ? "clock" : "locks";
            Assert.Equal(Changed.Replace("locks.Enabled", $"{control}.Enabled", StringComparison.Ordinal), (await (await AfterAsync(off, form, control)).GetTextAsync(TestContext.Current.CancellationToken)).ToString().ReplaceLineEndings("\n"));
        }
    }, row => row.What);
}
