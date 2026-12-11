using System.Collections.Immutable;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.DocumentationComments;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.MetadataAsSource;
using Microsoft.CodeAnalysis.Shared.Extensions;
using Microsoft.CodeAnalysis.Shared.Utilities;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>A symbol's whole documentation (<see cref="WholeDocumentation"/>), read once from its documentation comment,
/// its includes and inheritdoc taken in, and formatted by the server's own documentation formatting as a hover's sections
/// are, the names in it links to their symbols (<see cref="HoverLinks"/>); in a library's code the assembly's own
/// documentation where the code carries none.</summary>
internal static class WholeDocumentations
{
    /// <summary>What separates a name the documentation gives words to from its words.</summary>
    private const string Dash = " – ";

    /// <summary>The symbol and its XML documentation, including library documentation where available.</summary>
    public static (ISymbol Symbol, DocumentationComment Comment)? Of(Document document, SemanticModel model, ISymbol? documented, CancellationToken cancel)
    {
        // A parameter's, a local's: what a hover says of it is all there is.
        if (documented is null or IParameterSymbol or ITypeParameterSymbol or ILocalSymbol or IRangeVariableSymbol or ILabelSymbol or IDiscardSymbol)
        {
            return null;
        }
        DocumentationComment comment = documented.GetAppropriateDocumentationComment(model.Compilation, cancel);
        if (comment.FullXmlFragment is not { Length: > 0 } && document.Project.Solution.Workspace is MetadataAsSourceWorkspace
            && LibraryCode.Declared(documented, model.Compilation) is { } declared)
        {
            documented = declared;
            comment = declared.GetAppropriateDocumentationComment(model.Compilation, cancel);
        }
        return comment.FullXmlFragment is { Length: > 0 } && !comment.HadXmlParseError ? (documented, comment) : null;
    }

    /// <summary>Whether the whole documentation says more than a hover, which says the summary, the remarks, what it
    /// returns, its value and the types it throws: a type parameter's, a parameter's or an exception's words, an example,
    /// or what to see also.</summary>
    public static bool CanExpand(DocumentationComment comment) =>
        comment.TypeParameterNames.Any(name => Says(comment.GetTypeParameterText(name)))
        || comment.ParameterNames.Any(name => Says(comment.GetParameterText(name)))
        || comment.ExceptionTypes.Any(type => comment.GetExceptionTexts(type).Any(Says))
        || HasExamplesOrSeeAlso(comment.FullXmlFragment!);

    private static bool Says(string? words) => !string.IsNullOrWhiteSpace(words);

    private static bool HasExamplesOrSeeAlso(string fragment)
    {
        if (!fragment.Contains("<example", StringComparison.Ordinal) && !fragment.Contains("<seealso", StringComparison.Ordinal))
        {
            return false;
        }
        (IReadOnlyList<string> examples, IReadOnlyList<string> seen) = ExamplesAndSeen(fragment);
        return examples.Count > 0 || seen.Count > 0;
    }

    /// <summary>The documentation as it appears in Quick Documentation.</summary>
    public static WholeDocumentation Format(Document document, SemanticModel model, int position, ISymbol documented,
        DocumentationComment comment, CancellationToken cancel)
    {
        IDocumentationCommentFormattingService formatter = document.GetRequiredLanguageService<IDocumentationCommentFormattingService>();
        (IReadOnlyList<string> examples, IReadOnlyList<string> seen) = ExamplesAndSeen(comment.FullXmlFragment!);
        return new WholeDocumentation(
            [.. comment.TypeParameterNames.Select(name => Markdown([Named(TextTags.TypeParameter, name), .. Said(comment.GetTypeParameterText(name), Dash)]))],
            [.. comment.ParameterNames.Select(name => Markdown([Named(TextTags.Parameter, name), .. Said(comment.GetParameterText(name), Dash)]))],
            Whole(comment.ReturnsText),
            Whole(comment.ValueText),
            [.. comment.ExceptionTypes.SelectMany(type => comment.GetExceptionTexts(type).DefaultIfEmpty(string.Empty)
                .Select(text => Markdown([.. Thrown(type), .. Said(text, Dash)])))],
            Whole(comment.RemarksText),
            [.. examples.Select(Whole).OfType<string>()],
            [.. seen.Select(Whole).OfType<string>()]);

        // A name the documentation gives words to, in code, a link to the documented symbol's own where it has one.
        TaggedText Named(string tag, string name) => new(tag, name, TaggedTextStyle.Code, null, null);

        // Words of the comment's XML formatted, after what goes before them; none where they say nothing.
        ImmutableArray<TaggedText> Said(string? xml, string before)
        {
            ImmutableArray<TaggedText> words = xml is { Length: > 0 }
                ? formatter.Format(xml, documented, model, position, CodeCards.Cref, default, cancel)
                : [];
            return words.Any(part => part.Text.Trim().Length > 0) ? [new TaggedText(TextTags.Text, before), .. words] : [];
        }

        // A thrown type as C# writes it, its own name in code, a link to it where its cref names one.
        ImmutableArray<TaggedText> Thrown(string cref) =>
            DocumentationCommentId.GetFirstSymbolForDeclarationId(cref, model.Compilation) is { } type
                ? [new TaggedText(TextTags.Class, TypeNames.Short(type.ToDisplayString()), TaggedTextStyle.Code, SymbolKey.CreateString(type), null)]
                : [new TaggedText(TextTags.Text, TypeNames.Short(cref.Length > 2 && cref[1] == ':' ? cref[2..] : cref), TaggedTextStyle.Code, null, null)];

        string? Whole(string? xml) => Said(xml, string.Empty) is { IsEmpty: false } words ? Markdown(words) : null;

        string Markdown(ImmutableArray<TaggedText> parts) =>
            ProtocolConversions.GetDocumentationMarkupContent(HoverLinks.Linked(parts, documentation: true, documented), document.Project.Language,
                featureSupportsMarkdown: true).Value;
    }

    /// <summary>The XML of each <c>example</c> the comment holds and each <c>seealso</c> it names at its top, in order; none
    /// of either where its XML does not read.</summary>
    private static (IReadOnlyList<string> Examples, IReadOnlyList<string> Seen) ExamplesAndSeen(string fragment)
    {
        List<string> examples = [];
        List<string> seen = [];
        try
        {
            List<XElement> top = [];
            XmlReaderSettings settings = new() { ConformanceLevel = ConformanceLevel.Fragment, DtdProcessing = DtdProcessing.Prohibit };
            using (XmlReader reader = XmlReader.Create(new StringReader(fragment), settings))
            {
                reader.MoveToContent();
                while (!reader.EOF)
                {
                    if (reader.NodeType == XmlNodeType.Element)
                    {
                        top.Add((XElement)XNode.ReadFrom(reader));
                    }
                    else
                    {
                        reader.Read();
                    }
                }
            }
            foreach (XElement element in top is [{ Name.LocalName: "member" or "doc" } whole] ? whole.Elements() : top)
            {
                if (element.Name.LocalName == "example")
                {
                    examples.Add(string.Concat(element.Nodes().Select(node => node.ToString(SaveOptions.DisableFormatting))));
                }
                else if (element.Name.LocalName == "seealso")
                {
                    seen.Add(element.ToString(SaveOptions.DisableFormatting));
                }
            }
        }
        catch (XmlException)
        {
            return ([], []);
        }
        return (examples, seen);
    }
}
