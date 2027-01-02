using System.Runtime.InteropServices;

namespace FormsApp;

/// <summary>A dialog of tasks whose details are higher than any screen, as an error's long trace: opened, scrolled to its end and closed again, it says whether all in it stands where it
/// stood when they were opened and closed without that.</summary>
internal static partial class LongDetails
{
    private const uint KeyDown = 0x100, KeyUp = 0x101, Scroll = 0x115;

    public static void Show(Form owner)
    {
        const int ToItsEnd = 7;
        TaskDialogPage page = new()
        {
            Caption = "Long", Text = "It failed.", Buttons = { TaskDialogButton.Retry, TaskDialogButton.Cancel },
            Expander = new TaskDialogExpander(string.Join('\n', Enumerable.Range(1, 300).Select(line => $"at line {line}"))) { CollapsedButtonText = "More", ExpandedButtonText = "Less" },
        };
        page.Created += (_, _) => owner.BeginInvoke(() =>
        {
            nint dialog = page.BoundDialog!.Handle;
            string first = Parts(dialog);
            // Opened once, it stays as wide as its details had it.
            Press(Named(dialog, "More"));
            Press(Named(dialog, "Less"));
            string before = Parts(dialog);
            Press(Named(dialog, "More"));
            string open = Parts(dialog);
            SendMessageW(dialog, Scroll, ToItsEnd, 0);
            string scrolled = Parts(dialog);
            Press(Named(dialog, "Less"));
            string after = Parts(dialog);
            Program.Say($"long details: {(open != first ? "opened" : "not opened")}, {(scrolled != open ? "scrolled" : "not scrolled")}, {(after == before ? "closed as before" : $"closed [{after}], before [{before}]")}");
            page.BoundDialog.Close();
        });
        TaskDialog.ShowDialog(owner, page);
    }

    private static nint Named(nint dialog, string name) => Each(dialog).First(each => each.Name == name).Window;

    private static void Press(nint window)
    {
        const int Space = 0x20;
        SendMessageW(window, KeyDown, Space, 0);
        SendMessageW(window, KeyUp, Space, 0);
    }

    private static string Parts(nint dialog) => string.Join("; ", Each(dialog).Select(each => $"{each.Name} {each.Place}"));

    private static unsafe IEnumerable<(nint Window, string Name, Rectangle Place)> Each(nint dialog)
    {
        List<(nint, string, Rectangle)> found = [];
        int* frame = stackalloc int[4], at = stackalloc int[4];
        char* name = stackalloc char[64];
        GetWindowRect(dialog, frame);
        for (nint each = FindWindowExW(dialog, 0, null, null); each != 0; each = FindWindowExW(dialog, each, null, null))
        {
            GetWindowRect(each, at);
            found.Add((each, new string(name, 0, GetWindowTextW(each, name, 64)), new Rectangle(at[0] - frame[0], at[1] - frame[1], at[2] - at[0], at[3] - at[1])));
        }
        return found;
    }

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint holder, nint after, string? type, string? name);

    [LibraryImport("user32")]
    private static unsafe partial int GetWindowTextW(nint window, char* into, int most);

    [LibraryImport("user32")]
    private static unsafe partial int GetWindowRect(nint window, int* into);

    [LibraryImport("user32")]
    private static partial nint SendMessageW(nint window, uint message, nint w, nint l);
}
