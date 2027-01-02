using System.Text;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>The clipboard's formats besides text, pictures and files, in Windows' own bytes and in those of other systems.</summary>
[Collection(FailuresTests.Hearing)]
public sealed unsafe class ClippedFormatTests
{
    private const string Page = "<html><body>\r\n<!--StartFragment--><b>Maß</b><!--EndFragment-->\r\n</body></html>";

    [Fact]
    public void A_clipboards_format_is_the_same_thing_on_every_system() => Cases.All(
        ("a page goes out without the lines before it, its letters' kind said", GoesOut),
        ("a page comes in with those lines, which count its bytes", ComesIn),
        ("rich text loses the zero Windows ends it by, and gets it back", EndsAsItDoes),
        ("a name of any letters is one every system takes, and is found again", IsNamed),
        ("what is in memory is carried, and what isn't is told of once however often it is copied, never where it is only dragged", IsTold));

    /// <summary>An object with a format in memory and one it gives as a stream, copied twice and dragged.</summary>
    private static void IsTold()
    {
        const uint AsStream = 4;
        string held = $"held {Guid.NewGuid():N}", streamed = $"streamed {Guid.NewGuid():N}";
        List<string> heard = [];
        Action<string>? said = Answers.Said;
        nint data;
        Assert.Equal(0, ComCalls.Made(new ClippedData([(new ClippedFormat(held, []).Number, ClipFormat.InMemory, () => ClippedData.Written([1, 2])), (new ClippedFormat(streamed, []).Number, AsStream, () => 0)]), typeof(IDataHeld).GUID, &data));
        try
        {
            Answers.Said = heard.Add;
            Assert.Null(Clip.Read(data, own: false).Formats);
            Assert.Empty(heard);
            for (int i = 0; i < 2; i++)
            {
                ClippedFormat carried = Assert.Single(Clip.Read(data).Formats!);
                Assert.Equal((held, "0102"), (carried.Name, Convert.ToHexString(carried.Bytes)));
            }
            Assert.Contains(streamed, Assert.Single(heard), StringComparison.Ordinal);
        }
        finally
        {
            Answers.Said = said;
            System.Runtime.InteropServices.Marshal.Release(data);
        }
    }

    private static void GoesOut()
    {
        byte[] windows = ClippedFormat.Inwards(ClippedFormat.Html, Encoding.UTF8.GetBytes(Page)).Bytes;
        Assert.Equal("<meta charset=\"utf-8\">" + Page, Out(windows));
        // One that gives no lines before it, or lines that lead nowhere, is all there is.
        Assert.Equal("<meta charset=\"utf-8\"><i>x</i>", Out(Encoding.UTF8.GetBytes("<i>x</i>\0")));
        Assert.Equal("<meta charset=\"utf-8\"><i>x</i>", Out(Encoding.UTF8.GetBytes("Version:0.9\r\nStartHTML:0000000900\r\nEndHTML:0000000950\r\n<i>x</i>")));
        // Where only the part is told, that is what goes out.
        Assert.Equal("<meta charset=\"utf-8\"><i>", Out(Encoding.UTF8.GetBytes("StartHTML:-1\r\nEndHTML:-1\r\nStartFragment:0064\r\nEndFragment:0067\r\n<i>x</i>")));
        Assert.Equal("<META CHARSET=x>y", Out(Encoding.UTF8.GetBytes("<META CHARSET=x>y")));

        static string Out(byte[] bytes) => Encoding.UTF8.GetString(new ClippedFormat(ClippedFormat.Html, bytes).Outwards());
    }

    private static void ComesIn()
    {
        foreach (byte[] given in (byte[][])[Encoding.UTF8.GetBytes(Page), Encoding.Unicode.GetBytes(Page), [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Page)], [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Page)]])
        {
            byte[] bytes = ClippedFormat.Inwards(ClippedFormat.Html, given).Bytes;
            Assert.Equal((Page, "<b>Maß</b>"), (Between(bytes, "StartHTML:", "EndHTML:"), Between(bytes, "StartFragment:", "EndFragment:")));
            Assert.Equal(0, bytes[^1]);
        }
        Assert.Equal("<p>1", Between(ClippedFormat.Inwards(ClippedFormat.Html, "<p>1"u8.ToArray()).Bytes, "StartFragment:", "EndFragment:"));

        static string Between(byte[] bytes, string from, string to)
        {
            string head = Encoding.UTF8.GetString(bytes);
            int At(string line) => int.Parse(head.AsSpan(head.IndexOf(line, StringComparison.Ordinal) + line.Length, 10), System.Globalization.CultureInfo.InvariantCulture);
            return Encoding.UTF8.GetString(bytes[At(from)..At(to)]);
        }
    }

    private static void EndsAsItDoes()
    {
        byte[] rich = @"{\rtf1 a}"u8.ToArray();
        Assert.Equal([.. rich, 0], ClippedFormat.Inwards(ClippedFormat.Rich, rich).Bytes);
        Assert.Equal(rich, new ClippedFormat(ClippedFormat.Rich, [.. rich, 0, 0]).Outwards());
    }

    private static void IsNamed()
    {
        foreach (string name in (string[])["Order", "My app's 2nd format, größer", "Shop.Order+Line", "a-b", "#12", "注文", " x", ".a", "a..b", "a.", "ä", "-a", "a-", "x"])
        {
            string plain = ClippedFormat.Plain(name);
            // macOS takes a name whose parts between dots each begin and end with a letter or a digit.
            Assert.True(plain.Split('.').All(part => part.Length > 0 && char.IsAsciiLetterOrDigit(part[0]) && char.IsAsciiLetterOrDigit(part[^1]) && part.All(each => char.IsAsciiLetterOrDigit(each) || each == '-')),
                $"{name} is {plain}, which not every system takes");
            Assert.Equal(name, ClippedFormat.Named(plain));
        }
        Assert.Null(ClippedFormat.Named("xcut-00"));
        Assert.Null(ClippedFormat.Named(string.Empty));
        Assert.Null(ClippedFormat.Named("x"));
        Assert.Null(ClippedFormat.Named("Order"));
        // Windows' own go by their number, and any other by the one its name was given.
        Assert.Equal(12, new ClippedFormat("#12", []).Number);
        Assert.Equal("#12", ClippedFormat.NameOf(12));
        Assert.Equal("a format of a test's", ClippedFormat.NameOf(new ClippedFormat("a format of a test's", []).Number));
    }
}
