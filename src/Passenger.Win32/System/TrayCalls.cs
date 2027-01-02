using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>NOTIFYICONDATAW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct IconAsked
{
    public uint Size;
    public nint Window;
    public uint Id;
    public uint Given;
    public uint Message;
    public nint Icon;
    public fixed char Tip[128];
    public uint State;
    public uint StateMask;
    public fixed char Text[256];
    public uint Version;
    public fixed char Title[64];
    public uint Kind;
    public Guid Name;
    public nint NoteIcon;
}

/// <summary>shell32's part of the notification area.</summary>
[Answers(Failed = 0)]
internal static unsafe class TrayCalls
{
    public static int Shell_NotifyIconW(uint does, IconAsked* asked)
    {
        const uint Add = 0, Change = 1, Remove = 2, SetFocus = 3, SetVersion = 4;
        const uint GivesMessage = 0x1, GivesIcon = 0x2, GivesTip = 0x4, GivesNote = 0x10;
        IconKey key = new(asked->Window, asked->Id);
        bool Has(uint part) => (asked->Given & part) != 0;
        SkiaSharp.SKBitmap? picture = Has(GivesIcon) ? Handles.Of<GdiIcon>(asked->Icon)?.Picture.Copy() : null;
        string? tip = Has(GivesTip) ? new string(asked->Tip) : null;
        switch (does)
        {
            case Add:
                return Desk.Of(asked->Window) is not null && Tray.Add(key, asked->Message, picture, tip ?? string.Empty) ? 1 : 0;
            case Change:
                bool isThere = Tray.Change(key, Has(GivesMessage) ? asked->Message : null, (picture, Has(GivesIcon)), tip);
                const uint Kinds = 3;
                if (Has(GivesNote) && new string(asked->Text) is { Length: > 0 } text)
                {
                    return Tray.Note(new ShownNote(key, new string(asked->Title), text, (NoteKind)(asked->Kind & Kinds))) ? 1 : 0;
                }
                return isThere ? 1 : 0;
            case Remove:
                return Tray.Remove(key) ? 1 : 0;
            case SetFocus or SetVersion:
                return 1;
            default:
                return 0;
        }
    }
}
