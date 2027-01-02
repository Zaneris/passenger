using Microsoft.CodeAnalysis.CSharp;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Languages.TextMate;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>The colours and folds a language has before any language server answers: C#'s own parse, a TextMate
/// grammar's for the files beside it, a language's own reading of each line (Unity's assets), a scan of XML's tags or JSON's
/// brackets, or none.</summary>
public static class Highlighters
{
    /// <param name="options">A C# file's preprocessor symbols (<see cref="CSharpParsing"/>), a Debug build's when not given.</param>
    /// <param name="basic">Whether its code is Visual Basic's where it doesn't say (<see cref="Language.BasicGrammar"/>).</param>
    public static IHighlighter? For(Language language, TextDocument document, CSharpParseOptions? options = null, bool basic = false) =>
        language.Parsed ? new CSharpHighlighter(document, options)
        : language.Colours is { } colours ? colours(document)
        : (basic ? language.BasicGrammar ?? language.Grammar : language.Grammar) is { } grammar ? TextMateHighlighter.For(grammar, document, language.LineComment)
        : null;

    /// <summary>What finds a file's folds: its server's answers where its language folds so, beside its grammar's runs of
    /// line comments; its language's own scan of its text; else the parse that colours it, C#'s, or its grammar's runs of
    /// line comments; null for a language with none of them.</summary>
    public static IFoldFinder? FoldsFor(Language language, TextDocument document, IHighlighter? colours) =>
        language.FoldsByServer ? new ServerFolds(document, language.LineComment, language.LineComment is null ? null : colours as TextMateHighlighter)
        : language.Folds?.Invoke(document) ?? colours switch
        {
            CSharpHighlighter parse => parse,
            TextMateHighlighter grammar when language.LineComment is not null => grammar,
            _ => null,
        };
}
