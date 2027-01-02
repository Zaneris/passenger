using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>Rich text (RTF) as a rich text box reads and writes it: what other programs write is read, and what it writes comes back as it was.</summary>
public sealed class RichTextTests
{
    private static readonly Look Plain = new("Segoe UI", 180);

    private static string RunsOf(RichText.Of read)
    {
        int at = 0;
        List<string> runs = [];
        foreach ((int length, Look look) in read.Looks)
        {
            if (length > 0)
            {
                runs.Add($"'{read.Text.Substring(at, length).Replace("\n", "|", StringComparison.Ordinal)}' {look.Font} {look.Size / 20}{(look.IsBold ? " bold" : "")}{(look.IsItalic ? " italic" : "")}{(look.IsUnderlined ? " under" : "")}{(look.Color is { } color ? $" {color:X6}" : "")}{(look.Back is { } back ? $" on {back:X6}" : "")}");
            }
            at += length;
        }
        return string.Join("; ", runs);
    }

    [Fact]
    public void What_programs_write_is_read_with_its_looks() => Cases.Each<(string Rich, string Runs)>(
        [
            (@"{\rtf1\ansi\deff0{\fonttbl{\f0 Arial;}{\f1\fmodern\fcharset0 Courier New;}}{\colortbl;\red255\green0\blue0;\red0\green0\blue255;}\f0\fs24 Plain \b bold\b0  \cf1 red\cf0\par \f1\fs20 fixed\par}",
                "'Plain ' Arial 12; 'bold' Arial 12 bold; ' ' Arial 12; 'red' Arial 12 0000FF; '|' Arial 12; 'fixed' Courier New 10"),
            (@"{\rtf1\ansi{\fonttbl{\f0\fnil\fcharset0{\*\fname Other;}Calibri;}}{\*\generator Some program;}{\info{\title None}}\f0 a{\i b{\b c}d}e}", "'a' Calibri 9; 'b' Calibri 9 italic; 'c' Calibri 9 bold italic; 'd' Calibri 9 italic; 'e' Calibri 9"),
            ("{\\rtf1\\ansi\\ansicpg1252{\\fonttbl{\\f0 A;}{\\f1\\fcharset204 B;}{\\f2\\fcharset134 C;}}\\f0 Gr\\'fc\\'dfe\\f1\\'ef\\'f0\\f2\\'c4\\'e3}", "'Grüße' A 9; 'пр' B 9; '你' C 9"),
            (@"{\rtf1\ansi caf\'e9{\*\bkmkstart here}{\*\bkmkend here} on\'e9{\header above}\'e9{\b b\'e9}{\footnote below} end}", "'café onéé' Segoe UI 9; 'bé' Segoe UI 9 bold; ' end' Segoe UI 9"),
            (@"{\rtf1\uc1 \u8364?\u-10179?\u-8704?\{x\}\\\~y\line z\tab\bullet}", "'€\uD83D\uDE00{x}\\\u00A0y\vz\t\u2022' Segoe UI 9"),
            (@"{\rtf1\highlight1 none{\colortbl;\red1\green2\blue3;}\highlight1 x\plain y}", "'none' Segoe UI 9; 'x' Segoe UI 9 on 030201; 'y' Segoe UI 12"),
            ("{\\rtf1 cut {\\b in the mid", "'cut ' Segoe UI 9; 'in the mid' Segoe UI 9 bold"), ("{\\rtf1 \\", ""), ("{\\rtf1 \\'4", "'4' Segoe UI 9"), (@"{\rtf1}}} after", "' after' Segoe UI 9"), (@"{\rtf1\u99999999999999?z}", "'?z' Segoe UI 9"),
        ],
        row => Assert.Equal(row.Runs, RunsOf(RichText.Read(row.Rich, Plain))),
        row => row.Rich);

    /// <summary>The paragraphs of a text by where each begins, as Windows' box tells them of the same.</summary>
    [Fact]
    public void Each_paragraph_has_its_own_stance_also_where_the_last_is_ended() => Cases.Each<(string Rich, string Stances)>(
        [
            (@"{\rtf1\ansi Items:\par\par{\pntext\f0\'B7\tab}{\*\pn\pnlvlblt\pnf0\pnindent0{\pntxtb\'B7}}\fi-200\li200 last\par}", "0:1 7:1 8:1 bullet"),
            (@"{\rtf1\ansi Items:\par\par\pard\qc last\par}", "0:1 7:1 8:3"), (@"{\rtf1\ansi Items:\par\par\pard\qc last}", "0:1 7:1 8:3"),
            (@"{\rtf1\ansi Items:\par\pard\qc\par\pard last\par}", "0:1 7:3 8:1"), (@"{\rtf1\ansi Items:\par\pard\qc last\par\par\pard\par}", "0:1 7:3 12:3 13:1"), (@"{\rtf1\ansi\qc\par}", "0:3"),
        ],
        row =>
        {
            RichText.Of read = RichText.Read(row.Rich, Plain);
            Assert.True(read.Stances.All(run => run.Length >= 0) && read.Stances.Sum(run => run.Length) == read.Text.Length, "the paragraphs are more or fewer characters than the text");
            IEnumerable<int> begins = Enumerable.Range(0, read.Text.Length + 1).Where(at => at == 0 || read.Text[at - 1] == '\n');
            Assert.Equal(row.Stances, string.Join(' ', begins.Select(at => At(read.Stances, at) is var has ? $"{at}:{has.Side}{(has.HasBullet ? " bullet" : "")}" : "")));
        },
        row => row.Rich);

    private static T At<T>(IReadOnlyList<(int Length, T Has)> runs, int character)
    {
        foreach ((int length, T has) in runs)
        {
            if ((character -= length) < 0)
            {
                return has;
            }
        }
        return runs[^1].Has;
    }

    /// <summary>A list that counts how often one of its items is asked for.</summary>
    private sealed class Counted<T>(IReadOnlyList<T> all) : IReadOnlyList<T>
    {
        public int Asked { get; private set; }

        public int Count => all.Count;

        public T this[int index]
        {
            get
            {
                Asked++;
                return all[index];
            }
        }

        public IEnumerator<T> GetEnumerator() => Enumerable.Range(0, Count).Select(index => this[index]).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void Writing_a_log_costs_as_many_steps_more_as_it_has_lines_more()
    {
        const int Lines = 500, Times = 4;
        (int few, int many) = (Steps(Lines), Steps(Times * Lines));
        Assert.True(many <= few * (Times + 1), $"{Lines} lines each of its own color took {few} steps to write and {Times * Lines} took {many}, so copying a long log holds its window up");

        static int Steps(int lines)
        {
            const string Line = "line\n";
            Counted<(int From, int To, Look Has)> looks = new([.. Enumerable.Range(0, lines).Select(i => (i * Line.Length, (i + 1) * Line.Length, Plain with { Color = (uint)i }))]);
            Counted<(int From, int To, Stance Has)> stances = new([.. Enumerable.Range(0, lines + 1).Select(i => (i * Line.Length, (i + 1) * Line.Length, new Stance { Start = i }))]);
            RichText.Write(string.Concat(Enumerable.Repeat(Line, lines)), looks, stances, from: 0, isWhole: true);
            return looks.Asked + stances.Asked;
        }
    }

    /// <summary>A link's address stands hidden before its words, as Windows' box holds it, and is there again once written and read (#4016); of other fields the words alone are.</summary>
    [Fact]
    public void A_links_address_is_kept_and_other_fields_are_their_words() => Cases.Each<(string Rich, string Text, string Told)>(
        [
            (@"{\rtf1 see {\field{\*\fldinst HYPERLINK ""https://a.b/c""}{\fldrslt our {\b page}}} now}", "see HYPERLINK \"https://a.b/c\"our page now", "4+25 hidden to https://a.b/c, 29+4 to https://a.b/c, 33+4 to https://a.b/c"),
            (@"{\rtf1 {\field{\*\fldinst {\rtlch HYPERLINK ""https://a.b/c"" }}{\fldrslt {one\par two}}}\par three}", "HYPERLINK \"https://a.b/c\" one\ntwo\nthree", "0+26 hidden to https://a.b/c, 26+7 to https://a.b/c"),
            (@"{\rtf1 {\field{\*\fldinst HYPERLINK ""https://a.b/c""}{\fldrslt one}}{\field{\*\fldinst HYPERLINK ""https://a.b/d""}{\fldrslt two}}}", "HYPERLINK \"https://a.b/c\"oneHYPERLINK \"https://a.b/d\"two",
                "0+25 hidden to https://a.b/c, 25+3 to https://a.b/c, 28+25 hidden to https://a.b/d, 53+3 to https://a.b/d"),
            (@"{\rtf1 {\field{\*\fldinst HYPERLINK ""https://a.b/c""}{\fldrslt https://a.b/c}}{\field{\*\fldinst HYPERLINK ""https://a.b/d""}{\fldrslt }}}", "https://a.b/chttps://a.b/d", ""),
            (@"{\rtf1 page {\field{\*\fldinst PAGE}{\fldrslt 7}} of {\field\fldedit{\*\fldinst {NUMPAGES}}{\fldrslt 9}}{\field{\*\fldinst AUTHOR}}}", "page 7 of 9", ""), (@"{\rtf1 a{\v no}b}", "anob", "1+2 hidden"),
        ],
        row =>
        {
            RichText.Of read = RichText.Read(row.Rich, Plain);
            for (int again = 0; again < 2; again++)
            {
                Assert.Equal(row.Text, read.Text);
                List<(int From, int To, Look Has)> looks = [.. Placed(read.Looks)];
                Assert.Equal(row.Told, string.Join(", ", looks.Where(run => run.Has.IsHidden || run.Has.Address is not null)
                    .Select(run => $"{run.From}+{run.To - run.From}{(run.Has.IsHidden ? " hidden" : "")}{(run.Has.Address is { } address ? $" to {address}" : "")}")));
                read = RichText.Read(RichText.Write(read.Text, looks, [.. Placed(read.Stances)], from: 0, isWhole: true), Plain);
            }
        },
        row => row.Rich);

    private static IEnumerable<(int From, int To, T Has)> Placed<T>(IReadOnlyList<(int Length, T Has)> runs)
    {
        int at = 0;
        foreach ((int length, T has) in runs)
        {
            if (length > 0)
            {
                yield return (at, at + length, has);
            }
            at += length;
        }
    }

    /// <summary>Letters above and below the line stand there once saved and opened again (#4103), by the distance a program set or as super- and subscript.</summary>
    [Fact]
    public void Letters_above_and_below_the_line_are_kept() => Cases.Each<(string Rich, string Told)>(
        [
            (@"{\rtf1 a{\up6 b}c{\dn4 d}e}", "a 0/0, b 60/0, c 0/0, d -40/0, e 0/0"), (@"{\rtf1 a\up6 b\dn6 c\up0 d}", "a 0/0, b 60/0, c -60/0, d 0/0"), (@"{\rtf1 x{\super 2}y{\sub 1}z}", "x 0/0, 2 0/1, y 0/0, 1 0/-1, z 0/0"),
            (@"{\rtf1 a\super\up10 b\sub c\nosupersub d\up0 e}", "a 0/0, b 100/1, c 100/-1, d 100/0, e 0/0"),
        ],
        row =>
        {
            RichText.Of read = RichText.Read(row.Rich, Plain);
            for (int again = 0; again < 3; again++)
            {
                List<(int From, int To, Look Has)> looks = [.. Placed(read.Looks)];
                Assert.Equal(row.Told, string.Join(", ", read.Text.Select((letter, at) => looks.First(run => at >= run.From && at < run.To).Has is var has ? $"{letter} {has.Raised}/{has.Script}" : "")));
                read = RichText.Read(RichText.Write(read.Text, looks, [.. Placed(read.Stances)], from: 0, isWhole: true), Plain);
            }
        },
        row => row.Rich);

    [Fact]
    public void What_it_writes_comes_back_as_it_was()
    {
        const int Texts = 300, Most = 12;
        Random random = new(3534);
        string[] words = ["a", " ", "two words", "\n", "\n\n", "\t", "\\{}", "ü€", "你好", "😀", "\v", "\u00A0"], fonts = ["Segoe UI", "Arial", "Some {odd} name", "ＭＳ ゴシック"];
        for (int i = 0; i < Texts; i++)
        {
            string text = string.Empty;
            List<(int From, int To, Look Has)> looks = [];
            for (int j = random.Next(1, Most); j > 0; j--)
            {
                string word = words[random.Next(words.Length)];
                Look look = new(fonts[random.Next(fonts.Length)], random.Next(1, 80) * 10)
                {
                    IsBold = random.Next(2) == 0, IsItalic = random.Next(3) == 0, IsUnderlined = random.Next(3) == 0, IsStruck = random.Next(5) == 0, IsProtected = random.Next(9) == 0, Color = random.Next(2) == 0 ? (uint)random.Next(0x1000000) : null, Back = random.Next(3) == 0 ? (uint)random.Next(0x1000000) : null,
                };
                looks.Add((text.Length, text.Length + word.Length, look));
                text += word;
            }
            List<(int From, int To, Stance Has)> stances = [];
            for (int from = 0; from <= text.Length;)
            {
                int ends = text.IndexOf('\n', from), to = ends < 0 ? text.Length + 1 : ends + 1;
                stances.Add((from, to, new Stance { Side = random.Next(1, 4), HasBullet = random.Next(4) == 0, Start = random.Next(3) * 150, Hanging = random.Next(3) * 60, End = random.Next(2) * 75, Tabs = random.Next(3) == 0 ? [300, 900] : [] }));
                from = to;
            }
            string rich = RichText.Write(text, looks, stances, from: 0, isWhole: true);
            Assert.True(rich.All(char.IsAscii), $"what is written is no plain ASCII: {rich}");
            RichText.Of read = RichText.Read(rich, Plain);
            Assert.True(read.Text == text, $"text {i} came back as '{read.Text}', written as {rich}");
            for (int at = 0; at < text.Length; at++)
            {
                (Look was, Look isNow) = (looks.First(run => at < run.To).Has, At(read.Looks, at));
                Assert.True(was == isNow || text[at] == '\n', $"character {at} of text {i} was {was} and is {isNow}, written as {rich}");
                (Stance stood, Stance stands) = (stances.First(run => at < run.To).Has, At(read.Stances, at));
                Assert.True(stood with { Tabs = [] } == stands with { Tabs = [] } && stood.Tabs.SequenceEqual(stands.Tabs), $"the paragraph of character {at} of text {i} stood as {stood} and stands as {stands}, written as {rich}");
            }
        }
    }

    [Fact]
    public void Runs_have_what_a_list_of_each_would()
    {
        const int Changes = 2000, Longest = 60;
        Random random = new(97);
        Runs<string> runs = new("a");
        List<string> each = ["a"];
        for (int i = 0; i < Changes; i++)
        {
            int at = random.Next(each.Count), much = random.Next(Math.Min(6, each.Count - at));
            string has = ((char)('a' + random.Next(4))).ToString();
            if (random.Next(3) == 0)
            {
                runs.Change(at, at + much, one => one == "a" ? has : one);
                for (int j = at; j < at + much; j++)
                {
                    each[j] = each[j] == "a" ? has : each[j];
                }
            }
            else
            {
                int come = each.Count > Longest ? 0 : random.Next(5);
                runs.Put(at, much, [(come, has)]);
                each.RemoveRange(at, much);
                each.InsertRange(at, Enumerable.Repeat(has, come));
            }
            Assert.Equal(string.Concat(each), string.Concat(Enumerable.Range(0, each.Count).Select(runs.At)));
            List<(int From, int To, string Has)> all = [.. runs.Between(0, each.Count)];
            Assert.True(all.Zip(all.Skip(1)).All(pair => pair.First.To == pair.Second.From && pair.First.Has != pair.Second.Has) && all[^1].To == each.Count, "two runs beside each other are the same, or there is a gap");
        }
    }
}
