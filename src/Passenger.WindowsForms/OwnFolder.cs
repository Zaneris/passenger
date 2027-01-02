using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Passenger.WindowsForms;

/// <summary>The folder an app takes for its own where it may not write in the one it lies in: a Mac's NAME.app, which the next version replaces whole and whose seal a file
/// written into it breaks, or a folder that is another's on Linux. Many an app keeps its settings, a log or its database beside itself, so it has a folder of the person's
/// in its place, with what its publish put beside it (<see cref="BesideFiles"/>), and is told that one in every way it can ask where it lies.</summary>
[DebuggerNonUserCode]
public static class OwnFolder
{
    /// <summary>AppContext's name for the folder the app lies in and the one it takes for that (two strings, each with the separator after it), where they are two.</summary>
    private const string FoldersData = "Passenger.Forms.Folders";

    private const string Bundled = ".app/Contents/";

    private static (string Lies, string Takes)? Folders => AppContext.GetData(FoldersData) is string[] and [var lies, var takes] ? (lies, takes) : null;

    /// <summary>The app's program by the path the app is told, for whoever asks where it runs from (Application.ExecutablePath).</summary>
    public static string? Program => Environment.ProcessPath is { } runs ? Folders is var (_, takes) && Path.Join(takes, Path.GetFileName(runs)) is var told && File.Exists(told) ? told : runs : null;

    /// <summary>The program or library itself, where a path in the folder the app takes for its own is a link to it.</summary>
    public static string Real(string path) => Folders is var (_, takes) && path.StartsWith(takes, StringComparison.Ordinal) && File.Exists(path) && File.ResolveLinkTarget(path, returnFinalTarget: true) is { } target ? target.FullName : path;

    /// <summary>A path in the folder the app lies in, as one it wrote down before it had another: the same in the folder it takes for its own, but for what is there alone.</summary>
    public static string At(string path) => Folders is var (lies, takes) && path.StartsWith(lies, StringComparison.Ordinal) && Path.Join(takes, path[lies.Length..]) is var there && (Path.Exists(there) || !Path.Exists(path)) ? there : path;

    /// <summary>Where a file in the folder the app takes for its own was before it took one; null for any other.</summary>
    public static string? Before(string path) => Folders is var (lies, takes) && path.StartsWith(takes, StringComparison.Ordinal) ? Path.Join(lies, path[takes.Length..]) : null;

    /// <summary>Has the app take a folder of the person's for its own where it may not write beside itself; the folder, null where it needs none.</summary>
    /// <param name="lies">The folder the app lies in.</param>
    /// <param name="ours">The folder of what it runs over, with the publish's list in it.</param>
    /// <param name="drives">The app's folder among the person's data.</param>
    /// <param name="take">Has .NET know a folder for the app's own.</param>
    internal static string? Take(string lies, string ours, string drives, Action<string> take)
    {
        string list = Path.Combine(ours, BesideFiles.ListName);
        lies = Path.EndsInDirectorySeparator(lies) ? lies : lies + Path.DirectorySeparatorChar;
        if (!File.Exists(list) || !IsSealed(lies) && MayWrite(lies))
        {
            return null;
        }
        BesideFiles beside = new(lies, File.ReadAllLines(list), drives, Environment.ProcessPath);
        string? settings = null;
        try
        {
            if (beside.IsFirst)
            {
                settings = PersonSettings.Folder(ours);
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // Asked again as the folder is made, which says it.
        }
        (string? takes, string? why) = beside.Lay();
        if (takes is null)
        {
            App.Tell($"the app may not write in the folder it lies in, {lies}, and none could be made for what it keeps beside itself: {why}");
            return null;
        }
        AppContext.SetData(FoldersData, new[] { lies, takes });
        take(takes);
        if (settings is not null && PersonSettings.Folder(ours) is { } own)
        {
            PersonSettings.Bring(settings, own);
        }
        beside.Kept.ForEach(App.Tell);
        App.Tell(why is null ? $"what the app keeps beside itself is in {takes}, as it may not write in the folder it lies in, {lies}"
            : $"what the app keeps beside itself is in {takes}, but not all this version brings could be put there, which is tried again at the next start: {why}");
        return takes;
    }

    /// <summary>Whether a folder is in a Mac's bundle, which is sealed whoever may write there.</summary>
    internal static bool IsSealed(string folder) => folder.Contains(Bundled, StringComparison.Ordinal);

    private static bool MayWrite(string folder)
    {
        const int Write = 2;
        return Access(folder, Write) == 0;
    }

    [DllImport("libc", EntryPoint = "access", BestFitMapping = false)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Access([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int mode);

    /// <summary>A file the app lies with by its place in the folder it takes for its own, where it is there too.</summary>
    private static string Told(string path) => Folders is var (lies, takes) && path.StartsWith(lies, StringComparison.Ordinal) && Path.Join(takes, path[lies.Length..]) is var told && File.Exists(told) ? told : path;

    /// <summary>Where an assembly of the app's lies: many an app looks beside it for its files.</summary>
    [InsteadOf(typeof(Assembly), "get_Location", IsVirtual = true)]
    public static string Location(Assembly assembly) => Told(assembly.Location);

    [InsteadOf(typeof(Assembly), "get_CodeBase", IsVirtual = true)]
#pragma warning disable SYSLIB0012 // The very member an old app asks.
    public static string? CodeBase(Assembly assembly) => Folders is not null && assembly.Location is { Length: > 0 } file && Told(file) is var told && told != file ? new Uri(told).AbsoluteUri : assembly.CodeBase;
#pragma warning restore SYSLIB0012

    [InsteadOf(typeof(Environment), "get_ProcessPath")]
    public static string? ProcessPath() => Program;

    [InsteadOf(typeof(Environment), "GetCommandLineArgs")]
    public static string[] GetCommandLineArgs() => Environment.GetCommandLineArgs() is [var first, .. string[] rest] ? [first == Environment.ProcessPath ? Program! : Told(first), .. rest] : [];

    [InsteadOf(typeof(ProcessModule), "get_FileName")]
    public static string FileName(ProcessModule module) => module.FileName is { } file && file == Environment.ProcessPath ? Program! : module.FileName!;
}
