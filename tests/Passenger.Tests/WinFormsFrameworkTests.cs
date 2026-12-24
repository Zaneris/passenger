using Avalonia;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.WinForms;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Forms of a .NET Framework project (net48, an SDK project) in the designer, which draws them on the modern Windows
/// Forms: its standard controls, a user control of its own, and a library's built for net48 alone: a plain one, a licensed
/// one, one that calls what only .NET Framework has, and one built on a control only it had. What can't load says so in its
/// place and keeps its lines; everything is moved and saved, and the project builds afterwards.</summary>
public sealed class WinFormsFrameworkTests
{
    private static readonly string[] Fields = ["button1", "plate1", "acmeBox1", "acmeSeal1", "acmeDomain1", "acmeGrid1"];

    [AvaloniaFact]
    public void A_net_framework_projects_form_opens_is_edited_and_builds_with_what_cannot_load_said_and_kept()
    {
        string folder = Written();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            void Builds(string when)
            {
                BuildOutcome built = Ui.Await(window.BuildAsync(), $"the .NET Framework solution's build {when}", TimeSpan.FromMinutes(4));
                Assert.True(built.Succeeded, $"The .NET Framework solution did not build {when}: {built.Message.English}\n{string.Join("\n", built.Output)}");
            }
            Builds("as written");
            string file = Path.Combine(folder, "Old", "Form1.Designer.cs");
            window.OpenFile(Path.Combine(folder, "Old", "Form1.cs"));
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is FormDesignPane { Design: { Frame: not null, DrawnFrom: not null } drawn } && drawn.Components.Any(c => c.Field == "acmeGrid1"),
                () => $"the net48 form to be drawn from its build, not \"{(window.EditorArea.ActiveGroup.Side as FormDesignPane)?.Design.Status}\"", TimeSpan.FromMinutes(2));
            FormDesignPane pane = (FormDesignPane)window.EditorArea.ActiveGroup.Side!;
            string Stopped() => string.Join(" | ", pane.Design.Components.Where(c => c.Stopped is not null).Select(c => $"{c.Field}: {c.Stopped!.English}"));
            TestContext.Current.TestOutputHelper?.WriteLine($"{Stopped()}\nNotes: {string.Join(" | ", pane.Design.Notes.Select(n => n.English))}");
            Assert.True(pane.Design.Components.Where(c => c.Stopped is not null).Select(c => c.Field).Order().SequenceEqual(["acmeDomain1", "acmeGrid1"]), $"Not the two controls modern .NET can't load are said not to be drawn, and those alone: {Stopped()}");
            Assert.Equal([DesignerSays.FrameworkOnly("AcmeDomain", "System.Runtime.Remoting.Messaging.CallContext").English, DesignerSays.BuiltOnGone("AcmeGrid", "DataGrid", "DataGridView").English],
                pane.Design.Components.Where(c => c.Stopped is not null).OrderBy(c => c.Field, StringComparer.Ordinal).Select(c => c.Stopped!.English));
            Assert.Empty(pane.Design.Notes);

            Assert.True(ToolWindowServes.Designs.WhyNot(window.Session.Holds) is null, $"The Toolbox and Properties say the net48 project's folder holds nothing to design: it holds {window.Session.Holds}");
            Assert.All(window.Session.Projects, p => Assert.Equal(p.OutputType == "WinExe" ? ProjectKind.WindowsForms : ProjectKind.Library, ProjectKinds.Of(p)));

            // What .NET Framework's Windows Forms lacks is not offered, as its code would not compile with it.
            pane.Choose("button1");
            window.ShowToolWindow(ToolWindowIds.Properties);
            pane.Design.Inspect("button1");
            Ui.WaitFor(() => pane.Design.Inspected == "button1" && pane.Design.Properties.Any(p => p.Name == "Text"), "button1's properties to be listed");
            Assert.DoesNotContain(pane.Design.Properties, p => p.Name is "DataContext" or "Command" or "CommandParameter");

            string before = File.ReadAllText(file).ReplaceLineEndings("\n");
            string moved = before;
            for (int i = 0; i < Fields.Length; i++)
            {
                pane.Choose(Fields[i]);
                pane.Focus();
                Ui.Settle();
                Ui.Press(window, "RIGHT");
                moved = moved.Replace($"this.{Fields[i]}.Location = new System.Drawing.Point(12, {12 + (i * 40)});", $"this.{Fields[i]}.Location = new System.Drawing.Point(13, {12 + (i * 40)});", StringComparison.Ordinal);
                Ui.WaitFor(() => File.ReadAllText(file).ReplaceLineEndings("\n") == moved, () => $"{Fields[i]} to be moved a unit and nothing else written, where the status bar says {window.Status}:\n{File.ReadAllText(file)}");
            }
            // Pasted on its own form, which .NET Framework's designer scales from 6 by 13.
            pane.Choose("button1");
            pane.Focus();
            Ui.Settle();
            Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
            pane.Choose(string.Empty);
            Ui.Press(window, Ui.Shortcut(EditorActions.Paste));
            Ui.WaitFor(() => File.ReadAllText(file).Contains("private System.Windows.Forms.Button button2;", StringComparison.Ordinal), () => $"button1 to be pasted, where the status bar says {window.Status}");
            Assert.Contains("this.button2.Size = new System.Drawing.Size(100, 30);", File.ReadAllText(file), StringComparison.Ordinal);
            foreach (string kept in (string[])["this.acmeDomain1.Level = 3;", "this.acmeGrid1.Level = 4;", "private Acme48.AcmeGrid acmeGrid1;"])
            {
                Assert.Contains(kept, File.ReadAllText(file), StringComparison.Ordinal);
            }
            Builds("once its form is edited");
        }
        finally
        {
            window.Close();
        }
    }

    private static string Written()
    {
        string folder = PathNames.Canonical(TestFolders.Create("netfx-forms-"));
        static string Project(string kind, string more) => "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n"
            + $"    <OutputType>{kind}</OutputType>\n    <UseWindowsForms>true</UseWindowsForms>\n  </PropertyGroup>\n{more}</Project>\n";
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Acme48/Acme48.csproj\" />\n  <Project Path=\"Old/Old.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Acme48/Acme48.csproj", Project("Library", string.Empty));
        TestFolders.Write(folder, "Acme48/Controls.cs", """
            using System;
            using System.ComponentModel;
            using System.Drawing;
            using System.Windows.Forms;

            namespace Acme48
            {
                public class AcmeBox : Control
                {
                    [DefaultValue(0)]
                    public int Level { get; set; }

                    protected override void OnPaint(PaintEventArgs e) => e.Graphics.FillRectangle(Brushes.SteelBlue, ClientRectangle);
                }

                public class AcmeDomain : AcmeBox
                {
                    public AcmeDomain() => System.Runtime.Remoting.Messaging.CallContext.SetData("acme", 1);
                }

                public class AcmeGrid : DataGrid
                {
                    [DefaultValue(0)]
                    public int Level { get; set; }
                }

                [LicenseProvider(typeof(AcmeLicenses))]
                public class AcmeSeal : AcmeBox
                {
                    public AcmeSeal() => LicenseManager.Validate(typeof(AcmeSeal), this);
                }

                public class AcmeLicenses : LicenseProvider
                {
                    public override License GetLicense(LicenseContext context, Type type, object instance, bool allowExceptions) =>
                        context.UsageMode == LicenseUsageMode.Designtime ? new Granted() : throw new LicenseException(type, instance, "No licence");

                    private sealed class Granted : License
                    {
                        public override string LicenseKey => "acme";

                        public override void Dispose()
                        {
                        }
                    }
                }
            }
            """);
        TestFolders.Write(folder, "Old/Old.csproj", Project("WinExe", "  <ItemGroup>\n    <ProjectReference Include=\"../Acme48/Acme48.csproj\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Old/Program.cs", "using System;\nusing System.Windows.Forms;\n\nnamespace Old\n{\n    internal static class Program\n    {\n        [STAThread]\n        private static void Main() => Application.Run(new Form1());\n    }\n}\n");
        TestFolders.Write(folder, "Old/Plate.cs", "using System.Windows.Forms;\n\nnamespace Old\n{\n    public class Plate : UserControl\n    {\n        public Plate() => Controls.Add(new Label { Text = \"Plate\", Dock = DockStyle.Fill });\n    }\n}\n");
        TestFolders.Write(folder, "Old/Form1.cs", "using System.Windows.Forms;\n\nnamespace Old\n{\n    public partial class Form1 : Form\n    {\n        public Form1()\n        {\n            InitializeComponent();\n        }\n    }\n}\n");
        string[] types = ["System.Windows.Forms.Button", "Old.Plate", "Acme48.AcmeBox", "Acme48.AcmeSeal", "Acme48.AcmeDomain", "Acme48.AcmeGrid"];
        Dictionary<string, string> more = new() { ["acmeDomain1"] = "            this.acmeDomain1.Level = 3;\n", ["acmeGrid1"] = "            this.acmeGrid1.Level = 4;\n", ["button1"] = "            this.button1.Text = \"button1\";\n" };
        TestFolders.Write(folder, "Old/Form1.Designer.cs", "namespace Old\n{\n    partial class Form1\n    {\n        private System.ComponentModel.IContainer components = null;\n\n        #region Windows Form Designer generated code\n\n        private void InitializeComponent()\n        {\n"
            + string.Concat(Fields.Zip(types).Select(f => $"            this.{f.First} = new {f.Second}();\n")) + "            this.SuspendLayout();\n"
            + string.Concat(Fields.Select((f, i) => $"            // \n            // {f}\n            // \n{(f == "button1" ? string.Empty : more.GetValueOrDefault(f))}            this.{f}.Location = new System.Drawing.Point(12, {12 + (i * 40)});\n"
                + $"            this.{f}.Name = \"{f}\";\n            this.{f}.Size = new System.Drawing.Size(100, 30);\n            this.{f}.TabIndex = {i};\n{(f == "button1" ? more[f] : string.Empty)}"))
            + "            // \n            // Form1\n            // \n            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);\n            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;\n"
            + "            this.ClientSize = new System.Drawing.Size(284, 261);\n" + string.Concat(Fields.Select(f => $"            this.Controls.Add(this.{f});\n"))
            + "            this.Name = \"Form1\";\n            this.Text = \"Form1\";\n            this.ResumeLayout(false);\n\n        }\n\n        #endregion\n\n"
            + string.Concat(Fields.Zip(types).Select(f => $"        private {f.Second} {f.First};\n")) + "    }\n}\n");
        return folder;
    }
}
