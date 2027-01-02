using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What Windows Forms asks of the shell, the desktop's compositor, an input method and the session: none
/// is here, as a host of designs speaks to none, so each is answered as where there is none.</summary>
[Answers(Failed = Results.Failed)]
internal static unsafe class ShellCalls
{
    /// <summary>A file's name of those handed over, by its number, or how many there are for -1; the length of the name.</summary>
    public static uint DragQueryFileW(nint files, uint which, char* into, uint room)
    {
        List<string> names = Dropped.In(files);
        if (which == uint.MaxValue)
        {
            return (uint)names.Count;
        }
        string? name = names.ElementAtOrDefault((int)which);
        return name is null ? 0 : into == null ? (uint)name.Length : (uint)Strings.Put(name, into, (int)room);
    }

    [Same]
    public static void DragAcceptFiles(nint window, int accept)
    {
    }

    /// <summary>A box completed by the system's own words: its addresses and files are none here, so it only completes no more what a program's words did.</summary>
    public static int SHAutoComplete(nint window, uint flags)
    {
        Builtin.Of<EditBox>(Desk.Of(window))?.Completes?.End();
        return Results.Ok;
    }

    /// <summary>What a program holds for an input method. There is one for every window: how it composes is the system's own affair.</summary>
    private const nint Composes = 1;

    /// <summary>With none given, nothing typed in the window is composed until it is given one again. Windows Forms does so only where the keyboard's
    /// language is Chinese, Japanese or Korean: a password's box refuses by itself.</summary>
    public static nint ImmAssociateContext(nint handle, nint context)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        nint before = window.IsComposedIn ? Composes : 0;
        if (before != 0 != (context != 0))
        {
            window.IsComposedIn = context != 0;
            Desk.Mine.Caret.Tell(window);
            if (Desk.Focus == handle)
            {
                Desk.Mine.Input.TellComposed();
            }
        }
        return before;
    }

    public static nint ImmGetContext(nint window) => Desk.Of(window) is { IsComposedIn: true } ? Composes : 0;

    [Same]
    public static nint ImmCreateContext() => Composes;

    [Same]
    public static int ImmDestroyContext(nint context) => 1;

    public static int ImmReleaseContext(nint window, nint context) => 1;

    public static int ImmGetOpenStatus(nint context) => 0;

    public static void InitCommonControls()
    {
    }

    public static int InitCommonControlsEx(void* which) => 1;

    /// <summary>How the system frames a window is its own affair, but one that asks for a dark title bar is dark itself, which what the
    /// layer shows over it goes by.</summary>
    public static int DwmSetWindowAttribute(nint window, uint attribute, void* value, uint size)
    {
        const uint DarkTitleBefore = 19, DarkTitle = 20;
        if (attribute is DarkTitle or DarkTitleBefore && value != null && size >= sizeof(int) && Desk.Of(window) is { } titled)
        {
            titled.IsDark = *(int*)value != 0;
        }
        else
        {
            Failures.Same($"{nameof(DwmSetWindowAttribute)} of {attribute}");
        }
        return Results.Ok;
    }

    /// <summary>Whether its title bar was asked to be dark; nothing else of its frame is the layer's to tell.</summary>
    public static int DwmGetWindowAttribute(nint window, uint attribute, void* value, uint size)
    {
        const uint DarkTitleBefore = 19, DarkTitle = 20;
        if (attribute is not (DarkTitle or DarkTitleBefore) || value == null || size < sizeof(int) || Desk.Of(window) is not { } titled)
        {
            return Results.InvalidArgument;
        }
        *(int*)value = titled.IsDark ? 1 : 0;
        return Results.Ok;
    }

    [Same]
    public static int WTSRegisterSessionNotification(nint window, uint flags) => 1;

    public static int WTSUnRegisterSessionNotification(nint window) => 1;

    /// <summary>A file or folder that is there, by its path, as one of the shell's items.</summary>
    public static int SHCreateItemFromParsingName(char* path, nint context, Guid* face, nint* made)
    {
        *made = 0;
        return There(path) is { } at ? ComCalls.Made(new ShellItem(at), *face, made) : NotFound;
    }

    /// <summary>The same as an ITEMIDLIST, whose one part here holds the path; what it is given is let go of as any of COM's memory.</summary>
    public static int SHParseDisplayName(char* path, nint context, nint* list, uint asked, uint* attributes)
    {
        const int Length = 2, End = 2;
        *list = 0;
        if (There(path) is not { } at)
        {
            return NotFound;
        }
        int size = Length + (at.Length * sizeof(char));
        byte* made = (byte*)Marshal.AllocCoTaskMem(size + End);
        *(ushort*)made = (ushort)size;
        at.AsSpan().CopyTo(new Span<char>(made + Length, at.Length));
        *(ushort*)(made + size) = 0;
        *list = (nint)made;
        if (attributes != null)
        {
            new ShellItem(at).GetAttributes(asked, attributes);
        }
        return Results.Ok;
    }

    public static int SHCreateShellItem(nint parentList, nint parent, nint list, nint* item)
    {
        *item = 0;
        return PathOf(list) is { } path ? ComCalls.Made(new ShellItem(path), typeof(IShellItem).GUID, item) : Results.InvalidArgument;
    }

    public static int SHGetPathFromIDListEx(nint list, char* into, uint most, int how) => PathOf(list) is { } path && Strings.Put(Answers.PathShown(path), into, (int)most) > 0 ? 1 : 0;

    private const int NotFound = unchecked((int)0x80070002);

    private static string? There(char* path) => Path.TrimEndingDirectorySeparator(Answers.PathAt(new string(path))) is { Length: > 0 } at && Path.Exists(at) ? Path.GetFullPath(at) : null;

    private static string? PathOf(nint list) => list == 0 || *(ushort*)list <= sizeof(ushort) ? null : new string((char*)(list + sizeof(ushort)), 0, (*(ushort*)list - sizeof(ushort)) / sizeof(char));
}
