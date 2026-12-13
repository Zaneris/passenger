using System.Globalization;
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
                Deleted),
            ("a value typed, a part of one, a reset, a handler hooked and unhooked write the lines the designer writes, in either style", PropertiesAndEvents));
    }

    private static void WrittenAgain()
    {
        foreach ((string text, string cls) in (ReadOnlySpan<(string, string)>)[(Template, "Company.WinFormsApplication1.Form1"), (Tree, "FormsTreeApp.MainForm"), (DesignedForms.Every, "Shop.EveryControl")])
        {
            DesignerSource source = DesignerCode.Read(text, cls) ?? throw new InvalidOperationException($"{cls}'s designer code was not read");
            FormModel model = new(source.Statements, source.Fields, source.Layout.Qualified);
            IReadOnlyList<string> written = model.Code.Body(source.Statements) ?? throw new InvalidOperationException($"{cls} has a statement no designer writes");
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
        string qualified = Edited(DesignedForms.Every, model => FormEdits.Move(model, ["title"], -2, 5), "Shop.EveryControl");
        Assert.Equal(DesignedForms.Every.Replace("this.title.Location = new System.Drawing.Point(252, 62);", "this.title.Location = new System.Drawing.Point(250, 67);"), qualified);
        Assert.Null(FormEdits.Move(Model(DesignedForms.Every, "Shop.EveryControl"), ["button"], 1, 1));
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
        string table = Edited(DesignedForms.Every, model => FormEdits.Delete(model, ["table"]), "Shop.EveryControl");
        Assert.DoesNotContain("table", table);
        Assert.DoesNotContain("radio", table);
        Assert.DoesNotContain("this.split.Panel1.SuspendLayout();", table);
        Assert.Contains("this.split.Panel2.SuspendLayout();", table);
        Assert.Null(FormEdits.Delete(Model(DesignedForms.Every, "Shop.EveryControl"), ["page"]));
        string grid = Edited(DesignedForms.Every, model => FormEdits.Delete(model, ["grid"]), "Shop.EveryControl");
        Assert.DoesNotContain("nameColumn", grid);
        Assert.DoesNotContain("this.grid", grid);
        Assert.Contains("this.page.Controls.Add(this.picture);", grid);
    }

    private static void PropertiesAndEvents()
    {
        CultureInfo english = CultureInfo.GetCultureInfo("en-US");
        DesignProperty anchor = new("Anchor", "Layout", "AnchorStyles", "Top, Left")
        {
            Enum = true, TypeWritten = "AnchorStyles", Choices = ["None", "Top", "Bottom", "Left", "Right"], Flags = ["Top", "Bottom", "Left", "Right"],
        };
        DesignProperty colour = new("BackColor", "Appearance", "Color", "Control") { TypeWritten = "Color", Choices = ["Red", "Control"] };
        DesignProperty location = new("Location", "Layout", "Point", "12, 36")
        {
            TypeWritten = "Point", Parts = [new("Location.X", "Layout", "Int32", "12"), new("Location.Y", "Layout", "Int32", "36")],
        };
        DesignProperty[] listed = [anchor, colour, location, new("UseVisualStyleBackColor", "Appearance", "Boolean", "True") { TypeWritten = "bool" }];
        string set = Edited(Tree, model => FormEdits.Set(model, "Count", anchor, "Top, Bottom, Left", FormValues.Of(anchor, "Top, Bottom, Left", false, english)!, listed)!
            .Concat(FormEdits.Set(model, "Count", colour, "255, 128, 1", FormValues.Of(colour, "255, 128, 1", false, english)!, listed)!).ToList());
        Assert.Equal(Tree.Replace("        Count.Location = new Point(12, 36);\n",
                "        Count.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;\n        Count.BackColor = Color.FromArgb(255, 128, 1);\n"
                + "        Count.Location = new Point(12, 36);\n")
            .Replace("Count.UseVisualStyleBackColor = true;", "Count.UseVisualStyleBackColor = false;"), set);
        string part = Edited(Tree, model => FormEdits.Set(model, "Count", location.Parts![0], "20", FormValues.OfPart(location, "X", "20", false, english)!, listed));
        Assert.Equal(Tree.Replace("Count.Location = new Point(12, 36);", "Count.Location = new Point(20, 36);"), part);
        Assert.Equal(Tree.Replace("        Count.Text = \"Count\";\n", string.Empty), Edited(Tree, model => FormEdits.Reset(model, "Count", "Text")));
        Assert.Null(FormEdits.Set(Model(Tree), "Counter", new DesignProperty("Text", "Appearance", "String", "Not clicked yet") { TypeWritten = "string" }, "Clicked",
            new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = "Clicked" }, []));
        string localized = Tree.Replace("        Strip = new MenuStrip();\n", "        System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));\n        Strip = new MenuStrip();\n")
            .Replace("        Count.Text = \"Count\";\n", "        resources.ApplyResources(Count, \"Count\");\n");
        Assert.Null(FormEdits.Set(Model(localized), "Count", new DesignProperty("Text", "Appearance", "String", "Count") { TypeWritten = "string" }, "Compter",
            new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = "Compter" }, []));
        string hooked = Edited(Tree, model => FormEdits.Hook(model, "Count", "MouseEnter", "Count_MouseEnter", "EventHandler"));
        Assert.Equal(Tree.Replace("        Count.Click += OnCount;\n", "        Count.Click += OnCount;\n        Count.MouseEnter += Count_MouseEnter;\n"), hooked);
        Assert.Equal(Tree.Replace("        HelpItem.Click += OnHelp;\n", string.Empty), Edited(Tree, model => FormEdits.Unhook(model, "HelpItem", "Click")));
        DesignProperty flags = anchor with { TypeWritten = "System.Windows.Forms.AnchorStyles" };
        DesignProperty qualifiedColour = colour with { TypeWritten = "System.Drawing.Color" };
        string qualified = Edited(DesignedForms.Every, model => FormEdits.Set(model, "check", flags, "Top, Bottom, Left, Right", FormValues.Of(flags, "Top, Bottom, Left, Right", true, english)!, [])!
            .Concat(FormEdits.Set(model, "check", qualifiedColour, "Control", FormValues.Of(qualifiedColour, "Control", true, english)!, [])!)
            .Concat(FormEdits.Hook(model, "check", "Click", "check_Click", "System.EventHandler")).ToList(), "Shop.EveryControl");
        Assert.Equal(DesignedForms.Every.Replace("            this.check.AutoSize = true;\n", "            this.check.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top "
                + "| System.Windows.Forms.AnchorStyles.Bottom) \n            | System.Windows.Forms.AnchorStyles.Left) \n            | System.Windows.Forms.AnchorStyles.Right)));\n"
                + "            this.check.AutoSize = true;\n            this.check.BackColor = System.Drawing.SystemColors.Control;\n")
            .Replace("            this.check.CheckedChanged += new System.EventHandler(this.OnChecked);\n",
                "            this.check.CheckedChanged += new System.EventHandler(this.OnChecked);\n            this.check.Click += new System.EventHandler(this.check_Click);\n"), qualified);
        DesignerValue? red = FormValues.Of(qualifiedColour, "255, 0, 0", true, english);
        Assert.Equal("System.Drawing.Color.FromArgb(((int)(((byte)(255)))), ((int)(((byte)(0)))), ((int)(((byte)(0)))))", Model(DesignedForms.Every, "Shop.EveryControl").Code.Value(red!));
        Assert.Equal("new Padding(3)", Model(Tree).Code.Value(FormValues.Of(new DesignProperty("Padding", "Layout", "Padding", "0, 0, 0, 0") { TypeWritten = "Padding" }, "3, 3, 3, 3", false, english)!));
        Assert.Null(FormValues.Of(new DesignProperty("Font", "Appearance", "Font", "Segoe UI, 9pt") { TypeWritten = "Font" }, "Segoe UI, 12pt", false, english));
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

    private static readonly string Tree = DesignedForms.AsWritten(TreeWritten);

    private static readonly string Template = DesignedForms.AsWritten(TemplateWritten);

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

}
