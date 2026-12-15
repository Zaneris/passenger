// Compiled into Core and, as a linked file, into the Windows Forms designer, as FormDesign.cs is: no window, file or
// Windows Forms in it, so every rule of what an edit may write is tested on any system.
namespace Passenger.Core;

/// <summary>A statement of a design as Windows Forms' serializers write it: what it does (<see cref="DesignerStatement"/>, as
/// far as its key needs), the component whose section it is in (none before the first), its code in the file's style and as
/// CodeDOM writes it, which tells two apart exactly, and the components and locals it names.</summary>
public sealed record DesignLine(DesignerStatement Statement, string? Section, string Text, string Exact, IReadOnlyList<string> Names)
{
    public string? Key { get; } = DesignerKeys.Of(Statement);
}

/// <summary>A field a design's code declares: its name and its declaration in the file's style.</summary>
public sealed record DesignField(string Name, string Text);

/// <summary>A design as the classic designer would write its InitializeComponent: its statements in order, its fields.</summary>
public sealed record DesignCode(IReadOnlyList<DesignLine> Lines, IReadOnlyList<DesignField> Fields);

/// <summary>What an edit writes into a form's designer file: the lines the edit itself changed, found between the design's
/// code before it and after it, each placed by the file's own statements; never a line it left as it was, though the file
/// writes it otherwise or not at all. Statements alike (a table's column styles) are told apart by their order. What the
/// designer didn't read of the file, or the file says in a way the designer doesn't write, is never written again: an edit
/// that would is refused whole. A component taken out takes its own statements along, read or not, and the locals only they
/// use.</summary>
public sealed class DesignChanges
{
    /// <summary>The container a form keeps its components in, made once, whatever component is the first to need it.</summary>
    private const string Container = "components";

    /// <summary>The members that each say part of where a control stands: the one set last has its way.</summary>
    private static readonly HashSet<string> Places = new(StringComparer.Ordinal)
    {
        "Location", "Left", "Top", "Size", "Width", "Height", "Bounds", "ClientSize",
    };

    private static readonly HashSet<string> LayoutCalls = new(StringComparer.Ordinal) { "SuspendLayout", "ResumeLayout", "PerformLayout", "BeginInit", "EndInit" };

    private readonly FormDesignRequest request;
    private readonly IReadOnlySet<int> unread;
    private readonly DesignCode before;
    private readonly DesignCode after;
    private readonly IReadOnlySet<string> laid;

    /// <summary>The statements of each key, by their places: in the file, and in the code before and after the edit.</summary>
    private readonly Dictionary<string, List<int>> file;
    private readonly Dictionary<string, List<int>> was;
    private readonly Dictionary<string, List<int>> now;

    /// <summary>The locals of the file and of the design's code, whose own calls fill no collection of the form's.</summary>
    private readonly HashSet<string> locals;

    /// <summary>The components the edit took out, and the file's statements it takes out.</summary>
    private readonly HashSet<string> gone;
    private readonly HashSet<int> removed = [];

    /// <summary>The file's statement each line after the edit stands at (-1 for none), those of them written again there, and
    /// the lines written anew.</summary>
    private readonly int[] kept;
    private readonly HashSet<int> replaced = [];
    private readonly SortedSet<int> written = [];

    private DesignChanges(FormDesignRequest request, IReadOnlySet<int> unread, DesignCode before, DesignCode after, IReadOnlySet<string> laid)
    {
        this.request = request;
        this.unread = unread;
        this.before = before;
        this.after = after;
        this.laid = laid;
        file = Keyed(request.Statements.Select(DesignerKeys.Of));
        was = Keyed(before.Lines.Select(l => l.Key));
        now = Keyed(after.Lines.Select(l => l.Key));
        locals = [.. request.Statements.Concat(before.Lines.Select(l => l.Statement)).Concat(after.Lines.Select(l => l.Statement)).Where(s => s.Act == DesignerAct.Other && s.Target.Length > 0).Select(s => s.Target)];
        gone = [.. before.Fields.Select(f => f.Name).Except(after.Fields.Select(f => f.Name)).Where(f => f != Container)];
        kept = [.. Enumerable.Repeat(-1, after.Lines.Count)];
    }

    /// <summary>What an edit changed, as lines of the request's file; or why it can't be written without losing some of the
    /// file's code, which then stays as it is.</summary>
    /// <param name="unread">The request's statements the designer didn't read, or read for its picture alone.</param>
    /// <param name="written">The design's code as the file gives it, before the form was laid out; <paramref name="before"/> where it was not.</param>
    public static (IReadOnlyList<DesignerChange> Changes, DesignerSaid? Refused) Of(FormDesignRequest request, IReadOnlySet<int> unread, DesignCode written, DesignCode before, DesignCode after)
    {
        DesignChanges edit = new(request, unread, before, after, LaidOut(written, before));
        DesignerSaid? refused = edit.Compared() ?? edit.TakenOut();
        return refused is null ? (edit.Lines(), null) : ([], refused);
    }

    /// <summary>The places and sizes the form's layout gives otherwise than the file says them (a docked panel's), by their keys.</summary>
    private static HashSet<string> LaidOut(DesignCode written, DesignCode before)
    {
        HashSet<string> said = [.. written.Lines.Select(l => l.Exact)];
        return [.. before.Lines.Where(l => l.Statement is { Act: DesignerAct.Assign, Target.Length: > 0, Member: { } member } && Places.Contains(member) && !said.Contains(l.Exact)).Select(l => l.Key!)];
    }

    private static Dictionary<string, List<int>> Keyed(IEnumerable<string?> keys)
    {
        Dictionary<string, List<int>> places = new(StringComparer.Ordinal);
        int at = 0;
        foreach (string? key in keys)
        {
            if (key is not null)
            {
                if (!places.TryGetValue(key, out List<int>? held))
                {
                    places[key] = held = [];
                }
                held.Add(at);
            }
            at++;
        }
        return places;
    }

    private static IReadOnlyList<int> Of(Dictionary<string, List<int>> places, string key) => places.TryGetValue(key, out List<int>? held) ? held : [];

    /// <summary>Each key's lines before and after the edit set against each other: what it wrote otherwise, made, took out or
    /// moved, marked to be written; why not where the file holds something of it the edit may not write.</summary>
    private DesignerSaid? Compared()
    {
        List<(int Was, int Now, string Key)> pairs = [];
        foreach (string key in was.Keys.Union(now.Keys, StringComparer.Ordinal))
        {
            IReadOnlyList<int> old = Of(was, key);
            IReadOnlyList<int> made = Of(now, key);
            List<(int Was, int Now)> paired = Paired(old, made);
            pairs.AddRange(paired.Select(p => (p.Was, p.Now, key)));
            DesignLine told = made.Count > 0 ? after.Lines[made[0]] : before.Lines[old[0]];
            bool changed = old.Count != made.Count || paired.Any(p => before.Lines[p.Was].Exact != after.Lines[p.Now].Exact);
            if (changed && Held(key, told.Statement))
            {
                return DesignerSays.KeptAsWritten(Shown(told.Statement));
            }
            foreach ((int from, int to) in paired)
            {
                kept[to] = InFile(key, from);
                if (before.Lines[from].Exact != after.Lines[to].Exact)
                {
                    (kept[to] >= 0 ? replaced : (ICollection<int>)written).Add(to);
                }
            }
            foreach (int from in old.Except(paired.Select(p => p.Was)))
            {
                removed.UnionWith(told.Statement.Act == DesignerAct.Assign ? Of(file, key) : InFile(key, from) is var at and >= 0 ? [at] : []);
            }
            foreach (int to in made.Except(paired.Select(p => p.Now)))
            {
                Made(key, to);
            }
        }
        return Moved(pairs);
    }

    /// <summary>A line the edit made: written again where the file already sets that property (to its default, which the
    /// designer leaves unsaid), left where the file already says it, else written anew.</summary>
    private void Made(string key, int line)
    {
        if (Of(was, key).Count > 0 || Of(file, key) is not [.., var said])
        {
            written.Add(line);
            return;
        }
        kept[line] = said;
        if (after.Lines[line].Statement.Act == DesignerAct.Assign)
        {
            replaced.Add(line);
        }
    }

    /// <summary>The lines whose order the edit changed: each taken out and written where it goes now.</summary>
    private DesignerSaid? Moved(List<(int Was, int Now, string Key)> pairs)
    {
        pairs.Sort((a, b) => a.Now.CompareTo(b.Now));
        HashSet<int> inOrder = Rising([.. pairs.Select(p => p.Was)]);
        for (int i = 0; i < pairs.Count; i++)
        {
            (_, int line, string key) = pairs[i];
            if (inOrder.Contains(i) || gone.Contains(after.Lines[line].Statement.Target))
            {
                continue;
            }
            if (Held(key, after.Lines[line].Statement))
            {
                return DesignerSays.KeptAsWritten(Shown(after.Lines[line].Statement));
            }
            if (kept[line] >= 0)
            {
                Move(line);
            }
        }
        return null;
    }

    private void Move(int line)
    {
        removed.Add(kept[line]);
        kept[line] = -1;
        replaced.Remove(line);
        written.Add(line);
    }

    /// <summary>The places of a list of numbers that make its longest rising run, by patience: each length's smallest last
    /// number, found by the framework's halving search.</summary>
    private static HashSet<int> Rising(int[] numbers)
    {
        List<int> lasts = [];
        List<int> ends = [];
        int[] previous = new int[numbers.Length];
        for (int i = 0; i < numbers.Length; i++)
        {
            int found = lasts.BinarySearch(numbers[i]);
            int length = found < 0 ? ~found : found;
            previous[i] = length > 0 ? ends[length - 1] : -1;
            if (length == lasts.Count)
            {
                lasts.Add(numbers[i]);
                ends.Add(i);
            }
            else
            {
                lasts[length] = numbers[i];
                ends[length] = i;
            }
        }
        HashSet<int> rising = [];
        for (int at = ends.Count > 0 ? ends[^1] : -1; at >= 0; at = previous[at])
        {
            rising.Add(at);
        }
        return rising;
    }

    /// <summary>The lines of one key before the edit and after it, each with its like: those alike at either end, then the rest
    /// in turn, so one taken out of the middle of a run leaves the others as they are.</summary>
    private List<(int Was, int Now)> Paired(IReadOnlyList<int> old, IReadOnlyList<int> made)
    {
        int least = Math.Min(old.Count, made.Count);
        int start = 0;
        while (start < least && before.Lines[old[start]].Exact == after.Lines[made[start]].Exact)
        {
            start++;
        }
        int end = 0;
        while (end < least - start && before.Lines[old[old.Count - 1 - end]].Exact == after.Lines[made[made.Count - 1 - end]].Exact)
        {
            end++;
        }
        return [.. Enumerable.Range(0, least - end).Select(i => (old[i], made[i])), .. Enumerable.Range(1, end).Reverse().Select(i => (old[old.Count - i], made[made.Count - i]))];
    }

    /// <summary>Where the file says a line of the code before the edit: the like of its place among the file's of its key, a
    /// property's last setting, which has its way; -1 where the file doesn't say it, or not as the designer does.</summary>
    private int InFile(string key, int line)
    {
        IReadOnlyList<int> said = Of(file, key);
        if (before.Lines[line].Statement.Act == DesignerAct.Assign)
        {
            return said.Count > 0 ? said[^1] : -1;
        }
        IReadOnlyList<int> old = Of(was, key);
        return said.Count == old.Count ? said[Enumerable.Range(0, old.Count).First(i => old[i] == line)] : -1;
    }

    /// <summary>Whether the file holds something of a line the edit may not write again: the same statement unread, a call it
    /// makes another number of times than the designer reads of it, or its collection filled in another way.</summary>
    private bool Held(string key, DesignerStatement statement)
    {
        IReadOnlyList<int> said = Of(file, key);
        if (gone.Contains(statement.Target))
        {
            return false;
        }
        if (said.Any(unread.Contains))
        {
            return true;
        }
        if (statement.Act == DesignerAct.Assign || Laying(statement) || Shared(statement, said))
        {
            return false;
        }
        return said.Count != Of(was, key).Count || Collection(statement) is { } collection && request.Statements.Where((other, i) => !said.Contains(i)
            && other.Target == statement.Target && Collection(other) == collection && !Plain(i) && !(Item(other) is { } one && Item(statement) is { } another && one != another)).Any();
    }

    /// <summary>Whether a statement of the file is read and said as the designer says it, as often.</summary>
    private bool Plain(int at) => !unread.Contains(at) && DesignerKeys.Of(request.Statements[at]) is { } key && Of(file, key).Count == Of(was, key).Count;

    /// <summary>A call that only holds or lets go of a component's layout: said once or not at all, it holds nothing of it.</summary>
    private static bool Laying(DesignerStatement statement) => statement is { Act: DesignerAct.Call, Member: { } member } && LayoutCalls.Contains(member[(member.LastIndexOf('.') + 1)..]);

    /// <summary>Whether a line makes what any component may be the first to need, the container or the form's resources, which
    /// the file already makes though no component needed it.</summary>
    private bool Shared(DesignerStatement statement, IReadOnlyList<int> said) =>
        said.Count == 1 && (statement is { Act: DesignerAct.Create, Target: Container } || statement.Act == DesignerAct.Other) && !unread.Contains(said[0]);

    /// <summary>The collection a call fills or empties, by its path from the component it is called on (<c>Columns</c>,
    /// <c>Panel1.Controls</c>); null for a call of the component itself or of a local, and for anything else.</summary>
    private string? Collection(DesignerStatement statement) =>
        statement is { Act: DesignerAct.Call, Member: { } member } && member.LastIndexOf('.') is var dot and > 0 && !(statement.Target.Length == 0 && locals.Contains(DesignerStatement.First(member))) ? member[..dot] : null;

    /// <summary>The one component a call adds to a collection; null for a call that adds several, or a value.</summary>
    private static string? Item(DesignerStatement statement) =>
        statement is { Member: { } member, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } item }, ..] } && member.EndsWith(".Add", StringComparison.Ordinal) ? item : null;

    /// <summary>A statement's place as a person knows it: the component's or the form's property or collection, the component it makes.</summary>
    private string Shown(DesignerStatement statement)
    {
        string on = statement.Target.Length == 0 ? Form : statement.Target;
        return (Collection(statement) ?? statement.Member) is { } member ? $"{on}.{member}" : on;
    }

    /// <summary>The form's own name, its class's, which its section goes by too.</summary>
    private string Form => request.Class[(request.Class.LastIndexOfAny(['.', '+']) + 1)..];

    /// <summary>What goes with the components the edit took out: their own statements, read or not, and the locals only those
    /// use (their items, nodes, groups and cell styles); why not where another statement the edit leaves names one.</summary>
    private DesignerSaid? TakenOut()
    {
        if (gone.Count == 0)
        {
            return null;
        }
        IReadOnlyList<DesignerStatement> statements = request.Statements;
        List<HashSet<string>> names = [.. statements.Select(s => s.Names().ToHashSet(StringComparer.Ordinal))];
        List<string?> owners = [.. statements.Select(s => s.Owner(locals))];
        removed.UnionWith(Enumerable.Range(0, statements.Count).Where(i => owners[i] is { } owner && gone.Contains(owner)));
        HashSet<string> unused = new(StringComparer.Ordinal);
        Stack<string> reached = new(removed.SelectMany(i => names[i]).Where(locals.Contains));
        while (reached.TryPop(out string? local))
        {
            if (unused.Add(local))
            {
                Enumerable.Range(0, statements.Count).Where(i => owners[i] == local).SelectMany(i => names[i]).Where(locals.Contains).ToList().ForEach(reached.Push);
            }
        }
        // One whose own lines do something for a component that stays (the form's resources) stays with them.
        HashSet<string> staying = [.. request.Fields.Select(f => f.Name).Except(gone)];
        while (Enumerable.Range(0, statements.Count).Where(i => !removed.Contains(i) && (owners[i] is not { } owner || !unused.Contains(owner) || names[i].Overlaps(staying)))
            .SelectMany(i => names[i]).FirstOrDefault(unused.Contains) is { } used)
        {
            unused.Remove(used);
        }
        removed.UnionWith(Enumerable.Range(0, statements.Count).Where(i => owners[i] is { } owner && unused.Contains(owner)));
        HashSet<int> rewritten = [.. replaced.Select(i => kept[i])];
        return Enumerable.Range(0, statements.Count).Where(i => !removed.Contains(i) && !rewritten.Contains(i)).SelectMany(i => names[i]).FirstOrDefault(gone.Contains) is { } named
            ? DesignerSays.StillUsed(named)
            : null;
    }

    /// <summary>The edit's lines, placed: those taken out, then each written again or anew in the design's order, then its
    /// fields. A line written into a collection goes where the design has it there, those after it moved past it where the file
    /// makes what it adds only further on.</summary>
    private List<DesignerChange> Lines()
    {
        Anchored();
        Needed();
        Overruled();
        List<DesignerChange> changes = [];
        HashSet<string> headed = [.. request.Statements.Where((s, i) => !removed.Contains(i)).SelectMany(s => new[] { s.Section, s.Act is DesignerAct.Assign or DesignerAct.Hook ? s.Target : null }).OfType<string>()];
        Dictionary<string, int> madeAt = new(StringComparer.Ordinal);
        Dictionary<string, int> filledAt = new(StringComparer.Ordinal);
        Dictionary<string, int> wroteAt = new(StringComparer.Ordinal);
        (int At, string? Section) anchor = (-1, null);
        for (int i = 0; i < after.Lines.Count; i++)
        {
            DesignLine line = after.Lines[i];
            string? filled = Filled(line.Statement);
            if (Stands(i) && filled is not null && wroteAt.TryGetValue(filled, out int wrote) && kept[i] <= wrote)
            {
                Move(i);
            }
            if (Stands(i))
            {
                if (replaced.Contains(i))
                {
                    changes.Add(new DesignerChange(DesignerChangeKinds.Replace, kept[i]) { Text = line.Text });
                }
                anchor = (kept[i], request.Statements[kept[i]].Section);
                if (filled is not null)
                {
                    filledAt[filled] = Math.Max(kept[i], filledAt.GetValueOrDefault(filled, -1));
                }
                continue;
            }
            if (!written.Contains(i))
            {
                continue;
            }
            string? makes = Making(line.Statement);
            int before = filled is null ? -1 : filledAt.GetValueOrDefault(filled, -1);
            int least = line.Names.Where(n => n != makes).Select(name => madeAt.TryGetValue(name, out int placed) ? placed : Maker(name)).Append(Overruling(line)).Append(before).Max();
            int most = makes is null ? Next(i) : FirstUse(makes);
            // The first of a section the file writes goes under its comment, before the statement after it there.
            int next = Enumerable.Range(i + 1, after.Lines.Count - i - 1).Where(Stands).Select(j => kept[j]).FirstOrDefault(-1);
            DesignerChange made = anchor.Section != line.Section && line.Section is not null && next > least && request.Statements[next].Section == line.Section
                ? new DesignerChange(DesignerChangeKinds.Insert, next) { Text = line.Text, Before = true }
                : new DesignerChange(DesignerChangeKinds.Insert, Math.Max(anchor.At, least)) { Text = line.Text, Header = line.Section is { } section && headed.Add(Heading(section)) ? section : null };
            if (made.At >= most && most > least)
            {
                made = new DesignerChange(DesignerChangeKinds.Insert, most) { Text = line.Text, Before = true };
            }
            int place = made.Before ? made.At - 1 : made.At;
            if (makes is not null)
            {
                madeAt[makes] = place;
            }
            if (filled is not null)
            {
                filledAt[filled] = wroteAt[filled] = place;
            }
            changes.Add(made);
        }
        return [.. removed.Order().Select(at => new DesignerChange(DesignerChangeKinds.Remove, at)), .. changes, .. Fields()];
    }

    /// <summary>Whether the file says a line after the edit at a place it keeps.</summary>
    private bool Stands(int line) => kept[line] >= 0 && !removed.Contains(kept[line]);

    /// <summary>The collection a statement fills, by its component; null for any other statement.</summary>
    private string? Filled(DesignerStatement statement) => Collection(statement) is { } collection ? $"{statement.Target}.{collection}" : null;

    /// <summary>Where the file says the line that comes after one in its collection, which that goes before.</summary>
    private int Next(int line) => Filled(after.Lines[line].Statement) is { } filled
        ? Enumerable.Range(line + 1, after.Lines.Count - line - 1).Where(i => Stands(i) && Filled(after.Lines[i].Statement) == filled).Select(i => kept[i]).FirstOrDefault(int.MaxValue)
        : int.MaxValue;

    /// <summary>What a section is told by where its comment may go: its component's name, or nothing for the form's own lines in
    /// a file that heads them with none.</summary>
    private string Heading(string section) => section == Form && request.Statements.Any(s => s.Act == DesignerAct.Assign && s.Target.Length == 0)
        && !request.Statements.Any(s => s.Section == section) ? string.Empty : section;

    /// <summary>An anchored control keeps its distance from its holder's edges as they and it stood when it was placed. Where
    /// the layout gave it, or its holder, another size than the file says, its place is written with that size, and a holder's
    /// size with the places of all anchored in it, or the file read again would move them by the difference.</summary>
    private void Anchored()
    {
        if (laid.Count == 0)
        {
            return;
        }
        IEnumerable<string> Placing(string component) => Places.Select(member => $"set {component}.{member}");
        bool Written(string key) => Of(now, key).Any(i => written.Contains(i) || replaced.Contains(i));
        bool Together(IReadOnlyList<string> keys)
        {
            List<int> lines = [.. keys.Where(key => laid.Contains(key) && !Written(key) && !Of(file, key).Any(unread.Contains)).SelectMany(key => Of(now, key))];
            if (lines.Count == 0 || !keys.Any(Written))
            {
                return false;
            }
            lines.ForEach(line => (Stands(line) ? replaced : (ICollection<int>)written).Add(line));
            return true;
        }
        List<string> anchored = [.. after.Lines.Where(l => l.Statement is { Act: DesignerAct.Assign, Member: "Anchor" }).Select(l => l.Statement.Target)];
        ILookup<string, string> held = after.Lines.Where(l => l.Statement.Target.Length > 0 && l.Statement.Member?.EndsWith("Controls.Add", StringComparison.Ordinal) == true)
            .Select(l => (Holder: l.Statement.Target, Held: Item(l.Statement))).Where(h => h.Held is not null && anchored.Contains(h.Held)).ToLookup(h => h.Holder, h => h.Held!);
        bool more = true;
        while (more)
        {
            // What one writes may be the size another is anchored in.
            more = anchored.Any(component => Together([.. Placing(component)]))
                || held.Any(holder => laid.Contains($"set {holder.Key}.Size") && Together([$"set {holder.Key}.Size", .. holder.SelectMany(Placing)]));
        }
    }

    /// <summary>What a line the edit writes needs that the file doesn't say, though the edit made none of it: the making of a
    /// component or local it names, and a local's own statements.</summary>
    private void Needed()
    {
        Queue<int> asked = new(written.Union(replaced));
        while (asked.TryDequeue(out int line))
        {
            foreach (string name in after.Lines[line].Names)
            {
                if (Of(file, $"new {name}").Count > 0 || Of(file, $"local {name}").Count > 0)
                {
                    continue;
                }
                bool local = Of(now, $"local {name}").Count > 0;
                foreach (int needed in Of(now, $"new {name}").Concat(Of(now, $"local {name}"))
                    .Concat(local ? Enumerable.Range(0, after.Lines.Count).Where(i => after.Lines[i].Statement is { Target: "", Member: { } member } && member.StartsWith(name + ".", StringComparison.Ordinal)) : []))
                {
                    if (kept[needed] < 0 && written.Add(needed))
                    {
                        asked.Enqueue(needed);
                    }
                }
            }
        }
    }

    /// <summary>A control's place written again where the file says part of it otherwise further on is moved past that, which
    /// would have its way.</summary>
    private void Overruled()
    {
        foreach (int line in replaced.Where(i => Overruling(after.Lines[i]) > kept[i]).ToList())
        {
            Move(line);
        }
    }

    /// <summary>The last of the file's statements that says part of where a control stands in another way than the designer
    /// does (its Left), which a line placing it goes after; -1 for any other line.</summary>
    private int Overruling(DesignLine line)
    {
        if (line.Statement is not { Act: DesignerAct.Assign, Member: { } member } || !Places.Contains(member))
        {
            return -1;
        }
        return Enumerable.Range(0, request.Statements.Count).LastOrDefault(i => request.Statements[i] is { Act: DesignerAct.Assign, Member: { } other } said && said.Target == line.Statement.Target
            && Places.Contains(other) && !was.ContainsKey(DesignerKeys.Of(said)!) && !removed.Contains(i), -1);
    }

    /// <summary>The component or local a statement makes; null for one that makes none.</summary>
    private static string? Making(DesignerStatement statement) => statement is { Act: DesignerAct.Create or DesignerAct.Other, Target: { Length: > 0 } made } ? made : null;

    /// <summary>Where the file makes a component or local; -1 where it doesn't.</summary>
    private int Maker(string name) => Of(file, $"new {name}").Concat(Of(file, $"local {name}")).Where(i => !removed.Contains(i)).DefaultIfEmpty(-1).Min();

    /// <summary>The first of the file's statements that what a line makes goes before: one written again that names it, or
    /// one that comes after a line naming it in its collection.</summary>
    private int FirstUse(string name) => Enumerable.Range(0, after.Lines.Count).Where(i => after.Lines[i].Names.Contains(name) && Making(after.Lines[i].Statement) != name)
        .Select(i => Stands(i) ? kept[i] : written.Contains(i) ? Next(i) : int.MaxValue).DefaultIfEmpty(int.MaxValue).Min();

    /// <summary>The fields an edit declared, each after the last component's field before it the file declares (none: where a
    /// class declaring no component's field takes one), and those it took out; the container's own field is neither, but where
    /// the edit is the first to need the container and the class declares none.</summary>
    private IEnumerable<DesignerChange> Fields()
    {
        Dictionary<string, int> declared = new(StringComparer.Ordinal);
        for (int i = 0; i < request.Fields.Count; i++)
        {
            declared.TryAdd(request.Fields[i].Name, i);
        }
        foreach (string name in gone)
        {
            if (declared.TryGetValue(name, out int at))
            {
                yield return new DesignerChange(DesignerChangeKinds.Undeclare, at);
            }
        }
        HashSet<string> had = [.. before.Fields.Select(f => f.Name)];
        int anchor = -1;
        bool container = written.Any(i => Making(after.Lines[i].Statement) == Container) && !request.Names.Contains(Container);
        had.Remove(Container);
        foreach (DesignField field in after.Fields.Where(f => f.Name != Container || container))
        {
            if (declared.TryGetValue(field.Name, out int at))
            {
                anchor = at;
            }
            else if (!had.Contains(field.Name))
            {
                yield return new DesignerChange(DesignerChangeKinds.Declare, anchor) { Text = field.Text };
            }
        }
    }
}
