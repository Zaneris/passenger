using System.Collections;
using System.Reflection;
using Avalonia.Media.TextFormatting.Unicode;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>Where the letters of a line stand that holds Hebrew or Arabic (<see cref="ReadingOrder"/>), as a Windows Forms app draws it off Windows: by Unicode's
/// bidirectional algorithm, held to Avalonia's over random lines, and by what Windows was seen to do with a sentence.</summary>
public class ReadingOrderTests
{
    /// <summary>No brackets among them: with those Windows goes its own way.</summary>
    private const string Letters = "abאבגجيح123٤٥ .,:;!?<>+-/%$₪\"'\u05B0\u064E\t";

    [Fact]
    public void Every_character_of_random_lines_reads_the_way_unicode_has_it()
    {
        const int Lines = 4000, Longest = 16;
        Random random = new(7);
        for (int i = 0; i < Lines; i++)
        {
            string text = string.Concat(Enumerable.Range(0, random.Next(1, Longest)).Select(_ => Letters[random.Next(Letters.Length)]));
            bool fromRight = random.Next(2) == 0;
            sbyte[] theirs = Avalonias(text, fromRight);
            byte[] ours = ReadingOrder.Levels(text, fromRight);
            int wrong = Enumerable.Range(0, text.Length).FirstOrDefault(at => theirs[at] != ours[at], -1);
            Assert.True(wrong < 0, $"In \"{string.Join(' ', text.Select(each => $"{(int)each:X}"))}\", read from the {(fromRight ? "right" : "left")}, character {wrong} stands elsewhere than it should: a person reads the line in the wrong order");
        }
    }

    [Fact]
    public void A_sentence_stands_as_windows_writes_it() => Cases.All(
        ("from the left a full stop is at the right", () => Assert.Equal(".ab 12 ,cd", Seen("dc, 12 ba.", fromRight: true))),
        ("from the left the same ends at the right", () => Assert.Equal("ab 12 ,cd.", Seen("dc, 12 ba.", fromRight: false))),
        ("a date keeps its order", () => Assert.Equal(".14/02/2024-a", Seen("a-14/02/2024.", fromRight: true))),
        ("brackets round a number stand round it", () => Assert.Equal("b )3( a", Seen("a (3) b", fromRight: true))),
        ("brackets go the way of what they hold", () => Assert.Equal("? = (A) + 5%", Seen("(A) + 5% = ?", fromRight: true))),
        ("and with a number alone the line's", () => Assert.Equal("!]2[ A 14/02", Seen("A 14/02 [2]!", fromRight: true))),
        ("a path among Hebrew reads from the left", () => Assert.Equal(@"b C:\T\X.Y a", Seen(@"a C:\T\X.Y b", fromRight: true))),
        ("GDI+ goes by no pair of brackets", () => Assert.Equal(".)V (B", Seen("V (B).", fromRight: true, pairs: false))));

    /// <summary>What is seen from the left of a line whose small letters stand for Hebrew ones.</summary>
    private static string Seen(string text, bool fromRight, bool pairs = true)
    {
        string hebrew = string.Concat(text.Select(each => each is >= 'a' and <= 'z' ? (char)('א' + each - 'a') : each));
        return string.Concat(ReadingOrder.FromLeft(ReadingOrder.Levels(hebrew, fromRight, pairs)).Select(at => text[at]));
    }

    private delegate void Append(ReadOnlySpan<char> text);

    private static sbyte[] Avalonias(string text, bool fromRight)
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        Assembly avalonia = typeof(Codepoint).Assembly;
        Type dataType = avalonia.GetType("Avalonia.Media.TextFormatting.Unicode.BidiData", throwOnError: true)!, type = avalonia.GetType("Avalonia.Media.TextFormatting.Unicode.BidiAlgorithm", throwOnError: true)!;
        (object data, object algorithm) = (Activator.CreateInstance(dataType, nonPublic: true)!, Activator.CreateInstance(type, nonPublic: true)!);
        dataType.GetProperty("ParagraphEmbeddingLevel", Any)!.SetValue(data, (sbyte)(fromRight ? 1 : 0));
        dataType.GetMethod("Append", Any, [typeof(ReadOnlySpan<char>)])!.CreateDelegate<Append>(data)(text);
        type.GetMethod("Process", Any, [dataType])!.Invoke(algorithm, [data]);
        return [.. ((IEnumerable)type.GetProperty("ResolvedLevels", Any)!.GetValue(algorithm)!).Cast<sbyte>().Take(text.Length)];
    }
}
