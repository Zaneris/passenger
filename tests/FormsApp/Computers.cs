using System.Text;
using Microsoft.VisualBasic;
using Microsoft.VisualBasic.Devices;
using Microsoft.VisualBasic.FileIO;
using Files = Microsoft.VisualBasic.FileIO.FileSystem;
using Numbered = Microsoft.VisualBasic.FileSystem;
using SearchOption = Microsoft.VisualBasic.FileIO.SearchOption;

namespace FormsApp;

/// <summary>Visual Basic's two ways to the same files, My.Computer.FileSystem, which is in an assembly of Windows Forms' own, and FileIO.FileSystem,
/// and its files by number, each given paths written for Windows.</summary>
internal static class Computers
{
    /// <summary>What the program is given to say them.</summary>
    public const string Asked = "computer";

    private const string Folder = @"C:\Shop";

    public static void Say()
    {
        Microsoft.VisualBasic.MyServices.FileSystemProxy mine = new Computer().FileSystem;
        Files.CreateDirectory(Folder + @"\Data\Old");
        Files.WriteAllText(Folder + @"\Data\Prices.txt", "tea;3\ncake;4\n", append: false);
        Files.WriteAllText(Folder + @"\Data\Old\Names.txt", "Ann", append: false);

        // What each finds, in another letter case than the files have.
        const string Data = @"C:\shop\DATA";
        Same("a file", mine.FileExists(Data + @"\prices.TXT"), Files.FileExists(Data + @"\prices.TXT"), true);
        Same("a folder", mine.DirectoryExists(Data + @"\OLD"), Files.DirectoryExists(Data + @"\OLD"), true);
        Same("none", mine.FileExists(Data + @"\none.txt"), Files.FileExists(Data + @"\none.txt"), false);
        Same("its text", mine.ReadAllText(Data + @"\prices.txt"), Files.ReadAllText(Data + @"\prices.txt"), "tea;3\ncake;4\n");
        // With the three bytes Visual Basic begins a text with.
        Same("its bytes", mine.ReadAllBytes(Data + @"\prices.txt").Length, Files.ReadAllBytes(Data + @"\prices.txt").Length, 16);
        Same("files", Told(mine.GetFiles(Folder, SearchOption.SearchAllSubDirectories, "*.TXT")), Told(Files.GetFiles(Folder, SearchOption.SearchAllSubDirectories, "*.TXT")), @"C:\Shop\Data\Old\Names.txt, C:\Shop\Data\Prices.txt");
        Same("folders", Told(mine.GetDirectories(Folder)), Told(Files.GetDirectories(Folder)), @"C:\Shop\Data");
        Same("files that hold a word", Told(mine.FindInFiles(Folder, "CAKE", true, SearchOption.SearchAllSubDirectories)), Told(Files.FindInFiles(Folder, "CAKE", true, SearchOption.SearchAllSubDirectories)), @"C:\Shop\Data\Prices.txt");
        Same("what is said of a file", mine.GetFileInfo(Folder + @"\Data\Prices.txt").Length, Files.GetFileInfo(Folder + @"\Data\Prices.txt").Length, 16L);
        Same("the folder above", mine.GetParentPath(Folder + @"\Data"), Files.GetParentPath(Folder + @"\Data"), Folder);
        Same("together", mine.CombinePath(Folder, "Data"), Files.CombinePath(Folder, "Data"), Folder + @"\Data");
        using (TextFieldParser parser = mine.OpenTextFieldParser(Data + @"\prices.txt", ";"))
        {
            Same("fields", string.Join('|', parser.ReadFields()!), "tea|3", "tea|3");
        }
        mine.CurrentDirectory = Data;
        Same("the folder worked in", mine.CurrentDirectory.ToUpperInvariant(), Files.CurrentDirectory.ToUpperInvariant(), Folder.ToUpperInvariant() + @"\DATA");

        // What My.Computer makes and moves is where the other finds it.
        mine.WriteAllText(Folder + @"\Data\New.txt", "new", append: false);
        mine.CopyFile(Folder + @"\Data\New.txt", Folder + @"\Made\Copied.txt");
        mine.MoveFile(Folder + @"\data\new.txt", Folder + @"\Made\Moved.txt");
        mine.RenameFile(Folder + @"\Made\Moved.txt", "Named.txt");
        mine.CopyDirectory(Folder + @"\Data\Old", Folder + @"\Made\Old");
        mine.RenameDirectory(Folder + @"\Made\Old", "Older");
        mine.MoveDirectory(Folder + @"\Made\Older", Folder + @"\Oldest");
        mine.DeleteFile(Folder + @"\MADE\copied.txt");
        mine.DeleteDirectory(Folder + @"\data\OLD", DeleteDirectoryOption.DeleteAllContents);
        using (StreamWriter writer = mine.OpenTextFileWriter(Folder + @"\Oldest\Log.txt", append: true, Encoding.ASCII))
        {
            writer.Write("log");
        }
        Same("made", Told(mine.GetFiles(Folder, SearchOption.SearchAllSubDirectories)), Told(Files.GetFiles(Folder, SearchOption.SearchAllSubDirectories)),
            @"C:\Shop\Data\Prices.txt, C:\Shop\Made\Named.txt, C:\Shop\Oldest\Log.txt, C:\Shop\Oldest\Names.txt");

        int number = Numbered.FreeFile();
        Numbered.FileOpen(number, @"C:\shop\OLDEST\log.TXT", OpenMode.Input);
        Same("by a number", Numbered.LineInput(number), "log", "log");
        Numbered.FileClose(number);

        // What Windows Forms writes itself goes in a person's own folders as well, in a home that hasn't them yet.
        string picture = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "dot.png"), note = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "note.txt");
        using (Bitmap dot = new(2, 2))
        {
            dot.Save(picture);
        }
        using (RichTextBox box = new() { Text = "one\ntwo" })
        {
            // One without its window saves nothing, on Windows too.
            _ = box.Handle;
            box.SaveFile(note, RichTextBoxStreamType.PlainText);
        }
        Same("a picture saved", File.Exists(picture), File.Exists(picture), true);
        Same("a text saved", File.ReadAllText(note), File.ReadAllText(note), "one\r\ntwo");
        Program.Say("computer end");
    }

    private static string Told(IEnumerable<string> paths) => string.Join(", ", paths.Order(StringComparer.Ordinal));

    private static void Same(string what, object mine, object theirs, object expected)
    {
        if (!mine.Equals(expected) || !theirs.Equals(expected))
        {
            Program.Say($"computer: {what} is {mine} by My.Computer and {theirs} by FileIO.FileSystem, where it is {expected}");
        }
    }
}
