using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>What the shell answers where a program has it delete, copy or move the files of a pattern (SHFileOperation) and there are none: an empty folder's, and those of a kind that isn't there.</summary>
internal static unsafe partial class Emptied
{
    private const ushort Silent = 0x4, NoQuestions = 0x10, FilesOnly = 0x80, NoErrors = 0x400;

    [StructLayout(LayoutKind.Sequential)]
    private struct Operation
    {
        public nint Owner;
        public uint Kind;
        public char* From, To;
        public ushort Flags;
        public int Aborted;
        public nint Names;
        public char* Title;
    }

    [LibraryImport("shell32")]
    private static partial int SHFileOperationW(Operation* asked);

    public static void Ask()
    {
        string folder = Directory.CreateTempSubdirectory("emptied-").FullName, empty = Path.Combine(folder, "empty"), held = Path.Combine(folder, "held"), to = Path.Combine(folder, "to");
        foreach (string made in new[] { empty, held, to })
        {
            Directory.CreateDirectory(made);
        }
        File.WriteAllText(Path.Combine(held, "kept.txt"), "kept");
        foreach ((string name, uint kind) in new[] { ("moved", 1u), ("copied", 2u), ("deleted", 3u) })
        {
            foreach (string pattern in new[] { Path.Combine(empty, "*"), Path.Combine(empty, "*.*"), Path.Combine(held, "*.log"), Path.Combine(held, "?") })
            {
                foreach (ushort more in new ushort[] { 0, FilesOnly })
                {
                    Does($"{Path.GetRelativePath(folder, pattern).Replace('\\', '/')} {name}{(more == 0 ? "" : ", files alone")}", kind, pattern, (ushort)(Silent | NoQuestions | NoErrors | more));
                }
            }
        }
        // One that asks the person would stand here for good: it is said so then.
        using System.Threading.Timer asks = new(_ =>
        {
            Program.Tell("empty/* deleted with questions", "asks");
            Environment.Exit(0);
        }, null, 15_000, Timeout.Infinite);
        Does("empty/* deleted with questions", 3, Path.Combine(empty, "*"), Silent | NoErrors);

        void Does(string asked, uint kind, string pattern, ushort flags)
        {
            fixed (char* from = pattern + "\0", into = to + "\0")
            {
                Operation operation = new() { Kind = kind, From = from, To = kind == 3 ? null : into, Flags = flags };
                int answer = SHFileOperationW(&operation);
                Program.Tell(asked, $"{answer} aborted {operation.Aborted}, {Directory.GetFiles(held).Length} kept");
            }
        }
    }
}
