using System.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace.GDScript;

/// <summary>One script's edits a refactoring makes, by its res:// path.</summary>
public sealed record GDScriptEdits(string Script, IReadOnlyList<TextEdit> Edits);

/// <summary>A place in a script, or beside the scripts (a scene's connection, a C# string), and what is there.</summary>
public readonly record struct GDScriptPlace(string Script, int Start, int End, Words What);

/// <summary>What a refactoring made: each script's edits; or why it made none, with the places that stopped it.</summary>
public sealed record GDScriptRefactored(IReadOnlyList<GDScriptEdits> Scripts, Words? Refused, IReadOnlyList<GDScriptPlace> Places)
{
    /// <summary>Whether it was refused only for the places it names, uses Passenger can't see, which the change made anyway
    /// leaves as they are.</summary>
    public bool Unseen { get; init; }

    public static GDScriptRefactored No(Words why, IReadOnlyList<GDScriptPlace>? places = null) => new([], why, places ?? []);

    public static GDScriptRefactored Of(string script, IReadOnlyList<TextEdit> edits) => new([new GDScriptEdits(script, [.. edits.OrderBy(e => e.Start)])], null, []);
}

/// <summary>A script of the project as a refactoring reads it: its analysis over the text it was made of.</summary>
public sealed record GDScriptRead(string Script, GDScriptAnalysis Analysis)
{
    public GDScriptTree Tree => Analysis.Tree!;

    public string Text => Tree.Text;
}

/// <summary>A parameter of a function as Change Signature leaves it: the old one at <paramref name="From"/> (-1 for a new
/// one), its name, type and default as written (empty for none), and what each call passes a new one.</summary>
public sealed record GDScriptParameterChange(int From, string Name, string Type, string Default, string CallValue);

/// <summary>GDScript's refactorings over Passenger's reading of the scripts (<see cref="GDScriptAnalyzer"/>), each the edits of
/// the scripts it changes, or refused with why and the places where it cannot tell what a change would do: Extract Variable
/// and Extract Function, Inline Variable and Inline Function, Change Signature, Safe Delete, Introduce Parameter, Move and
/// Rename, and a name's places for Find Usages. A
/// member's uses are the names the analyzer resolves to it in every script; a string naming it (<c>call("f")</c>,
/// <c>get("f")</c>) on an object that may run its class is one too, and one whose name is built at run time, or a call on a
/// value of a type it cannot read, refuses. Pure.</summary>
public static partial class GDScriptRefactorings
{
    /// <summary>The functions that call or take a method by its name as a string, and which of their arguments names it.</summary>
    private static readonly Dictionary<string, int> NamingCalls = new(StringComparer.Ordinal)
    {
        ["call"] = 0, ["call_deferred"] = 0, ["callv"] = 0, ["has_method"] = 0, ["rpc"] = 0, ["rpc_id"] = 1, ["Callable"] = 1,
        ["get_method_argument_count"] = 0,
    };

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "if", "elif", "else", "for", "while", "break", "continue", "pass", "return", "match", "when", "and", "or", "not", "in", "is", "as", "self",
        "super", "signal", "func", "static", "const", "enum", "var", "breakpoint", "preload", "await", "yield", "assert", "void", "class", "class_name",
        "extends", "true", "false", "null", "PI", "TAU", "INF", "NAN", "namespace", "trait",
    };

    /// <summary>Why no change across these scripts can be made: one is read only in part, so a use after where reading stopped
    /// would go unseen; null where each is read whole.</summary>
    public static Words? WhyNotChanged(IEnumerable<GDScriptRead> scripts) =>
        scripts.FirstOrDefault(s => s.Tree.Stopped is not null) is { } unread ? GDScriptWords.ReadInPart(Path.GetFileName(unread.Script)) : null;

    /// <summary>Each script's edits as a refactoring collects them, by the script's path as written.</summary>
    private sealed class ScriptEdits() : Dictionary<string, List<TextEdit>>(StringComparer.Ordinal)
    {
        public void Edit(string script, TextEdit edit) => (TryGetValue(script, out List<TextEdit>? list) ? list : this[script] = []).Add(edit);

        /// <summary>Each script's edits put in order, those the same made once where <paramref name="distinct"/>; the first
        /// edit that overlaps the one before it, with its script, or none.</summary>
        public (string? Script, TextEdit? Edit) Overlap(bool distinct)
        {
            foreach ((string script, List<TextEdit> list) in this)
            {
                List<TextEdit> sorted = [.. (distinct ? list.Distinct() : list).OrderBy(e => e.Start)];
                for (int i = 1; i < sorted.Count; i++)
                {
                    if (sorted[i].Start < sorted[i - 1].End)
                    {
                        return (script, sorted[i]);
                    }
                }
                list.Clear();
                list.AddRange(sorted);
            }
            return (null, null);
        }
    }

    /// <summary>A script's tree for a refactoring that names something new; null with why where the script did not read or
    /// the name is none GDScript takes.</summary>
    private static (GDScriptTree? Tree, Words? Why) Named(GDScriptAnalysis analysis, string name) =>
        analysis.Tree is not { } tree ? (null, GDScriptWords.ScriptUnread)
        : WhyNotName(name) is { } bad ? (null, bad)
        : (tree, null);

    /// <summary>Why a signature's names are refused: its own or a parameter's not one GDScript declares, or two parameters
    /// of one name; null where none is.</summary>
    private static Words? WhyNotNames(string name, IReadOnlyList<GDScriptParameterChange> parameters) =>
        WhyNotName(name) ?? parameters.Select(p => WhyNotName(p.Name)).FirstOrDefault(w => w is not null)
        ?? (parameters.GroupBy(p => p.Name, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice ? GDScriptWords.ParametersNamedTwice(twice.Key) : null);

    /// <summary>Why a name cannot be one GDScript declares; null where it can.</summary>
    public static Words? WhyNotName(string name) =>
        !GDScriptTokenizer.IsIdentifier(name) ? GDScriptWords.NotAName(name)
        : Keywords.Contains(name) ? GDScriptWords.Keyword(name)
        : null;

    /// <summary>A function of a script (its own, or an inner class's) and the offset its positions count from.</summary>
    private readonly record struct Located(GDScriptFunction Function, int Offset);

    /// <summary>The function an offset lies in, a lambda's own aside.</summary>
    private static Located? FunctionAt(GDScriptTree tree, int offset)
    {
        foreach (GDScriptMember member in tree.Members)
        {
            if (offset < member.Start || offset > member.End)
            {
                continue;
            }
            switch (member.Node)
            {
                case GDScriptFunction function:
                    return new Located(function, member.Offset);
                case GDScriptClass inner:
                    foreach (GDScriptFunction function in inner.Members.OfType<GDScriptFunction>())
                    {
                        if (offset >= member.Offset + function.Start && offset <= member.Offset + function.End)
                        {
                            return new Located(function, member.Offset);
                        }
                    }
                    break;
            }
        }
        return null;
    }

    /// <summary>Each node under a root with the node it sits in.</summary>
    private static Dictionary<GDScriptNode, GDScriptNode?> Parents(GDScriptNode root)
    {
        Dictionary<GDScriptNode, GDScriptNode?> parents = [];
        Stack<(GDScriptNode Node, GDScriptNode? Parent)> left = new([(root, null)]);
        while (left.Count > 0)
        {
            (GDScriptNode node, GDScriptNode? parent) = left.Pop();
            parents[node] = parent;
            foreach (GDScriptNode child in node.Children)
            {
                left.Push((child, node));
            }
        }
        return parents;
    }

    /// <summary>The expression lying exactly over a range of the text (written in parentheses or not), the outermost such.</summary>
    private static GDScriptExpression? ExpressionOver(GDScriptNode root, int offset, string text, TextRange range)
    {
        TextRange over = TextRange.Trimmed(text, range);
        while (over.Length >= 2 && text[over.Start] == '(' && text[over.End - 1] == ')')
        {
            over = TextRange.Trimmed(text, new TextRange(over.Start + 1, over.Length - 2));
        }
        GDScriptExpression? found = null;
        foreach (GDScriptNode node in GDScriptNodes.Below(root))
        {
            if (node is GDScriptExpression expression && offset + node.Start == over.Start && offset + node.End == over.End
                && (found is null || node.End - node.Start >= found.End - found.Start))
            {
                found = expression;
            }
        }
        return found;
    }

    private static string IndentOf(string text, int lineStart) => text[lineStart..TextNavigation.IndentEnd(text, lineStart)];

    /// <summary>The script's indentation unit, as its first indented line of code shows it: a tab unless spaces.</summary>
    private static string Unit(GDScriptTree tree)
    {
        HashSet<int> inStrings = [.. tree.Members.SelectMany(m => StringLines(m.Node, m.Offset, tree.Text))];
        int at = 0;
        foreach (string line in tree.Text.Split('\n'))
        {
            if (!inStrings.Contains(at) && line.Length > 0 && line[0] == '\t')
            {
                return "\t";
            }
            if (!inStrings.Contains(at) && line.Length > 0 && line[0] == ' ' && line.TrimStart().Length > 0)
            {
                return new string(' ', line.Length - line.TrimStart(' ').Length);
            }
            at += line.Length + 1;
        }
        return "\t";
    }

    /// <summary>Where each line begun inside a string of a node starts: what it starts with is the string's, no indentation.</summary>
    private static IEnumerable<int> StringLines(GDScriptNode node, int offset, string text)
    {
        foreach (GDScriptLiteral literal in GDScriptNodes.Below(node).OfType<GDScriptLiteral>())
        {
            int start = offset + literal.Start;
            int end = offset + literal.End;
            for (int newline = text.IndexOf('\n', start, end - start); newline >= 0; newline = text.IndexOf('\n', newline + 1, end - newline - 1))
            {
                yield return newline + 1;
            }
        }
    }

    /// <summary>A text's lines, its offset in a script given, each as <paramref name="moved"/> says but those begun in a string.</summary>
    private static IEnumerable<string> Reindented(string lines, int start, IReadOnlySet<int> inStrings, Func<string, string> moved)
    {
        int at = start;
        foreach (string line in lines.Split('\n'))
        {
            yield return inStrings.Contains(at) ? line : moved(line);
            at += line.Length + 1;
        }
    }

    /// <summary>Whether an expression must be put in parentheses where it takes another's place inside a larger one.</summary>
    private static bool Compound(GDScriptExpression expression) =>
        expression is GDScriptBinary or GDScriptTernary or GDScriptUnary or GDScriptCast or GDScriptTypeTest or GDScriptAwait or GDScriptAssignment or GDScriptLambda;

    /// <summary>Whether a place an expression goes stands alone, so a compound one needs no parentheses there: a statement,
    /// an argument, an element, a value assigned, returned or given a variable.</summary>
    private static bool StandsAlone(GDScriptNode place, GDScriptNode? parent) => parent switch
    {
        null or GDScriptSuite or GDScriptArray or GDScriptDictionary or GDScriptAssignable or GDScriptReturn => true,
        GDScriptCall call => call.Callee != place,
        GDScriptAssignment assignment => assignment.Value == place,
        _ => false,
    };

    private static string Placed(string replacement, GDScriptExpression replacing, bool compound, Dictionary<GDScriptNode, GDScriptNode?> parents) =>
        compound && !StandsAlone(replacing, parents.GetValueOrDefault(replacing)) ? $"({replacement})" : replacement;

    /// <summary>The statement of a block an expression lies in, the block, and the statement's place in it.</summary>
    private static (GDScriptNode Statement, GDScriptSuite Suite)? StatementOf(GDScriptNode node, Dictionary<GDScriptNode, GDScriptNode?> parents)
    {
        GDScriptNode at = node;
        while (parents.GetValueOrDefault(at) is { } parent)
        {
            if (parent is GDScriptSuite suite)
            {
                return (at, suite);
            }
            at = parent;
        }
        return null;
    }

    /// <summary>Whether a node lies where it may not run every time the statement does, or runs more than once: a
    /// condition's right side, a conditional's branch, a loop's condition, a lambda.</summary>
    private static Words? Conditional(GDScriptNode node, GDScriptNode statement, Dictionary<GDScriptNode, GDScriptNode?> parents)
    {
        if (statement is GDScriptIf { IsElif: true })
        {
            return GDScriptWords.ElifCondition;
        }
        if (parents.GetValueOrDefault(statement) is GDScriptSuite suite && parents.GetValueOrDefault(suite) is GDScriptMatchBranch { Guard: var guard } && guard == suite)
        {
            return GDScriptWords.WhenGuard;
        }
        GDScriptNode at = node;
        while (at != statement && parents.GetValueOrDefault(at) is { } parent)
        {
            switch (parent)
            {
                case GDScriptBinary { Operator: GDScriptTokenKind.And or GDScriptTokenKind.Or or GDScriptTokenKind.AmpersandAmpersand or GDScriptTokenKind.PipePipe } binary when binary.Right == at:
                    return GDScriptWords.AfterCondition;
                case GDScriptTernary ternary when ternary.Condition != at:
                    return GDScriptWords.InConditional;
                case GDScriptLambda:
                    return GDScriptWords.InLambda;
                case GDScriptWhile loop when loop.Condition == at:
                    return GDScriptWords.LoopCondition;
                case GDScriptMatchBranch:
                    return GDScriptWords.InMatchPattern;
            }
            at = parent;
        }
        return null;
    }

    /// <summary>Whether a block of a function declares, or has around it, a local or parameter of a name before an offset;
    /// or the script declares a member so named.</summary>
    private static Words? Taken(GDScriptAnalysis analysis, int offset, string name)
    {
        if (analysis.LocalsAt(offset).Any(l => l.Name == name))
        {
            return GDScriptWords.LocalAlready(name);
        }
        if (analysis.Tree?.Declares(name) == true)
        {
            return GDScriptWords.MemberAlready(name);
        }
        return null;
    }

    /// <summary>Extract Variable: the expression selected given a local of a name, declared before the statement it is in
    /// (<c>:=</c> where its type is known), the expression replaced by the name; refused where it can't run ahead of what
    /// runs before it in the statement.</summary>
    public static GDScriptRefactored ExtractVariable(GDScriptAnalysis analysis, TextRange selection, string name)
    {
        (GDScriptTree? tree, Words? why) = Named(analysis, name);
        if (tree is null)
        {
            return GDScriptRefactored.No(why ?? GDScriptWords.ScriptUnread);
        }
        string text = tree.Text;
        if (FunctionAt(tree, selection.Start) is not { Function.Body: { } body } located || located.Function.IsLambda)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseExpressionInBody);
        }
        if (ExpressionOver(body, located.Offset, text, selection) is not { } expression)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseWholeExpression);
        }
        Dictionary<GDScriptNode, GDScriptNode?> parents = Parents(body);
        if (StatementOf(expression, parents) is not ({ } statement, _))
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseExpressionInStatement);
        }
        if (Conditional(expression, statement, parents) is { } runs)
        {
            return GDScriptRefactored.No(GDScriptWords.CannotMoveBefore(runs));
        }
        if (statement == expression && expression is not GDScriptCall)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseExpressionInStatement);
        }
        if (parents.GetValueOrDefault(expression) is GDScriptAssignment { Assignee: var target } && target == expression)
        {
            return GDScriptRefactored.No(GDScriptWords.AssignedToStays);
        }
        int lineStart = TextNavigation.LineStart(text, located.Offset + statement.Start);
        if (!text.AsSpan(lineStart, located.Offset + statement.Start - lineStart).IsWhiteSpace())
        {
            return GDScriptRefactored.No(GDScriptWords.SharesItsLine);
        }
        GDScriptEffects effects = analysis.Effects;
        if (effects.RunsFirst(expression, statement, effects.Of(expression), effects.MayBeLate(expression)) is { } first)
        {
            string earlier = text[(located.Offset + first.Start)..(located.Offset + first.End)];
            return GDScriptRefactored.No(GDScriptWords.RunsFirst(earlier),
                [new GDScriptPlace(analysis.Path, located.Offset + first.Start, located.Offset + first.End, GDScriptWords.PlaceRunsFirst)]);
        }
        if (Taken(analysis, located.Offset + statement.Start, name) is { } taken)
        {
            return GDScriptRefactored.No(taken);
        }
        string written = text[(located.Offset + expression.Start)..(located.Offset + expression.End)];
        GDScriptType type = analysis.TypeOf(expression);
        string declared = $"{IndentOf(text, lineStart)}var {name} {(type.IsVariant || type.IsVoid ? "=" : ":=")} {written}\n";
        return GDScriptRefactored.Of(analysis.Path,
        [
            new TextEdit(lineStart, 0, declared),
            new TextEdit(located.Offset + expression.Start, expression.End - expression.Start, name),
        ]);
    }

    /// <summary>Where a use of a local stands that its value, read there, would run other than once right after its
    /// declaration: "a loop" (its body, or a while's condition), "a branch" (an if's or a match's block, a conditional's
    /// branch, the right of and/or) or "a lambda"; null where it runs as the declaration did.</summary>
    private static Words? Unsettled(GDScriptNode use, GDScriptNode declaration, Dictionary<GDScriptNode, GDScriptNode?> parents)
    {
        GDScriptNode? stop = parents.GetValueOrDefault(declaration);
        GDScriptNode below = use;
        for (GDScriptNode? at = parents.GetValueOrDefault(use); at is not null && at != stop; below = at, at = parents.GetValueOrDefault(at))
        {
            Words? why = at switch
            {
                GDScriptLambda => GDScriptWords.ALambda,
                GDScriptFor { Loop: { } loop } when loop == below => GDScriptWords.ALoop,
                GDScriptWhile => GDScriptWords.ALoop,
                GDScriptTernary { Condition: { } condition } when condition != below => GDScriptWords.ABranch,
                GDScriptBinary { Operator: GDScriptTokenKind.And or GDScriptTokenKind.Or or GDScriptTokenKind.AmpersandAmpersand or GDScriptTokenKind.PipePipe, Right: { } right }
                    when right == below => GDScriptWords.ABranch,
                GDScriptSuite when parents.GetValueOrDefault(at) is GDScriptFunction => GDScriptWords.ALambda,
                GDScriptSuite when parents.GetValueOrDefault(at) is not GDScriptFor and not GDScriptWhile => GDScriptWords.ABranch,
                _ => null,
            };
            if (why is not null)
            {
                return why;
            }
        }
        return null;
    }

    /// <summary>What runs between a local's declaration and a use of it that can't change places with its value, from the
    /// statements after the declaration to what runs before the use in its own; null for nothing.</summary>
    private static GDScriptNode? RunsBetween(GDScriptEffects effects, GDScriptExpression value, GDScriptNode declaration, GDScriptIdentifier use, GDScriptNode body,
        Dictionary<GDScriptNode, GDScriptNode?> parents)
    {
        GDScriptEffect effect = effects.Of(value);
        GDScriptNode statement = StatementOf(use, parents)?.Statement ?? use;
        GDScriptNode? before = GDScriptNodes.Below(body).Where(n => parents.GetValueOrDefault(n) is GDScriptSuite && n.Start > declaration.End && n.Start < statement.Start).OrderBy(n => n.Start)
            .SelectMany(s => effects.InOrder(s)).FirstOrDefault(n => !GDScriptEffects.Commute(effects.Own(n), effect));
        return before ?? effects.RunsFirst(use, statement, effect, effects.MayBeLate(value));
    }

    /// <summary>Inline Variable: a local's value put where each use reads it, its declaration taken out; refused where it is
    /// assigned again, where what its value reads changes before a use, through its name or what it holds, where a value that
    /// calls would run more often or one that makes an array would make several, and where a value read anew would run in a
    /// loop, under a branch or on the other side of what runs between.</summary>
    public static GDScriptRefactored InlineVariable(GDScriptAnalysis analysis, int offset)
    {
        if (analysis.Tree is not { } tree || FunctionAt(tree, offset) is not { Function.Body: { } body } located)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseLocal);
        }
        string text = tree.Text;
        GDScriptIdentifier? at = GDScriptNodes.Below(body).OfType<GDScriptIdentifier>().FirstOrDefault(i => offset >= located.Offset + i.Start && offset <= located.Offset + i.End);
        if (at is null || analysis.DeclarationOf(at) is not { } declaration || declaration.Script != analysis.Path)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseLocal);
        }
        Dictionary<GDScriptNode, GDScriptNode?> parents = Parents(body);
        GDScriptVariable? variable = GDScriptNodes.Below(body).OfType<GDScriptVariable>().FirstOrDefault(v => v.Identifier is { } n && located.Offset + n.Start == declaration.Start);
        if (variable is not { Identifier: { } own, Initializer: { } value } || StatementOf(variable, parents) is not ({ } statement, _) || statement != variable)
        {
            return GDScriptRefactored.No(variable is null ? GDScriptWords.OnlyLocalsInline : GDScriptWords.NoValueToInline(declaration.Name));
        }
        List<GDScriptIdentifier> uses = [.. GDScriptNodes.Below(body).OfType<GDScriptIdentifier>().Where(i => i != own && analysis.DeclarationOf(i) is { } d && d.Script == declaration.Script && d.Start == declaration.Start)
            .OrderBy(i => i.Start)];
        foreach (GDScriptIdentifier use in uses)
        {
            if (parents.GetValueOrDefault(use) is GDScriptAssignment assignment && assignment.Assignee == use)
            {
                return GDScriptRefactored.No(GDScriptWords.AssignedAgain(own.Name), [new GDScriptPlace(analysis.Path, located.Offset + use.Start, located.Offset + use.End, GDScriptWords.PlaceAssigned)]);
            }
        }
        // What the value reads must stand as it was until the last use.
        GDScriptEffects effects = analysis.Effects;
        GDScriptEffect effect = effects.Of(value);
        bool calls = effect == GDScriptEffect.Acts;
        bool steady = effect == GDScriptEffect.None;
        HashSet<(string?, int)> read = [.. GDScriptNodes.Below(value).OfType<GDScriptIdentifier>().Select(analysis.DeclarationOf).OfType<GDScriptDeclaration>().Select(d => (d.Script, d.Start))];
        int last = uses.Count > 0 ? uses[^1].End : variable.End;
        foreach (GDScriptAssignment assignment in GDScriptNodes.Below(body).OfType<GDScriptAssignment>().Where(a => a.Start > variable.End && a.End < last).OrderBy(a => a.Start))
        {
            GDScriptExpression? written = assignment.Assignee;
            while (written is GDScriptSubscript { Base: { } inside })
            {
                written = inside;
            }
            GDScriptPlace place = new(analysis.Path, located.Offset + assignment.Start, located.Offset + assignment.End, GDScriptWords.PlaceAssigned);
            if (written is GDScriptIdentifier target && analysis.DeclarationOf(target) is { } changed && read.Contains((changed.Script, changed.Start)))
            {
                return GDScriptRefactored.No(written == assignment.Assignee ? GDScriptWords.AssignedBeforeUse(changed.Name) : GDScriptWords.ChangedBeforeUse(changed.Name), [place]);
            }
            // Another name may reach what it reads through an array, a dictionary or an object.
            if (!steady && assignment.Assignee is GDScriptSubscript)
            {
                return GDScriptRefactored.No(GDScriptWords.MayChangeBeforeUse, [place]);
            }
        }
        if (calls && uses.Count != 1)
        {
            return GDScriptRefactored.No(uses.Count == 0 ? GDScriptWords.NeverReadButCalls(own.Name) : GDScriptWords.CalledTimes(uses.Count));
        }
        if (uses.Count > 1 && effects.Makes(value))
        {
            return GDScriptRefactored.No(GDScriptWords.NewEachRead(uses.Count));
        }
        // A value read anew may give another answer: each time in a loop, sometimes under a branch, changed by what runs before.
        foreach (GDScriptIdentifier use in uses)
        {
            if (Unsettled(use, variable, parents) is { } why && (calls || !steady || why == GDScriptWords.ALoop))
            {
                return GDScriptRefactored.No(GDScriptWords.ReadAnew(why),
                    [new GDScriptPlace(analysis.Path, located.Offset + use.Start, located.Offset + use.End, why)]);
            }
            if (!steady && RunsBetween(effects, value, variable, use, body, parents) is { } between)
            {
                return GDScriptRefactored.No(effects.Own(between) == GDScriptEffect.Acts ? GDScriptWords.ReadAfterCall
                    : GDScriptWords.RunsAfterRead(text[(located.Offset + between.Start)..(located.Offset + between.End)]),
                    [new GDScriptPlace(analysis.Path, located.Offset + between.Start, located.Offset + between.End, GDScriptWords.PlaceCalledFirst)]);
            }
        }
        string inlined = text[(located.Offset + value.Start)..(located.Offset + value.End)];
        List<TextEdit> edits = [.. uses.Select(u => new TextEdit(located.Offset + u.Start, u.End - u.Start, Placed(inlined, u, Compound(value), parents)))];
        int start = TextNavigation.LineStart(text, located.Offset + variable.Start);
        edits.Add(new TextEdit(start, TextNavigation.NextLineStart(text, located.Offset + variable.End) - start, string.Empty));
        return GDScriptRefactored.Of(analysis.Path, edits);
    }

    /// <summary>Whether a node lies where it may run more than once for a run of its function: a loop's body or a while's
    /// condition, or a lambda.</summary>
    private static bool Repeats(GDScriptNode node, Dictionary<GDScriptNode, GDScriptNode?> parents)
    {
        GDScriptNode below = node;
        for (GDScriptNode? at = parents.GetValueOrDefault(node); at is not null; below = at, at = parents.GetValueOrDefault(at))
        {
            if (at is GDScriptLambda or GDScriptWhile || at is GDScriptFor { Loop: { } loop } && loop == below)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Introduce Parameter: the expression selected made a parameter of its function with it as its default, after
    /// the others, so every call passes what it did. A default runs as the function is called, wherever the expression
    /// stood, so one that reads a local, a variable or what a call gives is refused, as is one that makes an array or
    /// object where the expression made a new one each time round. Refused too on a function whose parameters aren't the
    /// script's to change: Godot's own, and one that a script among <paramref name="scripts"/> overrides.</summary>
    public static GDScriptRefactored IntroduceParameter(GDScriptAnalysis analysis, TextRange selection, string name, IReadOnlyList<GDScriptRead>? scripts = null)
    {
        (GDScriptTree? tree, Words? why) = Named(analysis, name);
        if (tree is null)
        {
            return GDScriptRefactored.No(why ?? GDScriptWords.ScriptUnread);
        }
        string text = tree.Text;
        if (FunctionAt(tree, selection.Start) is not { Function: { Body: { } body, ParametersEnd: > 0 } function } located || function.IsLambda)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseExpressionInBody);
        }
        if (ExpressionOver(body, located.Offset, text, selection) is not { } expression)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseWholeExpression);
        }
        if (function.Rest is not null)
        {
            return GDScriptRefactored.No(GDScriptWords.TakesRestNoMore);
        }
        if (function.Identifier is { } named && GodotDeclares(analysis, named.Name))
        {
            return GDScriptRefactored.No(GodotsOwn(named.Name));
        }
        if (scripts is not null && OverridesOf(scripts, analysis.Path, tree, located) is [{ } first, ..] overrides)
        {
            return GDScriptRefactored.No(GDScriptWords.OverriddenElsewhere(Path.GetFileName(first.Script), first.What), overrides);
        }
        GDScriptEffects effects = analysis.Effects;
        foreach (GDScriptNode node in GDScriptNodes.Below(expression))
        {
            if (node is GDScriptAwait or GDScriptSelf or GDScriptGetNode or GDScriptLambda || node is GDScriptCall call && effects.Own(call) != GDScriptEffect.None)
            {
                return GDScriptRefactored.No(GDScriptWords.ReadAsCalled);
            }
            if (node is GDScriptIdentifier identifier && analysis.DeclarationOf(identifier) is { } read && read.Script == analysis.Path
                && GDScriptNodes.Below(tree.Members.First(m => m.Offset == located.Offset).Node).OfType<GDScriptAssignable>().FirstOrDefault(a => a.Identifier is { } n && located.Offset + n.Start == read.Start) is
                    GDScriptVariable or GDScriptParameter)
            {
                return GDScriptRefactored.No(GDScriptWords.DefaultCannotRead(identifier.Name));
            }
        }
        if (effects.InOrder(expression).FirstOrDefault(n => effects.Own(n) != GDScriptEffect.None) is { } changing)
        {
            return GDScriptRefactored.No(GDScriptWords.DefaultReadsChanging(text[(located.Offset + changing.Start)..(located.Offset + changing.End)]));
        }
        Dictionary<GDScriptNode, GDScriptNode?> parents = Parents(body);
        if (effects.Makes(expression) && Repeats(expression, parents))
        {
            return GDScriptRefactored.No(GDScriptWords.NewEachTimeRound);
        }
        // Every block of the function has the parameter around it, and Godot refuses a local of its name in any of them.
        if (GDScriptNodes.Below(body).OfType<GDScriptSuite>().Any(block => block.Locals?.ContainsKey(name) == true))
        {
            return GDScriptRefactored.No(GDScriptWords.ParameterOrLocalAlready(name));
        }
        if (GDScriptNodes.Below(body).OfType<GDScriptIdentifier>().FirstOrDefault(i => i.Name == name && ReadsAsAName(i, parents)) is { } shadowed)
        {
            return GDScriptRefactored.No(GDScriptWords.ReadWouldReadParameter(name),
                [new GDScriptPlace(analysis.Path, located.Offset + shadowed.Start, located.Offset + shadowed.End, GDScriptWords.PlaceReadsIt)]);
        }
        GDScriptType type = analysis.TypeOf(expression);
        string written = text[(located.Offset + expression.Start)..(located.Offset + expression.End)];
        string parameter = $"{name} {(type.IsVariant || type.IsVoid ? "=" : ":=")} {written}";
        int insertAt = located.Offset + function.ParametersEnd - 1;
        string inserted = function.Parameters.Count == 0 ? parameter : $", {parameter}";
        return GDScriptRefactored.Of(analysis.Path,
        [
            new TextEdit(insertAt, 0, inserted),
            new TextEdit(located.Offset + expression.Start, expression.End - expression.Start, name),
        ]);
    }

    /// <summary>Whether Godot itself calls a function of a name, with only the arguments it declares: a constructor's are its
    /// caller's to pass.</summary>
    private static bool GodotDeclares(GDScriptAnalysis analysis, string name) => name != "_init" && (Virtuals.Contains(name) || EngineDeclaring(analysis, name) is (_, true));

    private static Words GodotsOwn(string name) => GDScriptWords.GodotsOwnAsDeclared(name);

    /// <summary>Where other scripts override a function of a script's own class, each place's <see cref="GDScriptPlace.What"/>
    /// its name; none for an inner class's.</summary>
    private static IReadOnlyList<GDScriptPlace> OverridesOf(IReadOnlyList<GDScriptRead> scripts, string script, GDScriptTree tree, Located located)
    {
        if (located.Function.Identifier is not { } name || !tree.Members.Any(m => m.Node == located.Function) || scripts.All(s => s.Script != script))
        {
            return [];
        }
        return [.. FamilyOf(scripts, new GDScriptTarget(script, located.Function, located.Offset, name)).Where(f => f.Script != script && Extends(scripts, scripts.First(s => s.Script == f.Script), script))
            .Select(f => new GDScriptPlace(f.Script, f.Start, f.Start + f.Named.Length, Words.Verbatim(f.Named)))];
    }

    /// <summary>Extract Function: the whole statements selected moved into a new function after theirs, called where they
    /// were with the locals they read before them as arguments, the one local they set that is read after them returned
    /// and assigned; refused where they return, leave a loop around them, call <c>super()</c>, or set more than one.</summary>
    public static GDScriptRefactored ExtractFunction(GDScriptAnalysis analysis, TextRange selection, string name)
    {
        (GDScriptTree? tree, Words? why) = Named(analysis, name);
        if (tree is null)
        {
            return GDScriptRefactored.No(why ?? GDScriptWords.ScriptUnread);
        }
        string text = tree.Text;
        if (FunctionAt(tree, selection.Start) is not { Function: { Body: { } body } function } located || function.IsLambda)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseStatementsInBody);
        }
        if (tree.Declares(name))
        {
            return GDScriptRefactored.No(GDScriptWords.MemberAlready(name));
        }
        int offset = located.Offset;
        TextRange selected = TextRange.Trimmed(text, selection);
        int from = selected.Start;
        int to = selected.End;
        Dictionary<GDScriptNode, GDScriptNode?> parents = Parents(body);
        GDScriptSuite? suite = GDScriptNodes.Below(body).OfType<GDScriptSuite>()
            .Where(s => s.Statements.Any(st => offset + st.Start >= from && offset + st.End <= to))
            .OrderBy(s => s.End - s.Start).FirstOrDefault();
        if (suite is null)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseWholeStatements);
        }
        List<GDScriptNode> chosen = [.. suite.Statements.Where(st => offset + st.Start < to && offset + st.End > from)];
        if (chosen.Count == 0 || offset + chosen[0].Start < from || offset + chosen[^1].End > to)
        {
            return GDScriptRefactored.No(GDScriptWords.ChooseWholeStatements);
        }
        int firstStart = offset + chosen[0].Start;
        int lastEnd = offset + chosen[^1].End;
        foreach (GDScriptNode node in chosen.SelectMany(GDScriptNodes.Below))
        {
            switch (node)
            {
                case GDScriptReturn:
                    return GDScriptRefactored.No(GDScriptWords.StatementsReturn, [new GDScriptPlace(analysis.Path, offset + node.Start, offset + node.End, GDScriptWords.PlaceReturn)]);
                case GDScriptBreak or GDScriptContinue when !InsideLoop(node, chosen, parents):
                    return GDScriptRefactored.No(GDScriptWords.StatementsLeaveLoop, [new GDScriptPlace(analysis.Path, offset + node.Start, offset + node.End, GDScriptWords.PlaceLoop)]);
                case GDScriptCall { IsSuper: true, Callee: null }:
                    return GDScriptRefactored.No(GDScriptWords.StatementsCallSuper);
            }
        }
        // The locals and parameters declared before the statements that they read, in order of first reading.
        List<(string Name, GDScriptDeclaration Declaration)> inputs = [];
        HashSet<int> inside = [];
        foreach (GDScriptNode node in chosen.SelectMany(GDScriptNodes.Below))
        {
            if (node is GDScriptAssignable { Identifier: { } declaring })
            {
                inside.Add(offset + declaring.Start);
            }
            if (node is GDScriptFor { Variable: { } iterator })
            {
                inside.Add(offset + iterator.Start);
            }
        }
        List<GDScriptIdentifier> reads = [.. chosen.SelectMany(GDScriptNodes.Below).OfType<GDScriptIdentifier>().OrderBy(i => i.Start)];
        HashSet<int> locals = [.. GDScriptNodes.Below(function).OfType<GDScriptAssignable>().Where(a => a is GDScriptVariable or GDScriptConstant or GDScriptParameter).Select(a => a.Identifier is { } n ? offset + n.Start : -1),
            .. GDScriptNodes.Below(function).OfType<GDScriptFor>().Select(f => f.Variable is { } v ? offset + v.Start : -1),
            .. GDScriptNodes.Below(function).OfType<GDScriptPattern>().Select(p => p.Bind is { } b ? offset + b.Start : -1)];
        locals.Remove(-1);
        foreach (GDScriptIdentifier read in reads)
        {
            if (analysis.DeclarationOf(read) is { } declared && declared.Script == analysis.Path && locals.Contains(declared.Start) && !inside.Contains(declared.Start)
                && declared.Start < firstStart && !inputs.Any(i => i.Declaration.Start == declared.Start))
            {
                inputs.Add((declared.Name, declared));
            }
        }
        // What they set that is read after them: a local of their own, or one from before they assign.
        List<GDScriptDeclaration> outputs = [];
        foreach (GDScriptIdentifier later in GDScriptNodes.Below(body).OfType<GDScriptIdentifier>().Where(i => offset + i.Start > lastEnd))
        {
            if (analysis.DeclarationOf(later) is not { } declared || declared.Script != analysis.Path || !locals.Contains(declared.Start) || outputs.Any(o => o.Start == declared.Start))
            {
                continue;
            }
            bool assignedInside = reads.Any(r => parents.GetValueOrDefault(r) is GDScriptAssignment a && a.Assignee == r && analysis.DeclarationOf(r)?.Start == declared.Start);
            if (inside.Contains(declared.Start) || assignedInside)
            {
                outputs.Add(declared);
            }
        }
        if (outputs.Count > 1)
        {
            return GDScriptRefactored.No(GDScriptWords.StatementsSetMany(Plural.Listed([.. outputs.Select(o => GDScriptWords.Quoted(o.Name))])));
        }
        bool awaits = chosen.SelectMany(GDScriptNodes.Below).Any(n => n is GDScriptAwait);
        string unit = Unit(tree);
        int lineFrom = TextNavigation.LineStart(text, firstStart);
        int lineTo = TextNavigation.NextLineStart(text, lastEnd);
        string indent = IndentOf(text, lineFrom);
        string functionIndent = IndentOf(text, TextNavigation.LineStart(text, offset + function.Start));
        StringBuilder made = new();
        HashSet<int> inStrings = [.. chosen.SelectMany(c => StringLines(c, offset, text))];
        foreach (string line in Reindented(text[lineFrom..lineTo].TrimEnd('\n'), lineFrom, inStrings,
            line => functionIndent + unit + (line.StartsWith(indent, StringComparison.Ordinal) ? line[indent.Length..] : line.TrimStart())))
        {
            made.Append(line).Append('\n');
        }
        GDScriptDeclaration? output = outputs.Count == 1 ? outputs[0] : null;
        if (output is not null)
        {
            made.Append(functionIndent).Append(unit).Append("return ").Append(output.Name).Append('\n');
        }
        string Typed(GDScriptType type) => type.Hard && !type.IsVariant && !type.IsVoid ? $": {type}" : string.Empty;
        string parameters = string.Join(", ", inputs.Select(i => $"{i.Name}{Typed(i.Declaration.Type)}"));
        // The type it returns as the analyzer reads the local's, written or inferred from its value.
        string returns = output is null ? " -> void" : !output.Type.IsVariant && !output.Type.IsVoid ? $" -> {output.Type with { Hard = true }}" : string.Empty;
        string header = $"{functionIndent}{(function.IsStatic ? "static " : string.Empty)}func {name}({parameters}){returns}:\n";
        string call = $"{(awaits ? "await " : string.Empty)}{name}({string.Join(", ", inputs.Select(i => i.Name))})";
        string callLine = output is null ? call : inside.Contains(output.Start) ? $"var {output.Name} = {call}" : $"{output.Name} = {call}";
        int functionEnd = TextNavigation.NextLineStart(text, offset + function.End);
        string gap = functionIndent.Length > 0 ? "\n" : "\n\n";
        string after = functionEnd < text.Length || text.EndsWith('\n') ? string.Empty : "\n";
        return GDScriptRefactored.Of(analysis.Path,
        [
            new TextEdit(lineFrom, lineTo - lineFrom, $"{indent}{callLine}\n"),
            new TextEdit(functionEnd, 0, $"{after}{gap}{header}{made}"),
        ]);
    }

    /// <summary>Whether a break or continue's loop lies inside the statements chosen.</summary>
    private static bool InsideLoop(GDScriptNode node, List<GDScriptNode> chosen, Dictionary<GDScriptNode, GDScriptNode?> parents)
    {
        for (GDScriptNode? at = parents.GetValueOrDefault(node); at is not null; at = parents.GetValueOrDefault(at))
        {
            if (at is GDScriptFor or GDScriptWhile)
            {
                return chosen.Any(c => GDScriptNodes.Below(c).Contains(at));
            }
        }
        return false;
    }
}
