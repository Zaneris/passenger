using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Roslyn.Extension;

/// <summary>What a C# file declares for the projects that use its own, as one hash: its words but for the bodies of its
/// members and the room between them, as Roslyn's top-level equivalence leaves them, where its type is a class or an interface.
/// Where in doubt a word is taken in: one too many costs an analysis, one too few an answer that is no longer so.</summary>
internal static class DeclaredWords
{
    public static byte[] HashOf(CompilationUnitSyntax root)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Read(root, hash);
        return hash.GetHashAndReset();
    }

    private static void Read(SyntaxNode root, IncrementalHash hash)
    {
        // By a stack of its own: a person's nesting may be deeper than the thread's.
        Stack<SyntaxNodeOrToken> ahead = new([root]);
        while (ahead.TryPop(out SyntaxNodeOrToken next))
        {
            if (next.ContainsDirectives && (next.IsToken || IsBody(next.AsNode()!)))
            {
                // How nullable its annotations are is said between the words, in a body for what follows it too.
                foreach (SyntaxTrivia said in (next.IsToken ? next.AsToken().GetAllTrivia() : next.AsNode()!.DescendantTrivia()).Where(t => t.IsKind(SyntaxKind.NullableDirectiveTrivia)))
                {
                    Add(said.ToString(), hash);
                }
            }
            if (next.IsToken)
            {
                Add(next.AsToken().Text, hash);
            }
            else if (IsBody(next.AsNode()!))
            {
                // That it has one is seen: an accessor without is a field's.
                Add("{}", hash);
            }
            else
            {
                foreach (SyntaxNodeOrToken child in next.ChildNodesAndTokens().Reverse())
                {
                    ahead.Push(child);
                }
            }
        }
    }

    /// <summary>What no other project sees: a member's or an accessor's body in a class or an interface, whichever way it is
    /// written. A struct's are seen: one that says <c>field</c>, or uses a parameter of the struct's own, gives it a field, which
    /// decides what it may stand for. Any other kind of type keeps its bodies too, a union being a struct.</summary>
    private static bool IsBody(SyntaxNode node) => node is BlockSyntax or ArrowExpressionClauseSyntax
        && node.Parent is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or BasePropertyDeclarationSyntax
        && node.FirstAncestorOrSelf<TypeDeclarationSyntax>() is ClassDeclarationSyntax or InterfaceDeclarationSyntax or RecordDeclarationSyntax { RawKind: (int)SyntaxKind.RecordDeclaration };

    private static void Add(string word, IncrementalHash hash)
    {
        hash.AppendData(MemoryMarshal.AsBytes(word.AsSpan()));
        hash.AppendData([0, 0]);
    }
}
