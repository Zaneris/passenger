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
                locks.Enabled = OperatingSystem.IsWindows();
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

    private static readonly (string What, string Given, string Form, bool IsOffered)[] Rows =
    [
        ("one button's", Once, Form, true),
        ("two buttons'", Once + " other.Click += locks_Click;", Form, false),
        ("a button's, and called besides", Once, Form.Replace("Other();\n", "locks_Click(this, EventArgs.Empty);\n", StringComparison.Ordinal), false),
        ("one of a thing that can't be off", "timer.Tick += locks_Click;", Form, false),
        ("nobody's", string.Empty, Form, false),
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
                private void InitializeComponent() { {{row.Given}} }
            }
            namespace System.Windows.Forms
            {
                public class Control { public bool Enabled { get; set; } public event System.EventHandler? Click; }
                public class Button : Control { }
                public class Ticker { public event System.EventHandler? Tick; }
            }
            """)).Project.GetDocument(form.Id)!;
        Diagnostic told = Assert.Single(await WindowsFixesTests.ToldAsync(form, new WindowsCalls()));
        List<CodeAction> offered = [];
        await new OnlyOnWindows().RegisterCodeFixesAsync(new CodeFixContext(form, told, (action, _) => offered.Add(action), TestContext.Current.CancellationToken));
        CodeAction? off = offered.SingleOrDefault(action => action.EquivalenceKey == Control);
        Assert.Equal(row.IsOffered, off is not null);
        if (off is not null)
        {
            Assert.Contains("locks", off.Title, StringComparison.Ordinal);
            ApplyChangesOperation change = Assert.IsType<ApplyChangesOperation>(Assert.Single(await off.GetOperationsAsync(TestContext.Current.CancellationToken)));
            Document after = change.ChangedSolution.GetDocument(form.Id)!;
            Assert.Equal(Changed, (await after.GetTextAsync(TestContext.Current.CancellationToken)).ToString().ReplaceLineEndings("\n"));
            Assert.Empty(await WindowsFixesTests.ToldAsync(after, new WindowsCalls()));
        }
    }, row => row.What);
}
