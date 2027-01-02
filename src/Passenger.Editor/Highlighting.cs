using Passenger.Text;

namespace Passenger.Editor;

/// <summary>What a stretch of code is, for colour. Each kind has a brush in the theme,
/// <c>Passenger.Syntax.{Kind}</c>; a kind with none is drawn in the plain text colour.</summary>
public enum TokenKind
{
    Text,
    Keyword,
    ControlKeyword,
    Comment,
    DocComment,
    String,
    StringEscape,
    Number,
    Operator,
    Punctuation,
    Preprocessor,
    Identifier,
    Namespace,
    Class,
    Struct,
    Interface,
    Enum,
    Delegate,
    TypeParameter,
    Method,
    Property,
    Event,
    Field,
    Constant,
    EnumMember,
    Local,
    Parameter,
    Label,
    Excluded,

    /// <summary>What a program wrote to standard error, in a console.</summary>
    ErrorOutput,

    /// <summary>What a person typed into a console for the program's input, in italics.</summary>
    UserInput,

    /// <summary>A link in a console (a file's location, a web address), in the link colour.</summary>
    Link,

    /// <summary>A console's line naming an error as MSBuild and the compilers write one, in the error colour.</summary>
    BuildError,

    /// <summary>A console's line naming a warning as MSBuild and the compilers write one, in the warning colour.</summary>
    BuildWarning,

    /// <summary>A bracket at a nesting depth, the theme's three to six colours taking turns (rainbow braces); the fourth
    /// to sixth are <see cref="Brace4"/> to <see cref="Brace6"/>.</summary>
    Brace1,
    Brace2,
    Brace3,

    /// <summary>An XML or HTML tag: its brackets and name.</summary>
    Tag,
    AttributeName,
    AttributeValue,

    /// <summary>A character or entity reference: <c>&amp;amp;</c>.</summary>
    Entity,

    /// <summary>A JSON object's property name.</summary>
    JsonKey,

    /// <summary>A YAML mapping's key.</summary>
    YamlKey,

    /// <summary>A Markdown heading's text, drawn bold.</summary>
    Heading,

    /// <summary>Markdown's strong emphasis, in the text's colour, bold.</summary>
    Bold,

    /// <summary>Markdown's emphasis, in the text's colour, italic.</summary>
    Italic,

    /// <summary>Markdown's code: a span, a fenced or indented block.</summary>
    Code,

    /// <summary>A Markdown block quote.</summary>
    Quote,

    /// <summary>Where a Markdown link goes: its URL or reference.</summary>
    LinkDestination,

    /// <summary>A bracket at the fourth to sixth level of a theme giving that many rainbow brace colours.</summary>
    Brace4,
    Brace5,
    Brace6,

    /// <summary>A documentation comment's markup: its <c>///</c>, a tag's brackets and name, an entity.</summary>
    DocCommentTag,

    /// <summary>A documentation comment's attribute's name (<c>cref</c>, <c>name</c>).</summary>
    DocCommentAttributeName,

    /// <summary>A documentation comment's attribute's value with its quotes, but for the names a <c>cref</c> holds, which
    /// keep the colours of what they name.</summary>
    DocCommentAttributeValue,
}

/// <summary>What the kinds say of the text they colour beside its colour.</summary>
public static class TokenKinds
{
    /// <summary>Whether a kind is a documentation comment's: its words (<see cref="TokenKind.DocComment"/>) or its markup.</summary>
    public static bool InDocComment(TokenKind kind) =>
        kind is TokenKind.DocComment or TokenKind.DocCommentTag or TokenKind.DocCommentAttributeName or TokenKind.DocCommentAttributeValue;

    /// <summary>The kind whose style (<c>Passenger.SyntaxStyle.{Kind}</c>) a kind's text is set in: a documentation comment's
    /// markup in its words' own, so the comment is set alike throughout.</summary>
    public static TokenKind StyledAs(TokenKind kind) => InDocComment(kind) ? TokenKind.DocComment : kind;
}

/// <summary>Where the pointer rested: the offset under it and the point, in the editor's coordinates, and the inlay
/// hint or the line-end annotation it rests on, if any, which the card describes rather than the code.</summary>
public sealed class HoverEventArgs(int offset, Avalonia.Point point, InlayHint? hint = null, LineAnnotation? annotation = null, RowAboveWord? above = null)
    : EventArgs
{
    public int Offset { get; } = offset;
    public Avalonia.Point Point { get; } = point;
    public InlayHint? Hint { get; } = hint;

    /// <summary>The annotation after a line's code the pointer rests on; its offset is the end of that line.</summary>
    public LineAnnotation? Annotation { get; } = annotation;

    /// <summary>The word of a row above a line the pointer rests on; its offset is the start of that line.</summary>
    public RowAboveWord? Above { get; } = above;
}

/// <summary>A coloured stretch of a document, in its offsets.</summary>
public readonly record struct SyntaxSpan(int Start, int Length, TokenKind Kind)
{
    public int End => Start + Length;
}

/// <summary>Colours a document. The editor asks for the spans over a range each time it draws;
/// <see cref="Changed"/> asks it to draw again when new colours are ready.</summary>
public interface IHighlighter
{
    event EventHandler? Changed;

    /// <summary>The spans overlapping [start, start + length) of <paramref name="text"/>, sorted.
    /// A highlighter still working on an older version answers with its best mapping of what it had.</summary>
    IReadOnlyList<SyntaxSpan> GetSpans(TextSnapshot text, int start, int length);

    /// <summary>A run of whole rows [start, start + length) of <paramref name="text"/> on screen, told once for each text
    /// drawn: rows an edit did not reach keep their colours and ask for none, so a highlighter reading ahead for the screen
    /// learns it here.</summary>
    void Showing(TextSnapshot text, int start, int length)
    {
    }

    /// <summary>Whether what <see cref="Changed"/> was last raised for left every colour already given for whole lines of
    /// the text as it stands as it was given (a parse that read them the same), so the lines drawn with them stand.</summary>
    bool KeptColours => false;

    /// <summary>While <see cref="Changed"/> is raised, where in the text as it stands the colours it was raised for may
    /// differ from those given before (the lines a parse read anew): rows outside it keep theirs and ask for none, so a
    /// change costs the rows it reached. Null where that is not known, so any row may have changed.</summary>
    TextRange? ChangedWithin => null;
}

/// <summary>A highlighter that knows its language's brackets, which the editor highlights in pairs at the caret and Move
/// Caret to Matching Brace goes between: only it can tell a bracket of the code from one in a string or a comparison.</summary>
public interface IBraceMatcher
{
    /// <summary>The bracket covering the character at <paramref name="offset"/> and the one it pairs with; null when that
    /// is no bracket of the code, one with no pair, or <paramref name="text"/> is not the text this matcher reads. A pair
    /// counted for across lines is looked for near the bracket, as every caret move asks for it, unless
    /// <paramref name="far"/> (Move Caret to Matching Brace, asked once).</summary>
    BracePair? PairAt(TextSnapshot text, int offset, bool far = false);

    /// <summary>The name of the XML or HTML tag a caret is in or at the end of, and the name of the tag it pairs with
    /// (a start tag's end tag, an end tag's start tag); null outside a tag's name, for a tag with no pair, or in a
    /// language without tags. The pair is looked for near the caret, as every caret move asks for it, unless
    /// <paramref name="far"/> (Move Caret to Matching Brace, asked once).</summary>
    BracePair? TagPairAt(TextSnapshot text, int caret, bool far = false) => null;

    /// <summary>How many brackets are open before <paramref name="offset"/>, as the highlighter counts them to colour
    /// each by its depth (<see cref="BraceLevels"/>), so a block's guide takes its opening bracket's colour; null where it
    /// colours none so, has read nothing yet, or <paramref name="text"/> is not the text it reads.</summary>
    int? DepthAt(TextSnapshot text, int offset) => null;

    /// <summary>Whether a line begins inside a string that runs over lines, so what it holds is no code to read blocks
    /// from; null where the highlighter cannot say (it reads no strings so, or has not read the lines above as they stand).</summary>
    bool? BeginsInString(TextSnapshot text, int line) => null;

    /// <summary>Whether the closing bracket at <paramref name="offset"/> is the code's own for an opener before it, and every
    /// bracket of what holds them has its pair, so a closer typed before it types over it rather than leaving one more; false
    /// where it is not, <paramref name="text"/> is not the text this matcher reads, or the language can't tell.</summary>
    bool ClosesWhole(TextSnapshot text, int offset) => false;
}

/// <summary>A highlighter that knows its language's members, whose heading the sticky lines always keep: a method, a
/// constructor, a property, a function; never a type, a statement or a lambda.</summary>
public interface IMemberTeller
{
    /// <summary>Whether a member's declaration begins on a line, from what the highlighter has read already; null where it
    /// cannot say (its language's folds then do, <see cref="FoldKind.Body"/>), or <paramref name="text"/> is not the text it
    /// reads. A function within a member may be told as one: the outermost is the member.</summary>
    bool? BeginsMember(TextSnapshot text, int line);
}

/// <summary>A bracket and the one it pairs with, each as its range in the text.</summary>
public readonly record struct BracePair(TextRange Touched, TextRange Matching);

/// <summary>What folds in a document's text, found off the UI thread as it changes: the regions of the newest text it
/// read, in order of where they start, none folded, and <see cref="FoldsChanged"/> raised on the UI thread for each.</summary>
public interface IFoldFinder
{
    IReadOnlyList<FoldRegion> Folds { get; }

    event EventHandler? FoldsChanged;
}

/// <summary>A use of the symbol at the caret, as the language service highlights it: a write (an assignment, a
/// declaration with its value) apart from a read; or, <see cref="ByText"/>, a place of a word chosen that the language
/// lights nothing for, found by its text alone and drawn as a read.</summary>
public readonly record struct UsageHighlight(TextRange Range, bool IsWrite, bool ByText = false);
