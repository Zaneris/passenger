using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App;
using Passenger.App.Templates;
using Passenger.App.WinForms;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.Text;
using Passenger.Workspace.WinForms;
using Passenger.Xaml.Features;
using Passenger.Xaml.Localization;

namespace Passenger.Tests;

/// <summary>What an edit of a Windows Forms design writes, with no window: forms as both of Visual Studio's designers write
/// them and as people do, the files held by the test, drawn by the system's designer. After each edit the designer file
/// differs only where the edit meant, every line the designer doesn't read stands, the form compiles, and it is drawn from
/// its file as the edit meant it, each component it left alone where it stood. An edit that would lose or repeat some of
/// the code is refused, and writes nothing.</summary>
public sealed class WinFormsDesignEditsTests : IDisposable
{
    /// <summary>The random run's seed and forms, unless PASSENGER_DESIGN_SEED names one to replay and PASSENGER_DESIGN_ROUNDS a longer run.</summary>
    private const int Seed = 3102;
    private const int Rounds = 40;

    /// <summary>A form as the .NET Framework's designer writes it: a list with columns, a group and items, a tree with nodes,
    /// a panel holding a list, a table of unequal columns and a button.</summary>
    private const string Lists = """
        namespace App
        {
            partial class Form1
            {
                #region Windows Form Designer generated code

                private void InitializeComponent()
                {
                    System.Windows.Forms.ListViewGroup listViewGroup1 = new System.Windows.Forms.ListViewGroup("First", System.Windows.Forms.HorizontalAlignment.Left);
                    System.Windows.Forms.ListViewItem listViewItem1 = new System.Windows.Forms.ListViewItem(new string[] {
                    "One",
                    "Uno"}, -1);
                    System.Windows.Forms.ListViewItem listViewItem2 = new System.Windows.Forms.ListViewItem("Two");
                    System.Windows.Forms.TreeNode treeNode1 = new System.Windows.Forms.TreeNode("Inner");
                    System.Windows.Forms.TreeNode treeNode2 = new System.Windows.Forms.TreeNode("Outer", new System.Windows.Forms.TreeNode[] {
                    treeNode1});
                    System.Windows.Forms.ListViewItem listViewItem3 = new System.Windows.Forms.ListViewItem("Inside");
                    this.listView1 = new System.Windows.Forms.ListView();
                    this.columnHeader1 = ((System.Windows.Forms.ColumnHeader)(new System.Windows.Forms.ColumnHeader()));
                    this.columnHeader2 = ((System.Windows.Forms.ColumnHeader)(new System.Windows.Forms.ColumnHeader()));
                    this.treeView1 = new System.Windows.Forms.TreeView();
                    this.panel1 = new System.Windows.Forms.Panel();
                    this.listView2 = new System.Windows.Forms.ListView();
                    this.tableLayoutPanel1 = new System.Windows.Forms.TableLayoutPanel();
                    this.button1 = new System.Windows.Forms.Button();
                    this.panel1.SuspendLayout();
                    this.SuspendLayout();
                    // 
                    // listView1
                    // 
                    this.listView1.Columns.AddRange(new System.Windows.Forms.ColumnHeader[] {
                    this.columnHeader1,
                    this.columnHeader2});
                    listViewGroup1.Header = "First";
                    listViewGroup1.Name = "listViewGroup1";
                    this.listView1.Groups.AddRange(new System.Windows.Forms.ListViewGroup[] {
                    listViewGroup1});
                    listViewItem1.Group = listViewGroup1;
                    this.listView1.Items.AddRange(new System.Windows.Forms.ListViewItem[] {
                    listViewItem1,
                    listViewItem2});
                    this.listView1.Location = new System.Drawing.Point(12, 12);
                    this.listView1.Name = "listView1";
                    this.listView1.Size = new System.Drawing.Size(200, 100);
                    this.listView1.TabIndex = 0;
                    this.listView1.UseCompatibleStateImageBehavior = false;
                    this.listView1.View = System.Windows.Forms.View.Details;
                    // 
                    // columnHeader1
                    // 
                    this.columnHeader1.Text = "Name";
                    // 
                    // columnHeader2
                    // 
                    this.columnHeader2.Text = "Size";
                    // 
                    // treeView1
                    // 
                    this.treeView1.Location = new System.Drawing.Point(220, 12);
                    this.treeView1.Name = "treeView1";
                    treeNode2.Name = "Outer";
                    this.treeView1.Nodes.AddRange(new System.Windows.Forms.TreeNode[] {
                    treeNode2});
                    this.treeView1.Size = new System.Drawing.Size(120, 100);
                    this.treeView1.TabIndex = 1;
                    // 
                    // panel1
                    // 
                    this.panel1.Controls.Add(this.listView2);
                    this.panel1.Location = new System.Drawing.Point(12, 120);
                    this.panel1.Name = "panel1";
                    this.panel1.Size = new System.Drawing.Size(200, 80);
                    this.panel1.TabIndex = 2;
                    // 
                    // listView2
                    // 
                    this.listView2.Items.AddRange(new System.Windows.Forms.ListViewItem[] {
                    listViewItem3});
                    this.listView2.Location = new System.Drawing.Point(3, 3);
                    this.listView2.Name = "listView2";
                    this.listView2.Size = new System.Drawing.Size(120, 70);
                    this.listView2.TabIndex = 0;
                    this.listView2.UseCompatibleStateImageBehavior = false;
                    // 
                    // tableLayoutPanel1
                    // 
                    this.tableLayoutPanel1.ColumnCount = 3;
                    this.tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
                    this.tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 30F));
                    this.tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 20F));
                    this.tableLayoutPanel1.Location = new System.Drawing.Point(220, 120);
                    this.tableLayoutPanel1.Name = "tableLayoutPanel1";
                    this.tableLayoutPanel1.RowCount = 2;
                    this.tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 60F));
                    this.tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 40F));
                    this.tableLayoutPanel1.Size = new System.Drawing.Size(120, 80);
                    this.tableLayoutPanel1.TabIndex = 3;
                    // 
                    // button1
                    // 
                    this.button1.Location = new System.Drawing.Point(12, 210);
                    this.button1.Name = "button1";
                    this.button1.Size = new System.Drawing.Size(75, 23);
                    this.button1.TabIndex = 4;
                    this.button1.Text = "button1";
                    this.button1.UseVisualStyleBackColor = true;
                    // 
                    // Form1
                    // 
                    this.ClientSize = new System.Drawing.Size(360, 250);
                    this.Controls.Add(this.button1);
                    this.Controls.Add(this.tableLayoutPanel1);
                    this.Controls.Add(this.panel1);
                    this.Controls.Add(this.treeView1);
                    this.Controls.Add(this.listView1);
                    this.Name = "Form1";
                    this.Text = "Form1";
                    this.panel1.ResumeLayout(false);
                    this.ResumeLayout(false);

                }

                #endregion

                private System.Windows.Forms.ListView listView1;
                private System.Windows.Forms.ColumnHeader columnHeader1;
                private System.Windows.Forms.ColumnHeader columnHeader2;
                private System.Windows.Forms.TreeView treeView1;
                private System.Windows.Forms.Panel panel1;
                private System.Windows.Forms.ListView listView2;
                private System.Windows.Forms.TableLayoutPanel tableLayoutPanel1;
                private System.Windows.Forms.Button button1;
            }
        }

        """;

    /// <summary>A grid with cell styles, as the .NET Framework's designer writes one, and a button.</summary>
    private const string Grid = """
        namespace App
        {
            partial class Form1
            {
                #region Windows Form Designer generated code

                private void InitializeComponent()
                {
                    System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
                    System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
                    this.dataGridView1 = new System.Windows.Forms.DataGridView();
                    this.Column1 = new System.Windows.Forms.DataGridViewTextBoxColumn();
                    this.Column2 = new System.Windows.Forms.DataGridViewTextBoxColumn();
                    this.button1 = new System.Windows.Forms.Button();
                    ((System.ComponentModel.ISupportInitialize)(this.dataGridView1)).BeginInit();
                    this.SuspendLayout();
                    // 
                    // dataGridView1
                    // 
                    dataGridViewCellStyle1.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
                    dataGridViewCellStyle1.BackColor = System.Drawing.Color.Navy;
                    this.dataGridView1.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle1;
                    this.dataGridView1.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
                    this.dataGridView1.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
                    this.Column1,
                    this.Column2});
                    this.dataGridView1.Location = new System.Drawing.Point(12, 12);
                    this.dataGridView1.Name = "dataGridView1";
                    this.dataGridView1.Size = new System.Drawing.Size(260, 150);
                    this.dataGridView1.TabIndex = 0;
                    // 
                    // Column1
                    // 
                    dataGridViewCellStyle2.Format = "N2";
                    this.Column1.DefaultCellStyle = dataGridViewCellStyle2;
                    this.Column1.HeaderText = "Price";
                    this.Column1.Name = "Column1";
                    // 
                    // Column2
                    // 
                    this.Column2.HeaderText = "Name";
                    this.Column2.Name = "Column2";
                    // 
                    // button1
                    // 
                    this.button1.Location = new System.Drawing.Point(12, 180);
                    this.button1.Name = "button1";
                    this.button1.Size = new System.Drawing.Size(75, 23);
                    this.button1.TabIndex = 1;
                    // 
                    // Form1
                    // 
                    this.ClientSize = new System.Drawing.Size(284, 220);
                    this.Controls.Add(this.button1);
                    this.Controls.Add(this.dataGridView1);
                    this.Name = "Form1";
                    ((System.ComponentModel.ISupportInitialize)(this.dataGridView1)).EndInit();
                    this.ResumeLayout(false);

                }

                #endregion

                private System.Windows.Forms.DataGridView dataGridView1;
                private System.Windows.Forms.DataGridViewTextBoxColumn Column1;
                private System.Windows.Forms.DataGridViewTextBoxColumn Column2;
                private System.Windows.Forms.Button button1;
            }
        }

        """;

    private static readonly DesignEdit NudgeButton = new(DesignEditKinds.Move) { Components = ["button1"], X = 1 };

    private static readonly DesignEdit AddColumn = new(DesignEditKinds.AddItem) { Components = ["listView1"], Member = "Columns", Type = "System.Windows.Forms.ColumnHeader" };

    private readonly string folder = TestFolders.Create("design-edits-");
    private readonly Dictionary<string, string> texts = new(PathNames.Comparer);
    private readonly FormDesign design;
    private readonly string file;
    private readonly string code;
    private readonly string resources;

    /// <summary>What the last edit said its form's layout did not take.</summary>
    private Words? noted;

    /// <summary>Where the last edit refused leads.</summary>
    private (string File, int Line)? place;

    public WinFormsDesignEditsTests()
    {
        code = Path.Combine(folder, "Form1.cs");
        file = Path.Combine(folder, "Form1.Designer.cs");
        resources = Path.Combine(folder, "Form1.resx");
        design = new FormDesign(new FormFiles(code, file, RandomDesigns.Class), path => texts.TryGetValue(path, out string? text) ? TextSnapshot.From(text) : null,
            () => new FormProject(_ => null, _ => Task.FromResult<string?>(null), _ => FormDesign.ImplicitUsings, _ => false));
    }

    public void Dispose()
    {
        design.Dispose();
        TestFolders.Delete(folder);
    }

    [AvaloniaFact]
    public void An_edit_writes_only_what_it_changed_in_both_of_Visual_Studios_spellings_or_is_refused_whole()
    {
        foreach (bool old in new[] { true, false })
        {
            string Spelled(string text) => old ? text : Short(text);
            string self = old ? "this." : string.Empty;
            string lists = Spelled(Lists);
            string grid = Spelled(Grid);

            string plain = Drawn(lists.Replace(Lines(lists, "Items.AddRange")[0], $"            {self}listView1.Items.AddRange(System.Array.Empty<{(old ? "System.Windows.Forms." : string.Empty)}ListViewItem>());\n", StringComparison.Ordinal));
            string drawn = Drawn(lists);
            Assert.True(design.Notes.Count == 0, $"The designer passed over {string.Join(" | ", design.Notes.Select(n => n.English))}");
            Assert.True(drawn != plain, "The list is drawn with no item, though the form's code gives it two");

            string nudged = Edited(NudgeButton, $"a button nudged beside a table of unequal columns, {(old ? "old" : "new")} spelling");
            Assert.Equal(lists.Replace("Point(12, 210)", "Point(13, 210)", StringComparison.Ordinal), nudged);
            string column = Edited(AddColumn, "a column added to a list");
            Assert.Contains($"{self}columnHeader1,", Flat(column).Replace(", ", ",", StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.Contains($"{self}columnHeader1, {self}columnHeader2, {self}columnHeader3", Flat(column).Replace(",", ", ", StringComparison.Ordinal).Replace(",  ", ", ", StringComparison.Ordinal), StringComparison.Ordinal);
            foreach ((string gone, string[] with) in new[]
            {
                ("treeView1", new[] { "treeNode1", "treeNode2" }), ("panel1", ["listView2", "listViewItem3"]), ("listView1", ["columnHeader1", "columnHeader3", "listViewItem1", "listViewItem2", "listViewGroup1"]),
            })
            {
                string left = Edited(new DesignEdit(DesignEditKinds.Delete) { Components = [gone] }, $"{gone} deleted");
                Assert.All(with.Append(gone), name => Assert.DoesNotContain(name, left, StringComparison.Ordinal));
            }

            Drawn(grid);
            Assert.True(design.Notes.Count == 0, $"The designer passed over {string.Join(" | ", design.Notes.Select(n => n.English))}");
            string added = Edited(new DesignEdit(DesignEditKinds.AddItem) { Components = ["dataGridView1"], Member = "Columns", Type = "System.Windows.Forms.DataGridViewTextBoxColumn" }, "a column added to a grid");
            Assert.Contains($"{self}Column1.DefaultCellStyle = dataGridViewCellStyle2;", added, StringComparison.Ordinal);
            Refused(new DesignEdit(DesignEditKinds.Set) { Components = ["dataGridView1"], Member = "ColumnHeadersDefaultCellStyle.BackColor", Text = "Red" }, "a cell style the code keeps in a local");
            string bare = Edited(new DesignEdit(DesignEditKinds.Delete) { Components = ["dataGridView1"] }, "a grid deleted");
            Assert.DoesNotContain("dataGridView", bare, StringComparison.OrdinalIgnoreCase);
        }
    }

    [AvaloniaFact]
    public void An_edit_leaves_what_0_5_5_repeated_as_it_is_and_one_that_would_lose_or_repeat_code_is_refused()
    {
        string lists = Short(Lists);
        string Style(int width) => $"            tableLayoutPanel1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, {width}F));\n";

        // As 0.5.5 left a table after one edit, and a list filled by hand.
        string repeated = lists.Replace(Style(20), Style(20) + Style(30) + Style(20), StringComparison.Ordinal);
        Drawn(repeated);
        string nudged = Edited(NudgeButton, "a button nudged beside a table 0.5.5 gave its styles twice");
        Assert.Equal(repeated.Replace("Point(12, 210)", "Point(13, 210)", StringComparison.Ordinal), nudged);
        string wider = Edited(new DesignEdit(DesignEditKinds.Set) { Components = ["tableLayoutPanel1"], Member = "ColumnCount", Text = "4" }, "a column added to a table with styles left over");
        Assert.Equal(nudged.Replace("ColumnCount = 3", "ColumnCount = 4", StringComparison.Ordinal), wider);

        Drawn(lists);
        wider = Edited(new DesignEdit(DesignEditKinds.Set) { Components = ["tableLayoutPanel1"], Member = "ColumnCount", Text = "4" }, "a column added to a table with a style for each");
        Assert.Equal(lists.Replace("ColumnCount = 3", "ColumnCount = 4", StringComparison.Ordinal).Replace(Style(20), Style(20) + "            tableLayoutPanel1.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 20F));\n", StringComparison.Ordinal), wider);

        string hand = lists.Replace("        private Button button1;\n", "        private Button button1;\n        private ComboBox comboBox1;\n", StringComparison.Ordinal)
            .Replace("            button1 = new Button();\n", "            button1 = new Button();\n            comboBox1 = new ComboBox();\n            comboBox1.Items.Add(\"One\");\n            comboBox1.Items.Add(\"Two\");\n", StringComparison.Ordinal)
            .Replace("            Controls.Add(button1);\n", "            Controls.Add(comboBox1);\n            Controls.Add(button1);\n", StringComparison.Ordinal);
        Drawn(hand);
        Assert.Equal(hand.Replace("Point(12, 210)", "Point(13, 210)", StringComparison.Ordinal), Edited(NudgeButton, "a button nudged beside a list filled by hand"));
        Refused(new DesignEdit(DesignEditKinds.Items) { Components = ["comboBox1"], Member = "Items", Text = "One\nTwo\nThree" }, "the items of a list filled by hand");
        // As 0.5.5 left that form after one edit: its items and its controls said a second time.
        string doubled = hand.Replace("            comboBox1.Items.Add(\"Two\");\n", "            comboBox1.Items.Add(\"Two\");\n            comboBox1.Items.AddRange(new object[] { \"One\", \"Two\" });\n", StringComparison.Ordinal)
            .Replace("            Controls.Add(listView1);\n", "            Controls.Add(listView1);\n            Controls.AddRange(new Control[] { comboBox1, button1 });\n", StringComparison.Ordinal);
        Drawn(doubled);
        nudged = Edited(NudgeButton, "a button nudged in a form 0.5.5 gave its items and controls twice");
        Assert.Equal(doubled.Replace("Point(12, 210)", "Point(13, 210)", StringComparison.Ordinal), nudged);
        Assert.Equal(nudged.Replace("Point(13, 210)", "Point(14, 210)", StringComparison.Ordinal), Edited(NudgeButton, "the same button nudged again"));

        Drawn(lists.Replace("columnHeader1 = new ColumnHeader()", "columnHeader1 = MakeColumn()", StringComparison.Ordinal));
        Refused(AddColumn, "a column added where the designer doesn't read another");
        Drawn(lists.Replace("        private Button button1;\n", "        private Button button1;\n        private Nowhere.Picker picker1;\n", StringComparison.Ordinal)
            .Replace("            button1 = new Button();\n", "            button1 = new Button();\n            picker1 = new Nowhere.Picker();\n", StringComparison.Ordinal)
            .Replace("button1.Text = \"button1\"", "button1.Tag = picker1", StringComparison.Ordinal));
        Assert.True(design.Notes.Count == 1, $"A component that can't be made is said {design.Notes.Count} times, not once: {string.Join(" | ", design.Notes.Select(n => n.English))}");
        Refused(new DesignEdit(DesignEditKinds.Set) { Components = ["button1"], Member = "Tag", Text = "Typed" }, "a value the code takes from a component that can't be made");
        Drawn(lists.Replace("button1.Text = \"button1\"", "button1.Text = Strings.Title", StringComparison.Ordinal));
        Refused(new DesignEdit(DesignEditKinds.Set) { Components = ["button1"], Member = "Text", Text = "Typed" }, "a text the code takes from elsewhere");
        Drawn(lists.Replace("            SuspendLayout();\n", "            SuspendLayout();\n            Own(button1);\n", StringComparison.Ordinal));
        Refused(new DesignEdit(DesignEditKinds.Delete) { Components = ["button1"] }, "a button a line not read still names");

        // A .resx with a picture nothing reads: another value written beside it could lose it.
        string picture = Path.Combine(folder, "Dot.png");
        using (RenderTargetBitmap dot = new(new Avalonia.PixelSize(4, 4)))
        {
            dot.Save(picture, PngBitmapEncoderOptions.Default);
        }
        texts[resources] = Resx("<data name=\"Old.Image\" type=\"System.Drawing.Bitmap, System.Drawing\" mimetype=\"application/x-microsoft.net.object.bytearray.base64\"><value>AAAA</value></data>");
        Drawn(lists);
        Refused(new DesignEdit(DesignEditKinds.Picture) { Components = ["button1"], Member = "Image", Text = picture }, "a picture put in a .resx that can't be read whole");
        texts.Remove(resources);

        // A control whose Name isn't its field's, as one Visual Studio left so, is the field's still; and the first component a form with no container gets brings it.
        string renamed = lists.Replace("button1.Name = \"button1\"", "button1.Name = \"button5\"", StringComparison.Ordinal);
        Drawn(renamed);
        Assert.Equal(renamed.Replace("Point(12, 210)", "Point(13, 210)", StringComparison.Ordinal), Edited(NudgeButton, "a button of another Name nudged"));
        Assert.DoesNotContain("button1", Edited(new DesignEdit(DesignEditKinds.Delete) { Components = ["button1"] }, "a button of another Name deleted"), StringComparison.Ordinal);
        string timed = Edited(new DesignEdit(DesignEditKinds.Add) { Type = "System.Windows.Forms.Timer", Parent = string.Empty }, "a timer added to a form with no container");
        Assert.Contains("private System.ComponentModel.IContainer components;", timed, StringComparison.Ordinal);

        // An anchored control moved in a docked panel whose written size isn't its docked one is drawn moved by as much by its own place alone, the panel's size as written.
        string docked = lists.Replace("            panel1.Location =", "            panel1.Dock = DockStyle.Bottom;\n            panel1.Location =", StringComparison.Ordinal)
            .Replace("            listView2.Location =", "            listView2.Anchor = AnchorStyles.Right;\n            listView2.Location =", StringComparison.Ordinal);
        Drawn(docked);
        nudged = Edited(NudgeButton, "a button nudged beside a docked panel");
        Assert.Equal(docked.Replace("Point(12, 210)", "Point(13, 210)", StringComparison.Ordinal), nudged);
        Assert.Equal(nudged.Replace("listView2.Location = new Point(3, 3)", "listView2.Location = new Point(4, 3)", StringComparison.Ordinal),
            Edited(new DesignEdit(DesignEditKinds.Move) { Components = ["listView2"], X = 1 }, "an anchored list nudged in a docked panel"));

        // A name the class uses, in its other file, is no new component's.
        texts[code] = RandomDesigns.Code.Replace("    public Form1()", "    private int button2;\n\n    public Form1()", StringComparison.Ordinal);
        Drawn(lists);
        Assert.Contains("button3 = new Button();", Edited(new DesignEdit(DesignEditKinds.Add) { Type = "System.Windows.Forms.Button", Parent = string.Empty }, "a button added beside a field button2"), StringComparison.Ordinal);
    }

    /// <summary>A form and a user control as .NET's own templates write them, and as New Item does: the first change of each,
    /// whichever it is, sets up what the designer needs and writes what Windows Forms' own serializers write, the scale its
    /// numbers are written at measured in its font; the next changes add nothing of that again.</summary>
    [AvaloniaFact]
    public async Task The_first_change_of_a_form_as_a_template_writes_it_sets_it_up_as_windows_forms_designer_does()
    {
        await Task.WhenAll(new[] { "winforms", "winformscontrollib" }.Select(t => WpfApp.CreateFormsAsync(t, Path.Combine(folder, t), "App")));
        OwnStyle style = new("App", FileScoped: true, ImplicitUsings: true);
        string Own(int item, string name) => OwnTemplates.All.Single(t => t.ShortName == OwnTemplates.WindowsFormsItems[item]).Own!.Beside.Single().Text(name, style);
        string Templated(string path) => File.ReadAllText(Path.Combine(folder, path)).ReplaceLineEndings("\n");
        foreach ((string told, string text, string based) in new[]
        {
            ("dotnet new winforms' form", Templated("winforms/Form1.Designer.cs"), "Form"), ("dotnet new winformscontrollib's control", Templated("winformscontrollib/UserControl1.Designer.cs"), "UserControl"),
            ("New Item's form", Own(0, "Form1"), "Form"), ("New Item's user control", Own(1, "UserControl1"), "UserControl"),
        })
        {
            Assert.DoesNotContain("SuspendLayout", text, StringComparison.Ordinal);
            string form = text.Replace("UserControl1", "Form1", StringComparison.Ordinal);
            foreach (DesignEdit first in new[]
            {
                new DesignEdit(DesignEditKinds.Add) { Type = "System.Windows.Forms.Button", Parent = string.Empty },
                new DesignEdit(DesignEditKinds.Add) { Type = "System.Windows.Forms.DateTimePicker", X = 40, Y = 60 },
                new DesignEdit(DesignEditKinds.Set) { Components = [string.Empty], Member = "BackColor", Text = "White" },
                new DesignEdit(DesignEditKinds.Set) { Components = [string.Empty], Member = "Font", Text = "Segoe UI, 12pt" },
            })
            {
                string scale = first.Member == "Font" ? "AutoScaleDimensions = new SizeF(9F, 21F);" : "AutoScaleDimensions = new SizeF(7F, 15F);";
                texts[code] = RandomDesigns.Code.Replace("Form1 : System.Windows.Forms.Form", $"Form1 : System.Windows.Forms.{based}", StringComparison.Ordinal);
                Drawn(form);
                string what = $"{told}, first changed by {first.Kind} {first.Type}{first.Member}";
                (string after, Words? refused, _, _) = Made(first, what);
                Assert.True(refused is null, $"{what} was refused: {refused?.English}");
                Assert.All(new[] { "        SuspendLayout();\n", $"        // \n        // Form1\n        // \n        {scale}\n", "        Name = \"Form1\";\n", "        ResumeLayout(false);\n    }\n" },
                    line => Assert.True(after.Contains(line, StringComparison.Ordinal), $"{what}: the form has no {line.Trim()}:\n{after}"));
                design.AskWritten();
                Ui.WaitFor(() => design.WindowsFormsWrote is not null, () => $"the designer to write the form after {what}, not {design.Status.English}", TimeSpan.FromMinutes(1));
                // The template's empty container, and its ClientSize where a user control's designer writes a Size, stay as they are.
                static IEnumerable<string> Compared(IEnumerable<string> lines) => lines.Where(l => !l.StartsWith("components = ", StringComparison.Ordinal))
                    .Select(l => l.StartsWith("ClientSize = ", StringComparison.Ordinal) ? l["Client".Length..] : l).Order(StringComparer.Ordinal);
                DesignerSource source = DesignerCode.Read(after, RandomDesigns.Class)!;
                IEnumerable<string> ours = new FormModel(source.Statements, source.Fields, source.Layout.Qualified).Code.Method(source.Statements)!;
                Assert.Equal(Compared(design.WindowsFormsWrote!.Value.Lines), Compared(ours));
                string next = Edited(new DesignEdit(DesignEditKinds.Add) { Type = "System.Windows.Forms.Panel", Parent = string.Empty }, $"a panel after {what}");
                Assert.Equal(1, next.Split("\n        SuspendLayout();").Length - 1);
                Assert.Equal(1, next.Split("AutoScaleDimensions = ").Length - 1);
            }
        }
    }

    /// <summary>A form edited in French as Passenger writes it, each ApplyResources where the file had it, is drawn as the one
    /// Windows Forms' own serializers write of it, which move them, in French and in the default language: every component's
    /// box and the picture, texts, places, sizes, an anchor and an AutoSize translated.</summary>
    [AvaloniaFact]
    public void A_form_edited_in_french_is_drawn_as_the_one_windows_forms_writes_of_it()
    {
        string french = Path.Combine(folder, "Form1.fr.resx");
        File.WriteAllText(french, string.Empty);
        static DesignEdit Set(string component, string member, string text) => new(DesignEditKinds.Set) { Components = [component], Member = member, Text = text };
        void Edit(DesignEdit edit)
        {
            string told = $"{edit.Kind} {string.Join(',', edit.Components)}{edit.Type} {edit.Member} {edit.Text}";
            Words? refused = Made(edit, told).Refused;
            Assert.True(refused is null, $"{told} was refused: {refused?.English}");
        }
        Drawn(OwnTemplates.All.Single(t => t.ShortName == OwnTemplates.WindowsFormsItems[0]).Own!.Beside.Single().Text("Form1", new OwnStyle("App", FileScoped: true, ImplicitUsings: true)));
        foreach (string kind in new[] { "Panel", "Label", "Button", "TextBox" })
        {
            Edit(new DesignEdit(DesignEditKinds.Add) { Type = $"System.Windows.Forms.{kind}", Parent = string.Empty });
            Edit(new DesignEdit(DesignEditKinds.Move) { Components = [$"{char.ToLowerInvariant(kind[0])}{kind[1..]}1"], X = 20 * kind.Length, Y = 25 * kind.Length });
        }
        Edit(new DesignEdit(DesignEditKinds.Add) { Type = "System.Windows.Forms.ToolTip", Parent = string.Empty });
        Edit(Set("button1", "ToolTip", "Press it"));
        Edit(Set("button1", "BackColor", "Red"));
        Edit(Set("panel1", "BackColor", "Yellow"));
        Edit(Set(string.Empty, "Localizable", "True"));
        string code = texts[file];
        string neutral = texts[resources];
        Afresh(() => design.Speak("French"));
        foreach (DesignEdit edit in new[]
        {
            Set("button1", "Text", "Appuyer ici"), Set("button1", "AutoSize", "True"), Set("button1", "Anchor", "Bottom, Right"), Set("label1", "Text", "Une étiquette plus longue"),
            new DesignEdit(DesignEditKinds.Move) { Components = ["label1"], X = 9, Y = 4 }, Set("textBox1", "Size", "160, 23"), Set("panel1", "Dock", "Bottom"), Set(string.Empty, "Text", "Fenêtre"), Set("button1", "ToolTip", "Appuyez"),
        })
        {
            Edit(edit);
            Assert.Equal(code, texts[file]);
            Assert.Equal(neutral, texts[resources]);
        }
        Dictionary<string, string> drawn = [];
        foreach (string? language in new[] { "French", null })
        {
            if (design.Language != language)
            {
                Afresh(() => design.Speak(language));
            }
            string ours = Shown();
            Assert.True(drawn.TryAdd(ours, language ?? "its default language"), "The form is drawn alike in French and in its default language, so its French is not compared");
            Dictionary<string, string> held = new(texts, PathNames.Comparer);
            design.AskWritten();
            Ui.WaitFor(() => design.WindowsFormsWrote is not null, () => $"the designer to write the form, not {design.Status.English}", TimeSpan.FromMinutes(1));
            (IReadOnlyList<string> lines, _, IReadOnlyList<DesignResourceFile> written) = design.WindowsFormsWrote!.Value;
            foreach (DesignResourceFile resx in written)
            {
                // Windows Forms writes the neutral .resx whole, of a language's only what it would change.
                texts[resx.Culture.Length == 0 ? resources : french] = resx.Culture.Length == 0 ? resx.Text : ResourceFiles.WithElements(texts[french],
                    [.. System.Xml.Linq.XDocument.Parse(resx.Text).Root!.Elements("data").Select(d => new DesignResourceChange("data", d.Attribute("name")!.Value, d.ToString()))], "\n");
            }
            string theirs = Drawn(TextEdit.Applied(texts[file], [DesignerWriter.Body(texts[file], DesignerCode.Read(texts[file], RandomDesigns.Class)!, lines)]));
            Assert.True(language is null || texts[file] != held[file], "Windows Forms writes the French form as Passenger does, so nothing is compared");
            Assert.True(ours == theirs, $"The form in {language ?? "its default language"} is drawn otherwise than the one Windows Forms writes:\n{Difference(theirs, ours)}\nWindows Forms wrote:\n{texts[file]}\nPassenger:\n{held[file]}");
            foreach ((string path, string text) in held)
            {
                texts[path] = text;
            }
            Drawn(held[file]);
        }
    }

    /// <summary>What a layout or a setting decides of a place or a size, on a form scaled as it opens too: a number a person did not
    /// change stays as the code has it, one typed that is taken is written as typed, and one that isn't is said, by the setting
    /// that decides it. A part of a container isn't deleted, a list has no text, an anchored strip lands where it is moved, and
    /// a list and a tree are pasted with their items and nodes.</summary>
    [AvaloniaFact]
    public void An_edit_a_setting_decides_otherwise_says_so_and_a_number_nobody_changed_stays()
    {
        string scaled = Form("    private Button button1;\n    private Button button2;\n    private Label label1;\n    private ListBox listBox1;\n",
            "        button1 = new Button();\n        button2 = new Button();\n        label1 = new Label();\n        listBox1 = new ListBox();\n",
            Section("button1", "        button1.Dock = DockStyle.Top;\n        button1.Location = new Point(0, 0);\n        button1.Name = \"button1\";\n        button1.Size = new Size(576, 89);\n        button1.TabIndex = 0;\n")
            + Section("button2", "        button2.Location = new Point(20, 150);\n        button2.Name = \"button2\";\n        button2.Size = new Size(200, 60);\n        button2.TabIndex = 1;\n")
            + Section("label1", "        label1.AutoSize = true;\n        label1.Location = new Point(20, 230);\n        label1.Name = \"label1\";\n        label1.Size = new Size(59, 25);\n        label1.TabIndex = 2;\n        label1.Text = \"label1\";\n")
            + Section("listBox1", "        listBox1.Location = new Point(300, 150);\n        listBox1.Name = \"listBox1\";\n        listBox1.Size = new Size(150, 104);\n        listBox1.TabIndex = 3;\n"),
            "        Controls.Add(listBox1);\n        Controls.Add(label1);\n        Controls.Add(button2);\n        Controls.Add(button1);\n", "10F, 25F", 577, 400);
        void Says(Words expected, DesignEdit edit, string told, string? line = null)
        {
            string before = texts[file];
            Words? refused = Made(edit, told).Refused;
            Assert.True(refused?.English == expected.English && texts[file] == before, $"{told}: \"{refused?.English ?? "written"}\", not \"{expected.English}\"");
            Assert.True(line is null || place is (string at, int number) && at == file && before.Split('\n')[number].Trim() == line, $"{told}: leads to {place}, not to {line}");
        }
        static DesignEdit Set(string component, string member, string text) => new(DesignEditKinds.Set) { Components = [component], Member = member, Text = text };
        static Words Follows(string property, string setting) => Refusals.FollowsSetting(Words.Verbatim(property), Words.Verbatim(setting));

        Drawn(scaled);
        string taller = Edited(Set("button1", "Size", "600, 100"), "a docked button's Size typed, whose width its dock decides");
        Assert.Contains("button1.Size = new Size(576, 100);", taller, StringComparison.Ordinal);
        Assert.Equal(Follows("button1.Width", "button1.Dock").English, noted?.English);
        Says(Follows("button1.Width", "button1.Dock"), Set("button1", "Size.Width", "600"), "a docked button's Width typed");
        Says(Follows("button1.Location", "button1.Dock"), new DesignEdit(DesignEditKinds.Move) { Components = ["button1"], X = 10 }, "a docked button moved");
        foreach (string size in (string[])["98, 98", "97, 61", "600, 100"])
        {
            string typed = Edited(Set("button2", "Size", size), $"a button's Size typed {size} on a scaled form");
            Assert.Contains($"button2.Size = new Size({size});", typed, StringComparison.Ordinal);
            Assert.Null(noted);
        }
        foreach ((string was, string now, Words why, string line, string kind) in new[]
        {
            ("        button2.Location = new Point(20, 150);\n", string.Empty, Refusals.SetNowhere(Words.Verbatim("button2.Location")), "button2 = new Button();", DesignEditKinds.Move),
            ("new Point(20, 150)", "new Point(Margin.Left, 150)", Refusals.KeptAsWritten(Words.Verbatim("button2.Location")), "button2.Location = new Point(Margin.Left, 150);", DesignEditKinds.Move),
            ("Controls.Add(button2);", "button2.Parent = this;", Refusals.AddedNowhere(Words.Verbatim("button2")), "button2 = new Button();", DesignEditKinds.Front),
        })
        {
            Drawn(scaled.Replace(was, now, StringComparison.Ordinal));
            Says(why, new DesignEdit(kind) { Components = ["button2"], X = kind == DesignEditKinds.Move ? 10 : 0 }, $"{kind} of a button whose code has {(now.Length == 0 ? "no Location" : now)}", line);
        }
        Drawn(scaled);
        DesignedBox label = design.Components.Single(c => c.Field == "label1");
        Says(Follows("label1.Size", "label1.AutoSize"), new DesignEdit(DesignEditKinds.Resize) { Components = ["label1"], X = (int)label.X, Y = (int)label.Y, Width = (int)label.Width + 20, Height = (int)label.Height + 10 },
            "a label that sizes itself made larger");
        Says(Refusals.HasNoProperty(Words.Verbatim("listBox1"), Words.Verbatim("Text")), Set("listBox1", "Text", "Typed"), "a list box's Text typed");

        Drawn(Form("    private SplitContainer splitContainer1;\n    private Button button1;\n    private MenuStrip menuStrip1;\n",
            "        splitContainer1 = new SplitContainer();\n        button1 = new Button();\n        menuStrip1 = new MenuStrip();\n        ((System.ComponentModel.ISupportInitialize)splitContainer1).BeginInit();\n        splitContainer1.Panel1.SuspendLayout();\n        splitContainer1.SuspendLayout();\n",
            Section("splitContainer1", "        splitContainer1.Location = new Point(12, 60);\n        splitContainer1.Name = \"splitContainer1\";\n")
            + Section("splitContainer1.Panel1", "        splitContainer1.Panel1.Controls.Add(button1);\n")
            + Section("splitContainer1", "        splitContainer1.Size = new Size(300, 120);\n        splitContainer1.SplitterDistance = 100;\n        splitContainer1.TabIndex = 0;\n")
            + Section("button1", "        button1.Location = new Point(5, 5);\n        button1.Name = \"button1\";\n        button1.Size = new Size(75, 23);\n        button1.TabIndex = 0;\n")
            + Section("menuStrip1", "        menuStrip1.Anchor = AnchorStyles.Top | AnchorStyles.Right;\n        menuStrip1.Dock = DockStyle.None;\n        menuStrip1.Location = new Point(150, 10);\n        menuStrip1.Name = \"menuStrip1\";\n        menuStrip1.Size = new Size(202, 24);\n        menuStrip1.TabIndex = 1;\n"),
            "        Controls.Add(splitContainer1);\n        Controls.Add(menuStrip1);\n", "7F, 15F", 400, 300)
            .Replace("        ResumeLayout(false);\n", "        splitContainer1.Panel1.ResumeLayout(false);\n        ((System.ComponentModel.ISupportInitialize)splitContainer1).EndInit();\n        splitContainer1.ResumeLayout(false);\n        ResumeLayout(false);\n", StringComparison.Ordinal));
        Says(Refusals.PartOf(Words.Verbatim("splitContainer1.Panel1"), Words.Verbatim("splitContainer1")), new DesignEdit(DesignEditKinds.Delete) { Components = ["splitContainer1.Panel1"] }, "a split container's panel deleted");
        Says(Refusals.HoldsInParts(Words.Verbatim("splitContainer1")), new DesignEdit(DesignEditKinds.Add) { Type = "System.Windows.Forms.Button", Parent = "splitContainer1" }, "a button added to a split container, not to a panel of it", "splitContainer1 = new SplitContainer();");
        DesignBounds strip = design.Components.Single(c => c.Field == "menuStrip1").Laid!;
        for (int i = 1; i <= 3; i++)
        {
            string moved = Edited(new DesignEdit(DesignEditKinds.Move) { Components = ["menuStrip1"], X = 7, Y = 5 }, $"an anchored menu strip moved, time {i}");
            Assert.True(design.Components.Single(c => c.Field == "menuStrip1").Laid is { } now && (now.X, now.Y) == (strip.X + (7 * i), strip.Y + (5 * i)),
                $"The strip moved by 7, 5 {i} times from {strip.X}, {strip.Y} stands at {design.Components.Single(c => c.Field == "menuStrip1").Laid}:\n{moved}");
        }

        string fonted = Lists.Replace("            this.ClientSize = ", "            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);\n            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;\n            this.ClientSize = ", StringComparison.Ordinal);
        foreach (string lists in new[] { fonted, Short(fonted) })
        {
            foreach ((string held, string[] with) in new[] { ("listView1", new[] { "One", "Two", "First" }), ("treeView1", ["Inner", "Outer"]) })
            {
                Drawn(lists);
                string? copied = Ui.Await(design.CopiedAsync(held), $"{held} to be copied");
                Assert.True(copied is not null, $"{held}, which holds items its code makes as locals, was not copied");
                Edited(new DesignEdit(DesignEditKinds.Delete) { Components = [held] }, $"{held} cut");
                string pasted = Edited(new DesignEdit(DesignEditKinds.Paste) { Text = copied, Parent = string.Empty }, $"{held} pasted back");
                Assert.All(with, word => Assert.Contains($"\"{word}\"", pasted, StringComparison.Ordinal));
                Edited(new DesignEdit(DesignEditKinds.Paste) { Text = copied, Parent = string.Empty }, $"{held} pasted a second time");
            }
        }
    }

    /// <summary>A form as .NET's designer writes one, of its fields, what it makes, its components' sections and what it adds.</summary>
    private static string Form(string fields, string made, string sections, string adds, string dimensions, int width, int height) =>
        $"namespace App;\n\npartial class Form1\n{{\n    private void InitializeComponent()\n    {{\n{made}        SuspendLayout();\n{sections}        // \n        // Form1\n        // \n"
        + $"        AutoScaleDimensions = new SizeF({dimensions});\n        AutoScaleMode = AutoScaleMode.Font;\n        ClientSize = new Size({width}, {height});\n{adds}        Name = \"Form1\";\n        ResumeLayout(false);\n    }}\n\n{fields}}}\n";

    /// <summary>A component's section of its code, under its comment.</summary>
    private static string Section(string name, string lines) => $"        // \n        // {name}\n        // \n{lines}";

    /// <summary>Two sliders of other ranges, a button and a text box chosen together: a value one of them doesn't take, by its
    /// type, its range, its dock or having no such property, is refused by that one's name with none of them changed; one all
    /// take is one edit and one drawing of the form, the parts not given each one's own.</summary>
    [AvaloniaFact]
    public void A_value_given_to_several_is_given_to_all_of_them_at_once_or_refused_by_the_one_that_keeps_it()
    {
        string form = Form("    private TrackBar low;\n    private TrackBar high;\n    private Button button1;\n    private TextBox textBox1;\n",
            "        low = new TrackBar();\n        high = new TrackBar();\n        button1 = new Button();\n        textBox1 = new TextBox();\n",
            Section("low", "        low.Location = new Point(12, 12);\n        low.Maximum = 5;\n        low.Name = \"low\";\n        low.Size = new Size(104, 45);\n        low.TabIndex = 0;\n")
            + Section("high", "        high.Location = new Point(12, 60);\n        high.Maximum = 50;\n        high.Name = \"high\";\n        high.Size = new Size(120, 45);\n        high.TabIndex = 1;\n")
            + Section("button1", "        button1.Font = new Font(\"Consolas\", 11F);\n        button1.Location = new Point(12, 120);\n        button1.Name = \"button1\";\n        button1.Size = new Size(75, 23);\n        button1.TabIndex = 2;\n        button1.Text = \"button1\";\n")
            + Section("textBox1", "        textBox1.Dock = DockStyle.Bottom;\n        textBox1.Location = new Point(0, 277);\n        textBox1.Name = \"textBox1\";\n        textBox1.Size = new Size(400, 23);\n        textBox1.TabIndex = 3;\n"),
            "        Controls.Add(textBox1);\n        Controls.Add(button1);\n        Controls.Add(high);\n        Controls.Add(low);\n", "7F, 15F", 400, 300);
        Drawn(form);
        DesignEdit Set(string member, string text, params string[] components) => new(DesignEditKinds.Set) { Components = components, Member = member, Text = text };
        void Keeps(string control, Func<Words, bool> why, DesignEdit edit, string told)
        {
            Words? refused = Made(edit, told).Refused;
            Assert.True(refused is not null && refused.English.StartsWith(Refusals.KeptByOne(control: Words.Verbatim(control), why: Words.Verbatim(string.Empty)).English.Trim(), StringComparison.Ordinal) && why(refused),
                $"{told} was {(refused is null ? "written" : $"refused with: {refused.English}")}");
        }
        bool Ends(Words refused, Words why) => refused.English.EndsWith(why.English, StringComparison.Ordinal);
        Keeps("low", _ => true, Set("Value", "20", "high", "low"), "a value past one slider's range");
        Keeps("low", r => Ends(r, Refusals.NoValueFor(Words.Verbatim("many"), Words.Verbatim("Value"))), Set("Value", "many", "high", "low"), "a word for two sliders' value");
        Keeps("low", r => Ends(r, Refusals.HasNoProperty(Words.Verbatim("low"), Words.Verbatim("FlatStyle"))), Set("FlatStyle", "Flat", "low", "button1"), "a button's style given to a slider too");
        Keeps("textBox1", _ => true, Set("Location", "30, 40", "button1", "textBox1"), "a place given to a docked box too");

        string valued = Edited(Set("Value", "4", "high", "low"), "a value both sliders take");
        Assert.Equal(["high.Value = 4;", "low.Value = 4;"], Lines(valued, ".Value = ").Select(l => l.Trim()).Order(StringComparer.Ordinal));
        string bold = Edited(Set("Font.Bold", "True", "button1", "textBox1"), "Bold given to two fonts");
        Assert.Contains("button1.Font = new Font(\"Consolas\", 11F, FontStyle.Bold);", bold, StringComparison.Ordinal);
        Assert.Contains("textBox1.Font = new Font(\"Segoe UI\", 9F, FontStyle.Bold);", bold, StringComparison.Ordinal);
        string wide = Edited(Set("Size.Width", "90", "low", "high", "button1"), "one width given to three");
        Assert.Contains("low.Size = new Size(90, 45);", wide, StringComparison.Ordinal);
        Assert.Contains("high.Size = new Size(90, 45);", wide, StringComparison.Ordinal);
        Assert.Contains("button1.Size = new Size(90, 23);", wide, StringComparison.Ordinal);
        string local = Edited(Set("GenerateMember", "False", "low", "high"), "two sliders made locals");
        Assert.DoesNotContain("private TrackBar", local, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void Random_edits_of_random_forms_write_only_what_they_changed_and_read_back_as_edited()
    {
        int seed = Given("PASSENGER_DESIGN_SEED", Seed);
        Random seeds = new(seed);
        int written = 0;
        List<string> refusals = [];
        List<string> wrong = [];
        for (int round = 0; round < Given("PASSENGER_DESIGN_ROUNDS", Rounds); round++)
        {
            int own = seeds.Next();
            Random random = new(own);
            texts.Remove(resources);
            (string form, bool usual) = RandomDesigns.Drawn(random, rich: true);
            Drawn(form);
            for (int i = 0; i < 4; i++)
            {
                DesignEdit edit = Any(random);
                string told = $"seed {seed}, form {round} (its own seed {own}), edit {i + 1}, {edit.Kind} {string.Join(',', edit.Components)} {edit.Member} {edit.Text}{edit.Type}";
                string before = texts[file];
                try
                {
                    (string after, Words? refused, Drawing was, Drawing now) = Made(edit, told);
                    if (refused is null)
                    {
                        written++;
                        Meant(before, after, edit, told, was, now);
                    }
                    else
                    {
                        refusals.Add($"{edit.Kind} {(edit.Components is [var one] ? one.TrimEnd("0123456789".ToCharArray()) : edit.Parent)} {edit.Member}{edit.Type}{(edit.Member == "Localizable" ? $" of {string.Join(',', DesignerCode.Read(before, RandomDesigns.Class)!.Statements.Where(s => s.Value?.Type is not null && s.Act is DesignerAct.Other or DesignerAct.Create).Select(s => s.Value!.Type).Distinct())}" : "")}: {refused.English}");
                        Assert.False(usual && KeepsCode(refused), $"{told}: refused, though the form's code holds nothing unusual: {refused.English}\n{before}");
                    }
                }
                catch (Xunit.Sdk.XunitException failed)
                {
                    // The next form says more than this one's next edit would.
                    wrong.Add(failed.Message);
                    break;
                }
            }
        }
        string tally = $"{written} written, {refusals.Count} refused:\n{string.Join('\n', refusals.GroupBy(r => r).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}"))}";
        TestContext.Current.TestOutputHelper?.WriteLine(tally);
        Assert.True(wrong.Count == 0, $"{wrong.Count} forms went wrong, of {tally}\n\n{string.Join("\n\n", wrong.OrderBy(w => w.Length).Take(40))}");
        Assert.True(written > refusals.Count, $"More edits were refused than written: {tally}");
    }

    /// <summary>Whether a refusal is Passenger's, for what the form's code holds, rather than Windows Forms' own.</summary>
    private static bool KeepsCode(Words refused) =>
        new[] { Refusals.SetNowhere(Words.Verbatim("x")), Refusals.AddedNowhere(Words.Verbatim("x")), Refusals.KeptAsWritten(Words.Verbatim("x")), Refusals.StillUsedUnread(Words.Verbatim("x")), Refusals.FormFileKept(Words.Verbatim("x")) }.Any(own => refused.English.EndsWith(own.English[(own.English.LastIndexOf("x ", StringComparison.Ordinal) + 1)..], StringComparison.Ordinal));

    private static int Given(string variable, int otherwise) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } given ? int.Parse(given, CultureInfo.InvariantCulture) : otherwise;

    /// <summary>An edit as a person makes one, of any component of the design shown.</summary>
    private DesignEdit Any(Random random)
    {
        List<DesignedBox> all = [.. design.Components.Where(c => c.Field.Length > 0)];
        List<DesignedBox> controls = [.. all.Where(c => c.Control && c.Type != "TabPage")];
        T One<T>(IReadOnlyList<T> of) => of[random.Next(of.Count)];
        string holder = One([string.Empty, .. all.Where(c => c.Holds).Select(c => c.Field)]);
        DesignEdit add = new(DesignEditKinds.Add) { Type = "System.Windows.Forms." + One(["Button", "Label", "ListView", "DataGridView", "TableLayoutPanel", "Panel", "ComboBox"]), Parent = holder };
        if (controls.Count == 0)
        {
            return add;
        }
        DesignedBox control = One(controls);
        DesignedBox any = One(all);
        (string Type, string Member, string Item)[] lists =
        [
            ("ListView", "Columns", "ColumnHeader"), ("DataGridView", "Columns", "DataGridViewTextBoxColumn"), ("MenuStrip", "Items", "ToolStripMenuItem"), ("TabControl", "TabPages", "TabPage"),
        ];
        DesignEdit Set(string component, string member, string text) => new(DesignEditKinds.Set) { Components = [component], Member = member, Text = text };
        DesignEdit Together(IReadOnlyList<DesignedBox> chosen) => new DesignEdit[]
        {
            Set(string.Empty, "Text", $"Alike {random.Next(100)}"), Set(string.Empty, "Enabled", "False"), Set(string.Empty, "Font.Bold", "True"), Set(string.Empty, "Font", "Consolas, 11pt"), Set(string.Empty, "BackColor", "Red"),
            Set(string.Empty, "Anchor.Right", "True"), Set(string.Empty, "Dock", "Top"), Set(string.Empty, "Size.Width", "60"), Set(string.Empty, "Location", "5, 9"), Set(string.Empty, "Locked", "True"),
            new(DesignEditKinds.Reset) { Member = "Text" }, new(DesignEditKinds.Reset) { Member = "Font" },
        }[random.Next(12)] with { Components = [.. chosen.Select(c => c.Field)] };
        return random.Next(18) switch
        {
            16 or 17 when controls.Where(FormArranging.Joins).GroupBy(c => c.Parent).Where(g => g.Count() > 1).ToList() is { Count: > 0 } neighbours =>
                Together([.. One(neighbours).OrderBy(_ => random.Next()).Take(random.Next(2, 5))]),
            0 or 1 => new DesignEdit(DesignEditKinds.Move) { Components = [control.Field], X = random.Next(1, 20), Y = random.Next(-5, 20) },
            2 => new DesignEdit(DesignEditKinds.Resize) { Components = [control.Field], X = (int)control.X, Y = (int)control.Y, Width = (int)control.Width + 11, Height = (int)control.Height + 7 },
            3 or 4 => new DesignEdit(DesignEditKinds.Delete) { Components = [any.Field] },
            5 => new DesignEdit(random.Next(2) == 0 ? DesignEditKinds.Front : DesignEditKinds.Back) { Components = [control.Field] },
            6 => Set(any.Field, "Text", $"Words {random.Next(100)}"),
            7 => Set(control.Field, "Enabled", "False"),
            8 => new DesignEdit(DesignEditKinds.Reset) { Components = [any.Field], Member = "Text" },
            9 or 10 when lists.Where(l => all.Any(c => c.Type == l.Type)).ToList() is { Count: > 0 } held && One(held) is var (type, member, item) =>
                new DesignEdit(DesignEditKinds.AddItem) { Components = [One(all.Where(c => c.Type == type).ToList()).Field], Member = member, Type = "System.Windows.Forms." + item },
            11 when all.Where(c => c.Type == "ComboBox").ToList() is { Count: > 0 } combos => new DesignEdit(DesignEditKinds.Items) { Components = [One(combos).Field], Member = "Items", Text = $"One\nItem {random.Next(100)}" },
            12 when all.Where(c => c.Places > 1).ToList() is { Count: > 0 } placed => new DesignEdit(DesignEditKinds.Order) { Components = [One(placed).Field], X = random.Next(2) == 0 ? -1 : 1 },
            13 when all.Where(c => c.Type == "TableLayoutPanel").ToList() is { Count: > 0 } tables => Set(One(tables).Field, "ColumnCount", random.Next(1, 6).ToString(CultureInfo.InvariantCulture)),
            14 when random.Next(3) == 0 => Set(string.Empty, "Localizable", "True"),
            14 => Set(string.Empty, "Font", $"Segoe UI, {random.Next(8, 13)}pt"),
            _ => add,
        };
    }

    /// <summary>The design of a designer file's text, drawn; its frame and components in words to compare.</summary>
    private string Drawn(string text)
    {
        texts[file] = text;
        texts.TryAdd(code, RandomDesigns.Code);
        if (!design.Running)
        {
            Ui.Await(design.StartAsync(), "the designer to start", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => design.Frame is not null, () => $"the form to be drawn, not {design.Status.English}", TimeSpan.FromMinutes(1));
            return Shown();
        }
        return Afresh(() => IdeErrors.Observe(design.UpdateAsync()));
    }

    /// <summary>The next design drawn once <paramref name="asked"/> asks for it.</summary>
    private string Afresh(Action asked)
    {
        Bitmap? last = design.Frame;
        asked();
        return After(last);
    }

    /// <summary>The design drawn after a frame, whether it has come yet or not.</summary>
    private string After(Bitmap? last)
    {
        Ui.WaitFor(() => !ReferenceEquals(design.Frame, last), () => $"the form to be drawn again, not {design.Status.English}", TimeSpan.FromSeconds(30));
        return Shown();
    }

    /// <summary>The design shown, to compare: its controls in the order they stand in, the rest (a list's columns) by name, and
    /// its picture.</summary>
    private string Shown()
    {
        using MemoryStream png = new();
        design.Frame!.Save(png, PngBitmapEncoderOptions.Default);
        return string.Concat(design.Components.OrderBy(c => c.Control ? string.Empty : c.Field, StringComparer.Ordinal).Select(c => JsonSerializer.Serialize(c) + "\n"))
            + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png.ToArray()));
    }

    /// <summary>The components drawn, by their fields, and how many statements the drawing could not make.</summary>
    private sealed record Drawing(IReadOnlyDictionary<string, DesignedBox> Boxes, int Notes);

    private Drawing Now() => new(design.Components.GroupBy(c => c.Field).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal), design.Notes.Count);

    /// <summary>An edit made and written, held to what every edit holds to: the form compiles, the lines not read stand, and it
    /// is drawn from its file with every component it declares, as whole as before. The designer file after it, or why it was
    /// refused, nothing written.</summary>
    private (string After, Words? Refused, Drawing Was, Drawing Now) Made(DesignEdit edit, string told)
    {
        Dictionary<string, string> was = new(texts, PathNames.Comparer);
        if (edit.Kind is DesignEditKinds.Set or DesignEditKinds.Reset or DesignEditKinds.Items or DesignEditKinds.Picture && edit.Components is [.., var chosen])
        {
            // The Properties window lists a component's properties, or what several share, before one is given a value there.
            design.Inspect(chosen, [.. edit.Components.SkipLast(1)]);
            Ui.WaitFor(() => design.Inspected == chosen && design.Properties.Count > 0, () => $"{told}: {chosen}'s properties to be listed, not {design.Status.English}", TimeSpan.FromSeconds(30));
        }
        Drawing before = Now();
        DesignEdited done = Ui.Await(design.EditAsync(edit, Words.Verbatim("Edit"), (_, changes) => Task.FromResult(Written(changes))), $"{told} to be made", TimeSpan.FromSeconds(40));
        (noted, place) = (done.Noted, done.Place);
        Afresh(() => IdeErrors.Observe(design.UpdateAsync()));
        Drawing after = Now();
        if (done.Refused is not null)
        {
            Assert.True(was.Count == texts.Count && was.All(t => texts[t.Key] == t.Value), $"{told} was refused ({done.Refused.English}) and wrote all the same");
            return (texts[file], done.Refused, before, after);
        }
        string written = $"Written:\n{Difference(was[file], texts[file])}\n{texts[file]}";
        Assert.True(Errors() is not { Length: > 0 }, $"{told}: the form no longer compiles: {Errors()}\n{written}");
        Assert.True(after.Notes <= before.Notes, $"{told}: the designer no longer makes all it did of the form: {string.Join(" | ", design.Notes.Select(n => n.English))}\n{written}");
        string[] lost = [.. Declared(was[file]).Where(f => before.Boxes.ContainsKey(f)).Intersect(Declared(texts[file])).Concat(Declared(texts[file]).Except(Declared(was[file]))).Where(f => f != "components" && !after.Boxes.ContainsKey(f))];
        Assert.True(lost.Length == 0, $"{told}: {string.Join(", ", lost)} declared and not drawn.\n{written}");
        return (texts[file], null, before, after);
    }

    private static IEnumerable<string> Declared(string text) => DesignerCode.Read(text, RandomDesigns.Class)!.Fields.Select(f => f.Name);

    private string Edited(DesignEdit edit, string told)
    {
        string before = texts[file];
        (string after, Words? refused, Drawing was, Drawing now) = Made(edit, told);
        Assert.True(refused is null, $"{told} was refused: {refused?.English}");
        Meant(before, after, edit, told, was, now);
        return after;
    }

    private void Refused(DesignEdit edit, string told)
    {
        Words? refused = Made(edit, told).Refused;
        Assert.True(refused is not null && KeepsCode(refused), $"{told} was {(refused is null ? "written" : $"refused, but not for the code it would lose: {refused.English}")}");
    }

    /// <summary>What an edit wrote: each line it took out or made names what it was made to, what that holds or lies in, or
    /// what it made; no line the designer doesn't read is among them; and it is drawn as meant, a control moved by as much as
    /// it was, every other where it stood.</summary>
    private static void Meant(string before, string after, DesignEdit edit, string told, Drawing was, Drawing now)
    {
        DesignerSource source = DesignerCode.Read(before, RandomDesigns.Class)!;
        DesignerSource read = DesignerCode.Read(after, RandomDesigns.Class)!;
        HashSet<string> gone = [.. source.Fields.Select(f => f.Name).Except(read.Fields.Select(f => f.Name))];
        // What the edit is of was drawn, so read; and a line adding several, one of them taken out, stands with the others, whatever the designer makes of them.
        List<int> unread = [.. RandomDesigns.Unread(source).Where(i => !(source.Statements[i] is { Act: DesignerAct.Assign } set && edit.Components.Contains(set.Target)) && (source.Statements[i] is not { Act: DesignerAct.Call, Arguments: [{ Kind: DesignerValueKinds.Array }] } adding || !adding.Names().Any(gone.Contains)
            || !read.Statements.Any(s => s.Target == adding.Target && s.Member == adding.Member && s.Names().SequenceEqual(adding.Names().Where(n => !gone.Contains(n))))))];
        string? lost = RandomDesigns.Lost(before, source, after, read, unread, gone);
        Assert.True(lost is null, $"{told}: {lost}\n{Difference(before, after)}");
        if (edit.Components is [""])
        {
            return;
        }
        HashSet<string> about = [.. edit.Components, .. gone, .. Locals(source).Except(Locals(read)), .. Locals(read).Except(Locals(source)), .. read.Fields.Select(f => f.Name).Except(source.Fields.Select(f => f.Name)), .. edit.Parent is { Length: > 0 } parent ? [parent] : Array.Empty<string>()];
        // What a control holds is laid out with it, and what holds a component, up to the form, lists it; what stands beside it is neither.
        HashSet<string> within = [.. about];
        for (int count = 0; count != within.Count + about.Count;)
        {
            count = within.Count + about.Count;
            foreach (DesignerStatement statement in source.Statements.Concat(read.Statements).Where(s => s is { Act: DesignerAct.Call, Target.Length: > 0 }))
            {
                List<string> given = [.. (statement.Arguments ?? []).SelectMany(a => a.Names())];
                if (statement.Member!.EndsWith("Controls.Add", StringComparison.Ordinal) && within.Contains(statement.Target))
                {
                    within.UnionWith(given);
                }
                if (given.Any(about.Contains))
                {
                    about.Add(statement.Target);
                }
            }
        }
        about.UnionWith(within);
        List<string> had = RandomDesigns.Statements(before, source);
        List<string> has = RandomDesigns.Statements(after, read);
        // What is docked or anchored, a strip, a tab's page, and what lies in them, its holder places, anew as another beside it comes, goes or moves.
        HashSet<string> laid = [.. source.Fields.Where(f => f.Type.EndsWith("Strip", StringComparison.Ordinal) || f.Type.Contains("ToolStrip", StringComparison.Ordinal) || f.Type.EndsWith("TabPage", StringComparison.Ordinal)).Select(f => f.Name),
            .. source.Statements.Where(s => s is { Act: DesignerAct.Assign, Member: "Dock" or "Anchor" }).Select(s => s.Target)];
        while (source.Statements.Where(s => s.Member?.EndsWith("Controls.Add", StringComparison.Ordinal) == true && laid.Contains(s.Target)).SelectMany(s => s.Arguments!).SelectMany(a => a.Names()).FirstOrDefault(n => !laid.Contains(n)) is { } inside)
        {
            laid.Add(inside);
        }
        // A control a table holds stands in its cell.
        HashSet<string> arranged = [.. source.Statements.Where(s => s is { Act: DesignerAct.Call, Member: "Controls.Add" } && s.Target.StartsWith("table", StringComparison.Ordinal)).SelectMany(s => s.Arguments!).SelectMany(a => a.Names())];
        // A line adding several to one collection, written again without one or in another order, is the line that named it.
        HashSet<(string, string?)> filling = [.. source.Statements.Where(s => s is { Act: DesignerAct.Call, Arguments: [{ Kind: DesignerValueKinds.Array }] } && s.Names().Any(about.Contains)).Select(s => (s.Target, s.Member))];
        bool About(DesignerStatement statement) => statement.Names().Any(about.Contains) || statement.Act == DesignerAct.Call && filling.Contains((statement.Target, statement.Member)) || statement is { Act: DesignerAct.Assign, Member: "Location" or "Size" } && laid.Contains(statement.Target) || statement.Act == DesignerAct.Call && statement.Target.Length == 0
            && (statement.Member!.EndsWith("Layout", StringComparison.Ordinal) || edit.Kind is DesignEditKinds.Front or DesignEditKinds.Back) || statement is { Act: DesignerAct.Other, Target.Length: > 0 };
        IEnumerable<string> stray = has.Except(had).Where(t => !About(read.Statements[has.IndexOf(t)])).Concat(had.Except(has).Where(t => !About(source.Statements[had.IndexOf(t)])));
        Assert.True(!stray.Any(), $"{told}: lines nothing asked for were written or taken out: {string.Join(" | ", stray)}\n{Difference(before, after)}");

        string Place(DesignedBox box) => box.Laid is { } at ? $"{at.X},{at.Y} {at.Width}x{at.Height}" : "nowhere";
        string[] moved = [.. was.Boxes.Where(b => b.Key.Length > 0 && !about.Contains(b.Key) && !laid.Contains(b.Key) && now.Boxes.TryGetValue(b.Key, out DesignedBox? box) && Place(box) != Place(b.Value))
            .Select(b => $"{b.Key} from {Place(b.Value)} to {Place(now.Boxes[b.Key])}")];
        Assert.True(moved.Length == 0, $"{told}: what the edit left alone is drawn elsewhere: {string.Join(", ", moved)}\n{Difference(before, after)}\n{after}");
        if (edit is { Kind: DesignEditKinds.Move, Components: [var one] } && was.Boxes[one].Laid is { } from && now.Boxes[one].Laid is { } to
            && !source.Statements.Any(s => s is { Act: DesignerAct.Assign, Member: "Dock" } && s.Target == one) && !arranged.Contains(one))
        {
            Assert.True((to.X, to.Y) == (from.X + edit.X, from.Y + edit.Y), $"{told}: {one} went from {from.X},{from.Y} to {to.X},{to.Y}, not by {edit.X},{edit.Y}\n{Difference(before, after)}\n{after}");
        }
    }

    private static IEnumerable<string> Locals(DesignerSource source) => source.Statements.Where(s => s is { Act: DesignerAct.Other, Target.Length: > 0 }).Select(s => s.Target);

    private static string Difference(string before, string after)
    {
        string[] had = before.Split('\n');
        string[] has = after.Split('\n');
        string lines = string.Join('\n', had.Except(has).Select(l => $"- {l.Trim()}").Concat(has.Except(had).Select(l => $"+ {l.Trim()}")));
        return lines.Length > 0 ? lines : $"The same lines in another order:\n{before}\nthen:\n{after}";
    }

    private Words? Written(IReadOnlyList<XamlFileChange> changes)
    {
        foreach (XamlFileChange change in changes)
        {
            string text = change.Made ?? texts[change.Path];
            foreach (TextEdit edit in (change.Edits?.Invoke(text) ?? []).OrderByDescending(e => e.Start))
            {
                text = text[..edit.Start] + edit.Text + text[(edit.Start + edit.Length)..];
            }
            texts[change.Path] = text;
        }
        return null;
    }

    /// <summary>The compiler's errors of the form's two files as the test holds them, against the frameworks on this machine, or
    /// the Windows Forms carried beside the app where the machine has none.</summary>
    private string Errors()
    {
        string usings = string.Concat(FormDesign.ImplicitUsings.Select(u => $"global using {u};\n"));
        CSharpCompilation compiled = CSharpCompilation.Create("App", [.. new[] { usings, texts[file], texts[code] }.Select(t => CSharpSyntaxTree.ParseText(t))], References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        return string.Join(" | ", compiled.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Distinct().Take(5));
    }

    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(() =>
    {
        string core = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        string desktop = !OperatingSystem.IsWindows() ? Path.Combine(AppContext.BaseDirectory, "winforms") : VersionOrder.Newest(Directory.EnumerateDirectories(Path.Combine(core, "..", "..", FrameworkNames.WindowsDesktop)))
            ?? throw new InvalidOperationException("This machine has no Windows Desktop runtime beside the tests' own");
        List<MetadataReference> found = [];
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (string assembly in new[] { desktop, core }.SelectMany(f => Directory.EnumerateFiles(f, "*.dll")))
        {
            try
            {
                AssemblyName.GetAssemblyName(assembly);
                if (names.Add(Path.GetFileName(assembly)))
                {
                    found.Add(MetadataReference.CreateFromFile(assembly));
                }
            }
            catch (BadImageFormatException)
            {
                // A native library beside the managed ones.
            }
        }
        return found;
    });

    /// <summary>A form of the .NET Framework's designer as .NET's writes the same.</summary>
    private static string Short(string text) => text.Replace("((System.Windows.Forms.ColumnHeader)(new System.Windows.Forms.ColumnHeader()))", "new ColumnHeader()", StringComparison.Ordinal)
        .Replace("this.", string.Empty, StringComparison.Ordinal).Replace("System.Windows.Forms.", string.Empty, StringComparison.Ordinal).Replace("System.Drawing.", string.Empty, StringComparison.Ordinal);

    private static string Flat(string text) => string.Join(' ', text.Split('\n').Select(l => l.Trim()));

    /// <summary>The statements of a text that hold some words, each whole with its indentation and its line break.</summary>
    private static List<string> Lines(string text, string words)
    {
        DesignerSource source = DesignerCode.Read(text, RandomDesigns.Class)!;
        return [.. source.Layout.Statements.Where(s => text[s.Start..s.End].Contains(words, StringComparison.Ordinal)).Select(s => text[TextNavigation.LineStart(text, s.Start)..TextNavigation.NextLineStart(text, s.End)])];
    }

    private static string Resx(string data) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <root>
          <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
          <resheader name="version"><value>2.0</value></resheader>
          <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
          <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
          {data}
        </root>
        """;
}
