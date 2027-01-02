using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>The functions asked, as Windows declares them.</summary>
internal static unsafe partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; public override readonly string ToString() => $"{X},{Y}"; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; public RECT(int l, int t, int r, int b) => (Left, Top, Right, Bottom) = (l, t, r, b); public override readonly string ToString() => $"{Left},{Top},{Right},{Bottom}"; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG { public nint Hwnd; public uint Message; public nint W, L; public uint Time; public POINT At; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASSW { public uint Style; public nint Proc; public int ClassExtra, WindowExtra; public nint Instance, Icon, Cursor, Background; public char* Menu; public char* Name; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS { public nint Hwnd, After; public int X, Y, Cx, Cy; public uint Flags; }

    [StructLayout(LayoutKind.Sequential)]
    public struct PAINTSTRUCT { public nint Hdc; public int Erase; public RECT Area; public int Restore, Update; public fixed byte Reserved[32]; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPLACEMENT { public uint Length, Flags, Show; public POINT Min, Max; public RECT Normal; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MINMAXINFO { public POINT Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }

    [StructLayout(LayoutKind.Sequential)]
    public struct STYLESTRUCT { public uint Old, New; }

    [StructLayout(LayoutKind.Sequential)]
    public struct SCROLLINFO { public uint Size, Mask; public int Min, Max; public uint Page; public int Pos, Track; }

    /// <summary>One thing done with the mouse or a key; a key's number and flags lie where the mouse's place does.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT { public uint Type; private readonly uint padding; public int X, Y, MouseData; public uint Flags, Time; public nint Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct TRACKMOUSEEVENT { public uint Size, Flags; public nint Window; public uint HoverTime; }

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial int MessageBoxW(nint owner, string? text, string? caption, uint kind);
    [LibraryImport("user32")] public static partial int EndDialog(nint hwnd, nint result);
    [LibraryImport("user32")] public static partial int SetCursorPos(int x, int y);
    [LibraryImport("uxtheme", StringMarshalling = StringMarshalling.Utf16)] public static partial int SetWindowTheme(nint hwnd, string? name, string? ids);
    [LibraryImport("user32")] public static partial uint SendInput(uint count, INPUT* inputs, int size);
    [LibraryImport("user32")] public static partial int TrackMouseEvent(TRACKMOUSEEVENT* asked);
    [LibraryImport("user32")] public static partial int TranslateMessage(MSG* message);
    [LibraryImport("user32")] public static partial ushort RegisterClassW(WNDCLASSW* described);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial int UnregisterClassW(string name, nint instance);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial int GetClassInfoW(nint instance, string name, WNDCLASSW* into);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial nint CreateWindowExW(uint ex, string name, string? title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [LibraryImport("user32")] public static partial int DestroyWindow(nint hwnd);
    [LibraryImport("user32")] public static partial nint DefWindowProcW(nint hwnd, uint message, nint w, nint l);
    [LibraryImport("user32")] public static partial int ShowWindow(nint hwnd, int command);
    [LibraryImport("user32")] public static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [LibraryImport("user32")] public static partial nint BeginDeferWindowPos(int count);
    [LibraryImport("user32")] public static partial nint DeferWindowPos(nint held, nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [LibraryImport("user32")] public static partial int EndDeferWindowPos(nint held);
    [LibraryImport("user32")] public static partial nint SetParent(nint hwnd, nint parent);
    [LibraryImport("user32")] public static partial nint GetParent(nint hwnd);
    [LibraryImport("user32")] public static partial nint GetDesktopWindow();
    [LibraryImport("user32")] public static partial nint GetAncestor(nint hwnd, uint which);
    [LibraryImport("user32")] public static partial nint GetWindow(nint hwnd, uint which);
    [LibraryImport("user32")] public static partial int IsWindow(nint hwnd);
    [LibraryImport("user32")] public static partial int IsWindowVisible(nint hwnd);
    [LibraryImport("user32")] public static partial int IsWindowEnabled(nint hwnd);
    [LibraryImport("user32")] public static partial nint ChildWindowFromPointEx(nint hwnd, POINT point, uint passes);
    [LibraryImport("user32")] public static partial int IsChild(nint parent, nint hwnd);
    [LibraryImport("user32")] public static partial int EnableWindow(nint hwnd, int enable);
    [LibraryImport("user32")] public static partial nint SetFocus(nint hwnd);
    [LibraryImport("user32")] public static partial nint GetFocus();
    [LibraryImport("user32")] public static partial nint GetActiveWindow();
    [LibraryImport("user32")] public static partial nint SetActiveWindow(nint hwnd);
    [LibraryImport("user32")] public static partial nint SetCapture(nint hwnd);
    [LibraryImport("user32")] public static partial nint GetCapture();
    [LibraryImport("user32")] public static partial int ReleaseCapture();
    [LibraryImport("user32")] public static partial int GetComboBoxInfo(nint hwnd, void* into);
    [LibraryImport("user32", SetLastError = true)] public static partial int GetScrollBarInfo(nint hwnd, int which, int* info);
    [LibraryImport("user32")] public static partial int GetWindowRect(nint hwnd, RECT* into);
    [LibraryImport("user32")] public static partial int GetClientRect(nint hwnd, RECT* into);
    [LibraryImport("user32")] public static partial int MapWindowPoints(nint from, nint to, POINT* points, uint count);
    [LibraryImport("user32", SetLastError = true)] public static partial nint CreateWindowStationW(nint name, uint flags, uint access, nint security);
    [LibraryImport("user32", SetLastError = true)] public static partial int SetProcessWindowStation(nint station);
    [LibraryImport("user32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)] public static partial nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);
    [LibraryImport("user32", SetLastError = true)] public static partial int SetThreadDesktop(nint desktop);
    [LibraryImport("user32")] public static partial int GetKeyboardState(byte* keys);
    [LibraryImport("user32")] public static partial int SetKeyboardState(byte* keys);
    [LibraryImport("user32")] public static partial int GetCaretPos(POINT* into);
    [LibraryImport("user32")] public static partial int ClientToScreen(nint hwnd, POINT* point);
    [LibraryImport("user32")] public static partial int ScreenToClient(nint hwnd, POINT* point);
    [LibraryImport("user32")] public static partial int AdjustWindowRectEx(RECT* area, uint style, int menu, uint ex);
    [LibraryImport("user32")] public static partial nint GetWindowLongPtrW(nint hwnd, int index);
    [LibraryImport("user32")] public static partial nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [LibraryImport("user32")] public static partial nint GetClassLongPtrW(nint hwnd, int index);
    [LibraryImport("user32")] public static partial int GetClassNameW(nint hwnd, char* into, int most);
    [LibraryImport("user32")] public static partial int GetWindowTextW(nint hwnd, char* into, int most);
    [LibraryImport("user32")] public static partial int GetWindowTextLengthW(nint hwnd);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial int SetWindowTextW(nint hwnd, string? text);
    [LibraryImport("user32")] public static partial int GetWindowPlacement(nint hwnd, WINDOWPLACEMENT* into);
    [LibraryImport("user32")] public static partial int SetWindowPlacement(nint hwnd, WINDOWPLACEMENT* from);
    [LibraryImport("user32")] public static partial nint GetDlgItem(nint hwnd, int id);
    [LibraryImport("user32")] public static partial int EnumChildWindows(nint hwnd, nint call, nint param);
    [LibraryImport("user32")] public static partial int SetWindowRgn(nint hwnd, nint region, int redraw);
    [LibraryImport("user32")] public static partial int GetWindowRgn(nint hwnd, nint region);
    [LibraryImport("user32")] public static partial nint SendMessageW(nint hwnd, uint message, nint w, nint l);
    [LibraryImport("user32")] public static partial int PostMessageW(nint hwnd, uint message, nint w, nint l);
    [LibraryImport("user32")] public static partial int PeekMessageW(MSG* message, nint hwnd, uint first, uint last, uint remove);
    [LibraryImport("user32")] public static partial nint DispatchMessageW(MSG* message);
    [LibraryImport("user32")] public static partial void PostQuitMessage(int code);
    [LibraryImport("user32")] public static partial nint SetTimer(nint hwnd, nint id, uint every, nint call);
    [LibraryImport("user32")] public static partial int KillTimer(nint hwnd, nint id);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial uint RegisterWindowMessageW(string name);
    [LibraryImport("user32")] public static partial nint BeginPaint(nint hwnd, PAINTSTRUCT* paint);
    [LibraryImport("user32")] public static partial int EndPaint(nint hwnd, PAINTSTRUCT* paint);
    [LibraryImport("user32")] public static partial int InvalidateRect(nint hwnd, RECT* area, int erase);
    [LibraryImport("user32")] public static partial int ValidateRect(nint hwnd, RECT* area);
    [LibraryImport("user32")] public static partial int RedrawWindow(nint hwnd, RECT* area, nint region, uint flags);
    [LibraryImport("user32")] public static partial int UpdateWindow(nint hwnd);
    [LibraryImport("user32")] public static partial int GetUpdateRect(nint hwnd, RECT* area, int erase);
    [LibraryImport("user32")] public static partial nint GetDC(nint hwnd);
    [LibraryImport("user32")] public static partial nint GetWindowDC(nint hwnd);
    [LibraryImport("user32")] public static partial int ReleaseDC(nint hwnd, nint hdc);
    [LibraryImport("user32")] public static partial nint WindowFromDC(nint hdc);
    [LibraryImport("user32")] public static partial int SetScrollInfo(nint hwnd, int bar, SCROLLINFO* info, int redraw);
    [LibraryImport("user32")] public static partial int GetScrollInfo(nint hwnd, int bar, SCROLLINFO* info);
    [LibraryImport("user32")] public static partial int ShowScrollBar(nint hwnd, int bar, int show);
    [LibraryImport("user32")] public static partial int PrintWindow(nint hwnd, nint hdc, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    public struct TEXTMETRICW
    {
        public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AverageWidth, MaxWidth, Weight, Overhang, AspectX, AspectY;
        public char First, Last, Default, Break;
        public byte Italic, Underlined, StruckOut, PitchAndFamily, CharSet;
    }

    [LibraryImport("gdi32")] public static partial nint CreateCompatibleDC(nint hdc);
    [LibraryImport("gdi32")] public static partial int DeleteDC(nint hdc);
    [LibraryImport("gdi32")] public static partial nint SelectObject(nint hdc, nint handle);
    [LibraryImport("gdi32")] public static partial int DeleteObject(nint handle);
    [LibraryImport("gdi32")] public static partial int GetTextMetricsW(nint hdc, TEXTMETRICW* metrics);
    [LibraryImport("gdi32")] public static partial int GetCharWidth32W(nint hdc, uint first, uint last, int* widths);
    [LibraryImport("gdi32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeout, uint charset, uint outPrecision, uint clipPrecision, uint quality, uint pitch, string face);

    [LibraryImport("gdi32")] public static partial nint CreateRectRgn(int l, int t, int r, int b);
    [LibraryImport("gdi32")] public static partial int GetClipBox(nint hdc, RECT* box);
    [LibraryImport("gdi32")] public static partial int CombineRgn(nint into, nint one, nint other, int mode);
    [LibraryImport("gdi32")] public static partial uint GetRegionData(nint region, uint room, void* into);
}
