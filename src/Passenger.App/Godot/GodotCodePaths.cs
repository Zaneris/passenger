using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Godot;

/// <summary>The res:// paths a Godot game's C# writes in its strings, read from a file's own syntax, so a move is followed there whether or
/// not the language server has loaded the game (#4256).</summary>
internal static class GodotCodePaths
{
    /// <summary>The edits a C# file takes as files and folders move (<see cref="GodotScenes.Moved"/>): each string that is such a path
    /// whole, written as its characters, plain or verbatim.</summary>
    public static IReadOnlyList<TextEdit> MovedEdits(string text, IReadOnlyList<(string From, string To)> moves)
    {
        if (!moves.Any(m => text.Contains(m.From, StringComparison.Ordinal)))
        {
            return [];
        }
        List<TextEdit> edits = [];
        foreach (SyntaxToken token in CSharpParsing.Parse(text).GetRoot().DescendantTokens().Where(t => t.IsKind(SyntaxKind.StringLiteralToken)))
        {
            int start = token.Text.StartsWith('@') ? 2 : 1;
            if (token.Text.Length == token.ValueText.Length + start + 1 && GodotScenes.Moved(moves, token.ValueText) is { } now)
            {
                edits.Add(new TextEdit(token.SpanStart + start, token.ValueText.Length, now));
            }
        }
        return edits;
    }
}
