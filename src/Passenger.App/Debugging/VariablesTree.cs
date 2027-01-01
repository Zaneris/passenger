using Avalonia;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>A row of the Variables view: a local, a member, an element, a watch or an evaluated
/// result. One with a reference opens into its children, asked of the debugger the first time.</summary>
public sealed class VariableNode(string name, string value, string? type, int reference, int depth, VariableRole role) : Observable, ITreeRow
{
    /// <summary>The most of a value its row, the row's tooltip and a hover show: a string of megabytes laid out whole would
    /// hold the window for seconds at every stop. Copy Value and Set Value take all of it.</summary>
    public const int Longest = 1000;

    private bool isExpanded;
    private bool isEditing;

    /// <summary>The row this one opened from, if any.</summary>
    public VariableNode? Parent { get; init; }

    /// <summary>The C# the debugger says reaches the value from the frame: a local's name, a call's value ("Count()
    /// returned") $ReturnValue, a member's after its owner's. Null where none does.</summary>
    public string? EvaluateName { get; init; }

    /// <summary>A value a call of the last step returned, listed at the top of the frame's values.</summary>
    public bool IsReturnValue => Depth == 0 && Role == VariableRole.Value && EvaluateName?.StartsWith(DapRows.ReturnValue, StringComparison.Ordinal) == true;

    /// <summary>The exception the program stopped at, $exception, or the failed binding, $bindingError.</summary>
    public bool IsException => Depth == 0 && Role == VariableRole.Value && Name is DapRows.Exception or BindingStop.Name;

    /// <summary>A row the debugger adds to show a value (an array's elements a hundred at a time, a multi-dimensional
    /// array's row, an EF Core query's SQL), which no expression reaches: the rows under it reach theirs from the row
    /// above it.</summary>
    public bool IsVirtual { get; init; }

    /// <summary>The protocol's lazy row: its value is read only as it is opened, since reading it runs code in the program,
    /// and the row read takes its place (<see cref="ReadAs"/>).</summary>
    public bool IsLazy { get; init; }

    /// <summary>A lazy row as it read once opened, in its place: opened again when the rows are read again.</summary>
    public bool WasRead { get; init; }

    /// <summary>The row this lazy one read as, once it has.</summary>
    public VariableNode? ReadAs { get; internal set; }

    /// <summary>The row of an EF Core query's SQL the debugger adds first among the query's members, read or not.</summary>
    public bool IsQuerySql => IsVirtual && Name == DapRows.QuerySql;

    /// <summary>An EF Core query's SQL as it read, whose text opens whole in a read-only editor tab.</summary>
    public bool IsQueryText => IsQuerySql && WasRead && Role != VariableRole.Error;

    /// <summary>The C# that reaches this value from the frame, for Set Value, Add to Watches and Inspect: a watch's own, else
    /// the debugger's (<see cref="EvaluateName"/>). Null for a row no expression reaches (<see cref="NoExpression"/> says
    /// why).</summary>
    public string? Expression => Role == VariableRole.Watch ? Name : NoExpression is null ? EvaluateName : null;

    /// <summary>Why no expression reaches this row's value, so it can be neither set, watched nor inspected; null where one
    /// does.</summary>
    public Words? NoExpression =>
        Captured ? Refusals.SnapshotValue
        : Role == VariableRole.Watch ? null
        : Role == VariableRole.Scope ? DebuggingWords.ScopeNoValue
        : Role == VariableRole.Result ? DebuggingWords.ResultNoVariable
        : Role == VariableRole.Error ? DebuggingWords.ErrorRowNoValue
        : EvaluateName is not null ? null
        : IsVirtual || Name is DapRows.RawView or DapRows.StaticMembers or DapRows.Results ? DebuggingWords.GroupingRow
        : DebuggingWords.NoExpressionReaches;

    /// <summary>What a recording is asked of the row's value by: its expression, or, for a value a recorded moment kept, which no
    /// expression reaches now, the names that lead to it there; the row of what a call returned by its name for an expression.
    /// Null for a row neither names.</summary>
    public string? Recorded => !Captured ? Expression : Parent is not null ? Parent.Recorded is { } within ? $"{within}.{Name}" : null : NameWords is not null ? DapRows.ReturnValue : Name;

    /// <summary>The debugger says this row's evaluation did not end with every other thread of the program held, as it
    /// probably needs another thread to run: the person may run it again with every thread let go.</summary>
    public bool NeedsThreads { get; init; }

    /// <summary>Whether a value the debugger read says it needs another thread to run (<see cref="NeedsThreads"/>).</summary>
    public static bool SaysNeedsThreads(DapPresentationHint? hint) => hint?.Has(DapAttributes.NeedsThreads) == true;

    /// <summary>The debugger says this row's expression reaches only a copy it made to show the value (an element of a
    /// HashSet, through its debugger view): one set there would leave the program's own as it was.</summary>
    public bool IsCopy { get; init; }

    /// <summary>The C# that Set Value writes the value through: its expression, null where it reaches none or only a copy
    /// (<see cref="NoSetting"/> says why).</summary>
    public string? Settable => NoSetting is null ? Expression : null;

    /// <summary>Why this row's value cannot be set; null where it can.</summary>
    public string? NoSetting =>
        (NoExpression ?? Unsettable ?? (IsCopy ? DebuggingWords.ValueIsCopy : null))?.Shown;

    /// <summary>The debugger's word that it cannot set this value, and why, though an expression reaches it.</summary>
    public Words? Unsettable { get; init; }

    /// <summary>The label of the marked object its value is ($1), which its row shows beside the value; null for any other.</summary>
    public string? Mark { get; init; }

    /// <summary>The address a live pointer or managed reference names for Memory.</summary>
    public string? MemoryReference { get; init; }

    /// <summary>A snapshot's value, read as the program ran on, which has run on since: no expression reaches it now.</summary>
    public bool Captured { get; init; }

    /// <summary>For a member of a value, whether it is a field or a property, as the debugger says; null for any other row.</summary>
    public BadgeKind? MemberKind { get; init; }

    /// <summary>A member only its own type's code reads (a private field beside the property that reads it out).</summary>
    public bool NotPublic { get; init; }

    /// <summary>A member's kind and visibility as the debugger's hint says them: only a member's hint says its visibility.</summary>
    private static (BadgeKind? Kind, bool NotPublic) MemberOf(DapPresentationHint? hint) => hint is { Visibility: { } visibility }
        ? (hint.Kind == PresentationHintKinds.Property ? BadgeKind.Property : hint.Kind == PresentationHintKinds.Data ? BadgeKind.Field : null, visibility != DapVisibilities.Public)
        : default;

    /// <summary>Its value differs from what its expression read in its frame at the stop before: a step changed it.</summary>
    public bool Changed { get; set; }

    /// <summary>Its value is being typed over, in its row (Set Value, F2).</summary>
    public bool IsEditing
    {
        get => isEditing;
        set => Set(ref isEditing, value);
    }

    /// <summary>The row's name: a local's, a member's, a watch's expression, or, where the debugger names the row in words of
    /// its own (<see cref="NameWords"/>), their English, as an agent reads it.</summary>
    public string Name { get; } = name;

    /// <summary>The debugger's words in the name's place (what a call returned): the row says them in the person's language.</summary>
    public Words? NameWords { get; init; }

    /// <summary>The name as its row shows it, in its file's language (Visual Basic's Me).</summary>
    public string NameShown => NameWords?.Shown ?? (InVisualBasic ? VisualBasicNames.Local(Name) : Name);

    /// <summary>Whether its frame's file is Visual Basic's, whose types and values its row writes as that does. What an expression
    /// takes, what is copied and what an agent reads stay the debugger's C#.</summary>
    public bool InVisualBasic { get; internal set; }

    /// <summary>The value as the debugger read it, or why it could not, in English, as an agent reads it.</summary>
    public string Value { get; } = value;

    /// <summary>Why its value could not be read, as words where the debugger gave them: the row says them in the person's
    /// language, <see cref="Value"/> their English.</summary>
    public Words? Failure { get; init; }

    /// <summary>The value as its row shows it, on its one line (a query's SQL with each line break as a space), cut past
    /// <see cref="Longest"/>, the type an exception's text begins with as C# writes it; its tooltip shows its lines as they
    /// are (<see cref="Lines"/>).</summary>
    public string Shown => LineBreaks.Replace(Cut(Failure?.Shown ?? Written(Value, Type, InVisualBasic)), " ");

    /// <summary>A value the debugger read as a row, a pin and every other place writes it, whole: one whose text begins with its
    /// type's full name and a colon (an exception's, as .NET writes it) begun with its short name (<see cref="TypeNames.Short"/>),
    /// and in Visual Basic's words where its frame's file is one (True, Nothing).</summary>
    public static string Written(string value, string? type, bool inVisualBasic)
    {
        string led = type is { Length: > 0 } full && value.StartsWith($"{full}:", StringComparison.Ordinal) && TypeNames.Short(full) is var named && named != full
            ? named + value[full.Length..] : value;
        return inVisualBasic ? VisualBasicNames.Value(led, type) : led;
    }

    /// <summary>The value with its lines, cut past <see cref="Longest"/>: its row's tooltip; for a value that is its type alone
    /// ({Catalog}), the type's full name.</summary>
    public string Lines => Failure is null && Type is { Length: > 0 } type && Value == TypeNames.Braced(type) ? type : Cut(Failure?.Shown ?? Value);

    /// <summary>Line breaks with the blank lines and spaces round them, which a row shows as one space.</summary>
    private static readonly System.Text.RegularExpressions.Regex LineBreaks = new(@"[ \t]*[\r\n]\s*");

    /// <summary>A value as the debugger's rows and hovers show it, cut past <see cref="Longest"/>.</summary>
    public static string Cut(string value) => TextCuts.To(value, Longest);
    public string? Type { get; } = type;
    public int Reference { get; } = reference;
    public int Depth { get; } = depth;
    public VariableRole Role { get; } = role;
    public bool HasChildren => Reference > 0;

    bool ITreeRow.Expands => HasChildren;

    /// <summary>The colour a value of a colour type shows beside it (<see cref="Godot.GodotValues.Swatch"/>), null for any other.</summary>
    public Avalonia.Media.Color? Swatch => Godot.GodotValues.Swatch(Type, Value);

    /// <summary>The type in braces before the value by its short name (List&lt;Transfer&gt;, <see cref="TypeNames.Short"/>), its
    /// full name its tip's, unless the value already says it: the type, the type alone in braces (an object with nothing else
    /// to show), a record's own name before its members, an exception's before its message, or an array's element type with
    /// its length.</summary>
    public string TypeLabel => Type is { Length: > 0 } full && TypeNames.Short(full) is var type
        && !Value.StartsWith(full, StringComparison.Ordinal) && Value != TypeNames.Braced(full)
        && !Value.StartsWith($"{type} {{", StringComparison.Ordinal) && !Value.StartsWith($"{type}:", StringComparison.Ordinal)
        && !(type.EndsWith("[]", StringComparison.Ordinal) && Value.StartsWith(type[..^1], StringComparison.Ordinal)) ? $"{{{(InVisualBasic ? VisualBasicNames.Type(type) : type)}}} " : string.Empty;

    public Thickness Indent => ListRow.Indent(Depth);
    public List<VariableNode>? Children { get; set; }

    public bool IsExpanded
    {
        get => isExpanded;
        set => Set(ref isExpanded, value);
    }

    /// <summary>A row as the debugger read it, a snapshot's where it is <paramref name="captured"/> or its parent is.</summary>
    public static VariableNode From(DapVariable variable, int depth, VariableNode? parent = null, bool captured = false) =>
        new(variable.Name, variable.Value, variable.Type, variable.VariablesReference, depth,
            variable.PresentationHint?.Has(DapAttributes.FailedEvaluation) == true ? VariableRole.Error : VariableRole.Value)
        {
            Captured = captured || parent?.Captured == true,
            Parent = parent,
            EvaluateName = variable.EvaluateName is { Length: > 0 } named ? named : null,
            IsVirtual = variable.PresentationHint?.Kind == PresentationHintKinds.Virtual,
            IsCopy = variable.PresentationHint?.Has(DapAttributes.ReadOnly) == true,
            IsLazy = variable.PresentationHint?.Lazy == true && variable.VariablesReference > 0,
            NeedsThreads = SaysNeedsThreads(variable.PresentationHint),
            Unsettable = variable.Unsettable?.Said,
            Mark = variable.Mark,
            MemoryReference = variable.MemoryReference,
            Failure = variable.ValueWords?.Said,
            NameWords = variable.NameWords?.Said,
            MemberKind = MemberOf(variable.PresentationHint).Kind,
            NotPublic = MemberOf(variable.PresentationHint).NotPublic,
        };

    /// <summary>A lazy row as what it read: the debugger's one variable in its place, by its name, or why it read none.</summary>
    public static VariableNode Read(VariableNode lazy, DapVariable? read, Words? refused) =>
        new(lazy.Name, read?.Value ?? (refused ?? DebuggingWords.ReadNothing).English, read?.Type, read?.VariablesReference ?? 0, lazy.Depth,
            read is not null && read.PresentationHint?.Has(DapAttributes.FailedEvaluation) != true ? VariableRole.Value : VariableRole.Error)
        {
            Parent = lazy.Parent,
            EvaluateName = lazy.EvaluateName,
            IsVirtual = lazy.IsVirtual,
            IsCopy = lazy.IsCopy,
            WasRead = true,
            NeedsThreads = SaysNeedsThreads(read?.PresentationHint),
            Mark = read?.Mark,
            MemoryReference = read?.MemoryReference,
            Failure = read is null ? refused ?? DebuggingWords.ReadNothing : read.ValueWords?.Said,
            NameWords = lazy.NameWords,
            MemberKind = lazy.MemberKind,
            NotPublic = lazy.NotPublic,
        };

    /// <summary>A row as its expression read again with every thread let go, in its place: a watch stays a watch.</summary>
    public static VariableNode RanAgain(VariableNode row, EvaluateResponse read) =>
        new(row.Name, read.Result, read.Type, read.VariablesReference, row.Depth,
            row.Role == VariableRole.Watch ? VariableRole.Watch : read.PresentationHint?.Has(DapAttributes.FailedEvaluation) == true ? VariableRole.Error : VariableRole.Value)
        {
            Parent = row.Parent,
            EvaluateName = row.EvaluateName,
            IsVirtual = row.IsVirtual,
            IsCopy = row.IsCopy,
            NeedsThreads = SaysNeedsThreads(read.PresentationHint),
            Mark = read.Mark,
            MemoryReference = read.MemoryReference,
            Failure = read.ResultWords?.Said,
            NameWords = row.NameWords,
            MemberKind = row.MemberKind,
            NotPublic = row.NotPublic,
        };
}

public enum VariableRole
{
    Value,
    Watch,
    Result,
    Error,

    /// <summary>A scope of the frame (its locals), when it has more than one.</summary>
    Scope,
}

/// <summary>The rows of the Variables view and of the debugger's hover card (<see cref="VariablesList"/>), flattened to
/// what is open so a virtualizing list draws only what is on screen; a node's children are fetched when it first opens.</summary>
public sealed class VariablesTree
{
    public TreeRows<VariableNode> Rows { get; } = [];

    /// <summary>Asks the debugger for a reference's children: the session's, while one runs.</summary>
    public Func<int, Task<IReadOnlyList<DapVariable>>>? Load { get; set; }

    /// <summary>Whether a row's value differs from what its expression read at the stop before (<see cref="ChangedValues"/>),
    /// asked of each row as it comes, which keeps its value for the next stop.</summary>
    public Func<VariableNode, bool>? Compared { get; set; }

    /// <summary>Whether the rows are of a frame in a Visual Basic file, given to each row as it comes.</summary>
    public bool InVisualBasic { get; set; }

    public void Show(IEnumerable<VariableNode> top)
    {
        Rows.Clear();
        foreach (VariableNode node in top)
        {
            Rows.Add(Marked(node));
        }
    }

    /// <summary>A row marked as a step changed it or not and by its file's language, before it is shown.</summary>
    private VariableNode Marked(VariableNode node)
    {
        node.Changed = Compared?.Invoke(node) == true;
        node.InVisualBasic = InVisualBasic;
        return node;
    }

    /// <summary>Shows rows read again in place of these, those open opened again by the names that reach them: what the
    /// person had open is what they asked to see, each asked of the debugger once more.</summary>
    public async Task ShowAgain(IEnumerable<VariableNode> top)
    {
        HashSet<string> open = [.. Rows.Where(r => r.IsExpanded || r.WasRead).Select(PathOf)];
        Show(top);
        // Rows open in order, so a row's children, inserted after it, are reached after it.
        for (int at = 0; at < Rows.Count && open.Count > 0; at++)
        {
            VariableNode row = Rows[at];
            if (open.Remove(PathOf(row)))
            {
                await Expand(row);
            }
        }
    }

    /// <summary>The names from a top row down to this one, which say the same row in rows read again.</summary>
    public static string PathOf(VariableNode node) => node.Parent is { } parent ? $"{PathOf(parent)}\u001f{node.Name}" : node.Name;

    public Task Toggle(VariableNode node) => node.IsExpanded ? Collapse(node) : Expand(node);

    /// <summary>Opens a row, its members asked of the debugger the first time: once, however often it is asked before they have come.</summary>
    public Task Expand(VariableNode node)
    {
        if (!node.HasChildren || node.IsExpanded || (node.Children is null && Load is null))
        {
            return Task.CompletedTask;
        }
        if (!opening.TryGetValue(node, out Task? opened))
        {
            opened = OpenAsync(node);
            if (!opened.IsCompleted)
            {
                opening[node] = opened;
            }
        }
        return opened;
    }

    /// <summary>The rows being opened now, each until what it opens into is in.</summary>
    private readonly Dictionary<VariableNode, Task> opening = [];

    private async Task OpenAsync(VariableNode node)
    {
        try
        {
            await Open(node);
        }
        finally
        {
            opening.Remove(node);
        }
    }

    private async Task Open(VariableNode node)
    {
        if (node.IsLazy)
        {
            await Read(node);
            return;
        }
        if (node.Children is null)
        {
            // Held until the rows are in, so a picture taken after a row is opened shows what it opened into.
            using IDisposable held = Passenger.Core.BackgroundWork.Scope();
            try
            {
                node.Children = [.. (await Load!(node.Reference)).Select(v => Marked(VariableNode.From(v, node.Depth + 1, node)))];
            }
            catch (DapException error)
            {
                node.Children = [new VariableNode(DebuggerWords.ErrorRow.English, error.Reason, null, 0, node.Depth + 1, VariableRole.Error) { Failure = error.Why, NameWords = DebuggerWords.ErrorRow }];
            }
        }
        if (!Rows.Contains(node))
        {
            return;
        }
        node.IsExpanded = true;
        Rows.Open(node, TreeRows<VariableNode>.Shown(node.Children, child => child.Children));
    }

    /// <summary>Opens a lazy row: the debugger asked for its value, which runs code in the program, and the row it reads as
    /// put in its place, where it was (in its parent's children too), once.</summary>
    private async Task Read(VariableNode lazy)
    {
        if (lazy.ReadAs is not null)
        {
            return;
        }
        VariableNode read;
        // Held until the row is in, so a picture taken after a row is opened shows what it read.
        using IDisposable held = Passenger.Core.BackgroundWork.Scope();
        try
        {
            read = VariableNode.Read(lazy, (await Load!(lazy.Reference)).FirstOrDefault(), null);
        }
        catch (DapException error)
        {
            read = VariableNode.Read(lazy, null, error.Why);
        }
        lazy.ReadAs = Marked(read);
        Replace(lazy, read);
    }

    /// <summary>Puts a row read again in the place of the one it was, in its parent's children too.</summary>
    public void Replace(VariableNode row, VariableNode now)
    {
        now.InVisualBasic = InVisualBasic;
        if (row.Parent?.Children is { } siblings && siblings.IndexOf(row) is >= 0 and int among)
        {
            siblings[among] = now;
        }
        int at = Rows.IndexOf(row);
        if (at >= 0)
        {
            Rows[at] = now;
        }
    }

    public Task Collapse(VariableNode node)
    {
        if (!node.IsExpanded)
        {
            return Task.CompletedTask;
        }
        node.IsExpanded = false;
        Rows.Close(node);
        return Task.CompletedTask;
    }
}
