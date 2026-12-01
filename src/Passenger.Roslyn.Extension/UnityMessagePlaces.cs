using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Unity.Analyzers;

namespace Passenger.Roslyn.Extension;

/// <summary>Where a script's code may declare one of Unity's messages (<see cref="UnityScriptMessages"/>) as its name is
/// typed, and the message written there: in a class deriving from MonoBehaviour or ScriptableObject, where a member of its
/// own begins, after any access modifiers and a <c>void</c> typed; never inside a member, nor at a declared method's name.</summary>
internal static class UnityMessagePlaces
{
    /// <summary>The access modifiers a message may be written with.</summary>
    private static readonly SyntaxKind[] Access = [SyntaxKind.PrivateKeyword, SyntaxKind.ProtectedKeyword, SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword];

    /// <summary>The place at <paramref name="position"/> (the caret, after any name typed), or null where no message goes.</summary>
    public static UnityMessagePlace? At(SyntaxNode root, SemanticModel model, int position, CancellationToken cancel)
    {
        if (position <= 0)
        {
            return null;
        }
        SyntaxToken left = root.FindToken(position - 1);
        if (left.SpanStart >= position)
        {
            left = left.GetPreviousToken();
        }
        // The name typed so far, which a declared method's name (followed by its parameters) is not.
        bool named = left.IsKind(SyntaxKind.IdentifierToken) && left.Span.End >= position;
        if (named && left.GetNextToken().IsKind(SyntaxKind.OpenParenToken))
        {
            return null;
        }
        SyntaxToken before = named ? left.GetPreviousToken() : left;
        int start = named ? left.SpanStart : position;
        bool voided = before.IsKind(SyntaxKind.VoidKeyword);
        if (voided)
        {
            start = before.SpanStart;
            before = before.GetPreviousToken();
        }
        List<string> modifiers = [];
        while (Array.IndexOf(Access, before.Kind()) >= 0)
        {
            modifiers.Insert(0, before.Text);
            start = before.SpanStart;
            before = before.GetPreviousToken();
        }
        if (before.Parent?.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault() is not { } declaration
            || !(before == declaration.OpenBraceToken || declaration.Members.Any(m => m.GetLastToken() == before && m.Span.End <= start))
            || position > declaration.CloseBraceToken.SpanStart && !declaration.CloseBraceToken.IsMissing
            || model.GetDeclaredSymbol(declaration, cancel) is not { } type)
        {
            return null;
        }
        ImmutableArray<UnityScriptMessage> messages = UnityScriptMessages.Of(type);
        if (messages.IsEmpty)
        {
            return null;
        }
        // A method of the class's own by a message's name already is that message, but the one being typed.
        HashSet<string> declared = [.. type.GetMembers().OfType<IMethodSymbol>()
            .Where(m => m.MethodKind == MethodKind.Ordinary && !m.DeclaringSyntaxReferences.Any(r => r.SyntaxTree == root.SyntaxTree && r.Span.Contains(start)))
            .Select(m => m.Name)];
        ImmutableArray<UnityScriptMessage> offered = [.. messages.Where(m => !declared.Contains(m.Name)
            && m.Parameters.All(p => !UnityScriptMessage.IsUnitys(p.Type) || model.Compilation.GetTypeByMetadataName($"{UnityScriptMessages.Namespace}.{p.Type}") is not null))];
        return offered.IsEmpty ? null : new UnityMessagePlace(start, modifiers, offered);
    }

    /// <summary>A message's declaration as written at a place: the modifiers typed, else <paramref name="access"/>, then void,
    /// its name and its parameters, each Unity type named as the code at the place names it.</summary>
    public static string Signature(UnityScriptMessage message, UnityMessagePlace place, string access, SemanticModel model)
    {
        string modifiers = place.Modifiers.Count > 0 ? string.Join(" ", place.Modifiers) + " " : access.Length > 0 ? access + " " : string.Empty;
        IEnumerable<string> parameters = message.Parameters.Select(p => $"{TypeName(p.Type, model, place.Start)} {p.Name}");
        return $"{modifiers}void {message.Name}({string.Join(", ", parameters)})";
    }

    /// <summary>A parameter's type as the code at a place names it: C#'s own as it is, UnityEngine's by its shortest name there.</summary>
    private static string TypeName(string type, SemanticModel model, int position) =>
        UnityScriptMessage.IsUnitys(type) && model.Compilation.GetTypeByMetadataName($"{UnityScriptMessages.Namespace}.{type}") is { } found
            ? found.ToMinimalDisplayString(model, position)
            : type;
}

/// <summary>Where a message is written (<see cref="UnityMessagePlaces"/>): from <see cref="Start"/>, the first modifier or
/// what is typed, with the access modifiers typed, the messages its class does not declare yet.</summary>
internal sealed record UnityMessagePlace(int Start, IReadOnlyList<string> Modifiers, ImmutableArray<UnityScriptMessage> Messages);
