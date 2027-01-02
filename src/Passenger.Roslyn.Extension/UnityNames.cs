using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>The strings a Unity script's calls take naming what its project defines outside its code (<see cref="UnityNameReads"/>).</summary>
public sealed class UnityNames : IExtensionWorkspaceMessageHandler<UnityNamesAsked, UnityNamesFound>
{
    public Task<UnityNamesFound> ExecuteAsync(UnityNamesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        UnityNameReads.ReadAsync(context.Solution, message.Path, cancellationToken);
}

/// <summary>A file's strings naming a tag, layer, scene, Input Manager axis or button, or Input System action, as Roslyn binds
/// them against UnityEngine: a string given to one of Unity's calls taking such a name (<c>CompareTag</c>,
/// <c>LayerMask.NameToLayer</c> and <c>GetMask</c>, <c>SceneManager.LoadScene</c>, <c>Input.GetButton</c> and <c>GetAxis</c>,
/// an action asset's or map's <c>FindAction</c>) by the class declaring it, or set to a GameObject's or component's tag.</summary>
internal static class UnityNameReads
{
    /// <summary>Unity's calls taking a name of a kind, by the class declaring the method and its name.</summary>
    private static readonly Dictionary<(string Type, string Method), UnityNameKind> Calls = new()
    {
        [("UnityEngine.GameObject", "CompareTag")] = UnityNameKind.Tag,
        [("UnityEngine.Component", "CompareTag")] = UnityNameKind.Tag,
        [("UnityEngine.GameObject", "FindWithTag")] = UnityNameKind.Tag,
        [("UnityEngine.GameObject", "FindGameObjectWithTag")] = UnityNameKind.Tag,
        [("UnityEngine.GameObject", "FindGameObjectsWithTag")] = UnityNameKind.Tag,
        [("UnityEngine.LayerMask", "NameToLayer")] = UnityNameKind.Layer,
        [("UnityEngine.LayerMask", "GetMask")] = UnityNameKind.Layer,
        [("UnityEngine.SceneManagement.SceneManager", "LoadScene")] = UnityNameKind.Scene,
        [("UnityEngine.SceneManagement.SceneManager", "LoadSceneAsync")] = UnityNameKind.Scene,
        [("UnityEngine.SceneManagement.SceneManager", "GetSceneByName")] = UnityNameKind.Scene,
        [("UnityEngine.SceneManagement.SceneManager", "UnloadSceneAsync")] = UnityNameKind.Scene,
        [("UnityEngine.Input", "GetButton")] = UnityNameKind.Input,
        [("UnityEngine.Input", "GetButtonDown")] = UnityNameKind.Input,
        [("UnityEngine.Input", "GetButtonUp")] = UnityNameKind.Input,
        [("UnityEngine.Input", "GetAxis")] = UnityNameKind.Input,
        [("UnityEngine.Input", "GetAxisRaw")] = UnityNameKind.Input,
        [("UnityEngine.InputSystem.InputActionAsset", "FindAction")] = UnityNameKind.Action,
        [("UnityEngine.InputSystem.InputActionMap", "FindAction")] = UnityNameKind.Action,
    };

    /// <summary>The classes whose <c>tag</c> property names a tag.</summary>
    private static readonly HashSet<string> Tagged = new(["UnityEngine.GameObject", "UnityEngine.Component"], StringComparer.Ordinal);

    public static async Task<UnityNamesFound> ReadAsync(Solution solution, string path, CancellationToken cancel)
    {
        foreach (DocumentId id in DocumentIdsOf(solution, path))
        {
            if (solution.GetDocument(id) is { } document && await BoundAsync(document, cancel).ConfigureAwait(false) is ({ } root, { } model))
            {
                SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
                return new UnityNamesFound(Read(root, model, text, cancel));
            }
        }
        return new UnityNamesFound([]);
    }

    /// <summary>The file's strings naming one of the project's names, each with its kind and where its characters are.</summary>
    internal static IReadOnlyList<UnityNameRead> Read(SyntaxNode root, SemanticModel model, SourceText text, CancellationToken cancel)
    {
        List<UnityNameRead> reads = [];
        foreach (SyntaxToken token in root.DescendantTokens().Where(t => t.IsKind(SyntaxKind.StringLiteralToken)))
        {
            if (token.Parent is not LiteralExpressionSyntax literal || KindOf(literal, model, cancel) is not { } kind)
            {
                continue;
            }
            bool exact = Exact(token);
            reads.Add(new UnityNameRead(kind, token.ValueText, PlaceAt(text, exact ? token.SpanStart + 1 : token.SpanStart), PlaceAt(text, exact ? token.Span.End - 1 : token.Span.End), exact));
        }
        return reads;
    }

    /// <summary>The kind of name a string literal is given as: an argument of one of Unity's calls taking one, or the value set
    /// to a tag; null for any other.</summary>
    private static UnityNameKind? KindOf(LiteralExpressionSyntax literal, SemanticModel model, CancellationToken cancel)
    {
        if (literal.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call }
            && model.GetOperation(call, cancel) is IInvocationOperation { TargetMethod: var method } invocation
            && Calls.TryGetValue((method.ContainingType.OriginalDefinition.ToDisplayString(), method.Name), out UnityNameKind kind)
            && invocation.Arguments.FirstOrDefault(a => a.Syntax == literal.Parent || a.Value.Syntax == literal
                || a is { ArgumentKind: ArgumentKind.ParamArray, Value: IArrayCreationOperation { Initializer.ElementValues: var given } } && given.Any(e => e.Syntax == literal))?.Parameter is { } parameter
            && (parameter.Type.SpecialType == SpecialType.System_String || parameter.IsParams))
        {
            return kind;
        }
        if (literal.Parent is AssignmentExpressionSyntax { Right: var right, Left: var left } && right == literal
            && model.GetSymbolInfo(left, cancel).Symbol is IPropertySymbol { Name: "tag" } property && Tagged.Contains(property.ContainingType.ToDisplayString()))
        {
            return UnityNameKind.Tag;
        }
        return null;
    }
}
