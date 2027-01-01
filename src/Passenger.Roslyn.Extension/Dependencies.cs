using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>A level of the dependency map (<see cref="DependenciesAsked"/>): the solution's projects and their references, or
/// a project's namespaces, a namespace's types or a type's members, each with what it depends on as the compiler binds it.</summary>
public sealed class Dependencies : IExtensionWorkspaceMessageHandler<DependenciesAsked, DependenciesFound>
{
    public Task<DependenciesFound> ExecuteAsync(DependenciesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        DependencyMap.LevelAsync(context.Solution, message.Of, ChosenFrameworksHandler.Unchosen(context.Solution, message.Frameworks), message.Rules, cancellationToken);
}

/// <summary>The map's node of a place in a document (<see cref="DependencyPlace"/>), which the map opens on.</summary>
public sealed class DependencyAt : IExtensionDocumentMessageHandler<Caret, DependencyPlace>
{
    public async Task<DependencyPlace> ExecuteAsync(Caret message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken)
    {
        Document document = context.Document();
        SourceText text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        return new DependencyPlace(await DependencyMap.PlaceAsync(document, WrittenPlaces.Offset(text, message.At), cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Who reaches a symbol or a change, several levels up, and the tests that do (<see cref="ReachAsked"/>).</summary>
public sealed class CodeReach : IExtensionWorkspaceMessageHandler<ReachAsked, ReachFound>
{
    public Task<ReachFound> ExecuteAsync(ReachAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        DependencyMap.ReachAsync(context.Solution, message, ChosenFrameworksHandler.Unchosen(context.Solution, message.Frameworks),
            static async (document, cancel) => new Held(await SyntaxTreeIndex.GetRequiredIndexAsync(document, cancel).ConfigureAwait(false)), cancellationToken);

    /// <summary>Roslyn's own index of a document, which it keeps, so no document is parsed for it again.</summary>
    private sealed class Held(SyntaxTreeIndex index) : INamesHeld
    {
        public bool MayHold(string name) => index.ProbablyContainsIdentifier(name);

        public bool Makes => index.ContainsImplicitObjectCreation || index.ContainsThisConstructorInitializer || index.ContainsExplicitBaseConstructorInitializer;

        public bool Indexes => index.ContainsExplicitOrImplicitElementAccessExpression;
    }
}

/// <summary>The uses in a document that break a folder's layer rules (<see cref="LayersAsked"/>), each where it is written.</summary>
public sealed class LayerChecks : IExtensionDocumentMessageHandler<LayersAsked, LayersBroken>
{
    public async Task<LayersBroken> ExecuteAsync(LayersAsked message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken) =>
        new(await DependencyMap.BrokenAsync(context.Document(), message.Rules, cancellationToken).ConfigureAwait(false));
}

/// <summary>A class diagram's types (<see cref="DiagramAsked"/>): each found by the name a .cd writes it with, else, renamed
/// or moved to another namespace, as the one type its file declares that no other name asked finds, else by its map id;
/// with its members, its bases and what its fields and properties hold, as the compiler binds them.</summary>
public sealed class ClassDiagram : IExtensionWorkspaceMessageHandler<DiagramAsked, DiagramFound>
{
    public Task<DiagramFound> ExecuteAsync(DiagramAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        DiagramReads.TypesAsync(context.Solution, message, ChosenFrameworksHandler.Unchosen(context.Solution, message.Frameworks), cancellationToken);
}
