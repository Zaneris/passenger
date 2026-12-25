namespace Passenger.TestTables;

/// <summary>Windows Forms forms as the designer writes them, which the design model's tests in both test projects read: one of
/// every kind of control and layout panel in .NET Framework's designer's style (CodeDOM's C#), as Windows Forms' own
/// serializers write it on .NET at 96 DPI (its sizes measured in Segoe UI, its fields declared in the order they are first
/// met), with the class and .resx that make it a form of a project. Linked into both test projects.</summary>
public static class DesignedForms
{
    /// <summary>The form of every control: a split container's panels, a table and a flow layout, a menu, tabs, a grid's
    /// columns, a tray's timer, a picture from the form's resources, flags, colours, a font and handlers.</summary>
    public static readonly string Every = AsWritten(EveryWritten);

    /// <summary>The form's own code, its handlers and its base.</summary>
    public const string EveryCode = """
        namespace Shop
        {
            public partial class EveryControl : System.Windows.Forms.Form
            {
                public EveryControl()
                {
                    InitializeComponent();
                }

                private void OnChecked(object? sender, System.EventArgs e)
                {
                }

                private void OnOk(object? sender, System.EventArgs e)
                {
                }

                private void OnTick(object? sender, System.EventArgs e)
                {
                }

                private void EveryControl_Load(object? sender, System.EventArgs e)
                {
                }
            }
        }

        """;

    /// <summary>The form's .resx: its picture, a PNG of one red pixel.</summary>
    public const string EveryResources = """
        <?xml version="1.0" encoding="utf-8"?>
        <root>
          <resheader name="resmimetype">
            <value>text/microsoft-resx</value>
          </resheader>
          <resheader name="version">
            <value>2.0</value>
          </resheader>
          <resheader name="reader">
            <value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
          </resheader>
          <resheader name="writer">
            <value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
          </resheader>
          <assembly alias="System.Drawing" name="System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a" />
          <data name="picture.Image" type="System.Drawing.Bitmap, System.Drawing" mimetype="application/x-microsoft.net.object.bytearray.base64">
            <value>
                iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==
        </value>
          </data>
        </root>
        """;

    /// <summary>A form holding nothing as .NET's designer writes one, of a class of FormsTreeApp's namespace: its designer
    /// file and its code.</summary>
    public static (string Designer, string Code) Blank(string form) =>
        ($"namespace FormsTreeApp;\n\npartial class {form}\n{{\n    private System.ComponentModel.IContainer components = null;\n\n    #region Windows Form Designer generated code\n\n"
            + $"    private void InitializeComponent()\n    {{\n        SuspendLayout();\n        // \n        // {form}\n        // \n        AutoScaleDimensions = new SizeF(7F, 15F);\n"
            + $"        AutoScaleMode = AutoScaleMode.Font;\n        ClientSize = new Size(400, 300);\n        Name = \"{form}\";\n        Text = \"{form}\";\n        ResumeLayout(false);\n    }}\n\n"
            + "    #endregion\n}\n",
            $"namespace FormsTreeApp;\n\npublic partial class {form} : Form\n{{\n    public {form}()\n    {{\n        InitializeComponent();\n    }}\n}}\n");

    /// <summary>A form of three buttons, an auto-sized label and a panel with a check box in it, none in line with another.</summary>
    public static readonly string Scattered = AsWritten("""
        namespace FormsTreeApp;

        partial class Scattered
        {
            private void InitializeComponent()
            {
                one = new Button();
                two = new Button();
                three = new Button();
                note = new Label();
                box = new Panel();
                inside = new CheckBox();
                box.SuspendLayout();
                SuspendLayout();
                //
                // one
                //
                one.Location = new Point(20, 20);
                one.Name = "one";
                one.Size = new Size(75, 23);
                one.TabIndex = 0;
                one.Text = "One";
                one.UseVisualStyleBackColor = true;
                //
                // two
                //
                two.Location = new Point(127, 31);
                two.Name = "two";
                two.Size = new Size(90, 30);
                two.TabIndex = 1;
                two.Text = "Two";
                two.UseVisualStyleBackColor = true;
                //
                // three
                //
                three.Location = new Point(290, 45);
                three.Name = "three";
                three.Size = new Size(60, 40);
                three.TabIndex = 2;
                three.Text = "Three";
                three.UseVisualStyleBackColor = true;
                //
                // note
                //
                note.AutoSize = true;
                note.Location = new Point(33, 120);
                note.Name = "note";
                note.Size = new Size(33, 15);
                note.TabIndex = 3;
                note.Text = "Note";
                //
                // box
                //
                box.BorderStyle = BorderStyle.FixedSingle;
                box.Controls.Add(inside);
                box.Location = new Point(150, 120);
                box.Name = "box";
                box.Size = new Size(220, 150);
                box.TabIndex = 4;
                //
                // inside
                //
                inside.Location = new Point(10, 110);
                inside.Name = "inside";
                inside.Size = new Size(80, 24);
                inside.TabIndex = 0;
                inside.Text = "Inside";
                inside.UseVisualStyleBackColor = true;
                //
                // Scattered
                //
                AutoScaleDimensions = new SizeF(7F, 15F);
                AutoScaleMode = AutoScaleMode.Font;
                ClientSize = new Size(400, 300);
                Controls.Add(box);
                Controls.Add(note);
                Controls.Add(three);
                Controls.Add(two);
                Controls.Add(one);
                Name = "Scattered";
                Text = "Scattered";
                box.ResumeLayout(false);
                ResumeLayout(false);
                PerformLayout();
            }

            private Button one;
            private Button two;
            private Button three;
            private Label note;
            private Panel box;
            private CheckBox inside;
        }
        """);

    /// <summary>A form whose list's items and tree's nodes are locals of its code, as .NET's designer writes them.</summary>
    public static readonly string Items = AsWritten("""
        namespace FormsTreeApp;

        partial class Items
        {
            private void InitializeComponent()
            {
                ListViewItem listViewItem1 = new ListViewItem("One");
                ListViewItem listViewItem2 = new ListViewItem(new string[] { "Two", "second" }, -1);
                TreeNode treeNode1 = new TreeNode("Leaf");
                TreeNode treeNode2 = new TreeNode("Root", new TreeNode[] { treeNode1 });
                files = new ListView();
                nameColumn = new ColumnHeader();
                nodes = new TreeView();
                SuspendLayout();
                //
                // files
                //
                files.Columns.AddRange(new ColumnHeader[] { nameColumn });
                files.Items.AddRange(new ListViewItem[] { listViewItem1, listViewItem2 });
                files.Location = new Point(12, 12);
                files.Name = "files";
                files.Size = new Size(160, 90);
                files.TabIndex = 0;
                files.UseCompatibleStateImageBehavior = false;
                files.View = View.Details;
                //
                // nameColumn
                //
                nameColumn.Name = "nameColumn";
                nameColumn.Text = "Name";
                //
                // nodes
                //
                nodes.Location = new Point(12, 108);
                nodes.Name = "nodes";
                treeNode1.Name = "leaf";
                treeNode1.Text = "Leaf";
                treeNode2.Name = "root";
                treeNode2.Text = "Root";
                nodes.Nodes.AddRange(new TreeNode[] { treeNode2 });
                nodes.Size = new Size(160, 90);
                nodes.TabIndex = 1;
                //
                // Items
                //
                AutoScaleDimensions = new SizeF(7F, 15F);
                AutoScaleMode = AutoScaleMode.Font;
                ClientSize = new Size(184, 210);
                Controls.Add(nodes);
                Controls.Add(files);
                Name = "Items";
                Text = "Items";
                ResumeLayout(false);
            }

            private ListView files;
            private ColumnHeader nameColumn;
            private TreeView nodes;
        }

        """);

    /// <summary>A panel of a project's own whose collection of components of its own its collection's editor fills.</summary>
    public const string Shelf = """
        using System.Collections.ObjectModel;
        using System.ComponentModel;
        using System.ComponentModel.Design;
        using System.Drawing.Design;

        namespace FormsTreeApp;

        public sealed class Shelf : Panel
        {
            [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
            [Editor(typeof(CollectionEditor), typeof(UITypeEditor))]
            public Collection<Book> Books { get; } = [];
        }

        public sealed class Book : Component
        {
        }

        """;

    /// <summary>A form of .NET Framework's designer that adds its controls in one AddRange, as its first designer wrote them.</summary>
    public static readonly string Ranged = AsWritten(RangedWritten);

    public const string RangedCode = "namespace FormsTreeApp\n{\n    public partial class Ranged : System.Windows.Forms.Form\n    {\n        public Ranged()\n        {\n"
        + "            InitializeComponent();\n        }\n    }\n}\n";

    private const string RangedWritten = """
        namespace FormsTreeApp
        {
            partial class Ranged
            {
                private System.ComponentModel.IContainer components = null;

                #region Windows Form Designer generated code

                private void InitializeComponent()
                {
                    this.button1 = new System.Windows.Forms.Button();
                    this.label1 = new System.Windows.Forms.Label();
                    this.SuspendLayout();
                    //
                    // button1
                    //
                    this.button1.Location = new System.Drawing.Point(12, 12);
                    this.button1.Name = "button1";
                    this.button1.Size = new System.Drawing.Size(75, 23);
                    this.button1.TabIndex = 0;
                    this.button1.Text = "button1";
                    this.button1.UseVisualStyleBackColor = true;
                    //
                    // label1
                    //
                    this.label1.AutoSize = true;
                    this.label1.Location = new System.Drawing.Point(12, 50);
                    this.label1.Name = "label1";
                    this.label1.Size = new System.Drawing.Size(38, 15);
                    this.label1.TabIndex = 1;
                    this.label1.Text = "label1";
                    //
                    // Ranged
                    //
                    this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
                    this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
                    this.ClientSize = new System.Drawing.Size(400, 300);
                    this.Controls.AddRange(new System.Windows.Forms.Control[] {
                    this.label1,
                    this.button1});
                    this.Name = "Ranged";
                    this.Text = "Ranged";
                    this.ResumeLayout(false);
                    this.PerformLayout();

                }

                #endregion

                private System.Windows.Forms.Button button1;
                private System.Windows.Forms.Label label1;
            }
        }

        """;

    /// <summary>A form's code with the spaces CodeDOM ends lines with, which a source file keeps none of: an empty comment's,
    /// and one ending flags it breaks.</summary>
    public static string AsWritten(string text) =>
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
                    this.check.Size = new System.Drawing.Size(82, 19);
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
                    this.combo.Size = new System.Drawing.Size(121, 23);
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
                    this.number.Size = new System.Drawing.Size(120, 23);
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
                    this.page.Location = new System.Drawing.Point(4, 24);
                    this.page.Name = "page";
                    this.page.Padding = new System.Windows.Forms.Padding(3);
                    this.page.Size = new System.Drawing.Size(522, 276);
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
                    this.title.Size = new System.Drawing.Size(30, 15);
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
                    this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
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
                private System.Windows.Forms.TabControl tabs;
                private System.Windows.Forms.TabPage page;
                private System.Windows.Forms.Label title;
                private System.Windows.Forms.PictureBox picture;
                private System.Windows.Forms.DataGridView grid;
                private System.Windows.Forms.DataGridViewTextBoxColumn nameColumn;
                private System.Windows.Forms.FlowLayoutPanel flow;
                private System.Windows.Forms.Button button;
                private System.Windows.Forms.ComboBox combo;
                private System.Windows.Forms.NumericUpDown number;
                private System.Windows.Forms.StatusStrip status;
                private System.Windows.Forms.Timer timer;
            }
        }

        """;
}
