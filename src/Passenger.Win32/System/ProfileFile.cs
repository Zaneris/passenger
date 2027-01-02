using System.Text;

namespace Passenger.Win32;

/// <summary>A file of settings as Windows' functions read and write one (INI): sections in brackets, and below each its keys. What a person wrote between is kept where
/// it is, and each line's own end. One that begins with the mark of two-byte letters has those; any other is in the Western page, and a letter that hasn't is lost, as on Windows.</summary>
internal sealed class ProfileFile
{
    private const string End = "\r\n";

    private static readonly byte[] WideMark = [0xFF, 0xFE];

    private readonly string path;
    private readonly bool isWide;
    private readonly List<string> lines = [];

    /// <summary>Where the path a program gives leads; one with no folder is in Windows' own, as its functions have it.</summary>
    private static string At(string path, bool isWritten = false) =>
        (isWritten ? Answers.PathInto : Answers.PathAt)(path.Contains('\\', StringComparison.Ordinal) || path.Contains('/', StringComparison.Ordinal) ? path : @"C:\Windows\" + path);

    /// <summary>A file to be asked: one that isn't there, or can't be read, has nothing in it.</summary>
    public static ProfileFile Of(string path)
    {
        string at = At(path);
        try
        {
            return new ProfileFile(at, File.Exists(at) ? File.ReadAllBytes(at) : []);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return new ProfileFile(at, []);
        }
    }

    /// <summary>A file to be changed: one that is there and can't be read and written is no file with nothing in it.</summary>
    private static ProfileFile Whole(string at)
    {
        string end = SharedFiles.End(at);
        if (!File.Exists(end))
        {
            return new ProfileFile(at, []);
        }
        // Another file is put in its place, which asks for no right to write this one.
        File.OpenHandle(end, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite).Dispose();
        return new ProfileFile(at, File.ReadAllBytes(end));
    }

    private ProfileFile(string path, byte[] bytes)
    {
        isWide = bytes.AsSpan().StartsWith(WideMark);
        string text = isWide ? Encoding.Unicode.GetString(bytes.AsSpan(WideMark.Length)) : LetterCalls.PageOf(LetterCalls.Western).GetString(bytes);
        for (int from = 0, next; from < text.Length; from = next)
        {
            next = text.IndexOf('\n', from) + 1;
            next = next == 0 ? text.Length : next;
            lines.Add(text[from..next]);
        }
        this.path = path;
    }

    private static string? SectionIn(string line) => line.TrimStart() is ['[', .. string rest] ? (rest.IndexOf(']', StringComparison.Ordinal) is >= 0 and int ends ? rest[..ends] : rest).Trim() : null;

    /// <summary>A line's key, which may be a name of no letters, and its value; null for an empty one, a remark and one without an equals sign.</summary>
    private static (string Key, string Value)? KeyIn(string line)
    {
        string text = line.Trim();
        int equals = text.IndexOf('=', StringComparison.Ordinal);
        return text.Length == 0 || text[0] is ';' or '[' || equals < 0 ? null : (text[..equals].TrimEnd(), text[(equals + 1)..].TrimStart());
    }

    private static bool IsNamed(string one, string other) => string.Equals(one, other.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The lines below a section's name, up to the next one's; an empty stretch where there is no such section.</summary>
    private (int From, int To) Below(string section)
    {
        int at = lines.FindIndex(line => SectionIn(line) is { } name && IsNamed(name, section));
        if (at < 0)
        {
            return (-1, -1);
        }
        int next = lines.FindIndex(at + 1, line => SectionIn(line) is not null);
        return (at + 1, next < 0 ? lines.Count : next);
    }

    public IEnumerable<string> Sections() => lines.Select(SectionIn).OfType<string>();

    public IEnumerable<string> Keys(string section) => In(section).Select(each => each.Key);

    public bool Has(string section) => Below(section).From >= 0;

    private List<string> LinesOf(string section) => Below(section) is (>= 0 and int from, var to) ? lines[from..to] : [];

    private IEnumerable<(string Key, string Value)> In(string section) => LinesOf(section).Select(KeyIn).OfType<(string, string)>();

    /// <summary>A key's value, what stands in quotes all of it without them; null where there is none.</summary>
    public string? Value(string section, string key)
    {
        foreach ((string name, string value) in In(section))
        {
            if (IsNamed(name, key))
            {
                return value.Length > 1 && value[0] is '"' or '\'' && value[^1] == value[0] ? value[1..^1] : value;
            }
        }
        return null;
    }

    /// <summary>A section's lines without the spaces about, but for remarks and empty ones.</summary>
    public IEnumerable<string> Lines(string section) => LinesOf(section).Where(line => line.Trim() is [not ';', ..]).Select(line => KeyIn(line) is var (key, value) ? $"{key}={value}" : line.Trim());

    /// <summary>Changes a file by a path and writes it, whole and by one of the person's programs at a time.</summary>
    /// <param name="held">The folder that stands for such files among the programs; the person's own for none.</param>
    /// <returns>Whether it could be read and written; where not it is as it was, and what failed is said.</returns>
    public static bool Change(string path, Action<ProfileFile> change, string? held = null)
    {
        try
        {
            using FileStream alone = SharedFiles.Hold(held ?? SharedFiles.Folder);
            ProfileFile file = Whole(At(path, isWritten: true));
            change(file);
            file.Write();
            return true;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            LastError.Is(NumberOf(failed));
            Failures.Tell($"a file of settings couldn't be changed and is as it was: {failed.Message}");
            return false;
        }
    }

    /// <summary>Windows' number for what a file's reading or writing failed by.</summary>
    private static int NumberOf(Exception failed)
    {
        const int NoFolder = 3, NotLetIn = 5, NotWorking = 31, InUse = 32, Full = 112;
        const int HeldOnLinux = 11, NoRoom = 28, HeldOnMac = 35;
        return failed switch
        {
            DirectoryNotFoundException => NoFolder,
            UnauthorizedAccessException => NotLetIn,
            { HResult: HeldOnLinux or HeldOnMac } => InUse,
            { HResult: NoRoom } => Full,
            _ => NotWorking,
        };
    }

    /// <summary>Gives a key a value, takes the key away for a value of null, or the section for a key of null.</summary>
    public void Set(string section, string? key, string? value)
    {
        (int from, int to) = Below(section);
        if (key is null)
        {
            if (from >= 0)
            {
                lines.RemoveRange(from - 1, to - from + 1);
            }
            return;
        }
        if (from < 0)
        {
            if (value is not null)
            {
                Add(lines.Count, $"[{section.Trim()}]", $"{key.Trim()}={value}");
            }
            return;
        }
        int at = lines.FindIndex(from, to - from, line => KeyIn(line) is var (name, _) && IsNamed(name, key));
        if (value is null)
        {
            if (at >= 0)
            {
                lines.RemoveAt(at);
            }
            return;
        }
        if (at >= 0)
        {
            string line = lines[at];
            lines[at] = string.Concat(line.AsSpan(0, line.IndexOf('=', StringComparison.Ordinal) + 1), value, line.AsSpan(line.TrimEnd('\r', '\n').Length));
            return;
        }
        // Behind the section's last key, before what a person left empty.
        while (to > from && lines[to - 1].Trim().Length == 0)
        {
            to--;
        }
        Add(to, $"{key.Trim()}={value}");
    }

    /// <summary>Puts lines in at a place, the one before ended where it had no end.</summary>
    private void Add(int at, params ReadOnlySpan<string> more)
    {
        if (at > 0 && !lines[at - 1].EndsWith('\n'))
        {
            lines[at - 1] += End;
        }
        foreach (string line in more)
        {
            lines.Insert(at++, line + End);
        }
    }

    /// <summary>Gives a section these lines alone, or takes it away for none at all.</summary>
    public void SetSection(string section, string[]? with)
    {
        (int from, int to) = Below(section);
        if (with is null)
        {
            Set(section, null, null);
        }
        else if (from < 0)
        {
            Add(lines.Count, [$"[{section.Trim()}]", .. with]);
        }
        else
        {
            lines.RemoveRange(from, to - from);
            Add(from, with);
        }
    }

    private void Write()
    {
        string text = string.Concat(lines) + (lines.Count > 0 && !lines[^1].EndsWith('\n') ? End : string.Empty);
        SharedFiles.Write(path, isWide ? [.. WideMark, .. Encoding.Unicode.GetBytes(text)] : LetterCalls.PageOf(LetterCalls.Western).GetBytes(text), isPersons: false);
    }
}
