using System.Globalization;
using System.Text;

namespace Passenger.Win32;

/// <summary>Rich text as programs keep it and hand it on (RTF): read into words with their looks and paragraphs, and written from them. What a rich text box
/// doesn't show, as pictures, tables and a page's head, is passed over.</summary>
internal static class RichText
{
    /// <summary>A text read, with what its characters and paragraphs have, one run after the other.</summary>
    public sealed record Of(string Text, IReadOnlyList<(int Length, Look Has)> Looks, IReadOnlyList<(int Length, Stance Has)> Stances);

    /// <summary>What holds until its group ends.</summary>
    private sealed record State(Look Look, Stance Stance, int Font, bool IsPassedOver, int Stands)
    {
        /// <summary>Whether it is what a field says of itself, and none of the text.</summary>
        public bool IsOfField { get; init; }
    }

    /// <summary>A field being read: where its words begin in the text, how deep its group is, how many paragraphs had ended, and what it says of itself.</summary>
    private sealed record Field(int From, int Depth, int Ended)
    {
        public StringBuilder Says { get; } = new();
    }

    /// <summary>Of the system's old sets of letters, each by its number (a font's \fcharset), the page it is.</summary>
    private static readonly Dictionary<int, int> Pages = new()
    {
        [0] = 1252, [77] = 10000, [128] = 932, [129] = 949, [134] = 936, [136] = 950, [161] = 1253, [162] = 1254, [163] = 1258, [177] = 1255, [178] = 1256, [186] = 1257, [204] = 1251, [222] = 874, [238] = 1250,
    };

    /// <summary>Reads rich text; what says nothing of its look has the one given.</summary>
    public static Of Read(string rich, Look plain, Stance? unsaid = null)
    {
        Reader reader = new(rich, plain, unsaid ?? new Stance());
        return reader.All();
    }

    private sealed class Reader(string rich, Look plain, Stance unsaid)
    {
        private readonly StringBuilder text = new();
        private readonly List<(int Length, Look Has)> looks = [];
        private readonly List<(int Length, Stance Has)> stances = [];
        private readonly Stack<State> groups = new();
        private readonly Stack<Field> fields = new();
        private readonly Dictionary<int, (string Name, int CharSet)> fonts = [];
        private readonly List<uint?> colors = [];
        private readonly List<byte> bytes = [];
        private State now = new(plain, unsaid, 0, false, 1);
        private int page = LetterCalls.Western;
        private int passing;

        /// <summary>How the last paragraph stood as the text's own group ended, which goes for one that is not ended itself.</summary>
        private Stance? ended;
        private int paragraph;
        private int at;

        public Of All()
        {
            while (at < rich.Length)
            {
                char c = rich[at++];
                switch (c)
                {
                    case '{':
                        // Letters given as numbers before it are of the group it is in, and come before one passed over.
                        Written();
                        groups.Push(now);
                        Open();
                        break;
                    case '}':
                        Written();
                        if (fields.TryPeek(out Field? field) && field.Depth == groups.Count)
                        {
                            Close(fields.Pop());
                        }
                        ended = groups.Count == 1 ? now.Stance : ended;
                        now = groups.Count > 0 ? groups.Pop() : now;
                        break;
                    case '\\':
                        Mark();
                        break;
                    case '\r' or '\n' or '\0':
                        break;
                    default:
                        Add(c.ToString());
                        break;
                }
            }
            Written();
            // The last paragraph's end is the text's, which goes by what that paragraph has.
            if (text.Length > 0 && text[^1] == '\n')
            {
                text.Length--;
                looks[^1] = (looks[^1].Length - 1, looks[^1].Has);
                stances[^1] = (stances[^1].Length - 1, stances[^1].Has);
            }
            else
            {
                Ends(ended ?? now.Stance);
            }
            return new Of(text.ToString(), looks, stances);
        }

        /// <summary>A group that is a table of fonts or colors is read as that; one that is none of the text is passed over.</summary>
        private void Open()
        {
            ReadOnlySpan<char> group = rich.AsSpan(at);
            if (group.StartsWith("\\fonttbl"))
            {
                Fonts(Whole());
            }
            else if (group.StartsWith("\\colortbl"))
            {
                Colors(Whole());
            }
            else if (group.StartsWith("\\field") && group.Length > "\\field".Length && !char.IsAsciiLetter(group["\\field".Length]))
            {
                fields.Push(new Field(text.Length, groups.Count, stances.Count));
            }
            else if (fields.Count > 0 && !now.IsPassedOver && (group.StartsWith("\\*\\fldinst") || group.StartsWith("\\fldinst")))
            {
                now = now with { IsOfField = true };
            }
            else
            {
                foreach (string none in new[] { "\\*", "\\stylesheet", "\\info", "\\pict", "\\header", "\\footer", "\\footnote", "\\object", "\\fldinst", "\\pntext", "\\nonshppict" })
                {
                    if (group.StartsWith(none, StringComparison.Ordinal))
                    {
                        // A paragraph's bullet is said in one that is.
                        now = now with { IsPassedOver = true, Stance = none == "\\*" && group.StartsWith("\\*\\pn") ? now.Stance with { HasBullet = true } : now.Stance };
                        if (now.Stance.HasBullet && groups.TryPop(out State? around))
                        {
                            groups.Push(around with { Stance = around.Stance with { HasBullet = true } });
                        }
                    }
                }
            }
        }

        /// <summary>A field is its words alone but for a link: what that says of itself comes before them, hidden, as Windows' box holds it. One whose words are its address, or that
        /// has none, is that address.</summary>
        private void Close(Field field)
        {
            string says = field.Says.ToString().TrimStart(), words = text.ToString(field.From, text.Length - field.From);
            if (now.IsPassedOver || RichLinks.AddressIn(says) is not var (from, to))
            {
                return;
            }
            string address = says[from..to];
            if (address.Length > 0 && (words.Length == 0 || words == address))
            {
                Put(words.Length == 0 ? address : string.Empty);
                return;
            }
            text.Insert(field.From, says);
            (int run, int at) = (0, 0);
            for (; run < looks.Count && at + looks[run].Length <= field.From; run++)
            {
                at += looks[run].Length;
            }
            if (run < looks.Count && at < field.From)
            {
                (int length, Look has) = looks[run];
                looks[run] = (field.From - at, has);
                looks.Insert(++run, (at + length - field.From, has));
            }
            for (int i = run; i < looks.Count; i++)
            {
                looks[i] = (looks[i].Length, looks[i].Has with { Address = address });
            }
            looks.Insert(run, (says.Length, (run < looks.Count ? looks[run].Has : now.Look) with { Address = address, IsHidden = true }));
            if (stances.Count > field.Ended)
            {
                stances[field.Ended] = (stances[field.Ended].Length + says.Length, stances[field.Ended].Has);
                paragraph += says.Length;
            }
        }

        /// <summary>The rest of the group that has begun, its end left to come.</summary>
        private string Whole()
        {
            int from = at, deep = 1;
            for (; at < rich.Length; at++)
            {
                if (rich[at] == '\\')
                {
                    at++;
                }
                else if (rich[at] == '{')
                {
                    deep++;
                }
                else if (rich[at] == '}' && --deep == 0)
                {
                    break;
                }
            }
            return rich[from..Math.Min(at, rich.Length)];
        }

        /// <summary>Each font by its number, its set of letters and its name, which stands beside those and not in a group of its own, as another name does.</summary>
        private void Fonts(string table)
        {
            (int deep, int level, int number, int charSet) = (0, 0, 0, 0);
            StringBuilder name = new();
            for (int i = 0; i < table.Length; i++)
            {
                switch (table[i])
                {
                    case '{':
                        deep++;
                        break;
                    case '}':
                        deep--;
                        break;
                    case '\\' when i + 1 < table.Length && char.IsAsciiLetter(table[i + 1]):
                        int from = i + 1;
                        for (i = from; i < table.Length && char.IsAsciiLetter(table[i]); i++)
                        {
                        }
                        string mark = table[from..i];
                        int digits = i;
                        for (; i < table.Length && (char.IsAsciiDigit(table[i]) || (table[i] == '-' && i == digits)); i++)
                        {
                        }
                        _ = int.TryParse(table.AsSpan(digits, i - digits), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int said);
                        i -= i < table.Length && table[i] == ' ' ? 0 : 1;
                        if (mark == "f")
                        {
                            (number, charSet, level) = (said, 0, deep);
                            name.Clear();
                        }
                        else if (mark == "fcharset")
                        {
                            charSet = said;
                        }
                        else if (mark == "u" && deep == level)
                        {
                            name.Append((char)(ushort)said);
                            i += i + 1 < table.Length && table[i + 1] == '?' ? 1 : 0;
                        }
                        break;
                    case '\\' when i + 1 < table.Length:
                        i++;
                        _ = deep == level && table[i] is '\\' or '{' or '}' ? name.Append(table[i]) : name;
                        break;
                    case ';' when deep == level:
                        if (name.ToString().Trim() is { Length: > 0 } clean)
                        {
                            fonts[number] = (clean, charSet);
                        }
                        name.Clear();
                        break;
                    case '\r' or '\n':
                        break;
                    default:
                        _ = deep == level ? name.Append(table[i]) : name;
                        break;
                }
            }
        }

        private void Colors(string table)
        {
            foreach (string color in table["\\colortbl".Length..].Split(';')[..^1])
            {
                colors.Add(color.Contains("\\red", StringComparison.Ordinal) ? (uint)(NumberAfter(color, "\\red", 0) | (NumberAfter(color, "\\green", 0) << 8) | (NumberAfter(color, "\\blue", 0) << 16)) : null);
            }
        }

        private static int NumberAfter(string text, string mark, int otherwise)
        {
            for (int found = text.IndexOf(mark, StringComparison.Ordinal); found >= 0; found = text.IndexOf(mark, found + 1, StringComparison.Ordinal))
            {
                int from = found + mark.Length, to = from;
                while (to < text.Length && char.IsAsciiDigit(text[to]))
                {
                    to++;
                }
                if (to > from)
                {
                    return int.TryParse(text.AsSpan(from, to - from), CultureInfo.InvariantCulture, out int number) ? number : otherwise;
                }
            }
            return otherwise;
        }

        private void Mark()
        {
            const int Hexadecimal = 16;
            if (at >= rich.Length)
            {
                return;
            }
            if (!char.IsAsciiLetter(rich[at]))
            {
                char sign = rich[at++];
                if (sign == '\'' && at + 2 <= rich.Length && char.IsAsciiHexDigit(rich[at]) && char.IsAsciiHexDigit(rich[at + 1]))
                {
                    byte value = Convert.ToByte(rich.Substring(at, 2), Hexadecimal);
                    at += 2;
                    if (passing > 0)
                    {
                        passing--;
                    }
                    else if (!now.IsPassedOver)
                    {
                        bytes.Add(value);
                    }
                }
                else if (sign is '\r' or '\n')
                {
                    Paragraph();
                }
                else if (sign == '*' && !now.IsOfField)
                {
                    // In the middle of a group the rest of it is passed over, as all of one that begins so is.
                    Written();
                    now = now with { IsPassedOver = true };
                }
                else if (sign is '~' or '_' or '\\' or '{' or '}')
                {
                    Add(sign switch { '~' => "\u00A0", '_' => "\u2011", _ => sign.ToString() });
                }
                return;
            }
            int from = at;
            while (at < rich.Length && char.IsAsciiLetter(rich[at]))
            {
                at++;
            }
            string mark = rich[from..at];
            int digits = at;
            for (; at < rich.Length && (char.IsAsciiDigit(rich[at]) || (rich[at] == '-' && at == digits)); at++)
            {
            }
            int? number = int.TryParse(rich.AsSpan(digits, at - digits), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int said) ? said : null;
            at += at < rich.Length && rich[at] == ' ' ? 1 : 0;
            Written();
            Marked(mark, number);
        }

        private void Marked(string mark, int? number)
        {
            const int HalfPoint = 10;
            bool isOn = number != 0;
            Look look = now.Look;
            Stance stance = now.Stance;
            switch (mark)
            {
                case "par" or "sect" or "row":
                    Paragraph();
                    return;
                case "line":
                    Add("\v");
                    return;
                case "tab" or "cell":
                    Add("\t");
                    return;
                case "u" when number is { } letter:
                    Add(((char)(ushort)letter).ToString());
                    passing = now.IsPassedOver ? 0 : now.Stands;
                    return;
                case "bullet" or "endash" or "emdash" or "lquote" or "rquote" or "ldblquote" or "rdblquote" or "enspace" or "emspace":
                    Add(mark switch { "bullet" => "\u2022", "endash" => "\u2013", "emdash" => "\u2014", "lquote" => "\u2018", "rquote" => "\u2019", "ldblquote" => "\u201C", "rdblquote" => "\u201D", "enspace" => "\u2002", _ => "\u2003" });
                    return;
                case "uc":
                    now = now with { Stands = number ?? 1 };
                    return;
                case "ansicpg":
                    page = number ?? page;
                    return;
                case "deff" or "f":
                    now = now with { Font = number ?? 0, Look = fonts.TryGetValue(number ?? 0, out (string Name, int CharSet) font) ? look with { Font = font.Name } : look };
                    return;
                case "pard":
                    now = now with { Stance = unsaid };
                    return;
                case "plain":
                    // The size a rich text has that says none: 12 points.
                    const int OwnSize = 240;
                    now = now with { Look = plain with { Font = look.Font, Size = OwnSize } };
                    return;
            }
            now = now with
            {
                Look = mark switch
                {
                    "b" => look with { IsBold = isOn }, "i" => look with { IsItalic = isOn }, "ul" => look with { IsUnderlined = isOn }, "ulnone" => look with { IsUnderlined = false }, "v" => look with { IsHidden = isOn }, "strike" => look with { IsStruck = isOn }, "protect" => look with { IsProtected = isOn },
                    "fs" => look with { Size = Math.Max(1, number ?? 24) * HalfPoint }, "cf" => look with { Color = ColorOf(number) }, "highlight" or "cb" or "chcbpat" => look with { Back = ColorOf(number) },
                    // Turned on by any number: what ends it has a mark of its own.
                    "super" => look with { Script = 1 }, "sub" => look with { Script = -1 }, "nosupersub" => look with { Script = 0 },
                    "up" => look with { Raised = (number ?? 6) * HalfPoint }, "dn" => look with { Raised = -(number ?? 6) * HalfPoint }, _ => look,
                },
                Stance = mark switch
                {
                    "ql" => stance with { Side = Stance.Left }, "qr" => stance with { Side = Stance.Right }, "qc" => stance with { Side = Stance.Center }, "qj" => stance with { Side = Stance.Both }, "ri" => stance with { End = number ?? 0 }, "tx" => stance with { Tabs = [.. stance.Tabs, number ?? 0] },
                    // The first line's place is told from the others', a box's the other way round.
                    "li" => stance with { Start = (number ?? 0) - stance.Hanging }, "fi" => stance with { Start = stance.Start + stance.Hanging + (number ?? 0), Hanging = -(number ?? 0) }, _ => stance,
                },
            };
        }

        private uint? ColorOf(int? number) => number is { } index && index >= 0 && index < colors.Count ? colors[index] : null;

        private void Paragraph()
        {
            Add("\n");
            if (!now.IsPassedOver && !now.IsOfField)
            {
                Ends(now.Stance);
            }
        }

        private void Ends(Stance stance)
        {
            stances.Add((text.Length - paragraph, stance));
            paragraph = text.Length;
        }

        /// <summary>What was given as numbers of an old set of letters, its font's, is read once all of a letter is there.</summary>
        private void Written()
        {
            if (bytes.Count == 0)
            {
                return;
            }
            byte[] given = [.. bytes];
            bytes.Clear();
            int set = fonts.TryGetValue(now.Font, out (string Name, int CharSet) font) ? font.CharSet : 0;
            Put(LetterCalls.PageOf(set == 0 ? page : Pages.GetValueOrDefault(set, page)).GetString(given));
        }

        private void Add(string words)
        {
            Written();
            if (passing > 0)
            {
                // What stands in for a letter for a reader that can't show it.
                passing--;
                return;
            }
            Put(words);
        }

        private void Put(string words)
        {
            if (now.IsPassedOver || words.Length == 0)
            {
                return;
            }
            if (now.IsOfField)
            {
                fields.Peek().Says.Append(words);
                return;
            }
            text.Append(words);
            if (looks.Count > 0 && looks[^1].Has == now.Look)
            {
                looks[^1] = (looks[^1].Length + words.Length, now.Look);
                return;
            }
            looks.Add((words.Length, now.Look));
        }
    }

    /// <summary>Writes a text as rich text. The runs tell their places in the text it is a part of, which begins at <paramref name="from"/>.</summary>
    public static string Write(string text, IReadOnlyList<(int From, int To, Look Has)> looks, IReadOnlyList<(int From, int To, Stance Has)> stances, int from, bool isWhole, Stance? unsaid = null)
    {
        List<string> fonts = [.. looks.Select(run => run.Has.Font).Distinct(StringComparer.Ordinal).DefaultIfEmpty("Segoe UI")];
        Dictionary<uint, int> colors = looks.SelectMany(run => new[] { run.Has.Color, run.Has.Back }).OfType<uint>().Distinct().Index().ToDictionary(each => each.Item, each => each.Index + 1);
        StringBuilder rich = new("{\\rtf1\\ansi\\ansicpg1252\\deff0\\nouicompat{\\fonttbl");
        foreach ((int number, string font) in fonts.Index())
        {
            rich.Append(CultureInfo.InvariantCulture, $"{{\\f{number}\\fnil ");
            Words(rich, font);
            rich.Append(";}");
        }
        rich.Append("}\r\n");
        if (colors.Count > 0)
        {
            rich.Append("{\\colortbl ;");
            foreach (uint color in colors.Keys)
            {
                rich.Append(CultureInfo.InvariantCulture, $"\\red{color & 0xFF}\\green{(color >> 8) & 0xFF}\\blue{(color >> 16) & 0xFF};");
            }
            rich.Append("}\r\n");
        }
        rich.Append("\\viewkind4\\uc1 \r\n");
        Look? before = null;
        // A link being written that says its address apart: that, and how what stands round it looked.
        (string Address, Look? Before)? link = null;
        // The runs are gone through once beside the paragraphs, as a log has as many of one as of the other.
        (int at, int run, int stands) = (0, 0, 0);
        while (true)
        {
            while (stands < stances.Count && stances[stands].To - from <= at)
            {
                stands++;
            }
            Stand(rich, stands < stances.Count && stances[stands].From - from <= at ? stances[stands].Has : unsaid ?? new Stance(), unsaid?.Side ?? Stance.Left);
            int ends = text.IndexOf('\n', at), to = ends < 0 ? text.Length : ends;
            for (; run < looks.Count; run++)
            {
                (int begins, int stops, Look look) = looks[run];
                (int first, int last) = (Math.Max(at, begins - from), Math.Min(to, stops - from));
                if (first < last)
                {
                    if (link is var (address, _) && (look.IsHidden || look.Address != address))
                    {
                        EndLink();
                    }
                    if (look is { IsHidden: true, Address: { } leads })
                    {
                        rich.Append("{\\field{\\*\\fldinst{");
                        Words(rich, text.AsSpan(first, last - first));
                        rich.Append("}}{\\fldrslt{");
                        link = (leads, before);
                    }
                    else
                    {
                        Dress(rich, before, look, fonts, colors);
                        Words(rich, text.AsSpan(first, last - first));
                        before = look;
                    }
                }
                if (stops - from > to)
                {
                    break;
                }
            }
            if (ends < 0)
            {
                EndLink();
                return rich.Append(isWhole ? "\\par\r\n}\r\n" : "}\r\n").ToString();
            }
            if (link is var (held, _) && (run == looks.Count || looks[run].Has.Address != held))
            {
                EndLink();
            }
            rich.Append("\\par\r\n");
            at = ends + 1;
        }

        void EndLink()
        {
            if (link is var (_, was))
            {
                rich.Append("}}}");
                (link, before) = (null, was);
            }
        }
    }

    private static void Stand(StringBuilder rich, Stance stance, int unsaid)
    {
        rich.Append("\\pard");
        if (stance.HasBullet)
        {
            rich.Append("{\\pntext\\'B7\\tab}{\\*\\pn\\pnlvlblt\\pnindent0{\\pntxtb\\'B7}}");
        }
        foreach ((string mark, int number) in new[] { ("fi", -stance.Hanging), ("li", stance.Start + stance.Hanging), ("ri", stance.End) })
        {
            rich.Append(number == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"\\{mark}{number}"));
        }
        rich.Append(stance.Side == unsaid ? string.Empty : stance.Side switch { Stance.Center => "\\qc", Stance.Right => "\\qr", Stance.Both => "\\qj", _ => "\\ql" });
        foreach (int tab in stance.Tabs)
        {
            rich.Append(CultureInfo.InvariantCulture, $"\\tx{tab}");
        }
        // It ends a word; after a group it would be one of the text's.
        rich.Append(rich[^1] == '}' ? string.Empty : " ");
    }

    private static void Dress(StringBuilder rich, Look? before, Look look, List<string> fonts, Dictionary<uint, int> colors)
    {
        const int HalfPoint = 10;
        StringBuilder marks = new();
        On("b", before?.IsBold ?? false, look.IsBold);
        On("i", before?.IsItalic ?? false, look.IsItalic);
        On("ul", before?.IsUnderlined ?? false, look.IsUnderlined);
        On("strike", before?.IsStruck ?? false, look.IsStruck);
        On("v", before?.IsHidden ?? false, look.IsHidden);
        On("protect", before?.IsProtected ?? false, look.IsProtected);
        marks.Append((before?.Script ?? 0) == look.Script ? string.Empty : look.Script switch { > 0 => "\\super", < 0 => "\\sub", _ => "\\nosupersub" });
        Numbered(look.Raised < 0 ? "dn" : "up", (before?.Raised ?? 0) / HalfPoint * (look.Raised < 0 ? -1 : 1), Math.Abs(look.Raised / HalfPoint));
        Numbered("cf", before?.Color is { } color ? colors[color] : 0, look.Color is { } its ? colors[its] : 0);
        Numbered("highlight", before?.Back is { } back ? colors[back] : 0, look.Back is { } behind ? colors[behind] : 0);
        Numbered("f", before is null ? -1 : fonts.IndexOf(before.Font), fonts.IndexOf(look.Font));
        Numbered("fs", before is null ? -1 : before.Size / HalfPoint, look.Size / HalfPoint);
        if (marks.Length > 0)
        {
            rich.Append(marks).Append(' ');
        }

        void On(string mark, bool was, bool isOn) => marks.Append(was == isOn ? string.Empty : isOn ? "\\" + mark : $"\\{mark}0");

        void Numbered(string mark, int was, int number) => marks.Append(was == number ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"\\{mark}{number}"));
    }

    private static void Words(StringBuilder rich, ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            _ = c switch
            {
                '\\' or '{' or '}' => rich.Append('\\').Append(c), '\t' => rich.Append("\\tab "), '\v' => rich.Append("\\line "), > '\x7F' => rich.Append(CultureInfo.InvariantCulture, $"\\u{(short)c}?"), _ => rich.Append(c),
            };
        }
    }
}
