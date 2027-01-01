using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace.WinForms;

namespace Passenger.Languages.WinForms;

/// <summary>Windows Forms designer code in Visual Basic, read into the same statements C#'s is (<see cref="DesignerCode"/>): types by
/// C#'s keywords, <c>Me</c> as <c>this</c>, a text joined of parts whole. Names are read whatever their letters' case, said as the
/// class declares them. What a method of the class handles stands in its own file, by its Handles.</summary>
public static class BasicDesignerCode
{
    private const string Initializes = "InitializeComponent";

    private static CompilationUnitSyntax Root(string text) => DeepText.Read(text.Length, () => (CompilationUnitSyntax)VisualBasicSyntaxTree.ParseText(text).GetRoot());

    /// <inheritdoc cref="DesignerLanguage.Texts"/>
    public static IReadOnlyList<(int Start, int End)> Texts(string statements)
    {
        const string Before = "Class C\nSub M()\n", After = "\nEnd Sub\nEnd Class\n";
        return LinesOfCode.Across(Root(Before + statements + After), Before.Length);
    }

    private static bool Same(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc cref="DesignerCode.Read"/>
    public static DesignerSource? Read(string text, string fullName)
    {
        foreach (ClassBlockSyntax type in Classes(Root(text), fullName))
        {
            if (Initializer(type) is not { } method)
            {
                continue;
            }
            List<(FieldDeclarationSyntax Field, VariableDeclaratorSyntax Declarator, ModifiedIdentifierSyntax Name)> declared =
                [.. type.Members.OfType<FieldDeclarationSyntax>().SelectMany(f => f.Declarators.SelectMany(d => d.Names.Select(n => (f, d, n))))];
            List<DesignerField> fields = [.. declared.Select(d => new DesignerField(d.Name.Identifier.ValueText, TypeOf(d.Declarator))
            {
                Modifiers = Access(d.Field.Modifiers), Mute = !d.Field.Modifiers.Any(SyntaxKind.WithEventsKeyword),
            })];
            Reader reader = new(fields.Select(f => f.Name), method.Statements);
            List<DesignerStatement> read = [];
            string? section = null;
            foreach (StatementSyntax statement in method.Statements)
            {
                section = SectionAbove(statement) ?? section;
                read.Add(reader.Statement(statement) with { Section = section });
            }
            int qualified = method.Statements.Count(s => s is AssignmentStatementSyntax { Left: var left } && Leftmost(left) is MeExpressionSyntax);
            return new DesignerSource(NamespaceOf(type), ImportsOf(type), fields, method.SubOrFunctionStatement.Identifier.SpanStart, read)
            {
                IsBasic = true,
                Layout = new DesignerLayout(
                    [.. method.Statements.Select(s => (s.SpanStart, s.Span.End))],
                    [.. declared.Select(d => (d.Field.SpanStart, d.Field.Span.End, d.Field.Declarators is [{ Names.Count: 1 }], d.Name.Identifier.SpanStart))],
                    method.SubOrFunctionStatement.Span.End, method.EndSubOrFunctionStatement.SpanStart, type.EndClassStatement.SpanStart,
                    qualified * 2 > read.Count(s => s.Act is DesignerAct.Create or DesignerAct.Assign)),
            };
        }
        return null;
    }

    private static MethodBlockSyntax? Initializer(ClassBlockSyntax type) => type.Members.OfType<MethodBlockSyntax>()
        .FirstOrDefault(m => Same(m.SubOrFunctionStatement.Identifier.ValueText, Initializes) && m.SubOrFunctionStatement.ParameterList is null or { Parameters.Count: 0 });

    /// <inheritdoc cref="DesignerCode.Designed"/>
    public static IReadOnlyList<string> Designed(string text) => [.. Classes(Root(text)).Where(t => Initializer(t) is not null).Select(FullName)];

    /// <inheritdoc cref="DesignerCode.Declares"/>
    public static bool Declares(string text, string fullName) => Classes(Root(text), fullName).Any();

    /// <inheritdoc cref="DesignerCode.NameOf"/>
    public static int? NameOf(string text, string fullName) => Classes(Root(text), fullName).FirstOrDefault()?.ClassStatement.Identifier.SpanStart;

    /// <inheritdoc cref="DesignerCode.MethodOf"/>
    public static (int Named, int Body)? MethodOf(string text, string fullName, string method) => Method(text, fullName, method) is { } found
        ? (found.SubOrFunctionStatement.Identifier.SpanStart, found.SubOrFunctionStatement.Span.End) : null;

    private static MethodBlockSyntax? Method(string text, string fullName, string method) =>
        Classes(Root(text), fullName).SelectMany(t => t.Members.OfType<MethodBlockSyntax>()).FirstOrDefault(m => Same(m.SubOrFunctionStatement.Identifier.ValueText, method));

    /// <inheritdoc cref="DesignerCode.Handling"/>
    public static IReadOnlyList<string> Handling(string text, string fullName, string returns, string parameters)
    {
        string[] given = [.. parameters.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(p => Short(p[..Math.Max(0, p.LastIndexOf(' '))]))];
        return [.. Classes(Root(text), fullName).SelectMany(t => t.Members.OfType<MethodBlockSyntax>()).Select(m => m.SubOrFunctionStatement)
            .Where(m => m.TypeParameterList is null && (m.DeclarationKeyword.IsKind(SyntaxKind.SubKeyword) ? returns == "void" : m.AsClause is { } gives && Short(Written(gives.Type)) == Short(returns))
                && (m.ParameterList?.Parameters.Count ?? 0) == given.Length
                && (m.ParameterList?.Parameters ?? []).Select((p, i) => DesignerCode.Takes(Short(p.AsClause is { } typed ? Written(typed.Type) : "object"), given[i])).All(fits => fits))
            .Select(m => m.Identifier.ValueText).Distinct(StringComparer.OrdinalIgnoreCase)];

        static string Short(string type) => type.TrimEnd('?') is var bare && bare.Contains('<') ? bare : bare[(bare.LastIndexOf('.') + 1)..];
    }

    /// <inheritdoc cref="DesignerCode.ClassEnd"/>
    public static (int Brace, string Indent)? ClassEnd(string text, string fullName)
    {
        if (Classes(Root(text), fullName).LastOrDefault() is not { EndClassStatement: { IsMissing: false } end } type)
        {
            return null;
        }
        return (end.SpanStart, type.Members.FirstOrDefault() is { } first ? TextNavigation.IndentOf(text, first.SpanStart) : TextNavigation.IndentOf(text, end.SpanStart) + "    ");
    }

    /// <inheritdoc cref="DesignerCode.NamesOf"/>
    public static IReadOnlyList<string> NamesOf(string text, string fullName) =>
        [.. Classes(Root(text), fullName).SelectMany(type => type.Members).SelectMany(member => member switch
        {
            FieldDeclarationSyntax fields => fields.Declarators.SelectMany(d => d.Names).Select(n => n.Identifier.ValueText),
            MethodBlockSyntax method when Same(method.SubOrFunctionStatement.Identifier.ValueText, Initializes) =>
                method.DescendantNodes().OfType<ModifiedIdentifierSyntax>().Select(n => n.Identifier.ValueText).Append(Initializes),
            MethodBlockSyntax method => [method.SubOrFunctionStatement.Identifier.ValueText],
            PropertyBlockSyntax property => [property.PropertyStatement.Identifier.ValueText],
            PropertyStatementSyntax property => [property.Identifier.ValueText],
            EventStatementSyntax raised => [raised.Identifier.ValueText],
            EventBlockSyntax raised => [raised.EventStatement.Identifier.ValueText],
            TypeBlockSyntax nested => [nested.BlockStatement.Identifier.ValueText],
            EnumBlockSyntax nested => [nested.EnumStatement.Identifier.ValueText],
            DelegateStatementSyntax handler => [handler.Identifier.ValueText],
            _ => Enumerable.Empty<string>(),
        }).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <inheritdoc cref="DesignerCode.BaseOf"/>
    public static (string Base, IReadOnlyList<string> Usings)? BaseOf(string text, string fullName) =>
        Classes(Root(text), fullName).FirstOrDefault(t => t.Inherits.Any()) is { } declared && declared.Inherits[0].Types.FirstOrDefault() is { } based
            ? (Written(based), ImportsOf(declared)) : null;

    /// <summary>The events the class's methods in a file say they handle, each of a component (its field's path, the form's own empty).</summary>
    public static IReadOnlyList<FormHandled> Handled(string text, string fullName) =>
        [.. Classes(Root(text), fullName).SelectMany(t => t.Members.OfType<MethodBlockSyntax>()).Select(m => m.SubOrFunctionStatement)
            .SelectMany(m => (m.HandlesClause?.Events ?? default).Select(e => new FormHandled(Of(e.EventContainer), e.EventMember.Identifier.ValueText, m.Identifier.ValueText)))];

    private static string Of(EventContainerSyntax container) => container switch
    {
        WithEventsEventContainerSyntax component => component.Identifier.ValueText,
        WithEventsPropertyEventContainerSyntax part => $"{part.WithEventsContainer.Identifier.ValueText}.{part.Property.Identifier.ValueText}",
        _ => string.Empty,
    };

    /// <summary>A file's edits for the events its class's methods are to handle: what is <paramref name="gone"/> taken out of whatever
    /// Handles names it, what is <paramref name="come"/> added to its method's, or a method of <paramref name="declaration"/> made for
    /// it at the class's end where the file has none.</summary>
    public static IReadOnlyList<TextEdit> Handle(string text, string fullName, IReadOnlyList<FormHandled> gone, IReadOnlyList<FormHandled> come, string? declaration)
    {
        List<TextEdit> edits = [];
        List<FormHandled> placed = [];
        foreach (MethodStatementSyntax method in Classes(Root(text), fullName).SelectMany(t => t.Members.OfType<MethodBlockSyntax>()).Select(m => m.SubOrFunctionStatement))
        {
            string name = method.Identifier.ValueText;
            List<string> held = [.. (method.HandlesClause?.Events ?? default).Select(e => e.ToString().Trim())];
            List<string> kept = [.. (method.HandlesClause?.Events ?? default).Where(e => !gone.Any(g => Same(g.Component, Of(e.EventContainer)) && Same(g.Event, e.EventMember.Identifier.ValueText) && Same(g.Method, name))).Select(e => e.ToString().Trim())];
            List<FormHandled> own = [.. come.Where(c => Same(c.Method, name) && !placed.Contains(c))];
            placed.AddRange(own);
            kept.AddRange(own.Select(Event).Where(e => !kept.Contains(e, StringComparer.OrdinalIgnoreCase)));
            if (kept.SequenceEqual(held))
            {
                continue;
            }
            int start = method.HandlesClause?.SpanStart ?? method.Span.End;
            int end = method.HandlesClause?.Span.End ?? start;
            string written = kept.Count == 0 ? string.Empty : $"Handles {string.Join(", ", kept)}";
            // The space before it goes and comes with it.
            int before = start - text[..start].Length + text[..start].TrimEnd(' ').Length;
            edits.Add(new TextEdit(before, end - before, written.Length == 0 ? string.Empty : " " + written));
        }
        List<FormHandled> unmade = [.. come.Except(placed)];
        if (unmade.Count > 0 && declaration is not null && DesignerWriter.Handler(text, fullName, $"{declaration} Handles {string.Join(", ", unmade.Select(Event))}", DesignerLanguage.VisualBasic) is { } made)
        {
            edits.Add(made);
        }
        return [.. edits.OrderBy(e => e.Start)];
    }

    /// <summary>An event as a Handles names it.</summary>
    private static string Event(FormHandled handled) => $"{(handled.Component.Length == 0 ? "MyBase" : handled.Component)}.{handled.Event}";

    /// <summary>A method that handles an event of a return type and parameters, as the designer lists them for C# (<c>object? sender, EventArgs e</c>).</summary>
    public static string Declaration(string returns, string method, string parameters)
    {
        FormCode code = FormCode.Of(basic: true, qualified: false, new HashSet<string>());
        string Typed(string type) => code.Value(new DesignerValue(DesignerValueKinds.TypeOf) { Type = type.TrimEnd('?') })["GetType(".Length..^1];
        string taken = string.Join(", ", parameters.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(p => p.LastIndexOf(' ') is var space and > 0 ? $"{p[(space + 1)..]} As {Typed(p[..space])}" : p));
        return returns == "void" ? $"Private Sub {method}({taken})" : $"Private Function {method}({taken}) As {Typed(returns)}";
    }

    /// <summary>The classes a file declares, or a part of one, for whether the Toolbox would offer them (<see cref="DeclaredComponents"/>).</summary>
    public static IReadOnlyList<DeclaredClass> Components(string text)
    {
        List<DeclaredClass> found = [];
        foreach (ClassBlockSyntax type in Root(text).DescendantNodes(n => n is CompilationUnitSyntax or NamespaceBlockSyntax).OfType<ClassBlockSyntax>())
        {
            List<SubNewStatementSyntax> constructors = [.. type.Members.OfType<ConstructorBlockSyntax>().Select(c => c.SubNewStatement).Where(c => !c.Modifiers.Any(SyntaxKind.SharedKeyword))];
            found.Add(new DeclaredClass(FullName(type), [.. type.Inherits.SelectMany(i => i.Types).Select(Written).Select(Short)],
                type.ClassStatement.Modifiers.Any(SyntaxKind.MustInheritKeyword) || type.ClassStatement.TypeParameterList is not null
                    || type.ClassStatement.AttributeLists.SelectMany(l => l.Attributes).Any(a => DeclaredComponents.Hides(Short(Written(a.Name)))
                        && a.ArgumentList?.Arguments is [SimpleArgumentSyntax { Expression: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.FalseLiteralExpression } }]),
                constructors.Any(c => c.ParameterList is null or { Parameters.Count: 0 } && (c.Modifiers.Count == 0 || c.Modifiers.Any(SyntaxKind.PublicKeyword))), constructors.Count > 0));
        }
        return found;

        static string Short(string type) => type[(type.LastIndexOf('.') + 1)..];
    }

    private static IEnumerable<ClassBlockSyntax> Classes(CompilationUnitSyntax root) =>
        root.DescendantNodes(n => n is CompilationUnitSyntax or NamespaceBlockSyntax or ClassBlockSyntax).OfType<ClassBlockSyntax>();

    private static IEnumerable<ClassBlockSyntax> Classes(CompilationUnitSyntax root, string fullName) => Classes(root).Where(t => Same(FullName(t), fullName));

    /// <summary>A class's full name in its file, its project's root namespace left out.</summary>
    private static string FullName(ClassBlockSyntax type)
    {
        string name = type.ClassStatement.Identifier.ValueText;
        for (SyntaxNode? at = type.Parent; at is not null; at = at.Parent)
        {
            name = at switch
            {
                ClassBlockSyntax holder => $"{holder.ClassStatement.Identifier.ValueText}+{name}",
                NamespaceBlockSyntax space => $"{Plain(space.NamespaceStatement.Name.ToString())}.{name}",
                _ => name,
            };
        }
        return name;
    }

    private static string? NamespaceOf(ClassBlockSyntax type)
    {
        List<string> names = [.. type.Ancestors().OfType<NamespaceBlockSyntax>().Select(n => Plain(n.NamespaceStatement.Name.ToString())).Reverse()];
        return names.Count == 0 ? null : string.Join('.', names);
    }

    private static IReadOnlyList<string> ImportsOf(ClassBlockSyntax type) => [.. ((CompilationUnitSyntax)type.SyntaxTree.GetRoot()).Imports
        .SelectMany(i => i.ImportsClauses).OfType<SimpleImportsClauseSyntax>().Where(i => i.Alias is null).Select(i => Plain(i.Name.ToString()))];

    private static string Access(SyntaxTokenList modifiers)
    {
        bool Has(SyntaxKind kind) => modifiers.Any(kind);
        return Has(SyntaxKind.PublicKeyword) ? "public" : Has(SyntaxKind.ProtectedKeyword) ? Has(SyntaxKind.FriendKeyword) ? "protected internal" : "protected" : Has(SyntaxKind.FriendKeyword) ? "internal" : "private";
    }

    /// <summary>The component a section comment just above a statement names (<see cref="DesignerCode"/>).</summary>
    private static string? SectionAbove(StatementSyntax statement)
    {
        List<string> comments = [.. statement.GetLeadingTrivia().Where(t => t.IsKind(SyntaxKind.CommentTrivia)).Select(t => t.ToString()[1..].Trim())];
        return comments is [.., "", { Length: > 0 } name, ""] ? name : null;
    }

    private static string TypeOf(VariableDeclaratorSyntax declared) => declared.AsClause switch
    {
        SimpleAsClauseSyntax typed => Written(typed.Type),
        AsNewClauseSyntax { NewExpression: ObjectCreationExpressionSyntax made } => Written(made.Type),
        _ => "object",
    };

    /// <summary>A type as C# writes it: its keyword, an array's brackets, its names with <c>Global.</c> left out.</summary>
    private static string Written(TypeSyntax type) => type switch
    {
        PredefinedTypeSyntax word => VisualBasicNames.KeywordOf(word.Keyword.ValueText) ?? (word.Keyword.IsKind(SyntaxKind.DateKeyword) ? "System.DateTime" : word.ToString()),
        ArrayTypeSyntax array => Written(array.ElementType) + "[]",
        NullableTypeSyntax nullable => Written(nullable.ElementType) + "?",
        // The namespace a file names after the System all of a project's files are read in.
        QualifiedNameSyntax qualified => Written(qualified.Left) is { Length: > 0 } left ? $"{(left == "ComponentModel" ? "System." : string.Empty)}{left}.{Written(qualified.Right)}" : Written(qualified.Right),
        GlobalNameSyntax => string.Empty,
        GenericNameSyntax generic => $"{generic.Identifier.ValueText}<{string.Join(", ", generic.TypeArgumentList.Arguments.Select(Written))}>",
        SimpleNameSyntax simple => VisualBasicNames.KeywordOf(simple.Identifier.ValueText) ?? simple.Identifier.ValueText,
        _ => Plain(type.ToString()),
    };

    private static string Plain(string written) => written.StartsWith("Global.", StringComparison.OrdinalIgnoreCase) ? written["Global.".Length..] : written;

    private static ExpressionSyntax Leftmost(ExpressionSyntax expression)
    {
        ExpressionSyntax at = expression;
        while (at is MemberAccessExpressionSyntax { Expression: { } inner })
        {
            at = inner;
        }
        return at;
    }

    /// <summary>One InitializeComponent's statements read, its class's fields and its locals named as they are declared.</summary>
    private sealed class Reader
    {
        private readonly HashSet<string> fields;
        private readonly Dictionary<string, string> named = new(StringComparer.OrdinalIgnoreCase);

        public Reader(IEnumerable<string> declared, SyntaxList<StatementSyntax> statements)
        {
            fields = [.. declared];
            foreach (string name in fields.Concat(statements.OfType<LocalDeclarationStatementSyntax>().SelectMany(l => l.Declarators).SelectMany(d => d.Names).Select(n => n.Identifier.ValueText)))
            {
                named.TryAdd(name, name);
            }
        }

        public DesignerStatement Statement(StatementSyntax statement)
        {
            switch (statement)
            {
                case AssignmentStatementSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentStatement } assigned when Path(assigned.Left) is { } set:
                    return (set is [var made] && fields.Contains(made) ? new DesignerStatement(DesignerAct.Create, made, null, Start(assigned.Left))
                        : Of(DesignerAct.Assign, set, Start(assigned.Left))) with { Value = Value(assigned.Right) };
                case AddRemoveHandlerStatementSyntax { RawKind: (int)SyntaxKind.AddHandlerStatement } hooked when Path(hooked.EventExpression) is { } raised:
                    return Of(DesignerAct.Hook, raised, Start(hooked.EventExpression)) with
                    {
                        Value = hooked.DelegateExpression is UnaryExpressionSyntax { RawKind: (int)SyntaxKind.AddressOfExpression, Operand: var handler } ? Value(handler) : Value(hooked.DelegateExpression),
                    };
                case ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: { } on, Name: var name } } invoked }
                    when Inside(on) is CastExpressionSyntax { Type: var via, Expression: var cast } && Path(Inside(cast)) is { } target:
                    return Of(DesignerAct.Call, [.. target, name.Identifier.ValueText], Start(Inside(cast))) with { Arguments = Values(invoked.ArgumentList), Via = Written(via) };
                case ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: { } called } invoked } when Path(called) is { } method:
                    return Of(DesignerAct.Call, method, Start(called)) with { Arguments = Values(invoked.ArgumentList) };
                case ExpressionStatementSyntax { Expression: MemberAccessExpressionSyntax called } when Path(called) is { } method:
                    return Of(DesignerAct.Call, method, Start(called)) with { Arguments = [] };
                case LocalDeclarationStatementSyntax { Declarators: [{ Names: [var local] } declared] }:
                    DesignerValue given = declared switch
                    {
                        { Initializer.Value: { } value } => Value(value),
                        { AsClause: AsNewClauseSyntax { NewExpression: var making } } => Value(making),
                        _ => new DesignerValue(DesignerValueKinds.Declared),
                    };
                    return new DesignerStatement(DesignerAct.Other, local.Identifier.ValueText, null, statement.SpanStart)
                    {
                        Value = given is { Kind: DesignerValueKinds.New or DesignerValueKinds.Declared, Type: null } ? given with { Type = TypeOf(declared) } : given,
                    };
            }
            return new DesignerStatement(DesignerAct.Other, string.Empty, null, statement.SpanStart)
            {
                Value = Unread(statement) with
                {
                    Name = statement switch
                    {
                        AssignmentStatementSyntax { Left: var left } => ActsOn(left),
                        ExpressionStatementSyntax { Expression: var acting } => ActsOn(acting),
                        _ => null,
                    },
                },
            };
        }

        /// <summary>A name of the class's or a local as it is declared, whatever its letters' case here.</summary>
        private string Own(string name) => named.GetValueOrDefault(name, name);

        private DesignerStatement Of(DesignerAct act, IReadOnlyList<string> path, int at) => fields.Contains(path[0]) && path.Count > 1
            ? new DesignerStatement(act, path[0], string.Join('.', path.Skip(1)), at) : new DesignerStatement(act, string.Empty, string.Join('.', path), at);

        /// <summary>The names a target reads, outermost first, a leading <c>Me.</c> left out; null for no chain of names.</summary>
        private List<string>? Path(ExpressionSyntax target)
        {
            List<string> names = [];
            ExpressionSyntax? at = target;
            while (at is MemberAccessExpressionSyntax { Expression: { } inner } access)
            {
                names.Insert(0, access.Name.Identifier.ValueText);
                at = inner;
            }
            if (at is IdentifierNameSyntax first)
            {
                names.Insert(0, first.Identifier.ValueText);
            }
            else if (at is not (MeExpressionSyntax or MyBaseExpressionSyntax) || names.Count == 0)
            {
                return null;
            }
            names[0] = Own(names[0]);
            return names;
        }

        private string? ActsOn(ExpressionSyntax expression) => Inside(expression) switch
        {
            InvocationExpressionSyntax { Expression: { } called } => ActsOn(called),
            CastExpressionSyntax cast => ActsOn(cast.Expression),
            MemberAccessExpressionSyntax { Expression: MeExpressionSyntax, Name: var name } => Own(name.Identifier.ValueText),
            MemberAccessExpressionSyntax { Expression: { } on } => ActsOn(on),
            IdentifierNameSyntax name => Own(name.Identifier.ValueText),
            _ => null,
        };

        private DesignerValue Unread(SyntaxNode code) => new(DesignerValueKinds.Unread)
        {
            Unread = [.. code.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken)).Select(t => Own(t.ValueText)).Distinct(StringComparer.Ordinal)],
        };

        private DesignerValue Value(ExpressionSyntax expression)
        {
            ExpressionSyntax at = Inside(expression);
            if (Text(at) is { } text)
            {
                return new DesignerValue(DesignerValueKinds.Literal) { Type = text.IsCharacter ? "char" : "string", Text = text.Value };
            }
            switch (at)
            {
                case LiteralExpressionSyntax literal:
                    return DesignerCode.Literal(literal.Token.Value);
                case MeExpressionSyntax:
                    return new DesignerValue(DesignerValueKinds.Name) { Name = FormModel.This };
                case IdentifierNameSyntax or MemberAccessExpressionSyntax or QualifiedNameSyntax when Dotted(at) is { } name:
                    return new DesignerValue(DesignerValueKinds.Name) { Name = name };
                case ObjectCreationExpressionSyntax { Initializer: null } made:
                    return new DesignerValue(DesignerValueKinds.New) { Type = Written(made.Type), Arguments = Values(made.ArgumentList) };
                case ArrayCreationExpressionSyntax { Initializer: var items } array when array.RankSpecifiers.Count <= 1:
                    return new DesignerValue(DesignerValueKinds.Array) { Type = Written(array.Type), Arguments = [.. items.Initializers.Select(Value)] };
                case CollectionInitializerSyntax items:
                    return new DesignerValue(DesignerValueKinds.Array) { Arguments = [.. items.Initializers.Select(Value)] };
                case InvocationExpressionSyntax { Expression: { } method } called when Dotted(method) is { } name:
                    return new DesignerValue(DesignerValueKinds.Call) { Name = name, Arguments = Values(called.ArgumentList) };
                case CastExpressionSyntax { Expression: var created } cast when Inside(created) is ObjectCreationExpressionSyntax && Value(created) is { Kind: DesignerValueKinds.New, Type: not null } made && made.Type == Written(cast.Type):
                    return made;
                case CastExpressionSyntax cast:
                    return new DesignerValue(DesignerValueKinds.Cast) { Type = Written(cast.Type), Arguments = [Value(cast.Expression)] };
                case PredefinedCastExpressionSyntax { Keyword: var word, Expression: var cast } when VisualBasicNames.KeywordOf(word.ValueText[1..] switch { "Int" => "Integer", "Lng" => "Long", "Sng" => "Single", "Dbl" => "Double", "Dec" => "Decimal", "Bool" => "Boolean", "Str" => "String", "Obj" => "Object", var other => other }) is { } type:
                    return new DesignerValue(DesignerValueKinds.Cast) { Type = type, Arguments = [Value(cast)] };
                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.OrExpression } ored:
                    return new DesignerValue(DesignerValueKinds.Or) { Arguments = [Value(ored.Left), Value(ored.Right)] };
                case UnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression, Operand: LiteralExpressionSyntax { Token.Value: long and 2147483648 } }:
                    return new DesignerValue(DesignerValueKinds.Literal) { Type = "int", Text = int.MinValue.ToString(CultureInfo.InvariantCulture) };
                case UnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression } negated:
                    return new DesignerValue(DesignerValueKinds.Negate) { Arguments = [Value(negated.Operand)] };
                case UnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryPlusExpression } plus:
                    return Value(plus.Operand);
                case GetTypeExpressionSyntax typed:
                    return new DesignerValue(DesignerValueKinds.TypeOf) { Type = Written(typed.Type) };
            }
            return Unread(at) with { Text = LinesOfCode.Of(at, at.FirstAncestorOrSelf<StatementSyntax>()) };
        }

        private IReadOnlyList<DesignerValue> Values(ArgumentListSyntax? arguments) => [.. (arguments?.Arguments ?? default).Select(a => a.GetExpression() is { } given ? Value(given) : Unread(a) with { Text = a.ToString() })];

        /// <summary>A chain of names as one dotted name, <c>Me.</c> and <c>Global.</c> left out; null for anything else.</summary>
        private string? Dotted(ExpressionSyntax expression)
        {
            List<string> names = [];
            ExpressionSyntax? at = expression;
            while (at is MemberAccessExpressionSyntax { Expression: { } inner } access)
            {
                names.Insert(0, access.Name.Identifier.ValueText);
                at = inner;
            }
            switch (at)
            {
                case MeExpressionSyntax when names.Count > 0:
                    names[0] = Own(names[0]);
                    return string.Join('.', names);
                case GlobalNameSyntax when names.Count > 0:
                    return string.Join('.', names);
                case IdentifierNameSyntax first:
                    return string.Join('.', names.Prepend(Own(first.Identifier.ValueText)));
                case PredefinedTypeSyntax word when names.Count > 0:
                    return string.Join('.', names.Prepend(VisualBasicNames.KeywordOf(word.Keyword.ValueText) ?? word.ToString()));
                default:
                    return null;
            }
        }
    }

    /// <summary>Visual Basic's names for what no line of code holds, by which a text is joined of parts.</summary>
    private static readonly Dictionary<string, string> Controls = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vbCrLf"] = "\r\n", ["CrLf"] = "\r\n", ["vbNewLine"] = "\r\n", ["NewLine"] = "\r\n", ["vbCr"] = "\r", ["Cr"] = "\r", ["vbLf"] = "\n", ["Lf"] = "\n", ["vbTab"] = "\t", ["Tab"] = "\t",
        ["vbNullChar"] = "\0", ["NullChar"] = "\0", ["Quote"] = "\"",
    };

    /// <summary>A text, whole where it is joined of parts, or a character by its number; null for any other value.</summary>
    private static (string Value, bool IsCharacter)? Text(ExpressionSyntax expression)
    {
        switch (Inside(expression))
        {
            case LiteralExpressionSyntax { Token.Value: string text }:
                return (text, false);
            case LiteralExpressionSyntax { Token.Value: char character }:
                return (character.ToString(), true);
            case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.ConcatenateExpression or (int)SyntaxKind.AddExpression } joined:
                // A long text is a sum of as many parts as it has lines, each in the next one's left.
                Stack<string> parts = new();
                ExpressionSyntax rest = joined;
                while (rest is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.ConcatenateExpression or (int)SyntaxKind.AddExpression } sum)
                {
                    if (Text(sum.Right) is not var (part, _))
                    {
                        return null;
                    }
                    parts.Push(part);
                    rest = Inside(sum.Left);
                }
                return Text(rest) is var (first, _) ? (first + string.Concat(parts), false) : null;
            case InvocationExpressionSyntax { Expression: { } called, ArgumentList.Arguments: [SimpleArgumentSyntax { Expression: LiteralExpressionSyntax { Token.Value: int number } }] }
                when number is >= 0 and <= char.MaxValue && LastName(called) is { } name && (Same(name, "ChrW") || Same(name, "Chr") && number < 128):
                return (((char)number).ToString(), true);
            case IdentifierNameSyntax { Identifier.ValueText: var named } when named.StartsWith("vb", StringComparison.OrdinalIgnoreCase) && Controls.TryGetValue(named, out string? control):
                return (control, false);
            case MemberAccessExpressionSyntax { Name.Identifier.ValueText: var member, Expression: { } from } when LastName(from) is { } holder && (Same(holder, "ControlChars") || Same(holder, "Constants"))
                && Controls.TryGetValue(member, out string? held):
                return (held, false);
            default:
                return null;
        }
    }

    private static string? LastName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => null,
    };

    private static ExpressionSyntax Inside(ExpressionSyntax expression)
    {
        ExpressionSyntax at = expression;
        while (at is ParenthesizedExpressionSyntax { Expression: var inner })
        {
            at = inner;
        }
        return at;
    }

    /// <summary>Where a statement's target starts: past a <c>Me.</c> it names.</summary>
    private static int Start(ExpressionSyntax target)
    {
        ExpressionSyntax at = target;
        while (at is MemberAccessExpressionSyntax { Expression: { } inner } access)
        {
            if (inner is MeExpressionSyntax)
            {
                return access.Name.SpanStart;
            }
            at = inner;
        }
        return at.SpanStart;
    }
}
