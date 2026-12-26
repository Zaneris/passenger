using System.Runtime.Versioning;
using Microsoft.VisualBasic;
using Microsoft.VisualBasic.CompilerServices;
using NumberedFilesLibrary;

[assembly: SupportedOSPlatform("windows")]

// Every path as an app written for Windows has it.
string drive = args[0];
Directory.CreateDirectory(drive + "\\Data");
string list = drive + "\\Data\\list.txt", journal = drive + "\\Data\\journal.txt";

// Each assembly counts from one, and has a file of its own by it.
int number = FileSystem.FreeFile();
FileSystem.FileOpen(number, list, OpenMode.Output);
int theirs = Journal.Open(journal);
Say("numbers", $"{number} {theirs} {FileSystem.FreeFile()}");
FileSystem.PrintLine(number, "first");
Journal.Write(theirs, "theirs");
FileSystem.WriteLine(number, "a, b", 7, true, 1.5);
FileSystem.Print(number, "x", FileSystem.SPC(2), "y", FileSystem.TAB(10), "z");
FileSystem.PrintLine(number);
Say("where", $"{FileSystem.LOF(number)} {FileSystem.Seek(number)} {FileSystem.FileAttr(number)}");
Say("open twice", Refused(() => FileSystem.FileOpen(number, drive + "\\Data\\other.txt", OpenMode.Output)));
Say("its file by another number", Refused(() => FileSystem.FileOpen(9, list, OpenMode.Input)));
Say("its file by the library", Refused(() => Journal.Open(list, OpenMode.Input)));
FileSystem.FileClose();
Journal.Write(theirs, "still open");
Say("written", File.ReadAllText(list).Replace("\r\n", "|"));
Journal.CloseAll();
Say("theirs", File.ReadAllText(journal).Replace("\r\n", "|"));
Say("a number closed", Refused(() => FileSystem.PrintLine(number, "late")));

// Read again, in another letter case.
FileSystem.FileOpen(3, drive + "\\DATA\\LIST.txt", OpenMode.Input);
int read = Journal.Open(drive + "\\data\\Journal.TXT", OpenMode.Input);
string text = string.Empty;
int whole = 0;
bool flag = false;
double real = 0;
Say("a line", $"{FileSystem.LineInput(3)} {Journal.Read(read)}");
FileSystem.Input(3, ref text);
FileSystem.Input(3, ref whole);
FileSystem.Input(3, ref flag);
FileSystem.Input(3, ref real);
Say("values", $"{text} {whole} {flag} {real == 1.5}");
Say("some letters", $"{FileSystem.InputString(3, 4)}|{FileSystem.EOF(3)}|{FileSystem.LineInput(3)}|{FileSystem.EOF(3)}|{FileSystem.Loc(3)}");
FileSystem.Reset();
Say("closed by Reset", $"{Refused(() => FileSystem.EOF(3))} {Journal.Read(read)}");
Journal.CloseAll();

FileSystem.FileOpen(1, list, OpenMode.Append);
FileSystem.PrintLine(1, "last");
FileSystem.FileClose(1);
Say("added", File.ReadAllLines(list)[^1]);

// By records, and by bytes.
FileSystem.FileOpen(2, drive + "\\Data\\records.dat", OpenMode.Random, OpenAccess.ReadWrite, OpenShare.Shared, 16);
FileSystem.FilePut(2, "one", 1);
FileSystem.FilePut(2, 42, 3);
string kept = string.Empty;
int count = 0;
FileSystem.FileGet(2, ref kept, 1);
FileSystem.FileGet(2, ref count, 3);
Say("records", $"{kept} {count} {FileSystem.LOF(2)} {FileSystem.Loc(2)} {FileSystem.Seek(2)}");
Say("locked", Refused(() =>
{
    FileSystem.Lock(2, 1);
    FileSystem.Unlock(2, 1);
}));
FileSystem.FileClose(2);
FileSystem.FileOpen(2, drive + "\\Data\\records.dat", OpenMode.Binary, OpenAccess.Read);
byte one = 0;
FileSystem.FileGet(2, ref one, 3);
Say("a byte", $"{(char)one} {FileSystem.FileAttr(2)}");
FileSystem.FileClose(2);

// The whole of a file at once, as many an old program reads one.
FileSystem.FileOpen(1, list, OpenMode.Binary, OpenAccess.Read);
Say("the whole of it", FileSystem.InputString(1, (int)FileSystem.LOF(1)).Replace("\r\n", "|"));
FileSystem.FileClose(1);

// By a path below the folder worked in, and as a value.
FileSystem.ChDir(drive + "\\Data");
Action<int, string, OpenMode, OpenAccess, OpenShare, int> open = FileSystem.FileOpen;
FileSystem.FileOpen(4, "list.txt", OpenMode.Input);
Say("from the folder worked in", FileSystem.LineInput(4));
FileSystem.FileClose(4);
Say("as a value", Refused(() => open(5, list, OpenMode.Input, OpenAccess.Default, OpenShare.Default, -1)));
Say("then", Refused(() => FileSystem.LineInput(5)));
FileSystem.FileClose();

Say("no file", Refused(() => FileSystem.FileOpen(1, drive + "\\Data\\none.txt", OpenMode.Input)));
Say("no folder", Refused(() => FileSystem.FileOpen(1, drive + "\\None\\a.txt", OpenMode.Output)));
Say("no name", Refused(() => FileSystem.FileOpen(1, string.Empty, OpenMode.Input)));
Say("no such number", Refused(() => FileSystem.FileOpen(600, list, OpenMode.Input)));
Say("numbers after all", $"{FileSystem.FreeFile()} {Refused(() => FileSystem.Kill(list))} {File.Exists(list)}");

// Opened and closed by calls that are the last of their methods.
Journal.OpenLast(1, journal, OpenMode.Input, OpenAccess.Default, OpenShare.Default, -1);
Say("opened last", $"{Refused(() => FileSystem.LineInput(1))} {Refused(() => Journal.Read(1))}");
Journal.CloseLast([1]);
Say("closed last", Refused(() => Journal.Read(1)));
Journal.CloseAll();

// Each thread has numbers of its own.
FileSystem.FileOpen(1, journal, OpenMode.Input);
Thread beside = new(() => Say("on another thread", $"{FileSystem.FreeFile()} {Refused(() => FileSystem.LineInput(1))}"));
beside.Start();
beside.Join();
FileSystem.FileClose(1);

static void Say(string what, object said) => Console.WriteLine($"{what}: {said}");

static string Refused(Action asked)
{
    try
    {
        asked();
        return "done";
    }
    catch (Exception e)
    {
        // As a Catch or an On Error of Visual Basic's has its number.
        ProjectData.SetProjectError(e);
        int said = Information.Err().Number;
        ProjectData.ClearProjectError();
        return $"{e.GetType().Name} {said}";
    }
}
