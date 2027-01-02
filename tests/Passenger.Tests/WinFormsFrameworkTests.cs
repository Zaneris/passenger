using System.Xml.Linq;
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

    /// <summary>A form of a project from before the SDK's format, with a control of its own and a library's licensed one, which its
    /// licenses.licx names: both are drawn and moved on every system, though only Windows makes the licences and so finishes
    /// the program; a component added brings the form's .resx, which joins the project's list under the form.</summary>
    [AvaloniaFact]
    public void An_older_projects_form_with_a_licensed_control_is_designed_on_every_system_and_runs_licensed_on_windows()
    {
        string folder = Older();
        string file = Path.Combine(folder, "Old", "Form1.Designer.cs"), project = Path.Combine(folder, "Old", "Old.csproj");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Builds("as written");
            window.OpenFile(Path.Combine(folder, "Old", "Form1.cs"));
            FormDesignPane pane = WinFormsDesignerTests.Drawn(window);
            Ui.WaitFor(() => pane.Design.DrawnFrom is not null, () => $"the form drawn from what its build made, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(2));
            Assert.True(pane.Design.Components.All(c => c.Stopped is null) && pane.Design.Notes.Count == 0,
                $"Not every control is drawn: {string.Join(" | ", pane.Design.Components.Where(c => c.Stopped is not null).Select(c => $"{c.Field}: {c.Stopped!.English}").Concat(pane.Design.Notes.Select(n => n.English)))}");

            string moved = File.ReadAllText(file).ReplaceLineEndings("\n");
            foreach ((string field, int y) in new[] { ("plate1", 52), ("acmeSeal1", 92) })
            {
                pane.Choose(field);
                pane.Focus();
                Ui.Settle();
                Ui.Press(window, "RIGHT");
                moved = moved.Replace($"this.{field}.Location = new System.Drawing.Point(12, {y});", $"this.{field}.Location = new System.Drawing.Point(13, {y});", StringComparison.Ordinal);
                Ui.WaitFor(() => File.ReadAllText(file).ReplaceLineEndings("\n") == moved, () => $"{field} to be moved a unit and nothing else written, where the status bar says {window.Status}:\n{File.ReadAllText(file)}");
            }

            WinFormsDesignerTests.AddFromToolbox(window, "Timer");
            Ui.WaitFor(() => File.ReadAllText(file).Contains("private System.Windows.Forms.Timer timer1;", StringComparison.Ordinal) && File.Exists(Path.Combine(folder, "Old", "Form1.resx")),
                () => $"the timer added with its place in the form's .resx, where the status bar says {window.Status}");
            Ui.WaitFor(() => Item("Form1.resx") is not null, () => $"the .resx in the project's list:\n{File.ReadAllText(project)}");
            Assert.Equal((MSBuildNames.EmbeddedResource, "Form1.cs"), (Item("Form1.resx")!.Name.LocalName, Item("Form1.resx")!.Elements().Concat<object>(Item("Form1.resx")!.Attributes())
                .Select(under => under switch { XElement { Name.LocalName: MSBuildNames.DependentUpon } element => element.Value, XAttribute { Name.LocalName: MSBuildNames.DependentUpon } attribute => attribute.Value, _ => null }).OfType<string>().FirstOrDefault()));

            // A licensed control added brings its line, without which the program would have no licence for it.
            string licences = Path.Combine(folder, "Old", "Properties", "licenses.licx"), before = File.ReadAllText(licences);
            pane.Choose(string.Empty);
            WinFormsDesignerTests.AddFromToolbox(window, "Stamp");
            Ui.WaitFor(() => File.ReadAllText(file).Contains("private Seals.Stamp stamp1;", StringComparison.Ordinal), () => $"the licensed control added, where the status bar says {window.Status}:\n{File.ReadAllText(file)}");
            Ui.WaitFor(() => File.ReadAllText(licences) == before + "Seals.Stamp, Seals, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null\n", () => $"its line among the licences:\n{File.ReadAllText(licences)}");

            // So does one pasted, as from a form of another project, whose licences are not this one's.
            pane.Choose("stamp1");
            pane.Focus();
            Ui.Settle();
            Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
            string added = File.ReadAllText(licences);
            File.WriteAllText(licences, before);
            pane.Choose(string.Empty);
            Ui.Press(window, Ui.Shortcut(EditorActions.Paste));
            Ui.WaitFor(() => File.ReadAllText(file).Contains("private Seals.Stamp stamp2;", StringComparison.Ordinal) && File.ReadAllText(licences) == added,
                () => $"the licensed control pasted with its line, where the status bar says {window.Status}:\n{File.ReadAllText(licences)}");

            Builds("once its form is edited");
            if (OperatingSystem.IsWindows())
            {
                ChildResult ran = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.Command(Path.Combine(folder, "Old", "bin", "Debug", "Old.exe"), ["say"]), limit: Restore.Limit), "the edited program to run");
                Assert.Equal((0, "5 acme"), (ran.ExitCode, ran.Output.Trim()));
            }
        }
        finally
        {
            window.Close();
        }

        XElement? Item(string include) => XDocument.Load(project).Descendants().FirstOrDefault(e => (string?)e.Attribute("Include") == include);

        // Off Windows the licences are what the build lacks, and that alone.
        void Builds(string when)
        {
            BuildOutcome built = Ui.Await(window.BuildAsync(), $"the older solution's build {when}", TimeSpan.FromMinutes(4));
            string[] errors = [.. built.Problems.Where(p => p.Severity == ProblemSeverity.Error).Select(p => $"{p.Code}")];
            Assert.True(OperatingSystem.IsWindows() ? built.Succeeded : errors is ["PNF0005"], $"The older solution's build {when} ended otherwise: {string.Join("\n", built.Output)}");
            Assert.Equal(OperatingSystem.IsWindows(), File.Exists(Path.Combine(folder, "Old", "bin", "Debug", "Old.exe")));
        }
    }

    /// <summary>The same of projects in the SDK's format, whose licences too only Windows makes: every control is drawn everywhere.</summary>
    [AvaloniaFact]
    public void A_net_framework_project_of_the_sdk_with_licences_has_every_control_drawn_on_every_system()
    {
        string folder = Older();
        TestFolders.Write(folder, "Seals/Seals.csproj", Project("Library", string.Empty));
        TestFolders.Write(folder, "Old/Old.csproj", Project("WinExe", "  <ItemGroup>\n    <EmbeddedResource Include=\"Properties\\licenses.licx\" />\n    <ProjectReference Include=\"../Seals/Seals.csproj\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Old/Properties/licenses.licx", "Seals.Seal, Seals, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the solution's build", TimeSpan.FromMinutes(4));
            Assert.True(OperatingSystem.IsWindows() ? built.Succeeded : built.Problems.Where(p => p.Severity == ProblemSeverity.Error).Select(p => $"{p.Code}").SequenceEqual(["PNF0005"]),
                $"The solution's build ended otherwise: {string.Join("\n", built.Output)}");
            window.OpenFile(Path.Combine(folder, "Old", "Form1.cs"));
            FormDesignPane pane = WinFormsDesignerTests.Drawn(window);
            Ui.WaitFor(() => pane.Design.DrawnFrom is not null, () => $"the form drawn from what its build made, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(2));
            Assert.Empty(pane.Design.Components.Where(c => c.Stopped is not null).Select(c => $"{c.Field}: {c.Stopped!.English}"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A control of a library checked in beside its licence, which the project references by the library's file: the build copies the library
    /// alone, and the control is drawn all the same.</summary>
    [AvaloniaFact]
    public void A_control_licensed_by_the_file_beside_its_library_is_drawn()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-licensed-")), made = PathNames.Canonical(TestFolders.Create("old-vendor-"));
        string vendor = TestFolders.Write(made, "Vendor/Vendor.csproj", Project("Library", string.Empty));
        TestFolders.Write(made, "Vendor/Gauge.cs", "using System.ComponentModel;\nusing System.Windows.Forms;\n\nnamespace Vendor\n{\n    [LicenseProvider(typeof(LicFileLicenseProvider))]\n    public class Gauge : Control\n    {\n"
            + "        public Gauge()\n        {\n            LicenseManager.Validate(typeof(Gauge), this);\n        }\n    }\n}\n");
        ChildResult library = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", vendor], made), limit: Restore.Limit), "the vendor's library");
        Assert.True(library.Succeeded, library.Output);
        TestFolders.Write(folder, "lib/Vendor.Gauge.lic", "Vendor.Gauge is a licensed component.\n");
        File.Copy(Path.Combine(made, "Vendor", "bin", "Debug", "net48", "Vendor.dll"), Path.Combine(folder, "lib", "Vendor.dll"));
        TestFolders.Write(folder, "App/App.csproj", Project("Library", "  <ItemGroup>\n    <Reference Include=\"Vendor\"><HintPath>..\\lib\\Vendor.dll</HintPath></Reference>\n  </ItemGroup>\n"));
        string form = TestFolders.Write(folder, "App/Form1.cs", "namespace App\n{\n    public partial class Form1 : System.Windows.Forms.Form\n    {\n        public Form1()\n        {\n            InitializeComponent();\n        }\n    }\n}\n");
        TestFolders.Write(folder, "App/Form1.Designer.cs", "namespace App\n{\n    partial class Form1\n    {\n        private void InitializeComponent()\n        {\n            this.gauge1 = new Vendor.Gauge();\n            this.SuspendLayout();\n"
            + "            this.gauge1.Location = new System.Drawing.Point(12, 12);\n            this.gauge1.Name = \"gauge1\";\n            this.gauge1.Size = new System.Drawing.Size(80, 20);\n            this.ClientSize = new System.Drawing.Size(200, 100);\n"
            + "            this.Controls.Add(this.gauge1);\n            this.Name = \"Form1\";\n            this.ResumeLayout(false);\n        }\n\n        private Vendor.Gauge gauge1;\n    }\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the form's build", TimeSpan.FromMinutes(4));
            Assert.True(built.Succeeded, string.Join("\n", built.Output));
            Assert.Empty(Directory.EnumerateFiles(Path.Combine(folder, "App", "bin"), "*.lic", SearchOption.AllDirectories));
            window.OpenFile(form);
            FormDesignPane pane = WinFormsDesignerTests.Drawn(window);
            Ui.WaitFor(() => pane.Design.DrawnFrom is not null, () => $"the form drawn from what its build made, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(2));
            Assert.Contains(pane.Design.Components, c => c.Field == "gauge1");
            Assert.Empty(pane.Design.Components.Where(c => c.Stopped is not null).Select(c => $"{c.Field}: {c.Stopped!.English}"));
        }
        finally
        {
            window.Close();
        }
    }

    private static string Project(string kind, string more) => "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n"
        + $"    <OutputType>{kind}</OutputType>\n    <UseWindowsForms>true</UseWindowsForms>\n  </PropertyGroup>\n{more}</Project>\n";

    /// <summary>A solution of two projects of the older format: a library's licensed control, and a form with it, a control of the
    /// project's own and a button, whose program says how many controls it has and the licence its seal was given.</summary>
    private static string Older()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-designed-"));
        TestFolders.Write(folder, "Old.slnx", "<Solution>\n  <Project Path=\"Seals/Seals.csproj\" />\n  <Project Path=\"Old/Old.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Seals/Seals.csproj", OldFrameworkProjectsTests.Project("Seals", "Library", ["System", "System.Drawing", "System.Windows.Forms"], "<Compile Include=\"Seal.cs\" />"));
        TestFolders.Write(folder, "Seals/Seal.cs", """
            using System;
            using System.ComponentModel;
            using System.Windows.Forms;

            namespace Seals
            {
                [LicenseProvider(typeof(SealLicenses))]
                public class Seal : Control
                {
                    public readonly License Held;

                    public Seal()
                    {
                        Held = LicenseManager.Validate(typeof(Seal), this);
                    }
                }

                [LicenseProvider(typeof(SealLicenses))]
                public class Stamp : Control
                {
                    public Stamp()
                    {
                        LicenseManager.Validate(typeof(Stamp), this);
                    }
                }

                public class SealLicenses : LicenseProvider
                {
                    public override License GetLicense(LicenseContext context, Type type, object instance, bool allowExceptions)
                    {
                        if (context.UsageMode == LicenseUsageMode.Designtime)
                        {
                            context.SetSavedLicenseKey(type, "acme");
                            return new Granted("designed");
                        }
                        if (context.GetSavedLicenseKey(type, null) is string key)
                        {
                            return new Granted(key);
                        }
                        throw new LicenseException(type, instance, "No licence");
                    }

                    private sealed class Granted : License
                    {
                        private readonly string key;

                        public Granted(string key)
                        {
                            this.key = key;
                        }

                        public override string LicenseKey { get { return key; } }

                        public override void Dispose()
                        {
                        }
                    }
                }
            }
            """);
        TestFolders.Write(folder, "Old/Old.csproj", OldFrameworkProjectsTests.Project("Old", "WinExe", ["System", "System.Drawing", "System.Windows.Forms"],
            "<Compile Include=\"Form1.cs\"><SubType>Form</SubType></Compile>", "<Compile Include=\"Form1.Designer.cs\"><DependentUpon>Form1.cs</DependentUpon></Compile>",
            "<Compile Include=\"Plate.cs\"><SubType>UserControl</SubType></Compile>", "<Compile Include=\"Program.cs\" />", "<EmbeddedResource Include=\"Properties\\licenses.licx\" />",
            "<ProjectReference Include=\"..\\Seals\\Seals.csproj\"><Name>Seals</Name></ProjectReference>"));
        TestFolders.Write(folder, "Old/Properties/licenses.licx", "Seals.Seal, Seals, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null\n");
        TestFolders.Write(folder, "Old/Program.cs", "using System;\nusing System.Windows.Forms;\n\nnamespace Old\n{\n    internal static class Program\n    {\n        [STAThread]\n        private static void Main()\n        {\n"
            + "            using (Form1 form = new Form1())\n            {\n                Console.Write(form.Controls.Count + \" \" + form.Seal);\n            }\n        }\n    }\n}\n");
        TestFolders.Write(folder, "Old/Plate.cs", "using System.Windows.Forms;\n\nnamespace Old\n{\n    public class Plate : UserControl\n    {\n        public Plate()\n        {\n            Controls.Add(new Label { Text = \"Plate\", Dock = DockStyle.Fill });\n        }\n    }\n}\n");
        TestFolders.Write(folder, "Old/Form1.cs", "using System.Windows.Forms;\n\nnamespace Old\n{\n    public partial class Form1 : Form\n    {\n        public Form1()\n        {\n            InitializeComponent();\n        }\n\n        internal string Seal { get { return acmeSeal1.Held.LicenseKey; } }\n    }\n}\n");
        TestFolders.Write(folder, "Old/Form1.Designer.cs", Designed(["button1", "plate1", "acmeSeal1"], ["System.Windows.Forms.Button", "Old.Plate", "Seals.Seal"]));
        return folder;
    }

    private static string Written()
    {
        string folder = PathNames.Canonical(TestFolders.Create("netfx-forms-"));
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
        TestFolders.Write(folder, "Old/Form1.Designer.cs", Designed(Fields, ["System.Windows.Forms.Button", "Old.Plate", "Acme48.AcmeBox", "Acme48.AcmeSeal", "Acme48.AcmeDomain", "Acme48.AcmeGrid"]));
        return folder;
    }

    /// <summary>A form's code as .NET Framework's designer writes it, of a component of each type under the last.</summary>
    private static string Designed(string[] fields, string[] types)
    {
        Dictionary<string, string> more = new() { ["acmeDomain1"] = "            this.acmeDomain1.Level = 3;\n", ["acmeGrid1"] = "            this.acmeGrid1.Level = 4;\n", ["button1"] = "            this.button1.Text = \"button1\";\n" };
        return "namespace Old\n{\n    partial class Form1\n    {\n        private System.ComponentModel.IContainer components = null;\n\n        #region Windows Form Designer generated code\n\n        private void InitializeComponent()\n        {\n"
            + string.Concat(fields.Zip(types).Select(f => $"            this.{f.First} = new {f.Second}();\n")) + "            this.SuspendLayout();\n"
            + string.Concat(fields.Select((f, i) => $"            // \n            // {f}\n            // \n{(f == "button1" ? string.Empty : more.GetValueOrDefault(f))}            this.{f}.Location = new System.Drawing.Point(12, {12 + (i * 40)});\n"
                + $"            this.{f}.Name = \"{f}\";\n            this.{f}.Size = new System.Drawing.Size(100, 30);\n            this.{f}.TabIndex = {i};\n{(f == "button1" ? more[f] : string.Empty)}"))
            + "            // \n            // Form1\n            // \n            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);\n            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;\n"
            + "            this.ClientSize = new System.Drawing.Size(284, 261);\n" + string.Concat(fields.Select(f => $"            this.Controls.Add(this.{f});\n"))
            + "            this.Name = \"Form1\";\n            this.Text = \"Form1\";\n            this.ResumeLayout(false);\n\n        }\n\n        #endregion\n\n"
            + string.Concat(fields.Zip(types).Select(f => $"        private {f.Second} {f.First};\n")) + "    }\n}\n";
    }
}
