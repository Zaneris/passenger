using Passenger.Core;
using System.Text;
using Passenger.Text;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>What Reformat Code makes of a XAML or XML file: the edits that lay it out (each a change of whitespace, but for
/// XAML's attribute order and empty element's end tag when those options ask), or why it was left as it is.</summary>
public sealed record XmlFormatted(IReadOnlyList<TextEdit> Edits, Words? Problem = null);

/// <summary>Reformat Code on XAML and XML: every element's line indented from its parent's, an attribute on a line of its
/// own indented as Attributes indenting says, the spaces in a tag as asked, blank lines kept up to the most allowed;
/// names, values with their quotes and character references, comments, CDATA and text kept as written, text in an
/// element with child elements not touched, nor anything under <c>xml:space="preserve"</c>. XAML also has its attributes
/// laid out as Attributes format says (wrapped at the right margin), line breaks put inside an element with children, and
/// when asked attributes in XAML Styler's order and an empty element closed in its start tag. XML keeps its line breaks
/// between tags where written, never adds or takes away whitespace where tags touch or stand apart, leaves an element's
/// text and comments' lines as written, and is refused where the layout would change more than whitespace. Markup that is
/// not well-formed is left alone, saying where.</summary>
public static class XmlFormatter
{
    /// <summary>Why a file nested past what Passenger reads, or past the stack its thread has left, is not laid out.</summary>
    public static Words TooDeep => XamlDiagnosticWords.FormatTooDeep;

    /// <summary>The settings an XML file is laid out by where its .editorconfig says nothing: XAML's defaults, but no blank
    /// line put after the XML declaration, as the tools writing NuGet.config, .resx and .xlf files put none.</summary>
    public static XamlFormatSettings XmlDefaults { get; } = new() { BlankLineAfterProcessingInstructions = false };

    /// <summary>The edits laying out <paramref name="text"/>, XAML by its rules where <paramref name="xaml"/>, else XML by
    /// its own; only those in the lines of <paramref name="within"/> when given. <paramref name="keepsWhitespace"/> is where
    /// each XAML element starts whose children's white space is what it holds, as its type says
    /// (<see cref="XamlFile.KeepsWhitespace"/>), beside those <see cref="TextElements"/> names.</summary>
    public static XmlFormatted Format(string text, XamlFormatSettings settings, IndentOptions indent, string eol, TextRange? within = null, bool xaml = true,
        IReadOnlySet<int>? keepsWhitespace = null)
    {
        XmlTree tree = XmlTree.Parse(text);
        if (tree.Stopped is not null)
        {
            return new XmlFormatted([], TooDeep);
        }
        if (tree.Problems.Count > 0)
        {
            XmlProblem first = tree.Problems.OrderBy(p => p.Range.Start).First();
            return new XmlFormatted([], XamlDiagnosticWords.FormatNotWellFormed(first.Message, LineOf(text, first.Range.Start)));
        }
        Writer writer = new(text, settings, indent, eol, xaml, keepsWhitespace ?? new HashSet<int>());
        // A measure that ran short may have been taken while the layout went on, so either is refused.
        bool laid = writer.Document(tree);
        if (!laid || writer.ShortOfStack)
        {
            return new XmlFormatted([], writer.ShortOfStack ? TooDeep : XamlDiagnosticWords.FormatUnread);
        }
        IEnumerable<TextEdit> edits = writer.Edits.OrderBy(e => e.Start);
        if (within is { } range)
        {
            int from = TextNavigation.LineStart(text, range.Start);
            int end = range.End >= text.Length ? text.Length : text.IndexOf('\n', range.End) is var feed and >= 0 ? feed : text.Length;
            edits = edits.Select(e => Clipped(text, e, from, end)).OfType<TextEdit>();
        }
        List<TextEdit> kept = [.. edits];
        if (!xaml && kept.Count > 0 && XmlContent.FirstChange(text, TextEdit.Applied(text, kept)) is { } changed)
        {
            return new XmlFormatted([], XamlDiagnosticWords.FormatWouldChange(LineOf(text, changed)));
        }
        return new XmlFormatted(kept);
    }

    /// <summary>The elements whose children are text, by their names in WPF, Avalonia, MAUI and WinUI, where no type says so:
    /// a line break put between two children that touch would be a space a person sees.</summary>
    private static readonly HashSet<string> TextElements = new(StringComparer.Ordinal)
    {
        "TextBlock", "SelectableTextBlock", "Paragraph", "Span", "Bold", "Italic", "Underline", "Hyperlink", "Run",
    };

    /// <summary>Whether a XAML element's children are text by its name: one of <see cref="TextElements"/>, or the property
    /// element setting one's inlines (<c>&lt;TextBlock.Inlines&gt;</c>).</summary>
    private static bool NamedText(XmlElement element)
    {
        string local = element.LocalName;
        int dot = local.LastIndexOf('.');
        return dot < 0 ? TextElements.Contains(local) : local[(dot + 1)..] == "Inlines" && TextElements.Contains(local[..dot]);
    }

    /// <summary>The line an offset is on, from 1, as the words say it.</summary>
    private static string LineOf(string text, int offset) =>
        (1 + text.AsSpan(0, Math.Min(offset, text.Length)).Count('\n')).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>An edit kept for the lines from <paramref name="from"/> to <paramref name="end"/> alone: whole when it is
    /// in them, the first line's indentation when it is the break before them; null when it is outside.</summary>
    private static TextEdit? Clipped(string text, TextEdit edit, int from, int end)
    {
        if (edit.Start >= from && edit.End <= end)
        {
            return edit;
        }
        if (edit.Start < from && edit.End >= from && edit.End <= end && from > 0 && text[from - 1] == '\n' && text.AsSpan(edit.Start, from - edit.Start).IsWhiteSpace()
            && edit.Text.LastIndexOf('\n') is var feed and >= 0 && !text.AsSpan(from, edit.End - from).SequenceEqual(edit.Text.AsSpan(feed + 1)))
        {
            return new TextEdit(from, edit.End - from, edit.Text[(feed + 1)..]);
        }
        return null;
    }

    private enum ItemKind
    {
        Element,
        Comment,
        Text,
        Cdata,
        Instruction,
        Declaration,
    }

    /// <summary>One piece of an element's content (or of the document's top), where it stands.</summary>
    private readonly record struct Item(ItemKind Kind, int Start, int End, XmlElement? Element = null);

    /// <summary>One layout of a text; <paramref name="xaml"/> for XAML's rules, else XML's, whose settings it reads only
    /// for what XML lays out (<see cref="XmlFormatter"/>).</summary>
    private sealed class Writer(string text, XamlFormatSettings settings, IndentOptions indent, string eol, bool xaml, IReadOnlySet<int> keepsWhitespace)
    {
        private readonly XamlFormatSettings settings = xaml ? settings
            : settings with { AttributeStyle = XamlAttributeStyle.DoNotTouch, WrapTags = false, ReorderAttributes = false, CollapseEmptyElements = false, ElementsOnOwnLines = false };

        /// <summary>Whether the white space between an element's children shows: its type or its name says its children are text.</summary>
        private bool TextHeld(XmlElement element) => keepsWhitespace.Contains(element.Start) || NamedText(element);

        /// <summary>Whether Place each element on a line of its own puts a line break before an element among an element's
        /// children, the first's being Line breaks inside elements with children's: where the whitespace between them means nothing.</summary>
        private bool OwnLines(XmlElement element, IReadOnlyList<Item> items) =>
            settings.ElementsOnOwnLines && !TextHeld(element) && items.Skip(1).Any(i => i.Kind == ItemKind.Element);

        private readonly AttributeOrder? order = xaml && settings.ReorderAttributes ? new AttributeOrder(settings.AttributeOrder) : null;

        public List<TextEdit> Edits { get; } = [];

        /// <summary>Whether the layout stopped where its thread had no stack left for a level more (<see cref="StackLeft"/>).</summary>
        public bool ShortOfStack { get; private set; }

        public bool Document(XmlTree tree)
        {
            if (Items(0, text.Length, tree.Roots) is not { } items)
            {
                return false;
            }
            Item? previous = null;
            foreach (Item item in items)
            {
                if (previous is { } before)
                {
                    int breaks = Breaks(before.End, item.Start);
                    int blank = Math.Min(Math.Max(0, breaks - 1), settings.MaxBlankLines);
                    if (before.Kind == ItemKind.Instruction && item.Kind != ItemKind.Instruction && settings.BlankLineAfterProcessingInstructions)
                    {
                        blank = Math.Max(blank, 1);
                    }
                    Replace(before.End, item.Start, Repeat(eol, blank + 1));
                }
                if (!Content(item, string.Empty, 0))
                {
                    return false;
                }
                previous = item;
            }
            return true;
        }

        /// <summary>Lays out one item placed at a line's indentation and a column: an element whole, anything else as written.</summary>
        private bool Content(Item item, string lineIndent, int column) =>
            item.Element is not { } element || Element(element, lineIndent, column);

        private bool Element(XmlElement element, string lineIndent, int column)
        {
            if (!StackLeft.Enough())
            {
                ShortOfStack = true;
                return false;
            }
            bool preserved = Preserves(element);
            int closer = element.IsSelfClosing ? element.StartTagEnd - 2 : element.StartTagEnd - 1;
            bool collapse = settings.CollapseEmptyElements && !element.IsSelfClosing && !preserved && element.EndTagStart is { } endTag
                && IsBlank(element.StartTagEnd, endTag);
            int afterName = column + 1 + element.Name.Length;
            int lastEnd = StartTag(element, lineIndent, afterName, collapse, out int tagEndColumn);
            if (collapse)
            {
                Replace(lastEnd, element.End, settings.SpaceBeforeSelfClosing ? " />" : "/>");
                return true;
            }
            string closing = element.IsSelfClosing ? (settings.SpaceBeforeSelfClosing ? " />" : "/>")
                : (settings.SpaceAfterLastAttribute && element.Attributes.Count > 0 ? " >" : ">");
            Replace(lastEnd, closer + (element.IsSelfClosing ? 2 : 1), closing);
            if (element.IsSelfClosing || element.EndTagStart is not { } end)
            {
                return true;
            }
            if (element.EndTagNameEnd is { } nameEnd)
            {
                Replace(nameEnd, element.End - 1, string.Empty);
            }
            if (preserved)
            {
                return true;
            }
            if (Items(element.StartTagEnd, end, element.Children) is not { } items)
            {
                return false;
            }
            if (!xaml)
            {
                // An XML element's text, or whitespace alone, may be what it holds, so only child markup is laid out.
                return items.Count == 0 || items.Any(i => i.Kind is ItemKind.Text or ItemKind.Cdata) || XmlChildren(element, items, lineIndent, tagEndColumn + closing.Length);
            }
            if (items.Count == 0)
            {
                Replace(element.StartTagEnd, end, Breaks(element.StartTagEnd, end) > 0 ? eol + lineIndent : string.Empty);
                return true;
            }
            if (items.Any(i => i.Kind is ItemKind.Text or ItemKind.Cdata))
            {
                // Text alone is indented by its lines; text among elements, or CDATA, is the element's as written.
                if (items.All(i => i.Kind == ItemKind.Text))
                {
                    TextLines(element.StartTagEnd, end, lineIndent);
                }
                return true;
            }
            return Children(element, items, lineIndent, tagEndColumn + closing.Length);
        }

        /// <summary>The start tag's attributes laid out, and where its last token ends (its last attribute, or its name)
        /// for the closer's gap; <paramref name="column"/> is where its name ends.</summary>
        private int StartTag(XmlElement element, string lineIndent, int column, bool collapse, out int endColumn)
        {
            IReadOnlyList<XmlAttribute> attributes = element.Attributes;
            endColumn = column;
            if (attributes.Count == 0)
            {
                return element.NameEnd;
            }
            List<XmlAttribute> laid = order is null ? [.. attributes] : order.Sort(attributes);
            string closer = collapse || element.IsSelfClosing ? (settings.SpaceBeforeSelfClosing ? " />" : "/>") : settings.SpaceAfterLastAttribute ? " >" : ">";
            string? aligned = null;
            int at = column;
            List<(XmlAttribute Attribute, string Before)> written = [];
            for (int i = 0; i < laid.Count; i++)
            {
                XmlAttribute attribute = laid[i];
                string shown = Written(attribute);
                int firstLine = shown.IndexOf('\n') is var feed and >= 0 ? feed : shown.Length;
                bool broken = settings.AttributeStyle switch
                {
                    XamlAttributeStyle.OnSingleLine => false,
                    XamlAttributeStyle.FirstAttributeOnSingleLine => i > 0,
                    XamlAttributeStyle.OnDifferentLines => laid.Count > 1,
                    _ => Breaks(GapStart(attribute), attribute.NameStart) > 0,
                };
                int closing = i == laid.Count - 1 ? closer.Length : 0;
                if (!broken && i > 0 && settings.WrapTags && settings.RightMargin > 0 && at + 1 + firstLine + closing > settings.RightMargin)
                {
                    broken = true;
                }
                string before;
                if (broken)
                {
                    string continued = Continuation(lineIndent, i == 0 ? null : aligned);
                    before = eol + continued;
                    at = indent.Columns(continued);
                    if (i == 0)
                    {
                        aligned = continued;
                    }
                }
                else
                {
                    before = " ";
                    if (i == 0)
                    {
                        aligned = indent.Whitespace(at + 1);
                    }
                    at += 1;
                }
                at = firstLine < shown.Length ? shown.Length - shown.LastIndexOf('\n') - 1 : at + shown.Length;
                written.Add((attribute, before));
            }
            endColumn = at;
            if (order is not null && !laid.SequenceEqual(attributes))
            {
                StringBuilder all = new();
                foreach ((XmlAttribute attribute, string before) in written)
                {
                    all.Append(before).Append(Written(attribute));
                }
                Replace(element.NameEnd, attributes[^1].End, all.ToString());
                return attributes[^1].End;
            }
            foreach ((XmlAttribute attribute, string before) in written)
            {
                Replace(GapStart(attribute), attribute.NameStart, before);
                SpaceEquals(attribute);
            }
            return attributes[^1].End;
        }

        /// <summary>Where the whitespace before an attribute starts: after the attribute before it, or the element's name.</summary>
        private static int GapStart(XmlAttribute attribute)
        {
            IReadOnlyList<XmlAttribute> all = attribute.Owner.Attributes;
            int index = IndexOf(all, attribute);
            return index > 0 ? all[index - 1].End : attribute.Owner.NameEnd;
        }

        private static int IndexOf(IReadOnlyList<XmlAttribute> all, XmlAttribute attribute)
        {
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == attribute)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>The indentation of an attribute on a line of its own: Attributes indenting's, aligned with the first
        /// attribute where that one is on the tag's line.</summary>
        private string Continuation(string lineIndent, string? aligned) => settings.AttributeIndent switch
        {
            XamlAttributeIndent.SingleIndent => lineIndent + indent.Unit,
            XamlAttributeIndent.DoubleIndent => lineIndent + indent.Unit + indent.Unit,
            _ => aligned ?? lineIndent + indent.Unit,
        };

        /// <summary>An attribute as laid out: its name, its '=' spaced as asked, and its value with its quotes as written.</summary>
        private string Written(XmlAttribute attribute)
        {
            string equals = settings.SpacesAroundEquals ? " = " : "=";
            return attribute.Name + equals + text[(attribute.ValueStart - 1)..attribute.End];
        }

        /// <summary>The spaces around an attribute's '=' made as asked.</summary>
        private void SpaceEquals(XmlAttribute attribute)
        {
            int equals = text.IndexOf('=', attribute.NameEnd, attribute.ValueStart - attribute.NameEnd);
            if (equals < 0)
            {
                return;
            }
            string space = settings.SpacesAroundEquals ? " " : string.Empty;
            Replace(attribute.NameEnd, equals, space);
            Replace(equals + 1, attribute.ValueStart - 1, space);
        }

        /// <summary>An element's child elements and comments, each on its line where the options or the person put one.</summary>
        private bool Children(XmlElement element, IReadOnlyList<Item> items, string lineIndent, int column)
        {
            string? childIndent = settings.ChildIndent switch
            {
                XamlContentIndent.OneIndent => lineIndent + indent.Unit,
                XamlContentIndent.ZeroIndent => lineIndent,
                XamlContentIndent.RemoveIndent => string.Empty,
                _ => null,
            };
            bool hasElements = items.Any(i => i.Kind == ItemKind.Element);
            int end = element.EndTagStart ?? element.End;
            int inner = indent.Columns(childIndent ?? lineIndent + indent.Unit);
            bool ownLines = OwnLines(element, items);
            bool text = TextHeld(element);
            // Whether the content will span lines once laid out, not as it is written, so a second Reformat changes nothing.
            bool multiline = (settings.KeepLineBreaks && Breaks(element.StartTagEnd, end) > 0) || (settings.SinglelineElementsOnNewLine && items.Count > 1)
                || ownLines || items.Any(i => Spans(i, inner));
            int previousEnd = element.StartTagEnd;
            bool previousMultiline = false;
            string currentIndent = lineIndent;
            int at = column;
            for (int i = 0; i < items.Count; i++)
            {
                Item item = items[i];
                int breaks = Breaks(previousEnd, item.Start);
                bool itemMultiline = Spans(item, inner);
                bool broken = i == 0
                    ? (breaks > 0 && settings.KeepLineBreaks) || (hasElements && settings.BreaksInsideElementsWithChildren) || (multiline && settings.BreaksInsideMultilineElements)
                    : (breaks > 0 && settings.KeepLineBreaks) || (itemMultiline ? settings.MultilineElementsOnNewLine : settings.SinglelineElementsOnNewLine)
                        || (previousMultiline && settings.MultilineElementsOnNewLine) || (ownLines && item.Kind == ItemKind.Element);
                if (!broken && settings.WrapAroundElements && settings.RightMargin > 0 && at + 1 + Width(item) > settings.RightMargin)
                {
                    broken = true;
                }
                // In text, two children that touch stay touching: white space put between them would show.
                if (i > 0 && text && item.Start == previousEnd)
                {
                    broken = false;
                }
                if (broken)
                {
                    int blank = Math.Min(Math.Max(0, breaks - 1), settings.MaxBlankLines);
                    string before = childIndent ?? (breaks > 0 ? LastLine(previousEnd, item.Start) : lineIndent + indent.Unit);
                    int oldColumn = breaks > 0 ? indent.Columns(LastLine(previousEnd, item.Start)) : -1;
                    Replace(previousEnd, item.Start, Repeat(eol, blank + 1) + before);
                    currentIndent = before;
                    at = indent.Columns(before);
                    if (item.Kind == ItemKind.Comment && oldColumn >= 0)
                    {
                        Shift(item.Start, item.End, at - oldColumn);
                    }
                }
                else
                {
                    string between = breaks > 0 || item.Start == previousEnd ? string.Empty : " ";
                    Replace(previousEnd, item.Start, between);
                    at += between.Length;
                }
                if (item.Element is { } child && !Element(child, currentIndent, at))
                {
                    return false;
                }
                at = Breaks(item.Start, item.End) > 0 ? indent.Columns(currentIndent) + LastLineLength(item.Start, item.End) : at + Width(item);
                previousEnd = item.End;
                previousMultiline = itemMultiline;
            }
            int closingBreaks = Breaks(previousEnd, end);
            bool closingBroken = (closingBreaks > 0 && settings.KeepLineBreaks) || (hasElements && settings.BreaksInsideElementsWithChildren)
                || (multiline && settings.BreaksInsideMultilineElements);
            Replace(previousEnd, end, closingBroken ? eol + lineIndent : string.Empty);
            return true;
        }

        /// <summary>An XML element's child elements, comments and processing instructions, each gap before and between them
        /// that holds a line break laid out as its breaks say (blank lines up to the most allowed) at the indent Indent inside
        /// element gives, and the end tag's on a line of its own at the element's; a gap with none kept as written, so no
        /// whitespace is put where tags touch nor taken away where some stands. <paramref name="column"/> is where the start
        /// tag ends.</summary>
        private bool XmlChildren(XmlElement element, IReadOnlyList<Item> items, string lineIndent, int column)
        {
            string? childIndent = settings.ChildIndent switch
            {
                XamlContentIndent.OneIndent => lineIndent + indent.Unit,
                XamlContentIndent.ZeroIndent => lineIndent,
                XamlContentIndent.RemoveIndent => string.Empty,
                _ => null,
            };
            int previousEnd = element.StartTagEnd;
            string currentIndent = lineIndent;
            int at = column;
            foreach (Item item in items)
            {
                if (Breaks(previousEnd, item.Start) is var breaks and > 0)
                {
                    string before = childIndent ?? LastLine(previousEnd, item.Start);
                    Replace(previousEnd, item.Start, Repeat(eol, Math.Min(breaks - 1, settings.MaxBlankLines) + 1) + before);
                    currentIndent = before;
                    at = indent.Columns(before);
                }
                else
                {
                    at += item.Start - previousEnd;
                }
                if (item.Element is { } child && !Element(child, currentIndent, at))
                {
                    return false;
                }
                at = Breaks(item.Start, item.End) > 0 ? indent.Columns(currentIndent) + LastLineLength(item.Start, item.End) : at + Width(item);
                previousEnd = item.End;
            }
            int end = element.EndTagStart ?? element.End;
            if (Breaks(previousEnd, end) > 0)
            {
                Replace(previousEnd, end, eol + lineIndent);
            }
            return true;
        }

        /// <summary>Whether an item will span lines once laid out, from its structure and the options rather than its line
        /// breaks as written (but where the options keep those): a start tag broken over lines, content with an element,
        /// text over lines; <paramref name="column"/> is where it would start, for the right margin.</summary>
        private bool Spans(Item item, int column)
        {
            if (item.Element is not { } element)
            {
                return Breaks(item.Start, item.End) > 0;
            }
            if (spans.TryGetValue(element, out bool known))
            {
                return known;
            }
            // Short of stack, the layout stops at the next element it lays out, so what this says goes unused.
            if (!StackLeft.Enough())
            {
                ShortOfStack = true;
                return true;
            }
            bool spanning = TagSpans(element, column) || ContentSpans(element, column + indent.Size);
            spans[element] = spanning;
            return spanning;
        }

        private readonly Dictionary<XmlElement, bool> spans = [];

        /// <summary>How wide an item is on one line once laid out: an element's start tag as its attributes are written,
        /// then its content and end tag as written; anything else's first line.</summary>
        private int Width(Item item)
        {
            if (item.Element is not { } element)
            {
                int feed = text.IndexOf('\n', item.Start, item.End - item.Start);
                return (feed < 0 ? item.End : feed) - item.Start;
            }
            int tag = 1 + element.Name.Length + element.Attributes.Sum(a => 1 + Written(a).Length)
                + (element.IsSelfClosing ? (settings.SpaceBeforeSelfClosing ? 3 : 2) : 1);
            return element.IsSelfClosing || element.EndTagStart is not { } end ? tag : tag + (element.End - element.StartTagEnd);
        }

        private bool TagSpans(XmlElement element, int column)
        {
            IReadOnlyList<XmlAttribute> attributes = element.Attributes;
            if (attributes.Any(a => a.RawValue.Contains('\n', StringComparison.Ordinal)))
            {
                return true;
            }
            if (attributes.Count > 1 && settings.AttributeStyle is XamlAttributeStyle.FirstAttributeOnSingleLine or XamlAttributeStyle.OnDifferentLines)
            {
                return true;
            }
            if (settings.AttributeStyle == XamlAttributeStyle.DoNotTouch && attributes.Any(a => Breaks(GapStart(a), a.NameStart) > 0))
            {
                return true;
            }
            int length = column + 1 + element.Name.Length + attributes.Sum(a => 1 + Written(a).Length) + 3;
            return settings.WrapTags && settings.RightMargin > 0 && attributes.Count > 1 && length > settings.RightMargin;
        }

        private bool ContentSpans(XmlElement element, int column)
        {
            if (element.IsSelfClosing || element.EndTagStart is not { } end)
            {
                return false;
            }
            if (Preserves(element) || Items(element.StartTagEnd, end, element.Children) is not { } items || items.Any(i => i.Kind is ItemKind.Text or ItemKind.Cdata))
            {
                return Breaks(element.StartTagEnd, end) > 0;
            }
            if (items.Count == 0)
            {
                return !(settings.CollapseEmptyElements && !Preserves(element)) && Breaks(element.StartTagEnd, end) > 0;
            }
            return (items.Any(i => i.Kind == ItemKind.Element) && settings.BreaksInsideElementsWithChildren) || (settings.KeepLineBreaks && Breaks(element.StartTagEnd, end) > 0)
                || (settings.SinglelineElementsOnNewLine && items.Count > 1) || OwnLines(element, items) || items.Any(i => Spans(i, column));
        }

        /// <summary>An element's text over several lines: each line's indentation Indent inside element that contains text
        /// says, the end tag's line its element's, a blank line left empty.</summary>
        private void TextLines(int start, int end, string lineIndent)
        {
            string? inside = settings.TextIndent switch
            {
                XamlContentIndent.OneIndent => lineIndent + indent.Unit,
                XamlContentIndent.ZeroIndent => lineIndent,
                XamlContentIndent.RemoveIndent => string.Empty,
                _ => null,
            };
            if (inside is null)
            {
                return;
            }
            for (int feed = text.IndexOf('\n', start); feed >= 0 && feed < end; feed = text.IndexOf('\n', feed + 1))
            {
                int lineStart = feed + 1;
                int first = lineStart;
                while (first < end && text[first] is ' ' or '\t')
                {
                    first++;
                }
                if (first == end)
                {
                    Replace(lineStart, first, lineIndent);
                }
                else if (text[first] is '\r' or '\n')
                {
                    Replace(lineStart, first, string.Empty);
                }
                else
                {
                    Replace(lineStart, first, inside);
                }
            }
        }

        /// <summary>A comment's lines after its first moved as far as its first was, so it keeps its shape.</summary>
        private void Shift(int start, int end, int delta)
        {
            if (delta == 0)
            {
                return;
            }
            for (int feed = text.IndexOf('\n', start); feed >= 0 && feed < end; feed = text.IndexOf('\n', feed + 1))
            {
                int first = feed + 1;
                while (first < end && text[first] is ' ' or '\t')
                {
                    first++;
                }
                if (first < end && text[first] is not ('\r' or '\n'))
                {
                    Replace(feed + 1, first, indent.Whitespace(Math.Max(0, indent.Columns(text.AsSpan(feed + 1, first - feed - 1)) + delta)));
                }
            }
        }

        /// <summary>A range's pieces: elements (from the tree's), comments, CDATA, processing instructions, declarations and
        /// text, the whitespace between them left out; null where something there is none of these.</summary>
        private List<Item>? Items(int start, int end, IReadOnlyList<XmlElement> elements)
        {
            List<Item> items = [];
            int next = 0;
            int at = start;
            while (at < end)
            {
                while (at < end && char.IsWhiteSpace(text[at]))
                {
                    at++;
                }
                if (at >= end)
                {
                    break;
                }
                if (next < elements.Count && elements[next].Start == at)
                {
                    items.Add(new Item(ItemKind.Element, at, elements[next].End, elements[next]));
                    at = elements[next].End;
                    next++;
                    continue;
                }
                (ItemKind kind, string open, string close) = text[at] != '<' ? (ItemKind.Text, string.Empty, string.Empty)
                    : Starts(at, "<!--") ? (ItemKind.Comment, "<!--", "-->")
                    : Starts(at, "<![CDATA[") ? (ItemKind.Cdata, "<![CDATA[", "]]>")
                    : Starts(at, "<?") ? (ItemKind.Instruction, "<?", "?>")
                    : Starts(at, "<!") ? (ItemKind.Declaration, "<!", ">")
                    : (ItemKind.Element, string.Empty, string.Empty);
                if (kind == ItemKind.Element)
                {
                    return null;
                }
                if (kind == ItemKind.Text)
                {
                    int lt = text.IndexOf('<', at, end - at);
                    int stop = lt < 0 ? end : lt;
                    int last = stop;
                    while (last > at && char.IsWhiteSpace(text[last - 1]))
                    {
                        last--;
                    }
                    items.Add(new Item(ItemKind.Text, at, last));
                    at = stop;
                    continue;
                }
                int found = text.IndexOf(close, at + open.Length, StringComparison.Ordinal);
                if (found < 0 || found + close.Length > end)
                {
                    return null;
                }
                items.Add(new Item(kind, at, found + close.Length));
                at = found + close.Length;
            }
            return next == elements.Count ? items : null;
        }

        private bool Starts(int at, string what) => string.CompareOrdinal(text, at, what, 0, what.Length) == 0;

        /// <summary>Whether an element or one it is in keeps its whitespace (<c>xml:space="preserve"</c>).</summary>
        private static bool Preserves(XmlElement element)
        {
            for (XmlElement? at = element; at is not null; at = at.Parent)
            {
                if (at.Attribute("xml:space") is { } space)
                {
                    return space.Value.Trim() == "preserve";
                }
            }
            return false;
        }

        private int Breaks(int start, int end)
        {
            int count = 0;
            for (int i = start; i < end; i++)
            {
                if (text[i] == '\n')
                {
                    count++;
                }
            }
            return count;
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

        /// <summary>A gap's whitespace after its last line break: the indentation its next line has.</summary>
        private string LastLine(int start, int end)
        {
            int feed = end > start ? text.LastIndexOf('\n', end - 1, end - start) : -1;
            return feed < 0 ? string.Empty : text[(feed + 1)..end];
        }

        /// <summary>How long a multiline item's last line is past its indentation, which its own layout sets.</summary>
        private int LastLineLength(int start, int end)
        {
            int feed = end > start ? text.LastIndexOf('\n', end - 1, end - start) : -1;
            int first = feed + 1;
            while (first < end && text[first] is ' ' or '\t')
            {
                first++;
            }
            return end - first;
        }

        private static string Repeat(string what, int times) => times == 1 ? what : string.Concat(Enumerable.Repeat(what, times));

        private void Replace(int start, int end, string with)
        {
            if (end < start)
            {
                return;
            }
            if (end - start == with.Length && string.CompareOrdinal(text, start, with, 0, with.Length) == 0)
            {
                return;
            }
            Edits.Add(new TextEdit(start, end - start, with));
        }
    }

    /// <summary>XAML Styler's attribute ordering rule groups read: where each attribute goes, by the rule that names it
    /// most nearly (a name, then <c>Prefix.*</c> or <c>xmlns:*</c>, then <c>*:*</c>, then <c>*</c>), the first such
    /// group's, its order among the others there kept.</summary>
    private sealed class AttributeOrder
    {
        private readonly List<(int Group, int Position, string Rule)> rules = [];

        public AttributeOrder(string groups)
        {
            string[] split = groups.Split([';', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            for (int group = 0; group < split.Length; group++)
            {
                string[] named = split[group].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                for (int position = 0; position < named.Length; position++)
                {
                    rules.Add((group, position, named[position]));
                }
            }
        }

        public List<XmlAttribute> Sort(IReadOnlyList<XmlAttribute> attributes) =>
            [.. attributes.Select((a, i) => (Attribute: a, Index: i, Rank: Rank(a.Name)))
                .OrderBy(x => x.Rank.Group).ThenBy(x => x.Rank.Position).ThenBy(x => x.Index).Select(x => x.Attribute)];

        private (int Group, int Position) Rank(string name)
        {
            (int Group, int Position, int Score) best = (int.MaxValue, 0, -1);
            foreach ((int group, int position, string rule) in rules)
            {
                int score = Score(rule, name);
                if (score > best.Score)
                {
                    best = (group, position, score);
                }
            }
            return best.Score < 0 ? (int.MaxValue, 0) : (best.Group, best.Position);
        }

        private static int Score(string rule, string name)
        {
            if (rule == name)
            {
                return 3;
            }
            if (rule == "*")
            {
                return 0;
            }
            if (rule == "*:*")
            {
                return name.Contains(':', StringComparison.Ordinal) ? 1 : -1;
            }
            if (rule.EndsWith('*') && name.StartsWith(rule[..^1], StringComparison.Ordinal))
            {
                return 2;
            }
            return -1;
        }
    }
}
