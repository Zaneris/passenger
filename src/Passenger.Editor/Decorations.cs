using Avalonia;
using Avalonia.Media;
using Passenger.Core;

namespace Passenger.Editor;

/// <summary>How a line-end annotation is drawn.</summary>
public enum LineAnnotationLook
{
    /// <summary>Grey italic.</summary>
    Muted,

    /// <summary>Italic in a colour of its own: a value that changed since it was last shown.</summary>
    Changed,

    /// <summary>In the error colour, italic, on no ground.</summary>
    Error,

    /// <summary>In the error colour, italic, on a tinted ground that sets it apart from the rest.</summary>
    ErrorOnGround,

    /// <summary>Upright on a chip, as a folded region's placeholder is: what the debugger keeps beside the code (the time a
    /// run took to its stop, a value pinned to the line).</summary>
    Chip,

    /// <summary>On a chip as <see cref="Chip"/> is, in the error colour: what the debugger keeps beside the code that could
    /// not be read (a value pinned to the line whose read failed).</summary>
    ErrorChip,
}

/// <summary>Words drawn after a line's (from zero) code, in the language in force as the row is drawn, part of no document:
/// never selected, copied or typed over.</summary>
public readonly record struct LineAnnotation(int Line, Words Text, LineAnnotationLook Look);

/// <summary>A stretch that folds: from <see cref="Start"/>, the end of its first line's code where its placeholder
/// (<see cref="FoldPlaceholder"/>) stands while folded, to <see cref="End"/>; folded, the lines after the first are hidden.
/// Its kind says whether it starts folded and which folding actions fold it.</summary>
public readonly record struct FoldRegion(int Start, int End, string Placeholder, bool Folded = false, FoldKind Kind = FoldKind.Code);

/// <summary>What a folded region shows in place of its lines, one way in every language and for the person's own folds: the
/// one ellipsis, with what opens or closes the fold that stays in sight beside it ("{…}", "…}", "…&lt;/Item&gt;"), never
/// three dots. UiRulesTests fails a placeholder written anywhere else.</summary>
public static class FoldPlaceholder
{
    /// <summary>The ellipsis alone: a comment's, a region's, the imports', the person's own fold.</summary>
    public const string Hidden = "…";

    /// <summary>A block whose opening brace stands alone on its line, folded onto its header with both braces.</summary>
    public const string InBraces = "{…}";

    /// <summary>A block whose opening brace stands alone and whose closing brace has code after it on its line.</summary>
    public const string AfterBrace = "{…";

    /// <summary>A block whose opening brace ends its header's line.</summary>
    public const string BeforeBrace = "…}";

    /// <summary>An array folded at its opening bracket.</summary>
    public const string BeforeBracket = "…]";

    /// <summary>An array whose opening bracket stands alone on its line, folded onto its header with both brackets.</summary>
    public const string InBrackets = "[…]";

    /// <summary>Parentheses folded at the opening one: an argument list's over several lines.</summary>
    public const string BeforeParenthesis = "…)";

    /// <summary>A block comment folded at its first line.</summary>
    public const string BeforeCommentEnd = "…*/";

    /// <summary>An XML comment folded at its first line.</summary>
    public const string BeforeXmlCommentEnd = "…-->";

    /// <summary>An element's start tag over several lines, ending in "/>".</summary>
    public const string BeforeEmptyTagEnd = "… />";

    /// <summary>An element named <paramref name="name"/> folded at its start tag, its end tag after the ellipsis.</summary>
    public static string BeforeEndTag(ReadOnlySpan<char> name) => $"{Hidden}</{name}>";
}

/// <summary>What a region folds: which fold as a file opens (Fold by default), and which Collapse to Definitions and
/// the doc comments' actions fold.</summary>
public enum FoldKind : byte
{
    /// <summary>Braces that hold code (a namespace's, a type's, a lambda's, a switch's, a statement's), a JSON object or array.</summary>
    Code,

    /// <summary>An XML element.</summary>
    Tag,

    /// <summary>A member's body: a method's, a local function's, an accessor's, a property's accessors. Collapse to
    /// Definitions folds these (and the doc comments), Method bodies folds them by default.</summary>
    Body,

    /// <summary>The usings.</summary>
    Imports,

    /// <summary>The comments a file begins with (its header).</summary>
    FileHeader,

    /// <summary>A documentation comment over several lines.</summary>
    DocComment,

    /// <summary>A block comment over several lines.</summary>
    Comment,

    /// <summary>#region to #endregion.</summary>
    Region,

    /// <summary>A stretch the person folded themselves (Collapse Selection, Collapse Block), no region the language gives.</summary>
    Own,
}

/// <summary>A word drawn inside a line at an offset, part of no document: a parameter's name before its argument, a
/// type after the name it types, or a colour's swatch before the text writing it. Padding leaves a space on that side of
/// its chip; <see cref="Data"/> is what the host knows it by, for its hover card or a swatch's click. Where that is an
/// <see cref="IHintMark"/>, the chip shows its <see cref="Icon"/> in the word's place, and the keymap's gesture of its
/// <see cref="ClickAction"/> on it (Cmd+click's Go to Declaration) is the host's (<see cref="CodeEditor.HintClicked"/>),
/// showing the hand while its keys are held; any other click is on the text. Both are read through the data, so a file's
/// thousands of plain hints carry neither.</summary>
public readonly record struct InlayHint(int Offset, string Label, bool PadLeft = false, bool PadRight = false,
    InlayHintKind Kind = InlayHintKind.Parameter, object? Data = null)
{
    /// <summary>The icon the chip shows in the word's place, if any.</summary>
    public IHintIcon? Icon => (Data as IHintMark)?.Icon;

    /// <summary>The action whose gesture on the hint is its own, if any.</summary>
    public string? ClickAction => (Data as IHintMark)?.ClickAction;
}

/// <summary>A hint's data that draws it as an icon and takes a gesture of its own, the same for every hint holding it.</summary>
public interface IHintMark
{
    IHintIcon Icon { get; }

    string? ClickAction { get; }
}

/// <summary>An icon a hint's chip shows, which the host draws as it draws its icons everywhere else: the editor names no
/// icon of the IDE's. Equal icons draw alike, so a row holding one draws again only as it changes.</summary>
public interface IHintIcon
{
    /// <summary>Draws the icon fitted to <paramref name="box"/>, in <paramref name="brush"/>, the hints' colour, at the
    /// display's <paramref name="scale"/>.</summary>
    void Draw(DrawingContext context, Rect box, IBrush brush, double scale);
}

/// <summary>What a hint says, which decides the text it goes with and the side of it a caret at its offset stands.</summary>
public enum InlayHintKind
{
    /// <summary>A parameter's name, which begins its argument: text typed at it goes after it, and so does the caret.</summary>
    Parameter,

    /// <summary>A type, which ends the name it types: text typed at it goes before it, and so does the caret.</summary>
    Type,

    /// <summary>What the text before it comes to (a compose file's <c>${VAR}</c> as Compose resolves it), which ends that
    /// text as a type does; shown whatever Settings say of the other two.</summary>
    Value,

    /// <summary>A colour's swatch, which begins the text writing the colour as a parameter's name begins its argument: its
    /// label the colour as <c>#AARRGGBB</c>, drawn as a square of it on a chip, and a click on it the host's
    /// (<see cref="CodeEditor.SwatchClicked"/>); kept apart from the other hints (<see cref="DocumentDecorations.Swatches"/>).</summary>
    Swatch,
}

/// <summary>A press on a colour's swatch (<see cref="CodeEditor.SwatchClicked"/>): the swatch, its <see cref="InlayHint.Data"/>
/// the host's, and its chip's box in the editor, which a chooser opened for it stands by.</summary>
public readonly record struct SwatchClick(InlayHint Swatch, Avalonia.Rect Box);

/// <summary>A row of words drawn above a line, part of no document: what the host says of the code the line begins. It
/// stands at <see cref="Offset"/>, its words from that column's x, and goes with its line through edits
/// (<see cref="RowAboveList.Through"/>). Carets, selections and the text's readers pass it by.</summary>
public readonly record struct RowAbove(int Offset, IReadOnlyList<RowAboveWord> Words)
{
    /// <summary>Whether it is drawn as another is: the same words at the same offset. A row holding the other's own list of
    /// words is alike with no word read, so a host may make a row's words only as they are first read.</summary>
    public bool DrawnAlike(RowAbove other)
    {
        if (Offset != other.Offset)
        {
            return false;
        }
        if (ReferenceEquals(Words, other.Words))
        {
            return true;
        }
        if (Words.Count != other.Words.Count)
        {
            return false;
        }
        for (int i = 0; i < Words.Count; i++)
        {
            if (!string.Equals(Words[i].Text, other.Words[i].Text, StringComparison.Ordinal)
                || !string.Equals(Words[i].DotBrush, other.Words[i].DotBrush, StringComparison.Ordinal))
            {
                return false;
            }
        }
        return true;
    }
}

/// <summary>A word of a row above a line; <see cref="Data"/> is what the host knows it by, given back by a press on the word
/// (<see cref="CodeEditor.RowAbovePressed"/>) and a rest over it (<see cref="HoverEventArgs.Above"/>).
/// <see cref="DotBrush"/> is the theme brush key for an optional dot before the word.</summary>
public readonly record struct RowAboveWord(string Text, object? Data = null, string? DotBrush = null);
