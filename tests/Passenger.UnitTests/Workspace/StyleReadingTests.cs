using Passenger.TestTables;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>Each reader of what a stylesheet, a page, a script or C# names of classes and ids passes its text once, keeping
/// what is open in a stack of its own: over text of any shape the characters it passes and the bytes it allocates grow with
/// the text and no faster, and no nesting ends it, so no file Find Usages or Rename reads holds the window (#3168).</summary>
public sealed class StyleReadingTests
{
    /// <summary>How many characters a reader may pass for each of the text's, each read of one counted, and how many bytes it
    /// may allocate for each.</summary>
    private const double MostSteps = 40;
    private const double MostBytes = 1024;

    /// <summary>A reader: what it reads, the pieces text is made of for it, and what it is asked of a text, as Passenger asks it.</summary>
    private sealed record Reader(string Name, string[] Pieces, Action<string, StyleReading> Read);

    private static readonly Reader Script = new("a script",
        ["`", "${", "}", "{", "(", ")", "[", "]", "'", "\"", "\\", "/", "//", "/*", "*/", "\n", " ", "a", "a-", "<b class=", "=", "+", "$(", "cx(", "className=", ".x", "#", ",", ":", "===",
            "import ", "styles."],
        (text, reading) =>
        {
            ScriptNames.Read(text, reading);
            ScriptNames.ModuleUses(text, "styles", "a-a", reading);
        });

    private static readonly string[] SheetPieces =
        ["{", "}", "#{", "@{", "(", ")", "[", "]", "'", "\"", "\\", "//", "/*", "*/", "\n", " ", ".a", "&-a", "&", ",", ";", ":", "url(", "@media", "@scope ", "@extend ", "#x", "class=", "^=", "::deep",
            "--x:", "a"];

    private static readonly string[] MarkupPieces =
        ["<", ">", "</", "<style", "</style", "<script", "<a ", "class=", "\"", "'", "=", "@", "@(", "@{", "@code {", ")", "}", "{", "[", "]", "<!--", "-->", "/", " ", "\n", "a", "${}", "url(#",
            "href=\"#", "@*", "*@", "\\"];

    private static readonly Reader[] Readers =
    [
        Script,
        new("CSS", SheetPieces, (text, reading) => CssRules.Read(text, StyleSyntax.Css, reading)),
        new("SCSS", SheetPieces, (text, reading) => CssRules.Read(text, StyleSyntax.Scss, reading)),
        new("Less", SheetPieces, (text, reading) => CssRules.Read(text, StyleSyntax.Less, reading)),
        new("C#", ["\"", "$\"", "@\"", "$@\"", "\"\"\"", "$$\"\"\"", "{", "{{", "}", "}}", "'", "\\", "//", "/*", "*/", "\n", " ", "a-", "a", "+", "$", "@", "("],
            (text, reading) => CSharpStrings.Read(text, 0, text.Length, reading)),
        new("HTML", MarkupPieces, (text, reading) =>
        {
            MarkupTags.Naming(text, razor: false, reading);
            PageLinks.Stylesheets(text, razor: false, reading: reading);
            PageLinks.ScriptText(text, razor: false, reading);
            PageLinks.Scripts(text, reading);
        }),
        new("Razor", MarkupPieces, (text, reading) =>
        {
            MarkupTags.Naming(text, razor: true, reading);
            PageLinks.Stylesheets(text, razor: true, reading: reading);
            PageLinks.ScriptText(text, razor: true, reading);
            MarkupTags.CodeBlocks(text, reading);
        }),
    ];

    /// <summary>Text made of a few pieces said again and again, then a few others, as a file that runs on in one shape does:
    /// each reader's pieces drawn from a seeded random.</summary>
    [Fact]
    public void Each_reader_passes_text_of_any_shape_in_steps_and_bytes_that_grow_with_it_alone() => Cases.Each(Readers, reader =>
    {
        const int Seed = 3168;
        Random random = new(Seed);
        for (int round = 0; round < 30; round++)
        {
            string[] unit = [.. Enumerable.Range(0, random.Next(1, 7)).Select(_ => reader.Pieces[random.Next(reader.Pieces.Length)])];
            string[] tail = random.Next(2) == 0 ? [] : [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => reader.Pieces[random.Next(reader.Pieces.Length)])];
            (string one, string end) = (string.Concat(unit), string.Concat(tail));
            Grows(reader, times => string.Concat(Enumerable.Repeat(one, times)) + string.Concat(Enumerable.Repeat(end, times)),
                $"round {round} of seed {Seed}: [{Shown(unit)}] again and again, then [{Shown(tail)}]", Math.Max(1, 1_000 / (one.Length + end.Length)));
        }
    }, reader => reader.Name);

    /// <summary>A template's hole left open, again and again, was read once more for each, which doubled the work at each: 24
    /// of them took more than a second.</summary>
    [Fact]
    public void A_script_of_template_holes_left_open_again_and_again_is_read_in_one_pass() =>
        Grows(Script, times => string.Concat(Enumerable.Repeat("`${", times)), "\"`${\" again and again");

    /// <summary>A rule of SCSS under a list of many long names, each <c>&amp;-a</c> in it a name made of every one of them, again
    /// and again: the names made are held to the text's length, past which a place is told only by how its name ends.</summary>
    [Fact]
    public void A_long_list_of_parents_makes_names_in_bytes_the_text_holds() =>
        Grows(Readers[2], times => string.Join(", ", Enumerable.Range(0, 64).Select(n => $".{new string('p', 180)}{n}")) + " {" + string.Concat(Enumerable.Repeat("&-a { color: red } ", times)) + "}",
            "\"&-a { … }\" again and again under 64 parents of 181 characters");

    /// <summary>A nesting as deep as a file may hold, each reader's own: a reader that went a level deeper on the stack for
    /// each ended the process.</summary>
    [Fact]
    public void A_nesting_sixty_thousand_deep_is_read_as_any_other_text() => Cases.Each<(Reader Reader, string Open, string Close)>(
        [
            (Script, "`${", "}`"),
            (Script, "({[", "]})"),
            (Readers[1], ".a{", "}"),
            (Readers[2], ".a,.b{&-a,&-b{", "}}"),
            (Readers[3], ".a{@{a}", "}"),
            (Readers[4], "$\"{", "}\""),
            (Readers[4], "$$\"\"\"{{", "}}\"\"\""),
            (Readers[5], "<a class=\"", "\">"),
            (Readers[6], "@(", ")"),
            (Readers[6], "@{", "}"),
        ],
        row => Grows(row.Reader, times => string.Concat(Enumerable.Repeat(row.Open, times)) + string.Concat(Enumerable.Repeat(row.Close, times)), $"{row.Open} {row.Close} nested", 15_000),
        row => $"{row.Reader.Name}: {row.Open}");

    /// <summary>A reader's cost over a text <paramref name="made"/> of so many repeats and of four times as many: the characters
    /// it passes for each of the text's, and the bytes it allocates for each, which must not grow with the text.</summary>
    private static void Grows(Reader reader, Func<int, string> made, string what, int times = 2_000)
    {
        Cost(reader, made(Math.Max(1, times / 20)));
        (double steps, double bytes, int length) small = Cost(reader, made(times));
        (double steps, double bytes, int length) large = Cost(reader, made(times * 4));
        Assert.True(large.steps <= MostSteps && large.steps <= small.steps * 1.5 + 1,
            $"{reader.Name} passed {large.steps:0.0} characters for each of {large.length:N0} of {what}, {small.steps:0.0} for each of {small.length:N0}: its reading grows faster than the text, so a file of that shape holds the window");
        Assert.True(large.bytes <= MostBytes && large.bytes <= small.bytes * 1.5 + 64,
            $"{reader.Name} allocated {large.bytes:0} bytes for each of {large.length:N0} characters of {what}, {small.bytes:0} for each of {small.length:N0}: what it keeps grows faster than the text");
    }

    private static (double Steps, double Bytes, int Length) Cost(Reader reader, string text)
    {
        StyleReading reading = new();
        long before = GC.GetAllocatedBytesForCurrentThread();
        reader.Read(text, reading);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        int length = Math.Max(1, text.Length);
        return ((double)reading.Passed / length, (double)allocated / length, length);
    }

    private static string Shown(string[] pieces) => string.Join(" | ", pieces).Replace("\n", "\\n", StringComparison.Ordinal);
}
