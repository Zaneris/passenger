using System.Runtime.InteropServices;
using Timer = System.Windows.Forms.Timer;

namespace Win32Asks;

/// <summary>Folders picked in Windows' own dialog, by its button alone: how the program is told of each. Nothing is held to it here, where no window is shown: FolderPathTests has what Windows told.</summary>
internal static class Folders
{
    private const int TheirName = 0x480;

    private delegate bool Each(IntPtr window, IntPtr given);

    [DllImport("user32")]
    private static extern bool EnumThreadWindows(uint thread, Each each, IntPtr given);

    [DllImport("kernel32")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, System.Text.StringBuilder into, int most);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern bool SetDlgItemText(IntPtr window, int id, string text);

    [DllImport("user32")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);

    public static void Ask()
    {
        string folder = Directory.CreateTempSubdirectory("folders-").FullName, one = Path.Combine(folder, "one"), two = Path.Combine(folder, "two");
        Directory.CreateDirectory(one);
        Directory.CreateDirectory(two);
        Tell("a folder the dialog opens in", new FolderBrowserDialog { InitialDirectory = one }, null);
        Tell("the same given with a separator at its end", new FolderBrowserDialog { InitialDirectory = one + @"\" }, null);
        Tell("a folder chosen before", new FolderBrowserDialog { SelectedPath = one }, null);
        Tell("the same given with a separator at its end, chosen before", new FolderBrowserDialog { SelectedPath = one + @"\" }, null);
        Tell("one whose name is typed with a separator at its end", new FolderBrowserDialog { InitialDirectory = folder }, @"one\");
        Tell("a disk's own folder", new FolderBrowserDialog { InitialDirectory = @"C:\" }, null);
        Tell("several folders", new FolderBrowserDialog { InitialDirectory = folder, Multiselect = true }, "\"one\" \"two\"");
        Directory.Delete(folder, recursive: true);

        void Tell(string what, FolderBrowserDialog dialog, string? typed)
        {
            using (dialog)
            {
                DialogResult result = Pressed(dialog, typed);
                Program.Tell(what, $"{result}: {Short(dialog.SelectedPath)}; all: {string.Join(" | ", dialog.SelectedPaths.Select(Short))}");
            }
        }

        string Short(string path) => path.Replace(folder, "FOLDER", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Shows the dialog, and presses its button once it is there, or leaves it where that takes none.</summary>
    private static DialogResult Pressed(FolderBrowserDialog dialog, string? typed)
    {
        const uint Command = 0x111;
        const int Ok = 1, Cancel = 2, Settled = 4, Given = 20;
        int looks = 0;
        using Timer timer = new() { Interval = 500 };
        timer.Tick += (_, _) =>
        {
            EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
            {
                System.Text.StringBuilder kind = new(20);
                GetClassName(window, kind, kind.Capacity);
                if (kind.ToString() != "#32770" || ++looks < Settled)
                {
                    return true;
                }
                if (looks == Settled && typed is not null)
                {
                    SetDlgItemText(window, TheirName, typed);
                }
                PostMessage(window, Command, looks < Given ? Ok : Cancel, 0);
                return true;
            }, 0);
        };
        timer.Start();
        return dialog.ShowDialog();
    }
}
