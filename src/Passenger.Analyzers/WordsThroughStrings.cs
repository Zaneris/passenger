using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>PSG0017: words a person reads written in the code as a string that reaches their words by way of strings: a
/// literal or interpolation with a sentence in it kept in a string-typed member, variable, parameter, return or tuple element
/// whose value, however many such steps on, is made Words or given to a control's words, where PSG0012 sees only the
/// string itself. Followed through the compilation by assignment, initializer, argument, return, out parameter, a positional
/// record's property and a pattern's or deconstruction's variable, never into another assembly, through an exception's
/// message or into a delegate, nor into a place marked [VerbatimWords], whose words are another program's own, said as
/// written. Text with no space (a name, a path, an identifier) is not words here. Off until .editorconfig turns it on, as
/// PSG0012 is.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class WordsThroughStrings : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.WordsThroughString];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Passenger.Core.Words") is not { } words)
            {
                return;
            }
            Flow flow = new(start.Compilation, words, start.Compilation.GetTypeByMetadataName("Avalonia.AvaloniaObject"));
            start.RegisterOperationAction(c => flow.Hear(c.Operation, Enclosing(c.Operation) ?? c.ContainingSymbol), OperationKind.SimpleAssignment, OperationKind.CoalesceAssignment,
                OperationKind.VariableDeclarator, OperationKind.FieldInitializer, OperationKind.PropertyInitializer, OperationKind.Argument, OperationKind.Return,
                OperationKind.DeconstructionAssignment, OperationKind.IsPattern, OperationKind.Conversion, OperationKind.Invocation);
            start.RegisterSymbolAction(c => flow.Record((INamedTypeSymbol)c.Symbol), SymbolKind.NamedType);
            start.RegisterCompilationEndAction(flow.Report);
        });
    }

    /// <summary>The lambda or local function an operation is in, whose return its return is; null for one in a member's own body.</summary>
    private static ISymbol? Enclosing(IOperation operation)
    {
        for (IOperation? at = operation.Parent; at is not null; at = at.Parent)
        {
            switch (at)
            {
                case IAnonymousFunctionOperation lambda:
                    return lambda.Symbol;
                case ILocalFunctionOperation local:
                    return local.Symbol;
            }
        }
        return null;
    }

    /// <summary>A place a string is kept: a member, variable or parameter, a method's return, or one element of a method's
    /// returned tuple (<see cref="Element"/> from 0; -1 for the symbol itself).</summary>
    private readonly struct Node(ISymbol symbol, int element) : IEquatable<Node>
    {
        public ISymbol Symbol { get; } = symbol;

        public int Element { get; } = element;

        public bool Equals(Node other) => Element == other.Element && SymbolEqualityComparer.Default.Equals(Symbol, other.Symbol);

        public override bool Equals(object? obj) => obj is Node other && Equals(other);

        public override int GetHashCode() => SymbolEqualityComparer.Default.GetHashCode(Symbol) * 31 + Element;

        public string Shown => (Symbol is IMethodSymbol or IPropertySymbol or IFieldSymbol ? $"{Symbol.ContainingType?.Name}.{Symbol.Name}" : Symbol.Name)
            + (Element >= 0 ? $"'s element {Element + 1}" : Symbol is IMethodSymbol ? "'s return" : string.Empty);
    }

    /// <summary>What a compilation's strings carry where: each place's places its value goes on to, the written words kept
    /// in each, and the places whose value becomes a person's words.</summary>
    private sealed class Flow(Compilation compilation, INamedTypeSymbol words, INamedTypeSymbol? control)
    {
        private static readonly string[] ControlWords = ["Text", "Content", "Header", "Title", "PlaceholderText"];

        private readonly ConcurrentDictionary<Node, ConcurrentDictionary<Node, byte>> onward = new();
        private readonly ConcurrentBag<(Node Into, Location At, string Text)> written = [];
        private readonly ConcurrentDictionary<Node, byte> said = new();

        public void Hear(IOperation operation, ISymbol? within)
        {
            switch (operation)
            {
                case IConversionOperation { OperatorMethod.ContainingType: { } type, Operand: { Type.SpecialType: SpecialType.System_String } from } when Symbols.Same(type, words):
                    Said(from);
                    break;
                case IInvocationOperation { TargetMethod: { Name: "Verbatim", ContainingType: { } type } } verbatim when Symbols.Same(type, words) && verbatim.Arguments.Length == 1:
                    Said(verbatim.Arguments[0].Value);
                    break;
                case IInvocationOperation { TargetMethod: { Name: "SetTip" or "SetName" or "SetHelpText" } method } given
                    when method.ContainingType.Name is "ToolTip" or "AutomationProperties" && given.Arguments.Length > 1:
                    Said(given.Arguments[1].Value);
                    break;
                case ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { } property }, Value: { } value }
                    when control is not null && ControlWords.Contains(property.Name) && Derives(property.ContainingType, control):
                    Said(value);
                    break;
                case IAssignmentOperation { Target: { } target, Value: { } value } when operation is ISimpleAssignmentOperation or ICoalesceAssignmentOperation:
                    Into(NodeOf(target), value);
                    break;
                case IVariableDeclaratorOperation { Symbol: { } local } declared when declared.GetVariableInitializer() is { Value: { } value }:
                    Into(new Node(local, -1), value);
                    break;
                case IFieldInitializerOperation { Value: { } value } fields:
                    foreach (IFieldSymbol field in fields.InitializedFields)
                    {
                        Into(new Node(field.OriginalDefinition, -1), value);
                    }
                    break;
                case IPropertyInitializerOperation { Value: { } value } properties:
                    foreach (IPropertySymbol property in properties.InitializedProperties)
                    {
                        Into(new Node(property.OriginalDefinition, -1), value);
                    }
                    break;
                // A failure's message written in the code is PSG0016's to say.
                case IArgumentOperation { Parameter: { } parameter, Value: { } value } argument when !(argument.Parent is IObjectCreationOperation { Type: INamedTypeSymbol made } && Fails(made)):
                    Into(new Node(parameter.OriginalDefinition, -1), value);
                    if (parameter.RefKind is RefKind.Out or RefKind.Ref && parameter.Type.SpecialType == SpecialType.System_String && NodeOf(argument.Value) is { } back)
                    {
                        Onward(new Node(parameter.OriginalDefinition, -1), back);
                    }
                    break;
                case IReturnOperation { ReturnedValue: { } value } when within is IMethodSymbol method:
                    // A getter's return is its property's value, which its readers read.
                    ISymbol returns = method.AssociatedSymbol is IPropertySymbol read ? read.OriginalDefinition : method.OriginalDefinition;
                    if (Unwrapped(value) is ITupleOperation tuple)
                    {
                        for (int i = 0; i < tuple.Elements.Length; i++)
                        {
                            Into(new Node(returns, i), tuple.Elements[i]);
                        }
                    }
                    else
                    {
                        Into(new Node(returns, -1), value);
                    }
                    break;
                case IDeconstructionAssignmentOperation { Target: ITupleOperation targets, Value: { } value }:
                    Deconstructed(targets, Unwrapped(value));
                    break;
                case IIsPatternOperation { Value: { } value, Pattern: { } pattern }:
                    foreach (ISymbol declared in Declared(pattern))
                    {
                        Into(new Node(declared, -1), value);
                    }
                    break;
            }
        }

        /// <summary>A positional record's parameters, each its property's value.</summary>
        public void Record(INamedTypeSymbol type)
        {
            if (!type.IsRecord)
            {
                return;
            }
            foreach (IMethodSymbol constructor in type.InstanceConstructors)
            {
                foreach (IParameterSymbol parameter in constructor.Parameters)
                {
                    if (type.GetMembers(parameter.Name).OfType<IPropertySymbol>().FirstOrDefault() is { } property && property.Type.SpecialType == SpecialType.System_String)
                    {
                        Onward(new Node(parameter.OriginalDefinition, -1), new Node(property.OriginalDefinition, -1));
                    }
                }
            }
        }

        /// <summary>Each written words whose place's value reaches a person's words, reported at the words.</summary>
        public void Report(CompilationAnalysisContext context)
        {
            Dictionary<Node, List<Node>> from = [];
            foreach (KeyValuePair<Node, ConcurrentDictionary<Node, byte>> edges in onward)
            {
                foreach (Node to in edges.Value.Keys)
                {
                    if (!from.TryGetValue(to, out List<Node>? into))
                    {
                        from[to] = into = [];
                    }
                    into.Add(edges.Key);
                }
            }
            // Each place reaching words, with the place after it on the way (itself where it is words).
            Dictionary<Node, Node> reaching = [];
            Queue<Node> next = new();
            foreach (Node sink in said.Keys.Where(s => !Verbatim(s)))
            {
                reaching[sink] = sink;
                next.Enqueue(sink);
            }
            while (next.Count > 0)
            {
                Node at = next.Dequeue();
                if (!from.TryGetValue(at, out List<Node>? befores))
                {
                    continue;
                }
                foreach (Node before in befores)
                {
                    if (!reaching.ContainsKey(before) && !Verbatim(before))
                    {
                        reaching[before] = at;
                        next.Enqueue(before);
                    }
                }
            }
            foreach ((Node into, Location at, string text) in written.Distinct())
            {
                if (reaching.ContainsKey(into) && On(at.SourceTree, context.CancellationToken))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rules.WordsThroughString, at, text.Length > 60 ? text.Substring(0, 60) + "…" : text, Way(into, reaching)));
                }
            }
        }

        /// <summary>Whether a place keeps verbatim words, [VerbatimWords] on it or on what holds it (a positional record's
        /// type, a parameter's method): a name, another program's own words, a command line or code, through which no words
        /// written here are said.</summary>
        private static bool Verbatim(Node node)
        {
            for (ISymbol? at = node.Symbol; at is not null and not INamespaceSymbol; at = at.ContainingSymbol)
            {
                if (at.GetAttributes().Any(a => a.AttributeClass?.Name == WordsAttributes.Verbatim))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Whether the rule is on where the words are written: as the file's .editorconfig says, else as the compilation's
        /// options do, since a diagnostic of the compilation's end takes no file's severity by itself.</summary>
        private bool On(SyntaxTree? tree, CancellationToken cancel)
        {
            string id = Rules.WordsThroughString.Id;
            ReportDiagnostic said = tree is not null && compilation.Options.SyntaxTreeOptionsProvider is { } files && files.TryGetDiagnosticValue(tree, id, cancel, out ReportDiagnostic inFile)
                ? inFile
                : compilation.Options.SpecificDiagnosticOptions.TryGetValue(id, out ReportDiagnostic given) ? given : ReportDiagnostic.Suppress;
            return said is not (ReportDiagnostic.Suppress or ReportDiagnostic.Default);
        }

        /// <summary>The places from one to the words it becomes, as the message names them.</summary>
        private static string Way(Node from, Dictionary<Node, Node> reaching)
        {
            List<string> way = [from.Shown];
            for (Node at = from; !reaching[at].Equals(at) && way.Count < 6; at = reaching[at])
            {
                way.Add(reaching[at].Shown);
            }
            return string.Join(" → ", way);
        }

        private void Said(IOperation value)
        {
            foreach (Node node in Sources(value).Nodes)
            {
                said.TryAdd(node, 0);
            }
        }

        private void Into(Node? target, IOperation value)
        {
            if (target is not { } into || value.Type?.SpecialType != SpecialType.System_String || !Kept(into))
            {
                return;
            }
            (List<Node> nodes, List<(Location, string)> texts) = Sources(value);
            foreach (Node node in nodes)
            {
                Onward(node, into);
            }
            foreach ((Location at, string text) in texts)
            {
                written.Add((into, at, text));
            }
        }

        private void Onward(Node from, Node to)
        {
            if (!from.Equals(to))
            {
                onward.GetOrAdd(from, _ => new()).TryAdd(to, 0);
            }
        }

        /// <summary>Whether a place is this compilation's own, where a string kept is followed.</summary>
        private bool Kept(Node node) => node.Symbol.Locations.Any(l => l.IsInSource) && SymbolEqualityComparer.Default.Equals(node.Symbol.ContainingAssembly, compilation.Assembly);

        /// <summary>The places and written words a value is made of: a literal's or interpolation's words where they hold a
        /// sentence, the places read, through a choice, a join, an await or a conversion.</summary>
        private (List<Node> Nodes, List<(Location, string)> Texts) Sources(IOperation value)
        {
            List<Node> nodes = [];
            List<(Location, string)> texts = [];
            Add(value);
            return (nodes, texts);

            void Add(IOperation? operation)
            {
                switch (operation)
                {
                    case null:
                        return;
                    case ILiteralOperation { ConstantValue: { HasValue: true, Value: string text } }:
                        if (Sentence(text))
                        {
                            texts.Add((operation.Syntax.GetLocation(), text));
                        }
                        return;
                    case IInterpolatedStringOperation interpolated:
                        string shown = string.Concat(interpolated.Parts.Select(p => p is IInterpolatedStringTextOperation { Text.ConstantValue.Value: string t } ? t : "{}"));
                        if (Sentence(shown.Replace("{}", string.Empty)))
                        {
                            texts.Add((operation.Syntax.GetLocation(), shown));
                        }
                        foreach (IInterpolationOperation hole in interpolated.Parts.OfType<IInterpolationOperation>())
                        {
                            Add(hole.Expression);
                        }
                        return;
                    case IConversionOperation conversion when conversion.OperatorMethod is null:
                        Add(conversion.Operand);
                        return;
                    case IConditionalOperation chosen:
                        Add(chosen.WhenTrue);
                        Add(chosen.WhenFalse);
                        return;
                    case ICoalesceOperation coalesced:
                        Add(coalesced.Value);
                        Add(coalesced.WhenNull);
                        return;
                    case ISwitchExpressionOperation switched:
                        foreach (ISwitchExpressionArmOperation arm in switched.Arms)
                        {
                            Add(arm.Value);
                        }
                        return;
                    case IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_String } joined:
                        Add(joined.LeftOperand);
                        Add(joined.RightOperand);
                        return;
                    case IAwaitOperation awaited:
                        Add(awaited.Operation);
                        return;
                    case IConditionalAccessOperation access:
                        Add(access.WhenNotNull);
                        return;
                    case IInvocationOperation { Type.SpecialType: SpecialType.System_String, TargetMethod: { } method } when Kept(new Node(method.OriginalDefinition, -1)):
                        nodes.Add(new Node(method.OriginalDefinition, -1));
                        return;
                    default:
                        if (operation.Type?.SpecialType == SpecialType.System_String && NodeOf(operation) is { } read && Kept(read))
                        {
                            nodes.Add(read);
                        }
                        return;
                }
            }
        }

        /// <summary>The place an operation reads or writes: a local, parameter, field or property; null for anything else.</summary>
        private static Node? NodeOf(IOperation operation) => operation switch
        {
            ILocalReferenceOperation local => new Node(local.Local, -1),
            IParameterReferenceOperation parameter => new Node(parameter.Parameter.OriginalDefinition, -1),
            IFieldReferenceOperation { Field: { } field } when !field.ContainingType.IsTupleType => new Node(field.OriginalDefinition, -1),
            IPropertyReferenceOperation { Property: { } property } => new Node(property.OriginalDefinition, -1),
            IDeclarationExpressionOperation { Expression: { } declared } => NodeOf(declared),
            IConversionOperation { OperatorMethod: null, Operand: { } operand } => NodeOf(operand),
            _ => null,
        };

        /// <summary>A deconstruction's variables, each the value of its element: of a tuple written there, or of the tuple
        /// a method of this compilation returns.</summary>
        private void Deconstructed(ITupleOperation targets, IOperation value)
        {
            ImmutableArray<IOperation> into = targets.Elements;
            for (int i = 0; i < into.Length; i++)
            {
                if (NodeOf(into[i]) is not { } target)
                {
                    continue;
                }
                if (value is ITupleOperation written && i < written.Elements.Length)
                {
                    Into(target, written.Elements[i]);
                }
                else if (value is IInvocationOperation { TargetMethod: { } method } && into[i].Type?.SpecialType == SpecialType.System_String)
                {
                    Onward(new Node(method.OriginalDefinition, i), target);
                }
            }
        }

        /// <summary>A value with its awaits and conversions (but those to Words) taken off.</summary>
        private static IOperation Unwrapped(IOperation value) => value switch
        {
            IAwaitOperation awaited => Unwrapped(awaited.Operation),
            IConversionOperation { OperatorMethod: null } conversion => Unwrapped(conversion.Operand),
            _ => value,
        };

        /// <summary>The variables a pattern declares.</summary>
        private static IEnumerable<ISymbol> Declared(IPatternOperation pattern) => pattern.DescendantsAndSelf().Select(p => p switch
        {
            IDeclarationPatternOperation { DeclaredSymbol: { } symbol } => symbol,
            IRecursivePatternOperation { DeclaredSymbol: { } symbol } => symbol,
            _ => null,
        }).OfType<ISymbol>();

        /// <summary>Whether text holds words a person reads rather than a name, a path or an identifier: words apart, one of
        /// them a word of lower-case letters ("UTF-8 BOM" and "Count = 3" are names).</summary>
        private static bool Sentence(string text) => text.Trim().Contains(' ')
            && text.Split(' ', '\n').Any(word => word.Trim(',', '.', ':', ';', '(', ')', '!', '?').Length > 1 && word.Trim(',', '.', ':', ';', '(', ')', '!', '?').All(char.IsLower));

        private bool Fails(INamedTypeSymbol type) => compilation.GetTypeByMetadataName("System.Exception") is { } exception && Derives(type, exception);

        private static bool Derives(INamedTypeSymbol? type, INamedTypeSymbol from)
        {
            for (; type is not null; type = type.BaseType)
            {
                if (Symbols.Same(type, from))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
