using System.Runtime.Versioning;
using System.Xml.Linq;
using Microsoft.VisualBasic;
using Asked = Microsoft.VisualBasic.FileIO.FileSystem;

[assembly: SupportedOSPlatform("windows")]

// Every path as an app written for Windows has it. The folder it writes in is given, as a person's setting is.
string folder = args[0];
string beside = AppContext.BaseDirectory.TrimEnd('/', '\\');
Say("beside it", File.ReadAllText(beside + "\\images\\LOGO.TXT").Trim());
Say("there", File.Exists(beside + @"\Images\none.txt"));

Directory.CreateDirectory(folder + "\\Made\\Deep");
File.WriteAllText(folder + @"\Made\one.txt", "one");
using (StreamWriter writer = new(folder + "\\made\\DEEP\\two.TXT"))
{
    writer.Write("two");
}
FileInfo two = new(folder + "\\Made\\Deep\\two.txt");
Say("two", $"{two.Exists} {two.Length}");
new XDocument(new XElement("settings", new XAttribute("last", @"C:\Not\A\File"))).Save(folder + "\\settings.xml");
Say("a text that looks like a path", XDocument.Load(folder + "\\Settings.xml").Root!.Attribute("last")!.Value);

string made = folder + "\\Made";
Say("found", string.Join(", ", Directory.GetFiles(made, "*.txt", SearchOption.AllDirectories).Select(each => each.Replace(made + "\\", string.Empty)).Order(StringComparer.Ordinal)));
// A drive, or on Windows a folder standing for one: nothing of this is to be written on the machine's own.
string drive = args[1];
Directory.CreateDirectory(drive + "\\Data");
File.WriteAllText(drive + "\\data\\list.csv", "a;b");
Say("on the drive", string.Join(", ", Directory.EnumerateFiles(drive + "\\Data", "*.CSV").Select(each => each == drive + "\\Data\\list.csv")));
FileInfo listed = new(drive + "\\data\\LIST.csv");
Directory.SetCurrentDirectory(drive + "\\Data");
Say("shown as it was given", $"{listed.FullName.StartsWith(drive, StringComparison.Ordinal)} {Environment.CurrentDirectory == drive + "\\Data"} {Path.GetFullPath("list.csv") == drive + "\\Data\\list.csv"}");
Say("its name", Path.GetFileName(@"C:\Data\list.csv"));
Say("names", string.Join(", ", new[] { @"a\b.txt", @"C:\c.txt" }.Select(each => Path.GetFileNameWithoutExtension(each))));
Say("together", Path.Combine(@"C:\Data", "list.csv"));

// A name may change in letter case alone.
Directory.CreateDirectory(drive + "\\Cases\\Inner");
File.WriteAllText(drive + "\\Cases\\one.txt", "one");
File.Move(drive + "\\Cases\\one.txt", drive + "\\Cases\\One.txt");
string moved = Names("Cases");
new FileInfo(drive + "\\Cases\\one.txt").MoveTo(drive + "\\cases\\ONE.txt");
moved += $"; {Names("Cases")}";
Directory.Move(drive + "\\Cases\\Inner", drive + "\\Cases\\INNER");
moved += $"; {Names("Cases")}";
new DirectoryInfo(drive + "\\Cases\\INNER").MoveTo(drive + "\\Cases\\inner");
Say("in letter case alone", $"{moved}; {Names("Cases")}");
// A drive is there once something is on it, and asking puts nothing there.
Say("a drive with nothing on it", $"{Directory.Exists(@"Q:\")} {File.Exists(@"Q:\a.txt")}");
if (!OperatingSystem.IsWindows())
{
    Say("a file put on it", Refused<DirectoryNotFoundException>(() => File.WriteAllText(@"Q:\a.txt", "a")));
    Directory.CreateDirectory(@"Q:\Backups");
    Say("once a folder was", $"{Directory.Exists(@"Q:\")} {Directory.Exists(@"C:\")}");

    // A new home, where a person has none of the folders Windows makes for them: each is told, and made only for a file.
    string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
    Say("a new person's folders", $"{Path.IsPathRooted(documents)} {Directory.Exists(documents)} {Directory.GetFiles(documents).Length} {Directory.Exists(desktop)} {Microsoft.VisualBasic.FileIO.SpecialDirectories.MyDocuments == documents}");
    Say("nothing read there", Refused<IOException>(() => File.ReadAllText(Path.Combine(documents, "kept.txt"))));
    File.WriteAllText(Path.Combine(documents, "kept.txt"), "kept");
    Say("a file kept there", $"{Directory.GetFiles(documents).Length} {File.ReadAllText(Path.Combine(documents, "kept.txt"))}");
}

// Visual Basic's own calls.
FileSystem.MkDir(drive + "\\Old");
Asked.WriteAllText(drive + "\\Old\\First.TXT", "first", append: false);
FileSystem.FileCopy(drive + "\\old\\first.txt", drive + "\\Old\\second.txt");
FileSystem.Rename(drive + "\\Old\\second.txt", drive + "\\Old\\Third.txt");
Say("one after another", $"{FileSystem.Dir(drive + "\\Old\\*.txt")}, {FileSystem.Dir()}, {FileSystem.Dir() is null}");
Say("none", FileSystem.Dir(drive + "\\Old\\*.doc").Length);
Say("Visual Basic found", string.Join(", ", Asked.GetFiles(drive + "\\Old", Microsoft.VisualBasic.FileIO.SearchOption.SearchTopLevelOnly, "*.TXT").Select(each => each.Replace(drive, string.Empty)).Order(StringComparer.Ordinal)));
FileSystem.Kill(drive + "\\OLD\\third.txt");
Say("left", $"{Asked.FileExists(drive + "\\Old\\Third.txt")} {FileSystem.FileLen(drive + "\\Old\\FIRST.txt")} {Asked.GetName(drive + "\\Old\\First.TXT")} {Asked.GetParentPath(drive + "\\Old") == drive}");

foreach (string each in (string[])["a.tmp", "B.TMP", "c.txt"])
{
    File.WriteAllText(drive + "\\Cases\\" + each, each);
}
FileSystem.Kill(drive + "\\Cases\\*.Tmp");
FileSystem.Rename(drive + "\\Cases\\c.txt", drive + "\\Cases\\C.txt");
Say("killed by a pattern", $"{Names("Cases")}; {Refused<FileNotFoundException>(() => FileSystem.Kill(drive + "\\Cases\\*.tmp"))}");
Say("a name that is taken", Refused<IOException>(() => Asked.RenameFile(drive + "\\Cases\\C.txt", "one.TXT")));

string Names(string below) => string.Join(", ", new DirectoryInfo(drive + "\\" + below).GetFileSystemInfos().Select(each => each.Name).Order(StringComparer.Ordinal));

static string Refused<T>(Action asked) where T : Exception
{
    try
    {
        asked();
        return "done";
    }
    catch (T)
    {
        return "refused";
    }
}

static void Say(string what, object said) => Console.WriteLine($"{what}: {said}");
