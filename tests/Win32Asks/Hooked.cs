using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What a program's hooks on its own thread are told (SetWindowsHookEx): of windows made, brought to the front and ended, of messages taken and sent, of keys
/// and the mouse, and what comes of a hook that refuses. The mouse and the keys are used by the system's own functions, as in Clicks.</summary>
internal static unsafe partial class Hooked
{
    private const int OfSent = 4, OfAnswered = 12, OfTaken = 3, OfKeys = 2, OfMouse = 7, OfWindows = 5, OfAllKeys = 13, OfAllMouse = 14;
    private const uint Overlapped = 0x00CF0000, Child = 0x40000000, Visible = 0x10000000;

    [LibraryImport("user32", SetLastError = true)] private static partial nint SetWindowsHookExW(int kind, delegate* unmanaged<int, nint, nint, nint> hook, nint module, uint thread);
    [LibraryImport("user32", SetLastError = true)] private static partial int UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32")] private static partial nint CallNextHookEx(nint hook, int code, nint w, nint l);
    [LibraryImport("kernel32")] private static partial uint GetCurrentThreadId();
    [LibraryImport("kernel32")] private static partial nint GetModuleHandleW(nint name);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial int SetDlgItemTextW(nint window, int id, string text);

    private static readonly List<string> Log = [];
    private static readonly Dictionary<nint, string> Known = [];
    private static readonly Dictionary<int, nint> Set = [];

    /// <summary>What a hook does beside telling: gives back something other than what the next one does.</summary>
    private static Func<int, int, nint, nint, nint?>? does;

    private static string NameOf(nint window)
    {
        if (window == 0 || Known.TryGetValue(window, out string? name) is false)
        {
            char* text = stackalloc char[40];
            return window == 0 ? "none" : new string(text, 0, GetClassNameW(window, text, 40));
        }
        return name;
    }

    private static nint Tell(int kind, string said, int code, nint w, nint l)
    {
        Log.Add(said);
        return does?.Invoke(kind, code, w, l) ?? CallNextHookEx(Set.GetValueOrDefault(kind), code, w, l);
    }

    [UnmanagedCallersOnly]
    private static nint Windows(int code, nint w, nint l)
    {
        string said = code switch
        {
            0 => $"move {NameOf(w)} {(l == 0 ? "nowhere" : *(RECT*)l)}", 1 => $"stand {NameOf(w)} {l & 0xFFFF}", 3 => $"make {NameOf(w)} visible {IsWindowVisible(w)}", 4 => $"end {NameOf(w)}",
            5 => $"front {NameOf(w)} by {(*(int*)l != 0 ? "mouse" : "program")} from {NameOf(((nint*)l)[1])}", 6 => $"click skipped {w:X}", 7 => $"key skipped {w:X}", 8 => $"command {w & 0xFFF0:X}", 9 => $"keys to {NameOf(w)} from {NameOf(l)}",
            _ => $"code {code}",
        };
        return Tell(OfWindows, said, code, w, l);
    }

    [UnmanagedCallersOnly]
    private static nint Taken(int code, nint w, nint l)
    {
        MSG* message = (MSG*)l;
        return message->Message is 0x401 or 0x100 or 0x101 or 0x102 or 0x201 ? Tell(OfTaken, $"taken {message->Message:X} {(w == 1 ? "for good" : "looked at")} {message->W:X}", code, w, l) : CallNextHookEx(0, code, w, l);
    }

    [UnmanagedCallersOnly]
    private static nint Sent(int code, nint w, nint l) => ((uint*)l)[4] is 0x402 ? Tell(OfSent, $"sent {((uint*)l)[4]:X} {((nint*)l)[1]:X} from {w}", code, w, l) : CallNextHookEx(0, code, w, l);

    [UnmanagedCallersOnly]
    private static nint Answered(int code, nint w, nint l) => ((uint*)l)[6] is 0x402 ? Tell(OfAnswered, $"answered {((uint*)l)[6]:X} {((nint*)l)[2]:X} with {((nint*)l)[0]}", code, w, l) : CallNextHookEx(0, code, w, l);

    [UnmanagedCallersOnly]
    private static nint Keys(int code, nint w, nint l) => Tell(OfKeys, $"key {w:X} {(uint)l >> 29:X} {l & 0xFFFF} code {code}", code, w, l);

    [UnmanagedCallersOnly]
    private static nint AllKeys(int code, nint w, nint l) => Tell(OfAllKeys, $"any key {w:X} {*(uint*)l:X} {((uint*)l)[2] & 0xEF:X}", code, w, l);

    /// <summary>MOUSEHOOKSTRUCTEX: where, over which window, what part of it, and how far the wheel turned.</summary>
    [UnmanagedCallersOnly]
    private static nint Mouse(int code, nint w, nint l) => w == 0x200 ? CallNextHookEx(0, code, w, l) : Tell(OfMouse, $"mouse {w:X} over {NameOf(((nint*)l)[1])} part {((uint*)l)[4]} turned {((int*)l)[8] >> 16}", code, w, l);

    [UnmanagedCallersOnly]
    private static nint AllMouse(int code, nint w, nint l) => w == 0x200 ? CallNextHookEx(0, code, w, l) : Tell(OfAllMouse, $"any mouse {w:X} {((int*)l)[2] >> 16}", code, w, l);

    [UnmanagedCallersOnly]
    private static nint Proc(nint window, uint message, nint w, nint l)
    {
        if (message is 0x401 or 0x402 or 0x100 or 0x102 or 0x201)
        {
            Log.Add($"{NameOf(window)} has {message:X} {w:X}");
        }
        return message == 0x402 ? w + 1 : DefWindowProcW(window, message, w, l);
    }

    private static void Hook(params int[] kinds)
    {
        foreach (int kind in kinds)
        {
            delegate* unmanaged<int, nint, nint, nint> hook = kind switch { OfWindows => &Windows, OfTaken => &Taken, OfSent => &Sent, OfAnswered => &Answered, OfKeys => &Keys, OfMouse => &Mouse, OfAllKeys => &AllKeys, _ => &AllMouse };
            Set[kind] = kind is OfAllKeys or OfAllMouse ? SetWindowsHookExW(kind, hook, GetModuleHandleW(0), 0) : SetWindowsHookExW(kind, hook, 0, GetCurrentThreadId());
        }
    }

    private static string Unhook()
    {
        string told = string.Join(' ', Set.Values.Select(UnhookWindowsHookEx));
        Set.Clear();
        does = null;
        return told;
    }

    private static void Each(string asked, Action step)
    {
        Clicks.Pump();
        Log.Clear();
        step();
        Clicks.Pump();
        Program.Tell(asked, string.Join("; ", Log));
    }

    private static nint Make(string name, uint style, int x, int y, int width, int height, nint parent)
    {
        nint made = CreateWindowExW(0, "Hooked", name, style, x, y, width, height, parent, 0, 0, 0);
        Known[made] = name;
        return made;
    }

    private static void Key(ushort key)
    {
        for (uint up = 0; up <= 2; up += 2)
        {
            INPUT input = new() { Type = 1 };
            ((ushort*)&input.X)[0] = key;
            ((uint*)&input.X)[1] = up;
            SendInput(1, &input, sizeof(INPUT));
        }
    }

    public static void Ask()
    {
        fixed (char* name = "Hooked")
        {
            WNDCLASSW described = new() { Proc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Proc, Name = name, Background = 16 };
            RegisterClassW(&described);
        }
        nint first = 0, one = 0, other = 0;
        Hook(OfWindows);
        Each("a window made", () => first = Make("first", Overlapped, 100, 100, 300, 200, 0));
        Each("one within it", () => one = Make("one", Child | Visible, 10, 10, 80, 60, first));
        Each("shown", () => ShowWindow(first, 1));
        Each("the keys given", () => SetFocus(one));
        Each("the keys given again", () => SetFocus(one));
        other = Make("other", Overlapped, 500, 100, 200, 200, 0);
        Each("another shown", () => ShowWindow(other, 1));
        Each("moved", () => SetWindowPos(other, 0, 520, 120, 200, 200, 0x14));
        Each("the first back in front", () => SetActiveWindow(first));
        Each("made small", () => ShowWindow(other, 6));
        Each("as it was", () => ShowWindow(other, 9));
        Each("made large", () => ShowWindow(other, 3));
        Each("asked to close", () => SendMessageW(other, 0x112, 0xF060, 0));
        does = (_, code, _, _) => code is 5 or 9 ? 1 : null;
        Each("the front refused", () => ShowWindow(Make("refused", Overlapped, 700, 100, 200, 200, 0), 1));
        Program.Tell("then in front", NameOf(GetActiveWindow()));
        does = null;
        SetFocus(one);
        does = (_, code, _, _) => code is 9 ? 1 : null;
        Each("the keys refused", () => SetFocus(first));
        Program.Tell("then with the keys", NameOf(GetFocus()));
        does = (_, code, _, _) => code == 3 ? 1 : null;
        Each("making refused", () => Program.Tell("a window whose making is refused", $"{Make("none", Overlapped, 0, 0, 10, 10, 0)}"));
        does = (_, code, _, _) => code == 4 ? 1 : null;
        Each("the end refused", () => DestroyWindow(first));
        Program.Tell("then there", $"{IsWindow(first)}");
        does = null;
        Program.Tell("taken off", Unhook());

        first = Make("first", Overlapped, 100, 100, 300, 200, 0);
        SetWindowPos(first, -1, 0, 0, 0, 0, 0x43);
        SetActiveWindow(first);
        SetFocus(first);
        Hook(OfTaken, OfSent, OfAnswered);
        Each("one posted", () => PostMessageW(first, 0x401, 7, 0));
        Each("one sent", () => SendMessageW(first, 0x402, 7, 0));
        does = (kind, _, _, l) =>
        {
            ((MSG*)l)->W = kind == OfTaken ? 9 : ((MSG*)l)->W;
            return null;
        };
        Each("one posted and changed", () => PostMessageW(first, 0x401, 7, 0));
        does = (_, _, _, _) => 1;
        Each("one posted and refused", () => PostMessageW(first, 0x401, 7, 0));
        Unhook();

        Hook(OfTaken, OfKeys, OfMouse, OfAllKeys, OfAllMouse);
        Each("a key", () => Key(0x41));
        does = (kind, _, _, _) => kind == OfKeys ? 1 : null;
        Each("a key its own thread's hook refuses", () => Key(0x41));
        does = (kind, _, _, _) => kind == OfAllKeys ? 1 : null;
        Each("a key any thread's refuses", () => Key(0x41));
        does = null;
        Clicks.At(first, 50, 50);
        Each("a click", Clicks.Press);
        Each("the wheel", () => Clicks.Mouse(0x800, 120));
        does = (kind, _, _, _) => kind == OfMouse ? 1 : null;
        Each("a click its own thread's hook refuses", Clicks.Press);
        does = (kind, _, _, _) => kind == OfAllMouse ? 1 : null;
        Each("a click any thread's refuses", Clicks.Press);
        Unhook();
        Each("a key with none left", () => Key(0x41));

        Boxes(first);
        Wrong();
        DestroyWindow(first);
        DestroyWindow(other);
    }

    /// <summary>A message box as programs put it elsewhere and name its buttons: by the hook that hears it come to the front.</summary>
    private static void Boxes(nint owner)
    {
        Hook(OfWindows);
        nint box = 0;
        List<string> then = [];
        does = (_, code, w, _) =>
        {
            if (code == 5 && box == 0 && NameOf(w) == "#32770")
            {
                box = w;
                SetWindowPos(w, 0, 40, 50, 0, 0, 0x15);
                then.Add($"{SetDlgItemTextW(w, 1, "Fine")} {(GetDlgItem(w, 2) == 0 ? "no second" : "a second")}");
                PostMessageW(w, 0x401, 0, 0);
                SetTimer(w, 77, 200, (nint)(delegate* unmanaged<nint, uint, nint, uint, void>)&Answer);
            }
            return null;
        };
        Each("a message box", () => then.Add($"{MessageBoxW(owner, "Words", "Title", 0)}"));
        Program.Tell("the box, its button named at the front", string.Join(' ', then));
        Program.Tell("where it then was, and the button's words", boxTold);
        Unhook();
    }

    private static string boxTold = string.Empty;

    [UnmanagedCallersOnly]
    private static void Answer(nint window, uint message, nint id, uint time)
    {
        KillTimer(window, id);
        RECT at;
        GetWindowRect(window, &at);
        char* words = stackalloc char[40];
        boxTold = $"{at.Left},{at.Top} {new string(words, 0, GetWindowTextW(GetDlgItem(window, 2), words, 40))}";
        EndDialog(window, 1);
    }

    private static void Wrong()
    {
        nint made = SetWindowsHookExW(OfWindows, &Windows, 0, 0xFFFFFFF0);
        Program.Tell("a thread there isn't", $"{made} {Marshal.GetLastPInvokeError()}");
        made = SetWindowsHookExW(OfWindows, &Windows, 0, 0);
        Program.Tell("every thread, by no module", $"{made} {Marshal.GetLastPInvokeError()}");
        made = SetWindowsHookExW(99, &Windows, 0, GetCurrentThreadId());
        Program.Tell("a kind there isn't", $"{made} {Marshal.GetLastPInvokeError()}");
        Program.Tell("a hook there isn't taken off", $"{UnhookWindowsHookEx(5)} {Marshal.GetLastPInvokeError()}");
        made = SetWindowsHookExW(OfWindows, &Windows, 0, GetCurrentThreadId());
        Program.Tell("one taken off twice", $"{UnhookWindowsHookEx(made)} {UnhookWindowsHookEx(made)}");
    }
}
