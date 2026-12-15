using System.Globalization;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.TestTables;

namespace Passenger.UnitTests.Languages;

/// <summary>What an edit of a Windows Forms design writes into its designer file (<see cref="DesignChanges"/>), over seeded
/// random forms, as both of Visual Studio's designers write them and as people do, with code the designer doesn't read mixed
/// in: the lines the edit changed and no other, every line not read left as it was, and the design read again from the file
/// the design as edited; or a refusal, where the file holds something the edit can't keep. The design is a model of what
/// Windows Forms' designer holds and writes; WinFormsDesignerTests holds the same of the real one, on Windows.</summary>
public sealed class DesignChangesTests
{
    /// <summary>The run's seed and rounds, unless PASSENGER_DESIGN_SEED names one to replay and PASSENGER_DESIGN_ROUNDS a longer run.</summary>
    private const int Seed = 10;
    private const int Rounds = 120;

    [Fact]
    public void An_edit_writes_the_lines_it_changed_and_no_other_keeps_every_line_the_designer_did_not_read_and_reads_back_as_edited()
    {
        int seed = Given("PASSENGER_DESIGN_SEED", Seed);
        int rounds = Given("PASSENGER_DESIGN_ROUNDS", Rounds);
        Random seeds = new(seed);
        Dictionary<string, (int Written, int Refused)> told = [];
        for (int round = 0; round < rounds; round++)
        {
            int own = seeds.Next();
            Random random = new(own);
            (string text, bool usual) = RandomDesigns.Drawn(random);
            // Several edits in a row, each of the file as the one before left it, as a person makes them.
            for (int edit = 0; edit < 4; edit++)
            {
                DesignerSource source = DesignerCode.Read(text, RandomDesigns.Class) ?? throw new InvalidOperationException(text);
                (Form before, HashSet<int> unread) = Form.Run(source);
                Form after = before.Copy();
                string named = after.Edit(random, DesignerCode.NamesOf(text, RandomDesigns.Class));
                DesignCode was = before.Code(source.Layout.Qualified);
                DesignCode now = after.Code(source.Layout.Qualified);
                (IReadOnlyList<DesignerChange> changes, DesignerSaid? refused) = DesignChanges.Of(
                    new FormDesignRequest { Sequence = 1, Class = RandomDesigns.Class, Fields = source.Fields, Statements = source.Statements }, unread, was, was, now);
                string kind = named.Split(' ')[0];
                (int written, int refusals) = told.GetValueOrDefault(kind);
                told[kind] = (written + (refused is null ? 1 : 0), refusals + (refused is null ? 0 : 1));
                string result = changes.Count == 0 ? text : WinFormsDesignerCodeTests.Applied(text, DesignerWriter.Edits(text, source, changes));
                if (Wrong(text, result, source, unread, usual, was, now, after, refused) is { } wrong)
                {
                    Assert.Fail($"Seed {seed}, round {round} (its own seed {own}), edit {edit + 1}, {named}: {wrong}\n\nThe file before:\n{text}\n\nAfter:\n{result}");
                }
                text = result;
            }
        }
        // Every kind of edit is written, and the whole far more often than refused, or the rounds would hold nothing.
        Assert.All(told, kind => Assert.True(kind.Value.Written > 0, $"{kind.Key} was refused each of the {kind.Value.Refused} times"));
        Assert.True(told.Values.Sum(t => t.Written) > 3 * told.Values.Sum(t => t.Refused), $"Edits were refused too often: {string.Join(", ", told.Select(t => $"{t.Key} {t.Value}"))}");
    }

    private static int Given(string variable, int otherwise) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } given ? int.Parse(given, CultureInfo.InvariantCulture) : otherwise;

    /// <summary>What an edit did wrong to the file; null where it did as it should.</summary>
    private static string? Wrong(string text, string result, DesignerSource source, HashSet<int> unread, bool usual, DesignCode was, DesignCode now, Form after, DesignerSaid? refused)
    {
        HashSet<string> gone = [.. was.Fields.Select(f => f.Name).Except(now.Fields.Select(f => f.Name))];
        HashSet<string> locals = [.. source.Statements.Where(s => s.Act == DesignerAct.Other && s.Target.Length > 0).Select(s => s.Target)];
        if (refused is not null)
        {
            return usual || !Reasoned() ? $"refused for no reason in the file: {refused.English}" : null;
        }
        DesignerSource read = DesignerCode.Read(result, RandomDesigns.Class) ?? throw new InvalidOperationException(result);
        if (RandomDesigns.Lost(text, source, result, read, unread, gone) is { } lost)
        {
            return lost;
        }
        List<string> texts = RandomDesigns.Statements(text, source);
        List<string> written = RandomDesigns.Statements(result, read);

        // A line made, or no longer there, is one the edit changed, or what such a line needs.
        Dictionary<string, List<string>> old = Exact(was);
        Dictionary<string, List<string>> made = Exact(now);
        bool Changed(DesignerStatement statement) => DesignerKeys.Of(statement) is { } key
            && !(old.GetValueOrDefault(key) ?? []).SequenceEqual(made.GetValueOrDefault(key) ?? []);
        List<string> added = [.. written];
        texts.ForEach(t => added.Remove(t));
        foreach (string line in added)
        {
            DesignerStatement statement = read.Statements[written.IndexOf(line)];
            if (!Changed(statement) && !Moved(statement, was, now))
            {
                return $"a line no edit asked for is written: {line}";
            }
        }
        // An edit that only gives a value leaves every line where it was, but a control's own place, which goes past what would overrule it.
        if (was.Lines.Select(l => l.Key).SequenceEqual(now.Lines.Select(l => l.Key)))
        {
            static bool Place(DesignerStatement statement) => statement.Member is "Location" or "Size";
            List<string> earlier = [.. texts.Where((t, i) => !Place(source.Statements[i]) && written.Contains(t))];
            List<string> later = [.. written.Where((t, i) => !Place(read.Statements[i]) && texts.Contains(t))];
            if (!earlier.SequenceEqual(later))
            {
                return $"lines no edit asked to move are moved: {string.Join(" | ", earlier.Zip(later).Where(p => p.First != p.Second).Take(2))}";
            }
        }
        if (read.Fields.Select(f => f.Name).GroupBy(n => n).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            return $"{twice.Key} is declared twice";
        }
        HashSet<string> declared = [.. read.Fields.Select(f => f.Name)];
        if (read.Statements.SelectMany(s => s.Names()).FirstOrDefault(n => gone.Contains(n) && !declared.Contains(n)) is { } named)
        {
            return $"{named} is named still, though its field is gone";
        }

        // The file read afresh is the design as edited.
        (Form again, _) = Form.Run(read);
        return again.Told() == after.Told() ? null : $"the file reads back as another design.\nEdited:\n{after.Told()}\nRead back:\n{again.Told()}";

        // What a refusal names, the file holds in a line not read, or in one the designer writes another way, which is no line of a component taken out.
        bool Reasoned()
        {
            HashSet<string?> writes = [.. was.Lines.Select(l => l.Key)];
            return Enumerable.Range(0, source.Statements.Count).Any(i => source.Statements[i] is { } said && (unread.Contains(i) || !writes.Contains(DesignerKeys.Of(said)))
                && !(said.Owner(locals) is { } owner && gone.Contains(owner)) && (said.Names().Any(n => n.Length > 0 && refused.English.Contains(n, StringComparison.Ordinal))));
        }
    }

    private static Dictionary<string, List<string>> Exact(DesignCode code) =>
        code.Lines.Where(l => l.Key is not null).GroupBy(l => l.Key!).ToDictionary(g => g.Key, g => g.Select(l => l.Exact).ToList());

    /// <summary>Whether a statement's place among the others of its collection, or a control's place, is what the edit changed.</summary>
    private static bool Moved(DesignerStatement statement, DesignCode was, DesignCode now)
    {
        string? key = DesignerKeys.Of(statement);
        List<string?> before = [.. was.Lines.Select(l => l.Key).Where(k => now.Lines.Any(l => l.Key == k))];
        List<string?> after = [.. now.Lines.Select(l => l.Key).Where(k => was.Lines.Any(l => l.Key == k))];
        return before.IndexOf(key) != after.IndexOf(key);
    }

    /// <summary>A component of the model: its type, its properties as code, and what its collections hold.</summary>
    private sealed record Part(string Name, string Type)
    {
        public SortedDictionary<string, string> Set { get; init; } = new(StringComparer.Ordinal);

        public List<string> Children { get; init; } = [];

        public List<string> Columns { get; init; } = [];

        public List<string> Items { get; init; } = [];

        public List<int> Styles { get; init; } = [];

        public Part Copy() => this with { Set = new(Set, StringComparer.Ordinal), Children = [.. Children], Columns = [.. Columns], Items = [.. Items], Styles = [.. Styles] };
    }

    /// <summary>A form as Windows Forms' designer holds it, as far as the rounds need: run from its code, edited, and written as
    /// its serializers write it, the class's own part named by nothing.</summary>
    private sealed class Form
    {
        private static readonly string[] Types = ["Button", "Label", "ListView", "ColumnHeader", "ComboBox", "TableLayoutPanel", "Panel"];

        private readonly List<Part> parts = [new Part(string.Empty, "Form")];

        private Part Root => parts[0];

        private Part? Find(string name) => parts.FirstOrDefault(p => p.Name == name);

        public Form Copy()
        {
            Form copy = new();
            copy.parts.Clear();
            copy.parts.AddRange(parts.Select(p => p.Copy()));
            return copy;
        }

        /// <summary>A form run from its code, and which of its statements it didn't read.</summary>
        public static (Form Form, HashSet<int> Unread) Run(DesignerSource source)
        {
            Form form = new();
            HashSet<string> locals = [.. source.Statements.Where(s => s.Act == DesignerAct.Other && s.Target.Length > 0).Select(s => s.Target)];
            HashSet<int> unread = [];
            for (int i = 0; i < source.Statements.Count; i++)
            {
                DesignerStatement statement = source.Statements[i];
                if (statement.Names().Any(locals.Contains) || !form.Runs(statement))
                {
                    unread.Add(i);
                }
            }
            return (form, unread);
        }

        private bool Runs(DesignerStatement statement)
        {
            if (statement.Act == DesignerAct.Create)
            {
                string? type = statement.Value is { Kind: DesignerValueKinds.New, Type: { } written, Arguments: null or { Count: 0 } } ? written[(written.LastIndexOf('.') + 1)..] : null;
                if (type is null || !Types.Contains(type) || Find(statement.Target) is not null)
                {
                    return false;
                }
                parts.Add(new Part(statement.Target, type));
                return true;
            }
            if (Find(statement.Target) is not { } part || statement.Member is not { } member)
            {
                return false;
            }
            return statement.Act switch
            {
                DesignerAct.Assign => Assigned(part, member, statement.Value!),
                DesignerAct.Call => Called(part, member, statement.Arguments ?? []),
                _ => false,
            };
        }

        private static bool Assigned(Part part, string member, DesignerValue value)
        {
            if (Said(value) is not { } said)
            {
                return false;
            }
            switch (member)
            {
                case "Left":
                    part.Set["Location"] = Point(int.Parse(said, CultureInfo.InvariantCulture), Pair(part, "Location").Y);
                    return true;
                case "Name":
                    // The designer holds each component under its field's name, written or not.
                    return true;
                case "Enabled" when said == "true":
                    part.Set.Remove(member);
                    return true;
                default:
                    part.Set[member] = said;
                    return true;
            }
        }

        private bool Called(Part part, string member, IReadOnlyList<DesignerValue> arguments)
        {
            string on = member.LastIndexOf('.') is var dot and > 0 ? member[..dot] : string.Empty;
            List<DesignerValue> given = member.EndsWith("AddRange", StringComparison.Ordinal) && arguments is [{ Kind: DesignerValueKinds.Array, Arguments: var items }] ? [.. items ?? []] : [.. arguments.Take(1)];
            List<string?> names = [.. given.Select(a => a.Kind == DesignerValueKinds.Name && Find(a.Name!) is not null ? a.Name : null)];
            switch (on)
            {
                case "Controls" when !names.Contains(null):
                    // One added again goes to the back.
                    names.OfType<string>().ToList().ForEach(n => part.Children.Remove(n));
                    part.Children.AddRange(names.OfType<string>());
                    return true;
                case "Columns" when !names.Contains(null):
                    part.Columns.AddRange(names.OfType<string>());
                    return true;
                case "Items" when given.All(a => a is { Kind: DesignerValueKinds.Literal, Type: "string" }):
                    part.Items.AddRange(given.Select(a => a.Text!));
                    return true;
                case "ColumnStyles" when given is [{ Kind: DesignerValueKinds.New, Arguments: [_, { Kind: DesignerValueKinds.Literal, Text: { } width }] }]:
                    part.Styles.Add(int.Parse(width, CultureInfo.InvariantCulture));
                    return true;
                default:
                    return member is "SuspendLayout" or "ResumeLayout";
            }
        }

        /// <summary>A value as the model keeps it, in its short spelling; null for one it doesn't read.</summary>
        private static string? Said(DesignerValue value) => value switch
        {
            { Kind: DesignerValueKinds.Literal, Type: "string" } => $"\"{value.Text}\"",
            { Kind: DesignerValueKinds.Literal } => value.Text,
            { Kind: DesignerValueKinds.Name, Name: { } name } when name.Split('.') is [.., "View" or "DockStyle" or "AnchorStyles", _] parts => string.Join('.', parts[^2..]),
            { Kind: DesignerValueKinds.New, Type: { } type, Arguments: [{ Text: { } x }, { Text: { } y }] } => $"new {type[(type.LastIndexOf('.') + 1)..]}({x}, {y})",
            _ => null,
        };

        private static string Point(int x, int y) => string.Create(CultureInfo.InvariantCulture, $"new Point({x}, {y})");

        private static (int X, int Y) Pair(Part part, string property)
        {
            if (!part.Set.TryGetValue(property, out string? said))
            {
                return (0, 0);
            }
            string[] numbers = said[(said.IndexOf('(') + 1)..^1].Split(", ");
            return (int.Parse(numbers[0], CultureInfo.InvariantCulture), int.Parse(numbers[1], CultureInfo.InvariantCulture));
        }

        /// <summary>The form as its serializers write it: each component made, then each one's section, its members by name, the
        /// form's own last.</summary>
        public DesignCode Code(bool qualified)
        {
            string self = qualified ? "this." : string.Empty;
            List<DesignLine> lines = [];
            void Add(DesignerStatement statement, string? section, string text, params string[] names) =>
                lines.Add(new DesignLine(statement, section, qualified ? Full(text) : text, text.Replace("this.", string.Empty, StringComparison.Ordinal), [.. names, .. statement.Target.Length > 0 ? [statement.Target] : Array.Empty<string>()]));
            foreach (Part part in parts.Skip(1))
            {
                Add(new DesignerStatement(DesignerAct.Create, part.Name, null, 0), null, $"{self}{part.Name} = new {part.Type}();");
            }
            foreach (Part part in parts.Where(Holds))
            {
                Add(new DesignerStatement(DesignerAct.Call, part.Name, "SuspendLayout", 0), null, part.Name.Length == 0 ? "SuspendLayout();" : $"{self}{part.Name}.SuspendLayout();");
            }
            foreach (Part part in parts.Skip(1).Append(Root))
            {
                string section = part.Name.Length == 0 ? RandomDesigns.Name : part.Name;
                string on = part.Name.Length == 0 ? self : $"{self}{part.Name}.";
                List<(string Member, Action Write)> members = [.. part.Set.Select(p => (p.Key, (Action)(() => Add(new DesignerStatement(DesignerAct.Assign, part.Name, p.Key, 0), section, $"{on}{p.Key} = {p.Value};"))))];
                if (part.Name.Length > 0)
                {
                    members.Add(("Name", () => Add(new DesignerStatement(DesignerAct.Assign, part.Name, "Name", 0), section, $"{on}Name = \"{part.Name}\";")));
                }
                members.Add(("Controls", () => part.Children.ForEach(child => Call(part, section, on, "Controls.Add", [child], part.Type == "TableLayoutPanel" ? $"{self}{child}, 0, 0" : $"{self}{child}"))));
                if (part.Columns.Count > 0)
                {
                    members.Add(("Columns", () => Call(part, section, on, "Columns.AddRange", part.Columns, $"new ColumnHeader[] {{ {string.Join(", ", part.Columns.Select(c => self + c))} }}", array: true)));
                }
                if (part.Items.Count > 0)
                {
                    members.Add(("Items", () => Call(part, section, on, "Items.AddRange", [], $"new object[] {{ {string.Join(", ", part.Items.Select(i => $"\"{i}\""))} }}", array: true)));
                }
                members.Add(("ColumnStyles", () => part.Styles.ForEach(width => Call(part, section, on, "ColumnStyles.Add", [], $"new ColumnStyle(SizeType.Percent, {width}F)"))));
                members.OrderBy(m => m.Member, StringComparer.Ordinal).ToList().ForEach(m => m.Write());
            }
            foreach (Part part in parts.Skip(1).Append(Root).Where(Holds))
            {
                Add(new DesignerStatement(DesignerAct.Call, part.Name, "ResumeLayout", 0), RandomDesigns.Name, part.Name.Length == 0 ? $"{self}ResumeLayout(false);" : $"{self}{part.Name}.ResumeLayout(false);");
            }
            return new DesignCode(lines, [.. parts.Skip(1).Select(p => new DesignField(p.Name, $"private {(qualified ? "System.Windows.Forms." : string.Empty)}{p.Type} {p.Name};"))]);

            static bool Holds(Part part) => part.Type is "TableLayoutPanel" or "Form" || part.Children.Count > 0;

            void Call(Part part, string section, string on, string method, IReadOnlyList<string> names, string arguments, bool array = false) =>
                Add(new DesignerStatement(DesignerAct.Call, part.Name, method, 0)
                {
                    Arguments = array ? [new DesignerValue(DesignerValueKinds.Unread)] : [.. names.Select(n => new DesignerValue(DesignerValueKinds.Name) { Name = n })],
                }, section, $"{on}{method}({arguments});", [.. names]);
        }

        private static string Full(string text) => text.Replace("new Point", "new System.Drawing.Point", StringComparison.Ordinal).Replace("= View.", "= System.Windows.Forms.View.", StringComparison.Ordinal)
            .Replace("= DockStyle.", "= System.Windows.Forms.DockStyle.", StringComparison.Ordinal).Replace("= AnchorStyles.", "= System.Windows.Forms.AnchorStyles.", StringComparison.Ordinal).Replace("new Size", "new System.Drawing.Size", StringComparison.Ordinal)
            .Replace("SizeType.", "System.Windows.Forms.SizeType.", StringComparison.Ordinal).Replace("new ColumnStyle", "new System.Windows.Forms.ColumnStyle", StringComparison.Ordinal)
            .Replace("new ColumnHeader", "new System.Windows.Forms.ColumnHeader", StringComparison.Ordinal)
            .Replace("= new Button", "= new System.Windows.Forms.Button", StringComparison.Ordinal).Replace("= new Label", "= new System.Windows.Forms.Label", StringComparison.Ordinal);

        /// <summary>The whole design in words, its components by name, each collection in its order.</summary>
        public string Told() => string.Join('\n', parts.OrderBy(p => p.Name, StringComparer.Ordinal).Select(p =>
            $"{p.Name} {p.Type} {string.Join("; ", p.Set.Select(s => $"{s.Key}={s.Value}"))} | {string.Join(',', p.Children)} | {string.Join(',', p.Columns)} | {string.Join(',', p.Items)} | {string.Join(',', p.Styles)}"));

        /// <summary>One edit of the form as a person makes it in the designer; its name.</summary>
        public string Edit(Random random, IReadOnlyList<string> taken)
        {
            List<Part> controls = [.. parts.Skip(1).Where(p => p.Type != "ColumnHeader")];
            Part? any = controls.Count == 0 ? null : controls[random.Next(controls.Count)];
            Part? Of(string type) => controls.Where(p => p.Type == type).OrderBy(_ => random.Next()).FirstOrDefault();
            switch (random.Next(12))
            {
                case 0 or 1 when any is not null:
                    (int x, int y) = Pair(any, "Location");
                    any.Set["Location"] = Point(x + 1, y);
                    return $"move {any.Name}";
                case 2 when any is not null:
                    any.Set["Text"] = $"\"Text {random.Next(100)}\"";
                    return $"text {any.Name}";
                case 3 when any is not null:
                    any.Set["Enabled"] = "false";
                    return $"disable {any.Name}";
                case 4 when any is not null:
                    Delete(any);
                    return $"delete {any.Name}";
                case 5 when Of("ListView") is { } list:
                    list.Columns.Add(New("ColumnHeader").Name);
                    return $"column of {list.Name}";
                case 6 when Of("TableLayoutPanel") is { } table:
                    // A column added to a table takes the style at its place where one is left over, else one of its own.
                    int count = int.Parse(table.Set.GetValueOrDefault("ColumnCount", "0"), CultureInfo.InvariantCulture) + 1;
                    table.Set["ColumnCount"] = count.ToString(CultureInfo.InvariantCulture);
                    if (table.Styles.Count < count)
                    {
                        table.Styles.Add(random.Next(1, 90));
                    }
                    return $"tablecolumn of {table.Name}";
                case 7 when Of("TableLayoutPanel") is { Styles.Count: > 1 } table:
                    table.Styles.RemoveAt(random.Next(table.Styles.Count));
                    return $"tablestyle of {table.Name}";
                case 8 when any is not null:
                    Part holder = parts.First(p => p.Children.Contains(any.Name) || p.Name.Length == 0);
                    holder.Children.Remove(any.Name);
                    holder.Children.Insert(random.Next(2) == 0 ? 0 : holder.Children.Count, any.Name);
                    return $"order {any.Name}";
                case 9 when any is not null:
                    foreach (Part part in controls)
                    {
                        (int left, int top) = Pair(part, "Location");
                        part.Set["Location"] = Point(left * 2, top * 2);
                    }
                    return "scale all";
                case 10 when Of("ComboBox") is { } combo:
                    combo.Items.Add($"Item {random.Next(100)}");
                    return $"items of {combo.Name}";
                default:
                    Part into = Of("Panel") is { } panel && random.Next(2) == 0 ? panel : Root;
                    Part made = New(Types[random.Next(2)]);
                    made.Set["Location"] = Point(random.Next(200), random.Next(200));
                    into.Children.Insert(0, made.Name);
                    return $"add {made.Name}";
            }

            Part New(string type)
            {
                string stem = char.ToLowerInvariant(type[0]) + type[1..];
                Part made = new(Enumerable.Range(1, 1000).Select(n => stem + n).First(n => Find(n) is null && !taken.Contains(n)), type);
                parts.Add(made);
                return made;
            }
        }

        private void Delete(Part part)
        {
            foreach (string inside in part.Children.Concat(part.Columns).ToList())
            {
                Delete(Find(inside)!);
            }
            parts.Remove(part);
            parts.ForEach(p => p.Children.Remove(part.Name));
        }
    }
}
