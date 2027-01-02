using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>SHFILEOPSTRUCTW: what is to be done to files, and what came of it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct FileOperation
{
    public nint Owner;
    public uint Kind;
    public char* From;
    public char* To;
    public ushort Flags;
    public int Aborted;
    public nint Names;
    public char* Title;
}

/// <summary>The shell's copying, moving and deleting of files with its questions, which Visual Basic's own calls and programs that want
/// the Recycle Bin ask for. All that will be written over is asked about at once, before anything is touched; a file is never
/// half there, and what can't go to the Trash stays where it is.</summary>
[Answers(Failed = Refused)]
internal static unsafe partial class FileOperations
{
    private const uint Move = 1, Copy = 2, Delete = 3, Rename = 4;

    /// <summary>FOF_ flags.</summary>
    private const int ManyTargets = 0x1, NewNames = 0x8, NoQuestions = 0x10, ToTrash = 0x40, FilesOnly = 0x80, NoErrors = 0x400;

    /// <summary>What it answers (of Windows' error numbers): a file not there, one refused, anything else, and that the person left it.</summary>
    private const int NotFound = 2, Denied = 5, Refused = 31, Left = 1223;

    /// <summary>One file or folder and where it goes; nowhere for one that is deleted.</summary>
    private sealed record Step(string From, string? To)
    {
        /// <summary>Whether it is there already by another spelling (its letters' case, a link on the way), so it replaces nothing.</summary>
        public bool IsRespelled { get; init; }

        /// <summary>Whether another of the same operation takes its place before it.</summary>
        public bool IsSecond { get; init; }
    }

    /// <summary>What is to be done: each step, whether the person agreed to all that is replaced, and the folders that were taken apart into their files,
    /// with where each goes.</summary>
    private sealed record Plan(List<Step> Steps)
    {
        public bool Replaces { get; init; }

        public IReadOnlyList<Step> Folders { get; init; } = [];
    }

    public static int SHFileOperationW(FileOperation* asked)
    {
        (uint kind, int flags, asked->Aborted) = (asked->Kind, asked->Flags, 0);
        Plan? plan;
        try
        {
            List<Step> steps = Planned(kind, flags, List(asked->From), kind == Delete ? [] : List(asked->To));
            plan = Agreed(asked->Owner, kind, flags, steps);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return CodeOf(e);
        }
        if (plan is null)
        {
            asked->Aborted = 1;
            return Left;
        }
        return Done(asked, plan);
    }

    /// <summary>Does each step off the program's thread, whose windows stay alive; the first that fails ends it and is said.</summary>
    private static int Done(FileOperation* asked, Plan plan)
    {
        (uint kind, int flags) = (asked->Kind, asked->Flags);
        bool left = plan.Steps.Exists(step => step.To == string.Empty);
        (Step Step, Exception Why)? failed = null;
        if (WindowSystem.It is null)
        {
            failed = Run();
        }
        else
        {
            using CancellationTokenSource quits = new();
            object? ended = Modal.Until<object>(asked->Owner, (_, answered) => new Thread(() =>
            {
                failed = Run();
                answered(quits);
            }) { Name = "Files" }.Start());
            if (ended is null)
            {
                asked->Aborted = 1;
                return Left;
            }
        }
        asked->Aborted = left || failed is not null ? 1 : 0;
        if (failed is not { } first)
        {
            return 0;
        }
        if ((flags & NoErrors) == 0)
        {
            const uint Stop = 0x10;
            string words = kind switch { Copy => BoxWords.CopyFailed, Delete when (flags & ToTrash) != 0 => BoxWords.TrashFailed, Delete => BoxWords.DeleteFailed, _ => BoxWords.MoveFailed };
            Ask(asked->Owner, $"{BoxWords.With(words, Path.GetFileName(first.Step.From))}\n\n{first.Why.Message}", kind, Stop);
        }
        return CodeOf(first.Why);

        (Step, Exception)? Run()
        {
            Step? now = null;
            try
            {
                foreach (Step folder in plan.Folders.Where(folder => !Directory.Exists(folder.To)))
                {
                    now = folder;
                    MadeLike(folder.From, folder.To!);
                }
                foreach (Step step in plan.Steps.Where(step => step.To != string.Empty))
                {
                    now = step;
                    One(kind, (flags & ToTrash) != 0, step, plan.Replaces);
                }
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return (now!, e);
            }
            finally
            {
                if (kind != Copy)
                {
                    LetGo(plan.Folders);
                }
            }
        }
    }

    /// <summary>The folders whose files were moved one by one go too where they hold nothing any more; one that can't is left, empty.</summary>
    private static void LetGo(IReadOnlyList<Step> folders)
    {
        foreach (Step folder in folders.Reverse())
        {
            try
            {
                if (Directory.Exists(folder.From) && Directory.GetFileSystemEntries(folder.From).Length == 0)
                {
                    Directory.Delete(folder.From);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Failures.Tell($"{folder.From} is left, empty, as it can't be deleted: {e.Message}");
            }
        }
    }

    private static int CodeOf(Exception e) => e switch { FileNotFoundException or DirectoryNotFoundException => NotFound, UnauthorizedAccessException => Denied, _ => Refused };

    /// <summary>A list of paths, each ended by a zero and the last by two, where they lie here.</summary>
    private static List<string> List(char* at)
    {
        List<string> paths = [];
        while (at != null && *at != 0)
        {
            string path = new(at);
            at += path.Length + 1;
            paths.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Answers.PathAt(path))));
        }
        return paths;
    }

    /// <summary>Each file and folder named, by a pattern too, with where it goes: into a folder that is there or that several go to, else by
    /// the name given.</summary>
    private static List<Step> Planned(uint kind, int flags, List<string> from, List<string> to)
    {
        if (from.Count == 0 || (kind != Delete && to.Count == 0) || (kind == Rename && from.Count > 1))
        {
            throw new ArgumentException("nothing, or nowhere to");
        }
        bool each = (flags & ManyTargets) != 0 && to.Count == from.Count;
        List<Step> steps = [];
        Places places = new();
        for (int i = 0; i < from.Count; i++)
        {
            bool isPattern = Path.GetFileName(from[i]).AsSpan().ContainsAny('*', '?');
            string[] found = isPattern ? Found(from[i], (flags & FilesOnly) != 0) : Path.Exists(from[i]) || new FileInfo(from[i]).LinkTarget is not null ? [from[i]] : throw new FileNotFoundException(null, from[i]);
            string? target = kind == Delete ? null : to[each ? i : 0];
            bool into = target is not null && kind != Rename && (isPattern || (!each && from.Count > 1) || Directory.Exists(target));
            foreach (string item in found)
            {
                string? goes = into ? Path.Combine(target!, Path.GetFileName(item)) : target;
                (string at, string? place) = (Real(item), goes is null ? null : Real(goes));
                bool isSame = goes is not null && IsOne(item, goes), respells = isSame && kind != Copy && goes != item;
                if ((isSame && !respells && (kind != Copy || (flags & NewNames) == 0)) || place?.StartsWith(at + Path.DirectorySeparatorChar, StringComparison.Ordinal) == true || IsWithin(goes, item))
                {
                    throw new IOException($"{item} can't go into itself");
                }
                steps.Add(new Step(item, goes is not null && !respells && (flags & NewNames) != 0 ? Beside(goes, places) : goes) { IsRespelled = respells });
            }
        }
        return steps;
    }

    /// <summary>A path as the disk has it, each letter's case and what leads elsewhere on the way: two that are one place are alike. An item that
    /// is a link is itself, not what it leads to.</summary>
    private static string Real(string path)
    {
        if (Path.GetDirectoryName(path) is not { } folder)
        {
            return path;
        }
        string name = Path.GetFileName(path);
        return Path.Combine(OnDisk(folder) ?? Real(folder), new FileInfo(path).LinkTarget is null && OnDisk(path) is { } there ? Path.GetFileName(there) : name);
    }

    /// <summary>Whether two paths are one place, by what the disk says and not by their letters: a drive on Linux may take two cases for one and tells
    /// either as it is asked. Two names a file has on purpose are two places.</summary>
    private static bool IsOne(string path, string other) => Real(path) == Real(other)
        || (EntryOf(path) is { } entry && EntryOf(other) is { } second && entry.Id == second.Id && (!entry.HasNames || !IsListed(path) || !IsListed(other)));

    /// <summary>Whether a path lies below a folder, by the disk as well.</summary>
    private static bool IsWithin(string? path, string folder)
    {
        if (!OperatingSystem.IsLinux() || !IsFolder(folder))
        {
            return false;
        }
        for (string? above = Path.GetDirectoryName(path); above is not null; above = Path.GetDirectoryName(above))
        {
            if (IsOne(above, folder))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether its folder holds it by exactly this name.</summary>
    private static bool IsListed(string path) => Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(path) ?? path).Contains(path, StringComparer.Ordinal);

    /// <summary>What tells an entry of a disk from every other on Linux, a link being one itself, and whether it is a file of several names; null
    /// elsewhere, where the system tells a path as the disk has it, and where nothing is there.</summary>
    private static ((ulong Disk, ulong Number) Id, bool HasNames)? EntryOf(string path)
    {
        // struct statx, alike on every processor: how many names, the kind, the number, and the disk's two.
        const int Here = -100, NoFollow = 0x100, Size = 256, Names = 16, Kind = 28, Number = 32, Disk = 136, KindMask = 0xF000, Folder = 0x4000;
        const uint Asked = 0x1 | 0x4 | 0x100;
        byte* told = stackalloc byte[Size];
        if (!OperatingSystem.IsLinux() || StatusOf(Here, path, NoFollow, Asked, told) != 0)
        {
            return null;
        }
        return ((*(ulong*)(told + Disk), *(ulong*)(told + Number)), *(uint*)(told + Names) > 1 && (*(ushort*)(told + Kind) & KindMask) != Folder);
    }

    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int StatusOf(int folder, string path, int flags, uint asked, byte* told);

    /// <summary>Gives what is there its other spelling. Linux takes that for nothing to do on a drive that has one name for both, so there it goes by
    /// way of a name of neither.</summary>
    private static void Respelled(string from, string to)
    {
        Named(from, to);
        if (!OperatingSystem.IsLinux() || IsListed(to))
        {
            return;
        }
        string between = Staged(Path.GetDirectoryName(to)!);
        Named(from, between);
        try
        {
            Named(between, to);
        }
        catch (IOException)
        {
            Named(between, from);
            throw;
        }

        static void Named(string was, string now)
        {
            if (Respell(was, now) != 0)
            {
                throw new IOException(Marshal.GetLastPInvokeErrorMessage());
            }
        }
    }

    private static string? OnDisk(string path)
    {
        nint found = RealPath(path, 0);
        try
        {
            return Marshal.PtrToStringUTF8(found);
        }
        finally
        {
            NativeMemory.Free((void*)found);
        }
    }

    [LibraryImport("libc", EntryPoint = "realpath", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint RealPath(string path, nint into);

    [LibraryImport("libc", EntryPoint = "rename", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Respell(string from, string to);

    private static string[] Found(string pattern, bool filesOnly)
    {
        string folder = Path.GetDirectoryName(pattern)!, name = Path.GetFileName(pattern) is "*.*" ? "*" : Path.GetFileName(pattern);
        EnumerationOptions options = new() { MatchType = MatchType.Win32, MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = 0 };
        return [.. (filesOnly ? Directory.EnumerateFiles(folder, name, options) : Directory.EnumerateFileSystemEntries(folder, name, options)).Order(StringComparer.Ordinal)];
    }

    /// <summary>A place, or where it is taken, by what is there or an earlier step, the next beside it that is free: "list (2).csv".</summary>
    private static string Beside(string wanted, Places places)
    {
        (string folder, string name, string extension) = (Path.GetDirectoryName(wanted)!, Path.GetFileNameWithoutExtension(wanted), Path.GetExtension(wanted));
        return Enumerable.Range(2, int.MaxValue - 2).Select(number => Path.Combine(folder, $"{name} ({number}){extension}")).Prepend(wanted).First(path => !Path.Exists(path) && places.Take(Real(path)));
    }

    /// <summary>Asks what the program wants asked: once whether all that is there may be replaced, or another of the same operation, where a no keeps
    /// that and takes the rest, or whether what is deleted may go for good. What is to be done; null to do nothing. Unasked, the last of a
    /// name wins a copy; in a move, where it would be the only one, the later stays.</summary>
    private static Plan? Agreed(nint owner, uint kind, int flags, List<Step> steps)
    {
        const uint YesNo = 4, YesNoCancel = 3, Warning = 0x30;
        const int Yes = 6, No = 7;
        bool asks = (flags & NoQuestions) == 0;
        Plan plan = new(steps);
        if (steps.Count == 0)
        {
            // A pattern that nothing there is meant by, as of an empty folder's files.
            return plan;
        }
        if (kind == Delete)
        {
            return !asks || (flags & ToTrash) != 0
                || Ask(owner, steps.Count == 1 ? BoxWords.With(BoxWords.DeleteForGood, Path.GetFileName(steps[0].From)) : BoxWords.With(BoxWords.DeleteManyForGood, steps.Count), kind, YesNo | Warning) == Yes ? plan : null;
        }
        if (!asks && (kind == Copy || steps.Count == 1))
        {
            return plan;
        }
        (Places places, List<Step> folders) = (new Places(), []);
        List<Step> whole = [.. steps.SelectMany(step => Files(step, folders)).Select(step => step with { IsSecond = !IsFolder(step.From) && !places.Take(Real(step.To!)) && !step.IsRespelled })];
        string[] taken = [.. whole.Where(step => step.IsSecond || (asks && IsTaken(step))).Select(step => step.To!)];
        if (taken.Length == 0)
        {
            return plan;
        }
        if (!asks)
        {
            return new Plan([.. whole.OrderBy(step => step.IsSecond)]) { Folders = folders };
        }
        return Ask(owner, taken.Length == 1 ? BoxWords.With(BoxWords.ReplaceOrKeep, Path.GetFileName(taken[0])) : BoxWords.With(BoxWords.ReplaceMany, taken.Length), kind, YesNoCancel | Warning) switch
        {
            Yes => plan with { Replaces = true },
            // An empty place is that of a file left as it is.
            No => new Plan([.. whole.Select(step => step.IsSecond || IsTaken(step) ? step with { To = string.Empty } : step)]) { Folders = folders },
            _ => null,
        };
    }

    private static bool IsTaken(Step step) => !step.IsRespelled && File.Exists(step.To);

    private static int Ask(nint owner, string text, uint kind, uint box) => MessageBox.Ask(owner, text, BoxWords.Of(kind switch { Copy => BoxWords.Copy, Delete => BoxWords.Delete, _ => BoxWords.Move }), box);

    /// <summary>Each file below a step, with where it goes, and each folder that holds none, those that hold some put into <paramref name="folders"/>; a link is
    /// a file, wherever it leads.</summary>
    private static IEnumerable<Step> Files(Step step, List<Step> folders)
    {
        if (!step.IsRespelled && IsFolder(step.From) && Directory.GetFileSystemEntries(step.From) is { Length: > 0 } held)
        {
            folders.Add(step);
            return held.SelectMany(each => Files(new Step(each, Path.Combine(step.To!, Path.GetFileName(each))), folders));
        }
        return [step];
    }

    /// <summary>The places an operation takes, compared as the disk they are on compares names.</summary>
    private sealed class Places
    {
        private readonly HashSet<string> taken = new(StringComparer.Ordinal), alike = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Takes a place; false where it is taken already.</summary>
        public bool Take(string place)
        {
            // A Mac's disk takes a letter with its accent and the two apart for one.
            string key = OperatingSystem.IsMacOS() ? place.Normalize() : place;
            if (taken.Contains(key) || (alike.Contains(key) && IgnoresCase(key)))
            {
                return false;
            }
            taken.Add(key);
            alike.Add(key);
            return true;
        }

        /// <summary>Whether the disk of a place takes a letter's two cases for one, tried in the nearest folder that is there; one that can't be
        /// written in takes no file either.</summary>
        private static bool IgnoresCase(string place)
        {
            string? folder = Path.GetDirectoryName(place);
            while (folder is not null && !Directory.Exists(folder))
            {
                folder = Path.GetDirectoryName(folder);
            }
            string probe = Staged(folder ?? place);
            try
            {
                File.WriteAllBytes(probe, []);
                bool ignores = File.Exists(Path.Combine(folder ?? place, Path.GetFileName(probe).ToUpperInvariant()));
                File.Delete(probe);
                return ignores;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>A short name of its own in a folder, as one made longer than a file's own may be too long for the disk.</summary>
    private static string Staged(string folder) => Path.Combine(folder, $".{Guid.NewGuid():N}.tmp");

    private static bool IsFolder(string path) => new DirectoryInfo(path) is { Exists: true, LinkTarget: null };

    private static void One(uint kind, bool trash, Step step, bool replaces)
    {
        if (step.IsSecond)
        {
            throw new IOException(BoxWords.Of(BoxWords.SecondOfAName));
        }
        if (step.To is not { } to)
        {
            if (trash)
            {
                Trash.Put(step.From);
            }
            else if (IsFolder(step.From))
            {
                Directory.Delete(step.From, recursive: true);
            }
            else
            {
                File.Delete(step.From);
            }
            return;
        }
        if (step.IsRespelled)
        {
            // Copied over itself and then deleted it would be gone.
            Respelled(step.From, to);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        if (kind != Copy && !Path.Exists(to) && Renamed(step.From, to))
        {
            return;
        }
        Carry(step.From, to, leaves: kind == Copy, overlaps: replaces || kind == Copy);
    }

    /// <summary>Makes a folder that only those may open who may open the first, and that can be written in.</summary>
    private static void MadeLike(string own, string made)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(made);
            return;
        }
        Directory.CreateDirectory(made, File.GetUnixFileMode(own) | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Whether a file or folder could be given its new place by its name alone, as on the same disk.</summary>
    private static bool Renamed(string from, string to)
    {
        try
        {
            Directory.Move(from, to);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Copies a file, a link as a link, or a folder into what is there of it, and lets the first go unless it <paramref name="leaves"/> it.
    /// All of it is written beside its places before any takes its own, so where one fails what was there is whole on both sides. Two that are
    /// one name on the other disk fail it unless it <paramref name="overlaps"/>, where the last wins.</summary>
    internal static void Carry(string from, string to, bool leaves, bool overlaps)
    {
        Places places = new();
        List<(string From, string Beside, string To)> files = [];
        List<(string From, string To, bool IsNew)> folders = [];
        try
        {
            Stage(from, to);
            foreach ((_, string beside, string place) in files)
            {
                File.Move(beside, place, overwrite: true);
            }
        }
        catch
        {
            files.ForEach(file => File.Delete(file.Beside));
            foreach ((_, string made, _) in folders.AsEnumerable().Reverse().Where(folder => folder.IsNew && Directory.GetFileSystemEntries(folder.To).Length == 0))
            {
                Directory.Delete(made);
            }
            throw;
        }
        if (!leaves)
        {
            // Only what was carried goes: a file that came meanwhile keeps its folder.
            files.ForEach(file => File.Delete(file.From));
            folders.AsEnumerable().Reverse().ToList().ForEach(folder => Directory.Delete(folder.From));
        }

        void Stage(string own, string place)
        {
            if (IsFolder(own))
            {
                folders.Add((own, place, !Directory.Exists(place)));
                MadeLike(own, place);
                foreach (string each in Directory.GetFileSystemEntries(own))
                {
                    Stage(each, Path.Combine(place, Path.GetFileName(each)));
                }
                return;
            }
            if (Directory.Exists(place))
            {
                throw new IOException($"{place} is a folder");
            }
            if (!leaves && IsOne(own, place))
            {
                // Reached by a link below the folder it goes to: what is written over itself is not to be deleted after.
                throw new IOException($"{own} can't go into itself");
            }
            if (!places.Take(Real(place)) && !overlaps)
            {
                throw new IOException(BoxWords.Of(BoxWords.SecondOfAName));
            }
            string beside = Staged(Path.GetDirectoryName(place)!);
            files.Add((own, beside, place));
            if (new FileInfo(own).LinkTarget is { } leads)
            {
                File.CreateSymbolicLink(beside, leads);
            }
            else
            {
                File.Copy(own, beside);
            }
        }
    }
}
