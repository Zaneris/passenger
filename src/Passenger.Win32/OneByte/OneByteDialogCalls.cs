namespace Passenger.Win32;

/// <summary>comdlg32's dialogs and the help window, asked for with letters of one byte: a font, a printer's settings and its names are given back so too.</summary>
[Answers(Failed = 0)]
internal static unsafe class OneByteDialogCalls
{
    private const uint MovesZeroed = 0x42;

    /// <summary>A printer's driver, name and port in a program's memory (DEVNAMES): where each begins, in letters of the kind they are of.</summary>
    private const int NamesCount = 3, NamesHeader = 8;

    /// <summary>What it names besides is a template of the program's own, which nothing here is made from.</summary>
    [HandsOn]
    public static int ChooseColorA(ColorAsked* asked) => ChooserCalls.ChooseColorW(asked);

    [HandsOn]
    public static int ChooseFontA(FontAsked* asked)
    {
        if (asked == null || asked->Font == null)
        {
            return ChooserCalls.ChooseFontW(asked);
        }
        const int StyleRoom = 64;
        FontAsked wide = *asked;
        FontDescribed font = LetteredShapes.FontOf(asked->Font);
        bool hasStyle = (asked->Flags & FontAsked.UsesStyle) != 0 && asked->Style != null;
        char* style = stackalloc char[StyleRoom];
        string named = hasStyle ? OneByte.Read((byte*)asked->Style)! : string.Empty;
        Strings.Put(named, style, StyleRoom);
        wide.Font = &font;
        wide.Style = hasStyle ? style : null;
        int answered = ChooserCalls.ChooseFontW(&wide);
        if (answered != 0)
        {
            LetteredShapes.Give(font, asked->Font);
            (asked->Points, asked->Flags, asked->Color, asked->Type) = (wide.Points, wide.Flags, wide.Color, wide.Type);
            if (hasStyle)
            {
                OneByte.Put(new string(style), (byte*)asked->Style, FontDescribed.NameLength);
            }
        }
        return answered;
    }

    [HandsOn]
    public static int PrintDlgA(PrintingAsked* asked) => asked == null ? 0 : Asks(asked, &PrintAskedCalls.PrintDlgW, (answered, _) => answered != 0);

    [HandsOn]
    public static int PrintDlgExA(PrintAskedCalls.PagesAsked* asked) =>
        asked == null ? PrintAskedCalls.PrintDlgExW(null) : Asks(asked, &PrintAskedCalls.PrintDlgExW, (answered, told) => answered == Results.Ok && told.Result != 0);

    public static int PageSetupDlgA(PageAsked* asked) => asked == null ? 0 : Asks(asked, &PrintAskedCalls.PageSetupDlgW, (answered, _) => answered != 0);

    /// <summary>Opens one of the printers' dialogs, its two pieces of memory in letters of two bytes for as long as it asks. Each one's structure has those after its size and its owner.</summary>
    private static int Asks<T>(T* asked, delegate*<T*, int> dialog, Func<int, T, bool> isChosen) where T : unmanaged
    {
        const int MemoryAt = 2;
        T wide = *asked;
        nint* lent = (nint*)&wide + MemoryAt, own = (nint*)asked + MemoryAt;
        (lent[0], lent[1]) = (Widened(own[0], WideMode), Widened(own[1], WideNames));
        int answered = dialog(&wide);
        Settle(isChosen(answered, wide), ref lent[0], ref lent[1], own[0], own[1]);
        *asked = wide;
        return answered;
    }

    private static nint Widened(nint memory, Func<nint, byte[]> turned) => memory == 0 ? 0 : Kept(0, turned(KernelCalls.GlobalLock(memory)));

    /// <summary>Gives the program its two pieces of memory back with what was chosen, and lets go of those lent for the dialog.</summary>
    private static void Settle(bool isChosen, ref nint mode, ref nint names, nint modeWas, nint namesWas)
    {
        (nint lentMode, nint lentNames) = (mode, names);
        mode = isChosen && lentMode != 0 ? Kept(modeWas, NarrowMode(KernelCalls.GlobalLock(lentMode))) : modeWas;
        names = isChosen && lentNames != 0 ? Kept(namesWas, NarrowNames(KernelCalls.GlobalLock(lentNames))) : namesWas;
        foreach (nint lent in (ReadOnlySpan<nint>)[lentMode, lentNames])
        {
            if (lent != 0)
            {
                KernelCalls.GlobalFree(lent);
            }
        }
    }

    private static nint Kept(nint memory, byte[] bytes)
    {
        memory = memory == 0 ? KernelCalls.GlobalAlloc(MovesZeroed, (nuint)bytes.Length) : KernelCalls.GlobalReAlloc(memory, (nuint)bytes.Length, MovesZeroed);
        bytes.CopyTo(new Span<byte>((void*)KernelCalls.GlobalLock(memory), bytes.Length));
        return memory;
    }

    private static byte[] WideMode(nint at)
    {
        PrintMode mode = LetteredShapes.ModeOf((void*)at);
        return new ReadOnlySpan<byte>(&mode, sizeof(PrintMode)).ToArray();
    }

    private static byte[] NarrowMode(nint at)
    {
        byte[] made = new byte[LetteredShapes.Narrowed(sizeof(PrintMode), LetteredShapes.Mode)];
        fixed (byte* into = made)
        {
            LetteredShapes.Give(*(PrintMode*)at, into);
        }
        return made;
    }

    private static byte[] WideNames(nint at) => Names(at, where => OneByte.Read((byte*)at + where)!, sizeof(char), (text, into) => System.Runtime.InteropServices.MemoryMarshal.AsBytes(text.AsSpan()).CopyTo(into));

    private static byte[] NarrowNames(nint at) => Names(at, where => new string((char*)at + where), 1, (text, into) => OneByte.Write(text, into));

    private delegate void Writes(string text, Span<byte> into);

    private static byte[] Names(nint at, Func<int, string> read, int letter, Writes write)
    {
        ushort[] header = new ReadOnlySpan<ushort>((void*)at, NamesCount + 1).ToArray();
        string[] names = [.. header.Take(NamesCount).Select(where => read(where))];
        byte[] made = new byte[NamesHeader + (names.Sum(name => name.Length + 1) * letter)];
        int place = NamesHeader / letter;
        for (int i = 0; i < NamesCount; i++)
        {
            header[i] = (ushort)place;
            write(names[i], made.AsSpan(place * letter));
            place += names[i].Length + 1;
        }
        System.Runtime.InteropServices.MemoryMarshal.AsBytes<ushort>(header).CopyTo(made);
        return made;
    }

    [HandsOn]
    public static nint HtmlHelpA(nint caller, byte* file, uint command, [HasText] nint with)
    {
        // HH_POPUP, its text behind its size, the program's instance and a number.
        const uint ShowsText = 0xE;
        const int TextAt = 24, Size = 72;
        using Lent named = Lent.Of(file);
        if (command != ShowsText || with == 0)
        {
            return HelpCalls.HtmlHelpW(caller, named.At, command, with);
        }
        byte* wide = stackalloc byte[Size];
        Buffer.MemoryCopy((void*)with, wide, Size, Size);
        using Lent text = Lent.Of(*(byte**)(with + TextAt));
        *(char**)(wide + TextAt) = text.At;
        return HelpCalls.HtmlHelpW(caller, named.At, command, (nint)wide);
    }
}
