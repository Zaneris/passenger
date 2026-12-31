using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>PSG0012: words a person reads written in the code rather than a resource's: a literal or interpolated string with
/// a letter in it, or a constant that reads as words, made Words (a Settings row's label, an action's title, a refusal, whatever takes Words), given to a
/// control's words (its Text, Content, Header, Title or PlaceholderText, its tip, its accessible name or help), listed by
/// one or answered to a screen reader by a peer (its GetNameCore); English written for agents and logs (a member marked [EnglishOnly]: Numbers.Said, Plural.Of) or an enum's value
/// named, there or given to Words.Verbatim; Words made a string by an interpolation, a + or ToString, which says them in one
/// language and breaks the sentence a translation keeps whole; Words said in one language (Shown, English) made Words
/// again; and Words said in the language of the moment given to a control's words, which stay in it as the language
/// changes. On for src/ in .editorconfig, but in code marked [VerbatimWords] (an agent's English). A sweep asks for more
/// (<see cref="SweepOption"/>): an exception's message made Words, given to Words.Verbatim too, and any other string made
/// Words as it is.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnextractedWords() : HomeOnlyRule(Rules.UnextractedWord, "Passenger.Core.Words", OperationKind.Conversion,
    OperationKind.SimpleAssignment, OperationKind.Invocation, OperationKind.Interpolation, OperationKind.Binary, OperationKind.Return)
{
    /// <summary>The .editorconfig option naming what a sweep of a folder's words asks for besides, apart by commas:
    /// <c>messages</c>, an exception's message made Words (Words.Verbatim's too), which keeps a failure's words in .NET's
    /// English where SystemFailures.Of says the common ones in the person's language and RefusedException.Of keeps a
    /// refusal's whole; <c>verbatim</c>, any other string but a literal or a name made Words as it
    /// is, so words a helper wrote in English show where they become Words.</summary>
    public const string SweepOption = "passenger_words_sweep";

    private static readonly string[] Shown = ["Text", "Content", "Header", "Title", "PlaceholderText"];

    /// <summary>What a control's peer answers a screen reader in words, which no window shows.</summary>
    private static readonly string[] Heard = ["GetNameCore", "GetHelpTextCore", "GetItemStatusCore", "GetItemTypeCore", "GetLocalizedControlTypeCore"];

    protected override Func<IOperation, object[]?>? Finder(Compilation compilation)
    {
        if (compilation.GetTypeByMetadataName("Passenger.Core.Words") is not { } words)
        {
            return null;
        }
        INamedTypeSymbol? control = compilation.GetTypeByMetadataName("Avalonia.AvaloniaObject");
        INamedTypeSymbol? peer = compilation.GetTypeByMetadataName("Avalonia.Automation.Peers.AutomationPeer");
        return operation => (Taken(operation, words, control) ?? Answered(operation, peer)) switch
        {
            { Literal: true } taken when Written(taken.Value) => [$"\"{Text(taken.Value)}\" {taken.As}", taken.Given],
            { } taken when English(taken.Value) is { } english => [$"{english.Said}, {taken.As}", english.Instead],
            _ => Other(operation),
        };

        object[]? Other(IOperation operation) => operation switch
        {
            IConversionOperation { OperatorMethod.ContainingType: { } type, Operand: IPropertyReferenceOperation { Property.Name: "Shown" or "English", Instance.Type: { } of } said }
                when SymbolEqualityComparer.Default.Equals(type, words) && SymbolEqualityComparer.Default.Equals(of, words) =>
                [$"Words said in one language ({said.Property.Name}) are made Words again", ", passing on the Words themselves"],
            ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { } property }, Value: { } value }
                when Shown.Contains(property.Name) && control is not null && Derives(property.ContainingType, control) && Backed(property) && SaidNow(Unconverted(value), words) =>
                [$"Words said in the language of the moment (Shown) are a control's {property.Name}", $", the Words themselves given through ShownWords.{property.Name}Property, which says them again as the language changes"],
            IInvocationOperation { TargetMethod: { Name: "SetTip" or "SetName" or "SetHelpText" } method } call
                when method.ContainingType.Name is "ToolTip" or "AutomationProperties" && call.Arguments.Length > 1 && SaidNow(Unconverted(call.Arguments[1].Value), words) =>
                [$"Words said in the language of the moment (Shown) are a control's {method.Name.Substring(3)}", $", the Words themselves given through ShownWords.{method.Name.Substring(3)}Property, which says them again as the language changes"],
            IInvocationOperation { TargetMethod.Name: "ToString", Instance.Type: { } of } when SymbolEqualityComparer.Default.Equals(of, words) =>
                ["Words are made a string", ", whose arguments put other words in"],
            IInterpolationOperation { Expression.Type: { } of } when SymbolEqualityComparer.Default.Equals(of, words) =>
                ["Words are joined into a string", ", whose arguments put other words in"],
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_String } join
                when SymbolEqualityComparer.Default.Equals(Unconverted(join.LeftOperand).Type, words) || SymbolEqualityComparer.Default.Equals(Unconverted(join.RightOperand).Type, words) =>
                ["Words are joined into a string", ", whose arguments put other words in"],
            _ => null,
        };
    }

    protected override Func<IOperation, AnalyzerConfigOptions, object[]?>? Asked(Compilation compilation)
    {
        if (compilation.GetTypeByMetadataName("Passenger.Core.Words") is not { } words || compilation.GetTypeByMetadataName("System.Exception") is not { } exception)
        {
            return null;
        }
        return (operation, options) =>
        {
            if (operation is IInvocationOperation { TargetMethod: { Name: "Verbatim", ContainingType: { } home }, Arguments.Length: 1 } verbatim
                && SymbolEqualityComparer.Default.Equals(home, words) && Message(Unconverted(verbatim.Arguments[0].Value), exception)
                && options.TryGetValue(SweepOption, out string? swept) && swept.Split(',').Any(s => s.Trim() == "messages"))
            {
                return [$"{Shortened(verbatim.Arguments[0].Value.Syntax.ToString())}, an exception's message, is made Words as written", MessageAdvice];
            }
            if (operation is not IConversionOperation { OperatorMethod.ContainingType: { } type, Operand: { Type.SpecialType: SpecialType.System_String } operand }
                || !SymbolEqualityComparer.Default.Equals(type, words) || Unconverted(operand) is ILiteralOperation or IPropertyReferenceOperation { Property.Name: "Shown" or "English" }
                || !options.TryGetValue(SweepOption, out string? asked))
            {
                return null;
            }
            string[] sweeps = [.. asked.Split(',').Select(a => a.Trim())];
            bool message = Message(Unconverted(operand), exception);
            if (!message && (Named(Unconverted(operand)) || Unconverted(operand) is IFieldReferenceOperation { Field: { Name: "Empty", ContainingType.SpecialType: SpecialType.System_String } }))
            {
                return null;
            }
            string written = Shortened(operand.Syntax.ToString());
            return message && sweeps.Contains("messages") ? [$"{written}, an exception's message, is made Words", MessageAdvice]
                : !message && sweeps.Contains("verbatim") ? [$"{written} is made Words as it is", ", or Words.Verbatim where it is a name, said as written in every language"]
                : null;
        };
    }

    /// <summary>What an exception's message made Words is told to become.</summary>
    private const string MessageAdvice = ", or say the failure through SystemFailures.Of (RefusedException.Of in the App)";

    private static string Shortened(string written) => written.Length > 60 ? written.Substring(0, 60) + "…" : written;

    /// <summary>Whether a value is an exception's message as it was written (its Message, read through ?. too, trimmed or its
    /// lines joined), or a choice (?:, ??) one of whose values is: .NET's words, or a program's, in one language.</summary>
    private static bool Message(IOperation operation, INamedTypeSymbol exception) => operation switch
    {
        IPropertyReferenceOperation { Property.Name: "Message", Instance.Type: { } of } => Derives(of as INamedTypeSymbol, exception),
        IConditionalAccessOperation access => Message(Unconverted(access.WhenNotNull), exception),
        IInvocationOperation { TargetMethod: { Name: "Trim" or "TrimEnd" or "TrimStart" or "ReplaceLineEndings", ContainingType.SpecialType: SpecialType.System_String }, Instance: { } trimmed } =>
            Message(Unconverted(trimmed), exception),
        ICoalesceOperation coalesced => Message(Unconverted(coalesced.Value), exception) || Message(Unconverted(coalesced.WhenNull), exception),
        IConditionalOperation chosen => Message(Unconverted(chosen.WhenTrue), exception) || (chosen.WhenFalse is { } otherwise && Message(Unconverted(otherwise), exception)),
        _ => false,
    };

    /// <summary>Where a value becomes a person's words: made Words (converted, or given to Words.Verbatim, where a literal is
    /// said as written), or given to a control's words (its Text, Content, Header, Title or PlaceholderText, its tip, its
    /// accessible name or help); null for any other operation.</summary>
    private static (IOperation Value, string As, string Given, bool Literal)? Taken(IOperation operation, INamedTypeSymbol words, INamedTypeSymbol? control) => operation switch
    {
        IConversionOperation { OperatorMethod.ContainingType: { } type, Operand: { } from } when SymbolEqualityComparer.Default.Equals(type, words) =>
            (Unconverted(from), "is made Words", string.Empty, true),
        IInvocationOperation { TargetMethod: { Name: "Verbatim", ContainingType: { } type }, Arguments.Length: 1 } verbatim when SymbolEqualityComparer.Default.Equals(type, words) =>
            (Unconverted(verbatim.Arguments[0].Value), "is made Words", string.Empty, false),
        ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { } property }, Value: { } value }
            when Shown.Contains(property.Name) && control is not null && Derives(property.ContainingType, control) =>
            (Unconverted(value), $"is a control's {property.Name}", $", given through ShownWords.{property.Name}Property", true),
        IInvocationOperation { TargetMethod: { Name: "SetTip" or "SetName" or "SetHelpText" } method } call
            when method.ContainingType.Name is "ToolTip" or "AutomationProperties" && call.Arguments.Length > 1 =>
            (Unconverted(call.Arguments[1].Value), $"is a control's {method.Name.Substring(3)}", $", given through ShownWords.{method.Name.Substring(3)}Property", true),
        ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { Name: "ItemsSource" } property }, Value: { } value }
            when control is not null && Derives(property.ContainingType, control) =>
            (Item(Unconverted(value)), "is an item a control lists", ", each item shown by its words (ShownWords in its row)", true),
        IInvocationOperation { TargetMethod.Name: "Add" or "Insert", Instance: IPropertyReferenceOperation { Property: { Name: "Items" } items } } listed
            when control is not null && Derives(items.ContainingType, control) && listed.Arguments.Length > 0 =>
            (Unconverted(listed.Arguments[listed.Arguments.Length - 1].Value), "is an item a control lists", ", each item shown by its words (ShownWords in its row)", true),
        _ => null,
    };

    /// <summary>What a control's peer answers a screen reader where it is asked for words (<see cref="Heard"/>); null for any
    /// other operation.</summary>
    private static (IOperation Value, string As, string Given, bool Literal)? Answered(IOperation operation, INamedTypeSymbol? peer) =>
        peer is not null && operation is IReturnOperation { ReturnedValue: { Type.SpecialType: SpecialType.System_String } returned }
            && operation.SemanticModel?.GetEnclosingSymbol(operation.Syntax.SpanStart) is IMethodSymbol { IsOverride: true } method
            && Heard.Contains(method.Name) && Derives(method.ContainingType, peer)
            ? (Unconverted(returned), $"is what a screen reader is answered by {method.Name}", string.Empty, true) : null;

    /// <summary>The item of a list written in place (an array's or a collection expression's) that holds words or English,
    /// else the list itself.</summary>
    private static IOperation Item(IOperation list)
    {
        IEnumerable<IOperation> items = list switch
        {
            ICollectionExpressionOperation collected => collected.Elements,
            IArrayCreationOperation { Initializer: { } initializer } => initializer.ElementValues,
            _ => [],
        };
        return items.Select(Unconverted).FirstOrDefault(i => Written(i) || English(i) is not null) ?? list;
    }

    /// <summary>English a value holds that no language says otherwise: a member marked [EnglishOnly] called (Numbers.Said,
    /// Plural.Of), its result written for agents and logs, an enum's value named (its ToString, Enum.GetName, a hole of an
    /// interpolation), or a moment written as text (its ToString, a hole of an interpolation), which Moments writes, whether it is the value, a hole of an interpolation, a part joined by + or a choice (?:, ??, a
    /// switch); what it is and what says it in each reader's language, or null where it holds none.</summary>
    internal static (string Said, string Instead)? English(IOperation operation)
    {
        switch (Unconverted(operation))
        {
            case { ConstantValue.HasValue: true }:
                return null;
            case IInvocationOperation { TargetMethod: { } method } when EnglishOnly(method) is { } instead:
                return ($"{method.ContainingType.Name}.{method.Name} writes English for agents and logs", $", or through {instead}, in each reader's language");
            case IInvocationOperation { TargetMethod.Name: "ToString", Instance.Type.TypeKind: TypeKind.Enum, Arguments.Length: 0 } named:
                return ($"{named.Syntax} names an enum's value in English", ", a word for each value");
            case IInvocationOperation moment when Symbols.WritesMoment(moment):
                return ($"{moment.Syntax} writes a moment in a culture and form of its own", Moment);
            case IInvocationOperation { TargetMethod: { Name: "GetName", ContainingType.SpecialType: SpecialType.System_Enum } } named:
                return ($"{named.Syntax} names an enum's value in English", ", a word for each value");
            case IInterpolatedStringOperation interpolated:
                foreach (IInterpolationOperation hole in interpolated.Parts.OfType<IInterpolationOperation>())
                {
                    if (hole.FormatString is null && Unconverted(hole.Expression).Type is { TypeKind: TypeKind.Enum })
                    {
                        return ($"{{{hole.Expression.Syntax}}} names an enum's value in English", ", a word for each value");
                    }
                    if (Symbols.IsMoment(Unconverted(hole.Expression).Type))
                    {
                        return ($"{{{hole.Expression.Syntax}}} writes a moment in a culture and form of its own", Moment);
                    }
                    if (English(hole.Expression) is { } held)
                    {
                        return held;
                    }
                }
                return null;
            case IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_String } joined:
                return English(joined.LeftOperand) ?? English(joined.RightOperand);
            case IConditionalOperation chosen:
                return English(chosen.WhenTrue) ?? (chosen.WhenFalse is { } otherwise ? English(otherwise) : null);
            case ICoalesceOperation coalesced:
                return English(coalesced.Value) ?? English(coalesced.WhenNull);
            case ISwitchExpressionOperation switched:
                return switched.Arms.Select(a => English(a.Value)).FirstOrDefault(e => e is not null);
            default:
                return null;
        }
    }

    /// <summary>What a moment written as text is told to become.</summary>
    internal const string Moment = ", or as Moments.Words (Moments.Read for a reading kept with no zone), in the person's culture";

    /// <summary>What a member marked [EnglishOnly] says to use instead, as its mark names it; null for one not marked.</summary>
    internal static string? EnglishOnly(IMethodSymbol method) => method.OriginalDefinition.GetAttributes()
        .FirstOrDefault(a => a.AttributeClass?.Name == WordsAttributes.EnglishOnly) is { ConstructorArguments.Length: 1 } marked
        && marked.ConstructorArguments[0].Value is string instead ? instead : null;

    /// <summary>Whether code is in a place marked [VerbatimWords] (an agent's or another program's words), which PSG0012
    /// lets be.</summary>
    protected override bool Passes(ISymbol? containing) => WordsAttributes.InVerbatim(containing);

    /// <summary>Whether an operation reads a name (a variable or member called name or ending in Name), said as written.</summary>
    private static bool Named(IOperation operation) => (operation switch
    {
        ILocalReferenceOperation local => local.Local.Name,
        IParameterReferenceOperation parameter => parameter.Parameter.Name,
        IMemberReferenceOperation member => member.Member.Name,
        _ => null,
    }) is { } name && (name == "name" || name.EndsWith("Name", StringComparison.Ordinal));

    /// <summary>Whether an operation is words written in the code: a constant or an interpolation with a letter in its text,
    /// or a choice among values (?:, ??, a switch) one of which is.</summary>
    private static bool Written(IOperation operation) => Text(operation) is { } text && text.Any(char.IsLetter);

    /// <summary>The text of a literal, of a constant kept elsewhere or joined where it reads as words (<see cref="Symbols.IsTitled"/>)
    /// and is not marked [VerbatimWords], or of an interpolation, its holes as {}; of a choice, its first written value's.</summary>
    private static string? Text(IOperation operation) => operation switch
    {
        ILiteralOperation { ConstantValue: { HasValue: true, Value: string text } } => text,
        IFieldReferenceOperation { Field: { IsConst: true } name } when WordsAttributes.InVerbatim(name) => null,
        { ConstantValue: { HasValue: true, Value: string text } } => Symbols.IsTitled(text) ? text : null,
        IInterpolatedStringOperation interpolated => string.Concat(interpolated.Parts.Select(p => p is IInterpolatedStringTextOperation t ? Text(t.Text) : "{}")),
        IConversionOperation { IsImplicit: true } conversion => Text(conversion.Operand),
        IConditionalOperation chosen => Lettered(chosen.WhenTrue) ?? (chosen.WhenFalse is { } otherwise ? Lettered(otherwise) : null),
        ICoalesceOperation coalesced => Lettered(coalesced.Value) ?? Lettered(coalesced.WhenNull),
        ISwitchExpressionOperation switched => switched.Arms.Select(a => Lettered(a.Value)).FirstOrDefault(t => t is not null),
        _ => null,
    };

    /// <summary>Whether an operation is Words said in the person's language as it runs (their Shown), or a choice among
    /// values (?:, ??, ?.) one of which is.</summary>
    private static bool SaidNow(IOperation operation, INamedTypeSymbol words) => operation switch
    {
        IPropertyReferenceOperation { Property.Name: "Shown", Instance.Type: { } of } => SymbolEqualityComparer.Default.Equals(of, words),
        IConditionalAccessOperation access => SaidNow(Unconverted(access.WhenNotNull), words),
        IConditionalOperation chosen => SaidNow(Unconverted(chosen.WhenTrue), words) || (chosen.WhenFalse is { } otherwise && SaidNow(Unconverted(otherwise), words)),
        ICoalesceOperation coalesced => SaidNow(Unconverted(coalesced.Value), words) || SaidNow(Unconverted(coalesced.WhenNull), words),
        _ => false,
    };

    /// <summary>Whether a control's property is one of Avalonia's, registered as its <c>NameProperty</c> on its type or a
    /// base, which ShownWords can give words to (a plain property of a view's own holds data, as a tab's title does).</summary>
    private static bool Backed(IPropertySymbol property)
    {
        for (INamedTypeSymbol? type = property.ContainingType; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(property.Name + "Property").Any(m => m.IsStatic))
            {
                return true;
            }
        }
        return false;
    }

    private static string? Lettered(IOperation operation) => Text(operation) is { } text && text.Any(char.IsLetter) ? text : null;

    private static IOperation Unconverted(IOperation operation) => operation is IConversionOperation { IsImplicit: true } conversion ? Unconverted(conversion.Operand) : operation;

    private static bool Derives(INamedTypeSymbol? type, INamedTypeSymbol from)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(type, from))
            {
                return true;
            }
        }
        return false;
    }
}
