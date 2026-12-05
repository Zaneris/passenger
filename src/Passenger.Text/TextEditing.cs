using Passenger.Core;

namespace Passenger.Text;

/// <summary>An edit worked out but not yet applied: the edits (in the snapshot it was planned on),
/// where every caret ends up after them, and the kind of edit for undo.</summary>
public sealed record EditPlan(IReadOnlyList<TextEdit> Edits, SelectionSet Selections, EditKind Kind)
{
    /// <summary>Text the edits take out and put back elsewhere as it was (the line a moved line steps over), for what keeps
    /// offsets in it (a fold) to go with it rather than collapse where it was taken out.</summary>
    public IReadOnlyList<TextMove> Moved { get; init; } = [];

    /// <summary>The end tags a person may go on to type by hand once this has run, a "&lt;/" having been typed at each caret.</summary>
    public EndTagTyping? EndTags { get; init; }

    /// <summary>The pairs of brackets a line break split, the closer pushed onto a line of its own below the caret: where
    /// each bracket stands in the text after, one pair for each caret that split one.</summary>
    public IReadOnlyList<SplitPair> Split { get; init; } = [];

    /// <summary>The closers the typing help wrote after an opener or a quote typed, each at the caret it typed at: where
    /// each stands in the text after, its opener just before it.</summary>
    public IReadOnlyList<int> Closed { get; init; } = [];
}

/// <summary>A pair of brackets a line break split (<see cref="EditPlan.Split"/>): the opener's and the closer's places.</summary>
public readonly record struct SplitPair(int Opener, int Closer);

/// <summary>Text moved whole: <paramref name="Length"/> characters at <paramref name="From"/> in the text before stand at
/// <paramref name="To"/> in the text after.</summary>
public readonly record struct TextMove(int From, int Length, int To);

/// <summary>Every editing command, as a function from text and carets to an <see cref="EditPlan"/>.
/// Each acts on every caret at once; a command with nothing to do returns null.</summary>
public static class TextEditing
{
    private const string Openers = "([{";
    private const string Closers = ")]}";

    public static EditPlan Insert(TextSnapshot text, SelectionSet selections, string typed, EditKind kind = EditKind.Typing)
    {
        List<Replacement> replacements = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            replacements.Add(new Replacement(s.Start, s.End, typed, typed.Length, typed.Length, i));
        }
        return Build(replacements, selections, kind);
    }

    /// <summary>Typing with the editor's help: a bracket or quote typed over a selection wraps it, an
    /// opener before a space gets its closer (<see cref="EditPlan.Closed"/>), and a closer typed in front of the same closer steps
    /// over it; where only white space and a line break stand before that closer, and the code takes it for the
    /// closer of what the caret is in, every bracket around paired (<paramref name="closesWhole"/>, by its place), it
    /// types over it all the same (<see cref="OverWritten"/>). Anything else is <see cref="Insert"/>.</summary>
    public static EditPlan Type(TextSnapshot text, SelectionSet selections, string typed, Func<int, bool>? closesWhole = null)
    {
        if (typed.Length != 1)
        {
            return Insert(text, selections, typed);
        }
        char c = typed[0];
        int opener = Openers.IndexOf(c);
        bool quote = c is '"' or '\'';
        List<Replacement> replacements = [];
        List<int> closed = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            char next = s.End < text.Length ? text[s.End] : '\n';
            char previous = s.Start > 0 ? text[s.Start - 1] : '\n';
            if (!s.IsEmpty && (opener >= 0 || quote))
            {
                char close = quote ? c : Closers[opener];
                string inner = text.GetText(s.Start, s.Length);
                replacements.Add(new Replacement(s.Start, s.End, c + inner + close, 1, 1 + inner.Length, i));
            }
            else if (s.IsEmpty && (Closers.Contains(c) || quote) && next == c)
            {
                replacements.Add(new Replacement(s.Start, s.Start + 1, typed, 1, 1, i));
            }
            else if (s.IsEmpty && closesWhole is not null && Closers.Contains(c)
                && OverWritten(text, s.Start, c, i + 1 < selections.Count ? selections.Items[i + 1].Start : text.Length, closesWhole) is { } over)
            {
                replacements.Add(over with { Owner = i });
            }
            else if (s.IsEmpty && opener >= 0 && (char.IsWhiteSpace(next) || Closers.Contains(next) || next is ';' or ','))
            {
                replacements.Add(new Replacement(s.Start, s.End, c.ToString() + Closers[opener], 1, 1, i));
                closed.Add(i);
            }
            else if (s.IsEmpty && quote && !(s.Start > 0 && WordCharacters.IsWordAt(text, s.Start - 1)) && !WordCharacters.IsWord(next) && previous != c)
            {
                replacements.Add(new Replacement(s.Start, s.End, new string(c, 2), 1, 1, i));
                closed.Add(i);
            }
            else
            {
                replacements.Add(new Replacement(s.Start, s.End, typed, 1, 1, i));
            }
        }
        EditPlan plan = Build(replacements, selections, EditKind.Typing);
        return closed.Count == 0 ? plan : plan with { Closed = [.. closed.Select(owner => plan.Selections.Items[owner].Caret)] };
    }

    /// <summary>A closer typed at <paramref name="caret"/> over the same closer further on, only white space and a line break
    /// between and the code taking it for the closer of what the caret is in (<paramref name="closesWhole"/>): the white
    /// space taken out, and where the caret had a line to itself, that line, the closer staying as it stands, else the
    /// closer brought up to the caret; the caret after it. Null where it types over none.</summary>
    private static Replacement? OverWritten(TextSnapshot text, int caret, char closer, int limit, Func<int, bool> closesWhole)
    {
        int at = caret;
        bool broken = false;
        while (at < limit && text[at] is ' ' or '\t' or '\r' or '\n')
        {
            broken |= text[at] == '\n';
            at++;
        }
        if (!broken || at >= limit || text[at] != closer || !closesWhole(at))
        {
            return null;
        }
        LineSpan line = text.GetLine(text.GetLineFromOffset(caret));
        int from = TextNavigation.IndentEnd(text, line) == caret ? line.Start : caret;
        int to = from == caret ? at : text.GetLineStart(text.GetLineFromOffset(at));
        return new Replacement(from, to, string.Empty, at - to + 1, at - to + 1, 0);
    }

    /// <summary>The end tag a character just typed in <paramref name="markup"/> completes, a step of its own after the typing:
    /// a start tag's '>' writes its end tag after the caret, which stays, unless the tag closes itself, HTML makes the element
    /// empty or an end tag after it closes the element; "&lt;/" writes the open element's name and '>', over a '>' after it, the
    /// caret after it, or joins the very end tag it would make, there or past white space, the caret inside it, the next keys
    /// typing over either (<see cref="EditPlan.EndTags"/>). Null where nothing is completed: a comment, a value, CDATA, a script.</summary>
    public static EditPlan? CloseTag(TextSnapshot text, SelectionSet selections, string typed, MarkupKind markup)
    {
        if (markup == MarkupKind.None || typed is not (">" or "/"))
        {
            return null;
        }
        if (typed == "/")
        {
            return EndTagNames(text, selections, markup);
        }
        List<Replacement> replacements = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            if (s.IsEmpty && EndTagFor(text, s.Caret, markup) is { } closing)
            {
                replacements.Add(new Replacement(s.Caret, s.Caret, closing, 0, 0, i));
            }
        }
        return replacements.Count == 0 ? null : Build(replacements, selections, EditKind.Other);
    }

    /// <summary>The end tag each "&lt;/" just typed begins (<see cref="CloseTag"/>). Typing over goes by every caret at once, so
    /// where one has no name here the others go past a tag after them whole.</summary>
    private static EditPlan? EndTagNames(TextSnapshot text, SelectionSet selections, MarkupKind markup)
    {
        string?[] names = [.. selections.Items.Select(s => s.IsEmpty ? OpenNameAt(text, s.Caret, markup) : null)];
        bool everyCaret = names.All(n => n is not null);
        List<Replacement> replacements = [];
        List<TagTypedOver> tags = [];
        for (int i = 0; i < names.Length; i++)
        {
            if (names[i] is not { } name)
            {
                continue;
            }
            int caret = selections.Items[i].Caret;
            string end = $"</{name}>";
            int written = WrittenEndTag(text, caret, name, markup);
            TagTypedOver tag = written < 0 ? new TagTypedOver(end, false) : Joining(text, caret, written, end);
            if (tag.Indent is { } indent && indent != tag.TagIndent)
            {
                replacements.Add(new Replacement(caret - 2 - indent.Length, caret - 2, tag.TagIndent, 0, 0, i));
            }
            if (tag.Ahead && everyCaret)
            {
                replacements.Add(Removal(caret, written + 2, i));
            }
            else
            {
                int over = tag.Ahead ? written + end.Length - caret : caret < text.Length && text[caret] == '>' ? 1 : 0;
                replacements.Add(new Replacement(caret, caret + over, name + ">", name.Length + 1, name.Length + 1, i));
            }
            tags.Add(tag);
        }
        return replacements.Count == 0 ? null : Build(replacements, selections, EditKind.Other) with { EndTags = everyCaret ? new EndTagTyping(tags) : null };
    }

    /// <summary>Where the end tag of <paramref name="name"/> stands that a "&lt;/" before <paramref name="caret"/> joins, only
    /// white space between them; -1 with none, or where taking it for the open element's would leave an element of its name
    /// holding that one with no end tag, that tag then being the holder's and what is typed the one the text lacks.</summary>
    private static int WrittenEndTag(TextSnapshot text, int caret, string name, MarkupKind markup)
    {
        int at = caret;
        while (at < text.Length && text[at] is ' ' or '\t' or '\r' or '\n')
        {
            at++;
        }
        string end = $"</{name}>";
        return at + end.Length <= text.Length && text.GetText(at, end.Length) == end && MarkupIndent.OwnEndTagsAfter(text, caret - 2, name, markup) ? at : -1;
    }

    /// <summary>The end tag at <paramref name="written"/> a "&lt;/" before <paramref name="caret"/> joins: one on a line of its
    /// own above the tag takes that line away, the tag staying as it stands; one after text brings the tag up to it.</summary>
    private static TagTypedOver Joining(TextSnapshot text, int caret, int written, string end)
    {
        string between = text.GetText(caret, written - caret);
        LineSpan line = text.GetLine(text.GetLineFromOffset(caret));
        bool alone = between.AsSpan().IndexOfAny('\r', '\n') >= 0 && TextNavigation.IndentEnd(text, line) == caret - 2;
        return new TagTypedOver(end, true, between, alone ? text.GetText(line.Start, caret - 2 - line.Start) : null);
    }

    /// <summary>The end tag a start tag's '>' just before <paramref name="caret"/> takes (<see cref="CloseTag"/>); null for none.</summary>
    private static string? EndTagFor(TextSnapshot text, int caret, MarkupKind markup)
    {
        int gt = caret - 1;
        if (gt < 2 || text[gt] != '>' || text[gt - 1] == '/' || MarkupIndent.StartTagAt(text, gt, markup) is not { } tag || NameAt(text, tag + 1, gt) is not { } name)
        {
            return null;
        }
        return (markup == MarkupKind.Html && MarkupNames.IsVoid(name)) || MarkupIndent.ClosedAfter(text, caret, name, markup) ? null : $"</{name}>";
    }

    /// <summary>The name an end tag begun just before <paramref name="caret"/> closes (<see cref="CloseTag"/>): the innermost
    /// element's open there; null where none is, or a name follows already.</summary>
    private static string? OpenNameAt(TextSnapshot text, int caret, MarkupKind markup)
    {
        int lt = caret - 2;
        if (lt < 0 || text[lt] != '<' || text[lt + 1] != '/' || (caret < text.Length && MarkupNames.IsNameChar(text[caret])))
        {
            return null;
        }
        return MarkupIndent.OpenAt(text, lt, markup) is { } open ? NameAt(text, open + 1, text.Length) : null;
    }

    /// <summary>The tag name that starts at <paramref name="at"/>, read no further than <paramref name="limit"/>; null for none.</summary>
    private static string? NameAt(TextSnapshot text, int at, int limit)
    {
        int end = at;
        while (end < limit && MarkupNames.IsNameChar(text[end]))
        {
            end++;
        }
        return end > at && MarkupNames.IsNameStart(text[at]) ? text.GetText(at, end - at) : null;
    }

    public static EditPlan? Backspace(TextSnapshot text, SelectionSet selections, IndentOptions indent)
    {
        List<Replacement> replacements = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            if (!s.IsEmpty)
            {
                replacements.Add(Removal(s.Start, s.End, i));
                continue;
            }
            int at = s.Caret;
            if (at == 0)
            {
                continue;
            }
            LineSpan line = text.GetLine(text.GetLineFromOffset(at));
            if (at == line.Start)
            {
                replacements.Add(Removal(text.GetLine(line.Line - 1).End, at, i));
                continue;
            }
            char before = text[at - 1];
            char after = at < text.Length ? text[at] : '\0';
            int opener = Openers.IndexOf(before);
            if ((opener >= 0 && after == Closers[opener]) || (before is '"' or '\'' && after == before))
            {
                replacements.Add(Removal(at - 1, at + 1, i));
                continue;
            }
            if (!indent.UseTabs && before == ' ' && SpacesStart(text, line.Start, at) == line.Start)
            {
                int stop = (at - line.Start - 1) / indent.Size * indent.Size;
                replacements.Add(Removal(line.Start + stop, at, i));
                continue;
            }
            replacements.Add(Removal(TextNavigation.PreviousGrapheme(text, at), at, i));
        }
        return replacements.Count == 0 ? null : Build(Union(replacements), selections, EditKind.DeleteBackward);
    }

    /// <summary>Where the spaces just before an offset of a line begin, read back a block at a time on the stack.</summary>
    private static int SpacesStart(TextSnapshot text, int lineStart, int at)
    {
        Span<char> block = stackalloc char[64];
        while (at > lineStart)
        {
            int from = Math.Max(lineStart, at - block.Length);
            Span<char> read = block[..(at - from)];
            text.CopyTo(from, read);
            int last = read.LastIndexOfAnyExcept(' ');
            if (last >= 0)
            {
                return from + last + 1;
            }
            at = from;
        }
        return at;
    }

    public static EditPlan? Delete(TextSnapshot text, SelectionSet selections)
    {
        List<Replacement> replacements = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            if (!s.IsEmpty)
            {
                replacements.Add(Removal(s.Start, s.End, i));
            }
            else if (s.Caret < text.Length)
            {
                replacements.Add(Removal(s.Caret, TextNavigation.NextGrapheme(text, s.Caret), i));
            }
        }
        return replacements.Count == 0 ? null : Build(Union(replacements), selections, EditKind.DeleteForward);
    }

    public static EditPlan? DeleteWord(TextSnapshot text, SelectionSet selections, bool backward, WordStop stop)
    {
        List<Replacement> replacements = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            if (!s.IsEmpty)
            {
                replacements.Add(Removal(s.Start, s.End, i));
                continue;
            }
            int to = backward ? TextNavigation.PreviousWord(text, s.Caret) : TextNavigation.NextWord(text, s.Caret, stop);
            if (to != s.Caret)
            {
                replacements.Add(Removal(Math.Min(to, s.Caret), Math.Max(to, s.Caret), i));
            }
        }
        EditKind kind = backward ? EditKind.DeleteBackward : EditKind.DeleteForward;
        return replacements.Count == 0 ? null : Build(Union(replacements), selections, kind);
    }

    /// <summary>Enter: a line break carrying the line's indentation, one level more after an opening
    /// bracket, and the closer pushed to its own line when the caret sat between a pair. Spaces right
    /// after the caret go, up to the next caret, so the new line starts at its indentation; from inside the
    /// indentation, that is the whole line's, which the text moved down keeps. In <paramref name="markup"/> the tags
    /// decide instead: a level in after a start tag, its end tag pushed to a line of its own at the element's.</summary>
    public static EditPlan NewLine(TextSnapshot text, SelectionSet selections, string eol, IndentOptions indent, MarkupKind markup = MarkupKind.None)
    {
        List<Replacement> replacements = [];
        List<(int Owner, int Opener, int FromCaret)> split = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            LineSpan line = text.GetLine(text.GetLineFromOffset(s.Start));
            string lineIndent = text.GetText(line.Start, TextNavigation.IndentEnd(text, line) - line.Start);

            LineSpan endLine = text.GetLine(text.GetLineFromOffset(s.End));
            // A later caret in these spaces breaks the line itself, so this one's spaces, and any pair, stop at it.
            int limit = i + 1 < selections.Count ? Math.Min(endLine.End, selections.Items[i + 1].Start) : endLine.End;
            int end = s.End;
            while (end < limit && text[end] is ' ' or '\t')
            {
                end++;
            }
            int before = TextNavigation.WhitespaceBefore(text, line, s.Start);
            char next = end < limit ? text[end] : '\0';
            int opener = before > line.Start ? Openers.IndexOf(text[before - 1]) : -1;
            string extra = opener >= 0 ? indent.Unit : string.Empty;

            if (markup != MarkupKind.None && MarkupIndent.ForNewLine(text, s.Start, end, limit, markup, indent) is { } tags)
            {
                string inserted = eol + tags.Indent + (tags.EndTagIndent is { } endTag ? eol + endTag : string.Empty);
                int caret = eol.Length + tags.Indent.Length;
                replacements.Add(new Replacement(s.Start, end, inserted, caret, caret, i));
            }
            else if (opener >= 0 && next == Closers[opener])
            {
                string inserted = eol + lineIndent + extra + eol + lineIndent;
                int caret = eol.Length + lineIndent.Length + extra.Length;
                replacements.Add(new Replacement(s.Start, end, inserted, caret, caret, i));
                split.Add((i, before - 1, eol.Length + lineIndent.Length));
            }
            else
            {
                string inserted = eol + lineIndent + extra;
                replacements.Add(new Replacement(s.Start, end, inserted, inserted.Length, inserted.Length, i));
            }
        }
        EditPlan plan = Build(replacements, selections, EditKind.Other);
        return split.Count == 0 ? plan : plan with
        {
            Split = [.. split.Select(p => new SplitPair(MapOffset(p.Opener, plan.Edits, afterInsertions: false), plan.Selections.Items[p.Owner].Caret + p.FromCaret))],
        };
    }

    /// <summary>A layout's one edit around <paramref name="caret"/>, which it puts <paramref name="into"/> its text, as the
    /// edits it makes to each run of white space, the caret ending a run: what stands at the code and at the caret is
    /// carried past them, the code's characters never rewritten. Null where the edit changes more than white space, or
    /// puts the caret among other code than it stood in.</summary>
    public static List<TextEdit>? Respaced(TextSnapshot text, TextEdit edit, int caret, int into)
    {
        if (edit.End > text.Length || caret < edit.Start || caret > edit.End || into < 0 || into > edit.Text.Length)
        {
            return null;
        }
        string was = text.GetText(edit.Start, edit.Length);
        string now = edit.Text;
        int caretWas = caret - edit.Start;
        bool passed = false;
        List<TextEdit> edits = [];
        int i = 0;
        int j = 0;
        while (true)
        {
            int runWas = i;
            int runNow = j;
            while (i < was.Length && (passed || i != caretWas) && char.IsWhiteSpace(was[i]))
            {
                i++;
            }
            while (j < now.Length && (passed || j != into) && char.IsWhiteSpace(now[j]))
            {
                j++;
            }
            if (!was.AsSpan(runWas, i - runWas).SequenceEqual(now.AsSpan(runNow, j - runNow)))
            {
                TextEdit run = TextEdit.Between(was[runWas..i], now[runNow..j]);
                edits.Add(run with { Start = edit.Start + runWas + run.Start });
            }
            bool atCaret = !passed && i == caretWas;
            if (atCaret != (!passed && j == into))
            {
                return null;
            }
            if (atCaret)
            {
                passed = true;
                continue;
            }
            if (i == was.Length || j == now.Length)
            {
                return i == was.Length && j == now.Length ? edits : null;
            }
            if (was[i] != now[j])
            {
                return null;
            }
            i++;
            j++;
        }
    }

    /// <summary>Shift+Enter (<paramref name="above"/> false) or Ctrl+Enter: a new indented line below
    /// or above the caret's line, wherever on it the caret is; below one in <paramref name="markup"/>, indented as Enter
    /// at the line's end indents it.</summary>
    public static EditPlan StartNewLine(TextSnapshot text, SelectionSet selections, string eol, IndentOptions indent, bool above, MarkupKind markup = MarkupKind.None)
    {
        List<Replacement> replacements = [];
        HashSet<int> lines = [];
        for (int i = 0; i < selections.Count; i++)
        {
            LineSpan line = text.GetLine(text.GetLineFromOffset(selections.Items[i].Caret));
            if (!lines.Add(line.Line))
            {
                continue;
            }
            string lineIndent = text.GetText(line.Start, TextNavigation.IndentEnd(text, line) - line.Start);
            if (above)
            {
                string inserted = lineIndent + eol;
                replacements.Add(new Replacement(line.Start, line.Start, inserted, lineIndent.Length, lineIndent.Length, i));
            }
            else
            {
                int trimmed = TextNavigation.WhitespaceBefore(text, line, line.End);
                bool opens = trimmed > line.Start && Openers.Contains(text[trimmed - 1]);
                string inserted = markup != MarkupKind.None && MarkupIndent.ForNewLine(text, line.End, line.End, line.End, markup, indent) is { } tags
                    ? eol + tags.Indent
                    : eol + lineIndent + (opens ? indent.Unit : string.Empty);
                replacements.Add(new Replacement(line.End, line.End, inserted, inserted.Length, inserted.Length, i));
            }
        }
        return Build(replacements, selections, EditKind.Other);
    }

    /// <summary>Tab: a selection over several lines indents those lines, each with the lines <paramref name="folded"/>
    /// hides behind it; otherwise each caret's selection is replaced by indentation up to the next stop.</summary>
    public static EditPlan Indent(TextSnapshot text, SelectionSet selections, IndentOptions indent, IReadOnlyList<(int First, int Last)>? folded = null)
    {
        bool lines = selections.Items.Any(s => text.GetLineFromOffset(s.Start) != text.GetLineFromOffset(s.End));
        if (!lines)
        {
            List<Replacement> replacements = [];
            for (int i = 0; i < selections.Count; i++)
            {
                Selection s = selections.Items[i];
                int visual = TextNavigation.VisualColumn(text, s.Start, indent.TabWidth);
                string inserted = indent.UseTabs ? "\t" : new string(' ', indent.Size - visual % indent.Size);
                replacements.Add(new Replacement(s.Start, s.End, inserted, inserted.Length, inserted.Length, i));
            }
            return Build(replacements, selections, EditKind.Typing);
        }
        List<TextEdit> edits = [];
        foreach (int lineNumber in BlockLines(text, selections, folded))
        {
            LineSpan line = text.GetLine(lineNumber);
            if (line.Length > 0)
            {
                edits.Add(new TextEdit(line.Start, 0, indent.Unit));
            }
        }
        return Mapped(edits, selections, EditKind.Other);
    }

    /// <summary>Shift+Tab: every touched line, with the lines <paramref name="folded"/> hides behind it, loses a tab or up
    /// to one level of spaces.</summary>
    public static EditPlan? Outdent(TextSnapshot text, SelectionSet selections, IndentOptions indent, IReadOnlyList<(int First, int Last)>? folded = null)
    {
        List<TextEdit> edits = [];
        foreach (int lineNumber in BlockLines(text, selections, folded))
        {
            LineSpan line = text.GetLine(lineNumber);
            if (line.Length == 0)
            {
                continue;
            }
            if (text[line.Start] == '\t')
            {
                edits.Add(new TextEdit(line.Start, 1, string.Empty));
                continue;
            }
            int spaces = 0;
            while (spaces < indent.Size && spaces < line.Length && text[line.Start + spaces] == ' ')
            {
                spaces++;
            }
            if (spaces > 0)
            {
                edits.Add(new TextEdit(line.Start, spaces, string.Empty));
            }
        }
        return edits.Count == 0 ? null : Mapped(edits, selections, EditKind.Other);
    }

    /// <summary>Duplicates each caret's line below it, the caret following onto the copy; a
    /// selection is duplicated after itself instead, and the copy selected. A line takes the lines
    /// <paramref name="folded"/> hides behind it along, as every line command does.</summary>
    public static EditPlan Duplicate(TextSnapshot text, SelectionSet selections, string eol, IReadOnlyList<(int First, int Last)>? folded = null)
    {
        List<Replacement> replacements = [];
        HashSet<int> lines = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            if (!s.IsEmpty)
            {
                string selected = text.GetText(s.Start, s.Length);
                bool forward = s.Caret >= s.Anchor;
                replacements.Add(new Replacement(s.End, s.End, selected, forward ? 0 : selected.Length, forward ? selected.Length : 0, i));
                continue;
            }
            (int first, int last) = ShownLine(text.GetLineFromOffset(s.Caret), folded);
            if (!lines.Add(first))
            {
                continue;
            }
            LineSpan top = text.GetLine(first);
            LineSpan bottom = text.GetLine(last);
            string copy = text.GetText(top.Start, bottom.End - top.Start);
            int column = s.Caret - top.Start;
            // After the line's break, so a fold ending with the line stays out of the copy; the last line has none.
            replacements.Add(bottom.BreakLength > 0
                ? new Replacement(bottom.EndIncludingBreak, bottom.EndIncludingBreak, copy + eol, column, column, i)
                : new Replacement(bottom.End, bottom.End, eol + copy, eol.Length + column, eol.Length + column, i));
        }
        return Build(replacements, selections, EditKind.Other);
    }

    /// <summary>Deletes every line a caret or selection touches, with the lines <paramref name="folded"/> hides behind
    /// them; carets stay at their column on the line that moves up into the gap.</summary>
    public static EditPlan DeleteLines(TextSnapshot text, SelectionSet selections, IReadOnlyList<(int First, int Last)>? folded = null)
    {
        List<(int First, int Last)> blocks = Blocks(text, selections, folded);
        List<TextEdit> edits = blocks.Select(b => LineBlockRemoval(text, b.First, b.Last)).ToList();
        TextSnapshot after = text.Apply(edits);
        return new EditPlan(edits, selections.With(s =>
        {
            TextPosition position = text.GetPosition(s.Caret);
            int removedAbove = blocks.Where(b => b.Last < position.Line).Sum(b => b.Last - b.First + 1);
            int line = position.Line;
            foreach ((int first, int last) in blocks)
            {
                if (first <= position.Line && position.Line <= last)
                {
                    line = first;
                }
            }
            line = Math.Min(line - removedAbove, after.LineCount - 1);
            return Selection.At(after.GetOffset(new TextPosition(line, position.Column)));
        }), EditKind.Other);
    }

    /// <summary>Moves every touched line up or down past its neighbour, carets and selections travelling with them; a line
    /// takes the lines <paramref name="folded"/> hides behind it along, and a neighbour shown with folded lines is stepped
    /// over whole. The lines stay and their neighbour goes round them, so what is in them (a fold, a breakpoint) goes with
    /// them. Nothing moves if any block is already at the edge.</summary>
    public static EditPlan? MoveLines(TextSnapshot text, SelectionSet selections, string eol, bool up, IReadOnlyList<(int First, int Last)>? folded = null)
    {
        List<(int First, int Last)> blocks = Blocks(text, selections, folded);
        if (up ? blocks[0].First == 0 : blocks[^1].Last == text.LineCount - 1)
        {
            return null;
        }
        List<TextEdit> edits = [];
        List<TextMove> moved = [];
        int[] deltas = new int[blocks.Count];
        int shift = 0;
        void Add(TextEdit edit)
        {
            edits.Add(edit);
            shift += edit.Text.Length - edit.Length;
        }
        for (int b = 0; b < blocks.Count; b++)
        {
            (int first, int last) = blocks[b];
            LineSpan top = text.GetLine(first);
            LineSpan bottom = text.GetLine(last);
            (int nearFirst, int nearLast) = ShownLine(up ? first - 1 : last + 1, folded);
            LineSpan nearTop = text.GetLine(nearFirst);
            LineSpan nearBottom = text.GetLine(nearLast);
            string neighbour = text.GetText(nearTop.Start, nearBottom.End - nearTop.Start);
            deltas[b] = (up ? -1 : 1) * (nearLast - nearFirst + 1);
            if (up)
            {
                Add(new TextEdit(nearTop.Start, top.Start - nearTop.Start, string.Empty));
                // After the block's break, so a fold ending with the block stays out of the neighbour; the last line has none.
                bool broken = bottom.BreakLength > 0;
                int at = broken ? bottom.EndIncludingBreak : bottom.End;
                moved.Add(new TextMove(nearTop.Start, neighbour.Length, at + shift + (broken ? 0 : eol.Length)));
                Add(new TextEdit(at, 0, broken ? neighbour + eol : eol + neighbour));
            }
            else
            {
                moved.Add(new TextMove(nearTop.Start, neighbour.Length, top.Start + shift));
                Add(new TextEdit(top.Start, 0, neighbour + eol));
                int from = nearBottom.BreakLength > 0 ? bottom.EndIncludingBreak : bottom.End;
                Add(new TextEdit(from, (nearBottom.BreakLength > 0 ? nearBottom.EndIncludingBreak : nearBottom.End) - from, string.Empty));
            }
        }
        TextSnapshot after = text.Apply(edits);
        return new EditPlan(edits, selections.With(s =>
        {
            int line = CoveredLines(text, s).First;
            int delta = deltas[blocks.FindIndex(b => b.First <= line && line <= b.Last)];
            TextPosition anchor = text.GetPosition(s.Anchor);
            TextPosition caret = text.GetPosition(s.Caret);
            return new Selection(
                after.GetOffset(anchor with { Line = anchor.Line + delta }),
                after.GetOffset(caret with { Line = caret.Line + delta }),
                s.PreferredX);
        }), EditKind.Other) { Moved = moved };
    }

    /// <summary>Comments every touched line, with the lines <paramref name="folded"/> hides behind it, with
    /// <paramref name="prefix"/> at their shallowest indentation, or uncomments them if every non-blank one is already
    /// commented. With a <paramref name="suffix"/> (a block comment's end, for a language with no line comment, as
    /// <c>&lt;!--</c> and <c>--&gt;</c> in XML) each line is wrapped in the two. Given <paramref name="add"/>, only ever
    /// comments (true) or only ever uncomments (false).</summary>
    public static EditPlan? ToggleLineComment(TextSnapshot text, SelectionSet selections, string prefix, string? suffix = null, bool? add = null,
        IReadOnlyList<(int First, int Last)>? folded = null)
    {
        List<(LineSpan Line, string Content, int Indent)> filled = [];
        foreach (int lineNumber in BlockLines(text, selections, folded))
        {
            LineSpan line = text.GetLine(lineNumber);
            string content = text.GetText(line.Start, line.Length);
            if (content.AsSpan().Trim().Length > 0)
            {
                filled.Add((line, content, TextNavigation.IndentLength(content)));
            }
        }
        if (filled.Count == 0)
        {
            return null;
        }
        bool commented = filled.All(x => x.Content.AsSpan(x.Indent).StartsWith(prefix, StringComparison.Ordinal)
            && (suffix is null || x.Content.AsSpan(x.Indent + prefix.Length).TrimEnd().EndsWith(suffix, StringComparison.Ordinal)));
        if (add == commented)
        {
            return null;
        }
        List<TextEdit> edits = [];
        if (commented)
        {
            foreach ((LineSpan line, string content, int lineIndent) in filled)
            {
                int length = prefix.Length;
                if (lineIndent + length < content.Length && content[lineIndent + length] == ' ')
                {
                    length++;
                }
                edits.Add(new TextEdit(line.Start + lineIndent, length, string.Empty));
                if (suffix is not null)
                {
                    int end = content.AsSpan().TrimEnd().Length - suffix.Length;
                    int from = end > lineIndent + length && content[end - 1] == ' ' ? end - 1 : end;
                    edits.Add(new TextEdit(line.Start + from, end + suffix.Length - from, string.Empty));
                }
            }
        }
        else
        {
            int column = filled.Min(x => x.Indent);
            foreach ((LineSpan line, string content, _) in filled)
            {
                edits.Add(new TextEdit(line.Start + column, 0, suffix is null ? prefix + " " : prefix));
                if (suffix is not null)
                {
                    edits.Add(new TextEdit(line.Start + content.AsSpan().TrimEnd().Length, 0, suffix));
                }
            }
        }
        return Mapped(edits, selections, EditKind.Other);
    }

    /// <summary>Comment with Block Comment: each selection wrapped in <paramref name="start"/> and
    /// <paramref name="end"/>, or, where it is a block comment already or lies in one, that comment's ends taken off; a
    /// caret with nothing selected takes off the comment it is in, or elsewhere gets an empty one with the caret inside.</summary>
    public static EditPlan? ToggleBlockComment(TextSnapshot text, SelectionSet selections, string start, string end)
    {
        string all = text.ToString();
        List<TextEdit> edits = [];
        HashSet<int> emptied = [];
        HashSet<int> uncommented = [];
        foreach (Selection s in selections.Items)
        {
            TextEdit[] own;
            TextRange? comment = Enclosing(all, s, start, end);
            if (comment is { } enclosing)
            {
                if (uncommented.Contains(enclosing.Start))
                {
                    continue;
                }
                int opened = enclosing.Start + start.Length;
                int closed = enclosing.End - end.Length;
                int afterStart = opened < closed && all[opened] == ' ' ? 1 : 0;
                int beforeEnd = closed - 1 > opened && all[closed - 1] == ' ' ? 1 : 0;
                own = [new TextEdit(enclosing.Start, start.Length + afterStart, string.Empty), new TextEdit(closed - beforeEnd, end.Length + beforeEnd, string.Empty)];
            }
            else if (s.IsEmpty)
            {
                if (emptied.Contains(s.Caret))
                {
                    continue;
                }
                own = [new TextEdit(s.Caret, 0, start + end)];
            }
            else
            {
                own = [new TextEdit(s.Start, 0, start), new TextEdit(s.End, 0, end)];
            }
            // Carets in a comment holding another start ("/*.cs") find one end: edits meeting another's go whole.
            if (own.Any(e => edits.Any(made => Meet(made, e))))
            {
                continue;
            }
            edits.AddRange(own);
            if (comment is { } taken)
            {
                uncommented.Add(taken.Start);
            }
            else if (s.IsEmpty)
            {
                emptied.Add(s.Caret);
            }
        }
        if (edits.Count == 0)
        {
            return null;
        }
        List<TextEdit> sorted = [.. edits.OrderBy(e => e.Start)];
        // A caret given an empty comment stands inside it; every other is carried as a whole-line edit carries it.
        return new EditPlan(sorted, selections.With(s => s.IsEmpty && emptied.Contains(s.Caret)
            ? Selection.At(Map(sorted, s.Caret, true) - end.Length)
            : Carried(sorted, s)), EditKind.Other);
    }

    /// <summary>Whether an edit overlaps one made before it, as <see cref="TextDocument.Edit"/> refuses them once sorted
    /// (the one made first goes first of two at one place).</summary>
    private static bool Meet(TextEdit made, TextEdit edit) => made.Start <= edit.Start ? edit.Start < made.End : made.Start < edit.End;

    /// <summary>The block comment a selection is, or lies in: the nearest start at or before it with no end between, and
    /// the first end at or after it.</summary>
    private static TextRange? Enclosing(string text, Selection s, string start, string end)
    {
        if (text.Length == 0)
        {
            return null;
        }
        ReadOnlySpan<char> selected = text.AsSpan(s.Start, s.Length);
        int from = s.Start + (selected.Length - selected.TrimStart().Length);
        int to = Math.Max(from, s.End - (selected.Length - selected.TrimEnd().Length));
        int opened = text.LastIndexOf(start, Math.Min(text.Length - 1, from + start.Length - 1), StringComparison.Ordinal);
        if (opened < 0)
        {
            return null;
        }
        int ended = text.IndexOf(end, opened + start.Length, StringComparison.Ordinal);
        if (ended < 0 || ended + end.Length <= from)
        {
            return null;
        }
        int closed = text.IndexOf(end, Math.Max(opened + start.Length, to - end.Length), StringComparison.Ordinal);
        return closed < 0 || closed + end.Length < to ? null : TextRange.FromBounds(opened, closed + end.Length);
    }

    /// <summary>What Copy puts on the clipboard: the selections' text, or with nothing selected the
    /// whole lines under the carets, each with the lines <paramref name="folded"/> hides behind it
    /// (marked, so Paste puts them back as lines).</summary>
    public static (string Text, bool WholeLines) Copy(TextSnapshot text, SelectionSet selections, string eol, IReadOnlyList<(int First, int Last)>? folded = null)
    {
        if (selections.Items.All(s => s.IsEmpty))
        {
            IEnumerable<string> lines = selections.Items
                .Select(s => ShownLine(text.GetLineFromOffset(s.Caret), folded))
                .Distinct()
                .Select(l => text.GetText(text.GetLineStart(l.First), text.GetLine(l.Last).End - text.GetLineStart(l.First)) + eol);
            return (string.Concat(lines), true);
        }
        return (string.Join(eol, selections.Items.Where(s => !s.IsEmpty).Select(s => text.GetText(s.Start, s.Length))), false);
    }

    /// <summary>Cut: the selections' text, or with nothing selected the carets' whole lines, as <see cref="Copy"/> takes them.</summary>
    public static EditPlan Cut(TextSnapshot text, SelectionSet selections, IReadOnlyList<(int First, int Last)>? folded = null)
    {
        if (selections.Items.All(s => s.IsEmpty))
        {
            return DeleteLines(text, selections, folded);
        }
        List<Replacement> replacements = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            if (!s.IsEmpty)
            {
                replacements.Add(Removal(s.Start, s.End, i));
            }
        }
        return Build(replacements, selections, EditKind.Other);
    }

    /// <summary>Paste: whole lines from a line copy go in above each caret's line (above the line a fold hides it behind,
    /// <paramref name="folded"/>), one to each caret's line where there are as many as those lines; text with one line per
    /// caret is dealt out one line each; anything else goes in at every caret. Given the document's <paramref name="indent"/>,
    /// a block's lines are indented with it, a level of the block's own for each of its.</summary>
    public static EditPlan Paste(TextSnapshot text, SelectionSet selections, string clipboard, bool wholeLines, string eol, IndentOptions? indent = null,
        IReadOnlyList<(int First, int Last)>? folded = null)
    {
        // A lone '\r' (classic Mac text) breaks a line on the clipboard, though in the editor's text only '\n' does.
        string normalized = LineEndings.In(clipboard.Contains('\r', StringComparison.Ordinal) ? clipboard.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n') : clipboard, eol);
        string[] parts = normalized.Split(eol);
        if (selections.HasMultiple && parts.Length == selections.Count && !(wholeLines && selections.Items.All(s => s.IsEmpty)))
        {
            List<Replacement> dealt = [];
            for (int i = 0; i < selections.Count; i++)
            {
                Selection s = selections.Items[i];
                dealt.Add(new Replacement(s.Start, s.End, parts[i], parts[i].Length, parts[i].Length, i));
            }
            return Build(dealt, selections, EditKind.Other);
        }
        if (indent is { } to)
        {
            // The first line's indentation is the block's own only where it starts a line's.
            bool firstLine = wholeLines || selections.Items.All(s => TextNavigation.IndentEnd(text, text.GetLine(text.GetLineFromOffset(s.Start))) >= s.Start);
            normalized = Indentation.Reindent(normalized, Indentation.Of(normalized, to, firstLine), to, firstLine);
        }
        if (wholeLines && selections.Items.All(s => s.IsEmpty))
        {
            List<int> starts = [.. selections.Items.Select(s => text.GetLineStart(ShownLine(text.GetLineFromOffset(s.Caret), folded).First)).Distinct()];
            // A copy of those carets' lines, one each, gives each caret's line its own back.
            string[] lines = normalized.Split(eol);
            bool dealt = starts.Count > 1 && lines.Length == starts.Count + 1 && lines[^1].Length == 0;
            List<TextEdit> edits = [.. starts.Select((start, i) => new TextEdit(start, 0, dealt ? lines[i] + eol : normalized))];
            return Mapped(edits, selections, EditKind.Other);
        }
        return Insert(text, selections, normalized, EditKind.Other);
    }

    /// <summary>What a save does to the text first, as .editorconfig asks: the spaces and tabs ending each line go, but
    /// on a line with a caret (so a space just typed stays); the text ends with a line break where
    /// <paramref name="finalNewline"/> is true, and with none where it is false, every line break ending it gone with the
    /// lines left empty by them; every break is <paramref name="convertTo"/>. Null when there is nothing to do.</summary>
    public static EditPlan? Saving(string text, SelectionSet selections, bool trimTrailing, bool? finalNewline, string? convertTo, string eol)
    {
        List<TextEdit> edits = [];
        int[] carets = [.. selections.Items.Select(s => s.Caret).Order()];
        int body = finalNewline == false ? Unbroken(text, carets, trimTrailing) : text.Length;
        int next = 0;
        int start = 0;
        while (trimTrailing || convertTo is not null)
        {
            int feed = start < body ? text.IndexOf('\n', start, body - start) : -1;
            int end = feed < 0 ? body : feed > start && text[feed - 1] == '\r' ? feed - 1 : feed;
            while (next < carets.Length && carets[next] < start)
            {
                next++;
            }
            int trimmed = end;
            while (trimTrailing && trimmed > start && text[trimmed - 1] is ' ' or '\t')
            {
                trimmed--;
            }
            if (trimmed < end && !(next < carets.Length && carets[next] <= end))
            {
                edits.Add(new TextEdit(trimmed, end - trimmed, string.Empty));
            }
            if (feed < 0)
            {
                break;
            }
            if (convertTo is not null && (end < feed ? "\r\n" : "\n") != convertTo)
            {
                edits.Add(end < feed ? new TextEdit(end, 1, string.Empty) : new TextEdit(feed, 0, "\r"));
            }
            start = feed + 1;
        }
        if (finalNewline == true && text.Length > 0 && text[^1] != '\n')
        {
            edits.Add(new TextEdit(text.Length, 0, convertTo ?? eol));
        }
        else if (body < text.Length)
        {
            edits.Add(new TextEdit(body, text.Length - body, string.Empty));
        }
        return edits.Count == 0 ? null : new EditPlan(edits, MapThrough(selections, edits), EditKind.Other);
    }

    /// <summary>Where the text ends once the line breaks ending it go, each with the line it ends where that line is empty,
    /// or holds only spaces and tabs the save trims (<paramref name="trimTrailing"/>, no caret on it).</summary>
    private static int Unbroken(string text, int[] carets, bool trimTrailing)
    {
        int body = text.Length;
        while (body > 0)
        {
            int lineStart = TextNavigation.LineStart(text, body);
            bool blank = lineStart == body || trimTrailing && text.AsSpan(lineStart, body - lineStart).TrimStart(" \t").IsEmpty
                && !carets.Any(c => c >= lineStart && c <= body);
            if (!blank || lineStart == 0)
            {
                break;
            }
            body = lineStart - 1 > 0 && text[lineStart - 2] == '\r' ? lineStart - 2 : lineStart - 1;
        }
        return body;
    }

    /// <summary>Join Lines: a caret joins its line with the next, a selection the lines it covers.
    /// Each run of joined lines is worked out once: its blank lines go, and every other line meets the
    /// text before it with one space. A caret lands where the next line's text begins on the joined
    /// line (its end if none has text); a selection keeps covering what it did.</summary>
    public static EditPlan? JoinLines(TextSnapshot text, SelectionSet selections)
    {
        SortedSet<int> joins = [];
        foreach (Selection s in selections.Items)
        {
            (int first, int last) = CoveredLines(text, s);
            // A caret joins its line with the next; a selection within one line joins nothing.
            last = s.IsEmpty ? first + 1 : last;
            for (int line = first; line < last && line < text.LineCount - 1; line++)
            {
                joins.Add(line);
            }
        }
        if (joins.Count == 0)
        {
            return null;
        }
        List<TextEdit> edits = [];
        Dictionary<int, int> landings = [];
        foreach ((int first, int last) in Runs(joins))
        {
            JoinRun(text, first, last + 1, edits, landings);
        }
        return new EditPlan(edits, selections.With(s =>
        {
            if (!s.IsEmpty)
            {
                return new Selection(Map(edits, s.Start, false), Map(edits, s.End, true));
            }
            int line = text.GetLineFromOffset(s.Caret);
            return Selection.At(Map(edits, landings.TryGetValue(line, out int landing) ? landing : s.Caret, true));
        }), EditKind.Other);
    }

    public static EditPlan? ToggleCase(TextSnapshot text, SelectionSet selections)
    {
        List<Selection> selected = selections.Items.Where(s => !s.IsEmpty).ToList();
        if (selected.Count == 0)
        {
            return null;
        }
        bool anyLower = selected.Any(s => text.GetText(s.Start, s.Length).Any(char.IsLower));
        List<TextEdit> edits = selected
            .Select(s =>
            {
                string part = text.GetText(s.Start, s.Length);
                return new TextEdit(s.Start, s.Length, anyLower ? part.ToUpperInvariant() : part.ToLowerInvariant());
            })
            .ToList();
        return new EditPlan(edits, selections, EditKind.Other);
    }

    /// <summary>Split Line: Enter's line break at each caret (<see cref="NewLine"/>), each caret left before it, where it stood.</summary>
    public static EditPlan SplitLine(TextSnapshot text, SelectionSet selections, string eol, IndentOptions indent, MarkupKind markup = MarkupKind.None)
    {
        EditPlan plan = NewLine(text, selections, eol, indent, markup);
        return plan with { Selections = selections.With(s => Selection.At(Map(plan.Edits, s.Start, false))), Split = [] };
    }

    /// <summary>Delete to Line Start: what each caret has before it on its line, the line break before it at a line's start;
    /// a selection alone where one is chosen. A line is taken with the lines <paramref name="folded"/> hides behind it.</summary>
    public static EditPlan? DeleteToLineStart(TextSnapshot text, SelectionSet selections, IReadOnlyList<(int First, int Last)>? folded = null) =>
        DeleteAlongLine(text, selections, toEnd: false, folded);

    /// <summary>Delete to Line End: what each caret has after it on its line, the line break after it at a line's end; a
    /// selection alone where one is chosen. A line is taken with the lines <paramref name="folded"/> hides behind it.</summary>
    public static EditPlan? DeleteToLineEnd(TextSnapshot text, SelectionSet selections, IReadOnlyList<(int First, int Last)>? folded = null) =>
        DeleteAlongLine(text, selections, toEnd: true, folded);

    private static EditPlan? DeleteAlongLine(TextSnapshot text, SelectionSet selections, bool toEnd, IReadOnlyList<(int First, int Last)>? folded)
    {
        List<Replacement> replacements = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            if (!s.IsEmpty)
            {
                replacements.Add(Removal(s.Start, s.End, i));
                continue;
            }
            (int first, int last) = ShownLine(text.GetLineFromOffset(s.Caret), folded);
            LineSpan top = text.GetLine(first);
            LineSpan bottom = text.GetLine(last);
            int to = toEnd ? (s.Caret < bottom.End ? bottom.End : bottom.EndIncludingBreak)
                : s.Caret > top.Start ? top.Start : first > 0 ? text.GetLine(first - 1).End : s.Caret;
            if (to != s.Caret)
            {
                replacements.Add(Removal(Math.Min(to, s.Caret), Math.Max(to, s.Caret), i));
            }
        }
        return replacements.Count == 0 ? null : Build(Union(replacements), selections, toEnd ? EditKind.DeleteForward : EditKind.DeleteBackward);
    }

    /// <summary>Transpose: the characters either side of each caret change places and the caret steps past both; at a line's
    /// end, the two before it, the caret staying; nothing at a line's start, in a line of one character or at a selection.</summary>
    public static EditPlan? Transpose(TextSnapshot text, SelectionSet selections)
    {
        List<Replacement> replacements = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            LineSpan line = text.GetLine(text.GetLineFromOffset(s.Caret));
            if (!s.IsEmpty || s.Caret == line.Start)
            {
                continue;
            }
            int middle = s.Caret < line.End ? s.Caret : TextNavigation.PreviousGrapheme(text, s.Caret);
            int start = TextNavigation.PreviousGrapheme(text, middle);
            int end = middle < line.End ? TextNavigation.NextGrapheme(text, middle) : middle;
            if (start < line.Start || end <= middle)
            {
                continue;
            }
            string swapped = text.GetText(middle, end - middle) + text.GetText(start, middle - start);
            replacements.Add(new Replacement(start, end, swapped, swapped.Length, swapped.Length, i));
        }
        return replacements.Count == 0 ? null : Build(replacements, selections, EditKind.Other);
    }

    /// <summary>What is typed in overwrite mode: at each caret it takes the place of as many characters after it on its line
    /// as it holds, a selection's place where one is chosen, and nothing pairs or closes.</summary>
    public static EditPlan Overtype(TextSnapshot text, SelectionSet selections, string typed)
    {
        int count = new System.Globalization.StringInfo(typed).LengthInTextElements;
        List<Replacement> replacements = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            int end = s.End;
            if (s.IsEmpty)
            {
                int lineEnd = text.GetLine(text.GetLineFromOffset(s.Caret)).End;
                int limit = i + 1 < selections.Count ? Math.Min(lineEnd, selections.Items[i + 1].Start) : lineEnd;
                for (int taken = 0; taken < count && end < limit; taken++)
                {
                    end = TextNavigation.NextGrapheme(text, end);
                }
            }
            replacements.Add(new Replacement(s.Start, end, typed, typed.Length, typed.Length, i));
        }
        return Build(replacements, selections, EditKind.Typing);
    }

    /// <summary>Two runs of whole lines change places (<paramref name="moving"/> past <paramref name="beside"/>, one right
    /// above or below the other, any lines between them staying between), each carrying the carets in it; Move Statement's
    /// edit. The text moved goes with what keeps offsets in it (a fold).</summary>
    public static EditPlan SwapLines(TextSnapshot text, SelectionSet selections, (int First, int Last) moving, (int First, int Last) beside)
    {
        ((int First, int Last) upper, (int First, int Last) lower) = moving.First < beside.First ? (moving, beside) : (beside, moving);
        int upperStart = text.GetLine(upper.First).Start;
        int upperEnd = text.GetLine(upper.Last).End;
        int lowerStart = text.GetLine(lower.First).Start;
        int lowerEnd = text.GetLine(lower.Last).End;
        string above = text.GetText(upperStart, upperEnd - upperStart);
        string between = text.GetText(upperEnd, lowerStart - upperEnd);
        string below = text.GetText(lowerStart, lowerEnd - lowerStart);
        int aboveTo = upperStart + below.Length + between.Length;
        int Moved(int offset) =>
            offset >= upperStart && offset <= upperEnd ? offset - upperStart + aboveTo
            : offset >= lowerStart && offset <= lowerEnd ? offset - lowerStart + upperStart
            : offset > upperEnd && offset < lowerStart ? offset - upperEnd + upperStart + below.Length
            : offset;
        TextEdit edit = new(upperStart, lowerEnd - upperStart, below + between + above);
        return new EditPlan([edit], selections.With(s => new Selection(Moved(s.Anchor), Moved(s.Caret), s.PreferredX)), EditKind.Other)
        {
            Moved = [new TextMove(upperStart, above.Length, aboveTo), new TextMove(lowerStart, below.Length, upperStart)],
        };
    }

    /// <summary>Move Statement's edit into or out of a block: whole lines (<paramref name="moving"/>) taken out and put back
    /// before another line outside them (<paramref name="before"/>), each moved in or out by the first's indentation becoming
    /// <paramref name="indent"/>, one beginning inside a string (<paramref name="strings"/>) or indented less than the first left
    /// as it is; the carets in them going with them, where they stood in their code.</summary>
    public static EditPlan MoveLines(TextSnapshot text, SelectionSet selections, (int First, int Last) moving, int before, string indent, IReadOnlySet<int> strings)
    {
        LineSpan top = text.GetLine(moving.First);
        LineSpan bottom = text.GetLine(moving.Last);
        string from = text.GetText(top.Start, TextNavigation.IndentEnd(text, top) - top.Start);
        string lineBreak = bottom.BreakLength > 0 ? text.GetText(bottom.End, bottom.BreakLength) : "\n";
        int insertAt = before < text.LineCount ? text.GetLine(before).Start : text.Length;
        int removedLength = bottom.EndIncludingBreak - top.Start;
        bool down = insertAt > top.Start;
        int landsAt = down ? insertAt - removedLength : insertAt;
        System.Text.StringBuilder written = new();
        List<(int Start, bool Moved)> lines = [];
        for (int number = moving.First; number <= moving.Last; number++)
        {
            (LineSpan line, string content, bool moved) = Reindenting(text, number, strings, from);
            lines.Add((written.Length, moved));
            written.Append(moved ? indent + content[from.Length..] : content);
            written.Append(number < moving.Last ? text.GetText(line.End, line.BreakLength) : lineBreak);
        }
        int Moved(int offset)
        {
            if (offset >= top.Start && offset <= bottom.End)
            {
                int number = text.GetLineFromOffset(offset);
                int column = offset - text.GetLine(number).Start;
                (int start, bool moved) = lines[number - moving.First];
                int now = !moved ? column : column >= from.Length ? indent.Length + column - from.Length : Math.Min(column, indent.Length);
                return landsAt + start + now;
            }
            if (down)
            {
                return offset < top.Start ? offset : offset < insertAt ? offset - removedLength : offset - removedLength + written.Length;
            }
            return offset < insertAt ? offset : offset < top.Start ? offset + written.Length : offset - removedLength + written.Length;
        }
        TextEdit taken = new(top.Start, removedLength, string.Empty);
        TextEdit put = new(insertAt, 0, written.ToString());
        return new EditPlan(down ? [taken, put] : [put, taken], selections.With(s => new Selection(Moved(s.Anchor), Moved(s.Caret), s.PreferredX)), EditKind.Other);
    }

    /// <summary>Unwrap's edit: a statement's lines (<paramref name="whole"/>) replaced by the lines it holds
    /// (<paramref name="kept"/>; none takes it out whole), each moved out as far as the statement's first line by what the
    /// first of them stood further in, one beginning inside a string (<paramref name="strings"/>) or indented less than that
    /// left as it is; the caret kept on its code, else at the start of what took the statement's place.</summary>
    public static EditPlan Unwrapped(TextSnapshot text, SelectionSet selections, (int First, int Last) whole, (int First, int Last)? kept, IReadOnlySet<int> strings)
    {
        LineSpan top = text.GetLine(whole.First);
        LineSpan bottom = text.GetLine(whole.Last);
        if (kept is not { } inside)
        {
            int from = bottom.BreakLength == 0 && whole.First > 0 ? text.GetLine(whole.First - 1).End : top.Start;
            return new EditPlan([new TextEdit(from, bottom.EndIncludingBreak - from, string.Empty)], SelectionSet.Single(from), EditKind.Other);
        }
        string outer = text.GetText(top.Start, TextNavigation.IndentEnd(text, top) - top.Start);
        LineSpan first = text.GetLine(inside.First);
        string inner = text.GetText(first.Start, TextNavigation.IndentEnd(text, first) - first.Start);
        int caret = selections.Primary.Caret;
        int? caretAt = null;
        System.Text.StringBuilder written = new();
        for (int number = inside.First; number <= inside.Last; number++)
        {
            (LineSpan line, string content, bool moved) = Reindenting(text, number, strings, inner);
            if (caret >= line.Start && caret <= line.End)
            {
                caretAt = written.Length + (moved ? outer.Length + Math.Max(0, caret - line.Start - inner.Length) : caret - line.Start);
            }
            written.Append(moved ? outer + content[inner.Length..] : content);
            if (number < inside.Last)
            {
                written.Append(text.GetText(line.End, line.BreakLength));
            }
        }
        TextEdit edit = new(top.Start, bottom.End - top.Start, written.ToString());
        return new EditPlan([edit], SelectionSet.Single(top.Start + (caretAt ?? outer.Length)), EditKind.Other);
    }

    /// <summary>A line of lines moved to another indentation, its text, and whether its indentation moves: it has text, no
    /// string runs on into it, and it starts with the indentation <paramref name="from"/>.</summary>
    private static (LineSpan Line, string Content, bool Moves) Reindenting(TextSnapshot text, int number, IReadOnlySet<int> strings, string from)
    {
        LineSpan line = text.GetLine(number);
        string content = text.GetText(line.Start, line.End - line.Start);
        return (line, content, content.Length > 0 && !strings.Contains(number) && content.StartsWith(from, StringComparison.Ordinal));
    }

    /// <summary>Ctrl+K on macOS: removes from each caret to the end of its line, or the line break if the caret is already
    /// there, a line taken with the lines <paramref name="folded"/> hides behind it. Also returns the removed text, for
    /// the clipboard.</summary>
    public static (EditPlan? Plan, string Removed) CutToLineEnd(TextSnapshot text, SelectionSet selections, IReadOnlyList<(int First, int Last)>? folded = null)
    {
        List<Replacement> replacements = [];
        List<string> removed = [];
        for (int i = 0; i < selections.Count; i++)
        {
            Selection s = selections.Items[i];
            LineSpan line = text.GetLine(ShownLine(text.GetLineFromOffset(s.Caret), folded).Last);
            int end = s.Caret < line.End ? line.End : line.EndIncludingBreak;
            if (end > s.Caret)
            {
                replacements.Add(Removal(s.Caret, end, i));
                removed.Add(text.GetText(s.Caret, end - s.Caret));
            }
        }
        if (replacements.Count == 0)
        {
            return (null, string.Empty);
        }
        return (Build(Union(replacements), selections, EditKind.Other), string.Concat(removed));
    }

    /// <summary>A range carried through edits (sorted, in the old text's coordinates): its ends move
    /// with the text around them, so a marked word stays marked as the line it is on is edited.</summary>
    public static TextRange MapRange(TextRange range, IReadOnlyList<TextEdit> edits)
    {
        int start = Map(edits, range.Start, false);
        int end = Math.Max(start, Map(edits, range.End, range.Length > 0));
        return TextRange.FromBounds(start, end);
    }

    /// <summary>An offset carried through edits (sorted, in the old text's coordinates); text inserted
    /// exactly at it goes before it when <paramref name="afterInsertions"/>, after it otherwise.</summary>
    public static int MapOffset(int offset, IReadOnlyList<TextEdit> edits, bool afterInsertions) => Map(edits, offset, afterInsertions);

    /// <summary>A line (from zero) carried through edits from one text to the other, as a breakpoint is: with its first
    /// character, which text inserted before it or at its very start pushes along, so a line broken at its start goes
    /// down with its code; a line removed lands where the removal did.</summary>
    public static int MapLine(TextSnapshot before, IReadOnlyList<TextEdit> edits, TextSnapshot after, int line)
    {
        int start = before.GetLineStart(Math.Min(line, before.LineCount - 1));
        return after.GetLineFromOffset(Math.Min(Map(edits, start, afterInsertions: true), after.Length));
    }

    /// <summary>Carries carets through edits someone else made (sorted, non-overlapping, in the old
    /// text's coordinates): a caret inside a replaced range lands at its start.</summary>
    public static SelectionSet MapThrough(SelectionSet selections, IReadOnlyList<TextEdit> edits) =>
        selections.With(s => new Selection(Map(edits, s.Anchor, false), Map(edits, s.Caret, false), s.PreferredX));

    /// <summary>The lines each selection covers; a selection ending at a line's very start does not
    /// count that line.</summary>
    public static SortedSet<int> TouchedLines(TextSnapshot text, SelectionSet selections)
    {
        SortedSet<int> lines = [];
        foreach (Selection s in selections.Items)
        {
            (int first, int last) = CoveredLines(text, s);
            for (int line = first; line <= last; line++)
            {
                lines.Add(line);
            }
        }
        return lines;
    }

    /// <summary>The first and last line a selection covers; a selection ending at a line's very start does
    /// not count that line.</summary>
    private static (int First, int Last) CoveredLines(TextSnapshot text, Selection s)
    {
        int first = text.GetLineFromOffset(s.Start);
        int last = text.GetLineFromOffset(s.End);
        return last > first && s.End == text.GetLineStart(last) ? (first, last - 1) : (first, last);
    }

    /// <summary>The touched lines as runs of consecutive lines, each widened to whole lines as shown: with the lines
    /// <paramref name="folded"/> hides behind its first and last.</summary>
    private static List<(int First, int Last)> Blocks(TextSnapshot text, SelectionSet selections, IReadOnlyList<(int First, int Last)>? folded = null)
    {
        List<(int First, int Last)> runs = TouchedRuns(text, selections);
        if (folded is null || folded.Count == 0)
        {
            return runs;
        }
        List<(int First, int Last)> shown = [];
        foreach ((int first, int last) in runs)
        {
            Join(shown, ShownLine(first, folded).First, ShownLine(last, folded).Last);
        }
        return shown;
    }

    /// <summary>Every line of <see cref="Blocks"/>, in order.</summary>
    private static IEnumerable<int> BlockLines(TextSnapshot text, SelectionSet selections, IReadOnlyList<(int First, int Last)>? folded) =>
        Blocks(text, selections, folded).SelectMany(b => Enumerable.Range(b.First, b.Last - b.First + 1));

    /// <summary>A line as it shows: from the line a fold hides it behind (or itself) through the lines folded behind that,
    /// which every line command (the editor's and Vim mode's) takes as one line. <paramref name="folded"/> is the hidden
    /// lines' ranges in order, never touching, each shown on the line before it.</summary>
    public static (int First, int Last) ShownLine(int line, IReadOnlyList<(int First, int Last)>? folded)
    {
        if (folded is null)
        {
            return (line, line);
        }
        // The last range starting at most a line below: the one this line shows, or hides in, if any.
        int low = Sorted.FirstAfter(folded, static f => f.First, line + 1);
        return low > 0 && line <= folded[low - 1].Last ? (Math.Min(line, folded[low - 1].First - 1), folded[low - 1].Last) : (line, line);
    }

    /// <summary>A run of lines added to runs in order, joined to the last where it overlaps or follows it at once.</summary>
    public static void Join(List<(int First, int Last)> runs, int first, int last)
    {
        if (runs.Count > 0 && first <= runs[^1].Last + 1)
        {
            runs[^1] = (runs[^1].First, Math.Max(runs[^1].Last, last));
        }
        else
        {
            runs.Add((first, last));
        }
    }

    /// <summary>The lines selections touch as runs of consecutive lines.</summary>
    public static List<(int First, int Last)> TouchedRuns(TextSnapshot text, SelectionSet selections) => Runs(TouchedLines(text, selections));

    /// <summary>Sorted line numbers as runs of consecutive lines.</summary>
    private static List<(int First, int Last)> Runs(IEnumerable<int> lines)
    {
        List<(int First, int Last)> runs = [];
        foreach (int line in lines)
        {
            if (runs.Count > 0 && runs[^1].Last == line - 1)
            {
                runs[^1] = (runs[^1].First, line);
            }
            else
            {
                runs.Add((line, line));
            }
        }
        return runs;
    }

    /// <summary>Lines <paramref name="first"/> to <paramref name="last"/> made one in edits that never overlap: blank
    /// lines go whole, the first line with text keeps its indentation and the last its trailing spaces. Each line but
    /// the last gets its landing: where the text after it begins, or the run's end if none has text.</summary>
    private static void JoinRun(TextSnapshot text, int first, int last, List<TextEdit> edits, Dictionary<int, int> landings)
    {
        int[] textStarts = new int[last - first + 1];
        int textEnd = -1;
        for (int line = first; line <= last; line++)
        {
            LineSpan span = text.GetLine(line);
            string content = text.GetText(span.Start, span.Length);
            int indent = TextNavigation.IndentLength(content);
            bool blank = indent == content.Length;
            textStarts[line - first] = blank ? -1 : span.Start + indent;
            if (blank)
            {
                continue;
            }
            if (textEnd >= 0)
            {
                edits.Add(new TextEdit(textEnd, span.Start + indent - textEnd, " "));
            }
            else if (line > first)
            {
                int start = text.GetLine(first).Start;
                edits.Add(new TextEdit(start, span.Start - start, string.Empty));
            }
            textEnd = span.Start + content.TrimEnd(' ', '\t').Length;
        }
        int end = text.GetLine(last).End;
        if (textStarts[^1] < 0)
        {
            int from = textEnd >= 0 ? textEnd : text.GetLine(first).Start;
            edits.Add(new TextEdit(from, end - from, string.Empty));
        }
        int following = end;
        for (int line = last; line > first; line--)
        {
            following = textStarts[line - first] >= 0 ? textStarts[line - first] : following;
            landings[line - 1] = following;
        }
    }

    /// <summary>Removes whole lines with their breaks; the last line has none, so it takes the break
    /// before it instead.</summary>
    private static TextEdit LineBlockRemoval(TextSnapshot text, int first, int last)
    {
        LineSpan top = text.GetLine(first);
        LineSpan bottom = text.GetLine(last);
        if (bottom.BreakLength == 0 && first > 0)
        {
            int start = text.GetLine(first - 1).End;
            return new TextEdit(start, bottom.End - start, string.Empty);
        }
        return new TextEdit(top.Start, bottom.EndIncludingBreak - top.Start, string.Empty);
    }

    /// <summary>One caret's replacement: where its anchor and caret land inside the new text, and
    /// which caret (its index in the set) it belongs to.</summary>
    private readonly record struct Replacement(int Start, int End, string Text, int AnchorInText, int CaretInText, int Owner);

    private static Replacement Removal(int start, int end, int owner) => new(start, end, string.Empty, 0, 0, owner);

    /// <summary>Merges overlapping removals (two carets whose deletions meet) into one; the caret
    /// that loses its own lands in the same place and merges with the other.</summary>
    private static List<Replacement> Union(List<Replacement> replacements)
    {
        List<Replacement> merged = [];
        foreach (Replacement r in replacements.OrderBy(r => r.Start))
        {
            if (merged.Count > 0 && r.Start < merged[^1].End)
            {
                Replacement last = merged[^1];
                merged[^1] = last with { End = Math.Max(last.End, r.End), Text = last.Text + r.Text };
            }
            else
            {
                merged.Add(r);
            }
        }
        return merged;
    }

    /// <summary>Applies the replacements, each caret landing where its own replacement says; a caret
    /// with none of its own is carried through the edits unchanged.</summary>
    private static EditPlan Build(List<Replacement> replacements, SelectionSet selections, EditKind kind)
    {
        List<Replacement> sorted = replacements.OrderBy(r => r.Start).ToList();
        List<TextEdit> edits = sorted.Select(r => new TextEdit(r.Start, r.End - r.Start, r.Text)).ToList();
        Selection[] placed = new Selection[selections.Count];
        bool[] done = new bool[selections.Count];
        int shift = 0;
        foreach (Replacement r in sorted)
        {
            int start = r.Start + shift;
            placed[r.Owner] = new Selection(start + r.AnchorInText, start + r.CaretInText);
            done[r.Owner] = true;
            shift += r.Text.Length - (r.End - r.Start);
        }
        for (int i = 0; i < placed.Length; i++)
        {
            if (!done[i])
            {
                Selection s = selections.Items[i];
                placed[i] = new Selection(Map(edits, s.Anchor, false), Map(edits, s.Caret, false), s.PreferredX);
            }
        }
        return new EditPlan(edits, SelectionSet.Create(placed, selections.PrimaryIndex), kind);
    }

    /// <summary>Edits that are not one per caret (whole-line work): carets and selections are carried
    /// through them. A caret moves past text inserted at it; a selection's start stays before such
    /// text and its end moves past, so a selection grows to cover what was added at its edges.</summary>
    private static EditPlan Mapped(List<TextEdit> edits, SelectionSet selections, EditKind kind)
    {
        List<TextEdit> sorted = edits.OrderBy(e => e.Start).ToList();
        return new EditPlan(sorted, selections.With(s => Carried(sorted, s)), kind);
    }

    /// <summary>A caret or selection carried through whole-line edits, as <see cref="Mapped"/> carries it.</summary>
    private static Selection Carried(List<TextEdit> sorted, Selection s)
    {
        if (s.IsEmpty)
        {
            return Selection.At(Map(sorted, s.Caret, true));
        }
        int start = Map(sorted, s.Start, false);
        int end = Map(sorted, s.End, true);
        return s.Caret >= s.Anchor ? new Selection(start, end) : new Selection(end, start);
    }

    /// <summary>An offset in the text after <paramref name="edits"/> (sorted, in the old text's
    /// coordinates). Inside a replaced range it lands at the range's start, or its end if
    /// <paramref name="afterInsertions"/>; at an insertion point it stays before the inserted text
    /// unless <paramref name="afterInsertions"/>.</summary>
    private static int Map(IReadOnlyList<TextEdit> edits, int offset, bool afterInsertions)
    {
        if (edits is SortedEdits sorted)
        {
            return sorted.Map(offset, afterInsertions);
        }
        int shift = 0;
        // By index: an enumerator of the list would be made for every offset carried, every fold and marker every key.
        for (int i = 0; i < edits.Count; i++)
        {
            TextEdit e = edits[i];
            bool before = e.End < offset || (e.End == offset && (e.Length > 0 || afterInsertions));
            if (before)
            {
                shift += e.Text.Length - e.Length;
                continue;
            }
            if (e.Start < offset && offset < e.End)
            {
                return e.Start + shift + (afterInsertions ? e.Text.Length : 0);
            }
            break;
        }
        return offset + shift;
    }
}
