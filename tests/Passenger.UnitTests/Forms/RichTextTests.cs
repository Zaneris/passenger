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
            (@"{\rtf1\uc1 \u8364?\u-10179?\u-8704?\{x\}\\\~y\line z\tab\bullet}", "'€\uD83D\uDE00{x}\\\u00A0y\vz\t\u2022' Segoe UI 9"),
            (@"{\rtf1\highlight1 none{\colortbl;\red1\green2\blue3;}\highlight1 x\plain y}", "'none' Segoe UI 9; 'x' Segoe UI 9 on 030201; 'y' Segoe UI 9"),
            ("{\\rtf1 cut {\\b in the mid", "'cut ' Segoe UI 9; 'in the mid' Segoe UI 9 bold"), ("{\\rtf1 \\", ""), ("{\\rtf1 \\'4", "'4' Segoe UI 9"), (@"{\rtf1}}} after", "' after' Segoe UI 9"), (@"{\rtf1\u99999999999999?z}", "'?z' Segoe UI 9"),
        ],
        row => Assert.Equal(row.Runs, RunsOf(RichText.Read(row.Rich, Plain))),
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

        static T At<T>(IReadOnlyList<(int Length, T Has)> runs, int character)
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
