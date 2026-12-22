using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>PSG0017: words a person reads written in the code as a string that reaches their words by way of strings: a
/// literal or interpolation with a sentence in it, English a member marked [EnglishOnly] writes, an enum's value named, a
/// moment written as text or a type's own ToString, kept in a member, variable, parameter, return, tuple element, list or
/// what a delegate returns, whose value, however many such steps on, is made Words, given to a control's words or listed by
/// a control, where PSG0012 sees only the value itself. Followed through the compilation by assignment, initializer,
/// argument, return, out parameter, a list's items, a lambda or method given as a delegate, a positional record's property,
/// a member of another of Passenger's assemblies this one both sets and reads, and a pattern's or deconstruction's variable,
/// never into another assembly's code, through an exception's message, nor into a place marked [VerbatimWords], whose words
/// are another program's own. Text with no space (a name, a path) is not words here.</summary>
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

    /// <summary>A place a string is kept: a member, variable or parameter, a method's return, one element of a method's
    /// returned tuple (<see cref="Element"/> from 0; -1 for the symbol itself), or what the delegate a place holds returns
    /// (<see cref="Called"/>).</summary>
    private readonly struct Node(ISymbol symbol, int element) : IEquatable<Node>
    {
        public const int Called = -2;

        public ISymbol Symbol { get; } = symbol;

        public int Element { get; } = element;

        public bool Equals(Node other) => Element == other.Element && SymbolEqualityComparer.Default.Equals(Symbol, other.Symbol);

        public override bool Equals(object? obj) => obj is Node other && Equals(other);

        public override int GetHashCode() => SymbolEqualityComparer.Default.GetHashCode(Symbol) * 31 + Element;

        public string Shown => Symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } lambda ? $"a lambda in {lambda.ContainingSymbol?.Name}"
            : (Symbol is IMethodSymbol or IPropertySymbol or IFieldSymbol ? $"{Symbol.ContainingType?.Name}.{Symbol.Name}" : Symbol.Name)
            + (Element >= 0 ? $"'s element {Element + 1}" : Element == Called ? "'s call" : Symbol is IMethodSymbol ? "'s return" : string.Empty);
    }

    /// <summary>What a compilation's strings carry where: each place's places its value goes on to, the written words kept
    /// in each, and the places whose value becomes a person's words.</summary>
    private sealed class Flow(Compilation compilation, INamedTypeSymbol words, INamedTypeSymbol? control)
    {
        private static readonly string[] ControlWords = ["Text", "Content", "Header", "Title", "PlaceholderText"];

        /// <summary>What a sentence written in the code is told to become.</summary>
        private const string Resourced = "say it through a resource's Words (a .resx beside its home class), kept as Words on the way; another "
            + "program's own words, said as written, are kept in a place marked [VerbatimWords]";

        private readonly ConcurrentDictionary<Node, ConcurrentDictionary<Node, byte>> onward = new();
        private readonly ConcurrentBag<(Node Into, Location At, string Text, string Advice)> written = [];
        private readonly ConcurrentDictionary<Node, byte> said = new();

        public void Hear(IOperation operation, ISymbol? within)
        {
            // Words given where the rule is off, or in code marked [VerbatimWords], are an agent's or another program's.
            bool person = !WordsAttributes.InVerbatim(within) && On(operation.Syntax.SyntaxTree, CancellationToken.None);
            switch (operation)
            {
                case IConversionOperation { OperatorMethod.ContainingType: { } type, Operand: { Type.SpecialType: SpecialType.System_String } from } when Symbols.Same(type, words):
                    Said(from, person);
                    break;
                case IInvocationOperation { TargetMethod: { Name: "Verbatim", ContainingType: { } type } } verbatim when Symbols.Same(type, words) && verbatim.Arguments.Length == 1:
                    Said(verbatim.Arguments[0].Value, person);
                    break;
                case IInvocationOperation { TargetMethod: { Name: "SetTip" or "SetName" or "SetHelpText" } method } given
                    when method.ContainingType.Name is "ToolTip" or "AutomationProperties" && given.Arguments.Length > 1:
                    Said(given.Arguments[1].Value, person);
                    break;
                case ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { } property }, Value: { } value }
                    when control is not null && (ControlWords.Contains(property.Name) || property.Name == "ItemsSource") && Derives(property.ContainingType, control):
                    Said(value, person);
                    break;
                case IInvocationOperation { TargetMethod.Name: "Add" or "Insert", Instance: IPropertyReferenceOperation { Property: { Name: "Items" } items } } listed
                    when control is not null && Derives(items.ContainingType, control) && listed.Arguments.Length > 0:
                    Said(listed.Arguments[listed.Arguments.Length - 1].Value, person);
                    break;
                case IInvocationOperation { TargetMethod.Name: "Add" or "Insert" or "AddRange", Instance: { } list } added
                    when Carries(list.Type) && list.Type?.SpecialType != SpecialType.System_String && added.Arguments.Length > 0:
                    Into(NodeOf(list), added.Arguments[added.Arguments.Length - 1].Value);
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
                    Into(new Node(Kept(parameter) ?? parameter.OriginalDefinition, -1), value);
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
                    if (type.GetMembers(parameter.Name).OfType<IPropertySymbol>().FirstOrDefault() is { } property && Carries(property.Type))
                    {
                        Onward(new Node(parameter.OriginalDefinition, -1), new Node(property.OriginalDefinition, -1));
                    }
                    else if (type.GetMembers(parameter.Name).OfType<IPropertySymbol>().FirstOrDefault() is { } called && Returns(called.Type))
                    {
                        Onward(new Node(parameter.OriginalDefinition, Node.Called), new Node(called.OriginalDefinition, Node.Called));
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
            foreach ((Node into, Location at, string text, string advice) in written.Distinct())
            {
                if (reaching.ContainsKey(into) && On(at.SourceTree, context.CancellationToken))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rules.WordsThroughString, at, text, Way(into, reaching), advice));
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

        /// <summary>A value that becomes a person's words, where <paramref name="person"/> says a person reads them there.</summary>
        private void Said(IOperation value, bool person)
        {
            if (!person)
            {
                return;
            }
            foreach (Node node in Sources(value).Nodes)
            {
                said.TryAdd(node, 0);
            }
            // An object a control shows, or lists, is shown by its ToString.
            if ((Unwrapped(value).Type is INamedTypeSymbol { SpecialType: SpecialType.None } shown ? OwnToString(shown) ?? OwnToString(ItemOf(shown)) : null) is { } own)
            {
                said.TryAdd(own, 0);
            }
        }

        /// <summary>The ToString a type of this compilation writes itself, or a base of it does; null where it is .NET's own or
        /// one the compiler makes (a record's).</summary>
        private Node? OwnToString(INamedTypeSymbol? type)
        {
            for (INamedTypeSymbol? at = type; at is not null && at.SpecialType != SpecialType.System_Object; at = at.BaseType)
            {
                if (at.GetMembers("ToString").OfType<IMethodSymbol>().FirstOrDefault(m => m.IsOverride && m.Parameters.Length == 0 && !m.IsImplicitlyDeclared) is { } written)
                {
                    Node node = new(written.OriginalDefinition, -1);
                    return Kept(node) ? node : null;
                }
            }
            return null;
        }

        /// <summary>The type of a list's items, where a type is one (an array, or what IEnumerable of a type it is).</summary>
        private static INamedTypeSymbol? ItemOf(ITypeSymbol? type) => type switch
        {
            IArrayTypeSymbol array => array.ElementType as INamedTypeSymbol,
            INamedTypeSymbol named => (named.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T ? named : named.AllInterfaces
                .FirstOrDefault(i => i.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T))?.TypeArguments[0] as INamedTypeSymbol,
            _ => null,
        };

        /// <summary>Whether a type keeps strings: a string, or a list of them (an array, or an IEnumerable of strings).</summary>
        private static bool Carries(ITypeSymbol? type) => type?.SpecialType == SpecialType.System_String || ItemOf(type)?.SpecialType == SpecialType.System_String;

        /// <summary>Whether a type is a delegate that returns a string.</summary>
        private static bool Returns(ITypeSymbol? type) => type is INamedTypeSymbol { TypeKind: TypeKind.Delegate, DelegateInvokeMethod.ReturnType.SpecialType: SpecialType.System_String };

        private static string Quoted(string text) => $"\"{(text.Length > 60 ? text.Substring(0, 60) + "…" : text).Replace('\n', ' ')}\"";

        /// <summary>What an enum's value named is told to become.</summary>
        private const string Enumerated = "say each value through a resource's Words (a word for each, or a message choosing by the value)";

        /// <summary>What a moment written as text is told to become.</summary>
        private const string Dated = "say it as Moments.Words (Moments.Read for a reading kept with no zone), in the person's culture";

        private void Into(Node? target, IOperation value)
        {
            if (target is not { } into || !Kept(into))
            {
                return;
            }
            if (Returns(value.Type) && into.Element == -1)
            {
                foreach (Node called in CalledSources(value))
                {
                    Onward(called, new Node(into.Symbol, Node.Called));
                }
                return;
            }
            if (!Carries(value.Type))
            {
                return;
            }
            (List<Node> nodes, List<(Location, string, string)> texts) = Sources(value);
            foreach (Node node in nodes)
            {
                Onward(node, into);
            }
            foreach ((Location at, string text, string advice) in texts)
            {
                written.Add((into, at, text, advice));
            }
        }

        /// <summary>What a delegate value returns when called: a lambda's or a method's returns, or what the delegate a place
        /// holds returns, through a choice or a conversion.</summary>
        private IEnumerable<Node> CalledSources(IOperation value)
        {
            switch (value)
            {
                case IDelegateCreationOperation { Target: IAnonymousFunctionOperation { Symbol: { } lambda } }:
                    yield return new Node(lambda, -1);
                    break;
                case IDelegateCreationOperation { Target: IMethodReferenceOperation { Method: { } method } }:
                    yield return new Node(method.OriginalDefinition, -1);
                    break;
                case IConversionOperation { OperatorMethod: null, Operand: { } operand }:
                    foreach (Node node in CalledSources(operand))
                    {
                        yield return node;
                    }
                    break;
                case IConditionalOperation chosen:
                    foreach (Node node in CalledSources(chosen.WhenTrue).Concat(chosen.WhenFalse is { } otherwise ? CalledSources(otherwise) : []))
                    {
                        yield return node;
                    }
                    break;
                case ICoalesceOperation coalesced:
                    foreach (Node node in CalledSources(coalesced.Value).Concat(CalledSources(coalesced.WhenNull)))
                    {
                        yield return node;
                    }
                    break;
                default:
                    if (NodeOf(value) is { Element: -1 } place && Kept(place))
                    {
                        yield return new Node(place.Symbol, Node.Called);
                    }
                    break;
            }
        }

        private void Onward(Node from, Node to)
        {
            if (!from.Equals(to))
            {
                onward.GetOrAdd(from, _ => new()).TryAdd(to, 0);
            }
        }

        /// <summary>Whether a string kept in a place is followed: one of this compilation's own, or a property or field of
        /// another of Passenger's assemblies, which this one may set in one place and show from another.</summary>
        private bool Kept(Node node) => Own(node.Symbol) ? node.Symbol.Locations.Any(l => l.IsInSource) : node.Symbol is IPropertySymbol or IFieldSymbol && Passengers(node.Symbol);

        private bool Own(ISymbol symbol) => SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, compilation.Assembly);

        private static bool Passengers(ISymbol symbol) => symbol.ContainingAssembly?.Name.StartsWith("Passenger.", StringComparison.Ordinal) == true;

        /// <summary>The property a positional record of another of Passenger's assemblies keeps a parameter in; null for any
        /// other parameter.</summary>
        private ISymbol? Kept(IParameterSymbol parameter) =>
            parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor, ContainingType: { } made } && !Own(made) && Passengers(made)
                ? made.GetMembers(parameter.Name).OfType<IPropertySymbol>().FirstOrDefault()?.OriginalDefinition : null;

        /// <summary>The places and written words a value is made of, each with what it is told to become: a literal's or
        /// interpolation's words where they hold a sentence, English a member marked [EnglishOnly] writes, an enum's value
        /// named, a type's own ToString, the places read and what the delegates they hold return, through a choice, a join,
        /// an await, a conversion, a list's items or a query of them.</summary>
        private (List<Node> Nodes, List<(Location, string, string)> Texts) Sources(IOperation value)
        {
            List<Node> nodes = [];
            List<(Location, string, string)> texts = [];
            Add(value);
            return (nodes, texts);

            void Add(IOperation? operation)
            {
                switch (operation)
                {
                    case null:
                        return;
                    case { ConstantValue: { HasValue: true, Value: string text } } when operation is ILiteralOperation or IBinaryOperation:
                        // A constant, however many literals are joined to make it, is one text.
                        if (Sentence(text))
                        {
                            texts.Add((operation.Syntax.GetLocation(), Quoted(text), Resourced));
                        }
                        return;
                    case IInterpolatedStringOperation interpolated:
                        string shown = string.Concat(interpolated.Parts.Select(p => p is IInterpolatedStringTextOperation { Text.ConstantValue.Value: string t } ? t : "{}"));
                        if (Sentence(shown))
                        {
                            texts.Add((operation.Syntax.GetLocation(), Quoted(shown), Resourced));
                        }
                        foreach (IInterpolationOperation hole in interpolated.Parts.OfType<IInterpolationOperation>())
                        {
                            if (hole.FormatString is null && Unwrapped(hole.Expression) is { Type.TypeKind: TypeKind.Enum } named)
                            {
                                texts.Add((hole.Syntax.GetLocation(), $"{{{named.Syntax}}}, an enum's value named in English,", Enumerated));
                            }
                            else if (Symbols.IsMoment(Unwrapped(hole.Expression).Type))
                            {
                                texts.Add((hole.Syntax.GetLocation(), $"{{{hole.Expression.Syntax}}}, a moment written in a culture and form of its own,", Dated));
                            }
                            else if (Unwrapped(hole.Expression) is { Type: INamedTypeSymbol { SpecialType: SpecialType.None } of } && OwnToString(of) is { } own)
                            {
                                nodes.Add(own);
                            }
                            else
                            {
                                Add(hole.Expression);
                            }
                        }
                        return;
                    case IInvocationOperation { TargetMethod: { } english } call when UnextractedWords.EnglishOnly(english) is { } instead:
                        texts.Add((call.Syntax.GetLocation(), $"{english.ContainingType.Name}.{english.Name}'s English for agents and logs",
                            $"say it through {instead}, in each reader's language"));
                        return;
                    case IInvocationOperation moment when Symbols.WritesMoment(moment):
                        texts.Add((operation.Syntax.GetLocation(), $"{operation.Syntax}, a moment written in a culture and form of its own,", Dated));
                        return;
                    case IInvocationOperation { TargetMethod.Name: "ToString", Instance.Type.TypeKind: TypeKind.Enum, Arguments.Length: 0 } or IInvocationOperation { TargetMethod: { Name: "GetName", ContainingType.SpecialType: SpecialType.System_Enum } }:
                        texts.Add((operation.Syntax.GetLocation(), $"{operation.Syntax}, an enum's value named in English,", Enumerated));
                        return;
                    case IInvocationOperation { TargetMethod.MethodKind: MethodKind.DelegateInvoke, Instance: { } held } when NodeOf(held) is { Element: -1 } place && Kept(place):
                        nodes.Add(new Node(place.Symbol, Node.Called));
                        return;
                    case IInvocationOperation { TargetMethod: { ContainingType: { Name: "Enumerable", ContainingNamespace.Name: "Linq" } } } query:
                        foreach (IArgumentOperation argument in query.Arguments)
                        {
                            if (Returns(argument.Value.Type))
                            {
                                nodes.AddRange(CalledSources(argument.Value));
                            }
                            else
                            {
                                Add(argument.Value);
                            }
                        }
                        return;
                    case ICollectionExpressionOperation collected:
                        foreach (IOperation element in collected.Elements)
                        {
                            Add(element is ISpreadOperation spread ? spread.Operand : element);
                        }
                        return;
                    case IArrayCreationOperation { Initializer: { } initializer }:
                        foreach (IOperation element in initializer.ElementValues)
                        {
                            Add(element);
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
                        // Down a long join's left side in a loop, so its length is no depth.
                        IOperation first = joined;
                        for (; first is IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_String } chain; first = chain.LeftOperand)
                        {
                            Add(chain.RightOperand);
                        }
                        Add(first);
                        return;
                    case IAwaitOperation awaited:
                        Add(awaited.Operation);
                        return;
                    case IConditionalAccessOperation access:
                        Add(access.WhenNotNull);
                        return;
                    case IInvocationOperation { TargetMethod: { } method } when Carries(operation.Type) && Kept(new Node(method.OriginalDefinition, -1)):
                        nodes.Add(new Node(method.OriginalDefinition, -1));
                        return;
                    default:
                        if (Carries(operation.Type) && NodeOf(operation) is { } read && Kept(read))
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

        /// <summary>Whether text holds words a person reads rather than a name, a path or an identifier: words apart, a hole of an
        /// interpolation among them ("in {}"), one of them a word of lower-case letters ("UTF-8 BOM" and "Count = 3" are names).</summary>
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
