using Passenger.App.Workspace;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>C#'s colours, as the language server gives them, of the code another language's file holds (a XAML page's x:Code, a Web
/// Forms page's), laid over the file's own. A UI-thread object.</summary>
internal sealed class ServedColours(OpenDocument document) : IDisposable
{
    private ColourLayer? layer;

    /// <summary>The colours of a version of the file's text, each name's and word's by the kind the C# file's colours give its token
    /// type; none once the file holds no code.</summary>
    public void Show(IReadOnlyList<Roslyn.Extension.XamlCodeColour> colours, int version)
    {
        if ((colours.Count == 0 && layer is null) || document.Highlighter is not { } highlighter)
        {
            return;
        }
        if (layer is null)
        {
            layer = new ColourLayer(highlighter, document.Text, SemanticHighlighter.KeepsCSharpName);
            document.Highlighter = layer;
        }
        int length = document.Text.Snapshot.Length;
        SyntaxSpan[] spans = [.. colours.Where(c => c.Start >= 0 && c.End <= length).Select(c => (c, Kind: SemanticKinds.Of(c.Type)))
            .Where(c => c.Kind is not null).Select(c => new SyntaxSpan(c.c.Start, c.c.End - c.c.Start, c.Kind!.Value))];
        layer.Set(spans, version, ColourLayer.Differing(layer.Shown, spans));
    }

    public void Dispose()
    {
        if (layer is null)
        {
            return;
        }
        if (document.Highlighter == layer)
        {
            document.Highlighter = layer.Syntax;
        }
        layer.Dispose();
        layer = null;
    }
}
