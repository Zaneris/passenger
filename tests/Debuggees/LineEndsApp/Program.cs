using System.CodeDom.Compiler;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;
using VisualBasicFiles = Microsoft.VisualBasic.FileIO.FileSystem;

[assembly: SupportedOSPlatform("windows")]

if (args is ["input"])
{
    using MemoryStream given = new();
    Console.OpenStandardInput().CopyTo(given);
    Console.Write(Shown(given.ToArray()));
    return;
}

// What writes a line's end by itself.
string folder = args[0];
string file = folder + "\\lines.txt";
string end = Environment.NewLine;
Say("an end", Shown(end));
int number = 2;
Say("a builder", Shown(new StringBuilder().AppendLine().AppendLine("one").AppendLine($"{number}").AppendLine(CultureInfo.InvariantCulture, $"{number + 1.5}").ToString()));
StringBuilder built = new();
foreach (StringWriter writer in new[] { new StringWriter(), new StringWriter(built), new StringWriter(CultureInfo.InvariantCulture), new StringWriter(new StringBuilder(), CultureInfo.InvariantCulture) })
{
    writer.WriteLine("one");
    writer.WriteLine();
    Say("a text's writer", Shown(writer.ToString()));
}
using (StringWriter text = new())
using (IndentedTextWriter indented = new(text) { Indent = 1 })
{
    indented.WriteLine("one");
    indented.WriteLine("two");
    Say("an indented writer", Shown(text.ToString()));
}
Say("a stream's writer", Each(ToStream(to => new StreamWriter(to)), ToStream(to => new StreamWriter(to, Encoding.ASCII)), ToStream(to => new StreamWriter(to, Encoding.ASCII, 64)), ToStream(to => new StreamWriter(to, leaveOpen: true))));
Say("a file's writer", Written(() => new StreamWriter(file)) + Written(() => new StreamWriter(file, true)) + Written(() => new StreamWriter(file, false, Encoding.UTF8)) + Written(() => File.CreateText(file)) + Written(() => File.AppendText(file)));
Say("a file's own writer", Written(() => new FileInfo(file).CreateText()) + Written(() => new FileInfo(file).AppendText()));
Say("Visual Basic's writer", Written(() => VisualBasicFiles.OpenTextFileWriter(file, false, Encoding.ASCII)) + Written(() => VisualBasicFiles.OpenTextFileWriter(file, true)));
File.Delete(file);
using (TextWriterTraceListener traced = new(file, "file"))
{
    traced.WriteLine("one");
}
Say("a trace's file", Shown(File.ReadAllBytes(file)) + Streamed(to =>
{
    using TextWriterTraceListener traced = new(to);
    traced.WriteLine("two");
}));
File.WriteAllLines(file, ["one", "two"]);
File.AppendAllLines(file, ["three"]);
Say("all lines", Shown(File.ReadAllBytes(file)));
await File.WriteAllLinesAsync(file, ["one", "two"], Encoding.UTF8);
await File.AppendAllLinesAsync(file, ["é"]);
Say("all lines in time", Shown(File.ReadAllBytes(file)));
Say("all lines refused", $"{Refused(() => File.WriteAllLines(file, null!))} {Refused(() => File.WriteAllLines("", []))} {Refused(() => File.AppendAllLines(file, [], null!))} {Refused(() => File.WriteAllLines(folder + "\\none\\a.txt", []))}");
Say("ends replaced", Shown("a\nb\r\nc\rd".ReplaceLineEndings()));

// XML and JSON.
StringBuilder xml = new();
using (XmlWriter writer = XmlWriter.Create(xml, new XmlWriterSettings { Indent = true }))
{
    writer.WriteElementString("a", "b\nc");
}
using (StringWriter text = new(xml))
using (XmlWriter writer = XmlWriter.Create(text))
{
    writer.WriteElementString("a", "b\nc");
}
using (XmlWriter writer = XmlWriter.Create(xml))
{
    writer.WriteElementString("a", "b\nc");
}
Say("XML", Shown(xml.ToString()));
Say("XML to a stream", Streamed(to =>
{
    using XmlWriter writer = XmlWriter.Create(to);
    writer.WriteElementString("a", "b\nc");
}));
Say("XML to a file", InFile(path =>
{
    using XmlWriter writer = XmlWriter.Create(path);
    writer.WriteElementString("a", "b\nc");
}));
Say("XML's old writer", Streamed(to => Old(new XmlTextWriter(to, null))) + InFile(path => Old(new XmlTextWriter(path, Encoding.UTF8))));
XmlDocument document = new();
document.LoadXml("<?xml version=\"1.0\" encoding=\"iso-8859-1\"?><a><b c=\"é\"/><d>e</d></a>");
document.DocumentElement!.AppendChild(document.CreateElement("p", "f", string.Empty));
Say("a document", Each(InFile(path => document.Save(path)), Streamed(to => document.Save(to))));
Say("a document by a method kept", InFile(document.Save));
document.RemoveChild(document.FirstChild!);
document.PreserveWhitespace = true;
Say("a document as it is", InFile(path => document.Save(path)));
Say("a document that is empty", $"{Refused(() => new XmlDocument().Save(file))} {Refused(() => new XmlDocument().Save(Stream.Null))}");
XDocument tree = new(new XDeclaration("1.0", "iso-8859-1", null), new XElement("a", new XElement("b", "é")));
Say("a tree", Each(InFile(path => tree.Save(path)), Streamed(to => tree.Save(to))) + InText(to => tree.Save(to)));
Say("a tree on one line", Each(InFile(path => tree.Save(path, SaveOptions.DisableFormatting)), Streamed(to => tree.Save(to, SaveOptions.DisableFormatting))) + InText(to => tree.Save(to, SaveOptions.DisableFormatting)));
XElement branch = tree.Root!;
Say("a branch", Each(InFile(path => branch.Save(path)), Streamed(to => branch.Save(to))) + InText(to => branch.Save(to)));
tree.AddAnnotation(SaveOptions.DisableFormatting);
Say("a branch by a note on its tree", InFile(path => branch.Save(path)) + InText(to => branch.Save(to, SaveOptions.None)));
XmlSerializer serializer = new(typeof(List<int>));
XmlSerializerNamespaces none = new([XmlQualifiedName.Empty]);
Say("an object", Streamed(to => serializer.Serialize(to, new List<int> { 1 }, none)) + InText(to => serializer.Serialize(to, new List<int> { 1 }, none)));
Say("an object with its spaces", $"{Counted(Streamed(to => serializer.Serialize(to, new List<int> { 1 })))} {Counted(InText(to => serializer.Serialize(to, new List<int> { 1 })))}");
DataSet data = new("shop");
DataTable table = data.Tables.Add("item");
table.Columns.Add("name", typeof(string));
table.Rows.Add("pen");
Say("data", InFile(path => data.WriteXml(path)) + Each(Streamed(to => data.WriteXml(to)), Streamed(to => data.WriteXml(to, XmlWriteMode.IgnoreSchema)), Shown(data.GetXml()) + "|"));
Say("data by a mode", InFile(path => data.WriteXml(path, XmlWriteMode.DiffGram)));
Say("a table", Each(InFile(path => table.WriteXml(path)), InFile(path => table.WriteXml(path, true)), InFile(path => table.WriteXml(path, XmlWriteMode.IgnoreSchema)), InFile(path => table.WriteXml(path, XmlWriteMode.IgnoreSchema, false)))
    + Each(Streamed(to => table.WriteXml(to)), Streamed(to => table.WriteXml(to, XmlWriteMode.IgnoreSchema))));
Say("data's schema", Counted(Shown(data.GetXmlSchema())));
Say("data's schema as a file", Counted(InFile(path => data.WriteXmlSchema(path))));
Say("a table's schema as a file", Counted(Each(InFile(path => table.WriteXmlSchema(path)), InFile(path => table.WriteXmlSchema(path, false)))));
Say("JSON", Shown(JsonSerializer.Serialize(new[] { 1 }, new JsonSerializerOptions { WriteIndented = true }) + JsonSerializer.Serialize(new[] { 1 }, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true })));

// The app's own text read again.
string own = new StringBuilder().AppendLine("one").AppendLine().Append("two").ToString();
Say("its own split", $"{Parts(own.Split(end))} {Parts(own.Split(end, 2))} {Parts(own.Split(end, StringSplitOptions.RemoveEmptyEntries))} {Parts(own.Split([end], StringSplitOptions.None))} {Parts(own.Split([";", end], 2, StringSplitOptions.None))} {Parts(own.Split(end.ToCharArray()))}");
Say("its own replaced", $"{own.Replace(end, "|")} {own.Replace(end, "|", StringComparison.Ordinal)} {Shown(own.Replace("two", end))} {Shown("a\nb".Replace("\n", end))} {Shown(own.Replace("\n", end))}");
Say("its own looked into", $"{own.IndexOf(end, StringComparison.Ordinal)} {own.Contains(end)} {(own + end).EndsWith(end, StringComparison.Ordinal)} {own[(own.LastIndexOf(end, StringComparison.Ordinal) + end.Length)..]}");
Say("a text box's", $"{Parts("a\r\nb".Split(end))} {"a\r\nb".Replace(end, "$")}");

// Text of .NET's own.
Exception thrown = Thrown();
Say("a trace", $"{thrown.StackTrace!.Split(end).All(line => line.StartsWith("   ", StringComparison.Ordinal))} {thrown.StackTrace.IndexOf(end, StringComparison.Ordinal) > 0} {Environment.StackTrace.Contains(end)}");
Say("an exception's words", $"{thrown.ToString().Split(end).Length == thrown.StackTrace.Split(end).Length + 1} {thrown.ToString().Replace(end, "").Contains('\n')}");
string json = new JsonObject { ["a"] = 1 }.ToString();
Say("JSON of a library's", $"{Parts(json.Split(end))} {json.Replace(end, "|")}");
Say("XML of a library's", Parts(new XElement("a", new XElement("b")).ToString().Split(end)));

// A text from another system. What looks for a place in it finds none, as on Windows, as an app counts on from there by two letters.
File.WriteAllText(file, "a\nb\n");
string foreign = File.ReadAllText(file);
Say("split", $"{foreign.Split(end).Length} {foreign.Split([end], StringSplitOptions.RemoveEmptyEntries).Length}");
Say("replaced", Shown(foreign.Replace(end, "|")));
Say("a value of two lines", $"{"a;\"b\nc\"\r\nd".Split(end).Length}");
Say("looked into", $"{foreign.IndexOf(end, StringComparison.Ordinal)} {foreign.Contains(end)} {foreign.EndsWith(end, StringComparison.Ordinal)}");
Say("split by an end the app names", $"{foreign.Split("\r\n").Length} {foreign.Split('\n').Length} {Shown(foreign.Replace("\r\n", "|"))}");

// What goes to a program, and to the console.
ProcessStartInfo starts = new(Environment.ProcessPath!) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
{
    starts.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
}
starts.ArgumentList.Add("input");
Say("to a program", ToProgram(program =>
{
    program.StandardInput.Write("one" + end);
    program.StandardInput.WriteLine("two" + end + "three");
    program.StandardInput.Write(("four" + end).ToCharArray());
    program.StandardInput.Write("{0}" + end, 5);
    program.StandardInput.WriteLine(6);
    program.StandardInput.WriteLine();
}));
Say("to a program in time", ToProgram(program => program.StandardInput.WriteAsync("one" + end).Wait()));
Say("to a program by a writer", ToProgram(program =>
{
    using StreamWriter writer = new(program.StandardInput.BaseStream, leaveOpen: true);
    writer.Write("one" + end);
    writer.WriteLine("two");
}));
Say("messages to a program", ToProgram(program =>
{
    foreach (string body in new[] { "{\"jsonrpc\":\"2.0\",\"method\":\"exit\"}", "{\r\n}" })
    {
        program.StandardInput.Write($"Content-Length: {body.Length}{end}{end}");
        program.StandardInput.Write(body);
    }
}));
string same = string.Empty;
ToProgram(program => same = $"{ReferenceEquals(program.StandardInput, program.StandardInput)} {program.StandardInput.AutoFlush}");
Say("one writer", same);
Say("the console", $"{Console.Out.NewLine == (OperatingSystem.IsWindows() ? "\r\n" : "\n")}");

string ToProgram(Action<Process> write)
{
    using Process program = Process.Start(starts)!;
    write(program);
    program.StandardInput.Close();
    string read = program.StandardOutput.ReadToEnd();
    program.WaitForExit();
    return read;
}

string Written(Func<StreamWriter> open)
{
    using (StreamWriter writer = open())
    {
        writer.WriteLine("one");
    }
    return Shown(File.ReadAllBytes(file)) + "|";
}

// What each of several calls made, once where all made the same.
static string Each(params string[] made) => string.Concat(made.Distinct());

static string Counted(string shown) => $"{shown.Split("[CR][LF]").Length} {shown.Replace("[CR][LF]", string.Empty).Contains("[LF]")}";

static string ToStream(Func<Stream, StreamWriter> open) => Streamed(to =>
{
    StreamWriter writer = open(to);
    writer.WriteLine("one");
    writer.Flush();
});

string InFile(Action<string> write)
{
    write(file);
    return Shown(File.ReadAllBytes(file)) + "|";
}

static string InText(Action<TextWriter> write)
{
    StringWriter text = new();
    write(text);
    return Shown(text.ToString()) + "|";
}

static string Streamed(Action<Stream> write)
{
    MemoryStream stream = new();
    write(stream);
    return Shown(stream.ToArray()) + "|";
}

static void Old(XmlTextWriter writer)
{
    writer.Formatting = Formatting.Indented;
    writer.WriteStartDocument();
    writer.WriteStartElement("a");
    writer.WriteElementString("b", "c");
    writer.WriteEndDocument();
    writer.Close();
}

static Exception Thrown()
{
    try
    {
        return Deeper();
    }
    catch (InvalidOperationException thrown)
    {
        return thrown;
    }
}

static Exception Deeper() => throw new InvalidOperationException("no");

static string Refused(Action does)
{
    try
    {
        does();
        return "done";
    }
    catch (Exception refused) when (refused is ArgumentException or IOException or XmlException)
    {
        return refused.GetType().Name;
    }
}

static string Parts(string[] parts) => Shown($"{parts.Length}:{string.Join('|', parts)}");

// Every byte that isn't a plain letter by its number, so that what is said is one line in any system's letters.
static string Shown(object of)
{
    byte[] bytes = of as byte[] ?? Encoding.UTF8.GetBytes((string)of);
    return string.Concat(bytes.Select(each => each switch { 13 => "[CR]", 10 => "[LF]", >= 32 and < 127 => ((char)each).ToString(), _ => $"[{each:X2}]" }));
}

static void Say(string what, string said) => Console.WriteLine($"{what}: {said}");
