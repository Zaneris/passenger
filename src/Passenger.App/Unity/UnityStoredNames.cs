using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.App.Unity;

/// <summary>A field of a Unity script renamed with the values its assets store under its old name kept.</summary>
internal static class UnityStoredNames
{
    /// <summary>The namespace of Unity's attribute that says a field's earlier name.</summary>
    private const string SerializationNamespace = "UnityEngine.Serialization";

    /// <summary>The edits giving the field declared at an offset of a C# text <c>[FormerlySerializedAs("old")]</c>, a line above
    /// its declaration at its indent, or before it where other code shares its line, and the namespace's using after the
    /// file's last where it has none; none where the declaration declares more than one field, which the attribute would
    /// name for each.</summary>
    public static IReadOnlyList<TextEdit> KeptUnder(string code, int offset, string old)
    {
        SyntaxTree tree = CSharpParsing.Parse(code);
        CompilationUnitSyntax root = (CompilationUnitSyntax)tree.GetRoot();
        if (root.FindToken(offset).Parent?.FirstAncestorOrSelf<FieldDeclarationSyntax>() is not { Declaration.Variables.Count: 1 } field)
        {
            return [];
        }
        string ending = code.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string before = code[TextNavigation.LineStart(code, field.SpanStart)..field.SpanStart];
        string apart = string.IsNullOrWhiteSpace(before) ? ending + before : " ";
        List<TextEdit> edits = [new TextEdit(field.SpanStart, 0, $"[FormerlySerializedAs({SymbolDisplay.FormatLiteral(old, quote: true)})]{apart}")];
        bool imported = root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>()
            .Any(u => u.Alias is null && u.StaticKeyword.IsKind(SyntaxKind.None) && u.Name?.ToString() == SerializationNamespace);
        if (!imported)
        {
            string import = $"using {SerializationNamespace};";
            (int place, string written) = (0, import + ending + ending);
            if (root.Usings.LastOrDefault() is { } last)
            {
                // Code behind the last using on its line stays behind this one too.
                int next = TextNavigation.NextLineStart(code, last.Span.End);
                (place, written) = last.GetLastToken().GetNextToken().SpanStart is var follows && follows > 0 && follows < next ? (last.Span.End, $" {import}") : (next, import + ending);
            }
            edits.Insert(0, new TextEdit(place, 0, written));
        }
        return edits;
    }
}
