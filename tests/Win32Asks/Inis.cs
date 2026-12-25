using System.Runtime.InteropServices;
using System.Text;

namespace Win32Asks;

/// <summary>Files of settings (INI) by Windows' functions for them, as programs call them: what is read of a file written by hand, and what a file is like once they
/// wrote to it, letter by letter.</summary>
internal static partial class Inis
{
    private const string Library = "kernel32.dll";

    [LibraryImport(Library, EntryPoint = "GetPrivateProfileStringW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial uint Get(string? section, string? key, string? otherwise, [Out] char[] into, uint most, string file);

    [LibraryImport(Library, EntryPoint = "GetPrivateProfileIntW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetNumber(string section, string key, int otherwise, string file);

    [LibraryImport(Library, EntryPoint = "WritePrivateProfileStringW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Write(string? section, string? key, string? value, string file);

    [LibraryImport(Library, EntryPoint = "GetPrivateProfileSectionW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetSection(string section, [Out] char[] into, uint most, string file);

    [LibraryImport(Library, EntryPoint = "GetPrivateProfileSectionNamesW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetNames([Out] char[] into, uint most, string file);

    [LibraryImport(Library, EntryPoint = "WritePrivateProfileSectionW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WriteSection(string section, string? lines, string file);

    [LibraryImport(Library, EntryPoint = "GetPrivateProfileStringA")]
    private static partial uint GetBytes(byte[]? section, byte[]? key, byte[] otherwise, [Out] byte[] into, uint most, byte[] file);

    [LibraryImport(Library, EntryPoint = "WritePrivateProfileStringA")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WriteBytes(byte[] section, byte[] key, byte[] value, byte[] file);

    private static string folder = string.Empty;

    private static string Shown(string text) => string.Concat(text.Select(each => each switch { '\0' => "|", '\r' => "<", '\n' => ">", '\t' => "~", > '~' => $"\\u{(int)each:X4}", _ => each.ToString() }));

    private static string At(string name) => Path.Combine(folder, name);

    private static string Of(string file) => File.Exists(file) ? Shown(Encoding.Latin1.GetString(File.ReadAllBytes(file))) : "no file";

    private static string Read(string? section, string? key, string file, string? otherwise = "none", int room = 200)
    {
        char[] into = new char[room + 1];
        Array.Fill(into, '#');
        uint told = Get(section, key, otherwise, into, (uint)room, file);
        return $"{told} {Shown(new string(into).TrimEnd('#'))}";
    }

    public static void Ask()
    {
        folder = Directory.CreateTempSubdirectory("inis-").FullName;
        try
        {
            Reading();
            Rooms();
            Writing();
            Letters();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void Reading()
    {
        string file = At("read.ini");
        File.WriteAllBytes(file, Encoding.Latin1.GetBytes("""
            before = nothing
            ; a remark
            [First]
            plain=words
            spaced  =   words with spaces   
            quoted="  in quotes  "
            single='in single'
            half="only one
            inside=a "b" c
            empty=
            Case=one
            CASE=two
            equals=a=b=c
            remark=value ; not a remark
            ;hidden=1
            number=42abc
            minus=-7
            hex=0x1F
            letters=Grüße
            no equals here
            =no key
            [ Second ]
            a=1
            [Third
            b=2
            [First]
            late=1
            [Fourth] behind
            c=3

            """.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal)));
        foreach (string key in new[] { "plain", "PLAIN", " plain ", "spaced", "quoted", "single", "half", "inside", "empty", "case", "equals", "remark", "hidden", ";hidden", "number", "letters", "no equals here", "late", "gone" })
        {
            Program.Tell($"read: {key}", Read("First", key, file));
        }
        Program.Tell("read: a section in other letters", Read("fIRST", "plain", file));
        Program.Tell("read: a section with spaces", $"{Read("Second", "a", file)} {Read(" Second ", "a", file)}");
        Program.Tell("read: a section without its end", $"{Read("Third", "b", file)} {Read("Fourth", "c", file)} {Read("Second", "b", file)}");
        Program.Tell("read: before any section", Read(string.Empty, "before", file));
        Program.Tell("read: otherwise with spaces behind", Read("First", "gone", file, "  other  "));
        Program.Tell("read: otherwise none", Read("First", "gone", file, null));
        Program.Tell("read: a file that isn't there", Read("First", "plain", At("none.ini")));
        Program.Tell("read: all keys", Read("First", null, file));
        Program.Tell("read: all sections", Read(null, null, file));
        Program.Tell("read: keys of a section that isn't there", Read("Nowhere", null, file));
        Program.Tell("read: numbers", string.Join(' ', new[] { "number", "minus", "hex", "plain", "empty", "gone" }.Select(key => (int)GetNumber("First", key, 5, file))));
        char[] into = new char[400];
        Program.Tell("read: a whole section", $"{GetSection("First", into, 400, file)} {Shown(new string(into).TrimEnd('\0'))}");
        Array.Clear(into);
        Program.Tell("read: the sections' names", $"{GetNames(into, 400, file)} {Shown(new string(into).TrimEnd('\0'))}");
    }

    private static void Rooms()
    {
        string file = At("room.ini");
        File.WriteAllText(file, "[A]\r\nlong=abcdefgh\r\nmore=1\r\n[Bee]\r\n");
        foreach (int room in new[] { 0, 1, 2, 5, 8, 9 })
        {
            Program.Tell($"room: a value in {room}", Read("A", "long", file, room: room));
        }
        foreach (int room in new[] { 1, 2, 3, 5, 6, 10, 11 })
        {
            Program.Tell($"room: the keys in {room}", Read("A", null, file, room: room));
        }
    }

    private static void Writing()
    {
        string file = At("new.ini");
        void Step(string asked, Func<bool> does) => Program.Tell($"written: {asked}", $"{does()} {Of(file)}");
        Step("a first value", () => Write("One", "a", "1", file));
        Step("another", () => Write("One", "b", "two words", file));
        Step("another section", () => Write("Two", "c", "3", file));
        Step("one more in the first", () => Write("One", "d", "4", file));
        Step("one changed in other letters", () => Write("one", "A", "changed", file));
        Step("with spaces about", () => Write("One", " e ", "  spaced  ", file));
        Step("in quotes", () => Write("One", "f", "\" kept \"", file));
        Step("one taken away", () => Write("One", "b", null, file));
        Step("one taken away that isn't there", () => Write("One", "zz", null, file));
        Step("a section taken away", () => Write("Two", null, null, file));
        Step("nothing at all", () => Write(null, null, null, file));
        Step("a whole section", () => WriteSection("Three", "x=1\0y=2\0", file));
        Step("a whole section in its place", () => WriteSection("Three", "z=3\0", file));
        file = At("by hand.ini");
        File.WriteAllText(file, "; first\n\n[A]\n; about x\nx = 1\n\n\n[B]\ny=2");
        Step("a file by hand, changed", () => Write("A", "x", "9", file));
        Step("a file by hand, one more", () => Write("A", "n", "1", file));
        Step("a file by hand, at its end", () => Write("B", "z", "3", file));
        Step("a file by hand, a section", () => Write("C", "q", "4", file));
        file = Path.Combine(folder, "no folder", "x.ini");
        Program.Tell("written: where no folder is", $"{Write("A", "b", "c", file)} {Marshal.GetLastPInvokeError()}");
        Program.Tell("read: what failed last", $"{Read("First", "plain", At("none.ini"))} {Marshal.GetLastPInvokeError()}");
    }

    private static void Letters()
    {
        string file = At("letters.ini");
        Program.Tell("letters: written", $"{Write("Ä", "ö", "Grüße 你好 €", file)} {Of(file)}");
        Program.Tell("letters: read", Read("Ä", "ö", file));
        string wide = At("wide.ini");
        File.WriteAllText(wide, "[Ä]\r\nö=你好\r\n", Encoding.Unicode);
        Program.Tell("letters: read of two bytes each", Read("Ä", "ö", wide));
        Program.Tell("letters: written to two bytes each", $"{Write("Ä", "new", "привет", wide)} {Read("Ä", "new", wide)} {File.ReadAllBytes(wide).Length}");
        string utf8 = At("utf8.ini");
        File.WriteAllText(utf8, "[A]\r\nö=Grüße\r\n", new UTF8Encoding(true));
        Program.Tell("letters: read of UTF-8", $"{Read("A", "ö", utf8)} {Read(null, null, utf8)}");
        byte[] into = new byte[50];
        uint told = GetBytes(Encoding.Latin1.GetBytes("Ä\0"), Encoding.Latin1.GetBytes("ö\0"), "none\0"u8.ToArray(), into, 50, Encoding.Latin1.GetBytes(file + "\0"));
        Program.Tell("letters: read in one byte each", $"{told} {Shown(Encoding.Latin1.GetString(into).TrimEnd('\0'))}");
        Program.Tell("letters: all keys in one byte each", $"{GetBytes(Encoding.Latin1.GetBytes("Ä\0"), null, "\0"u8.ToArray(), into, 50, Encoding.Latin1.GetBytes(file + "\0"))}");
        Program.Tell("letters: written in one byte each", $"{WriteBytes("B\0"u8.ToArray(), "k\0"u8.ToArray(), Encoding.Latin1.GetBytes("ü\0"), Encoding.Latin1.GetBytes(file + "\0"))} {Of(file)}");
    }
}
