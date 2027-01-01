using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace.WinForms;

namespace Passenger.Languages.WinForms;

/// <summary>A design's change (<see cref="DesignerChange"/>) written into the designer file it was read from, touching nothing
/// else: each statement made on a line of its own after (or before) the one it is placed by, indented as that one is, a new
/// component's section under its comment as the designer writes it; a statement taken out with its line, its section's
/// comment with it once nothing of that section is left; one written again in place; a field declared after (or before) the
/// field it is placed by, or, in a class declaring no component's, past its <c>#endregion</c> after a blank line (else before its
/// closing brace). Lines break as the file breaks them.</summary>
public static class DesignerWriter
{
    /// <summary>The edits that write the changes into the text the source was read from; none where a change names a
    /// statement or field the source does not have.</summary>
    public static IReadOnlyList<TextEdit> Edits(string text, DesignerSource source, IReadOnlyList<DesignerChange> changes)
    {
        DesignerLayout layout = source.Layout;
        string eol = Eol(text, layout.BodyStart);
        List<(int Start, int End, string Text)> made = [];
        HashSet<int> removed = [.. changes.Where(c => c.Kind == DesignerChangeKinds.Remove).Select(c => c.At)];
        if (changes.Any(c => c.Kind is DesignerChangeKinds.Remove or DesignerChangeKinds.Replace && (c.At < 0 || c.At >= layout.Statements.Count)
            || c.Kind == DesignerChangeKinds.Insert && (c.At < -1 || c.At >= layout.Statements.Count)
            || c.Kind is DesignerChangeKinds.Declare or DesignerChangeKinds.Undeclare && (c.At < (c.Kind == DesignerChangeKinds.Declare ? -1 : 0) || c.At >= layout.Fields.Count)))
        {
            return [];
        }
        foreach (DesignerChange change in changes)
        {
            switch (change.Kind)
            {
                case DesignerChangeKinds.Insert:
                    made.Add(Inserted(text, source, change, eol));
                    break;
                case DesignerChangeKinds.Replace:
                    (int start, int end) = layout.Statements[change.At];
                    made.Add((start, end, LinesOfCode.Indented(change.Text ?? string.Empty, TextNavigation.IndentOf(text, start), eol, source.Language)));
                    break;
                case DesignerChangeKinds.Declare:
                    made.Add(Declared(text, source, change, eol));
                    break;
                case DesignerChangeKinds.Undeclare when layout.Fields[change.At].Alone:
                    made.Add(Undeclared(text, layout.Fields[change.At], source.Language.Closing));
                    break;
            }
        }
        made.AddRange(Removed(text, layout, removed, source.Language.Comment));
        return Merged(made);
    }

    /// <summary>InitializeComponent's body written whole as <paramref name="lines"/> (unindented, a statement's later lines at
    /// its first's column), each line at its statements' indentation (else one step past the method's brace), an empty line left empty;
    /// the lines from the one after its opening brace to the one of its closing brace replaced.</summary>
    public static TextEdit Body(string text, DesignerSource source, IReadOnlyList<string> lines)
    {
        DesignerLayout layout = source.Layout;
        string eol = Eol(text, layout.BodyStart);
        string indent = layout.Statements.Count > 0 ? TextNavigation.IndentOf(text, layout.Statements[0].Start) : TextNavigation.IndentOf(text, layout.BodyEnd) + "    ";
        int start = TextNavigation.NextLineStart(text, layout.BodyStart);
        int end = TextNavigation.LineStart(text, layout.BodyEnd);
        string first = lines is [{ Length: > 0 }, ..] ? indent : string.Empty;
        return new TextEdit(start, end - start, lines.Count == 0 ? string.Empty : first + LinesOfCode.Indented(string.Join('\n', lines), indent, eol, source.Language) + eol);
    }

    /// <summary>A component renamed from <paramref name="old"/> to <paramref name="name"/> where no rename of its field reaches:
    /// the string its Name is set to, the name its section's comment says and, in a localizable form, the one its .resx's values
    /// are read by (<see cref="Rekeyed"/>), each where it says the old one.</summary>
    public static IReadOnlyList<TextEdit> Renamed(string text, DesignerSource source, string old, string name)
    {
        List<TextEdit> edits = [];
        FormModel model = source.Model();
        string quoted = $"\"{old}\"";
        for (int i = 0; i < source.Statements.Count; i++)
        {
            DesignerStatement statement = source.Statements[i];
            (int start, int end) = source.Layout.Statements[i];
            if (statement is { Act: DesignerAct.Assign, Member: "Name" } && statement.Target == old && text.LastIndexOf(quoted, end, end - start, StringComparison.Ordinal) is int literal and >= 0)
            {
                edits.Add(new TextEdit(literal + 1, old.Length, name));
            }
            if (Of(i) && (i == 0 || !Of(i - 1)) && Header(text, TextNavigation.LineStart(text, start), source.Language.Comment) is int header)
            {
                int named = TextNavigation.NextLineStart(text, header);
                int mark = text.IndexOf(source.Language.Comment, named, StringComparison.Ordinal) + source.Language.Comment.Length;
                string said = text[mark..TextNavigation.LineEnd(text, named)];
                if (said.Trim() == old)
                {
                    edits.Add(new TextEdit(mark + said.IndexOf(old, StringComparison.Ordinal), old.Length, name));
                }
            }
        }
        return [.. edits.Concat(KeyOf(source, old) is { } key ? Rekeyed(text, source, key, name) : []).OrderBy(e => e.Start)];

        // A localizable form's sections begin with what gives a component its values.
        bool Of(int at) => source.Statements[at].Target == old || FormLocalization.AppliedTo(model, at)?.Component == old;
    }

    /// <summary>The name a localizable form's .resx keeps a component's values under: the one its code applies them by, which a rename may have left
    /// behind, else its own. Null where the code applies none.</summary>
    public static string? KeyOf(DesignerSource source, string component)
    {
        FormModel model = source.Model();
        return !Enumerable.Range(0, model.Statements.Count).Any(i => FormLocalization.AppliedTo(model, i) is not null) ? null
            : FormLocalization.LeftBehind(model).Where(l => l.Name == component).Select(l => l.Old).FirstOrDefault(component);
    }

    /// <summary>The name a localizable form's code reads a component's values of its .resx by, each written anew: ApplyResources' and each value's read by itself (<c>"button1.ToolTip"</c>).</summary>
    public static IReadOnlyList<TextEdit> Rekeyed(string text, DesignerSource source, string old, string name)
    {
        FormModel model = source.Model();
        List<TextEdit> edits = [];
        for (int i = 0; i < source.Statements.Count; i++)
        {
            (int start, int end) = source.Layout.Statements[i];
            string? quoted = FormLocalization.AppliedTo(model, i)?.Key == old ? $"\"{old}\"" : model.ResourcesRead(source.Statements[i]).Any(k => k.StartsWith(old + ".", StringComparison.Ordinal)) ? $"\"{old}." : null;
            for (int at = quoted is null ? -1 : text.IndexOf(quoted, start, end - start, StringComparison.Ordinal); at >= 0; at = text.IndexOf(quoted!, at + 1, end - at - 1, StringComparison.Ordinal))
            {
                edits.Add(new TextEdit(at + 1, old.Length, name));
            }
        }
        return edits;
    }

    /// <summary>An event's handler declared at the end of its class in the form's code file, as the designer writes one: a
    /// blank line before it where a member stands there, its body a line indented to be typed on; none where the file declares
    /// no such class.</summary>
    public static TextEdit? Handler(string text, string fullName, string declaration, DesignerLanguage? language = null)
    {
        language ??= DesignerLanguage.CSharp;
        if (language.ClassEnd(text, fullName) is not ((int brace, string indent)))
        {
            return null;
        }
        string eol = Eol(text, 0);
        int line = TextNavigation.LineStart(text, brace);
        int before = TextNavigation.LineStart(text, Math.Max(0, line - 1));
        bool spaced = line == 0 || Blank(text, before, line) || text[before..line].TrimEnd().EndsWith('{');
        string written = $"{(spaced ? string.Empty : eol)}{indent}{declaration}{eol}{string.Concat(language.Body(Step(text)).Select(l => indent + l + eol))}";
        return Blank(text, line, brace) ? new TextEdit(line, 0, written) : new TextEdit(brace, 0, eol + written + TextNavigation.IndentOf(text, brace));
    }

    /// <summary>One step of a file's indentation, four spaces where it says none.</summary>
    private static string Step(string text) => (Indentation.Detect(text, tabWidth: 4) ?? new IndentOptions(4, false)).Unit;

    /// <summary>The line break the method's lines end with.</summary>
    private static string Eol(string text, int from)
    {
        int end = text.IndexOf('\n', Math.Clamp(from, 0, text.Length));
        return end > 0 && text[end - 1] == '\r' ? "\r\n" : "\n";
    }

    private static (int, int, string) Inserted(string text, DesignerSource source, DesignerChange change, string eol)
    {
        DesignerLayout layout = source.Layout;
        int at;
        string indent;
        if (change.At >= 0)
        {
            (int start, int end) = layout.Statements[change.At];
            at = change.Before ? TextNavigation.LineStart(text, start) : TextNavigation.NextLineStart(text, end);
            indent = TextNavigation.IndentOf(text, start);
        }
        else if (layout.Statements.Count > 0)
        {
            at = TextNavigation.LineStart(text, layout.Statements[0].Start);
            indent = TextNavigation.IndentOf(text, layout.Statements[0].Start);
        }
        else
        {
            at = TextNavigation.NextLineStart(text, layout.BodyStart);
            indent = TextNavigation.IndentOf(text, layout.BodyStart) + "    ";
        }
        string header = change.Header is { } section ? string.Concat(source.Written([]).Code.Header(section).Select(l => indent + l + eol)) : string.Empty;
        return (at, at, header + indent + LinesOfCode.Indented(change.Text ?? string.Empty, indent, eol, source.Language) + eol);
    }

    private static (int, int, string) Declared(string text, DesignerSource source, DesignerChange change, string eol)
    {
        DesignerLayout layout = source.Layout;
        if (change.At >= 0)
        {
            (int start, int end, _, _) = layout.Fields[change.At];
            int at = change.Before ? TextNavigation.LineStart(text, start) : TextNavigation.NextLineStart(text, end);
            return (at, at, TextNavigation.IndentOf(text, start) + change.Text + eol);
        }
        if (text.AsSpan(Math.Min(layout.FieldsEnd, text.Length)).StartsWith(source.Language.Closing))
        {
            int line = TextNavigation.LineStart(text, layout.FieldsEnd);
            return (line, line, TextNavigation.IndentOf(text, layout.FieldsEnd) + "    " + change.Text + eol);
        }
        // Past an #endregion: a blank line, then the field, as the designer writes the first of them.
        return (layout.FieldsEnd, layout.FieldsEnd, eol + eol + TextNavigation.IndentOf(text, layout.FieldsEnd) + change.Text);
    }

    /// <summary>A field's line taken out, with the blank line before it where it stood alone between that and the class's
    /// closing brace.</summary>
    private static (int, int, string) Undeclared(string text, (int Start, int End, bool Alone, int Named) field, string closing)
    {
        int start = TextNavigation.LineStart(text, field.Start);
        int end = TextNavigation.NextLineStart(text, field.End);
        int before = TextNavigation.LineStart(text, Math.Max(0, start - 1));
        if (start > 0 && Blank(text, before, start) && text.AsSpan(end).TrimStart().StartsWith(closing))
        {
            start = before;
        }
        return (start, end, string.Empty);
    }

    /// <summary>The removed statements' lines, a run of them taking its section's comment above it where the section ends with
    /// the run (the next statement heads a section of its own, or none follows).</summary>
    private static IEnumerable<(int, int, string)> Removed(string text, DesignerLayout layout, HashSet<int> removed, string comment)
    {
        foreach (int first in removed.Order())
        {
            if (removed.Contains(first - 1))
            {
                continue;
            }
            int last = first;
            while (removed.Contains(last + 1))
            {
                last++;
            }
            int start = TextNavigation.LineStart(text, layout.Statements[first].Start);
            int end = TextNavigation.NextLineStart(text, layout.Statements[last].End);
            int after = last + 1 < layout.Statements.Count ? TextNavigation.LineStart(text, layout.Statements[last + 1].Start) : TextNavigation.LineStart(text, layout.BodyEnd);
            if (Header(text, start, comment) is int header && (last + 1 >= layout.Statements.Count || Header(text, after, comment) is not null))
            {
                start = header;
            }
            yield return (start, end, string.Empty);
        }
    }

    /// <summary>Where a section's comment starts when it stands just above a line: three comment lines, the middle one a name.</summary>
    private static int? Header(string text, int line, string mark)
    {
        int third = TextNavigation.LineStart(text, Math.Max(0, line - 1));
        int second = TextNavigation.LineStart(text, Math.Max(0, third - 1));
        int first = TextNavigation.LineStart(text, Math.Max(0, second - 1));
        return line > 0 && Comment(text, third, mark) is "" && Comment(text, second, mark) is { Length: > 0 } && Comment(text, first, mark) is "" ? first : null;
    }

    /// <summary>A line's comment, trimmed, where the line is a comment alone; null for any other line.</summary>
    private static string? Comment(string text, int line, string mark)
    {
        string written = text[line..TextNavigation.LineEnd(text, line)].Trim();
        return written.StartsWith(mark, StringComparison.Ordinal) ? written[mark.Length..].Trim() : null;
    }

    private static bool Blank(string text, int start, int end) => string.IsNullOrWhiteSpace(text[start..end]);

    /// <summary>The edits in order, those that touch made one, so no two overlap or meet.</summary>
    private static List<TextEdit> Merged(List<(int Start, int End, string Text)> made)
    {
        List<TextEdit> edits = [];
        (int Start, int End, string Text)? current = null;
        foreach ((int start, int end, string written) in made.OrderBy(m => m.Start).ThenBy(m => m.End))
        {
            if (current is { } open && start <= open.End)
            {
                current = (open.Start, Math.Max(open.End, end), open.Text + written);
                continue;
            }
            if (current is { } done)
            {
                edits.Add(new TextEdit(done.Start, done.End - done.Start, done.Text));
            }
            current = (start, end, written);
        }
        if (current is { } final)
        {
            edits.Add(new TextEdit(final.Start, final.End - final.Start, final.Text));
        }
        return edits;
    }
}
