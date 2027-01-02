using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO.Enumeration;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.VisualBasic;
using Microsoft.VisualBasic.FileIO;
using Asked = Microsoft.VisualBasic.FileIO.FileSystem;
using Old = Microsoft.VisualBasic.FileSystem;
using SearchOption = Microsoft.VisualBasic.FileIO.SearchOption;

namespace Passenger.WindowsForms;

/// <summary>Visual Basic's own calls that take a path: those it has had since before .NET (<c>Dir</c>, <c>Kill</c>) and those of
/// <c>FileIO.FileSystem</c>. Each is the call it is marked for, asked of where the path is here (<see cref="Here"/>).</summary>
[DebuggerNonUserCode]
public static class VisualBasicFiles
{
    [InsteadOf(typeof(Old), nameof(Old.ChDir))]
    public static void ChDir(string path) => Old.ChDir(Here.At(path));

    [InsteadOf(typeof(Old), nameof(Old.FileCopy))]
    public static void FileCopy(string source, string destination) => Old.FileCopy(Here.At(source), Here.Into(destination));

    [InsteadOf(typeof(Old), nameof(Old.FileDateTime))]
    public static DateTime FileDateTime(string pathName) => Old.FileDateTime(Here.At(pathName));

    [InsteadOf(typeof(Old), nameof(Old.FileLen))]
    public static long FileLen(string pathName) => Old.FileLen(Here.At(pathName));

    [InsteadOf(typeof(Old), nameof(Old.GetAttr))]
    public static FileAttribute GetAttr(string pathName) => Old.GetAttr(Here.At(pathName));

    [InsteadOf(typeof(Old), nameof(Old.Kill))]
    public static void Kill(string pathName)
    {
        ReadOnlySpan<char> name = WindowsPath.GetFileName(pathName);
        if (OperatingSystem.IsWindows() || !name.ContainsAny('*', '?'))
        {
            Old.Kill(Here.At(pathName));
            return;
        }
        string folder = WindowsPath.GetDirectoryName(pathName) ?? string.Empty;
        const FileAttributes Passed = FileAttributes.Hidden | FileAttributes.System;
        FileInfo[] files = [.. new DirectoryInfo(Here.At(folder.Length == 0 ? "." : folder)).GetFiles(name.ToString(), Here.Options()).Where(each => (each.Attributes & Passed) == 0)];
        foreach (FileInfo each in files)
        {
            Old.Kill(each.FullName);
        }
        if (files.Length == 0)
        {
            // Said as Visual Basic says it.
            Old.Kill(Here.At(pathName));
        }
    }

    [InsteadOf(typeof(Old), nameof(Old.MkDir))]
    public static void MkDir(string path) => Old.MkDir(Here.At(path));

    [InsteadOf(typeof(Old), nameof(Old.RmDir))]
    public static void RmDir(string path) => Old.RmDir(Here.At(path));

    [InsteadOf(typeof(Old), nameof(Old.SetAttr))]
    public static void SetAttr(string pathName, FileAttribute attributes) => Old.SetAttr(Here.At(pathName), attributes);

    [InsteadOf(typeof(Old), nameof(Old.CurDir))]
    public static string CurDir() => Here.Shown(Old.CurDir());

    /// <summary>What the last <see cref="Dir(string, FileAttribute)"/> of each assembly found on this thread and <see cref="Dir()"/> has yet to tell it, as Visual Basic keeps them apart.</summary>
    [ThreadStatic]
    private static Dictionary<Assembly, Queue<string>>? found;

    /// <summary>The name of the first file, or folder where they are asked for, that the path's last part is a pattern of; empty where the
    /// folder has nothing of it, and null where it has but none that was asked for.</summary>
    [InsteadOf(typeof(Old), nameof(Old.Dir))]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string? Dir(string pathName, FileAttribute attributes) => DirOf(Assembly.GetCallingAssembly(), pathName, attributes);

    private static string? DirOf(Assembly asks, string pathName, FileAttribute attributes)
    {
        if (OperatingSystem.IsWindows())
        {
            return Old.Dir(pathName, attributes);
        }
        if (attributes == FileAttribute.Volume)
        {
            throw new PlatformNotSupportedException();
        }
        string folder = WindowsPath.GetDirectoryName(pathName) ?? pathName, name = WindowsPath.GetFileName(pathName).ToString();
        DirectoryInfo within = new(Here.At(folder.Length == 0 ? "." : folder));
        if (!within.Exists)
        {
            // What was asked before goes on, as on Windows.
            return string.Empty;
        }
        const FileAttributes Apart = FileAttributes.Hidden | FileAttributes.System | FileAttributes.Directory;
        FileSystemInfo[] alike = within.GetFileSystemInfos(name is "" or "." ? "*" : name, Here.Options());
        (found ??= [])[asks] = new Queue<string>(alike.Where(each => (each.Attributes & Apart) == 0 || (each.Attributes & (FileAttributes)attributes) != 0).Select(each => each.Name).Order(StringComparer.OrdinalIgnoreCase));
        return alike.Length == 0 ? string.Empty : NextOf(asks);
    }

    /// <summary>The next name; null after the last, and refused after that.</summary>
    [InsteadOf(typeof(Old), nameof(Old.Dir))]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string? Dir() => NextOf(Assembly.GetCallingAssembly());

    private static string? NextOf(Assembly asks)
    {
        if (OperatingSystem.IsWindows())
        {
            return Old.Dir();
        }
        if (found?.GetValueOrDefault(asks) is not { } left)
        {
            throw new ArgumentException(null);
        }
        if (left.TryDequeue(out string? next))
        {
            return next;
        }
        found.Remove(asks);
        return null;
    }

    /// <summary>A file or a folder under another name or in another folder, one that is there never written over.</summary>
    [InsteadOf(typeof(Old), nameof(Old.Rename))]
    public static void Rename(string oldPath, string newPath)
    {
        if (OperatingSystem.IsWindows())
        {
            Old.Rename(oldPath, newPath);
            return;
        }
        string from = Here.At(oldPath), to = Here.To(oldPath, newPath);
        if (Directory.Exists(from))
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to);
        }
    }

    [InsteadOf(typeof(Asked), nameof(Asked.CopyDirectory))]
    public static void CopyDirectory(string sourceDirectoryName, string destinationDirectoryName) => Asked.CopyDirectory(Here.At(sourceDirectoryName), Here.At(destinationDirectoryName));

    [InsteadOf(typeof(Asked), nameof(Asked.CopyDirectory))]
    public static void CopyDirectory(string sourceDirectoryName, string destinationDirectoryName, bool overwrite) => Asked.CopyDirectory(Here.At(sourceDirectoryName), Here.At(destinationDirectoryName), overwrite);

    [InsteadOf(typeof(Asked), nameof(Asked.CopyFile))]
    public static void CopyFile(string sourceFileName, string destinationFileName) => Asked.CopyFile(Here.At(sourceFileName), Here.Into(destinationFileName));

    [InsteadOf(typeof(Asked), nameof(Asked.CopyFile))]
    public static void CopyFile(string sourceFileName, string destinationFileName, bool overwrite) => Asked.CopyFile(Here.At(sourceFileName), Here.Into(destinationFileName), overwrite);

    [InsteadOf(typeof(Asked), nameof(Asked.CreateDirectory))]
    public static void CreateDirectory(string directory) => Asked.CreateDirectory(Here.At(directory));

    [InsteadOf(typeof(Asked), nameof(Asked.DeleteDirectory))]
    public static void DeleteDirectory(string directory, DeleteDirectoryOption onDirectoryNotEmpty) => Asked.DeleteDirectory(Here.At(directory), onDirectoryNotEmpty);

    [InsteadOf(typeof(Asked), nameof(Asked.DeleteFile))]
    public static void DeleteFile(string file) => Asked.DeleteFile(Here.At(file));

    [InsteadOf(typeof(Asked), nameof(Asked.DirectoryExists))]
    public static bool DirectoryExists(string directory) => Asked.DirectoryExists(Here.At(directory));

    [InsteadOf(typeof(Asked), nameof(Asked.FileExists))]
    public static bool FileExists(string file) => Asked.FileExists(Here.At(file));

    [InsteadOf(typeof(Asked), nameof(Asked.GetDirectoryInfo))]
    public static DirectoryInfo GetDirectoryInfo(string directory) => Asked.GetDirectoryInfo(Here.At(directory));

    [InsteadOf(typeof(Asked), nameof(Asked.GetFileInfo))]
    public static FileInfo GetFileInfo(string file) => Asked.GetFileInfo(Here.At(file));

    [InsteadOf(typeof(Asked), nameof(Asked.MoveDirectory))]
    public static void MoveDirectory(string sourceDirectoryName, string destinationDirectoryName) => Asked.MoveDirectory(Here.At(sourceDirectoryName), Here.At(destinationDirectoryName));

    [InsteadOf(typeof(Asked), nameof(Asked.MoveDirectory))]
    public static void MoveDirectory(string sourceDirectoryName, string destinationDirectoryName, bool overwrite) => Asked.MoveDirectory(Here.At(sourceDirectoryName), Here.At(destinationDirectoryName), overwrite);

    [InsteadOf(typeof(Asked), nameof(Asked.MoveFile))]
    public static void MoveFile(string sourceFileName, string destinationFileName) => Asked.MoveFile(Here.At(sourceFileName), Here.Into(destinationFileName));

    [InsteadOf(typeof(Asked), nameof(Asked.MoveFile))]
    public static void MoveFile(string sourceFileName, string destinationFileName, bool overwrite) => Asked.MoveFile(Here.At(sourceFileName), Here.Into(destinationFileName), overwrite);

    [InsteadOf(typeof(Asked), nameof(Asked.OpenTextFieldParser))]
    public static TextFieldParser OpenTextFieldParser(string file) => Asked.OpenTextFieldParser(Here.At(file));

    [InsteadOf(typeof(Asked), nameof(Asked.OpenTextFieldParser))]
    public static TextFieldParser OpenTextFieldParser(string file, int[] fieldWidths) => Asked.OpenTextFieldParser(Here.At(file), fieldWidths);

    [InsteadOf(typeof(Asked), nameof(Asked.OpenTextFieldParser))]
    public static TextFieldParser OpenTextFieldParser(string file, string[] delimiters) => Asked.OpenTextFieldParser(Here.At(file), delimiters);

    [InsteadOf(typeof(Asked), nameof(Asked.OpenTextFileReader))]
    public static StreamReader OpenTextFileReader(string file) => Asked.OpenTextFileReader(Here.At(file));

    [InsteadOf(typeof(Asked), nameof(Asked.OpenTextFileReader))]
    public static StreamReader OpenTextFileReader(string file, Encoding encoding) => Asked.OpenTextFileReader(Here.At(file), encoding);

    [InsteadOf(typeof(Asked), nameof(Asked.OpenTextFileWriter))]
    public static StreamWriter OpenTextFileWriter(string file, bool append) => LineEnds.Windows(Asked.OpenTextFileWriter(Here.Into(file), append));

    [InsteadOf(typeof(Asked), nameof(Asked.OpenTextFileWriter))]
    public static StreamWriter OpenTextFileWriter(string file, bool append, Encoding encoding) => LineEnds.Windows(Asked.OpenTextFileWriter(Here.Into(file), append, encoding));

    [InsteadOf(typeof(Asked), nameof(Asked.ReadAllBytes))]
    public static byte[] ReadAllBytes(string file) => Asked.ReadAllBytes(Here.At(file));

    [InsteadOf(typeof(Asked), nameof(Asked.ReadAllText))]
    public static string ReadAllText(string file) => Asked.ReadAllText(Here.At(file));

    [InsteadOf(typeof(Asked), nameof(Asked.ReadAllText))]
    public static string ReadAllText(string file, Encoding encoding) => Asked.ReadAllText(Here.At(file), encoding);

    [InsteadOf(typeof(Asked), nameof(Asked.RenameDirectory))]
    public static void RenameDirectory(string directory, string newName) => Asked.RenameDirectory(Here.At(directory), NameBeside(directory, newName));

    [InsteadOf(typeof(Asked), nameof(Asked.RenameFile))]
    public static void RenameFile(string file, string newName) => Asked.RenameFile(Here.At(file), NameBeside(file, newName));

    /// <summary>The new name of a file or folder: one that is taken in another letter case is given as that, for Visual Basic to refuse as it
    /// does on Windows.</summary>
    private static string NameBeside(string path, string newName) => OperatingSystem.IsWindows() || string.IsNullOrEmpty(path) || string.IsNullOrEmpty(newName) || newName.AsSpan().ContainsAny('/', WindowsPath.Separator) ? newName
        : Path.GetFileName(Here.At(Path.Join(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Here.At(path)))), newName)));

    [InsteadOf(typeof(Asked), nameof(Asked.WriteAllBytes))]
    public static void WriteAllBytes(string file, byte[] data, bool append) => Asked.WriteAllBytes(Here.Into(file), data, append);

    [InsteadOf(typeof(Asked), nameof(Asked.WriteAllText))]
    public static void WriteAllText(string file, string text, bool append) => Asked.WriteAllText(Here.Into(file), text, append);

    [InsteadOf(typeof(Asked), nameof(Asked.WriteAllText))]
    public static void WriteAllText(string file, string text, bool append, Encoding encoding) => Asked.WriteAllText(Here.Into(file), text, append, encoding);

    [InsteadOf(typeof(Asked), "get_CurrentDirectory")]
    public static string CurrentDirectory() => Here.Shown(Asked.CurrentDirectory);

    [InsteadOf(typeof(Asked), "set_CurrentDirectory")]
    public static void SetCurrentDirectory(string value) => Asked.CurrentDirectory = Here.At(value);

    [InsteadOf(typeof(Asked), nameof(Asked.CombinePath))]
    public static string CombinePath(string baseDirectory, string? relativePath) => Here.Shown(Asked.CombinePath(Here.At(baseDirectory), Here.Pattern(relativePath)));

    [InsteadOf(typeof(Asked), nameof(Asked.GetName))]
    public static string GetName(string path) => OperatingSystem.IsWindows() || !WindowsPath.IsWritten(path) ? Asked.GetName(path) : WindowsPath.GetFileName(path).ToString();

    [InsteadOf(typeof(Asked), nameof(Asked.GetParentPath))]
    public static string GetParentPath(string path) => Here.Shown(Asked.GetParentPath(Here.At(path)));

    [InsteadOf(typeof(Asked), nameof(Asked.GetDirectories))]
    public static ReadOnlyCollection<string> GetDirectories(string directory) => Shown(Asked.GetDirectories(Here.At(directory)));

    [InsteadOf(typeof(Asked), nameof(Asked.GetDirectories))]
    public static ReadOnlyCollection<string> GetDirectories(string directory, SearchOption searchType, string[] wildcards) =>
        OperatingSystem.IsWindows() ? Asked.GetDirectories(directory, searchType, wildcards) : Shown(Asked.GetDirectories(Here.At(directory), searchType), wildcards);

    [InsteadOf(typeof(Asked), nameof(Asked.GetFiles))]
    public static ReadOnlyCollection<string> GetFiles(string directory) => Shown(Asked.GetFiles(Here.At(directory)));

    [InsteadOf(typeof(Asked), nameof(Asked.GetFiles))]
    public static ReadOnlyCollection<string> GetFiles(string directory, SearchOption searchType, string[] wildcards) =>
        OperatingSystem.IsWindows() ? Asked.GetFiles(directory, searchType, wildcards) : Shown(Asked.GetFiles(Here.At(directory), searchType), wildcards);

    [InsteadOf(typeof(Asked), nameof(Asked.FindInFiles))]
    public static ReadOnlyCollection<string> FindInFiles(string directory, string containsText, bool ignoreCase, SearchOption searchType) =>
        Shown(Asked.FindInFiles(Here.At(directory), containsText, ignoreCase, searchType));

    [InsteadOf(typeof(Asked), nameof(Asked.FindInFiles))]
    public static ReadOnlyCollection<string> FindInFiles(string directory, string containsText, bool ignoreCase, SearchOption searchType, string[] fileWildcards) =>
        OperatingSystem.IsWindows() ? Asked.FindInFiles(directory, containsText, ignoreCase, searchType, fileWildcards)
            : Shown(Asked.FindInFiles(Here.At(directory), containsText, ignoreCase, searchType), fileWildcards);

    /// <summary>What a search answered, those whose names one of the patterns takes in any letter case, as the app shows them.</summary>
    private static ReadOnlyCollection<string> Shown(ReadOnlyCollection<string> answers, string[]? patterns = null)
    {
        string[] asked = [.. (patterns ?? []).Select(each => FileSystemName.TranslateWin32Expression(each))];
        return new([.. answers.Where(each => asked.Length == 0 || asked.Any(pattern => FileSystemName.MatchesWin32Expression(pattern, Path.GetFileName(each), ignoreCase: true))).Select(each => Here.Shown(each))]);
    }

    [InsteadOf(typeof(TextFieldParser), ".ctor")]
    public static TextFieldParser NewTextFieldParser(string path) => new(Here.At(path));

    [InsteadOf(typeof(TextFieldParser), ".ctor")]
    public static TextFieldParser NewTextFieldParser(string path, Encoding defaultEncoding) => new(Here.At(path), defaultEncoding);

    [InsteadOf(typeof(TextFieldParser), ".ctor")]
    public static TextFieldParser NewTextFieldParser(string path, Encoding defaultEncoding, bool detectEncoding) => new(Here.At(path), defaultEncoding, detectEncoding);
}
