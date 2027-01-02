namespace Passenger.Win32;

/// <summary>shell32's functions that hand a text over, of one byte a letter.</summary>
[Answers(Failed = 0)]
internal static unsafe class OneByteShellCalls
{
    public static uint DragQueryFileA(nint files, uint which, [GivesText] byte* into, uint room) => (uint)OneByte.Fill(into, (int)Math.Min(room, int.MaxValue), (made, most) => (int)ShellCalls.DragQueryFileW(files, which, made, (uint)most));

    [Same]
    public static nint ExtractAssociatedIconA(nint instance, byte* file, ushort* index) => IconCalls.ExtractAssociatedIconW(instance, null, index);

    public static uint ExtractIconExA(byte* file, int at, nint* large, nint* small, uint count)
    {
        using Lent named = Lent.Of(file);
        return MachineCalls.ExtractIconExW(named.At, at, large, small, count);
    }

    [Same]
    public static int SHDefExtractIconA(byte* file, int index, uint flags, nint* large, nint* small, uint size)
    {
        using Lent named = Lent.Of(file);
        return IconCalls.SHDefExtractIconW(named.At, index, flags, large, small, size);
    }

    public static nint SHGetFileInfoA(byte* file, uint attributes, [GivesText] MachineCalls.FileTold* into, uint size, uint what)
    {
        const uint ByItem = 0x8;
        int narrow = LetteredShapes.Narrowed(sizeof(MachineCalls.FileTold), LetteredShapes.File);
        using Lent named = (what & ByItem) != 0 ? default : Lent.Of(file);
        MachineCalls.FileTold wide = default;
        if (into != null)
        {
            LetteredShapes.Widen(into, (int)Math.Min(size, (uint)narrow), LetteredShapes.File, &wide, sizeof(MachineCalls.FileTold));
        }
        nint answered = MachineCalls.SHGetFileInfoW(named.At, attributes, &wide, (uint)sizeof(MachineCalls.FileTold), what);
        if (answered != 0 && into != null)
        {
            LetteredShapes.Narrow(&wide, sizeof(MachineCalls.FileTold), LetteredShapes.File, into, (int)Math.Min(size, (uint)narrow));
        }
        return answered;
    }

    public static int SHFileOperationA(FileOperation* asked)
    {
        using Lent from = Lent.OfList((byte*)asked->From), to = Lent.OfList((byte*)asked->To), title = Lent.Of((byte*)asked->Title);
        FileOperation wide = *asked;
        wide.From = from.At;
        wide.To = to.At;
        wide.Title = title.At;
        int answered = FileOperations.SHFileOperationW(&wide);
        (asked->Aborted, asked->Names) = (wide.Aborted, wide.Names);
        return answered;
    }

    public static int Shell_NotifyIconA(uint does, IconAsked* asked)
    {
        IconAsked wide;
        LetteredShapes.Widen(asked, (int)Math.Min(asked->Size, int.MaxValue), LetteredShapes.Icon, &wide, sizeof(IconAsked));
        wide.Size = (uint)sizeof(IconAsked);
        return TrayCalls.Shell_NotifyIconW(does, &wide);
    }
}
