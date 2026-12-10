using Microsoft.CodeAnalysis.CSharp;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Languages.TextMate;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>The colours and folds a language has before any language server answers: C#'s own parse, a TextMate
/// grammar's for the files beside it, a scan of XML's tags or JSON's brackets, or none.</summary>
public static class Highlighters
{
    /// <param name="options">A C# file's preprocessor symbols (<see cref="CSharpParsing"/>), a Debug build's when not given.</param>
    public static IHighlighter? For(Language language, TextDocument document, CSharpParseOptions? options = null) =>
        language.Parsed ? new CSharpHighlighter(document, options)
        : language.Grammar is { } grammar ? TextMateHighlighter.For(grammar, document, language.LineComment)
        : null;

    /// <summary>What finds a file's folds: its language's own finder where it has one (a scan of its text, its server's
    /// answers), else the parse that colours it, C#'s, or its grammar's runs of line comments; null for a language with none
    /// of them.</summary>
    public static IFoldFinder? FoldsFor(Language language, TextDocument document, IHighlighter? colours) =>
        language.Folds?.Invoke(document) ?? colours switch
        {
            CSharpHighlighter parse => parse,
            TextMateHighlighter grammar when language.LineComment is not null => grammar,
            _ => null,
        };
}
