using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>The files of a project's own that source generators' code is made from (a Razor component's markup), as the
/// code's line directives map it there: a span of the code taken to the same text in the file, where the file holds it so.
/// Change Signature and Move to Namespace place their changes so.</summary>
internal static class MadeCode
{
    /// <summary>The span of a file of the project's own that a span of a generator's code is written from, by the code's line
    /// directives, where that file holds the same text there; null where it is none.</summary>
    public static async Task<(AdditionalDocument File, SourceText Text, TextSpan Span)?> SourceOfAsync(Solution solution, SourceGeneratedDocument generated, TextSpan span,
        CancellationToken cancel)
    {
        SyntaxTree tree = (await generated.GetSyntaxTreeAsync(cancel).ConfigureAwait(false))!;
        FileLinePositionSpan mapped = tree.GetMappedLineSpan(span, cancel);
        if (!mapped.HasMappedPath
            || DocumentIdsOf(solution, MappedPath(tree, mapped.Path)).Select(solution.GetAdditionalDocument).OfType<AdditionalDocument>().FirstOrDefault() is not { FilePath: { } } file)
        {
            return null;
        }
        SourceText text = await file.GetTextAsync(cancel).ConfigureAwait(false);
        if (OffsetOf(text, mapped.StartLinePosition) is not { } start || OffsetOf(text, mapped.EndLinePosition) is not { } end || end < start)
        {
            return null;
        }
        TextSpan at = TextSpan.FromBounds(start, end);
        return text.ToString(at) == (await generated.GetTextAsync(cancel).ConfigureAwait(false)).ToString(span) ? (file, text, at) : null;
    }

    /// <summary>A line and character's offset in a text, null where the text has no such place.</summary>
    public static int? OffsetOf(SourceText text, LinePosition position) =>
        position.Line < text.Lines.Count && position.Character <= text.Lines[position.Line].End - text.Lines[position.Line].Start
            ? text.Lines[position.Line].Start + position.Character
            : null;
}
