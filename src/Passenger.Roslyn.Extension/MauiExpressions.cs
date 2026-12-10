using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.LanguageServer.Handler;
using Microsoft.CodeAnalysis.LanguageService;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Xaml.Dialects;
using LspCapabilities = Roslyn.LanguageServer.Protocol.ClientCapabilities;
using LspHover = Roslyn.LanguageServer.Protocol.Hover;
using LspHoverSetting = Roslyn.LanguageServer.Protocol.HoverSetting;
using LspMarkup = Roslyn.LanguageServer.Protocol.MarkupContent;
using LspMarkupKind = Roslyn.LanguageServer.Protocol.MarkupKind;
using LspTextDocumentCapabilities = Roslyn.LanguageServer.Protocol.TextDocumentClientCapabilities;

namespace Passenger.Roslyn.Extension;

/// <summary>Completion at a place in a MAUI XAML file's C# expression (<see cref="MauiExpressionDocument"/>): Roslyn's own,
/// and where a name starts that MAUI may bind to the <c>x:DataType</c>, that type's members first.</summary>
public sealed class MauiExpressionCompletion : IExtensionWorkspaceMessageHandler<MauiExpressionAsked, MauiCompletions>
{
    public async Task<MauiCompletions> ExecuteAsync(MauiExpressionAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (MauiExpressionDocument.ProjectOf(context.Solution, message.Path) is not { } project
            || await MauiExpressionDocument.CodeAsync(project, message.Expression, cancellationToken).ConfigureAwait(false) is not { } code)
        {
            return new MauiCompletions(message.At, []);
        }
        int at = code.CodeAt(message.At);
        List<MauiCompletion> items = [];
        int? start = null;
        if (message.Expression is { DataType: not null, Event: null } && MauiExpressionCode.BoundStart(code.Code, at) is { } bound
            && await MauiExpressionDocument.MakeAsync(project, [message.Expression], bound, cancellationToken).ConfigureAwait(false) is { } bindable)
        {
            (int? from, IReadOnlyList<MauiCompletion> found) = await CompleteAsync(bindable, at, "0", cancellationToken).ConfigureAwait(false);
            start = from;
            items.AddRange(found);
        }
        if (await MauiExpressionDocument.MakeAsync(project, [message.Expression], null, cancellationToken).ConfigureAwait(false) is { } plain)
        {
            (int? from, IReadOnlyList<MauiCompletion> found) = await CompleteAsync(plain, at, "1", cancellationToken).ConfigureAwait(false);
            start ??= from;
            HashSet<string> had = [.. items.Select(i => i.Label)];
            items.AddRange(found.Where(i => !had.Contains(i.Label)));
        }
        return new MauiCompletions(start ?? message.At, items);
    }

    /// <summary>Roslyn's completion at a place of the document's expression, each item's sort text after <paramref name="rank"/>,
    /// so the data type's members come before what the page's code may name.</summary>
    private static async Task<(int? Start, IReadOnlyList<MauiCompletion> Items)> CompleteAsync(MauiExpressionDocument made, int at, string rank, CancellationToken cancel)
    {
        MauiExpressionDocument.Placed placed = made.Expressions[0];
        if (CompletionService.GetService(made.Document) is not { } service)
        {
            return (null, []);
        }
        CompletionList list = await service.GetCompletionsAsync(made.Document, placed.DocumentAt(at), cancellationToken: cancel).ConfigureAwait(false);
        List<MauiCompletion> items = [];
        foreach (CompletionItem item in list.ItemsList)
        {
            if (item.DisplayText.StartsWith("__", StringComparison.Ordinal))
            {
                continue;
            }
            string insert = item.TryGetProperty("InsertionText", out string? written) && written is { Length: > 0 } ? written : item.DisplayText;
            items.Add(new MauiCompletion(item.DisplayTextPrefix + item.DisplayText + item.DisplayTextSuffix, insert, item.Tags.FirstOrDefault() ?? string.Empty,
                item.InlineDescription is { Length: > 0 } inline ? inline : null, rank + item.SortText));
        }
        return (placed.Code.WrittenAt(placed.CodeAt(list.Span.Start)), items);
    }
}

/// <summary>The symbol a place in a MAUI XAML file's C# expression names, as MAUI's source generator binds it.</summary>
public sealed class MauiExpressionSymbol : IExtensionWorkspaceMessageHandler<MauiExpressionAsked, SymbolsFound>
{
    public async Task<SymbolsFound> ExecuteAsync(MauiExpressionAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (MauiExpressionDocument.ProjectOf(context.Solution, message.Path) is not { } project
            || await MauiExpressionDocument.MakeAsync(project, [message.Expression], null, cancellationToken).ConfigureAwait(false) is not { } made)
        {
            return new SymbolsFound([], 0);
        }
        int position = made.Expressions[0].DocumentAt(made.Expressions[0].Code.CodeAt(message.At));
        ISymbol? symbol = await SymbolNames.AtOrBeforeAsync(made.Document, position, cancellationToken).ConfigureAwait(false);
        return new SymbolsFound(symbol is null || symbol.Name.StartsWith("__", StringComparison.Ordinal) ? [] : [SymbolNames.Named(made.Document.Project.Solution, symbol)], 0);
    }
}

/// <summary>The hover card of a place in a MAUI XAML file's C# expression, as the server's own hover answers in C#: its quick
/// info of the code MAUI's source generator writes there, in Markdown; none on what only that code writes.</summary>
public sealed class MauiExpressionHover : IExtensionWorkspaceMessageHandler<MauiExpressionAsked, MauiHover>
{
    private static readonly LspCapabilities Markdown = new()
    {
        TextDocument = new LspTextDocumentCapabilities { Hover = new LspHoverSetting { ContentFormat = [LspMarkupKind.Markdown] } },
    };

    public async Task<MauiHover> ExecuteAsync(MauiExpressionAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (MauiExpressionDocument.ProjectOf(context.Solution, message.Path) is not { } project
            || await MauiExpressionDocument.MakeAsync(project, [message.Expression], null, cancellationToken).ConfigureAwait(false) is not { } made)
        {
            return new MauiHover(null);
        }
        int position = made.Expressions[0].DocumentAt(made.Expressions[0].Code.CodeAt(message.At));
        if (await SymbolFinder.FindSymbolAtPositionAsync(made.Document, position, cancellationToken).ConfigureAwait(false) is { } symbol
            && symbol.Name.StartsWith("__", StringComparison.Ordinal))
        {
            return new MauiHover(null);
        }
        return new MauiHover(await CardAsync(made.Document, position, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>C#'s hover card of a place in a document of Passenger's own making, in Markdown; null where it gives none.</summary>
    internal static async Task<string?> CardAsync(Document document, int position, CancellationToken cancel)
    {
        LspHover? hover = await HoverHandler.GetHoverAsync(document, position, SymbolDescriptionOptions.Default, Markdown, cancel).ConfigureAwait(false);
        return hover?.Contents is { Value: LspMarkup { Value: { Length: > 0 } markdown } } ? markdown : null;
    }
}

/// <summary>Where a MAUI XAML file's expressions name a C# symbol, each bound as MAUI's source generator writes it: a name
/// whose symbol, the definition it was made from, or the field or method the MVVM Toolkit makes it of, has the
/// documentation id asked for.</summary>
public sealed class MauiExpressionUses : IExtensionWorkspaceMessageHandler<MauiUsesAsked, MauiUsesFound>
{
    public async Task<MauiUsesFound> ExecuteAsync(MauiUsesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (MauiExpressionDocument.ProjectOf(context.Solution, message.Path) is not { } project
            || await MauiExpressionDocument.MakeAsync(project, message.Expressions, null, cancellationToken).ConfigureAwait(false) is not { } made
            || await made.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model
            || await made.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
        {
            return new MauiUsesFound([]);
        }
        List<MauiUse> uses = [];
        foreach (MauiExpressionDocument.Placed placed in made.Expressions)
        {
            foreach (SimpleNameSyntax name in root.DescendantNodes(TextSpan.FromBounds(placed.Start, placed.End)).OfType<SimpleNameSyntax>())
            {
                if (!placed.Holds(name.Identifier.SpanStart) || name.Identifier.ValueText.StartsWith("__", StringComparison.Ordinal))
                {
                    continue;
                }
                SymbolInfo bound = model.GetSymbolInfo(name, cancellationToken);
                if ((bound.Symbol is { } symbol ? [symbol] : bound.CandidateSymbols).Any(s => Named(s, message.Id)
                    || ToolkitRenames.MakerOf(s, made.Document.Project.Solution) is { } maker && Named(maker, message.Id)))
                {
                    TextSpan span = name.Identifier.Span;
                    (int start, int end) = placed.Code.WrittenOver(placed.CodeAt(span.Start), placed.CodeAt(span.End));
                    uses.Add(new MauiUse(placed.Index, start, end));
                }
            }
        }
        return new MauiUsesFound(uses);
    }

    /// <summary>Whether a symbol, a method made from a generic or extension one, or a type's constructor is the one asked.</summary>
    internal static bool Named(ISymbol symbol, string id) =>
        symbol.OriginalDefinition.GetDocumentationCommentId() == id
        || (symbol is IMethodSymbol { ReducedFrom: { } reduced } && reduced.OriginalDefinition.GetDocumentationCommentId() == id)
        || (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } made && made.ContainingType.OriginalDefinition.GetDocumentationCommentId() == id);
}

/// <summary>A MAUI XAML file checked as the editor has it, before any build: MAUI's source generator run again over it
/// for its own diagnostics of the file, and each of its C# expressions compiled as the generator writes it, for the
/// errors C# finds there, placed in the expression. The generator writes each expression into the code it makes, which
/// the server parses unchecked, so a file with one nested too deeply to read is not checked.</summary>
public sealed class MauiXamlChecks : IExtensionWorkspaceMessageHandler<MauiChecksAsked, MauiChecksFound>
{
    public async Task<MauiChecksFound> ExecuteAsync(MauiChecksAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        if (SyntaxReads.DocumentIdsOf(solution, message.Path).FirstOrDefault(id => solution.GetAdditionalDocument(id) is not null) is not { } id
            || message.Expressions.Any(MauiExpressionDocument.TooDeep))
        {
            return new MauiChecksFound([]);
        }
        solution = solution.WithAdditionalDocumentText(id, SourceText.From(message.Text, Encoding.UTF8));
        ProjectId projectId = id.ProjectId;
        SourceGeneratorExecutionVersion version = solution.GetSourceGeneratorExecutionVersion(projectId);
        solution = solution.UpdateSpecificSourceGeneratorExecutionVersions(
            new SourceGeneratorExecutionVersionMap(ImmutableSortedDictionary<ProjectId, SourceGeneratorExecutionVersion>.Empty.Add(projectId, version.IncrementMinorVersion())));
        Project project = solution.GetProject(projectId)!;
        List<MauiCheck> checks = [];
        string folder = Path.GetDirectoryName(project.FilePath) ?? string.Empty;
        ImmutableArray<Diagnostic> generated;
        MauiExpressionDocument? made = null;
        SemanticModel? model = null;
        // The generator's runs on the editor's text move the text a Hot Reload patch is made from: never during an update's.
        await GeneratedMarkup.Generating.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            generated = await solution.CompilationState.GetSourceGeneratorDiagnosticsAsync(project.State, cancellationToken).ConfigureAwait(false);
            if (message.Expressions.Count > 0 && (made = await MauiExpressionDocument.MakeAsync(project, message.Expressions, null, cancellationToken).ConfigureAwait(false)) is not null)
            {
                model = await made.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            GeneratedMarkup.Generating.Release();
        }
        foreach (Diagnostic diagnostic in generated)
        {
            FileLinePositionSpan place = diagnostic.Location.GetLineSpan();
            if (diagnostic.Severity is DiagnosticSeverity.Hidden || diagnostic.IsSuppressed || !place.IsValid || place.Path.Length == 0
                || !PathNames.Same(Path.GetFullPath(Path.Combine(folder, place.Path)), message.Path))
            {
                continue;
            }
            checks.Add(new MauiCheck(-1, SyntaxReads.PlaceOf(place.StartLinePosition), 0, 0,
                diagnostic.Severity == DiagnosticSeverity.Error, diagnostic.Id, diagnostic.GetMessage(CultureInfo.InvariantCulture)));
        }
        if (made is not null && model is not null)
        {
            foreach (Diagnostic diagnostic in model.GetDiagnostics(cancellationToken: cancellationToken))
            {
                if (diagnostic.Severity != DiagnosticSeverity.Error
                    || made.Expressions.FirstOrDefault(p => p.Holds(diagnostic.Location.SourceSpan.Start)) is not { } placed)
                {
                    continue;
                }
                TextSpan span = diagnostic.Location.SourceSpan;
                (int start, int end) = placed.Code.WrittenOver(placed.CodeAt(span.Start), placed.CodeAt(Math.Min(span.End, placed.End)));
                checks.Add(new MauiCheck(placed.Index, null, start, end, true, diagnostic.Id, diagnostic.GetMessage(CultureInfo.InvariantCulture)));
            }
        }
        return new MauiChecksFound(checks);
    }
}

/// <summary>A document of MAUI XAML expressions written as MAUI's source generator writes each into the code it makes of
/// the page (<c>Page.xaml.xsg.cs</c>), in a part of the page's class added to its project: one bound to the <c>x:DataType</c>
/// as <c>__source => (code, true)</c>, a root name the type has (MAUI's choice) qualified as <c>__source.Name</c>, a leading
/// <c>.</c> or <c>BindingContext.</c> taken for that type's; an event's handler added to the element's event; any other
/// as a value of the page. The generator's own document maps none of its code to the XAML and holds the file as last
/// saved, so the server answers from this one, whose every place is a place of the expression's code.</summary>
internal sealed class MauiExpressionDocument
{
    private const string Source = "__source.";

    private MauiExpressionDocument(Document document, IReadOnlyList<Placed> expressions)
    {
        Document = document;
        Expressions = expressions;
    }

    public Document Document { get; }

    /// <summary>Each expression's code as written in the document, in the order asked; one too deep to read is left out.</summary>
    public IReadOnlyList<Placed> Expressions { get; }

    /// <summary>An expression's code where the document writes it.</summary>
    /// <param name="Index">Its place in the expressions asked of.</param>
    /// <param name="Start">Where its code starts in the document.</param>
    /// <param name="Code">Its code as MAUI reads it.</param>
    /// <param name="CodeOf">For each character the document writes of it, and its end, the code's place it stands for.</param>
    /// <param name="WrittenOf">For each place of the code, and its end, where the document writes it.</param>
    internal sealed record Placed(int Index, int Start, MauiExpressionCode Code, int[] CodeOf, int[] WrittenOf)
    {
        public int End => Start + CodeOf.Length - 1;

        public bool Holds(int position) => position >= Start && position <= End;

        public int DocumentAt(int code) => Start + WrittenOf[Math.Clamp(code, 0, WrittenOf.Length - 1)];

        public int CodeAt(int position) => CodeOf[Math.Clamp(position - Start, 0, CodeOf.Length - 1)];
    }

    /// <summary>Whether an expression's code is nested too deeply for a parser to be given it.</summary>
    public static bool TooDeep(MauiExpression expression) =>
        MauiExpressionCode.Of(expression.Value, expression.Types) is { } code && CodeBrackets.Expression(code.Code) is null;

    /// <summary>The project the server holds a XAML file in, as one of its additional files; null for none.</summary>
    public static Project? ProjectOf(Solution solution, string path) =>
        SyntaxReads.DocumentIdsOf(solution, path).FirstOrDefault(id => solution.GetAdditionalDocument(id) is not null) is { } id ? solution.GetProject(id.ProjectId) : null;

    /// <summary>An expression's code as MAUI's source generator writes it in a project, what it reads each prefixed type as
    /// asked of the project's compilation, the page's class and the data type; null for none.</summary>
    public static async Task<MauiExpressionCode?> CodeAsync(Project project, MauiExpression expression, CancellationToken cancel) =>
        await project.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation ? CodeOf(compilation, expression) : null;

    private static MauiExpressionCode? CodeOf(Compilation compilation, MauiExpression expression) =>
        MauiExpressionCode.Of(expression.Value, expression.Types,
            new MauiExpressionScope(compilation, TypeOf(compilation, expression.Root), TypeOf(compilation, expression.DataType)));

    private static INamedTypeSymbol? TypeOf(Compilation compilation, string? name) => name is null ? null : compilation.GetTypeByMetadataName(name);

    /// <summary>The expressions written into a document added to a project of the solution; <paramref name="bound"/>, a place
    /// of the first one's code where a name starts, qualified as the data type's whatever the type has. Null where none can
    /// be written.</summary>
    public static async Task<MauiExpressionDocument?> MakeAsync(Project project, IReadOnlyList<MauiExpression> expressions, int? bound, CancellationToken cancel)
    {
        if (await project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation)
        {
            return null;
        }
        StringBuilder text = new("#nullable enable\n");
        List<Placed> placed = [];
        for (int i = 0; i < expressions.Count; i++)
        {
            MauiExpression expression = expressions[i];
            INamedTypeSymbol? root = TypeOf(compilation, expression.Root);
            INamedTypeSymbol? data = TypeOf(compilation, expression.DataType);
            INamedTypeSymbol? owner = TypeOf(compilation, expression.EventOwner);
            if (data is null && expression.DataType is not null)
            {
                // A data type the compilation lacks: what the code names on it can't be told.
                continue;
            }
            if (CodeOf(compilation, expression) is not { } code || CodeBrackets.Expression(code.Code) is not { } parsed)
            {
                continue;
            }
            bool partOfRoot = root is { ContainingType: null, IsGenericType: false, TypeKind: TypeKind.Class };
            if (partOfRoot && !root!.ContainingNamespace.IsGlobalNamespace)
            {
                text.Append("namespace ").Append(root.ContainingNamespace.ToDisplayString()).Append(" {\n");
            }
            text.Append(partOfRoot ? $"partial class {root!.Name} {{\n" : "internal static class __PassengerXaml {\n");
            text.Append(partOfRoot ? "private void " : "private static void ").Append("__PassengerExpression").Append(i.ToString(CultureInfo.InvariantCulture)).Append("() {\n");
            string chars = Chars(code.Code, parsed, compilation, data, root);
            (string written, int[] codeOf, int[] writtenOf) = owner is not null || data is null
                ? (chars, [.. Enumerable.Range(0, chars.Length + 1)], [.. Enumerable.Range(0, chars.Length + 1)])
                : Qualified(chars, data, i == 0 ? bound : null);
            if (owner is not null && expression.Event is { } name)
            {
                text.Append("default(").Append(owner.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).Append(")!.").Append(name).Append(" += (");
            }
            else if (data is not null)
            {
                text.Append("global::System.Func<").Append(data.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).Append(", object?> __value = __source => (");
            }
            else
            {
                text.Append("object? __value = (");
            }
            placed.Add(new Placed(i, text.Length, code, codeOf, writtenOf));
            text.Append(written).Append("\n);\n}\n}\n");
            if (partOfRoot && !root!.ContainingNamespace.IsGlobalNamespace)
            {
                text.Append("}\n");
            }
        }
        if (placed.Count == 0)
        {
            return null;
        }
        Document document = project.AddDocument("__PassengerMauiExpressions.cs", SourceText.From(text.ToString(), Encoding.UTF8));
        return new MauiExpressionDocument(document, placed);
    }

    /// <summary>The code with each one-character string given as a method's argument where the parameter is a char written as
    /// a char, as the generator writes it: the method found by its name and argument count on the data type, the page, then
    /// <c>string</c>. A character whose char is written longer than its string is left a string.</summary>
    private static string Chars(string code, ExpressionSyntax parsed, Compilation compilation, ITypeSymbol? data, ITypeSymbol? root)
    {
        char[] chars = code.ToCharArray();
        foreach (LiteralExpressionSyntax literal in parsed.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>())
        {
            if (literal.IsKind(SyntaxKind.StringLiteralExpression) && literal.Token.ValueText.Length == 1 && literal.Span.Length == 3
                && literal.Token.ValueText[0] is not '\'' and not '\\' && ParameterOf(literal, compilation, data, root)?.SpecialType == SpecialType.System_Char)
            {
                chars[literal.SpanStart] = '\'';
                chars[literal.Span.End - 1] = '\'';
            }
        }
        return new string(chars);
    }

    /// <summary>The type of the parameter a literal is given as, of a method of the data type, the page or <c>string</c>
    /// with as many parameters as the call has arguments; null where it is no argument of such a call.</summary>
    private static ITypeSymbol? ParameterOf(LiteralExpressionSyntax literal, Compilation compilation, ITypeSymbol? data, ITypeSymbol? root)
    {
        if (literal.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } arguments } argument)
        {
            return null;
        }
        string? name = call.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.Text,
            MemberAccessExpressionSyntax access => access.Name.Identifier.Text,
            _ => null,
        };
        int index = arguments.Arguments.IndexOf(argument);
        foreach (ITypeSymbol? type in (ITypeSymbol?[])[data, root, compilation.GetSpecialType(SpecialType.System_String)])
        {
            for (ITypeSymbol? at = type; at is not null && name is not null; at = at.BaseType)
            {
                if (at.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == arguments.Arguments.Count) is { } method)
                {
                    return index < method.Parameters.Length ? method.Parameters[index].Type : null;
                }
            }
        }
        return null;
    }

    /// <summary>The code with each root name the data type has qualified as <c>__source.Name</c>, as MAUI's generator
    /// writes it: not a member's name after a dot, an argument's name, nor a lambda's parameter; a leading <c>.</c> or
    /// <c>BindingContext.</c> dropped, the name after it read as the type's.</summary>
    private static (string Written, int[] CodeOf, int[] WrittenOf) Qualified(string code, ITypeSymbol data, int? bound)
    {
        HashSet<int> dropped = [];
        int body = 0;
        if (code.Length > 1 && code[0] == '.' && char.IsLetter(code[1]))
        {
            dropped.Add(0);
            body = 1;
        }
        else if (code.StartsWith("BindingContext.", StringComparison.Ordinal))
        {
            dropped.UnionWith(Enumerable.Range(0, "BindingContext.".Length));
            body = "BindingContext.".Length;
        }
        string read = code[body..];
        HashSet<int> qualified = [];
        foreach (IdentifierNameSyntax name in CodeBrackets.Expression(read)?.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>() ?? [])
        {
            string named = name.Identifier.ValueText;
            if (name.IsMissing || named.StartsWith("__", StringComparison.Ordinal) || IsMemberName(name) || IsParameter(name, named) || !MauiExpressionScope.HasMember(data, named, methods: true))
            {
                continue;
            }
            qualified.Add(body + name.SpanStart);
        }
        if (bound is { } at && at >= body)
        {
            qualified.Add(at);
        }
        StringBuilder written = new();
        List<int> codeOf = [];
        int[] writtenOf = new int[code.Length + 1];
        for (int c = 0; c <= code.Length; c++)
        {
            if (qualified.Contains(c))
            {
                foreach (char q in Source)
                {
                    written.Append(q);
                    codeOf.Add(c);
                }
            }
            writtenOf[c] = written.Length;
            if (c < code.Length && !dropped.Contains(c))
            {
                written.Append(code[c]);
                codeOf.Add(c);
            }
        }
        codeOf.Add(code.Length);
        return (written.ToString(), [.. codeOf], writtenOf);
    }

    private static bool IsMemberName(IdentifierNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Name == name,
        MemberBindingExpressionSyntax => true,
        QualifiedNameSyntax qualified => qualified.Right == name,
        AliasQualifiedNameSyntax aliased => aliased.Name == name,
        NameColonSyntax or NameEqualsSyntax => true,
        _ => false,
    };

    private static bool IsParameter(IdentifierNameSyntax name, string named) =>
        name.Ancestors().OfType<AnonymousFunctionExpressionSyntax>().Any(f => f switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText == named,
            ParenthesizedLambdaExpressionSyntax lambda => lambda.ParameterList.Parameters.Any(p => p.Identifier.ValueText == named),
            AnonymousMethodExpressionSyntax method => method.ParameterList?.Parameters.Any(p => p.Identifier.ValueText == named) == true,
            _ => false,
        });
}
