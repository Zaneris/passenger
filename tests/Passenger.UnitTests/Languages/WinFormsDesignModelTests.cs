using System.Globalization;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.TestTables;
using Passenger.Text;
using Passenger.Workspace.WinForms;
using Passenger.Xaml.Localization;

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
            ("the template's form, a form of .NET's designer and one of every kind of control and layout panel of .NET Framework's are written again byte for byte, their fields in the order Windows Forms meets them",
                WrittenAgain),
            ("an arrow's move, a resize, Bring to Front and Send to Back write only the lines they change, a new property at its place by name", Placed),
            ("a delete takes a control's every line, its section's comment and its field, and what it holds, and a holder left empty its layout's brackets",
                Deleted),
            ("a local goes with the last line that reads it and with no other: one read in an if, a lambda or a sum stays, and one the edit never touched", LocalsStay),
            ("a value typed, a part of one, a reset, a handler hooked and unhooked write the lines the designer writes, in either style", PropertiesAndEvents),
            ("a Toolbox kind added to the form, a panel's first control and one dropped in a qualified form are written where the designer writes them", Added),
            ("a panel copied with its label is pasted renamed, centred and after the others' tab order, as the designer pastes it", CopiedAndPasted),
            ("a control moved into a panel and one moved out of a panel it leaves empty write their holders' lines and brackets, and a list's items a line each", MovedBetweenHolders),
            ("a menu's items and a grid's column are added last of their lists at the sizes laid out, and an item moved up declares its field where Windows Forms meets it",
                ItemsAdded),
            ("a tab control comes with its pages, one moved up, a split container fills a form holding nothing as laid out, and what an addition's layout moved is written again", LaidOut),
            ("a timer and a menu strip keep their tray places and a picture its bytes in a .resx made for the form, and a deleted item, timer or picture box takes what the .resx keeps of it",
                Resourced),
            ("a group box, a split container's panel, a flow and a table take a control as the designer adds it, and a tool tip's text on a control is its call in the control's section",
                Holders),
            ("a kind known only by the code Windows Forms writes of a new one is made as that code makes it, twice with what it made renamed", MadeByTemplates),
            ("what the form's font scaled of its controls is written, a padding of equal sides as one, and the form's scale dimensions and client size", Scaled),
            ("a flow's control dragged before another and a table's dropped in a free cell are put there in the code", Rearranged),
            ("a control given no point stands a step from the one chosen, never just where another stands, and at the corner where it has no room", StoodApart),
            ("a form made localizable keeps each value, and each component's name, type, holder and place, in its .resx, read by ApplyResources first in its section and a tool tip's "
                + "text by GetString, and reads back as the plain form; in French only what differs is kept, with every control's tool tip, and a French value reset goes", Localized),
            ("a control of a localizable form named anew takes its values, its structure and a tool tip's text along, its note on each kept, and one kept under that name before gives way", RenamedInResources),
            ("a value an edit leaves as it is keeps its element as written, one it changes its note", NotesKept),
            ("a character, a cursor, a moment, a tag, a font's part and a flat look's part are written as their converters make them, a colour reset leaves the button off "
                + "the system's colour, and a hooked event's handler is the code's", Valued),
            ("a whole decimal below zero, as a NumericUpDown's Minimum of -5, is written and read back", WholeDecimalBelowZero),
            ("the least whole number, which has no positive of its own, and a whole decimal below zero, whose sign is that number, are written and read back", LeastNumbers),
            ("a field's access, a member made a local and back, a control locked in the .resx, and controls added at once ordered a line each", DesignedOnly),
            ("a control moved into a flow before the one it is dropped before, into a table's cell and into a split container's panel, and one resized in its flow", MovedIntoLayouts),
            ("an item known only by the code Windows Forms writes of a new one in its owner's collection is added as that code adds it, twice renamed", ItemsMadeByTemplates));
    }

    /// <summary>A collection's item of a kind of the project's own, as its collection's editor adds one: in the tray, added by its
    /// owner's Add, the second named after the first.</summary>
    private static void ItemsMadeByTemplates()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms", "FormsTreeApp"]);
        ToolboxMaking book = new(
        [
            "this.shelf1 = new FormsTreeApp.Shelf();", "this.book1 = new FormsTreeApp.Book();", "this.SuspendLayout();", "// ", "// shelf1", "// ",
            "this.shelf1.Books.Add(this.book1);", "this.shelf1.Location = new System.Drawing.Point(0, 0);", "this.shelf1.Name = \"shelf1\";",
            "this.shelf1.Size = new System.Drawing.Size(200, 100);", "this.shelf1.TabIndex = 0;", "// ", "// Blank", "// ", "this.Controls.Add(this.shelf1);", "this.Name = \"Blank\";",
            "this.ResumeLayout(false);",
        ], ["private FormsTreeApp.Shelf shelf1;", "private FormsTreeApp.Book book1;"])
        {
            Resources = [new DesignResourceChange("metadata", "book1.TrayLocation", "<metadata name=\"book1.TrayLocation\" type=\"System.Drawing.Point, System.Drawing\"><value>17, 17</value></metadata>")],
        };
        string shelved = Made(m => FormEdits.AddMade(m, "FormsTreeApp.Shelf", Templated(new ToolboxMaking(
            ["this.shelf1 = new FormsTreeApp.Shelf();", "this.SuspendLayout();", "// ", "// shelf1", "// ", "this.shelf1.Location = new System.Drawing.Point(0, 0);",
                "this.shelf1.Name = \"shelf1\";", "this.shelf1.Size = new System.Drawing.Size(200, 100);", "this.shelf1.TabIndex = 0;", "// ", "// Blank", "// ",
                "this.Controls.Add(this.shelf1);", "this.Name = \"Blank\";", "this.ResumeLayout(false);"], ["private FormsTreeApp.Shelf shelf1;"])), [], "FormsTreeApp.Blank",
            string.Empty, 5, 6, modern, Laid("shelf1", 5, 6, 200, 100))?.Changes);
        FormEdited first = FormEdits.AddItemMade(Model(shelved, "FormsTreeApp.Blank"), "shelf1", "Books", "FormsTreeApp.Book", Templated(book), book.Resources, modern,
            Laid("book1.TrayLocation", 17, 17, 0, 0))!;
        Assert.Equal(["book1.TrayLocation"], first.Measures);
        Assert.Equal("17, 17", System.Xml.Linq.XElement.Parse(Assert.Single(first.Resources).Xml!).Value.Trim());
        string one = Edited(shelved, m => first.Changes, "FormsTreeApp.Blank");
        Assert.Contains("        shelf1 = new Shelf();\n        book1 = new Book();\n", one);
        Assert.Contains("        shelf1.Books.Add(book1);\n        shelf1.Location = new Point(5, 6);\n", one);
        Assert.Contains("    private Shelf shelf1;\n    private Book book1;\n", one);
        string two = Edited(one, m => FormEdits.AddItemMade(m, "shelf1", "Books", "FormsTreeApp.Book", Templated(book), book.Resources, modern)?.Changes, "FormsTreeApp.Blank");
        Assert.Contains("        shelf1.Books.Add(book1);\n        shelf1.Books.Add(book2);\n", two);
        Assert.Contains("    private Book book2;\n", two);
        Assert.True(FormEdits.MakesItem("System.Windows.Forms.ToolStripMenuItem") && !FormEdits.MakesItem("FormsTreeApp.Book"));
    }

    private static void Valued()
    {
        CultureInfo english = CultureInfo.GetCultureInfo("en-US");
        FormCode modern = Model(Tree).Code;
        FormCode qualified = Model(DesignedForms.Every, "Shop.EveryControl").Code;
        DesignProperty character = new("PasswordChar", "Behavior", "Char", string.Empty) { TypeWritten = "char", Default = string.Empty };
        Assert.Equal("'*'", modern.Value(FormValues.Of(character, "*", false, english)!));
        Assert.Null(FormValues.Of(character, "**", false, english));
        DesignProperty cursor = new("Cursor", "Appearance", "Cursor", "Default") { TypeWritten = "Cursor", Choices = ["Default", "Hand", "IBeam"] };
        Assert.Equal("Cursors.Hand", modern.Value(FormValues.Of(cursor, "hand", false, english)!));
        Assert.Equal("System.Windows.Forms.Cursors.IBeam", qualified.Value(FormValues.Of(cursor with { TypeWritten = "System.Windows.Forms.Cursor" }, "IBeam", true, english)!));
        DesignProperty moment = new("Value", "Behavior", "DateTime", "12/13/2026") { TypeWritten = "DateTime" };
        Assert.Equal("new DateTime(2026, 1, 2, 3, 4, 0, 0)", modern.Value(FormValues.Of(moment, "1/2/2026 3:04 AM", false, english)!));
        // A tag of no type of its own keeps an empty text, which is not its default of none.
        DesignProperty tag = new("Tag", "Data", "Object", string.Empty) { TypeWritten = "object", Default = string.Empty };
        Assert.Equal(Tree.Replace("        Count.TabIndex = 1;\n", "        Count.TabIndex = 1;\n        Count.Tag = \"\";\n"),
            Edited(Tree, model => FormEdits.Set(model, "Count", tag, string.Empty, FormValues.Of(tag, string.Empty, false, english)!, [tag])));
        // A font's part makes the font again of all its parts, as long as the last of them not at its default needs.
        (string Name, string Type, string Text)[] parts =
        [
            ("Bold", "Boolean", "False"), ("GdiCharSet", "Byte", "1"), ("GdiVerticalFont", "Boolean", "False"), ("Italic", "Boolean", "False"), ("Name", "String", "Segoe UI"),
            ("Size", "Single", "9"), ("Strikeout", "Boolean", "False"), ("Underline", "Boolean", "False"), ("Unit", "GraphicsUnit", "Point"),
        ];
        DesignProperty font = new("Font", "Appearance", "Font", "Segoe UI, 9pt")
        {
            TypeWritten = "Font", Parts = [.. parts.Select(p => new DesignProperty($"Font.{p.Name}", "Appearance", p.Type, p.Text))],
        };
        Assert.Equal("new Font(\"Segoe UI\", 9F, FontStyle.Bold)", modern.Value(FormValues.OfPart(font, "Bold", "True", false, english)!));
        Assert.Equal("new Font(\"Segoe UI\", 9F, FontStyle.Regular, GraphicsUnit.Pixel)", modern.Value(FormValues.OfPart(font, "Unit", "Pixel", false, english)!));
        Assert.Equal("new Font(\"Segoe UI\", 9F, FontStyle.Regular, GraphicsUnit.Point, 0)", modern.Value(FormValues.OfPart(font, "GdiCharSet", "0", false, english)!));
        Assert.Equal("new System.Drawing.Font(\"Segoe UI\", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)))",
            qualified.Value(FormValues.OfPart(font with { TypeWritten = "System.Drawing.Font" }, "GdiCharSet", "0", true, english)!));
        Assert.Equal("Segoe UI, 9pt, style=Bold", FormValues.Text(font, FormValues.OfPart(font, "Bold", "True", false, english)!));
        // What a localizable form's .resx keeps of a font is read back, whatever its unit (#3959).
        foreach (string unit in new[] { "Point", "Display", "Document", "Inch", "Millimeter", "Pixel", "World" })
        {
            DesignerValue made = FormValues.OfPart(font, "Unit", unit, false, english)!;
            string kept = FormValues.Text(font, made) ?? throw new InvalidOperationException($"a font in {unit} has no text");
            Assert.Equal(modern.Value(made), FormValues.Of(font, kept, false, CultureInfo.InvariantCulture) is { } read ? modern.Value(read) : $"{kept} is not read");
        }
        // A decimal reads back as Windows Forms writes it, of its bits, and as a hand writes it, a literal.
        DesignProperty price = new("Value", "Appearance", "Decimal", "0") { TypeWritten = "decimal" };
        Assert.Equal("12.5", FormValues.Text(price, FormValues.Of(price, "12.5", false, english)!));
        Assert.Equal("12.5", FormValues.Text(price, new DesignerValue(DesignerValueKinds.Literal) { Type = "decimal", Text = "12.5" }));
        // A part of a value set in place is written at its own path, after its value's other parts it sorts after, and goes at its default.
        DesignProperty flat = new("FlatAppearance", "Appearance", "FlatButtonAppearance", string.Empty)
        {
            TypeWritten = "FlatButtonAppearance", ReadOnly = true, Content = true,
            Parts = [new("FlatAppearance.BorderColor", "Appearance", "Color", string.Empty) { TypeWritten = "Color", Choices = ["Red"] },
                new("FlatAppearance.BorderSize", "Appearance", "Int32", "1") { TypeWritten = "int", Default = "1" }],
        };
        DesignProperty[] listed = [flat];
        string sized = Edited(Tree, model => FormEdits.Set(model, "Count", flat.Parts![1], "0", FormValues.OfPart(flat, "BorderSize", "0", false, english)!, listed));
        string coloured = Edited(sized, model => FormEdits.Set(model, "Count", flat.Parts![0], "Red", FormValues.OfPart(flat, "BorderColor", "Red", false, english)!, listed));
        Assert.Contains("        Count.FlatAppearance.BorderColor = Color.Red;\n        Count.FlatAppearance.BorderSize = 0;\n        Count.Location = new Point(12, 36);\n", coloured);
        Assert.Equal(coloured.Replace("        Count.FlatAppearance.BorderSize = 0;\n", string.Empty),
            Edited(coloured, model => FormEdits.Set(model, "Count", flat.Parts![1], "1", FormValues.OfPart(flat, "BorderSize", "1", false, english)!, listed)));
        Assert.Equal(sized, Edited(coloured, model => FormEdits.Reset(model, "Count", "FlatAppearance.BorderColor")?.Changes));
        // A colour reset leaves a button off the system's colour its colour turned off.
        DesignProperty colour = new("BackColor", "Appearance", "Color", "Control") { TypeWritten = "Color", Choices = ["Red", "Control"] };
        DesignProperty[] button = [colour, new("UseVisualStyleBackColor", "Appearance", "Boolean", "True") { TypeWritten = "bool" }];
        string red = Edited(Tree, model => FormEdits.Set(model, "Count", colour, "Red", FormValues.Of(colour, "Red", false, english)!, button));
        Assert.Equal(Tree.Replace("Count.UseVisualStyleBackColor = true;", "Count.UseVisualStyleBackColor = false;"), Edited(red, model => FormEdits.Reset(model, "Count", "BackColor")?.Changes));
        Assert.Equal("OnCount", FormEdits.HandlerOf(Model(Tree), "Count", "Click"));
        Assert.Null(FormEdits.HandlerOf(Model(Tree), "Counter", "Click"));
    }

    /// <summary>By itself, as it ended Passenger by itself: its sign is kept in a word that is the least whole number (#3958).</summary>
    private static void WholeDecimalBelowZero()
    {
        DesignProperty least = new("Minimum", "Data", "Decimal", "0") { TypeWritten = "decimal" };
        DesignerValue value = FormValues.Of(least, "-5", false, CultureInfo.GetCultureInfo("en-US")) ?? throw new InvalidOperationException("-5 is no decimal");
        Assert.Equal("new decimal(new int[] { 5, 0, 0, -2147483648 })", Model(Tree).Code.Value(value));
        Assert.Equal("-5", FormValues.Text(least, value));
    }

    /// <summary>The least a 32-bit number holds typed for a property, or for one part of a value, in either style of C# and in Visual Basic.</summary>
    private static void LeastNumbers()
    {
        CultureInfo english = CultureInfo.GetCultureInfo("en-US");
        FormCode modern = Model(Tree).Code, qualified = Model(DesignedForms.Every, "Shop.EveryControl").Code, basic = new FormModel([], [], qualified: false, basic: true).Code;
        const string Least = "-2147483648";
        foreach ((string type, string written, string text, string code, string read) in new[]
        {
            ("Int32", "int", Least, Least, Least), ("Int64", "long", Least, Least, Least), ("Int64", "long", "-9223372036854775808", "-9223372036854775808", "-9223372036854775808"),
            ("Point", "Point", $"{Least}, 0", $"new Point({Least}, 0)", $"{Least}, 0"), ("Size", "Size", $"1, {Least}", $"new Size(1, {Least})", $"1, {Least}"),
            ("Padding", "Padding", $"1, 2, {Least}, 4", $"new Padding(1, 2, {Least}, 4)", $"1, 2, {Least}, 4"), ("Padding", "Padding", Least, $"new Padding({Least})", $"{Least}, {Least}, {Least}, {Least}"),
            ("Decimal", "decimal", "-5", $"new decimal(new int[] {{ 5, 0, 0, {Least} }})", "-5"), ("Decimal", "decimal", "-100", $"new decimal(new int[] {{ 100, 0, 0, {Least} }})", "-100"),
        })
        {
            DesignProperty property = new("Given", "Behavior", type, "0") { TypeWritten = written };
            DesignerValue value = FormValues.Of(property, text, false, english) ?? throw new InvalidOperationException($"{text} is no {type}");
            Assert.Equal(code, modern.Value(value));
            Assert.Equal(read, FormValues.Text(property, value));
            Assert.Contains(Least[1..8], qualified.Value(FormValues.Of(property, text.Replace("9223372036854775808", Least[1..], StringComparison.Ordinal), true, english)!));
            Assert.DoesNotContain("--", basic.Value(value));
            // The code read again is the same value.
            string set = Edited(Tree, model => FormEdits.Set(model, "Count", property, text, value, [property]));
            Assert.Contains($"        Count.Given = {code};\n", set);
            Assert.Equal(read, FormValues.Text(property, Model(set).ValueOf("Count", "Given")!));
        }
    }

    private static void DesignedOnly()
    {
        // A field's access is its declaration's, and kept in the .resx's metadata, as Windows Forms keeps it, by CodeDOM's name.
        DesignProperty modifiers = new("Modifiers", "Design", "MemberAttributes", "Private")
        {
            DesignOnly = true, Default = "Private", Kept = "System.CodeDom.MemberAttributes, System.CodeDom, Version=11.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51",
        };
        Assert.Equal(Tree.Replace("    private Button Count;\n", "    public Button Count;\n"), Edited(Tree, model => FormEdits.Designed(model, "Count", modifiers, "Public")?.Changes));
        Assert.Contains("<value>FamilyOrAssembly</value>", Assert.Single(FormEdits.Designed(Model(Tree), "Counter", modifiers, "Protected Internal")!.Resources).Xml);
        Assert.Contains("    protected internal Label Counter;\n", Edited(Tree, model => FormEdits.Designed(model, "Counter", modifiers, "Protected Internal")?.Changes));
        Assert.Null(Assert.Single(FormEdits.Designed(Model(Tree), "Count", modifiers, "Private")!.Resources).Xml);
        // A member made a local of InitializeComponent is declared first, made where its field was; a member again, as it was.
        DesignProperty member = new("GenerateMember", "Design", "Boolean", "True")
        {
            DesignOnly = true, Default = "True", Kept = "System.Boolean, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",
        };
        string local = Edited(Tree, model => FormEdits.Designed(model, "List", member, "False")?.Changes);
        Assert.Equal(Tree.Replace("        Strip = new MenuStrip();\n", "        ListBox List;\n        Strip = new MenuStrip();\n").Replace("    private ListBox List;\n", string.Empty), local);
        Assert.Contains("<value>False</value>", Assert.Single(FormEdits.Designed(Model(Tree), "List", member, "False")!.Resources).Xml);
        Assert.Equal(Tree, Edited(local, model => FormEdits.Designed(model, "List", member, "True")?.Changes));
        // One made before the others is made and sectioned after them all, as Windows Forms writes its locals last.
        string moved = Edited(Tree, model => FormEdits.Designed(model, "Counter", member, "False")?.Changes);
        Assert.Contains("        List = new ListBox();\n        Counter = new Label();\n", moved);
        Assert.Contains("        List.TabIndex = 6;\n        // \n        // Counter\n        // \n        Counter.AutoSize = true;\n", moved);
        Assert.Equal(["Strip", "HelpItem", "Count", "NameBox", "Bold", "Inside", "List", "Counter", ""], Model(moved).Components);
        string qualified = Edited(DesignedForms.Every, model => FormEdits.Designed(model, "check", member, "False")?.Changes, "Shop.EveryControl");
        Assert.Contains("            System.Windows.Forms.CheckBox check;\n", qualified);
        Assert.Contains("            check = new System.Windows.Forms.CheckBox();\n", qualified);
        Assert.Contains("            check.AutoSize = true;\n", qualified);
        Assert.DoesNotContain("this.check", qualified);
        string again = Edited(qualified, model => FormEdits.Designed(model, "check", member, "True")?.Changes, "Shop.EveryControl");
        Assert.Contains("            this.check = new System.Windows.Forms.CheckBox();\n", again);
        Assert.Contains("        private System.Windows.Forms.CheckBox check;\n", again);
        Assert.DoesNotContain("            System.Windows.Forms.CheckBox check;\n", again);
        // A control locked is kept in the .resx's metadata, which its default takes out.
        DesignProperty locked = new("Locked", "Design", "Boolean", "False")
        {
            DesignOnly = true, Default = "False", Kept = "System.Boolean, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",
        };
        DesignResourceChange kept = Assert.Single(FormEdits.Designed(Model(Tree), "Count", locked, "True")!.Resources);
        Assert.Equal(("metadata", "Count.Locked"), (kept.Kind, kept.Name));
        Assert.Equal("<metadata name=\"Count.Locked\" type=\"System.Boolean, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\">\n    <value>True</value>\n  </metadata>", kept.Xml);
        Assert.Null(Assert.Single(FormEdits.Designed(Model(Tree), "Count", locked, "False")!.Resources).Xml);
        // Controls the form adds at once are written a line each in their new order, as Windows Forms writes them.
        string fronted = Edited(DesignedForms.Ranged, model => FormEdits.Order(model, "button1", front: true), "FormsTreeApp.Ranged");
        Assert.Contains("            this.Controls.Add(this.button1);\n            this.Controls.Add(this.label1);\n            this.Name = \"Ranged\";", fronted);
        Assert.DoesNotContain("AddRange", fronted);
        // One that comes to them is in front of all.
        string covered = Edited(DesignedForms.Ranged, model => FormEdits.Add(model, FormKinds.All["System.Windows.Forms.Button"], string.Empty, 0, 0, type => type)?.Changes, "FormsTreeApp.Ranged");
        Assert.InRange(covered.IndexOf("this.Controls.Add(this.button2);", StringComparison.Ordinal), 0, covered.IndexOf("this.Controls.AddRange(", StringComparison.Ordinal));
    }

    private static void MovedIntoLayouts()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        FormEdited? Add(FormModel model, string type, string holder) => FormEdits.Add(model, FormKinds.All[$"System.Windows.Forms.{type}"], holder, 0, 0, modern);
        string flow = Made(m => Add(m, "FlowLayoutPanel", string.Empty)?.Changes, m => Add(m, "Button", "flowLayoutPanel1")?.Changes, m => Add(m, "Button", "flowLayoutPanel1")?.Changes,
            m => Add(m, "Button", string.Empty)?.Changes);
        Dictionary<string, DesignBounds> drawn = new() { ["button1"] = new(3, 3, 75, 23), ["button2"] = new(84, 3, 75, 23), ["button3"] = new(250, 250, 75, 23) };
        // Dropped before button2, laid out at the place the drawing gives it.
        FormEdited before = FormEdits.MoveInto(Model(flow, "FormsTreeApp.Blank"), "button3", "flowLayoutPanel1", 60, 0, drawn)!;
        Assert.True(before is { LaysOut: true, Measures: ["button3"] });
        string flowed = Edited(flow, m => FormEdits.MoveInto(m, "button3", "flowLayoutPanel1", 60, 0, drawn, new Dictionary<string, DesignBounds> { ["button3"] = new(84, 3, 75, 23) })?.Changes,
            "FormsTreeApp.Blank");
        Assert.Contains("        flowLayoutPanel1.Controls.Add(button1);\n        flowLayoutPanel1.Controls.Add(button3);\n        flowLayoutPanel1.Controls.Add(button2);\n", flowed);
        Assert.Contains("        button3.Location = new Point(84, 3);\n", flowed);
        Assert.DoesNotContain("        Controls.Add(button3);\n", flowed);
        // Resized in its flow, its size alone is written, the drawing laying the flow out.
        FormEdited resized = FormEdits.Resize(Model(flowed, "FormsTreeApp.Blank"), "button3", 0, 0, 120, 40, measured: false)!;
        Assert.True(resized.LaysOut);
        Assert.Contains("        button3.Size = new Size(120, 40);\n", Edited(flowed, m => resized.Changes, "FormsTreeApp.Blank"));
        Assert.Contains("        button3.Location = new Point(84, 3);\n", Edited(flowed, m => resized.Changes, "FormsTreeApp.Blank"));
        string table = Made(m => Add(m, "TableLayoutPanel", string.Empty)?.Changes, m => Add(m, "Button", string.Empty)?.Changes);
        string celled = Edited(table, m => FormEdits.MoveInto(m, "button1", "tableLayoutPanel1", 110, 60, new Dictionary<string, DesignBounds> { ["button1"] = new(0, 0, 75, 23) },
            null, ([100, 100], [50, 50]))?.Changes, "FormsTreeApp.Blank");
        Assert.Contains("        tableLayoutPanel1.SuspendLayout();\n", celled);
        Assert.Contains("        tableLayoutPanel1.Controls.Add(button1, 1, 1);\n", celled);
        string split = Made(m => FormEdits.Add(m, FormKinds.All["System.Windows.Forms.SplitContainer"], string.Empty, 0, 0, modern, Laid("splitContainer1", 0, 0, 400, 300))?.Changes,
            m => Add(m, "Button", string.Empty)?.Changes);
        string paneled = Edited(split, m => FormEdits.MoveInto(m, "button1", "splitContainer1.Panel1", 5, 5, new Dictionary<string, DesignBounds>())?.Changes, "FormsTreeApp.Blank");
        Assert.Contains("        splitContainer1.Panel1.SuspendLayout();\n", paneled);
        Assert.Contains("        // \n        // splitContainer1.Panel1\n        // \n        splitContainer1.Panel1.Controls.Add(button1);\n", paneled);
        Assert.Contains("        button1.Location = new Point(5, 5);\n", paneled);
    }


    private static void Localized()
    {
        const string cls = "FormsTreeApp.Blank";
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        string plain = Made(m => FormEdits.Add(m, FormKinds.All["System.Windows.Forms.ToolTip"], string.Empty, 0, 0, modern)?.Changes,
            m => FormEdits.Add(m, FormKinds.All["System.Windows.Forms.Button"], string.Empty, 23, 23, modern)?.Changes,
            m => FormEdits.Extended(m, "button1", "toolTip1", "ToolTip", new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = "Press it" }),
            m => FormEdits.Given(m, "button1", "BackColor", new DesignerValue(DesignerValueKinds.Name) { Name = "Color.Red" }));
        FormModel model = Model(plain, cls);
        Collapsed made = FormLocalization.Collapsed(model, cls, FormLocalization.Values(null), null, null, model, KindOf, out _) ?? throw new InvalidOperationException("The form was not made localizable");
        string localized = Rewritten(plain, cls, made.Statements);
        Assert.Contains("        components = new System.ComponentModel.Container();\n"
            + "        System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(Blank));\n", localized);
        // ApplyResources where its first value sorts, Enabled: a colour of the code's own before it.
        Assert.Contains("        // \n        // button1\n        // \n        button1.BackColor = Color.Red;\n        resources.ApplyResources(button1, \"button1\");\n"
            + "        button1.Name = \"button1\";\n        toolTip1.SetToolTip(button1, resources.GetString(\"button1.ToolTip\"));\n        button1.UseVisualStyleBackColor = true;\n", localized);
        Assert.Contains("        // \n        // Blank\n        // \n        resources.ApplyResources(this, \"$this\");\n        AutoScaleMode = AutoScaleMode.Font;\n"
            + "        Controls.Add(button1);\n        Name = \"Blank\";\n        ResumeLayout(false);\n", localized);
        string resx = ResourceFiles.WithElements(null, made.Resources, "\n");
        foreach (string kept in (string[])[
            "<metadata name=\"$this.Localizable\" type=\"System.Boolean, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\">\n    <value>True</value>\n  </metadata>",
            "<assembly alias=\"System.Drawing\" name=\"System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a\" />",
            "<data name=\"button1.Enabled\" type=\"System.Boolean, mscorlib\">\n    <value>True</value>\n  </data>",
            "<data name=\"button1.Location\" type=\"System.Drawing.Point, System.Drawing\">\n    <value>23, 23</value>\n  </data>",
            "<data name=\"button1.ToolTip\" xml:space=\"preserve\">\n    <value>Press it</value>\n  </data>",
            "<data name=\">>button1.Parent\" xml:space=\"preserve\">\n    <value>$this</value>\n  </data>",
            "<data name=\">>button1.ZOrder\" type=\"System.Int32, mscorlib\">\n    <value>0</value>\n  </data>",
            "<data name=\">>toolTip1.Type\" xml:space=\"preserve\">\n    <value>System.Windows.Forms.ToolTip</value>\n  </data>",
            "<data name=\"$this.AutoScaleDimensions\" type=\"System.Drawing.SizeF, System.Drawing\">\n    <value>7, 15</value>\n  </data>",
            "<data name=\">>$this.Name\" xml:space=\"preserve\">\n    <value>Blank</value>\n  </data>"])
        {
            Assert.Contains(kept, resx.Replace("&gt;", ">", StringComparison.Ordinal));
        }
        Assert.DoesNotContain(">>toolTip1.Parent", resx.Replace("&gt;", ">", StringComparison.Ordinal));
        // Read back, the localizable form is the plain one it was made of.
        FormModel back = Model(localized, cls);
        IReadOnlyList<DesignerStatement> expanded = FormLocalization.Expanded(back, FormLocalization.Values(resx), KindOf, out _) ?? throw new InvalidOperationException("The form was not read back");
        Assert.Equal(model.Code.Method(model.Statements), back.Code.Method(expanded));
        // In French a text of its own: the neutral .resx and the code as they were, ApplyResources where the code had it, Windows Forms' own place in French or not.
        string french = Edited(Rewritten(localized, cls, expanded), m => FormEdits.Given(m, "button1", "Text", new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = "Appuyer" }), cls);
        Collapsed spoken = FormLocalization.Collapsed(Model(french, cls), cls, FormLocalization.Values(resx), null, "fr", back, KindOf, out _) ?? throw new InvalidOperationException("The French form was not written");
        Assert.DoesNotContain(spoken.Resources, r => r is { Kind: "data", Culture: "" });
        string fr = ResourceFiles.WithElements(null, [.. spoken.Resources.Where(r => r.Culture == "fr")], "\n");
        Assert.Contains("<data name=\"button1.Text\" xml:space=\"preserve\">\n    <value>Appuyer</value>\n  </data>", fr);
        Assert.DoesNotContain(".ToolTip", fr);
        Assert.DoesNotContain("button1.Location", fr);
        Assert.Equal(localized, Rewritten(localized, cls, spoken.Statements));
        string elsewhere = localized.Replace("        button1.BackColor = Color.Red;\n        resources.ApplyResources(button1, \"button1\");\n", "        resources.ApplyResources(button1, \"button1\");\n        button1.BackColor = Color.Red;\n", StringComparison.Ordinal);
        Assert.NotEqual(localized, elsewhere);
        Collapsed standing = FormLocalization.Collapsed(Model(french, cls), cls, FormLocalization.Values(resx), null, "fr", Model(elsewhere, cls), KindOf, out _) ?? throw new InvalidOperationException("The French form was not written");
        Assert.Equal(elsewhere, Rewritten(elsewhere, cls, standing.Statements));
        // A French value reset is French's own taken out, so the neutral one shows again; one French does not keep changes nothing.
        Assert.Equal([new DesignResourceChange("data", "button1.Text", null) { Culture = "fr" }], FormLocalization.Unspoken(FormLocalization.Values(fr), "fr", "button1", "Text"));
        Assert.Empty(FormLocalization.Unspoken(FormLocalization.Values(fr), "fr", "button1", "Size"));
    }

    private static void RenamedInResources()
    {
        const string Code = """
            namespace Shop;
            partial class MainForm
            {
                private void InitializeComponent()
                {
                    System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));
                    ok = new Button();
                    okay = new Button();
                    // 
                    // ok
                    // 
                    resources.ApplyResources(ok, "ok");
                    ok.Name = "ok";
                    tips.SetToolTip(ok, resources.GetString("ok.ToolTip"));
                    // 
                    // okay
                    // 
                    resources.ApplyResources(okay, "okay");
                    okay.Name = "okay";
                }
                private Button ok;
                private Button okay;
                private ToolTip tips;
            }
            """;
        const string Kept = """
            <root>
              <data name="ok.Text"><value>OK</value><comment>Kept short.</comment></data>
              <data name="ok.ToolTip"><value>ok</value></data>
              <data name="okay.Text"><value>ok</value></data>
              <data name="accept.Text"><value>long gone</value></data>
              <data name="accept.Size"><value>1, 1</value></data>
              <data name="&gt;&gt;ok.Name"><value>ok</value></data>
              <data name="&gt;&gt;ok.Parent"><value>panel</value></data>
              <data name="&gt;&gt;okay.Parent"><value>ok</value></data>
              <metadata name="ok.Locked"><value>True</value></metadata>
            </root>
            """;
        DesignerSource source = DesignerCode.Read(Code, "Shop.MainForm") ?? throw new InvalidOperationException("The designer code was not read");
        Assert.Equal(Code.Replace("(ok, \"ok\")", "(ok, \"accept\")").Replace("\"ok.ToolTip\"", "\"accept.ToolTip\"").Replace("// ok\n", "// accept\n").Replace("ok.Name = \"ok\"", "ok.Name = \"accept\""),
            TextEdit.Applied(Code, DesignerWriter.Renamed(Code, source, "ok", "accept")));
        string named = Kept.Replace("  <data name=\"accept.Text\"><value>long gone</value></data>\n", string.Empty).Replace("\"ok.", "\"accept.").Replace(";ok.", ";accept.")
            .Replace("accept.Name\"><value>ok<", "accept.Name\"><value>accept<").Replace("okay.Parent\"><value>ok<", "okay.Parent\"><value>accept<");
        Assert.Equal(named, TextEdit.Applied(Kept, ResourceFiles.Rekeyed(Kept, [("ok", "accept")], values: true)));
        // A plain form's values are read by the names its code says, so only what the designer notes goes along.
        Assert.Equal(Kept.Replace("\"ok.Locked", "\"accept.Locked"), TextEdit.Applied(Kept, ResourceFiles.Rekeyed(Kept, [("ok", "accept")], values: false)));
        // A name written with a character by its number is one all the same.
        const string Numbered = "<root>\n  <data name=\"&#111;k.Text\"><value>OK</value></data>\n  <data name=\"ok.Size\"><value>1, 1</value></data>\n</root>";
        Assert.Equal(Numbered.Replace("&#111;k", "accept").Replace("ok.", "accept."), TextEdit.Applied(Numbered, ResourceFiles.Rekeyed(Numbered, [("ok", "accept")], values: true)));
        // Named anew without them, its values are still under the name the code reads them by.
        string left = Code.Replace("ok = new", "accept = new").Replace("(ok,", "(accept,").Replace("ok.Name = \"ok\"", "accept.Name = \"accept\"").Replace("Button ok;", "Button accept;");
        DesignerSource behind = DesignerCode.Read(left, "Shop.MainForm") ?? throw new InvalidOperationException("The renamed designer code was not read");
        Assert.Equal([("ok", "accept")], FormLocalization.LeftBehind(behind.Model()));
        Assert.Equal("ok", DesignerWriter.KeyOf(behind, "accept"));
        Assert.Empty(FormLocalization.LeftBehind(source.Model()));
    }

    private static void NotesKept()
    {
        const string cls = "FormsTreeApp.Blank";
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        string plain = Made(m => FormEdits.Add(m, FormKinds.All["System.Windows.Forms.Button"], string.Empty, 23, 23, modern)?.Changes);
        FormModel model = Model(plain, cls);
        Collapsed made = FormLocalization.Collapsed(model, cls, FormLocalization.Values(null), null, null, model, KindOf, out _) ?? throw new InvalidOperationException("The form was not made localizable");
        string noted = ResourceFiles.WithElements(null, made.Resources, "\n");
        foreach ((string name, string note) in new[] { ("button1.Text", "Kept short."), ("button1.Location", "Beside the &lt;list&gt;") })
        {
            int end = noted.IndexOf("</data>", noted.IndexOf($"name=\"{name}\"", StringComparison.Ordinal), StringComparison.Ordinal);
            noted = noted[..end] + $"  <comment>{note}</comment>\n  " + noted[end..];
        }
        FormModel back = Model(Rewritten(plain, cls, made.Statements), cls);
        string moved = plain.Replace("new Point(23, 23)", "new Point(30, 23)");
        Assert.NotEqual(plain, moved);
        Collapsed edited = FormLocalization.Collapsed(Model(moved, cls), cls, FormLocalization.Values(noted), null, null, back, KindOf, out _) ?? throw new InvalidOperationException("The moved form was not written");
        Assert.Equal(["button1.Location"], edited.Resources.Where(r => r.Kind == "data").Select(r => r.Name));
        Assert.Equal(noted.Replace("<value>23, 23</value>", "<value>30, 23</value>"), ResourceFiles.WithElements(noted, edited.Resources, "\n"));
    }

    /// <summary>A form's designer code with its InitializeComponent written whole from statements.</summary>
    private static string Rewritten(string text, string cls, IReadOnlyList<DesignerStatement> statements)
    {
        DesignerSource source = DesignerCode.Read(text, cls) ?? throw new InvalidOperationException($"{cls}'s designer code was not read");
        IReadOnlyList<string> lines = new FormModel(statements, source.Fields, source.Layout.Qualified).Code.Body(statements) ?? throw new InvalidOperationException("A statement no designer writes");
        return TextEdit.Applied(text, [DesignerWriter.Body(text, source, lines)]);
    }

    /// <summary>What Windows Forms' localizing serializers write of a form's, a button's and a tool tip's kinds, as the drawing says it.</summary>
    private static LocalizedKind? KindOf(string kind) => kind switch
    {
        "" => new LocalizedKind(kind, "System.Windows.Forms.Form")
        {
            Properties = [Localizing("AutoScaleDimensions", "SizeF", Drawing), Localizing("ClientSize", "Size", Drawing), Localizing("Text", "String", null)],
        },
        "Button" => new LocalizedKind(kind, "System.Windows.Forms.Button")
        {
            Control = true,
            Properties =
            [
                Localizing("Enabled", "Boolean", Core) with { Always = "True" }, Localizing("Location", "Point", Drawing), Localizing("Size", "Size", Drawing),
                Localizing("TabIndex", "Int32", Core), Localizing("Text", "String", null), Localizing("Visible", "Boolean", Core) with { Always = "True" },
            ],
        },
        "ToolTip" => new LocalizedKind(kind, "System.Windows.Forms.ToolTip") { Gives = [Localizing("ToolTip", "String", null)] },
        _ => null,
    };

    private const string Drawing = "System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a";

    private const string Core = "mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";

    private static LocalizedProperty Localizing(string name, string type, string? assembly) =>
        new(new DesignProperty(name, "Layout", type, string.Empty) { TypeWritten = type })
        {
            Resx = assembly is null ? null : $"{(type is "Boolean" or "Int32" ? "System" : "System.Drawing")}.{type}, {assembly}",
        };

    /// <summary>Each edit of <paramref name="edits"/> made in turn on a blank form, its code after them.</summary>
    private static string Made(params Func<FormModel, IReadOnlyList<DesignerChange>?>[] edits) =>
        edits.Aggregate(DesignedForms.Blank("Blank").Designer, (text, edit) => Edited(text, edit, "FormsTreeApp.Blank"));

    private static void Holders()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        FormEdited? Add(FormModel model, string type, string holder, IReadOnlyDictionary<string, DesignBounds>? laid = null, (IReadOnlyList<int>, IReadOnlyList<int>)? cells = null) =>
            FormEdits.Add(model, FormKinds.All[$"System.Windows.Forms.{type}"], holder, 23, 23, modern, laid, cells);
        string boxed = Made(m => Add(m, "GroupBox", string.Empty)?.Changes, m => Add(m, "Button", "groupBox1")?.Changes);
        Assert.Contains("        groupBox1.SuspendLayout();\n        SuspendLayout();\n", boxed);
        Assert.Contains("        groupBox1.Controls.Add(button1);\n        groupBox1.Location = new Point(23, 23);\n", boxed);
        Assert.Contains("        groupBox1.ResumeLayout(false);\n        ResumeLayout(false);\n", boxed);
        // A split container's part's section stands in its owner's at the part's name, its brackets inside the owner's.
        string split = Made(m => Add(m, "SplitContainer", string.Empty, Laid("splitContainer1", 0, 0, 400, 300))?.Changes,
            m => Add(m, "Label", "splitContainer1.Panel2", Laid("label1", 23, 23, 38, 15))?.Changes, m => Add(m, "Button", "splitContainer1.Panel1")?.Changes);
        Assert.Contains("        ((System.ComponentModel.ISupportInitialize)splitContainer1).BeginInit();\n        splitContainer1.Panel1.SuspendLayout();\n"
            + "        splitContainer1.Panel2.SuspendLayout();\n        splitContainer1.SuspendLayout();\n", split);
        Assert.Contains("        splitContainer1.Name = \"splitContainer1\";\n        // \n        // splitContainer1.Panel1\n        // \n        splitContainer1.Panel1.Controls.Add(button1);\n"
            + "        // \n        // splitContainer1.Panel2\n        // \n        splitContainer1.Panel2.Controls.Add(label1);\n        splitContainer1.Size", split);
        Assert.Contains("        splitContainer1.Panel1.ResumeLayout(false);\n        splitContainer1.Panel2.ResumeLayout(false);\n        splitContainer1.Panel2.PerformLayout();\n"
            + "        ((System.ComponentModel.ISupportInitialize)splitContainer1).EndInit();\n", split);
        // A flow takes its controls last, where its layout places them; a table at the cell under the point, else the first free.
        string flow = Made(m => Add(m, "FlowLayoutPanel", string.Empty)?.Changes, m => Add(m, "Button", "flowLayoutPanel1", Laid("button1", 3, 3, 75, 23))?.Changes,
            m => Add(m, "Button", "flowLayoutPanel1", Laid("button2", 84, 3, 75, 23))?.Changes);
        Assert.Contains("        flowLayoutPanel1.Controls.Add(button1);\n        flowLayoutPanel1.Controls.Add(button2);\n", flow);
        Assert.Contains("        button2.Location = new Point(84, 3);\n", flow);
        string table = Made(m => Add(m, "TableLayoutPanel", string.Empty)?.Changes, m => Add(m, "Button", "tableLayoutPanel1", cells: ([100, 100], [50, 50]))?.Changes,
            m => Add(m, "Button", "tableLayoutPanel1", cells: ([10, 100], [50, 50]))?.Changes);
        Assert.Contains("        tableLayoutPanel1.Controls.Add(button1, 0, 0);\n        tableLayoutPanel1.Controls.Add(button2, 1, 0);\n", table);
        // A tool tip's text on a button is the tool tip's call, in the button's section by the property's name; none takes it out.
        string tipped = Made(m => Add(m, "ToolTip", string.Empty)?.Changes, m => Add(m, "Button", string.Empty)?.Changes,
            m => FormEdits.Extended(m, "button1", "toolTip1", "ToolTip", new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = "Hi" }));
        Assert.Contains("        button1.Text = \"button1\";\n        toolTip1.SetToolTip(button1, \"Hi\");\n        button1.UseVisualStyleBackColor = true;\n", tipped);
        Assert.DoesNotContain("SetToolTip", Edited(tipped, m => FormEdits.Extended(m, "button1", "toolTip1", "ToolTip", null), "FormsTreeApp.Blank"));
        // A tool tip's own property stands in its own section, never among the calls it makes in the button's.
        string balloon = Edited(tipped, m => FormEdits.Given(m, "toolTip1", "IsBalloon", new DesignerValue(DesignerValueKinds.Literal) { Type = "bool", Text = "true" }), "FormsTreeApp.Blank");
        Assert.Contains("        // \n        // toolTip1\n        // \n        toolTip1.IsBalloon = true;\n", balloon);
        Assert.Contains("        button1.Text = \"button1\";\n        toolTip1.SetToolTip(button1, \"Hi\");\n        button1.UseVisualStyleBackColor = true;\n", balloon);
        // A tool tip's call is met with the button it gives its text to, the tool tip with it: a panel's button after the panel.
        string paneled = Made(m => Add(m, "ToolTip", string.Empty)?.Changes, m => Add(m, "Panel", string.Empty)?.Changes, m => Add(m, "Button", "panel1")?.Changes,
            m => FormEdits.Extended(m, "button1", "toolTip1", "ToolTip", new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = "Hi" }));
        Assert.Equal(["toolTip1", "panel1", "button1"], Model(paneled, "FormsTreeApp.Blank").MetOrder());
        string later = Made(m => Add(m, "Button", string.Empty)?.Changes, m => Add(m, "Label", string.Empty)?.Changes, m => Add(m, "ToolTip", string.Empty)?.Changes,
            m => FormEdits.Extended(m, "button1", "toolTip1", "ToolTip", new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = "Hi" }));
        Assert.Equal(["button1", "toolTip1", "label1"], Model(later, "FormsTreeApp.Blank").MetOrder());
        // A button's property sorted after its tool tip's text stands after the call.
        string aligned = Edited(balloon, m => FormEdits.Given(m, "button1", "TextAlign", new DesignerValue(DesignerValueKinds.Name) { Name = "ContentAlignment.MiddleLeft" }), "FormsTreeApp.Blank");
        Assert.Contains("        button1.Text = \"button1\";\n        button1.TextAlign = ContentAlignment.MiddleLeft;\n        toolTip1.SetToolTip(button1, \"Hi\");\n", aligned);
    }

    /// <summary>Kinds the model knows only by the code Windows Forms writes of a blank form holding a new one: a property grid with
    /// its own colour, and a navigator with an item and its picture, made twice, the second's item renamed after its type.</summary>
    private static void MadeByTemplates()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        ToolboxMaking grid = new(
        [
            "this.propertyGrid1 = new System.Windows.Forms.PropertyGrid();", "this.SuspendLayout();", "// ", "// propertyGrid1", "// ",
            "this.propertyGrid1.BackColor = System.Drawing.SystemColors.Control;", "this.propertyGrid1.Location = new System.Drawing.Point(0, 0);",
            "this.propertyGrid1.Name = \"propertyGrid1\";", "this.propertyGrid1.Size = new System.Drawing.Size(130, 130);", "this.propertyGrid1.TabIndex = 0;",
            "// ", "// Blank", "// ", "this.ClientSize = new System.Drawing.Size(284, 261);", "this.Controls.Add(this.propertyGrid1);", "this.Name = \"Blank\";",
            "this.ResumeLayout(false);",
        ], ["private System.Windows.Forms.PropertyGrid propertyGrid1;"]);
        FormEdited? Make(FormModel model, ToolboxMaking making, string type, IReadOnlyDictionary<string, DesignBounds>? laid) =>
            FormEdits.AddMade(model, type, Templated(making), making.Resources, "FormsTreeApp.Blank", string.Empty, 5, 6, modern, laid);
        string gridded = Made(m => Make(m, grid, "System.Windows.Forms.PropertyGrid", Laid("propertyGrid1", 5, 6, 130, 130))?.Changes);
        Assert.Contains("        propertyGrid1 = new PropertyGrid();\n        SuspendLayout();\n", gridded);
        Assert.Contains("        propertyGrid1.BackColor = SystemColors.Control;\n        propertyGrid1.Location = new Point(5, 6);\n        propertyGrid1.Name = \"propertyGrid1\";\n"
            + "        propertyGrid1.Size = new Size(130, 130);\n        propertyGrid1.TabIndex = 0;\n", gridded);
        Assert.Contains("        Controls.Add(propertyGrid1);\n        Name = \"Blank\";", gridded);
        ToolboxMaking navigator = new(
        [
            "this.components = new System.ComponentModel.Container();",
            "System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(Blank));",
            "this.bindingNavigator1 = new System.Windows.Forms.BindingNavigator(this.components);", "this.bindingNavigatorMoveFirstItem = new System.Windows.Forms.ToolStripButton();",
            "((System.ComponentModel.ISupportInitialize)(this.bindingNavigator1)).BeginInit();", "this.bindingNavigator1.SuspendLayout();", "this.SuspendLayout();",
            "// ", "// bindingNavigator1", "// ",
            "this.bindingNavigator1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {", "this.bindingNavigatorMoveFirstItem});",
            "this.bindingNavigator1.Location = new System.Drawing.Point(0, 0);", "this.bindingNavigator1.MoveFirstItem = this.bindingNavigatorMoveFirstItem;",
            "this.bindingNavigator1.Name = \"bindingNavigator1\";", "this.bindingNavigator1.Size = new System.Drawing.Size(284, 25);", "this.bindingNavigator1.TabIndex = 0;",
            "this.bindingNavigator1.Text = \"bindingNavigator1\";", "// ", "// bindingNavigatorMoveFirstItem", "// ",
            "this.bindingNavigatorMoveFirstItem.Image = ((System.Drawing.Image)(resources.GetObject(\"bindingNavigatorMoveFirstItem.Image\")));",
            "this.bindingNavigatorMoveFirstItem.Name = \"bindingNavigatorMoveFirstItem\";", "this.bindingNavigatorMoveFirstItem.Size = new System.Drawing.Size(23, 22);",
            "this.bindingNavigatorMoveFirstItem.Text = \"Move first\";", "// ", "// Blank", "// ", "this.Controls.Add(this.bindingNavigator1);",
            "((System.ComponentModel.ISupportInitialize)(this.bindingNavigator1)).EndInit();", "this.bindingNavigator1.ResumeLayout(false);", "this.bindingNavigator1.PerformLayout();",
            "this.ResumeLayout(false);", "this.PerformLayout();",
        ], ["private System.Windows.Forms.BindingNavigator bindingNavigator1;", "private System.Windows.Forms.ToolStripButton bindingNavigatorMoveFirstItem;"])
        {
            Resources = [new DesignResourceChange("data", "bindingNavigatorMoveFirstItem.Image", "<data name=\"bindingNavigatorMoveFirstItem.Image\" type=\"System.Drawing.Bitmap, System.Drawing\"><value>AA==</value></data>")],
        };
        FormEdited first = Make(Model(DesignedForms.Blank("Blank").Designer, "FormsTreeApp.Blank"), navigator, "System.Windows.Forms.BindingNavigator", null)!;
        Assert.Equal("bindingNavigatorMoveFirstItem.Image", Assert.Single(first.Resources).Name);
        string navigated = Made(m => first.Changes);
        Assert.Contains("        components = new System.ComponentModel.Container();\n        System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(Blank));\n"
            + "        bindingNavigator1 = new BindingNavigator(components);\n        bindingNavigatorMoveFirstItem = new ToolStripButton();\n", navigated);
        Assert.Contains("        bindingNavigatorMoveFirstItem.Image = (Image)resources.GetObject(\"bindingNavigatorMoveFirstItem.Image\");\n", navigated);
        Assert.Contains("        ((System.ComponentModel.ISupportInitialize)bindingNavigator1).EndInit();\n"
            + "        bindingNavigator1.ResumeLayout(false);\n        bindingNavigator1.PerformLayout();\n        ResumeLayout(false);\n        PerformLayout();\n", navigated);
        FormEdited second = Make(Model(navigated, "FormsTreeApp.Blank"), navigator, "System.Windows.Forms.BindingNavigator", null)!;
        Assert.Equal("toolStripButton1.Image", Assert.Single(second.Resources).Name);
        Assert.Contains("name=\"toolStripButton1.Image\"", second.Resources[0].Xml);
        string twice = Edited(navigated, m => second.Changes, "FormsTreeApp.Blank");
        Assert.Contains("        bindingNavigator2.MoveFirstItem = toolStripButton1;\n        bindingNavigator2.Name = \"bindingNavigator2\";\n", twice);
        Assert.Contains("        bindingNavigator2.TabIndex = 1;\n        bindingNavigator2.Text = \"bindingNavigator2\";\n", twice);
        Assert.Contains("        toolStripButton1.Image = (Image)resources.GetObject(\"toolStripButton1.Image\");\n        toolStripButton1.Name = \"toolStripButton1\";\n", twice);
        Assert.Equal(1, twice.Split("components = new System.ComponentModel.Container();").Length - 1);
    }

    /// <summary>A kind's template read as the model reads designer code.</summary>
    private static FormModel Templated(ToolboxMaking making) =>
        DesignerCode.Read(FormEdits.TemplateText(making), FormEdits.Template) is { } read ? new FormModel(read.Statements, read.Fields, read.Layout.Qualified) : throw new InvalidOperationException("The template did not read");

    /// <summary>The form's font scaled its controls as the drawing laid them out: what changed written, a padding of four equal sides as one.</summary>
    private static void Scaled()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        string buttoned = Made(m => FormEdits.Add(m, FormKinds.All["System.Windows.Forms.Button"], string.Empty, 0, 0, modern)?.Changes);
        DesignScaling Scale(int margin, float width, float height) => new([margin, margin, margin, margin], [0, 0, 0, 0], [0, 0], [0, 0]) { Dimensions = [width, height] };
        DesignedBox Form(int margin, float width, float height, double wide, double high) => new(string.Empty, "Form", null, 0, 0, wide, high, true)
        {
            Scaling = Scale(margin, width, height), ClientWidth = wide, ClientHeight = high,
        };
        DesignedBox Button(int margin) => new("button1", "Button", string.Empty, 0, 0, 75, 23, false) { Scaling = Scale(margin, 0, 0) with { Dimensions = null } };
        string scaled = Edited(buttoned, m => FormEdits.Rescaled(m, [Form(3, 7, 15, 400, 300), Button(3)], [Form(4, 9, 21, 514, 420), Button(4)], [], modern), "FormsTreeApp.Blank");
        Assert.Contains("        button1.Location = new Point(0, 0);\n        button1.Margin = new Padding(4);\n        button1.Name", scaled);
        Assert.Contains("        AutoScaleDimensions = new SizeF(9F, 21F);\n        AutoScaleMode = AutoScaleMode.Font;\n        ClientSize = new Size(514, 420);\n", scaled);
        Assert.Contains("        Margin = new Padding(4);\n        Name = \"Blank\";\n", scaled);
        // A font typed as its converter reads one is written by its family, its size in its unit and its styles.
        DesignProperty font = new("Font", "Appearance", "Font", "Segoe UI, 9pt") { TypeWritten = "Font" };
        FormCode code = Model(buttoned, "FormsTreeApp.Blank").Code;
        CultureInfo english = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal("new Font(\"Segoe UI\", 12F)", code.Value(FormValues.Of(font, "Segoe UI, 12pt", false, english)!));
        Assert.Equal("new Font(\"Consolas\", 10.5F, FontStyle.Bold | FontStyle.Italic)", code.Value(FormValues.Of(font, "Consolas, 10.5pt, style=Italic, Bold", false, english)!));
        Assert.Equal("new Font(\"Segoe UI\", 12F, FontStyle.Regular, GraphicsUnit.Pixel)", code.Value(FormValues.Of(font, "Segoe UI, 12px", false, english)!));
        Assert.Null(FormValues.Of(font, "Segoe UI, 12 apples", false, english));
        // A number past its type is none, as the code giving it would not build.
        foreach ((string type, string least, string most, string past) in new[] { ("Byte", "0", "255", "300"), ("SByte", "-128", "127", "128"), ("Int16", "-32768", "32767", "-32769"), ("UInt16", "0", "65535", "-1") })
        {
            DesignProperty level = new("Level", "Appearance", type, "1") { TypeWritten = type };
            Assert.Equal([least, most], [.. new[] { least, most }.Select(text => code.Value(FormValues.Of(level, text, false, english)!))]);
            Assert.Null(FormValues.Of(level, past, false, english));
        }
    }

    /// <summary>Two buttons, one at the corner and one a step on, and a flow of its own places.</summary>
    private static void StoodApart()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        IReadOnlyList<DesignerChange>? Add(FormModel model, string type, int at) => FormEdits.Add(model, FormKinds.All[$"System.Windows.Forms.{type}"], string.Empty, at, at, modern)?.Changes;
        FormModel form = Model(Made(m => Add(m, "Button", 0), m => Add(m, "Button", 8), m => Add(m, "FlowLayoutPanel", 100)), "FormsTreeApp.Blank");
        (int, int) Stood(string? beside, int room = 400, string holder = "") => FormEdits.Standing(form, holder, beside, (room, room), (75, 23));
        Assert.Equal((16, 16), Stood("button2"));
        Assert.Equal((16, 16), Stood("button1"));
        Assert.Equal((16, 16), Stood(null));
        Assert.Equal((108, 108), Stood("flowLayoutPanel1"));
        Assert.Equal((16, 16), Stood("flowLayoutPanel1", room: 150));
        Assert.Equal((0, 0), Stood("button2", room: 12));
        Assert.Equal((0, 0), Stood("button1", holder: "flowLayoutPanel1"));
    }

    /// <summary>A flow's control dragged before another is added before it, and a table's moved to the free cell it is dropped in.</summary>
    private static void Rearranged()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        FormEdited? Add(FormModel model, string type, string holder) => FormEdits.Add(model, FormKinds.All[$"System.Windows.Forms.{type}"], holder, 0, 0, modern);
        string flow = Made(m => Add(m, "FlowLayoutPanel", string.Empty)?.Changes, m => Add(m, "Button", "flowLayoutPanel1")?.Changes, m => Add(m, "Button", "flowLayoutPanel1")?.Changes);
        Dictionary<string, DesignBounds> laid = new() { ["button1"] = new(3, 3, 75, 23), ["button2"] = new(84, 3, 75, 23) };
        FormEdited before = FormEdits.Rearranged(Model(flow, "FormsTreeApp.Blank"), "button2", -90, 0, laid, null)!;
        Assert.True(before.LaysOut);
        Assert.Contains("        flowLayoutPanel1.Controls.Add(button2);\n        flowLayoutPanel1.Controls.Add(button1);\n", Edited(flow, m => before.Changes, "FormsTreeApp.Blank"));
        Assert.Empty(FormEdits.Rearranged(Model(flow, "FormsTreeApp.Blank"), "button2", 5, 0, laid, null)!.Changes);
        string table = Made(m => Add(m, "TableLayoutPanel", string.Empty)?.Changes, m => Add(m, "Button", "tableLayoutPanel1")?.Changes);
        string celled = Edited(table, m => FormEdits.Rearranged(m, "button1", 100, 50, new Dictionary<string, DesignBounds> { ["button1"] = new(3, 3, 75, 23) }, ([100, 100], [50, 50]))?.Changes,
            "FormsTreeApp.Blank");
        Assert.Contains("        tableLayoutPanel1.Controls.Add(button1, 1, 1);\n", celled);
        // A table's cells are its styles' shares of its room: the Toolbox's two columns and two rows of half each.
        (IReadOnlyList<int> columns, IReadOnlyList<int> rows) = FormEdits.Cells(Model(table, "FormsTreeApp.Blank"), "tableLayoutPanel1", 200, 100)!.Value;
        Assert.Equal([100, 100], columns);
        Assert.Equal([50, 50], rows);
        Assert.Null(FormEdits.Rearranged(Model(table, "FormsTreeApp.Blank"), "tableLayoutPanel1", 5, 5, new Dictionary<string, DesignBounds> { ["tableLayoutPanel1"] = new(0, 0, 200, 100) }, null));
    }

    private static void Resourced()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Threading", "System.Windows.Forms"]);
        FormEdited timed = FormEdits.Add(Model(Tree), FormKinds.All["System.Windows.Forms.Timer"], string.Empty, 0, 0, modern, Laid("timer1.TrayLocation", 17, 17, 0, 0))
            ?? throw new InvalidOperationException("The model made no timer");
        string timer = Edited(Tree, _ => timed.Changes);
        Assert.Equal(Tree.Replace("        Strip = new MenuStrip();\n", "        components = new System.ComponentModel.Container();\n        Strip = new MenuStrip();\n")
            .Replace("        List = new ListBox();\n", "        List = new ListBox();\n        timer1 = new System.Windows.Forms.Timer(components);\n")
            .Replace("    private ListBox List;\n", "    private ListBox List;\n    private System.Windows.Forms.Timer timer1;\n"), timer);
        string resx = ResourceFiles.WithElements(null, timed.Resources, "\n");
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n  <xsd:schema id=\"root\"", resx);
        Assert.EndsWith("  </resheader>\n  <metadata name=\"timer1.TrayLocation\" type=\"System.Drawing.Point, System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a\">\n"
            + "    <value>17, 17</value>\n  </metadata>\n</root>\n", resx);
        (string blank, _) = DesignedForms.Blank("Blank");
        FormEdited menu = FormEdits.Add(Model(blank, "FormsTreeApp.Blank"), FormKinds.All["System.Windows.Forms.MenuStrip"], string.Empty, 0, 0, modern,
            new Dictionary<string, DesignBounds> { ["menuStrip1"] = new(0, 0, 400, 24), ["menuStrip1.TrayLocation"] = new(17, 17, 0, 0) }) ?? throw new InvalidOperationException("The model made no menu");
        Assert.Equal(blank.Replace("        SuspendLayout();\n", "        menuStrip1 = new MenuStrip();\n        SuspendLayout();\n        // \n        // menuStrip1\n        // \n"
                + "        menuStrip1.Location = new Point(0, 0);\n        menuStrip1.Name = \"menuStrip1\";\n        menuStrip1.Size = new Size(400, 24);\n        menuStrip1.TabIndex = 0;\n"
                + "        menuStrip1.Text = \"menuStrip1\";\n")
            .Replace("        Name = \"Blank\";\n", "        Controls.Add(menuStrip1);\n        MainMenuStrip = menuStrip1;\n        Name = \"Blank\";\n")
            .Replace("        ResumeLayout(false);\n", "        ResumeLayout(false);\n        PerformLayout();\n")
            .Replace("    #endregion\n", "    #endregion\n\n    private MenuStrip menuStrip1;\n"), Edited(blank, _ => menu.Changes, "FormsTreeApp.Blank"));
        Assert.Equal(["menuStrip1.TrayLocation"], menu.Resources.Select(r => r.Name));
        // A picture, then the picture box deleted with it.
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");
        DesignProperty image = new("Image", "Appearance", "Image", "(none)") { TypeWritten = "Image", Picture = true };
        FormEdited pictured = FormEdits.Picture(Model(Tree), "FormsTreeApp.MainForm", "Count", image, png) ?? throw new InvalidOperationException("The model kept no picture");
        string withPicture = Edited(Tree, _ => pictured.Changes);
        Assert.Equal(Tree.Replace("        Strip = new MenuStrip();\n", "        System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));\n"
                + "        Strip = new MenuStrip();\n")
            .Replace("        Count.Location = ", "        Count.Image = (Image)resources.GetObject(\"Count.Image\");\n        Count.Location = "), withPicture);
        string pictures = ResourceFiles.WithElements(resx, pictured.Resources, "\n");
        Assert.Contains("  </metadata>\n  <assembly alias=\"System.Drawing\" name=\"System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a\" />\n"
            + "  <data name=\"Count.Image\" type=\"System.Drawing.Bitmap, System.Drawing\" mimetype=\"application/x-microsoft.net.object.bytearray.base64\">\n    <value>\n"
            + "        iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAA\n        AABJRU5ErkJggg==\n</value>\n  </data>\n</root>\n", pictures);
        Assert.Null(FormEdits.Picture(Model(Tree), "FormsTreeApp.MainForm", "Count", image, [1, 2, 3, 4]));
        FormEdited taken = FormEdits.Delete(Model(withPicture), ["Count"]) ?? throw new InvalidOperationException("The model deleted nothing");
        Assert.Equal(Edited(Tree, model => FormEdits.Delete(model, ["Count"])?.Changes), Edited(withPicture, _ => taken.Changes));
        Assert.Equal(resx, ResourceFiles.WithElements(pictures, taken.Resources, "\n"));
        // A strip's only item, then a timer, deleted.
        string itemless = Edited(Tree, model => FormEdits.Delete(model, ["HelpItem"])?.Changes);
        Assert.DoesNotContain("HelpItem", itemless);
        Assert.DoesNotContain("Strip.SuspendLayout();", itemless);
        Assert.DoesNotContain("Strip.PerformLayout();", itemless);
        FormEdited untimed = FormEdits.Delete(Model(timer), ["timer1"]) ?? throw new InvalidOperationException("The timer was not deleted");
        Assert.Equal(Tree.Replace("        Strip = new MenuStrip();\n", "        components = new System.ComponentModel.Container();\n        Strip = new MenuStrip();\n"),
            Edited(timer, _ => untimed.Changes));
        Assert.DoesNotContain("timer1", ResourceFiles.WithElements(resx, untimed.Resources, "\n"));
    }

    private static void ItemsAdded()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        // One typed on the form has what was typed for its Text and is named from it, a letter or digit first; the text stays as typed.
        foreach ((string text, string name) in new[]
        {
            ("File", "fileToolStripMenuItem"), ("Save &As...", "saveAsToolStripMenuItem"), ("&Öffnen", "öffnenToolStripMenuItem"), ("Zoom 100 %", "zoom100ToolStripMenuItem"),
            ("100 %", "toolStripMenuItem1"), ("...", "toolStripMenuItem1"), ("印刷", "印刷ToolStripMenuItem"),
        })
        {
            string typed = Edited(Tree, model => FormEdits.AddItem(model, "HelpItem", "DropDownItems", "System.Windows.Forms.ToolStripMenuItem", modern, null, text)?.Changes);
            Assert.Contains($"        {name}.Text = \"{text}\";\n", typed, StringComparison.Ordinal);
        }
        Assert.Equal(("fileToolStripMenuItem1", "fileToolStripMenuItem2"), (FormKinds.NameFor("ToolStripMenuItem", ["fileToolStripMenuItem"], "File"), FormKinds.NameFor("ToolStripMenuItem", ["fileToolStripMenuItem", "fileToolStripMenuItem1"], "File")));
        string item = Edited(Tree, model => FormEdits.AddItem(model, "HelpItem", "DropDownItems", "System.Windows.Forms.ToolStripMenuItem", modern, Laid("toolStripMenuItem1", 0, 0, 32, 19))?.Changes);
        Assert.Equal(Tree.Replace("        List = new ListBox();\n", "        List = new ListBox();\n        toolStripMenuItem1 = new ToolStripMenuItem();\n")
            .Replace("        HelpItem.Name = \"HelpItem\";\n", "        HelpItem.DropDownItems.AddRange(new ToolStripItem[] { toolStripMenuItem1 });\n        HelpItem.Name = \"HelpItem\";\n")
            .Replace("        List.TabIndex = 6;\n", "        List.TabIndex = 6;\n        // \n        // toolStripMenuItem1\n        // \n        toolStripMenuItem1.Name = \"toolStripMenuItem1\";\n"
                + "        toolStripMenuItem1.Size = new Size(32, 19);\n        toolStripMenuItem1.Text = \"toolStripMenuItem1\";\n")
            .Replace("    private ToolStripMenuItem HelpItem;\n", "    private ToolStripMenuItem HelpItem;\n    private ToolStripMenuItem toolStripMenuItem1;\n"), item);
        string two = Edited(item, model => FormEdits.AddItem(model, "HelpItem", "DropDownItems", "System.Windows.Forms.ToolStripSeparator", modern, Laid("toolStripSeparator1", 0, 0, 6, 6))?.Changes);
        Assert.Contains("        HelpItem.DropDownItems.AddRange(new ToolStripItem[] { toolStripMenuItem1, toolStripSeparator1 });\n", two);
        Assert.Contains("        toolStripSeparator1.Name = \"toolStripSeparator1\";\n        toolStripSeparator1.Size = new Size(6, 6);\n        // \n        // MainForm\n", two);
        string up = Edited(two, model => FormEdits.OrderItem(model, "toolStripSeparator1", -1));
        Assert.Equal(two.Replace("{ toolStripMenuItem1, toolStripSeparator1 }", "{ toolStripSeparator1, toolStripMenuItem1 }")
            .Replace("    private ToolStripMenuItem toolStripMenuItem1;\n    private ToolStripSeparator toolStripSeparator1;\n", "    private ToolStripSeparator toolStripSeparator1;\n    private ToolStripMenuItem toolStripMenuItem1;\n"), up);
        Assert.Empty(FormEdits.OrderItem(Model(up), "toolStripSeparator1", -1)!);
        // A grid's column is made as Windows Forms' own editor makes one, whichever its kind.
        Assert.False(FormEdits.MakesItem("System.Windows.Forms.DataGridViewCheckBoxColumn"));
        Assert.Null(FormEdits.AddItem(Model(DesignedForms.Every, "Shop.EveryControl"), "grid", "Columns", "System.Windows.Forms.ColumnHeader", FormKinds.Spelling(true, [])));
        string labelled = Edited(DesignedForms.Every, model => FormEdits.AddItem(model, "status", "Items", "System.Windows.Forms.ToolStripStatusLabel", FormKinds.Spelling(true, []),
            Laid("toolStripStatusLabel1", 0, 0, 118, 17))?.Changes, "Shop.EveryControl");
        Assert.Contains("            this.status.SuspendLayout();\n            this.SuspendLayout();\n", labelled);
        Assert.Contains("            this.status.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {\n            this.toolStripStatusLabel1});\n            this.status.Location", labelled);
        Assert.Contains("            this.status.ResumeLayout(false);\n            this.status.PerformLayout();\n            this.ResumeLayout(false);\n", labelled);
    }

    private static void LaidOut()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Windows.Forms"]);
        string tabbed = Edited(Tree, model => FormEdits.Add(model, FormKinds.All["System.Windows.Forms.TabControl"], string.Empty, 220, 120, modern,
            new Dictionary<string, DesignBounds> { ["tabPage1"] = new(4, 24, 192, 72), ["tabPage2"] = new(4, 24, 192, 72) })?.Changes);
        Assert.Equal(Tree.Replace("        List = new ListBox();\n", "        List = new ListBox();\n        tabControl1 = new TabControl();\n        tabPage1 = new TabPage();\n        tabPage2 = new TabPage();\n")
            .Replace("        Bold.SuspendLayout();\n", "        Bold.SuspendLayout();\n        tabControl1.SuspendLayout();\n")
            .Replace("        List.TabIndex = 6;\n", "        List.TabIndex = 6;\n        // \n        // tabControl1\n        // \n        tabControl1.Controls.Add(tabPage1);\n        tabControl1.Controls.Add(tabPage2);\n"
                + "        tabControl1.Location = new Point(220, 120);\n        tabControl1.Name = \"tabControl1\";\n        tabControl1.SelectedIndex = 0;\n        tabControl1.Size = new Size(200, 100);\n"
                + "        tabControl1.TabIndex = 7;\n" + Page(1) + Page(2))
            .Replace("        Controls.Add(List);\n", "        Controls.Add(tabControl1);\n        Controls.Add(List);\n")
            .Replace("        Bold.PerformLayout();\n", "        Bold.PerformLayout();\n        tabControl1.ResumeLayout(false);\n")
            .Replace("    private ListBox List;\n", "    private ListBox List;\n    private TabControl tabControl1;\n    private TabPage tabPage1;\n    private TabPage tabPage2;\n"), tabbed);
        string moved = Edited(tabbed, model => FormEdits.OrderItem(model, "tabPage2", -1));
        Assert.Equal(tabbed.Replace("        tabControl1.Controls.Add(tabPage1);\n        tabControl1.Controls.Add(tabPage2);\n", "        tabControl1.Controls.Add(tabPage2);\n        tabControl1.Controls.Add(tabPage1);\n")
            .Replace("    private TabPage tabPage1;\n    private TabPage tabPage2;\n", "    private TabPage tabPage2;\n    private TabPage tabPage1;\n"), moved);
        (string blank, _) = DesignedForms.Blank("Blank");
        string filled = Edited(blank, model => FormEdits.Add(model, FormKinds.All["System.Windows.Forms.SplitContainer"], string.Empty, 0, 0, modern,
            new Dictionary<string, DesignBounds> { ["splitContainer1"] = new(0, 0, 400, 300), ["splitContainer1.Panel1"] = new(0, 0, 133, 300) })?.Changes, "FormsTreeApp.Blank");
        Assert.Equal(blank.Replace("        SuspendLayout();\n", "        splitContainer1 = new SplitContainer();\n        ((System.ComponentModel.ISupportInitialize)splitContainer1).BeginInit();\n"
                + "        splitContainer1.SuspendLayout();\n        SuspendLayout();\n        // \n        // splitContainer1\n        // \n        splitContainer1.Dock = DockStyle.Fill;\n"
                + "        splitContainer1.Location = new Point(0, 0);\n        splitContainer1.Name = \"splitContainer1\";\n        splitContainer1.Size = new Size(400, 300);\n"
                + "        splitContainer1.SplitterDistance = 133;\n        splitContainer1.TabIndex = 0;\n        splitContainer1.Text = \"splitContainer1\";\n")
            .Replace("        Name = \"Blank\";\n", "        Controls.Add(splitContainer1);\n        Name = \"Blank\";\n")
            .Replace("        ResumeLayout(false);\n", "        ((System.ComponentModel.ISupportInitialize)splitContainer1).EndInit();\n        splitContainer1.ResumeLayout(false);\n        ResumeLayout(false);\n")
            .Replace("    #endregion\n", "    #endregion\n\n    private SplitContainer splitContainer1;\n"), filled);
        string beside = Edited(Tree, model => FormEdits.Add(model, FormKinds.All["System.Windows.Forms.SplitContainer"], string.Empty, 220, 120, modern)?.Changes);
        Assert.Contains("        splitContainer1.Location = new Point(220, 120);\n        splitContainer1.Name = \"splitContainer1\";\n        splitContainer1.Size = new Size(150, 100);\n"
            + "        splitContainer1.TabIndex = 7;\n", beside);
        Assert.DoesNotContain("splitContainer1.Dock", beside);
        Assert.Equal(Tree.Replace("Strip.Size = new Size(480, 24);", "Strip.Size = new Size(480, 27);").Replace("HelpItem.Size = new Size(44, 20);", "HelpItem.Size = new Size(44, 23);"),
            Edited(Tree, model => FormEdits.Relaid(model, new Dictionary<string, DesignBounds> { ["Strip"] = new(0, 0, 480, 24), ["HelpItem"] = new(2, 2, 44, 20), ["Count"] = new(12, 36, 100, 30) },
                new Dictionary<string, DesignBounds> { ["Strip"] = new(0, 0, 480, 27), ["HelpItem"] = new(2, 2, 44, 23), ["Count"] = new(12, 36, 100, 30) }, [])));

        static string Page(int number) => $"        // \n        // tabPage{number}\n        // \n        tabPage{number}.Location = new Point(4, 24);\n        tabPage{number}.Name = \"tabPage{number}\";\n"
            + $"        tabPage{number}.Padding = new Padding(3);\n        tabPage{number}.Size = new Size(192, 72);\n        tabPage{number}.TabIndex = {number - 1};\n"
            + $"        tabPage{number}.Text = \"tabPage{number}\";\n        tabPage{number}.UseVisualStyleBackColor = true;\n";
    }

    /// <summary>One component's bounds as the drawing lays it out.</summary>
    private static Dictionary<string, DesignBounds> Laid(string component, int x, int y, int width, int height) => new() { [component] = new DesignBounds(x, y, width, height) };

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
            Assert.Equal([.. source.Fields.Select(f => f.Name).Where(f => f != FormModel.Container)], model.MetOrder());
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
        string sized = Edited(Tree, model => FormEdits.Resize(model, "Count", 12, 36, 100, 31, measured: false)?.Changes);
        Assert.Equal(Tree.Replace("Count.Size = new Size(100, 30);", "Count.Size = new Size(100, 31);"), sized);
        // A label sizing itself is laid out as asked, then takes only what the layout made of it; a docked strip stays put.
        Assert.True(FormEdits.Resize(Model(Tree), "Counter", 124, 43, 120, 20, measured: false) is { LaysOut: true, Changes.Count: > 0 });
        Assert.True(FormEdits.Resize(Model(Tree), "Counter", 124, 43, 120, 20, measured: true) is { Changes.Count: 0 });
        Assert.Empty(FormEdits.Move(Model(Tree), ["Strip"], 5, 5)!);
        string anchored = Edited(Tree, model => FormEdits.Given(model, "Count", "Anchor", new DesignerValue(DesignerValueKinds.Name) { Name = "AnchorStyles.Bottom" }));
        Assert.Equal(Tree.Replace("        Count.Location = new Point(12, 36);\n", "        Count.Anchor = AnchorStyles.Bottom;\n        Count.Location = new Point(12, 36);\n"), anchored);
        string front = Edited(Tree, model => FormEdits.Order(model, "Count", front: true));
        Assert.Equal(Tree.Replace("        Controls.Add(Count);\n", string.Empty).Replace("        Controls.Add(List);\n", "        Controls.Add(Count);\n        Controls.Add(List);\n"), front);
        string back = Edited(Tree, model => FormEdits.Order(model, "List", front: false));
        Assert.Equal(Tree.Replace("        Controls.Add(List);\n", string.Empty).Replace("        Controls.Add(Strip);\n", "        Controls.Add(Strip);\n        Controls.Add(List);\n"), back);
        string qualified = Edited(DesignedForms.Every, model => FormEdits.Move(model, ["title"], -2, 5), "Shop.EveryControl");
        Assert.Equal(DesignedForms.Every.Replace("this.title.Location = new System.Drawing.Point(252, 62);", "this.title.Location = new System.Drawing.Point(250, 67);"), qualified);
        // A flow's control dragged with others stays where the flow lays it.
        Assert.Empty(FormEdits.Move(Model(DesignedForms.Every, "Shop.EveryControl"), ["button"], 1, 1)!);
    }

    private static void Deleted()
    {
        string deleted = Edited(Tree, model => FormEdits.Delete(model, ["Count"])?.Changes);
        string expected = Tree.Replace("        Count = new Button();\n", string.Empty)
            .Replace("        // \n        // Count\n        // \n        Count.Location = new Point(12, 36);\n        Count.Name = \"Count\";\n        Count.Size = new Size(100, 30);\n"
                + "        Count.TabIndex = 1;\n        Count.Text = \"Count\";\n        Count.UseVisualStyleBackColor = true;\n        Count.Click += OnCount;\n", string.Empty)
            .Replace("        Controls.Add(Count);\n", string.Empty).Replace("    private Button Count;\n", string.Empty);
        Assert.Equal(expected, deleted);
        string emptied = Edited(Tree, model => FormEdits.Delete(model, ["Bold"])?.Changes);
        Assert.DoesNotContain("Inside", emptied);
        Assert.DoesNotContain("Bold", emptied);
        string inner = Edited(Tree, model => FormEdits.Delete(model, ["Inside"])?.Changes);
        Assert.DoesNotContain("Bold.SuspendLayout();", inner);
        Assert.DoesNotContain("Bold.ResumeLayout(false);", inner);
        Assert.Contains("        Bold.Font = new Font(\"Segoe UI\", 9F, FontStyle.Bold);\n", inner);
        string table = Edited(DesignedForms.Every, model => FormEdits.Delete(model, ["table"])?.Changes, "Shop.EveryControl");
        Assert.DoesNotContain("table", table);
        Assert.DoesNotContain("radio", table);
        Assert.DoesNotContain("this.split.Panel1.SuspendLayout();", table);
        Assert.Contains("this.split.Panel2.SuspendLayout();", table);
        string grid = Edited(DesignedForms.Every, model => FormEdits.Delete(model, ["grid"])?.Changes, "Shop.EveryControl");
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
        Assert.Equal(Tree.Replace("        Count.Text = \"Count\";\n", string.Empty), Edited(Tree, model => FormEdits.Reset(model, "Count", "Text")?.Changes));
        // A label sizing itself to its text is laid out by the drawing as its text changes.
        Assert.True(FormEdits.Lays(Model(Tree), "Counter", "Text") && !FormEdits.Lays(Model(Tree), "Count", "Text"));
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
    }

    private static void Added()
    {
        Func<string, string> modern = FormKinds.Spelling(false, ["System", "System.Drawing", "System.Threading", "System.Windows.Forms"]);
        string button = Edited(Tree, model => FormEdits.Add(model, FormKinds.All["System.Windows.Forms.Button"], string.Empty, 0, 0, modern)?.Changes);
        Assert.Equal(Tree.Replace("        List = new ListBox();\n", "        List = new ListBox();\n        button1 = new Button();\n")
            .Replace("        List.TabIndex = 6;\n", "        List.TabIndex = 6;\n        // \n        // button1\n        // \n        button1.Location = new Point(0, 0);\n        button1.Name = \"button1\";\n"
                + "        button1.Size = new Size(75, 23);\n        button1.TabIndex = 7;\n        button1.Text = \"button1\";\n        button1.UseVisualStyleBackColor = true;\n")
            .Replace("        Controls.Add(List);\n", "        Controls.Add(button1);\n        Controls.Add(List);\n")
            .Replace("    private ListBox List;\n", "    private ListBox List;\n    private Button button1;\n"), button);
        string labelled = Edited(Tree, model => FormEdits.Add(model, FormKinds.All["System.Windows.Forms.Label"], string.Empty, 5, 6, modern,
            Laid("label1", 5, 6, 41, 17))?.Changes);
        Assert.Contains("        label1.AutoSize = true;\n        label1.Location = new Point(5, 6);\n        label1.Name = \"label1\";\n        label1.Size = new Size(41, 17);\n"
            + "        label1.TabIndex = 7;\n        label1.Text = \"label1\";\n", labelled);
        string empty = Edited(Tree, model => FormEdits.Delete(model, ["Inside"])?.Changes).Replace("        Bold.Font = new Font(\"Segoe UI\", 9F, FontStyle.Bold);\n", string.Empty);
        // In a panel of a bold font, a text box takes the size the drawing measures it at there.
        Assert.True(FormEdits.Add(Model(Tree), FormKinds.All["System.Windows.Forms.TextBox"], "Bold", 0, 0, modern) is { Measures: ["textBox1"] });
        string boxed = Edited(empty, model => FormEdits.Add(model, FormKinds.All["System.Windows.Forms.TextBox"], "Bold", 0, 0, modern)?.Changes);
        Assert.Equal(empty.Replace("        List = new ListBox();\n", "        List = new ListBox();\n        textBox1 = new TextBox();\n")
            .Replace("        Strip.SuspendLayout();\n", "        Strip.SuspendLayout();\n        Bold.SuspendLayout();\n")
            .Replace("        List.TabIndex = 6;\n", "        List.TabIndex = 6;\n        // \n        // textBox1\n        // \n        textBox1.Location = new Point(0, 0);\n        textBox1.Name = \"textBox1\";\n"
                + "        textBox1.Size = new Size(100, 23);\n        textBox1.TabIndex = 0;\n")
            .Replace("        Bold.Location = ", "        Bold.Controls.Add(textBox1);\n        Bold.Location = ")
            .Replace("        Strip.PerformLayout();\n", "        Strip.PerformLayout();\n        Bold.ResumeLayout(false);\n        Bold.PerformLayout();\n")
            .Replace("    private Panel Bold;\n", "    private Panel Bold;\n    private TextBox textBox1;\n"), boxed);
        Assert.Null(FormEdits.Add(Model(Tree), FormKinds.All["System.Windows.Forms.Button"], "Strip", 0, 0, modern));
        // A container of the project's own takes controls, whatever its type is called.
        Assert.NotNull(FormEdits.Add(Model(Tree.Replace("Bold = new Panel();", "Bold = new Cards();", StringComparison.Ordinal)), FormKinds.All["System.Windows.Forms.TextBox"], "Bold", 0, 0, modern));
        string dropped = Edited(DesignedForms.Every, model => FormEdits.Add(model, FormKinds.All["System.Windows.Forms.NumericUpDown"], string.Empty, 10, 20, FormKinds.Spelling(true, []))?.Changes,
            "Shop.EveryControl");
        Assert.Equal(DesignedForms.Every.Replace("            this.timer = new System.Windows.Forms.Timer(this.components);\n",
                "            this.timer = new System.Windows.Forms.Timer(this.components);\n            this.numericUpDown1 = new System.Windows.Forms.NumericUpDown();\n")
            .Replace("            this.SuspendLayout();\n", "            ((System.ComponentModel.ISupportInitialize)(this.numericUpDown1)).BeginInit();\n            this.SuspendLayout();\n")
            .Replace("            this.timer.Tick += new System.EventHandler(this.OnTick);\n", "            this.timer.Tick += new System.EventHandler(this.OnTick);\n            // \n            // numericUpDown1\n            // \n"
                + "            this.numericUpDown1.Location = new System.Drawing.Point(10, 20);\n            this.numericUpDown1.Name = \"numericUpDown1\";\n"
                + "            this.numericUpDown1.Size = new System.Drawing.Size(120, 23);\n            this.numericUpDown1.TabIndex = 3;\n")
            .Replace("            this.Controls.Add(this.split);\n", "            this.Controls.Add(this.numericUpDown1);\n            this.Controls.Add(this.split);\n")
            .Replace("            this.ResumeLayout(false);\n", "            ((System.ComponentModel.ISupportInitialize)(this.numericUpDown1)).EndInit();\n            this.ResumeLayout(false);\n")
            .Replace("        private System.Windows.Forms.Timer timer;\n", "        private System.Windows.Forms.Timer timer;\n        private System.Windows.Forms.NumericUpDown numericUpDown1;\n"), dropped);
    }

    private static void CopiedAndPasted()
    {
        string copied = FormEdits.Copied(Model(Tree), "Bold") ?? throw new InvalidOperationException("Bold was not copied");
        Assert.Null(FormEdits.Copied(Model(Tree), "HelpItem"));
        DesignerSource copy = DesignerCode.Read(copied, FormEdits.Copies) ?? throw new InvalidOperationException($"The copy was not read:\n{copied}");
        FormModel copying = new(copy.Statements, copy.Fields, copy.Layout.Qualified);
        string pasted = Edited(Tree, model => FormEdits.Pasting(model, copying, string.Empty, (480, 280)) is { Tops: [var top] } paste ? FormEdits.Pasted(model, copying, paste, top, string.Empty) : null);
        Assert.Equal(Tree.Replace("        List = new ListBox();\n", "        List = new ListBox();\n        panel1 = new Panel();\n        label1 = new Label();\n")
            .Replace("        Bold.SuspendLayout();\n        SuspendLayout();\n", "        Bold.SuspendLayout();\n        panel1.SuspendLayout();\n        SuspendLayout();\n")
            .Replace("        List.TabIndex = 6;\n", "        List.TabIndex = 6;\n        // \n        // panel1\n        // \n        panel1.Controls.Add(label1);\n"
                + "        panel1.Font = new Font(\"Segoe UI\", 9F, FontStyle.Bold);\n        panel1.Location = new Point(140, 120);\n        panel1.Name = \"panel1\";\n"
                + "        panel1.Size = new Size(200, 40);\n        panel1.TabIndex = 7;\n        // \n        // label1\n        // \n        label1.AutoSize = true;\n"
                + "        label1.Location = new Point(3, 10);\n        label1.Name = \"label1\";\n        label1.Size = new Size(120, 15);\n        label1.TabIndex = 0;\n"
                + "        label1.Text = \"Bold as its panel\";\n")
            .Replace("        Controls.Add(List);\n", "        Controls.Add(panel1);\n        Controls.Add(List);\n")
            .Replace("        ResumeLayout(false);\n        PerformLayout();\n", "        panel1.ResumeLayout(false);\n        panel1.PerformLayout();\n        ResumeLayout(false);\n        PerformLayout();\n")
            .Replace("    private ListBox List;\n", "    private ListBox List;\n    private Panel panel1;\n    private Label label1;\n"), pasted);
    }

    private static void MovedBetweenHolders()
    {
        Dictionary<string, DesignBounds> none = [];
        string into = Edited(Tree, model => FormEdits.MoveInto(model, "Count", "Bold", 150, 5, none)?.Changes);
        Assert.Equal(Tree.Replace("        Bold.Controls.Add(Inside);\n", "        Bold.Controls.Add(Count);\n        Bold.Controls.Add(Inside);\n")
            .Replace("Count.Location = new Point(12, 36);", "Count.Location = new Point(150, 5);").Replace("        Controls.Add(Count);\n", string.Empty), into);
        // A label sizing itself to its text, out of a bold panel, is laid out by the drawing in the form's font.
        Assert.True(FormEdits.MoveInto(Model(Tree), "Inside", string.Empty, 15, 126, none) is { LaysOut: true });
        string plain = Tree.Replace("        Bold.Font = new Font(\"Segoe UI\", 9F, FontStyle.Bold);\n", string.Empty);
        string outOf = Edited(plain, model => FormEdits.MoveInto(model, "Inside", string.Empty, 15, 126, none)?.Changes);
        Assert.Equal(plain.Replace("        Bold.SuspendLayout();\n", string.Empty).Replace("        Bold.Controls.Add(Inside);\n", string.Empty)
            .Replace("Inside.Location = new Point(3, 10);", "Inside.Location = new Point(15, 126);").Replace("        Controls.Add(List);\n", "        Controls.Add(Inside);\n        Controls.Add(List);\n")
            .Replace("        Bold.ResumeLayout(false);\n        Bold.PerformLayout();\n", string.Empty), outOf);
        Assert.Null(FormEdits.MoveInto(Model(Tree), "Bold", "Bold", 0, 0, none));
        string listed = Edited(Tree, model => FormEdits.Items(model, "List", "Items", "One\r\nTwo\r\n"));
        Assert.Equal(Tree.Replace("        List.ItemHeight = 15;\n", "        List.ItemHeight = 15;\n        List.Items.AddRange(new object[] { \"One\", \"Two\" });\n"), listed);
        Assert.Equal(Tree, Edited(listed, model => FormEdits.Items(model, "List", "Items", string.Empty)));
        // A list whose AddRange takes words alone, as what a text box completes with.
        string completes = Edited(Tree, model => FormEdits.Items(model, "List", "AutoCompleteCustomSource", "One\nTwo", "string"));
        Assert.Contains("List.AutoCompleteCustomSource.AddRange(new string[] { \"One\", \"Two\" });\n", completes, StringComparison.Ordinal);
        Assert.Equal(completes, Edited(completes, model => FormEdits.Items(model, "List", "AutoCompleteCustomSource", "One\nTwo", "string")));
    }

    /// <summary>A local goes only with the last line that reads it: one the edit took nothing from stays, as does one that code no designer writes still names.</summary>
    private static void LocalsStay()
    {
        const string First = "        Strip = new MenuStrip();\n", Colored = "        Count.BackColor = shade;\n", Shade = "        Color shade = Color.FromArgb(1, 2, 3);\n";
        foreach ((string declared, string read) in new[]
        {
            ("        var version = Application.ProductVersion;\n", "        Text = \"Viewer \" + version;\n"),
            ("        var version = Application.ProductVersion;\n", "        if (version.Length > 3)\n        {\n            Counter.Visible = false;\n        }\n"),
            ("        var version = Application.ProductVersion;\n", "        Counter.Click += (_, _) => MessageBox.Show(version);\n"),
            ("        var version = Application.ProductVersion;\n", string.Empty),
            (Shade, "        Text = \"Viewer \" + shade;\n"),
        })
        {
            string held = Tree.Replace(First, declared + (declared == Shade ? string.Empty : Shade) + First).Replace("        Count.Location = ", Colored + "        Count.Location = ")
                .Replace("        ResumeLayout(false);\n", read + "        ResumeLayout(false);\n");
            foreach ((string what, string edited) in new[]
            {
                ("a control deleted", Edited(held, model => FormEdits.Delete(model, ["Count"])?.Changes)), ("a property reset", Edited(held, model => FormEdits.Reset(model, "Count", "BackColor")?.Changes)),
            })
            {
                Assert.DoesNotContain(Colored, edited);
                Assert.True(edited.Contains(declared, StringComparison.Ordinal) && edited.Contains(read, StringComparison.Ordinal), $"{what} took out a local that the code still reads, or never touched: {declared}{read}");
                Assert.True((declared == Shade) == edited.Contains(Shade, StringComparison.Ordinal), $"{what} left a local only its line read, or took one still read: {read}");
            }
        }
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
