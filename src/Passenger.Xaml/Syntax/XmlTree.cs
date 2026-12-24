using System.Globalization;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Xaml.Syntax;

/// <summary>A XAML file's markup as written, every name and value with where it stands, read in one pass and never
/// refused: a tag left open while it is typed, a value without its closing quote, an end tag with no start are each
/// taken as far as they go and said in <see cref="Problems"/>, so completion and the diagnostics read a file mid-edit.
/// Immutable once read, so any thread may ask it.</summary>
public sealed class XmlTree
{
    /// <summary>How deep elements are read inside one another: past what any file written by hand reaches, and short of what
    /// a walk of the tree reaches on a thread's stack, which bounds every such walk.</summary>
    public const int DeepestNesting = 256;

    /// <summary>What is said where reading stopped.</summary>
    public static Words TooDeep => XmlWords.TooDeep;

    /// <summary>What is said where a walk of the file ran short of its thread's stack (<see cref="StackLeft"/>).</summary>
    public static Words CheckedInPart => XmlWords.CheckedInPart;

    private readonly List<XmlElement> elements;
    private readonly List<TextRange> comments;

    private XmlTree(string text, List<XmlElement> roots, List<XmlElement> elements, List<TextRange> comments, List<XmlProblem> problems, TextRange? stopped)
    {
        Text = text;
        Roots = roots;
        this.elements = elements;
        this.comments = comments;
        Problems = problems;
        Stopped = stopped;
    }

    public string Text { get; }

    /// <summary>The elements at the top, the root first (a well-formed file has one).</summary>
    public IReadOnlyList<XmlElement> Roots { get; }

    public XmlElement? Root => Roots.Count > 0 ? Roots[0] : null;

    /// <summary>Every element, in the order its start tag is written.</summary>
    public IReadOnlyList<XmlElement> Elements => elements;

    public IReadOnlyList<TextRange> Comments => comments;

    /// <summary>Where the markup is not well-formed, in a person's words.</summary>
    public IReadOnlyList<XmlProblem> Problems { get; }

    /// <summary>The tag nested past <see cref="DeepestNesting"/>, the text from it on unread; null for a file read whole. It
    /// is no problem of the file's, which may well be valid.</summary>
    public TextRange? Stopped { get; }

    public static XmlTree Parse(string text) => new Reader(text).Read();

    /// <summary>Whether an offset is inside a comment (its <c>&lt;!--</c> and <c>--&gt;</c> included).</summary>
    public bool InComment(int offset)
    {
        int before = Passenger.Core.Sorted.FirstAtOrAfter(comments, static c => c.Start, offset) - 1;
        if (before < 0)
        {
            return false;
        }
        TextRange comment = comments[before];
        // One left open runs to the end, where a caret is still in it.
        bool open = comment.End == Text.Length && !Text.EndsWith("-->", StringComparison.Ordinal);
        return offset < comment.End || (open && offset == comment.End);
    }

    /// <summary>The attribute of a start tag a caret is in, from its name to its closing quote, and the one beside it on the
    /// left or right (Move Element's); null where the caret is in none, or it has none beside it that way.</summary>
    public (TextRange Moving, TextRange Beside)? AttributeSpans(int caret, bool right)
    {
        if (ElementAt(caret) is not { } element || caret < element.NameEnd || caret > element.StartTagEnd)
        {
            return null;
        }
        List<TextRange> spans = [.. element.Attributes.Select(a => TextRange.FromBounds(a.NameStart, !a.HasValue ? a.NameEnd : a.IsValueClosed ? a.ValueEnd + 1 : a.ValueEnd))];
        int at = spans.FindIndex(s => s.Start <= caret && caret <= s.End);
        int other = right ? at + 1 : at - 1;
        return at >= 0 && other >= 0 && other < spans.Count ? (spans[at], spans[other]) : null;
    }

    /// <summary>How far from a caret its start tag is looked for either way (<see cref="AttributeSpans(TextSnapshot, int, bool)"/>).</summary>
    private const int TagReach = 20_000;

    /// <summary>As <see cref="AttributeSpans(int, bool)"/> of the whole file's read, reading only the start tag a caret stands
    /// in, so a press costs the tag, never the file: from the nearest <c>&lt;</c> before it (a value holds none) to its
    /// <c>&gt;</c> outside a value, or the next <c>&lt;</c> where it is left open; none where that <c>&lt;</c> is a comment's
    /// or CDATA's words, opened before it and not closed between, within <see cref="TagReach"/> of the caret.</summary>
    public static (TextRange Moving, TextRange Beside)? AttributeSpans(TextSnapshot text, int caret, bool right)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        int from = Math.Max(0, caret - TagReach);
        char[] held = System.Buffers.ArrayPool<char>.Shared.Rent(Math.Min(text.Length, caret + TagReach) - from);
        try
        {
            Span<char> near = held.AsSpan(0, Math.Min(text.Length, caret + TagReach) - from);
            text.CopyTo(from, near);
            int at = caret - from;
            int start = near[..at].LastIndexOf('<');
            if (start < 0 || start + 1 >= near.Length || near[start + 1] is '/' or '!' or '?'
                || Math.Max(near[..start].LastIndexOf("<!--"), near[..start].LastIndexOf("<![CDATA[")) > Math.Max(near[..start].LastIndexOf("-->"), near[..start].LastIndexOf("]]>")))
            {
                return null;
            }
            int end = start + 1;
            for (char quote = '\0'; end < near.Length; end++)
            {
                char c = near[end];
                if (quote != '\0')
                {
                    quote = c == quote ? '\0' : quote;
                }
                else if (c is '"' or '\'')
                {
                    quote = c;
                }
                else if (c is '>' or '<')
                {
                    end += c == '>' ? 1 : 0;
                    break;
                }
            }
            if (end < at)
            {
                return null;
            }
            return Parse(new string(near[start..end])).AttributeSpans(at - start, right) is { } spans
                ? (new TextRange(spans.Moving.Start + from + start, spans.Moving.Length), new TextRange(spans.Beside.Start + from + start, spans.Beside.Length))
                : null;
        }
        finally
        {
            System.Buffers.ArrayPool<char>.Shared.Return(held);
        }
    }

    /// <summary>The innermost element whose tags or content hold an offset: one a caret just after <c>&lt;</c> is in
    /// counts, one whose end tag's <c>&gt;</c> it is after does not.</summary>
    public XmlElement? ElementAt(int offset)
    {
        XmlElement? found = null;
        IReadOnlyList<XmlElement> level = Roots;
        while (true)
        {
            // The first not wholly before the offset holds it, unless it begins at or after it.
            int at = Passenger.Core.Sorted.FirstNotBefore(level.Count, (level, offset),
                static (siblings, i) => siblings.offset > siblings.level[i].End || (siblings.offset == siblings.level[i].End && siblings.level[i].IsClosed));
            if (at == level.Count || offset <= level[at].Start)
            {
                return found;
            }
            found = level[at];
            level = found.Children;
        }
    }

    /// <summary>What an offset is in: a tag's name, an attribute's name or value, the space between a start tag's
    /// attributes, an end tag, a comment, or an element's content.</summary>
    public XmlPlace PlaceAt(int offset)
    {
        if (InComment(offset))
        {
            return new XmlPlace(XmlPlaceKind.Comment, ElementAt(offset), null);
        }
        XmlElement? element = ElementAt(offset);
        if (element is null)
        {
            return new XmlPlace(XmlPlaceKind.Content, null, null);
        }
        if (offset >= element.NameStart && offset <= element.NameEnd)
        {
            return new XmlPlace(XmlPlaceKind.StartTagName, element, null);
        }
        if (element.EndTagNameStart is { } endName && offset >= endName - 1 && offset <= element.EndTagNameEnd)
        {
            return new XmlPlace(XmlPlaceKind.EndTagName, element, null);
        }
        if (offset < element.StartTagEnd || (!element.IsStartTagClosed && offset <= element.StartTagEnd))
        {
            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (offset >= attribute.NameStart && offset <= attribute.NameEnd)
                {
                    return new XmlPlace(XmlPlaceKind.AttributeName, element, attribute);
                }
                if (attribute.HasValue && attribute.Quote != '\0' && offset >= attribute.ValueStart && offset <= attribute.ValueEnd)
                {
                    return new XmlPlace(XmlPlaceKind.AttributeValue, element, attribute);
                }
            }
            return new XmlPlace(XmlPlaceKind.InStartTag, element, null);
        }
        return new XmlPlace(XmlPlaceKind.Content, element, null);
    }

    /// <summary>The single pass over the text.</summary>
    private sealed class Reader(string text)
    {
        private readonly List<XmlElement> roots = [];
        private readonly List<XmlElement> elements = [];
        private readonly List<TextRange> comments = [];
        private readonly List<XmlProblem> problems = [];
        private readonly List<XmlElement> open = [];
        private TextRange? stopped;
        private TextRange? before;
        private int at;

        public XmlTree Read()
        {
            int length = text.Length;
            while (at < length)
            {
                int lt = text.IndexOf('<', at);
                if (lt < 0)
                {
                    AddText(at, length);
                    at = length;
                    break;
                }
                AddText(at, lt);
                at = lt;
                if (StartsWith("<!--"))
                {
                    Comment();
                }
                else if (StartsWith("<![CDATA["))
                {
                    int end = text.IndexOf("]]>", at, StringComparison.Ordinal);
                    int stop = end < 0 ? length : end + 3;
                    if (open.Count > 0)
                    {
                        open[^1].AddText(new XmlText(at + 9, Math.Max(at + 9, end < 0 ? length : end), IsCdata: true));
                    }
                    if (end < 0)
                    {
                        problems.Add(new XmlProblem(TextRange.FromBounds(at, at + 9), XmlWords.CdataNotClosed));
                    }
                    at = stop;
                }
                else if (StartsWith("<?") || StartsWith("<!"))
                {
                    int end = text.IndexOf('>', at);
                    at = end < 0 ? length : end + 1;
                }
                else if (StartsWith("</"))
                {
                    EndTag();
                }
                else
                {
                    StartTag();
                }
            }
            foreach (XmlElement unclosed in open)
            {
                unclosed.End = length;
                if (stopped is null)
                {
                    problems.Add(new XmlProblem(unclosed.NameRange, XmlWords.ElementNotClosed(unclosed.Name)));
                }
            }
            if (roots.Count == 0 && !IsBlank(0, length))
            {
                // Nothing in it is an element, a comment or two perhaps: said of its first line, as one quite empty is not yet begun.
                TextRange said = before ?? TextRange.Trimmed(text, new TextRange(0, length));
                int end = text.IndexOf('\n', said.Start, said.Length);
                problems.Insert(0, new XmlProblem(end < 0 ? said : TextRange.Trimmed(text, TextRange.FromBounds(said.Start, end)), XmlWords.NoRoot));
            }
            else if (before is { } outside)
            {
                problems.Insert(0, new XmlProblem(outside, XmlWords.TextOutsideRoot));
            }
            return new XmlTree(text, roots, elements, comments, problems, stopped);
        }

        private bool StartsWith(string what) => string.CompareOrdinal(text, at, what, 0, what.Length) == 0;

        private void AddText(int start, int end)
        {
            if (end <= start || open.Count == 0)
            {
                if (end > start && open.Count == 0 && !IsBlank(start, end))
                {
                    TextRange outside = TextRange.Trimmed(text, TextRange.FromBounds(start, end));
                    if (roots.Count > 0)
                    {
                        problems.Add(new XmlProblem(outside, XmlWords.TextOutsideRoot));
                    }
                    else
                    {
                        // Before the root, or in place of one: which, the rest of the file tells.
                        before ??= outside;
                    }
                }
                return;
            }
            if (!IsBlank(start, end))
            {
                open[^1].AddText(new XmlText(start, end, IsCdata: false));
            }
        }

        private bool IsBlank(int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                if (!char.IsWhiteSpace(text[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private void Comment()
        {
            int end = text.IndexOf("-->", at + 4, StringComparison.Ordinal);
            if (end < 0)
            {
                comments.Add(TextRange.FromBounds(at, text.Length));
                problems.Add(new XmlProblem(TextRange.FromBounds(at, at + 4), XmlWords.CommentNotClosed));
                at = text.Length;
                return;
            }
            comments.Add(TextRange.FromBounds(at, end + 3));
            at = end + 3;
        }

        private void StartTag()
        {
            int start = at;
            at++;
            int nameStart = at;
            SkipName();
            if (open.Count >= DeepestNesting)
            {
                stopped = TextRange.FromBounds(start, at);
                at = text.Length;
                return;
            }
            XmlElement element = new(text.Substring(nameStart, at - nameStart), start, nameStart, at)
            {
                Parent = open.Count > 0 ? open[^1] : null,
            };
            if (element.Name.Length == 0)
            {
                problems.Add(new XmlProblem(TextRange.FromBounds(start, start + 1), XmlWords.NameMissing));
            }
            elements.Add(element);
            if (open.Count > 0)
            {
                open[^1].AddChild(element);
            }
            else
            {
                if (roots.Count > 0 && element.Name.Length > 0)
                {
                    problems.Add(new XmlProblem(element.NameRange, XmlWords.OneRoot));
                }
                roots.Add(element);
            }
            Attributes(element);
            if (StartsWith("/>"))
            {
                at += 2;
                element.Close(startTagEnd: at, selfClosing: true, end: at);
                return;
            }
            if (at < text.Length && text[at] == '>')
            {
                at++;
                element.StartTagEnd = at;
                element.IsStartTagClosed = true;
                open.Add(element);
                return;
            }
            // A start tag left open (a '<' or the end met first): taken as empty, so what follows stays its sibling.
            element.Close(startTagEnd: at, selfClosing: false, end: at, startTagClosed: false);
            if (element.Name.Length > 0)
            {
                problems.Add(new XmlProblem(element.NameRange, XmlWords.StartTagNotClosed(element.Name)));
            }
        }

        private void Attributes(XmlElement element)
        {
            while (true)
            {
                SkipSpace();
                if (at >= text.Length || text[at] is '>' or '<' || StartsWith("/>"))
                {
                    return;
                }
                int nameStart = at;
                SkipName();
                if (at == nameStart)
                {
                    // A character no name has (a stray quote, a '/'), stepped over and said once.
                    problems.Add(new XmlProblem(new TextRange(at, 1), XmlWords.Unexpected(text[at].ToString(), element.Name)));
                    at++;
                    continue;
                }
                XmlAttribute attribute = new(element, text.Substring(nameStart, at - nameStart), nameStart, at);
                int afterName = at;
                SkipSpace();
                if (at < text.Length && text[at] == '=')
                {
                    at++;
                    SkipSpace();
                    if (at < text.Length && text[at] is '"' or '\'')
                    {
                        char quote = text[at];
                        int valueStart = at + 1;
                        int close = text.IndexOf(quote, valueStart);
                        int lt = text.IndexOf('<', valueStart);
                        if (close >= 0 && (lt < 0 || close < lt))
                        {
                            attribute.SetValue(quote, valueStart, close, closed: true, text);
                            at = close + 1;
                        }
                        else
                        {
                            int end = lt < 0 ? text.Length : lt;
                            // Back off the line breaks before the next tag, so an unclosed value ends with its line.
                            int lineEnd = text.IndexOf('\n', valueStart);
                            if (lineEnd >= 0 && lineEnd < end)
                            {
                                end = lineEnd;
                            }
                            attribute.SetValue(quote, valueStart, end, closed: false, text);
                            problems.Add(new XmlProblem(attribute.NameRange, XmlWords.NoClosingQuote(attribute.Name)));
                            at = end;
                        }
                    }
                    else
                    {
                        attribute.SetValue('\0', at, at, closed: false, text);
                        problems.Add(new XmlProblem(attribute.NameRange, XmlWords.NotInQuotes(attribute.Name)));
                    }
                }
                else
                {
                    at = afterName;
                    problems.Add(new XmlProblem(attribute.NameRange, XmlWords.NoValue(attribute.Name)));
                }
                if (element.Attributes.Any(a => a.Name == attribute.Name))
                {
                    problems.Add(new XmlProblem(attribute.NameRange, XmlWords.SetTwice(attribute.Name)));
                }
                element.AddAttribute(attribute);
            }
        }

        private void EndTag()
        {
            int start = at;
            at += 2;
            int nameStart = at;
            SkipName();
            string name = text.Substring(nameStart, at - nameStart);
            int nameEnd = at;
            SkipSpace();
            bool closed = at < text.Length && text[at] == '>';
            if (closed)
            {
                at++;
            }
            int match = open.FindLastIndex(e => e.Name == name);
            if (match < 0)
            {
                problems.Add(new XmlProblem(nameEnd > nameStart ? TextRange.FromBounds(nameStart, nameEnd) : TextRange.FromBounds(start, start + 2),
                    name.Length > 0 ? XmlWords.EndTagUnmatched(name) : XmlWords.EndTagNameMissing));
                return;
            }
            for (int i = open.Count - 1; i > match; i--)
            {
                XmlElement unclosed = open[i];
                unclosed.End = start;
                problems.Add(new XmlProblem(unclosed.NameRange, XmlWords.ElementNotClosed(unclosed.Name)));
            }
            XmlElement element = open[match];
            open.RemoveRange(match, open.Count - match);
            element.EndTagStart = start;
            element.EndTagNameStart = nameStart;
            element.EndTagNameEnd = nameEnd;
            element.End = at;
            element.IsClosed = closed;
            if (!closed)
            {
                problems.Add(new XmlProblem(TextRange.FromBounds(nameStart, nameEnd), XmlWords.EndTagNotClosed(name)));
            }
        }

        private void SkipName()
        {
            while (at < text.Length && MarkupNames.IsNameChar(text[at]))
            {
                at++;
            }
        }

        private void SkipSpace()
        {
            while (at < text.Length && char.IsWhiteSpace(text[at]))
            {
                at++;
            }
        }
    }
}

/// <summary>An element: its name as written (<c>prefix:Name</c>, or <c>Owner.Property</c> for a property element), its
/// attributes, children and content, and where each of its tags stands.</summary>
public sealed class XmlElement
{
    private List<XmlAttribute>? attributes;
    private List<XmlElement>? children;
    private List<XmlText>? texts;

    internal XmlElement(string name, int start, int nameStart, int nameEnd)
    {
        Name = name;
        Start = start;
        NameStart = nameStart;
        NameEnd = nameEnd;
        StartTagEnd = nameEnd;
        End = nameEnd;
    }

    public XmlElement? Parent { get; internal set; }

    public string Name { get; }

    /// <summary>The name's prefix (<c>x</c> of <c>x:String</c>), empty for none.</summary>
    public string Prefix => Name.IndexOf(':') is var colon and >= 0 ? Name[..colon] : string.Empty;

    /// <summary>The name after its prefix.</summary>
    public string LocalName => Name.IndexOf(':') is var colon and >= 0 ? Name[(colon + 1)..] : Name;

    /// <summary>Whether it sets a property of its parent's (<c>&lt;Grid.RowDefinitions&gt;</c>) rather than make an object.</summary>
    public bool IsPropertyElement => LocalName.Contains('.', StringComparison.Ordinal);

    /// <summary>The offset of its <c>&lt;</c>.</summary>
    public int Start { get; }

    public int NameStart { get; }

    public int NameEnd { get; }

    public TextRange NameRange => TextRange.FromBounds(NameStart, NameEnd);

    /// <summary>After the start tag's <c>&gt;</c> or <c>/&gt;</c>; where it stopped when the tag was never closed.</summary>
    public int StartTagEnd { get; internal set; }

    public bool IsStartTagClosed { get; internal set; }

    public bool IsSelfClosing { get; private set; }

    /// <summary>After its end tag (or <c>/&gt;</c>), or where the markup stopped holding it.</summary>
    public int End { get; internal set; }

    /// <summary>Whether its markup ends as written (a self-closing tag, or an end tag with its <c>&gt;</c>).</summary>
    public bool IsClosed { get; internal set; }

    public int? EndTagStart { get; internal set; }

    public int? EndTagNameStart { get; internal set; }

    public int? EndTagNameEnd { get; internal set; }

    public TextRange? EndTagNameRange => EndTagNameStart is { } start && EndTagNameEnd is { } end ? TextRange.FromBounds(start, end) : null;

    public IReadOnlyList<XmlAttribute> Attributes => attributes ?? (IReadOnlyList<XmlAttribute>)[];

    public IReadOnlyList<XmlElement> Children => children ?? (IReadOnlyList<XmlElement>)[];

    /// <summary>Its content's text, each run between child elements that is more than white space.</summary>
    public IReadOnlyList<XmlText> Texts => texts ?? (IReadOnlyList<XmlText>)[];

    /// <summary>Where its content starts and ends (empty for a self-closing element).</summary>
    public TextRange Content => IsSelfClosing || !IsStartTagClosed ? new TextRange(StartTagEnd, 0) : TextRange.FromBounds(StartTagEnd, EndTagStart ?? End);

    public XmlAttribute? Attribute(string name)
    {
        foreach (XmlAttribute attribute in Attributes)
        {
            if (attribute.Name == name)
            {
                return attribute;
            }
        }
        return null;
    }

    /// <summary>Its ancestors, its parent first.</summary>
    public IEnumerable<XmlElement> Ancestors()
    {
        for (XmlElement? parent = Parent; parent is not null; parent = parent.Parent)
        {
            yield return parent;
        }
    }

    /// <summary>It and everything under it, in document order, walked with a stack of its own.</summary>
    public IEnumerable<XmlElement> DescendantsAndSelf() => Trees.DepthFirst([this], e => e.Children);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"<{Name}> at {Start}");

    internal void AddAttribute(XmlAttribute attribute) => (attributes ??= []).Add(attribute);

    internal void AddChild(XmlElement child) => (children ??= []).Add(child);

    internal void AddText(XmlText text) => (texts ??= []).Add(text);

    internal void Close(int startTagEnd, bool selfClosing, int end, bool startTagClosed = true)
    {
        StartTagEnd = startTagEnd;
        IsStartTagClosed = startTagClosed;
        IsSelfClosing = selfClosing;
        End = end;
        IsClosed = selfClosing;
    }
}

/// <summary>An attribute: its name as written (<c>xmlns:vm</c>, <c>Grid.Row</c>, <c>x:Name</c>), and its value both as
/// written between the quotes and with XML's character references read.</summary>
public sealed class XmlAttribute
{
    internal XmlAttribute(XmlElement owner, string name, int nameStart, int nameEnd)
    {
        Owner = owner;
        Name = name;
        NameStart = nameStart;
        NameEnd = nameEnd;
    }

    public XmlElement Owner { get; }

    public string Name { get; }

    public string Prefix => Name.IndexOf(':') is var colon and >= 0 ? Name[..colon] : string.Empty;

    public string LocalName => Name.IndexOf(':') is var colon and >= 0 ? Name[(colon + 1)..] : Name;

    public int NameStart { get; }

    public int NameEnd { get; }

    public TextRange NameRange => TextRange.FromBounds(NameStart, NameEnd);

    public bool HasValue { get; private set; }

    public char Quote { get; private set; }

    /// <summary>After the opening quote.</summary>
    public int ValueStart { get; private set; }

    /// <summary>At the closing quote, or where an unclosed value stops.</summary>
    public int ValueEnd { get; private set; }

    public TextRange ValueRange => TextRange.FromBounds(ValueStart, ValueEnd);

    public bool IsValueClosed { get; private set; }

    /// <summary>The value between the quotes as written.</summary>
    public string RawValue { get; private set; } = string.Empty;

    /// <summary>The value as XAML reads it, its character references (<c>&amp;gt;</c>) replaced.</summary>
    public string Value { get; private set; } = string.Empty;

    /// <summary>Where the whole attribute ends: after its closing quote, or its value's end.</summary>
    public int End => HasValue ? (IsValueClosed ? ValueEnd + 1 : ValueEnd) : NameEnd;

    internal void SetValue(char quote, int start, int end, bool closed, string text)
    {
        HasValue = true;
        Quote = quote;
        ValueStart = start;
        ValueEnd = end;
        IsValueClosed = closed;
        RawValue = text.Substring(start, end - start);
        Value = XmlEntities.Decode(RawValue);
    }

    public override string ToString() => $"{Name}=\"{RawValue}\"";
}

/// <summary>A run of an element's content that is more than white space, or a CDATA section's.</summary>
public readonly record struct XmlText(int Start, int End, bool IsCdata)
{
    public TextRange Range => TextRange.FromBounds(Start, End);
}

/// <summary>Where the markup is not well-formed.</summary>
public sealed record XmlProblem(TextRange Range, Words Message);

/// <summary>What an offset is in.</summary>
public enum XmlPlaceKind
{
    Content,
    Comment,
    StartTagName,
    EndTagName,
    InStartTag,
    AttributeName,
    AttributeValue,
}

public readonly record struct XmlPlace(XmlPlaceKind Kind, XmlElement? Element, XmlAttribute? Attribute);
