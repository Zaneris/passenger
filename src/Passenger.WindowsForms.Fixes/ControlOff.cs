using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Simplification;

namespace Passenger.WindowsForms.Fixes;

/// <summary>A button or a menu item whose one handler works on Windows alone, and the constructors it can be turned off in elsewhere: a person sees there that it does
/// nothing, and the handler is said to be Windows' alone.</summary>
internal sealed class ControlOff
{
    private const string Made = "InitializeComponent", IsOn = "Enabled";

    private readonly IMethodSymbol handler;
    private readonly ISymbol control;
    private readonly List<SyntaxNode> after;

    private ControlOff(IMethodSymbol handler, ISymbol control, List<SyntaxNode> after) => (this.handler, this.control, this.after) = (handler, control, after);

    public string Name => control.Name;

    /// <summary>The control a method is the handler of; null where it handles more than one's event, none that can be turned off, or is called besides.</summary>
    public static async Task<ControlOff?> OfAsync(Solution solution, IMethodSymbol handler, CancellationToken cancel)
    {
        if (handler is not { IsStatic: false, ReturnsVoid: true, Parameters.Length: 2, ContainingType: { } form } || handler.Parameters[0].Type.SpecialType != SpecialType.System_Object)
        {
            return null;
        }
        ISymbol? control = null;
        foreach (ReferenceLocation place in (await SymbolFinder.FindReferencesAsync(handler, solution, cancel).ConfigureAwait(false)).SelectMany(each => each.Locations))
        {
            if (await NodeAsync(place.Document, place.Location, cancel).ConfigureAwait(false) is not { } named || Subscribed(named.Model, named.Node, cancel) is not { } found || control is not null)
            {
                return null;
            }
            control = found;
        }
        if (control is null || (control as IFieldSymbol)?.Type is not { } type || !Bases(type).Any(each => each.GetMembers(IsOn).OfType<IPropertySymbol>().Any(property => property is { IsStatic: false, SetMethod.DeclaredAccessibility: Accessibility.Public })))
        {
            return null;
        }
        List<SyntaxNode> after = [];
        foreach (IMethodSymbol made in form.GetMembers(Made).OfType<IMethodSymbol>())
        {
            foreach (ReferenceLocation place in (await SymbolFinder.FindReferencesAsync(made, solution, cancel).ConfigureAwait(false)).SelectMany(each => each.Locations))
            {
                if (await NodeAsync(place.Document, place.Location, cancel).ConfigureAwait(false) is { } named && named.Model.GetEnclosingSymbol(named.Node.SpanStart, cancel) is IMethodSymbol { MethodKind: MethodKind.Constructor } maker
                    && SymbolEqualityComparer.Default.Equals(maker.ContainingType, form) && Places.Up<IExpressionStatementOperation>(named.Model, named.Node, cancel) is { } statement)
                {
                    after.Add(statement.Syntax);
                }
            }
        }
        return after.Count == 0 ? null : new ControlOff(handler, control, after);
    }

    /// <summary>The solution with the control off elsewhere as each constructor has made it, and its handler marked.</summary>
    public async Task<Solution> ChangedAsync(Solution solution, CancellationToken cancel)
    {
        SolutionEditor all = new(solution);
        foreach (IGrouping<SyntaxTree, SyntaxNode> file in after.GroupBy(each => each.SyntaxTree))
        {
            DocumentEditor editor = await all.GetDocumentEditorAsync(solution.GetDocumentId(file.Key), cancel).ConfigureAwait(false);
            SyntaxGenerator made = editor.Generator;
            foreach (SyntaxNode statement in file)
            {
                SyntaxNode question = made.InvocationExpression(made.MemberAccessExpression(made.DottedName("System.OperatingSystem").WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation), "IsWindows"));
                editor.InsertAfter(statement, made.ExpressionStatement(made.AssignmentStatement(made.MemberAccessExpression(made.IdentifierName(control.Name), IsOn), question)).WithAdditionalAnnotations(Formatter.Annotation));
            }
        }
        SyntaxNode written = await handler.DeclaringSyntaxReferences[0].GetSyntaxAsync(cancel).ConfigureAwait(false);
        DocumentEditor holder = await all.GetDocumentEditorAsync(solution.GetDocumentId(written.SyntaxTree), cancel).ConfigureAwait(false);
        holder.AddAttribute(written, OnlyOnWindows.Mark(holder.Generator));
        return all.GetChangedSolution();
    }

    /// <summary>The control whose event a method is given to (<c>button.Click += Clicked</c>); null for any other use of the method.</summary>
    private static ISymbol? Subscribed(SemanticModel model, SyntaxNode named, CancellationToken cancel) =>
        Places.Up<IEventAssignmentOperation>(model, named, cancel) is { Adds: true, EventReference: IEventReferenceOperation { Instance: IFieldReferenceOperation { Field: var field } } } ? field : null;

    private static async Task<(SemanticModel Model, SyntaxNode Node)?> NodeAsync(Document document, Location place, CancellationToken cancel) =>
        await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is { } model && await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is { } root
            ? (model, root.FindNode(place.SourceSpan, getInnermostNodeForTie: true)) : null;

    private static IEnumerable<ITypeSymbol> Bases(ITypeSymbol type)
    {
        for (ITypeSymbol? each = type; each is not null; each = each.BaseType)
        {
            yield return each;
        }
    }
}
