using Avalonia;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Syntax;

namespace Passenger.App.Xaml;

/// <summary>The parts of a page its preview shows one at a time (a tab, what an expander holds), chosen by a press on the frame
/// or by the caret moved into one's XAML, whatever the framework: its previewer says which there are
/// (<see cref="PreviewShown"/>), and what is chosen is kept here on the text, so it holds as the page is edited and drawn
/// again while its element is there. The preview's alone: the page's text is never written.</summary>
public sealed partial class XamlPreview
{
    /// <summary>Each part chosen, on its tag's first letters, with the tab at an index of one whose tabs the text doesn't write.</summary>
    private readonly AnchoredList<(TextRange Tag, int? Item)> chosenParts = new(c => c.Tag, (c, range) => (range, c.Item));

    /// <summary>The XAML of each part the frame keeps hidden.</summary>
    private readonly AnchoredList<TextRange> hiddenParts = new(r => r, (_, range) => range);

    /// <summary>Where the frame was pressed, until an answer for the text as it stands says it took the press: one of a text typed
    /// over meanwhile, or asked before the press, chose nothing that lasts.</summary>
    private PreviewPoint? pressed;
    private bool hasParts;
    private bool partsTold;

    /// <summary>Raised as the previewer first tells of the page's parts, so the caret's shows from the start.</summary>
    public event EventHandler? PartsTold;

    /// <summary>A press fell on a part's own (its tab), the range its start tag; raised on the UI thread.</summary>
    public event EventHandler<PreviewElement>? PartPressed;

    /// <summary>Whether a part was chosen, which a page just loaded doesn't show yet.</summary>
    internal bool HasChosenParts => chosenParts.Count > 0;

    /// <summary>The frame pressed: the part under the press shows, or, an expander, opens or closes.</summary>
    public void Press(Point at)
    {
        if (hasParts && Error is null)
        {
            pressed = new PreviewPoint(at.X, at.Y);
            host?.Show();
        }
    }

    /// <summary>The caret moved: each part hidden that holds it shows, the outer before the inner. One closed by a press, which
    /// puts the caret on its tag, shows again only once the caret is in what it holds.</summary>
    public void CaretAt(int offset)
    {
        List<TextRange> holding = [.. hiddenParts.Items.Where(part => part.Start <= offset && offset < part.End && !(WasClosed(part) && offset < ContentOf(part))).OrderBy(part => part.Start)];
        if (holding.Count == 0)
        {
            return;
        }
        hiddenParts.Drop(holding.Contains);
        List<(TextRange Tag, int? Item)> chosen = [.. holding.Select(part => (TagOf(part.Start), (int?)null))];
        chosenParts.Set(document.Document.Text, [.. chosenParts.Items.Where(c => !chosen.Any(now => now.Tag == c.Tag)), .. chosen]);
        host?.Show();
    }

    private bool WasClosed(TextRange part) => chosenParts.Items.Any(c => c.Tag == TagOf(part.Start) && c.Item == PreviewChoice.Closed);

    /// <summary>Where what an element holds starts: past its start tag.</summary>
    private int ContentOf(TextRange part) =>
        XmlTree.Parse(document.Document.Text.Snapshot.ToString()).Elements.FirstOrDefault(e => e.Start == part.Start)?.StartTagEnd ?? part.End;

    /// <summary>What a request for the page of a text asks of its parts, a press only of the text as it stands.</summary>
    internal (IReadOnlyList<PreviewChoice> Choices, PreviewPoint? Pressed) AskedParts(TextSnapshot drawn)
    {
        TextSnapshot text = document.Document.Text.Snapshot;
        return ([.. chosenParts.Items.Where(c => c.Tag.Length > 0).Select(c => new PreviewChoice(PlaceOf(text, c.Tag.Start), c.Item))], drawn == text ? pressed : null);
    }

    /// <summary>A previewer's word of a text's parts found in that text, off the UI thread where it is read there.</summary>
    internal static PreviewParts PartsIn(TextSnapshot sent, PreviewShown shown)
    {
        XmlTree tree = XmlTree.Parse(sent.ToString());
        return new PreviewParts(
            [.. shown.Chosen.Select(c => (Made: ElementAt(sent, tree, c.Place.Line, c.Place.From), c.Item)).Where(c => c.Made is not null).Select(c => (TagOf(c.Made!.Start), c.Item))],
            [.. shown.Hidden.Select(place => ElementAt(sent, tree, place.Line, place.From)).OfType<XmlElement>().Select(e => TextRange.FromBounds(e.Start, e.End))],
            shown.Pressed is { } on && ElementAt(sent, tree, on.Line, on.From) is { } under ? new PreviewElement(TextRange.FromBounds(under.Start, under.StartTagEnd), TextRange.FromBounds(under.Start, under.End), default) : null,
            shown.Any, shown.Taken);
    }

    /// <summary>What the frame of a text shows of its parts, taken while that text is still the file's: the next frame's says it
    /// of a text since typed over.</summary>
    internal void Take(TextSnapshot sent, PreviewParts parts)
    {
        if (sent != document.Document.Text.Snapshot)
        {
            return;
        }
        hasParts = parts.Any;
        chosenParts.Set(document.Document.Text, parts.Chosen);
        hiddenParts.Set(document.Document.Text, parts.Hidden);
        if (parts.Taken is not null && parts.Taken == pressed)
        {
            pressed = null;
            if (parts.Pressed is { } on)
            {
                PartPressed?.Invoke(this, on);
            }
        }
        if (!partsTold)
        {
            partsTold = true;
            PartsTold?.Invoke(this, EventArgs.Empty);
        }
    }

    private void LetGoOfParts()
    {
        chosenParts.Clear();
        hiddenParts.Clear();
        pressed = null;
    }

    /// <summary>What an element is kept by: its '&lt;' and its name's first letter, which typing in its tag leaves as they are.</summary>
    private static TextRange TagOf(int start) => new(start, 2);

    /// <summary>Where a previewer knows the element whose tag starts at an offset of the text it is sent by.</summary>
    private static PreviewPlace PlaceOf(TextSnapshot sent, int start)
    {
        Lsp.LspPosition at = Lsp.ServerLines.OfXml(sent).PositionOf(start);
        return new PreviewPlace(at.Line + 1, at.Character + 1, at.Character + 2);
    }
}

/// <summary>A page's parts in its text (<see cref="PreviewShown"/>): those chosen, on their tags' first letters, those hidden,
/// whole, the one a press was on, whether it has any, and the press taken.</summary>
internal sealed record PreviewParts(IReadOnlyList<(TextRange Tag, int? Item)> Chosen, IReadOnlyList<TextRange> Hidden, PreviewElement? Pressed, bool Any, PreviewPoint? Taken);
