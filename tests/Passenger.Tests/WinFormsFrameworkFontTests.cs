using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.WinForms;
using Passenger.Core;
using Passenger.TestTables;

namespace Passenger.Tests;

/// <summary>Forms of a .NET Framework project drawn in the default font their app has, Microsoft Sans Serif 8.25 by which Visual Studio scales them from 6 by 13, and so at their app's sizes, on every system:
/// whatever a form scales by, opening it writes nothing, and an edit no more than it changes (#4361).</summary>
public sealed class WinFormsFrameworkFontTests
{
    private const string Font = "            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);\n            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;\n";

    /// <summary>Windows Forms as .NET Framework's Visual Studio names it in a localizable form's .resx.</summary>
    private const string Frameworks = "System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";

    /// <summary>Each form with what it scales by and the font it sets.</summary>
    private static readonly (string Form, string Scales, string Held)[] Forms =
    [
        ("Plain", Font, "System.Windows.Forms.Button"),
        ("Faced", "            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 16F);\n            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;\n            this.Font = new System.Drawing.Font(\"Tahoma\", 9.75F);\n",
            "System.Windows.Forms.Button"),
        ("Dotted", "            this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);\n            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;\n", "System.Windows.Forms.Button"),
        ("Fixed", "            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.None;\n", "System.Windows.Forms.Button"),
        ("Holding", Font, "Old.Plate"),
    ];

    [AvaloniaFact]
    public void A_net_framework_projects_forms_are_drawn_at_their_apps_sizes_and_written_as_they_were()
    {
        using IDisposable hang = Limits.BeginHang();
        string folder = Written();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the .NET Framework project's build", TimeSpan.FromMinutes(4));
            Assert.True(built.Succeeded, string.Join("\n", built.Output));
            Cases.Each(Forms, each => Moves(window, folder, each.Form), each => each.Form);
            SpokenMoves(window, folder);
            Adds(window, folder);
        }
        finally
        {
            window.Close();
        }
        // Opened again in another window, each is drawn as it was left and nothing more is written.
        string left = All(folder);
        MainWindow again = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            foreach (string form in Forms.Select(f => f.Form).Append("Spoken"))
            {
                Sized(Shown(again, folder, form), form, 12);
            }
            Assert.Equal(left, All(folder));
        }
        finally
        {
            again.Close();
        }
    }

    /// <summary>A form drawn at the sizes its code says, its control moved a unit and back: that place alone is written, and then the file is what it was.</summary>
    private static void Moves(MainWindow window, string folder, string form)
    {
        string file = Path.Combine(folder, "Old", $"{form}.Designer.cs"), was = File.ReadAllText(file);
        FormDesignPane pane = Shown(window, folder, form);
        Sized(pane, form, 12);
        Assert.Equal(was, File.ReadAllText(file));
        Step("RIGHT", was.Replace("this.held1.Location = new System.Drawing.Point(12, 20);", "this.held1.Location = new System.Drawing.Point(13, 20);", StringComparison.Ordinal));
        Step("LEFT", was);

        void Step(string key, string written)
        {
            pane.Choose("held1");
            pane.Focus();
            Ui.Settle();
            Ui.Press(window, key);
            Ui.WaitFor(() => File.ReadAllText(file) == written, () => $"{form}'s control moved a unit and nothing else written, where the status bar says {window.Status}:\n{File.ReadAllText(file)}");
        }
    }

    /// <summary>The same of a form whose values its .resx keeps, where its place is written.</summary>
    private static void SpokenMoves(MainWindow window, string folder)
    {
        string file = Path.Combine(folder, "Old", "Spoken.Designer.cs"), values = Path.Combine(folder, "Old", "Spoken.resx"), was = File.ReadAllText(file), kept = File.ReadAllText(values);
        FormDesignPane pane = Shown(window, folder, "Spoken");
        Sized(pane, "Spoken", 12);
        Assert.Equal((was, kept), (File.ReadAllText(file), File.ReadAllText(values)));
        foreach ((string key, string written) in new[] { ("RIGHT", kept.Replace("<value>12, 20</value>", "<value>13, 20</value>", StringComparison.Ordinal)), ("LEFT", kept) })
        {
            pane.Choose("held1");
            pane.Focus();
            Ui.Settle();
            Ui.Press(window, key);
            Ui.WaitFor(() => File.ReadAllText(values).ReplaceLineEndings("\n") == written, () => $"the place in the .resx written alone, where the status bar says {window.Status}:\n{File.ReadAllText(values)}");
        }
        Assert.Equal(was, File.ReadAllText(file));
        // A control added is named as the project's Windows Forms is too.
        pane.Choose(string.Empty);
        WinFormsDesignerTests.AddFromToolbox(window, "CheckBox");
        Ui.WaitFor(() => File.ReadAllText(values).Contains($"<value>System.Windows.Forms.CheckBox, {Frameworks}</value>", StringComparison.Ordinal), () => $"the check box's type in the .resx:\n{File.ReadAllText(values)}");
    }

    /// <summary>New controls are written at the sizes Visual Studio writes them in that font.</summary>
    private static void Adds(MainWindow window, string folder)
    {
        string file = Path.Combine(folder, "Old", "Empty.Designer.cs");
        FormDesignPane pane = Shown(window, folder, "Empty");
        foreach ((string kind, string field, string size) in new[] { ("Button", "button1", "75, 23"), ("Label", "label1", "35, 13"), ("TextBox", "textBox1", "100, 20"), ("CheckBox", "checkBox1", "80, 17") })
        {
            pane.Choose(string.Empty);
            WinFormsDesignerTests.AddFromToolbox(window, kind);
            Ui.WaitFor(() => File.ReadAllText(file).Contains($"this.{field}.Size = new System.Drawing.Size({size});", StringComparison.Ordinal), () => $"a {kind} of {size} written:\n{File.ReadAllText(file)}");
        }
    }

    private static FormDesignPane Shown(MainWindow window, string folder, string form)
    {
        window.OpenFile(Path.Combine(folder, "Old", $"{form}.cs"));
        FormDesignPane pane = WinFormsDesignerTests.Drawn(window);
        Ui.WaitFor(() => pane.Design.DrawnFrom is not null && pane.Design.Components.Any(c => c.Field.Length == 0), () => $"{form} drawn from its build, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(2));
        return pane;
    }

    /// <summary>Whether the control stands where the code has it, at the size it has there, and the form too.</summary>
    private static void Sized(FormDesignPane pane, string form, int x)
    {
        DesignBounds at = WinFormsDesignerTests.Component(pane, "held1").Laid!;
        DesignedBox root = WinFormsDesignerTests.Component(pane, string.Empty);
        Assert.True((at.X, at.Y, at.Width, at.Height, root.ClientWidth, root.ClientHeight) == (x, 20, 100, 30, 284, 261), $"{form}'s control is drawn at {at}, in {root.ClientWidth} by {root.ClientHeight}, and not as its app has it");
    }

    /// <summary>All the project's forms say, file by file.</summary>
    private static string All(string folder) =>
        string.Concat(Directory.EnumerateFiles(Path.Combine(folder, "Old")).Where(f => Path.GetExtension(f) is ".cs" or ".resx").Order(StringComparer.Ordinal).Select(f => $"== {Path.GetFileName(f)}\n{File.ReadAllText(f)}"));

    private static string Written()
    {
        string folder = PathNames.Canonical(TestFolders.Create("netfx-font-"));
        TestFolders.Write(folder, "Old/Old.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n    <OutputType>Library</OutputType>\n    <UseWindowsForms>true</UseWindowsForms>\n"
            // Kept out of the build, which takes a package for places and sizes in a .resx: the design reads it beside the form.
            + "  </PropertyGroup>\n  <ItemGroup>\n    <EmbeddedResource Remove=\"Spoken.resx\" />\n    <None Include=\"Spoken.resx\" />\n  </ItemGroup>\n</Project>\n");
        foreach ((string form, string scales, string held) in Forms)
        {
            Write(form, "System.Windows.Forms.Form", Designer(form, scales, held, "            this.held1.Location = new System.Drawing.Point(12, 20);\n", "            this.held1.Size = new System.Drawing.Size(100, 30);\n"));
        }
        Write("Plate", "System.Windows.Forms.UserControl", Designer("Plate", Font, "System.Windows.Forms.Label", "            this.held1.Location = new System.Drawing.Point(3, 4);\n",
            "            this.held1.Size = new System.Drawing.Size(60, 13);\n").Replace("Size(284, 261)", "Size(100, 30)", StringComparison.Ordinal));
        Write("Empty", "System.Windows.Forms.Form", "namespace Old\n{\n    partial class Empty\n    {\n        private System.ComponentModel.IContainer components = null;\n\n        private void InitializeComponent()\n        {\n            this.SuspendLayout();\n"
            + "            // \n            // Empty\n            // \n" + Font + "            this.ClientSize = new System.Drawing.Size(284, 261);\n            this.Name = \"Empty\";\n            this.Text = \"Empty\";\n            this.ResumeLayout(false);\n\n        }\n    }\n}\n");
        Write("Spoken", "System.Windows.Forms.Form", "namespace Old\n{\n    partial class Spoken\n    {\n        private System.ComponentModel.IContainer components = null;\n\n        private void InitializeComponent()\n        {\n"
            + "            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(Spoken));\n            this.held1 = new System.Windows.Forms.Button();\n            this.SuspendLayout();\n"
            + "            // \n            // held1\n            // \n            resources.ApplyResources(this.held1, \"held1\");\n            this.held1.Name = \"held1\";\n            // \n            // Spoken\n            // \n"
            + "            resources.ApplyResources(this, \"$this\");\n            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;\n            this.Controls.Add(this.held1);\n            this.Name = \"Spoken\";\n            this.ResumeLayout(false);\n\n"
            + "        }\n\n        private System.Windows.Forms.Button held1;\n    }\n}\n");
        TestFolders.Write(folder, "Old/Spoken.resx", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n  <resheader name=\"resmimetype\">\n    <value>text/microsoft-resx</value>\n  </resheader>\n  <resheader name=\"version\">\n    <value>2.0</value>\n  </resheader>\n"
            + "  <resheader name=\"reader\">\n    <value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>\n  </resheader>\n"
            + "  <resheader name=\"writer\">\n    <value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>\n  </resheader>\n"
            + "  <assembly alias=\"mscorlib\" name=\"mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\" />\n  <assembly alias=\"System.Drawing\" name=\"System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a\" />\n"
            + Value("held1.Location", "System.Drawing.Point, System.Drawing", "12, 20") + Value("held1.Size", "System.Drawing.Size, System.Drawing", "100, 30") + Value("held1.TabIndex", "System.Int32, mscorlib", "0")
            + Value("held1.Enabled", "System.Boolean, mscorlib", "True") + Value("held1.Visible", "System.Boolean, mscorlib", "True") + Said("held1.Text", "Say")
            + Said(">>held1.Name", "held1") + Said(">>held1.Type", $"System.Windows.Forms.Button, {Frameworks}") + Said(">>held1.Parent", "$this") + Value(">>held1.ZOrder", "System.Int32, mscorlib", "0")
            + "  <metadata name=\"$this.Localizable\" type=\"System.Boolean, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\">\n    <value>True</value>\n  </metadata>\n"
            + Value("$this.AutoScaleDimensions", "System.Drawing.SizeF, System.Drawing", "6, 13") + Value("$this.ClientSize", "System.Drawing.Size, System.Drawing", "284, 261")
            + Said("$this.Text", "Spoken") + Said(">>$this.Name", "Spoken") + Said(">>$this.Type", $"System.Windows.Forms.Form, {Frameworks}") + "</root>\n");
        return folder;

        void Write(string name, string based, string designer)
        {
            TestFolders.Write(folder, $"Old/{name}.cs", $"namespace Old\n{{\n    public partial class {name} : {based}\n    {{\n        public {name}()\n        {{\n            InitializeComponent();\n        }}\n    }}\n}}\n");
            TestFolders.Write(folder, $"Old/{name}.Designer.cs", designer);
        }

        static string Said(string name, string value) => $"  <data name=\"{name}\" xml:space=\"preserve\">\n    <value>{value}</value>\n  </data>\n";

        static string Value(string name, string type, string value) => $"  <data name=\"{name}\" type=\"{type}\">\n    <value>{value}</value>\n  </data>\n";
    }

    private static string Designer(string name, string scales, string held, string at, string sized) =>
        $"namespace Old\n{{\n    partial class {name}\n    {{\n        private System.ComponentModel.IContainer components = null;\n\n        private void InitializeComponent()\n        {{\n            this.held1 = new {held}();\n"
        + "            this.SuspendLayout();\n            // \n            // held1\n            // \n" + at + "            this.held1.Name = \"held1\";\n" + sized + "            this.held1.TabIndex = 0;\n"
        + $"            // \n            // {name}\n            // \n{scales}            this.ClientSize = new System.Drawing.Size(284, 261);\n            this.Controls.Add(this.held1);\n            this.Name = \"{name}\";\n"
        + (name == "Plate" ? string.Empty : $"            this.Text = \"{name}\";\n") + $"            this.ResumeLayout(false);\n\n        }}\n\n        private {held} held1;\n    }}\n}}\n";
}
