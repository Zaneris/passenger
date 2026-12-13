using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.TestTables;
using Passenger.Text;
using Passenger.Workspace.WinForms;

namespace Passenger.UnitTests.Languages;

/// <summary>A Windows Forms design's model, with no Windows Forms underneath: a form's designer code read into it and written
/// back by its one serializer as the designer wrote it, byte for byte, in .NET's style and in .NET Framework's; and its edits
/// (a move, a resize, a delete, an order) written into the file as the classic designer writes them.</summary>
public sealed class WinFormsDesignModelTests
{
    [Fact]
    public void A_design_is_written_back_as_its_designer_writes_it()
    {
        Cases.All(
            ("the template's form, a form of .NET's designer and one of every kind of control and layout panel of .NET Framework's are written again byte for byte",
                WrittenAgain),
            ("an arrow's move, a resize, Bring to Front and Send to Back write only the lines they change, a new property at its place by name", Placed),
            ("a delete takes a control's every line, its section's comment and its field, and what it holds, and a holder left empty its layout's brackets",
                Deleted));
    }

    private static void WrittenAgain()
    {
        foreach ((string text, string cls) in (ReadOnlySpan<(string, string)>)[(Template, "Company.WinFormsApplication1.Form1"), (Tree, "FormsTreeApp.MainForm"), (Every, "Shop.EveryControl")])
        {
            DesignerSource source = DesignerCode.Read(text, cls) ?? throw new InvalidOperationException($"{cls}'s designer code was not read");
            FormModel model = new(source.Statements, source.Fields, source.Layout.Qualified);
            IReadOnlyList<string> written = model.Code.Method(source.Statements) ?? throw new InvalidOperationException($"{cls} has a statement no designer writes");
            string body = text[source.Layout.BodyStart..source.Layout.BodyEnd];
            string indent = TextNavigation.IndentOf(text, source.Layout.Statements[0].Start);
            string[] lines = [.. body.Split('\n')[1..^1].Select(l => l.StartsWith(indent, StringComparison.Ordinal) ? l[indent.Length..] : l)];
            Assert.Equal(lines, written);
            // The container's field is the template's, never the designer's.
            for (int i = 0; i < source.Fields.Count; i++)
            {
                if (source.Fields[i].Name == FormModel.Container)
                {
                    continue;
                }
                (int start, int end, _, _) = source.Layout.Fields[i];
                Assert.Equal(text[start..end], FormCode.Field(source.Fields[i]));
            }
        }
    }

    private static void Placed()
    {
        string moved = Edited(Tree, model => FormEdits.Move(model, ["Count"], 1, 0));
        Assert.Equal(Tree.Replace("Count.Location = new Point(12, 36);", "Count.Location = new Point(13, 36);"), moved);
        string sized = Edited(Tree, model => FormEdits.Resize(model, "Count", 12, 36, 100, 31));
        Assert.Equal(Tree.Replace("Count.Size = new Size(100, 30);", "Count.Size = new Size(100, 31);"), sized);
        Assert.Null(FormEdits.Resize(Model(Tree), "Counter", 124, 43, 120, 20));
        string anchored = Edited(Tree, model => FormEdits.Given(model, "Count", "Anchor", new DesignerValue(DesignerValueKinds.Name) { Name = "AnchorStyles.Bottom" }));
        Assert.Equal(Tree.Replace("        Count.Location = new Point(12, 36);\n", "        Count.Anchor = AnchorStyles.Bottom;\n        Count.Location = new Point(12, 36);\n"), anchored);
        string front = Edited(Tree, model => FormEdits.Order(model, "Count", front: true));
        Assert.Equal(Tree.Replace("        Controls.Add(Count);\n", string.Empty).Replace("        Controls.Add(List);\n", "        Controls.Add(Count);\n        Controls.Add(List);\n"), front);
        string back = Edited(Tree, model => FormEdits.Order(model, "List", front: false));
        Assert.Equal(Tree.Replace("        Controls.Add(List);\n", string.Empty).Replace("        Controls.Add(Strip);\n", "        Controls.Add(Strip);\n        Controls.Add(List);\n"), back);
        string qualified = Edited(Every, model => FormEdits.Move(model, ["title"], -2, 5), "Shop.EveryControl");
        Assert.Equal(Every.Replace("this.title.Location = new System.Drawing.Point(252, 62);", "this.title.Location = new System.Drawing.Point(250, 67);"), qualified);
        Assert.Null(FormEdits.Move(Model(Every, "Shop.EveryControl"), ["button"], 1, 1));
    }

    private static void Deleted()
    {
        string deleted = Edited(Tree, model => FormEdits.Delete(model, ["Count"]));
        string expected = Tree.Replace("        Count = new Button();\n", string.Empty)
            .Replace("        // \n        // Count\n        // \n        Count.Location = new Point(12, 36);\n        Count.Name = \"Count\";\n        Count.Size = new Size(100, 30);\n"
                + "        Count.TabIndex = 1;\n        Count.Text = \"Count\";\n        Count.UseVisualStyleBackColor = true;\n        Count.Click += OnCount;\n", string.Empty)
            .Replace("        Controls.Add(Count);\n", string.Empty).Replace("    private Button Count;\n", string.Empty);
        Assert.Equal(expected, deleted);
        string emptied = Edited(Tree, model => FormEdits.Delete(model, ["Bold"]));
        Assert.DoesNotContain("Inside", emptied);
        Assert.DoesNotContain("Bold", emptied);
        string inner = Edited(Tree, model => FormEdits.Delete(model, ["Inside"]));
        Assert.DoesNotContain("Bold.SuspendLayout();", inner);
        Assert.DoesNotContain("Bold.ResumeLayout(false);", inner);
        Assert.Contains("        Bold.Font = new Font(\"Segoe UI\", 9F, FontStyle.Bold);\n", inner);
        string table = Edited(Every, model => FormEdits.Delete(model, ["table"]), "Shop.EveryControl");
        Assert.DoesNotContain("table", table);
        Assert.DoesNotContain("radio", table);
        Assert.DoesNotContain("this.split.Panel1.SuspendLayout();", table);
        Assert.Contains("this.split.Panel2.SuspendLayout();", table);
        Assert.Null(FormEdits.Delete(Model(Every, "Shop.EveryControl"), ["page"]));
        string grid = Edited(Every, model => FormEdits.Delete(model, ["grid"]), "Shop.EveryControl");
        Assert.DoesNotContain("nameColumn", grid);
        Assert.DoesNotContain("this.grid", grid);
        Assert.Contains("this.page.Controls.Add(this.picture);", grid);
    }

    private static FormModel Model(string text, string cls = "FormsTreeApp.MainForm")
    {
        DesignerSource source = DesignerCode.Read(text, cls) ?? throw new InvalidOperationException($"{cls}'s designer code was not read");
        return new FormModel(source.Statements, source.Fields, source.Layout.Qualified);
    }

    /// <summary>A form's text with an edit of its model written into it.</summary>
    private static string Edited(string text, Func<FormModel, IReadOnlyList<DesignerChange>?> edit, string cls = "FormsTreeApp.MainForm")
    {
        DesignerSource source = DesignerCode.Read(text, cls) ?? throw new InvalidOperationException($"{cls}'s designer code was not read");
        IReadOnlyList<DesignerChange> changes = edit(new FormModel(source.Statements, source.Fields, source.Layout.Qualified))
            ?? throw new InvalidOperationException("The model left the edit to the drawing's designer");
        return TextEdit.Applied(text, DesignerWriter.Edits(text, source, changes));
    }

    /// <summary>The form of `dotnet new winforms`, as its template writes it.</summary>
    private const string TemplateWritten = """
        namespace Company.WinFormsApplication1;

        partial class Form1
        {
            /// <summary>
            ///  Required designer variable.
            /// </summary>
            private System.ComponentModel.IContainer components = null;

            #region Windows Form Designer generated code

            /// <summary>
            ///  Required method for Designer support - do not modify
            ///  the contents of this method with the code editor.
            /// </summary>
            private void InitializeComponent()
            {
                components = new System.ComponentModel.Container();
                AutoScaleMode = AutoScaleMode.Font;
                ClientSize = new Size(800, 450);
                Text = "Form1";
            }

            #endregion
        }

        """;

    /// <summary>A form of a menu, a button, labels, a box, a panel holding a label and a list, as .NET's designer writes it.</summary>
    private const string TreeWritten = """
        namespace FormsTreeApp;

        partial class MainForm
        {
            private System.ComponentModel.IContainer components = null;

            #region Windows Form Designer generated code

            private void InitializeComponent()
            {
                Strip = new MenuStrip();
                HelpItem = new ToolStripMenuItem();
                Count = new Button();
                Counter = new Label();
                NameBox = new TextBox();
                Bold = new Panel();
                Inside = new Label();
                List = new ListBox();
                Strip.SuspendLayout();
                Bold.SuspendLayout();
                SuspendLayout();
                //
                // Strip
                //
                Strip.Items.AddRange(new ToolStripItem[] { HelpItem });
                Strip.Location = new Point(0, 0);
                Strip.Name = "Strip";
                Strip.Size = new Size(480, 24);
                Strip.TabIndex = 0;
                //
                // HelpItem
                //
                HelpItem.Name = "HelpItem";
                HelpItem.Size = new Size(44, 20);
                HelpItem.Text = "Help";
                HelpItem.Click += OnHelp;
                //
                // Count
                //
                Count.Location = new Point(12, 36);
                Count.Name = "Count";
                Count.Size = new Size(100, 30);
                Count.TabIndex = 1;
                Count.Text = "Count";
                Count.UseVisualStyleBackColor = true;
                Count.Click += OnCount;
                //
                // Counter
                //
                Counter.AutoSize = true;
                Counter.Location = new Point(124, 43);
                Counter.Name = "Counter";
                Counter.Size = new Size(94, 15);
                Counter.TabIndex = 2;
                Counter.Text = "Not clicked yet";
                //
                // NameBox
                //
                NameBox.Location = new Point(12, 80);
                NameBox.Name = "NameBox";
                NameBox.Size = new Size(200, 23);
                NameBox.TabIndex = 3;
                NameBox.KeyDown += OnNameKey;
                //
                // Bold
                //
                Bold.Controls.Add(Inside);
                Bold.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
                Bold.Location = new Point(12, 116);
                Bold.Name = "Bold";
                Bold.Size = new Size(200, 40);
                Bold.TabIndex = 5;
                //
                // Inside
                //
                Inside.AutoSize = true;
                Inside.Location = new Point(3, 10);
                Inside.Name = "Inside";
                Inside.Size = new Size(120, 15);
                Inside.TabIndex = 0;
                Inside.Text = "Bold as its panel";
                //
                // List
                //
                List.FormattingEnabled = true;
                List.ItemHeight = 15;
                List.Location = new Point(12, 168);
                List.Name = "List";
                List.Size = new Size(200, 94);
                List.TabIndex = 6;
                //
                // MainForm
                //
                AutoScaleDimensions = new SizeF(7F, 15F);
                AutoScaleMode = AutoScaleMode.Font;
                ClientSize = new Size(480, 280);
                Controls.Add(List);
                Controls.Add(Bold);
                Controls.Add(NameBox);
                Controls.Add(Counter);
                Controls.Add(Count);
                Controls.Add(Strip);
                MainMenuStrip = Strip;
                Name = "MainForm";
                Text = "Forms Tree App";
                Strip.ResumeLayout(false);
                Strip.PerformLayout();
                Bold.ResumeLayout(false);
                Bold.PerformLayout();
                ResumeLayout(false);
                PerformLayout();
            }

            #endregion

            private MenuStrip Strip;
            private ToolStripMenuItem HelpItem;
            private Button Count;
            private Label Counter;
            private TextBox NameBox;
            private Panel Bold;
            private Label Inside;
            private ListBox List;
        }

        """;

    /// <summary>A form of every kind of control and layout panel, as .NET Framework's designer writes it (CodeDOM's C#): a
    /// split container's panels, a table and a flow layout, a menu, tabs, a grid's columns, a tray's timer, a picture from the
    /// form's resources, flags, colours, a font and handlers; CodeDOM ends a line it breaks flags at with a space.</summary>
    private static readonly string Every = AsWritten(EveryWritten);

    private static readonly string Tree = AsWritten(TreeWritten);

    private static readonly string Template = AsWritten(TemplateWritten);

    /// <summary>A form's code with the spaces CodeDOM ends lines with: an empty comment's, and one ending flags it breaks.</summary>
    private static string AsWritten(string text) =>
        text.Replace("//\n", "// \n", StringComparison.Ordinal).Replace("AnchorStyles.Left)\n", "AnchorStyles.Left) \n", StringComparison.Ordinal);

    private const string EveryWritten = """
        namespace Shop
        {
            partial class EveryControl
            {
                private System.ComponentModel.IContainer components = null;

                #region Windows Form Designer generated code

                private void InitializeComponent()
                {
                    this.components = new System.ComponentModel.Container();
                    System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(EveryControl));
                    this.menu = new System.Windows.Forms.MenuStrip();
                    this.fileItem = new System.Windows.Forms.ToolStripMenuItem();
                    this.split = new System.Windows.Forms.SplitContainer();
                    this.table = new System.Windows.Forms.TableLayoutPanel();
                    this.check = new System.Windows.Forms.CheckBox();
                    this.radio = new System.Windows.Forms.RadioButton();
                    this.flow = new System.Windows.Forms.FlowLayoutPanel();
                    this.button = new System.Windows.Forms.Button();
                    this.combo = new System.Windows.Forms.ComboBox();
                    this.number = new System.Windows.Forms.NumericUpDown();
                    this.tabs = new System.Windows.Forms.TabControl();
                    this.page = new System.Windows.Forms.TabPage();
                    this.grid = new System.Windows.Forms.DataGridView();
                    this.nameColumn = new System.Windows.Forms.DataGridViewTextBoxColumn();
                    this.picture = new System.Windows.Forms.PictureBox();
                    this.title = new System.Windows.Forms.Label();
                    this.status = new System.Windows.Forms.StatusStrip();
                    this.timer = new System.Windows.Forms.Timer(this.components);
                    this.menu.SuspendLayout();
                    ((System.ComponentModel.ISupportInitialize)(this.split)).BeginInit();
                    this.split.Panel1.SuspendLayout();
                    this.split.Panel2.SuspendLayout();
                    this.split.SuspendLayout();
                    this.table.SuspendLayout();
                    this.flow.SuspendLayout();
                    ((System.ComponentModel.ISupportInitialize)(this.number)).BeginInit();
                    this.tabs.SuspendLayout();
                    this.page.SuspendLayout();
                    ((System.ComponentModel.ISupportInitialize)(this.grid)).BeginInit();
                    ((System.ComponentModel.ISupportInitialize)(this.picture)).BeginInit();
                    this.SuspendLayout();
                    //
                    // menu
                    //
                    this.menu.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
                    this.fileItem});
                    this.menu.Location = new System.Drawing.Point(0, 0);
                    this.menu.Name = "menu";
                    this.menu.Size = new System.Drawing.Size(800, 24);
                    this.menu.TabIndex = 0;
                    this.menu.Text = "menuStrip1";
                    //
                    // fileItem
                    //
                    this.fileItem.Name = "fileItem";
                    this.fileItem.Size = new System.Drawing.Size(37, 20);
                    this.fileItem.Text = "&File";
                    //
                    // split
                    //
                    this.split.Dock = System.Windows.Forms.DockStyle.Fill;
                    this.split.Location = new System.Drawing.Point(0, 24);
                    this.split.Name = "split";
                    //
                    // split.Panel1
                    //
                    this.split.Panel1.Controls.Add(this.table);
                    //
                    // split.Panel2
                    //
                    this.split.Panel2.Controls.Add(this.tabs);
                    this.split.Panel2.Controls.Add(this.flow);
                    this.split.Size = new System.Drawing.Size(800, 404);
                    this.split.SplitterDistance = 266;
                    this.split.TabIndex = 1;
                    //
                    // table
                    //
                    this.table.ColumnCount = 2;
                    this.table.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
                    this.table.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
                    this.table.Controls.Add(this.check, 0, 0);
                    this.table.Controls.Add(this.radio, 1, 0);
                    this.table.Dock = System.Windows.Forms.DockStyle.Fill;
                    this.table.Location = new System.Drawing.Point(0, 0);
                    this.table.Name = "table";
                    this.table.RowCount = 1;
                    this.table.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 50F));
                    this.table.Size = new System.Drawing.Size(266, 404);
                    this.table.TabIndex = 0;
                    //
                    // check
                    //
                    this.check.AutoSize = true;
                    this.check.Checked = true;
                    this.check.CheckState = System.Windows.Forms.CheckState.Checked;
                    this.check.Location = new System.Drawing.Point(3, 3);
                    this.check.Name = "check";
                    this.check.Size = new System.Drawing.Size(80, 17);
                    this.check.TabIndex = 0;
                    this.check.Text = "checkBox1";
                    this.check.UseVisualStyleBackColor = true;
                    this.check.CheckedChanged += new System.EventHandler(this.OnChecked);
                    //
                    // radio
                    //
                    this.radio.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
                    | System.Windows.Forms.AnchorStyles.Right)));
                    this.radio.Location = new System.Drawing.Point(136, 3);
                    this.radio.Name = "radio";
                    this.radio.Size = new System.Drawing.Size(127, 17);
                    this.radio.TabIndex = 1;
                    this.radio.TabStop = true;
                    this.radio.Text = "Don\'t \"stop\"";
                    this.radio.UseVisualStyleBackColor = true;
                    //
                    // flow
                    //
                    this.flow.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(255)))), ((int)(((byte)(128)))), ((int)(((byte)(0)))));
                    this.flow.Controls.Add(this.button);
                    this.flow.Controls.Add(this.combo);
                    this.flow.Controls.Add(this.number);
                    this.flow.Dock = System.Windows.Forms.DockStyle.Top;
                    this.flow.Location = new System.Drawing.Point(0, 0);
                    this.flow.Name = "flow";
                    this.flow.Size = new System.Drawing.Size(530, 100);
                    this.flow.TabIndex = 0;
                    //
                    // button
                    //
                    this.button.Font = new System.Drawing.Font("Microsoft Sans Serif", 12F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
                    this.button.Location = new System.Drawing.Point(3, 3);
                    this.button.Name = "button";
                    this.button.Size = new System.Drawing.Size(75, 23);
                    this.button.TabIndex = 0;
                    this.button.Text = "OK";
                    this.button.UseVisualStyleBackColor = true;
                    this.button.Click += new System.EventHandler(this.OnOk);
                    //
                    // combo
                    //
                    this.combo.FormattingEnabled = true;
                    this.combo.Items.AddRange(new object[] {
                    "One",
                    "Two"});
                    this.combo.Location = new System.Drawing.Point(84, 3);
                    this.combo.Name = "combo";
                    this.combo.Size = new System.Drawing.Size(121, 21);
                    this.combo.TabIndex = 1;
                    //
                    // number
                    //
                    this.number.DecimalPlaces = 2;
                    this.number.Location = new System.Drawing.Point(211, 3);
                    this.number.Maximum = new decimal(new int[] {
                    1000,
                    0,
                    0,
                    0});
                    this.number.Minimum = new decimal(new int[] {
                    5,
                    0,
                    0,
                    -2147483648});
                    this.number.Name = "number";
                    this.number.Size = new System.Drawing.Size(120, 20);
                    this.number.TabIndex = 2;
                    //
                    // tabs
                    //
                    this.tabs.Controls.Add(this.page);
                    this.tabs.Dock = System.Windows.Forms.DockStyle.Fill;
                    this.tabs.Location = new System.Drawing.Point(0, 100);
                    this.tabs.Name = "tabs";
                    this.tabs.SelectedIndex = 0;
                    this.tabs.Size = new System.Drawing.Size(530, 304);
                    this.tabs.TabIndex = 1;
                    //
                    // page
                    //
                    this.page.Controls.Add(this.title);
                    this.page.Controls.Add(this.picture);
                    this.page.Controls.Add(this.grid);
                    this.page.Location = new System.Drawing.Point(4, 22);
                    this.page.Name = "page";
                    this.page.Padding = new System.Windows.Forms.Padding(3);
                    this.page.Size = new System.Drawing.Size(522, 278);
                    this.page.TabIndex = 0;
                    this.page.Text = "tabPage1";
                    this.page.UseVisualStyleBackColor = true;
                    //
                    // grid
                    //
                    this.grid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
                    this.grid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
                    this.nameColumn});
                    this.grid.Location = new System.Drawing.Point(6, 6);
                    this.grid.Name = "grid";
                    this.grid.Size = new System.Drawing.Size(240, 150);
                    this.grid.TabIndex = 0;
                    //
                    // nameColumn
                    //
                    this.nameColumn.HeaderText = "Name";
                    this.nameColumn.Name = "nameColumn";
                    //
                    // picture
                    //
                    this.picture.Image = ((System.Drawing.Image)(resources.GetObject("picture.Image")));
                    this.picture.Location = new System.Drawing.Point(252, 6);
                    this.picture.Name = "picture";
                    this.picture.Size = new System.Drawing.Size(100, 50);
                    this.picture.TabIndex = 1;
                    this.picture.TabStop = false;
                    //
                    // title
                    //
                    this.title.AutoSize = true;
                    this.title.ForeColor = System.Drawing.SystemColors.HotTrack;
                    this.title.Location = new System.Drawing.Point(252, 62);
                    this.title.Name = "title";
                    this.title.Size = new System.Drawing.Size(27, 13);
                    this.title.TabIndex = 2;
                    this.title.Text = "Title";
                    //
                    // status
                    //
                    this.status.Location = new System.Drawing.Point(0, 428);
                    this.status.Name = "status";
                    this.status.Size = new System.Drawing.Size(800, 22);
                    this.status.TabIndex = 2;
                    this.status.Text = "statusStrip1";
                    //
                    // timer
                    //
                    this.timer.Interval = 250;
                    this.timer.Tick += new System.EventHandler(this.OnTick);
                    //
                    // EveryControl
                    //
                    this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
                    this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
                    this.ClientSize = new System.Drawing.Size(800, 450);
                    this.Controls.Add(this.split);
                    this.Controls.Add(this.status);
                    this.Controls.Add(this.menu);
                    this.MainMenuStrip = this.menu;
                    this.Name = "EveryControl";
                    this.Opacity = 0.95D;
                    this.Text = "Every Control";
                    this.Load += new System.EventHandler(this.EveryControl_Load);
                    this.menu.ResumeLayout(false);
                    this.menu.PerformLayout();
                    this.split.Panel1.ResumeLayout(false);
                    this.split.Panel2.ResumeLayout(false);
                    ((System.ComponentModel.ISupportInitialize)(this.split)).EndInit();
                    this.split.ResumeLayout(false);
                    this.table.ResumeLayout(false);
                    this.table.PerformLayout();
                    this.flow.ResumeLayout(false);
                    ((System.ComponentModel.ISupportInitialize)(this.number)).EndInit();
                    this.tabs.ResumeLayout(false);
                    this.page.ResumeLayout(false);
                    this.page.PerformLayout();
                    ((System.ComponentModel.ISupportInitialize)(this.grid)).EndInit();
                    ((System.ComponentModel.ISupportInitialize)(this.picture)).EndInit();
                    this.ResumeLayout(false);
                    this.PerformLayout();

                }

                #endregion

                private System.Windows.Forms.MenuStrip menu;
                private System.Windows.Forms.ToolStripMenuItem fileItem;
                private System.Windows.Forms.SplitContainer split;
                private System.Windows.Forms.TableLayoutPanel table;
                private System.Windows.Forms.CheckBox check;
                private System.Windows.Forms.RadioButton radio;
                private System.Windows.Forms.FlowLayoutPanel flow;
                private System.Windows.Forms.Button button;
                private System.Windows.Forms.ComboBox combo;
                private System.Windows.Forms.NumericUpDown number;
                private System.Windows.Forms.TabControl tabs;
                private System.Windows.Forms.TabPage page;
                private System.Windows.Forms.DataGridView grid;
                private System.Windows.Forms.DataGridViewTextBoxColumn nameColumn;
                private System.Windows.Forms.PictureBox picture;
                private System.Windows.Forms.Label title;
                private System.Windows.Forms.StatusStrip status;
                private System.Windows.Forms.Timer timer;
            }
        }

        """;
}
