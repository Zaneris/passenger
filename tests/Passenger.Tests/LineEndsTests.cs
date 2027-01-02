using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>The lines an app written for Windows writes and reads (tests/Debuggees/LineEndsApp), changed by its build as a Windows Forms app's is so that it runs
/// off Windows: each call of .NET's that ends a line ends it as on Windows, the app's own text comes apart again as there, and one made elsewhere does too.</summary>
[Collection(Beside.Name)]
public sealed class LineEndsTests
{
    [Fact]
    public async Task An_apps_lines_are_written_and_read_on_every_system_as_on_windows()
    {
        string[] said = await SaidAsync("LineEndsApp");
        string[] expected = OperatingSystem.IsWindows() ? OnWindows : [.. OnWindows.Select(line => Elsewhere.FirstOrDefault(each => line.StartsWith(each.What + ": ", StringComparison.Ordinal)) is { What: { } what } other ? $"{what}: {other.Says}" : line)];
        Assert.True(Elsewhere.All(each => OnWindows.Count(line => line.StartsWith(each.What + ": ", StringComparison.Ordinal)) == 1), "a line said to differ elsewhere is not one of Windows'");
        string[] unlike = [.. expected.Zip(said).Where(pair => pair.First != pair.Second).Select(pair => $"{pair.Second}\nwhere it says\n{pair.First}{Elsewhere.FirstOrDefault(each => !OperatingSystem.IsWindows() && pair.First.StartsWith(each.What + ": ", StringComparison.Ordinal)).Why}")];
        Assert.True(unlike.Length == 0 && said.Length == expected.Length, $"Of {expected.Length} lines it said {said.Length}, and otherwise than expected:\n{string.Join('\n', unlike)}");
    }

    /// <summary>A project that keeps the system's ends has them in all of it, whether or not it has its assembly's attributes made.</summary>
    [Fact]
    public async Task An_app_whose_project_keeps_the_systems_line_ends_is_as_net_has_it()
    {
        string end = OperatingSystem.IsWindows() ? "[CR][LF]" : "[LF]";
        string[] said = await SaidAsync("SystemLineEndsApp");
        Assert.Contains($"an end: {end}", said);
        Assert.Contains($"a builder: {end}one{end}2{end}3.5{end}", said);
        Assert.Contains($"all lines: one{end}two{end}three{end}", said);
        Assert.Contains($"to a program in time: one{end}", said);
    }

    private static async Task<string[]> SaidAsync(string app)
    {
        string folder = PathNames.Canonical(TestFolders.Create("line-ends-"));
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand([Debuggees.Program(app), folder]), cancel: TestContext.Current.CancellationToken);
        Assert.True(ran.ExitCode == 0, $"{app} ended with {ran.ExitCode}, saying\n{ran.Output}{ran.Error}");
        return [.. ran.Output.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];
    }

    /// <summary>Where it says something else off Windows, and why. Not stood in for, as no app read for this needs it: a regular expression made of
    /// NewLine, StringBuilder.Replace by it, JsonWriterOptions, SaveAsync, and a writer class of the app's own. What looks for a place by NewLine
    /// (IndexOf, EndsWith, Contains) finds none in a text of line feeds, as on Windows: an app counts on from there by its two letters.</summary>
    private static readonly (string What, string Says, string Why)[] Elsewhere =
    [
        ("split", "3 2", "Text made here ends its lines with a line feed, and would no longer come apart"),
        ("replaced", "a|b|", "As it is split"),
        ("a value of two lines", "3", "Split so too, where on Windows a line feed within a value stays in it"),
        ("to a program", "one[LF]two[LF]three[LF]four[LF]5[LF]6[LF][LF]", "A program here takes a carriage return for a letter of the line"),
        ("to a program in time", "one[LF]", "As to a program"),
        ("to a program by a writer", "one[LF]two[LF]", "As to a program"),
        ("a document by a method kept", """<?xml version="1.0" encoding="iso-8859-1"?>[LF]<a>[LF]  <b c="[E9]" />[LF]  <d>e</d>[LF]  <f />[LF]</a>|""", "A method of an object kept as a delegate is left as the compiler wrote it, and is .NET's own"),
    ];

    /// <summary>What it said on Windows as it was compiled, its calls all going to .NET (11.0, 2026-12-25).</summary>
    private static readonly string[] OnWindows =
    [
        "an end: [CR][LF]",
        "a builder: [CR][LF]one[CR][LF]2[CR][LF]3.5[CR][LF]",
        "a text's writer: one[CR][LF][CR][LF]",
        "a text's writer: one[CR][LF][CR][LF]",
        "a text's writer: one[CR][LF][CR][LF]",
        "a text's writer: one[CR][LF][CR][LF]",
        "an indented writer:     one[CR][LF]    two[CR][LF]",
        "a stream's writer: one[CR][LF]|",
        "a file's writer: one[CR][LF]|one[CR][LF]one[CR][LF]|[EF][BB][BF]one[CR][LF]|one[CR][LF]|one[CR][LF]one[CR][LF]|",
        "a file's own writer: one[CR][LF]|one[CR][LF]one[CR][LF]|",
        "Visual Basic's writer: one[CR][LF]|one[CR][LF]one[CR][LF]|",
        "a trace's file: one[CR][LF]two[CR][LF]|",
        "all lines: one[CR][LF]two[CR][LF]three[CR][LF]",
        "all lines in time: [EF][BB][BF]one[CR][LF]two[CR][LF][C3][A9][CR][LF]",
        "all lines refused: ArgumentNullException ArgumentException ArgumentNullException DirectoryNotFoundException",
        "ends replaced: a[CR][LF]b[CR][LF]c[CR][LF]d",
        """XML: <?xml version="1.0" encoding="utf-16"?>[CR][LF]<a>b[CR][LF]c</a><?xml version="1.0" encoding="utf-16"?><a>b[CR][LF]c</a><?xml version="1.0" encoding="utf-16"?><a>b[CR][LF]c</a>""",
        """XML to a stream: [EF][BB][BF]<?xml version="1.0" encoding="utf-8"?><a>b[CR][LF]c</a>|""",
        """XML to a file: [EF][BB][BF]<?xml version="1.0" encoding="utf-8"?><a>b[CR][LF]c</a>|""",
        """XML's old writer: <?xml version="1.0"?>[CR][LF]<a>[CR][LF]  <b>c</b>[CR][LF]</a>|[EF][BB][BF]<?xml version="1.0" encoding="utf-8"?>[CR][LF]<a>[CR][LF]  <b>c</b>[CR][LF]</a>|""",
        """a document: <?xml version="1.0" encoding="iso-8859-1"?>[CR][LF]<a>[CR][LF]  <b c="[E9]" />[CR][LF]  <d>e</d>[CR][LF]  <f />[CR][LF]</a>|""",
        """a document by a method kept: <?xml version="1.0" encoding="iso-8859-1"?>[CR][LF]<a>[CR][LF]  <b c="[E9]" />[CR][LF]  <d>e</d>[CR][LF]  <f />[CR][LF]</a>|""",
        """a document as it is: <a><b c="[C3][A9]" /><d>e</d><f /></a>|""",
        "a document that is empty: XmlException done",
        """a tree: <?xml version="1.0" encoding="iso-8859-1"?>[CR][LF]<a>[CR][LF]  <b>[E9]</b>[CR][LF]</a>|<?xml version="1.0" encoding="utf-16"?>[CR][LF]<a>[CR][LF]  <b>[C3][A9]</b>[CR][LF]</a>|""",
        """a tree on one line: <?xml version="1.0" encoding="iso-8859-1"?><a><b>[E9]</b></a>|<?xml version="1.0" encoding="utf-16"?><a><b>[C3][A9]</b></a>|""",
        """a branch: [EF][BB][BF]<?xml version="1.0" encoding="utf-8"?>[CR][LF]<a>[CR][LF]  <b>[C3][A9]</b>[CR][LF]</a>|<?xml version="1.0" encoding="utf-16"?>[CR][LF]<a>[CR][LF]  <b>[C3][A9]</b>[CR][LF]</a>|""",
        """a branch by a note on its tree: [EF][BB][BF]<?xml version="1.0" encoding="utf-8"?><a><b>[C3][A9]</b></a>|<?xml version="1.0" encoding="utf-16"?>[CR][LF]<a>[CR][LF]  <b>[C3][A9]</b>[CR][LF]</a>|""",
        """an object: <?xml version="1.0" encoding="utf-8"?>[CR][LF]<ArrayOfInt>[CR][LF]  <int>1</int>[CR][LF]</ArrayOfInt>|<?xml version="1.0" encoding="utf-16"?>[CR][LF]<ArrayOfInt>[CR][LF]  <int>1</int>[CR][LF]</ArrayOfInt>|""",
        "an object with its spaces: 4 False 4 False",
        """data: <?xml version="1.0" standalone="yes"?>[CR][LF]<shop>[CR][LF]  <item>[CR][LF]    <name>pen</name>[CR][LF]  </item>[CR][LF]</shop>|<shop>[CR][LF]  <item>[CR][LF]    <name>pen</name>[CR][LF]  </item>[CR][LF]</shop>|""",
        """data by a mode: <?xml version="1.0" standalone="yes"?>[CR][LF]<diffgr:diffgram xmlns:msdata="urn:schemas-microsoft-com:xml-msdata" xmlns:diffgr="urn:schemas-microsoft-com:xml-diffgram-v1">[CR][LF]  <shop>[CR][LF]    <item diffgr:id="item1" msdata:rowOrder="0" diffgr:hasChanges="inserted">[CR][LF]      <name>pen</name>[CR][LF]    </item>[CR][LF]  </shop>[CR][LF]</diffgr:diffgram>|""",
        """a table: <?xml version="1.0" standalone="yes"?>[CR][LF]<shop>[CR][LF]  <item>[CR][LF]    <name>pen</name>[CR][LF]  </item>[CR][LF]</shop>|<shop>[CR][LF]  <item>[CR][LF]    <name>pen</name>[CR][LF]  </item>[CR][LF]</shop>|""",
        "data's schema: 16 False",
        "data's schema as a file: 16 False",
        "a table's schema as a file: 16 False",
        "JSON: [[CR][LF]  1[CR][LF]][[CR][LF]  1[CR][LF]]",
        "its own split: 3:one||two 2:one|[CR][LF]two 2:one|two 3:one||two 2:one|[CR][LF]two 5:one||||two",
        "its own replaced: one||two one||two one[CR][LF][CR][LF][CR][LF] a[CR][LF]b one[CR][CR][LF][CR][CR][LF]two",
        "its own looked into: 3 True True two",
        "a text box's: 2:a|b a$b",
        "a trace: True True True",
        "an exception's words: True False",
        """JSON of a library's: 3:{|  "a": 1|} {|  "a": 1|}""",
        "XML of a library's: 3:<a>|  <b />|</a>",
        "split: 1 1",
        "replaced: a[LF]b[LF]",
        "a value of two lines: 2",
        "looked into: -1 False False",
        "split by an end the app names: 1 3 a[LF]b[LF]",
        "to a program: one[CR][LF]two[CR][LF]three[CR][LF]four[CR][LF]5[CR][LF]6[CR][LF][CR][LF]",
        "to a program in time: one[CR][LF]",
        "to a program by a writer: one[CR][LF]two[CR][LF]",
        """messages to a program: Content-Length: 33[CR][LF][CR][LF]{"jsonrpc":"2.0","method":"exit"}Content-Length: 4[CR][LF][CR][LF]{[CR][LF]}""",
        "one writer: True True",
        "the console: True",
    ];
}
