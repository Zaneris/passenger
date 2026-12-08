using System.Globalization;

namespace Passenger.Core;

/// <summary>What Linux's <c>/proc/ID/stat</c> says of a process: its state (<c>Z</c> a zombie), its parent, its start in
/// clock ticks since boot, its process group, the foreground process group of its controlling terminal (-1 with none), and
/// where its environment begins in its memory, which each exec places anew (0 where it is not shown: another user's process,
/// one partway through an exec, a kernel before 3.5). Read into the stack and parsed where it lies, allocating nothing.</summary>
internal readonly record struct ProcStat(char State, int Parent, long Started, int Group, int TerminalGroup, long Environment = 0)
{
    /// <summary>The longest of a stat's text read: the name, at most 64 bytes, and its 50 fields after it, each at most 21
    /// characters, fit within it.</summary>
    private const int Longest = 2048;

    /// <summary>Process <paramref name="id"/>'s stat; null for one gone or unreadable, and off Linux.</summary>
    public static ProcStat? Of(int id)
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }
        Span<byte> text = stackalloc byte[Longest];
        int read = ReadFile(id, "stat"u8, text);
        return read > 0 ? Read(text[..read]) : null;
    }

    /// <summary>Reads process <paramref name="id"/>'s file <paramref name="name"/> under /proc (its stat, its status) into
    /// <paramref name="text"/>, allocating nothing: how many bytes, 0 for one gone or unreadable.</summary>
    internal static unsafe int ReadFile(int id, ReadOnlySpan<byte> name, Span<byte> text)
    {
        Span<byte> path = stackalloc byte[48];
        "/proc/"u8.CopyTo(path);
        if (!id.TryFormat(path[6..], out int digits, default, CultureInfo.InvariantCulture) || 8 + digits + name.Length > path.Length)
        {
            return 0;
        }
        path[6 + digits] = (byte)'/';
        name.CopyTo(path[(7 + digits)..]);
        path[7 + digits + name.Length] = 0;
        int file;
        fixed (byte* named = path)
        {
            file = Libc.Open(named, Libc.ReadOnly | Libc.ClosedOnExec);
        }
        if (file < 0)
        {
            return 0;
        }
        nint read;
        fixed (byte* into = text)
        {
            read = Libc.Read(file, into, (nuint)text.Length);
        }
        _ = Libc.Close(file);
        return read > 0 ? (int)read : 0;
    }

    /// <summary>A stat's text parsed, or null where it is cut short before the start or misread; one cut short after the start
    /// reads its environment's place as 0. Its name, the 2nd field, may hold spaces and parentheses itself, so the fields are
    /// read after its last parenthesis.</summary>
    public static ProcStat? Read(ReadOnlySpan<byte> stat)
    {
        int named = stat.LastIndexOf((byte)')');
        if (named < 0 || named + 2 >= stat.Length)
        {
            return null;
        }
        ReadOnlySpan<byte> rest = stat[(named + 2)..];
        char state = (char)rest[0];
        int parent = 0;
        int group = 0;
        int terminalGroup = 0;
        long started = -1;
        // The state is the 3rd field, the parent the 4th, the group the 5th, the terminal's group the 8th, the start the 22nd, the environment's the 50th.
        for (int field = 3; ; field++)
        {
            int end = rest.IndexOfAny((byte)' ', (byte)'\n');
            ReadOnlySpan<byte> value = end < 0 ? rest : rest[..end];
            if ((field == 4 && !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parent))
                || (field == 5 && !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out group))
                || (field == 8 && !int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out terminalGroup))
                || (field == 22 && !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out started)))
            {
                return null;
            }
            if (field == 50)
            {
                return new ProcStat(state, parent, started, group, terminalGroup,
                    long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long environment) ? environment : 0);
            }
            if (end < 0 || rest[end] == (byte)'\n')
            {
                return started < 0 ? null : new ProcStat(state, parent, started, group, terminalGroup);
            }
            rest = rest[(end + 1)..];
        }
    }
}
