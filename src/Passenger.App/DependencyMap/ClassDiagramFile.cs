using System.Globalization;
using System.Text;
using System.Xml;
using Passenger.Text;

namespace Passenger.App.DependencyMap;

/// <summary>Where a diagram's type stands, in inches from the diagram's top left as a .cd writes it, and how wide its box is
/// (none where the file says none).</summary>
public readonly record struct DiagramPlace(double X, double Y, double? Width);

/// <summary>A type a .cd shows: its element (Class, Interface, Struct, Enum, Delegate), its name as the file writes it,
/// where it stands, whether its box is folded to its name, the compartments folded (Fields, Properties, Methods, Events),
/// the members it hides, those it shows as lines (an association, or a collection's), and the file it names from its
/// project's folder.</summary>
public sealed record DiagramShape(string Element, string Name, DiagramPlace? Place, bool Collapsed, IReadOnlySet<string> Folded, IReadOnlySet<string> Hidden,
    IReadOnlySet<string> Associations, IReadOnlySet<string> Collections, string? FileName);

/// <summary>A change of a diagram, made to its .cd's text where the type stands.</summary>
public abstract record DiagramChange
{
    /// <summary>A type put elsewhere, in inches.</summary>
    public sealed record Move(string Name, double X, double Y) : DiagramChange;

    /// <summary>A type added where it stands, its box as wide as given, naming its file.</summary>
    public sealed record Add(string Element, string Name, double X, double Y, double Width, string? FileName) : DiagramChange;

    /// <summary>A type taken out.</summary>
    public sealed record Remove(string Name) : DiagramChange;

    /// <summary>A type's box folded to its name, or opened.</summary>
    public sealed record Collapse(string Name, bool Collapsed) : DiagramChange;

    /// <summary>One of a type's compartments folded, or opened.</summary>
    public sealed record Fold(string Name, string Compartment, bool Folded) : DiagramChange;

    /// <summary>A type the code renamed or moved, under its name now, naming its file now where it has one.</summary>
    public sealed record Rename(string Name, string Now, string? FileName) : DiagramChange;
}

/// <summary>A Visual Studio class diagram (.cd): read for the types it shows, where and how, and changed only where a change
/// reaches, every other element, attribute, comment, space and line break kept as the file wrote it, so a diagram saved
/// after one move differs from its file in that type's place alone. What it adds is written as Class Designer writes it: an
/// element a line, indented as the file indents, ended as its lines end. Pure: the window reads and writes the file.</summary>
public sealed class ClassDiagramFile
{
    /// <summary>A diagram file's extension.</summary>
    public const string Extension = ".cd";

    /// <summary>Whether a path names a class diagram, by its extension.</summary>
    public static bool Is(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>The map's units an inch, as a .cd's places are written.</summary>
    public const double Inch = 96;

    /// <summary>The elements of the types a diagram shows; what else it holds (a comment's box, the font) it keeps.</summary>
    public static readonly IReadOnlySet<string> TypeElements = new HashSet<string>(StringComparer.Ordinal) { "Class", "Interface", "Struct", "Enum", "Delegate", "Module" };

    /// <summary>A diagram of no type, as Class Designer writes a new one; its byte-order mark, as any new file's, its
    /// folder's .editorconfig's to give.</summary>
    public static string Empty(string lineBreak) =>
        $"<?xml version=\"1.0\" encoding=\"utf-8\"?>{lineBreak}<ClassDiagram MajorVersion=\"1\" MinorVersion=\"1\">{lineBreak}  <Font Name=\"Segoe UI\" Size=\"9\" />{lineBreak}</ClassDiagram>";

    /// <summary>The hash Class Designer writes of a type it adds, of none of its members: it finds the type by its name, and
    /// works its hash out again as it saves.</summary>
    private const string NoHash = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    /// <summary>The order Class Designer writes the diagram's elements in, each kind together, the font last.</summary>
    private static readonly string[] Order = ["Comment", "Class", "Struct", "Interface", "Typedef", "Enum", "Delegate", "Module", "Font"];

    private readonly List<Shape> shapes;
    private readonly IReadOnlyList<(string Name, int Start, int End)> children;
    private readonly int close;

    /// <summary>A diagram written as one tag: from the end of its last attribute to its end, which a type added opens.</summary>
    private readonly (int Start, int End)? shut;
    private readonly string lineBreak;
    private readonly string indent;

    private ClassDiagramFile(string text, List<Shape> shapes, IReadOnlyList<(string, int, int)> children, int close, (int, int)? shut, string lineBreak, string indent)
    {
        Text = text;
        this.shapes = shapes;
        Shapes = [.. shapes.Select(s => s.Shown)];
        this.children = children;
        this.close = close;
        this.shut = shut;
        this.lineBreak = lineBreak;
        this.indent = indent;
    }

    /// <summary>The file's text as read.</summary>
    public string Text { get; }

    /// <summary>The types it shows, in its order.</summary>
    public IReadOnlyList<DiagramShape> Shapes { get; }

    /// <summary>A .cd's text read; throws <see cref="XmlException"/> where it is no XML, <see cref="Core.MalformedException"/>
    /// where it is no class diagram.</summary>
    public static ClassDiagramFile Read(string text) => new Reader(text).Read();

    /// <summary>The text with each change made in turn, read again after each.</summary>
    public static string Changed(string text, IEnumerable<DiagramChange> changes)
    {
        foreach (DiagramChange change in changes)
        {
            text = Read(text).Changed(change);
        }
        return text;
    }

    /// <summary>The text with one change made: unchanged where it names no type the file shows (an added one it shows
    /// already).</summary>
    public string Changed(DiagramChange change)
    {
        if (change is DiagramChange.Add added)
        {
            if (shapes.Any(s => s.Shown.Name == added.Name))
            {
                return Text;
            }
            return shut is { } tag ? Edited([(tag.Start, tag.End, $">{lineBreak}{Added(added)}</ClassDiagram>")]) : Insert(PlaceOf(added.Element), Added(added));
        }
        string name = change switch
        {
            DiagramChange.Move move => move.Name,
            DiagramChange.Remove remove => remove.Name,
            DiagramChange.Collapse collapse => collapse.Name,
            DiagramChange.Fold fold => fold.Name,
            DiagramChange.Rename rename => rename.Name,
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };
        if (shapes.FirstOrDefault(s => s.Shown.Name == name) is not { } shape)
        {
            return Text;
        }
        return change switch
        {
            DiagramChange.Move move => Moved(shape, move.X, move.Y),
            DiagramChange.Remove => Removed(shape.Start, shape.End),
            DiagramChange.Collapse collapse => Collapsed(shape, collapse.Collapsed),
            DiagramChange.Fold fold => Folded(shape, fold.Compartment, fold.Folded),
            DiagramChange.Rename rename => Renamed(shape, rename.Now, rename.FileName),
            _ => Text,
        };
    }

    /// <summary>Where an element of a kind is added: on the line after the last of its kind, or of a kind written before it,
    /// else before the first, else before the diagram's end.</summary>
    private int PlaceOf(string element)
    {
        int rank = Rank(element);
        if (children.LastOrDefault(c => Rank(c.Name) <= rank) is { Name: not null } before)
        {
            int end = before.End;
            return end < Text.Length && Text[end] == '\r' && end + 1 < Text.Length && Text[end + 1] == '\n' ? end + 2 : end < Text.Length && Text[end] is '\r' or '\n' ? end + 1 : end;
        }
        return children.Count > 0 ? LineStart(children[0].Start) : close;

        static int Rank(string name) => Array.IndexOf(Order, name) is >= 0 and int at ? at : Order.Length - 2;
    }

    /// <summary>A number as a .cd writes it: in inches, to a thousandth, no zeros after the point.</summary>
    public static string Number(double value) => Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);

    private string Moved(Shape shape, double x, double y)
    {
        if (shape.Position is not { } position)
        {
            return Child(shape, 0, $"<Position X=\"{Number(x)}\" Y=\"{Number(y)}\" />");
        }
        // Each value written over where it stands, one missing put after the element's name.
        List<(int Start, int End, string Text)> edits = [];
        foreach ((string attribute, double value) in (ReadOnlySpan<(string, double)>)[("X", x), ("Y", y)])
        {
            edits.Add(position.Attributes.TryGetValue(attribute, out Span at) ? (at.Start, at.End, Number(value)) : (position.NameEnd, position.NameEnd, $" {attribute}=\"{Number(value)}\""));
        }
        return Edited(edits);
    }

    private string Collapsed(Shape shape, bool collapsed)
    {
        if (shape.Collapsed is { } at)
        {
            // The attribute with the space before it, as the file has it.
            return collapsed ? Edited([(at.Start, at.End, "true")]) : Edited([(shape.CollapsedWhole!.Value.Start, shape.CollapsedWhole.Value.End, string.Empty)]);
        }
        return collapsed ? Insert(shape.NameValueEnd + 1, " Collapsed=\"true\"") : Text;
    }

    private string Folded(Shape shape, string compartment, bool folded)
    {
        Compartment? written = shape.Compartments.FirstOrDefault(c => c.Name == compartment);
        if (!folded)
        {
            if (written is null)
            {
                return Text;
            }
            // The last compartment opened takes the list with it.
            return shape.Compartments.Count == 1 && shape.CompartmentList is { } list ? Removed(list.Start, list.End) : Removed(written.Start, written.End);
        }
        if (written is { Collapsed: { } value })
        {
            return Edited([(value.Start, value.End, "true")]);
        }
        string line = $"<Compartment Name=\"{XmlEntities.Encode(compartment)}\" Collapsed=\"true\" />";
        if (shape.CompartmentList is { } compartments && shape.Compartments.Count > 0)
        {
            Compartment last = shape.Compartments[^1];
            return Insert(last.End, lineBreak + IndentOf(last.Start) + line);
        }
        string inner = IndentOf(shape.Start) + indent;
        string block = $"<Compartments>{lineBreak}{inner}{indent}{line}{lineBreak}{inner}</Compartments>";
        // An empty list written over, else the list put where Class Designer writes it.
        return shape.CompartmentList is { } empty ? Edited([(empty.Start, empty.End, block)]) : Child(shape, shape.CompartmentsAt, block);
    }

    private string Renamed(Shape shape, string now, string? fileName)
    {
        List<(int Start, int End, string Text)> edits = [(shape.NameValueStart, shape.NameValueEnd, XmlEntities.Encode(now))];
        if (fileName is not null && shape.FileName is { } file && XmlEntities.DecodeText(Text[file.Start..file.End]) != fileName)
        {
            edits.Add((file.Start, file.End, XmlEntities.Encode(fileName)));
        }
        return Edited(edits);
    }

    /// <summary>An element added as Class Designer writes a type it is given: its place and width, then its hash and file;
    /// one of no file named (another project's) with an empty TypeIdentifier, as Class Designer writes it.</summary>
    private string Added(DiagramChange.Add added)
    {
        string inner = indent + indent;
        StringBuilder written = new();
        written.Append(indent).Append('<').Append(added.Element).Append(" Name=\"").Append(XmlEntities.Encode(added.Name)).Append("\">").Append(lineBreak);
        written.Append(inner).Append($"<Position X=\"{Number(added.X)}\" Y=\"{Number(added.Y)}\" Width=\"{Number(added.Width)}\" />").Append(lineBreak);
        if (added.FileName is { } file)
        {
            written.Append(inner).Append("<TypeIdentifier>").Append(lineBreak);
            written.Append(inner).Append(indent).Append("<HashCode>").Append(NoHash).Append("</HashCode>").Append(lineBreak);
            written.Append(inner).Append(indent).Append("<FileName>").Append(XmlEntities.Encode(file)).Append("</FileName>").Append(lineBreak);
            written.Append(inner).Append("</TypeIdentifier>").Append(lineBreak);
        }
        else
        {
            written.Append(inner).Append("<TypeIdentifier />").Append(lineBreak);
        }
        written.Append(indent).Append("</").Append(added.Element).Append('>').Append(lineBreak);
        return written.ToString();
    }

    /// <summary>A child put into a type's element at a place among its children (0 its first), on a line of its own; an
    /// element written as one tag opened to hold it.</summary>
    private string Child(Shape shape, int place, string child)
    {
        string inner = IndentOf(shape.Start) + indent;
        if (shape.SelfClosing)
        {
            return Edited([(TrimmedBefore(Text, Text.LastIndexOf('/', shape.End - 1), shape.Start), shape.End, $">{lineBreak}{inner}{child}{lineBreak}{IndentOf(shape.Start)}</{shape.Shown.Element}>")]);
        }
        int at = place < shape.Children.Count ? LineStart(shape.Children[place]) : LineStart(shape.CloseStart);
        return Insert(at, inner + child + lineBreak);
    }

    /// <summary>Where a tag's "/>" begins with the spaces before it, none past the tag's start.</summary>
    private static int TrimmedBefore(string text, int slash, int start)
    {
        int trimmed = slash;
        while (trimmed > start && text[trimmed - 1] is ' ' or '\t')
        {
            trimmed--;
        }
        return trimmed;
    }

    private int LineStart(int at) => LineStart(Text, at);

    /// <summary>The start of the line a place stands on where only spaces stand before it there, else the place.</summary>
    private static int LineStart(string text, int at)
    {
        int start = at;
        while (start > 0 && text[start - 1] is ' ' or '\t')
        {
            start--;
        }
        return start == 0 || text[start - 1] is '\n' or '\r' ? start : at;
    }

    private string IndentOf(int at) => Text[LineStart(at)..at];

    /// <summary>An element taken out with its line where it stands alone on it, else alone.</summary>
    private string Removed(int start, int end)
    {
        int from = LineStart(start);
        int to = end;
        if (from != start || from == 0 || Text[from - 1] is '\n' or '\r')
        {
            int after = to;
            while (after < Text.Length && Text[after] is ' ' or '\t')
            {
                after++;
            }
            if (from != start || after == Text.Length || Text[after] is '\r' or '\n')
            {
                to = after < Text.Length && Text[after] == '\r' && after + 1 < Text.Length && Text[after + 1] == '\n' ? after + 2
                    : after < Text.Length && Text[after] is '\r' or '\n' ? after + 1 : after;
                if (to == Text.Length && from > 0)
                {
                    // The file's last element: the line break before it goes, as none follows it.
                    from = from >= 2 && Text[from - 2] == '\r' && Text[from - 1] == '\n' ? from - 2 : from - 1;
                }
                return Edited([(from, to, string.Empty)]);
            }
        }
        return Edited([(start, end, string.Empty)]);
    }

    private string Insert(int at, string text) => Edited([(at, at, text)]);

    private string Edited(IEnumerable<(int Start, int End, string Text)> edits)
    {
        StringBuilder text = new(Text);
        foreach ((int start, int end, string put) in edits.OrderByDescending(e => e.Start))
        {
            text.Remove(start, end - start).Insert(start, put);
        }
        return text.ToString();
    }

    /// <summary>A place in the text, from its first character to past its last.</summary>
    private readonly record struct Span(int Start, int End);

    private sealed class Element
    {
        public required string Name { get; init; }
        public required int Start { get; init; }
        public int NameEnd { get; init; }
        public Dictionary<string, Span> Attributes { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, Span> AttributesWhole { get; } = new(StringComparer.Ordinal);
        public int End { get; set; }
        public bool SelfClosing { get; init; }
        public int CloseStart { get; set; }
        public List<Element> Children { get; } = [];
        public Span? Content { get; set; }

        public string? Value(string text, string attribute) =>
            Attributes.TryGetValue(attribute, out Span at) ? XmlEntities.Decode(text[at.Start..at.End]) : null;
    }

    private sealed record Compartment(string Name, int Start, int End, Span? Collapsed);

    private sealed record Shape(DiagramShape Shown, int Start, int End, bool SelfClosing, int CloseStart, IReadOnlyList<int> Children, int NameValueStart, int NameValueEnd,
        Span? Collapsed, Span? CollapsedWhole, Element? Position, Span? FileName, Span? CompartmentList, IReadOnlyList<Compartment> Compartments, int CompartmentsAt);

    /// <summary>The text read through XML's own reader, each element's place in it found from where the reader says it
    /// stands.</summary>
    private sealed class Reader(string text)
    {
        private readonly List<int> lines = LineStarts(text);

        /// <summary>The byte-order mark Class Designer writes, which XML's reader refuses as text: read past, its place kept.</summary>
        private readonly int mark = text.StartsWith('\uFEFF') ? 1 : 0;

        public ClassDiagramFile Read()
        {
            XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            Element? root = null;
            Stack<Element> open = [];
            using (XmlReader reader = XmlReader.Create(new StringReader(text[mark..]), settings))
            {
                IXmlLineInfo at = (IXmlLineInfo)reader;
                while (reader.Read())
                {
                    if (reader.NodeType == XmlNodeType.Element)
                    {
                        int start = Offset(at.LineNumber, at.LinePosition) - 1;
                        int tagEnd = TagEnd(start);
                        Element element = new() { Name = reader.LocalName, Start = start, NameEnd = start + 1 + reader.Name.Length, SelfClosing = reader.IsEmptyElement };
                        while (reader.MoveToNextAttribute())
                        {
                            int named = Offset(at.LineNumber, at.LinePosition);
                            Span value = ValueAfter(named + reader.Name.Length);
                            element.Attributes[reader.Name] = value;
                            int before = named;
                            while (before > start && char.IsWhiteSpace(text[before - 1]))
                            {
                                before--;
                            }
                            element.AttributesWhole[reader.Name] = new Span(before, value.End + 1);
                        }
                        reader.MoveToElement();
                        if (open.TryPeek(out Element? parent))
                        {
                            parent.Children.Add(element);
                        }
                        else
                        {
                            root = element;
                        }
                        if (element.SelfClosing)
                        {
                            element.End = tagEnd;
                            element.CloseStart = tagEnd;
                        }
                        else
                        {
                            element.Content = new Span(tagEnd, tagEnd);
                            open.Push(element);
                        }
                    }
                    else if (reader.NodeType == XmlNodeType.EndElement)
                    {
                        Element closed = open.Pop();
                        closed.CloseStart = Offset(at.LineNumber, at.LinePosition) - 2;
                        closed.End = text.IndexOf('>', closed.CloseStart) + 1;
                        closed.Content = new Span(closed.Content!.Value.Start, closed.CloseStart);
                    }
                }
            }
            if (root is not { Name: "ClassDiagram" })
            {
                throw new Core.MalformedException(MapWords.NotADiagram);
            }
            string lineBreak = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            string indent = root.Children.Count > 0 ? text[LineStart(text, root.Children[0].Start)..root.Children[0].Start] : "  ";
            List<Shape> shapes = [.. root.Children.Where(c => TypeElements.Contains(c.Name) && c.Attributes.ContainsKey("Name")).Select(ShapeOf)];
            return new ClassDiagramFile(text, shapes, [.. root.Children.Select(c => (c.Name, c.Start, c.End))], root.SelfClosing ? root.Start : LineStart(text, root.CloseStart),
                root.SelfClosing ? (TrimmedBefore(text, text.LastIndexOf('/', root.End - 1), root.Start), root.End) : null, lineBreak, indent.Length == 0 ? "  " : indent);
        }

        private Shape ShapeOf(Element element)
        {
            Element? position = element.Children.FirstOrDefault(c => c.Name == "Position");
            DiagramPlace? place = position is null ? null : new DiagramPlace(Number(position, "X") ?? 0, Number(position, "Y") ?? 0, Number(position, "Width"));
            Element? identifier = element.Children.FirstOrDefault(c => c.Name == "TypeIdentifier");
            Element? file = identifier?.Children.FirstOrDefault(c => c.Name == "FileName");
            Element? list = element.Children.FirstOrDefault(c => c.Name == "Compartments");
            List<Compartment> compartments = [.. (list?.Children ?? []).Where(c => c.Name == "Compartment" && c.Value(text, "Name") is not null)
                .Select(c => new Compartment(c.Value(text, "Name")!, c.Start, c.End, c.Attributes.TryGetValue("Collapsed", out Span collapsed) ? collapsed : null))];
            HashSet<string> folded = [.. (list?.Children ?? []).Where(c => c.Name == "Compartment" && c.Value(text, "Collapsed") == "true").Select(c => c.Value(text, "Name")!)];
            HashSet<string> hidden = [.. Named(element, "Members").Where(m => m.Value(text, "Hidden") == "true").Select(m => m.Value(text, "Name")!)];
            HashSet<string> associations = [.. Named(element, "ShowAsAssociation").Select(m => m.Value(text, "Name")!)];
            HashSet<string> collections = [.. Named(element, "ShowAsCollectionAssociation").Select(m => m.Value(text, "Name")!)];
            Span name = element.Attributes["Name"];
            element.Attributes.TryGetValue("Collapsed", out Span collapsedAt);
            bool hasCollapsed = element.Attributes.ContainsKey("Collapsed");
            DiagramShape shown = new(element.Name, XmlEntities.Decode(text[name.Start..name.End]), place, element.Value(text, "Collapsed") == "true", folded, hidden,
                associations, collections, file?.Content is { } content ? XmlEntities.DecodeText(text[content.Start..content.End]).Trim() : null);
            // Class Designer writes the compartments after the place and the hidden members.
            int compartmentsAt = element.Children.FindLastIndex(c => c.Name is "Position" or "Members") + 1;
            return new Shape(shown, element.Start, element.End, element.SelfClosing, element.CloseStart, [.. element.Children.Select(c => c.Start)], name.Start, name.End,
                hasCollapsed ? collapsedAt : null, hasCollapsed ? element.AttributesWhole["Collapsed"] : null, position, file?.Content,
                list is null ? null : new Span(list.Start, list.End), compartments, compartmentsAt);
        }

        private IEnumerable<Element> Named(Element element, string list) =>
            element.Children.Where(c => c.Name == list).SelectMany(c => c.Children).Where(m => m.Value(text, "Name") is not null);

        private double? Number(Element element, string attribute) =>
            element.Value(text, attribute) is { } value && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : null;

        /// <summary>The offset of a line and column the reader counts from 1, its lines ended as XML ends them.</summary>
        private int Offset(int line, int column) => lines[line - 1] + column - 1 + (line == 1 ? mark : 0);

        /// <summary>Past the end of the tag that starts at an element's '&lt;', its values' quotes passed over.</summary>
        private int TagEnd(int start)
        {
            char quote = '\0';
            for (int i = start + 1; i < text.Length; i++)
            {
                char c = text[i];
                if (quote != '\0')
                {
                    quote = c == quote ? '\0' : quote;
                }
                else if (c is '"' or '\'')
                {
                    quote = c;
                }
                else if (c == '>')
                {
                    return i + 1;
                }
            }
            return text.Length;
        }

        /// <summary>An attribute's value between its quotes, from past its name.</summary>
        private Span ValueAfter(int nameEnd)
        {
            int equals = text.IndexOf('=', nameEnd);
            int open = equals + 1;
            while (text[open] is not ('"' or '\''))
            {
                open++;
            }
            int end = text.IndexOf(text[open], open + 1);
            return new Span(open + 1, end);
        }

        private static List<int> LineStarts(string text)
        {
            List<int> starts = [0];
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n' || (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n')))
                {
                    starts.Add(i + 1);
                }
            }
            return starts;
        }
    }
}
