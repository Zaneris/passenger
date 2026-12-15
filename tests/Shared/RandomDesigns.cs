using Passenger.Core;
using Passenger.Languages.WinForms;

namespace Passenger.TestTables;

/// <summary>Windows Forms designer files drawn at random: as the .NET Framework's designer writes one or .NET's, its columns
/// made with a cast or not, its collections filled as a designer fills them or by hand, in the designer's order or a control
/// at a time, with lines no designer reads mixed in, and what Passenger 0.5.5's copies of a table's styles left behind. Each
/// compiles, with the form's code beside it. For the edits' rounds over a model of the designer (the unit tests) and over
/// Windows Forms' own (on Windows), linked into both.</summary>
public static class RandomDesigns
{
    public const string Name = "Form1";
    public const string Class = "App.Form1";

    /// <summary>The form's own code: its constructor, and what its designer file's lines call.</summary>
    public const string Code = """
        namespace App;

        public partial class Form1 : System.Windows.Forms.Form
        {
            public Form1()
            {
                InitializeComponent();
            }

            private static void Own(params object[] given)
            {
            }

            private static System.Windows.Forms.ColumnHeader MakeColumn() => new();
        }

        internal static class Strings
        {
            public static string Title => "Title";
        }

        internal sealed class Missing : System.Windows.Forms.Control
        {
        }

        """;

    /// <summary>The kinds the model holds, then those only Windows Forms' own designer is asked of.</summary>
    private static readonly string[] Plain = ["Button", "Label", "ListView", "ComboBox", "TableLayoutPanel", "Panel", "Missing"];
    private static readonly string[] Rich = [.. Plain, "DataGridView", "TreeView", "MenuStrip", "TabControl", "GroupBox"];

    /// <summary>A form's designer file, <paramref name="rich"/> with the kinds the model doesn't hold, and whether it is usual,
    /// as a third are: every line as one of Visual Studio's designers writes it, items, nodes and cell styles in locals, but
    /// for the styles 0.5.5 may have repeated. No edit of a usual form is refused for what its code holds.</summary>
    public static (string Text, bool Usual) Drawn(Random random, bool rich = false)
    {
        Drawing form = new(random, rich);
        return (form.Written(), form.Usual);
    }

    /// <summary>A designer file's statements, as it writes them.</summary>
    public static List<string> Statements(string text, DesignerSource source) => [.. source.Layout.Statements.Select(s => text[s.Start..s.End])];

    /// <summary>The places of a designer file's statements that no designer reads, or that hang on a local or on a component
    /// made in a way it doesn't read.</summary>
    public static IReadOnlyList<int> Unread(DesignerSource source)
    {
        string[] own = ["Own", "Strings", "MakeColumn", "DesignMode"];
        HashSet<string> held = [.. source.Statements.Where(s => s is { Act: DesignerAct.Other, Target.Length: > 0, Value.Type: { } type } && !type.EndsWith("ResourceManager", StringComparison.Ordinal)).Select(s => s.Target), .. own,
            .. source.Statements.Where(s => s.Act == DesignerAct.Create && (s.Value is not { Kind: DesignerValueKinds.New, Type: { } type } || type == "Missing")).Select(s => s.Target)];
        return [.. Enumerable.Range(0, source.Statements.Count).Where(i => source.Statements[i] is { } s && (s.Names().Any(held.Contains) || s is { Act: DesignerAct.Other, Target: "" }))];
    }

    /// <summary>The first line an edit lost or changed of those the designer doesn't read (<paramref name="unread"/>, their
    /// places), in words: all stand as they were and in their order, but a component's taken out (<paramref name="gone"/>)
    /// and those of locals nothing names any more, which name no component that stays. Null where none is.</summary>
    public static string? Lost(string before, DesignerSource source, string after, DesignerSource read, IEnumerable<int> unread, IReadOnlySet<string> gone)
    {
        List<string> texts = Statements(before, source);
        List<string> left = Statements(after, read);
        HashSet<string> locals = [.. source.Statements.Where(s => s.Act == DesignerAct.Other && s.Target.Length > 0).Select(s => s.Target)];
        HashSet<string> named = [.. read.Statements.SelectMany(s => s.Names())];
        HashSet<string> staying = [.. read.Fields.Select(f => f.Name)];
        int from = 0;
        foreach (int at in unread.Order())
        {
            int found = left.IndexOf(texts[at], from);
            if (found >= 0)
            {
                from = found + 1;
            }
            else if (source.Statements[at].Owner(locals) is not { } owner || !gone.Contains(owner)
                && !(gone.Count > 0 && locals.Contains(owner) && !named.Contains(owner) && !source.Statements[at].Names().Any(staying.Contains)))
            {
                return $"a line the designer doesn't read is lost or changed: {texts[at]}";
            }
        }
        return null;
    }

    /// <summary>One form being drawn: its lines so far, in the spelling of the designer it is as if written by.</summary>
    private sealed class Drawing(Random random, bool rich)
    {
        private readonly bool old = random.Next(2) == 0;

        public bool Usual { get; } = random.Next(3) == 0;
        private readonly List<string> locals = [];
        private readonly List<string> makes = [];
        private readonly List<(string Name, List<string> Lines)> sections = [];
        private readonly List<string> fields = [];
        private readonly Dictionary<string, int> numbers = [];

        private string Self => old ? "this." : string.Empty;

        private string Forms => old ? "System.Windows.Forms." : string.Empty;

        private string Draws => old ? "System.Drawing." : string.Empty;

        /// <summary>Whether a line no designer writes goes in here, one time in so many; never in a usual form.</summary>
        private bool Odd(int oneIn) => !Usual && random.Next(oneIn) == 0;

        private string Field(string type, string? made = null)
        {
            string stem = char.ToLowerInvariant(type[0]) + type[1..];
            string name = stem + (numbers[stem] = numbers.GetValueOrDefault(stem) + 1);
            string written = type == "Missing" ? type : Forms + type;
            fields.Add($"private {written} {name};");
            makes.Add($"{Self}{name} = {made ?? $"new {written}()"};");
            return name;
        }

        private string Local(string type, string arguments)
        {
            string stem = char.ToLowerInvariant(type[0]) + type[1..];
            string name = stem + (numbers[stem] = numbers.GetValueOrDefault(stem) + 1);
            locals.Add($"{Forms}{type} {name} = new {Forms}{type}({arguments});");
            return name;
        }

        private string Listed(string type, IEnumerable<string> names) => $"new {Forms}{type}[] {{ {string.Join(", ", names)} }}";

        public string Written()
        {
            List<string> held = [];
            for (int left = random.Next(1, 6); left > 0; left--)
            {
                held.Add(Control(1));
            }
            List<string> form = [$"{Self}ClientSize = new {Draws}Size(400, 300);"];
            held = [.. held.OrderBy(_ => random.Next())];
            bool each = Odd(6);
            if (!each)
            {
                if (Odd(8))
                {
                    // What 0.5.5 left of a form that adds its controls at once: each added by itself too.
                    form.AddRange(held.OrderBy(_ => random.Next()).Select(h => $"{Self}Controls.Add({Self}{h});"));
                    form.Add($"{Self}Controls.AddRange({Listed("Control", held.Select(h => Self + h))});");
                }
                else
                {
                    form.AddRange(Odd(5) ? [$"{Self}Controls.AddRange({Listed("Control", held.Select(h => Self + h))});"] : held.Select(h => $"{Self}Controls.Add({Self}{h});"));
                }
            }
            form.Add($"{Self}Text = \"Form\";");
            if (Odd(5))
            {
                form.Insert(random.Next(form.Count + 1), "Own();");
            }

            List<string> body = [.. locals];
            List<string> laid = [.. sections.Where(s => s.Lines.Any(l => l.Contains(".Controls.Add", StringComparison.Ordinal)) || s.Name.StartsWith("table", StringComparison.Ordinal)).Select(s => s.Name)];
            if (each || Odd(4))
            {
                // By hand: each component made just before its own lines, what it holds before it, and at times put on the form just after them.
                body.AddRange(sections.SelectMany(s => makes.Where(m => m.StartsWith($"{Self}{s.Name} =", StringComparison.Ordinal)).Concat(s.Lines)
                    .Concat(each && held.Contains(s.Name) ? [$"{Self}Controls.Add({Self}{s.Name});"] : [])));
                body.AddRange([.. laid.Select(t => $"{Self}{t}.SuspendLayout();"), $"{Self}SuspendLayout();", .. form]);
            }
            else
            {
                body.AddRange([.. makes, .. laid.Select(t => $"{Self}{t}.SuspendLayout();"), $"{Self}SuspendLayout();"]);
                foreach ((string name, List<string> lines) in sections)
                {
                    body.AddRange(["// ", $"// {name}", "// ", .. lines]);
                }
                body.AddRange(["// ", $"// {Name}", "// ", .. form]);
            }
            body.AddRange([.. laid.Select(t => $"{Self}{t}.ResumeLayout(false);"), $"{Self}ResumeLayout(false);"]);
            return $"namespace App\n{{\n    partial class {Name}\n    {{\n        #region Windows Form Designer generated code\n\n        private void InitializeComponent()\n        {{\n"
                + string.Concat(body.Select(l => $"            {l}\n")) + "        }\n\n        #endregion\n\n" + string.Concat(fields.Select(f => $"        {f}\n")) + "    }\n}\n";
        }

        /// <summary>A control with its own section and what it holds, by its name; <paramref name="depth"/> how deep it lies.</summary>
        private string Control(int depth)
        {
            string[] kinds = rich ? Rich : Plain;
            string type = kinds[random.Next(kinds.Length)];
            while (Usual && type == "Missing")
            {
                type = kinds[random.Next(kinds.Length)];
            }
            string name = Field(type);
            string on = $"{Self}{name}.";
            List<string> lines = Held(type, on, depth);
            if (type != "MenuStrip" && random.Next(4) == 0)
            {
                // Docked, its written size seldom what docking gives it; or anchored in what may be.
                lines.Insert(0, type is "Panel" or "GroupBox" ? $"{on}Dock = {Forms}DockStyle.{new[] { "Left", "Bottom", "Fill" }[random.Next(3)]};"
                    : $"{on}Anchor = {Forms}AnchorStyles.{new[] { "None", "Bottom", "Right" }[random.Next(3)]};");
            }
            lines.Add($"{on}Location = new {Draws}Point({random.Next(250)}, {random.Next(200)});");
            if (Odd(6))
            {
                lines.Add($"{on}Left = {random.Next(250)};");
            }
            if (!Odd(4))
            {
                // Now and then another than its field's, as a field renamed by a refactoring keeps it.
                lines.Add($"{on}Name = \"{(random.Next(8) == 0 ? "renamed" : string.Empty)}{name}\";");
            }
            lines.Add($"{on}Size = new {Draws}Size({random.Next(40, 120)}, {random.Next(20, 90)});");
            if (Odd(6))
            {
                lines.Insert(random.Next(lines.Count + 1), $"{on}Enabled = true;");
            }
            if (random.Next(2) == 0)
            {
                lines.Add(Odd(4) ? $"{on}Text = Strings.Title;" : $"{on}Text = \"Text\";");
            }
            if (Odd(5))
            {
                lines.Insert(random.Next(lines.Count + 1), new[] { $"{on}Click += (s, e) => Own();", "Own();", $"if (DesignMode) {{ {on}Text = \"Design\"; }}", $"Own({Self}{name});" }[random.Next(4)]);
            }
            if (Odd(5))
            {
                // A local several controls use, which goes only with the last of them.
                string shared = $"{Draws}Font font1 = new {Draws}Font(\"Arial\", 9F);";
                if (!locals.Contains(shared))
                {
                    locals.Add(shared);
                }
                lines.Add($"{on}Font = font1;");
            }
            if (Odd(4))
            {
                // A local whose own lines name some controls, and which others use: it stays while one it names does.
                string all = $"System.Collections.Generic.List<{Forms}Control> all = new System.Collections.Generic.List<{Forms}Control>();";
                if (!locals.Contains(all))
                {
                    locals.Add(all);
                }
                lines.Add(random.Next(2) == 0 ? $"all.Add({Self}{name});" : $"{on}Tag = all;");
            }
            sections.Add((name, lines));
            return name;
        }

        /// <summary>The lines that fill what a control holds: its columns, items, nodes, styles, pages or controls.</summary>
        private List<string> Held(string type, string on, int depth)
        {
            List<string> lines = [];
            switch (type)
            {
                case "ListView":
                    if (random.Next(4) > 0)
                    {
                        List<string> columns = [.. Enumerable.Range(0, random.Next(1, 4)).Select(_ => Field("ColumnHeader",
                            Odd(12) ? "MakeColumn()" : random.Next(2) == 0 ? $"(({Forms}ColumnHeader)(new {Forms}ColumnHeader()))" : null))];
                        columns.ForEach(c => sections.Add((c, [$"{Self}{c}.Text = \"Column\";"])));
                        lines.Add($"{on}Columns.AddRange({Listed("ColumnHeader", columns.Select(c => Self + c))});");
                        if (Odd(5))
                        {
                            lines.Add($"{on}Columns[0].Width = 40;");
                        }
                        lines.Add($"{on}View = {Forms}View.Details;");
                    }
                    if (random.Next(2) == 0)
                    {
                        string item = Local("ListViewItem", "\"One\"");
                        lines.AddRange([$"{item}.ToolTipText = \"Tip\";", $"{on}Items.AddRange({Listed("ListViewItem", [item])});"]);
                    }
                    break;
                case "ComboBox":
                    // By hand, as a designer does, or both, as 0.5.5 left a list filled by hand.
                    string[] each = [$"{on}Items.Add(\"One\");", $"{on}Items.Add(\"Two\");"];
                    string[] whole = [$"{on}Items.AddRange(new object[] {{ \"One\", \"Two\" }});"];
                    lines.AddRange(Odd(3) ? each : Odd(6) ? [.. each, .. whole] : whole);
                    break;
                case "TableLayoutPanel":
                    List<int> widths = [.. Enumerable.Range(0, random.Next(1, 4)).Select(_ => random.Next(10, 90))];
                    lines.Add($"{on}ColumnCount = {widths.Count};");
                    // What 0.5.5 left of each edit: every style but the first said again.
                    lines.AddRange(widths.Concat(random.Next(3) == 0 ? widths.Skip(1) : []).Select(w => $"{on}ColumnStyles.Add(new {Forms}ColumnStyle({Forms}SizeType.Percent, {w}F));"));
                    if (rich)
                    {
                        lines.AddRange([$"{on}RowCount = 1;", $"{on}RowStyles.Add(new {Forms}RowStyle({Forms}SizeType.Percent, 100F));"]);
                    }
                    break;
                case "DataGridView":
                    string heads = random.Next(2) == 0 ? Local("DataGridViewCellStyle", string.Empty) : string.Empty;
                    if (heads.Length > 0)
                    {
                        lines.AddRange([$"{heads}.BackColor = {Draws}Color.Navy;", $"{on}ColumnHeadersDefaultCellStyle = {heads};"]);
                    }
                    List<string> grid = [.. Enumerable.Range(0, random.Next(1, 3)).Select(_ => Field("DataGridViewTextBoxColumn"))];
                    grid.ForEach(c => sections.Add((c, [$"{Self}{c}.HeaderText = \"Head\";", $"{Self}{c}.Name = \"{c}\";"])));
                    lines.Add($"{on}Columns.AddRange({Listed("DataGridViewColumn", grid.Select(c => Self + c))});");
                    break;
                case "TreeView" when random.Next(2) == 0:
                    string inner = Local("TreeNode", "\"Inner\"");
                    string outer = Local("TreeNode", $"\"Outer\", new {Forms}TreeNode[] {{ {inner} }}");
                    lines.AddRange([$"{outer}.Text = \"Outer\";", $"{on}Nodes.AddRange({Listed("TreeNode", [outer])});"]);
                    break;
                case "MenuStrip":
                    List<string> menu = [.. Enumerable.Range(0, random.Next(1, 4)).Select(_ => Field("ToolStripMenuItem"))];
                    menu.ForEach(m => sections.Add((m, [$"{Self}{m}.Name = \"{m}\";", Odd(5) ? $"{Self}{m}.Text = Strings.Title;" : $"{Self}{m}.Text = \"Item\";"])));
                    lines.Add($"{on}Items.AddRange({Listed("ToolStripItem", menu.Select(m => Self + m))});");
                    break;
                case "TabControl":
                    List<string> pages = [.. Enumerable.Range(0, random.Next(1, 3)).Select(_ => Field("TabPage"))];
                    pages.ForEach(p => sections.Add((p, [$"{Self}{p}.Name = \"{p}\";", $"{Self}{p}.Text = \"Page\";"])));
                    lines.AddRange(pages.Select(p => $"{on}Controls.Add({Self}{p});"));
                    break;
                case "Panel" or "GroupBox" when depth < 3 && random.Next(2) == 0:
                    lines.AddRange(Enumerable.Range(0, random.Next(1, 3)).Select(_ => Control(depth + 1)).ToList().Select(c => $"{on}Controls.Add({Self}{c});"));
                    break;
            }
            return lines;
        }
    }
}
