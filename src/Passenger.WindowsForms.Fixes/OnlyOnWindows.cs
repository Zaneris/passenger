using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using System.Linq;
using System.Resources;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Simplification;

namespace Passenger.WindowsForms.Fixes;

/// <summary>What a place that does its work on Windows alone can become (PWF1001 to PWF1003, PWF1101, PWF1201): run there only, with or without another way elsewhere, or
/// have its value there only, where the code around it still compiles; its method left at once elsewhere; or the method said to be Windows' alone, by
/// which the compiler tells whoever calls it.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, LanguageNames.VisualBasic)]
[Shared]
public sealed class OnlyOnWindows : CodeFixProvider
{
    private static readonly ResourceManager Names = new("Passenger.WindowsForms.Fixes.Titles", typeof(OnlyOnWindows).Assembly);

    public override ImmutableArray<string> FixableDiagnosticIds => ["PWF1001", "PWF1002", "PWF1003", "PWF1101", "PWF1201"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SemanticModel? model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        SyntaxNode? root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (model is null || root?.FindNode(context.Span, getInnermostNodeForTie: true) is not { } at || Places.Asked(model, at, context.CancellationToken) is not { } asked
            || model.Compilation.GetTypeByMetadataName("System.OperatingSystem") is not { } system || system.GetMembers("IsWindows").IsEmpty)
        {
            return;
        }
        IMethodSymbol? method = Places.Method(model, at, context.CancellationToken);
        if (Places.Statement(asked) is { } statement)
        {
            // A program's own statements stand each in a node of its own, where two can't take the place of one.
            if (Parted.Of(model, statement) is { } parted && (parted.Outer.Count == 0 || method is not { Name: WellKnownMemberNames.TopLevelStatementsEntryPointMethodName }))
            {
                Func<SyntaxGenerator, SyntaxNode, SyntaxNode[]> alone = (made, question) => [.. parted.Before(made, isSet: true), made.IfStatement(question, [parted.Inside(made)])];
                if (statement is not (IVariableDeclarationGroupOperation or IReturnOperation) && (!parted.Ends || await CompilesAsync(statement.Syntax, alone).ConfigureAwait(false)))
                {
                    Offer("Statement", statement.Syntax, alone);
                }
                // One that is never gone on behind may have to end elsewhere too, where nothing comes after it.
                foreach (bool leaves in parted.Ends ? [false, true] : new[] { false })
                {
                    Func<SyntaxGenerator, SyntaxNode, SyntaxNode[]> otherwise = (made, question) =>
                        [.. parted.Before(made, isSet: false), made.IfStatement(question, [parted.Inside(made)], parted.Elsewhere(made, leaves))];
                    if (!parted.Ends || await CompilesAsync(statement.Syntax, otherwise).ConfigureAwait(false))
                    {
                        Offer("Otherwise", statement.Syntax, otherwise);
                        break;
                    }
                }
            }
            if (method is not null && Places.IsFirst(statement) && Places.CanLeave(method))
            {
                Offer("Leave", statement.Syntax, (made, question) => [made.IfStatement(made.LogicalNotExpression(question), [made.ReturnStatement()]), statement.Syntax.WithoutTrivia()]);
            }
        }
        else if (Places.Only(asked) is { Condition.Syntax: var condition })
        {
            Offer("Statement", condition, (made, question) => [made.LogicalAndExpression(condition.WithoutTrivia(), question)]);
        }
        if (Places.IsRead(asked) && Needed.With(asked) is { Type: { SpecialType: not SpecialType.System_Void, IsAnonymousType: false } type, Syntax: var value } needed && Places.IsRead(needed))
        {
            Func<SyntaxGenerator, SyntaxNode, SyntaxNode[]> become = (made, question) => [Apart(made, type.SpecialType == SpecialType.System_Boolean ? made.LogicalAndExpression(question, value.WithoutTrivia())
                : made.ConditionalExpression(question, value.WithoutTrivia(), Nothing.Of(made, model.Compilation, type)))];
            if (Places.GivenBesides(model, value) is { } besides && (needed == asked || await CompilesAsync(value, become).ConfigureAwait(false)) && (besides.Length == 0 || await HaveValues(besides, Changed(value, become)).ConfigureAwait(false)))
            {
                Offer("Value", value, become);
            }
        }
        if (method is { MethodKind: MethodKind.Ordinary or MethodKind.Constructor, IsImplicitlyDeclared: false, IsOverride: false, ExplicitInterfaceImplementations.IsEmpty: true, DeclaringSyntaxReferences: { Length: 1 } declared }
            && model.Compilation.GetTypeByMetadataName("System.Runtime.Versioning.SupportedOSPlatformAttribute") is not null
            && await declared[0].GetSyntaxAsync(context.CancellationToken).ConfigureAwait(false) is { } written && written != root)
        {
            if (await ControlOff.OfAsync(context.Document.Project.Solution, method, context.CancellationToken).ConfigureAwait(false) is { } off)
            {
                // The words name the control, which tells one button's change from another's too where all of a file are done at once.
                context.RegisterCodeFix(CodeAction.Create(string.Format(CultureInfo.InvariantCulture, Said("Control").Replace("{control}", "{0}"), off.Name), cancel => off.ChangedAsync(context.Document.Project.Solution, cancel), equivalenceKey: "Control"), context.Diagnostics);
            }
            Offer("Method", written, (made, _) => [made.AddAttributes(written, Mark(made))]);
        }

        void Offer(string words, SyntaxNode old, Func<SyntaxGenerator, SyntaxNode, SyntaxNode[]> become) => context.RegisterCodeFix(
            CodeAction.Create(Said(words), _ => Task.FromResult(Changed(old, become)), equivalenceKey: words), context.Diagnostics);

        Document Changed(SyntaxNode old, Func<SyntaxGenerator, SyntaxNode, SyntaxNode[]> become)
        {
            SyntaxGenerator made = SyntaxGenerator.GetGenerator(context.Document);
            SyntaxNode question = made.InvocationExpression(made.MemberAccessExpression(made.TypeExpression(system).WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation), "IsWindows"));
            SyntaxNode[] nodes = [.. become(made, question).Select(node => node.WithAdditionalAnnotations(Formatter.Annotation))];
            nodes[0] = nodes[0].WithLeadingTrivia(old.GetLeadingTrivia());
            nodes[nodes.Length - 1] = nodes[nodes.Length - 1].WithTrailingTrivia(old.GetTrailingTrivia());
            return context.Document.WithSyntaxRoot(nodes.Length == 1 ? root.ReplaceNode(old, nodes[0]) : root.ReplaceNode(old, nodes));
        }

        // On which way out of a condition a variable has its value C#'s compiler knows, and refuses the code of any other. Visual Basic's takes it: a number is zero there, a text Nothing.
        async Task<bool> HaveValues(ITypeSymbol[] besides, Document changed) => model.Language == LanguageNames.VisualBasic ? besides.All(each => each.IsValueType)
            : await changed.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is { } after && Errors(after) <= Errors(model);

        async Task<bool> CompilesAsync(SyntaxNode old, Func<SyntaxGenerator, SyntaxNode, SyntaxNode[]> become) =>
            await Changed(old, become).GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is { } after && Errors(after) <= Errors(model);

        // Visual Basic's compiler only warns of a function that ends without giving a value.
        int Errors(SemanticModel read) => read.GetDiagnostics(cancellationToken: context.CancellationToken).Count(each => each.Severity == DiagnosticSeverity.Error || each.Id is "BC42105" or "BC42107" or "BC42353" or "BC42355");
    }

    /// <summary>The attribute that says a method is Windows' alone.</summary>
    internal static SyntaxNode Mark(SyntaxGenerator made) => made.Attribute("System.Runtime.Versioning.SupportedOSPlatform", made.LiteralExpression("windows")).WithAdditionalAnnotations(Simplifier.Annotation);

    private static string Said(string words) => new LocalizableResourceString(words, Names, typeof(OnlyOnWindows)).ToString();

    /// <summary>An expression in brackets, which go again where nothing around it needs them: what the opposite of it is asked of.</summary>
    private static SyntaxNode Apart(SyntaxGenerator made, SyntaxNode expression) => made.LogicalNotExpression(expression).ChildNodes().Last();
}
