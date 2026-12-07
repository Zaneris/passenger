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
    public static unsafe ProcStat? Of(int id)
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }
        Span<byte> path = stackalloc byte[32];
        "/proc/"u8.CopyTo(path);
        if (!id.TryFormat(path[6..], out int digits, default, CultureInfo.InvariantCulture))
        {
            return null;
        }
        "/stat\0"u8.CopyTo(path[(6 + digits)..]);
        int file;
        fixed (byte* named = path)
        {
            file = Libc.Open(named, Libc.ReadOnly | Libc.ClosedOnExec);
        }
        if (file < 0)
        {
            return null;
        }
        byte* text = stackalloc byte[Longest];
        nint read = Libc.Read(file, text, Longest);
        _ = Libc.Close(file);
        return read > 0 ? Read(new ReadOnlySpan<byte>(text, (int)read)) : null;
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
