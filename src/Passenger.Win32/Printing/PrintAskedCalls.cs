using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>comdlg32's functions about printing: the default printer, and the dialogs for printing and for a page.</summary>
[Answers]
internal static unsafe class PrintAskedCalls
{
    /// <summary>Why a dialog could not be (CDERR_, PDERR_).</summary>
    private const uint WrongSize = 0x1, NoHook = 0xB, DefaultWithMode = 0x1003, NoPrinter = 0x1008, NotBegun = 0x1006;

    /// <summary>DEVNAMES: where in it each name begins, counted in letters, and whether the printer is the default.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NamesHeld
    {
        public ushort Driver, Device, Output, IsDefault;
    }

    /// <summary>PRINTPAGERANGE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct PageRange
    {
        public uint From, To;
    }

    /// <summary>PRINTDLGEXW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct PagesAsked
    {
        public uint Size;
        public nint Owner, Mode, Names, Context;
        public uint Flags, Flags2, Excluded, RangeCount, MostRanges;
        public PageRange* Ranges;
        public uint Least, Most, Copies;
        public nint Instance;
        public char* Template;
        public nint Listener;
        public uint PageCount;
        public nint* Pages;
        public uint First, Result;
    }

    private static int Fails(uint error)
    {
        ChooserCalls.Error = error;
        return 0;
    }

    /// <summary>The printer the names in memory say, or the default where they say none that is here.</summary>
    private static Printer? Named(nint names)
    {
        if (names == 0)
        {
            return Printers.Default;
        }
        NamesHeld* held = (NamesHeld*)KernelCalls.GlobalLock(names);
        return Printers.Find(new string((char*)held + held->Device)) ?? Printers.Default;
    }

    private static PrintMode ModeIn(nint memory, Printer printer) => PrintMode.Of(printer).With(memory == 0 ? null : (PrintMode*)KernelCalls.GlobalLock(memory), printer);

    /// <summary>A printer's settings in memory a program keeps, in place of what it gave.</summary>
    private static void Keep(ref nint memory, PrintMode mode)
    {
        const uint MovesZeroed = 0x42;
        memory = memory == 0 ? KernelCalls.GlobalAlloc(MovesZeroed, (nuint)sizeof(PrintMode)) : KernelCalls.GlobalReAlloc(memory, (nuint)sizeof(PrintMode), MovesZeroed);
        *(PrintMode*)KernelCalls.GlobalLock(memory) = mode;
    }

    private static void Keep(ref nint memory, Printer printer, bool intoFile)
    {
        const uint MovesZeroed = 0x42;
        string output = intoFile ? "FILE:" : SpoolCalls.Port;
        int letters = (sizeof(NamesHeld) / sizeof(char)) + SpoolCalls.Driver.Length + printer.Name.Length + output.Length + 3;
        memory = memory == 0 ? KernelCalls.GlobalAlloc(MovesZeroed, (nuint)(letters * sizeof(char))) : KernelCalls.GlobalReAlloc(memory, (nuint)(letters * sizeof(char)), MovesZeroed);
        char* at = (char*)KernelCalls.GlobalLock(memory);
        ushort driver = (ushort)(sizeof(NamesHeld) / sizeof(char)), device = (ushort)(driver + SpoolCalls.Driver.Length + 1), port = (ushort)(device + printer.Name.Length + 1);
        *(NamesHeld*)at = new NamesHeld { Driver = driver, Device = device, Output = port, IsDefault = printer.IsDefault ? (ushort)1 : (ushort)0 };
        Strings.Put(SpoolCalls.Driver, at + driver, SpoolCalls.Driver.Length + 1);
        Strings.Put(printer.Name, at + device, printer.Name.Length + 1);
        Strings.Put(output, at + port, output.Length + 1);
    }

    /// <summary>What was chosen, where the program asked from: copies are the printer's to make where it said so, else its own.</summary>
    private static void Give(PrintingChosen chosen, ref nint mode, ref nint names, ref nint context, out int copies)
    {
        PrintMode given = chosen.Mode;
        bool isPrinters = chosen.Has(PrintingAsked.ModeCopies | PrintingAsked.OnlyDefault);
        (given.Copies, given.Collate, copies) = isPrinters ? ((short)chosen.Copies, given.Collate, 1) : ((short)1, (short)0, chosen.Copies);
        Keep(ref mode, given);
        Keep(ref names, chosen.Printer, chosen.Has(PrintingAsked.IntoFile));
        if (chosen.Has(PrintingAsked.GivesContext | PrintingAsked.GivesInformation))
        {
            context = PrintCalls.ContextOf(chosen.Printer.Name, &given);
        }
    }

    /// <summary>What both dialogs' structures begin with.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct AskedFirst
    {
        public uint Size;
        public nint Owner, Mode, Names;
    }

    /// <summary>The printer either dialog begins with, or that only is asked after; none where that can't be, which is said. Nothing is read of a structure that isn't whole.</summary>
    private static Printer? Begun(AskedFirst* asked, int size, uint* flags, uint hasHook, nint* hook, out bool onlyDefault)
    {
        bool isWhole = asked != null && asked->Size == size;
        onlyDefault = isWhole && (*flags & PrintingAsked.OnlyDefault) != 0;
        Printer? printer = !isWhole ? null : onlyDefault ? Printers.Default : Named(asked->Names);
        Fails(!isWhole ? WrongSize : !onlyDefault && (*flags & hasHook) != 0 && *hook == 0 ? NoHook : onlyDefault && (asked->Mode != 0 || asked->Names != 0) ? DefaultWithMode : printer is null ? NoPrinter : 0);
        return ChooserCalls.Error == 0 ? printer : null;
    }

    private static bool IsWithin(int page, PrintingAsked* asked) => page >= asked->Least && page <= asked->Most;

    [HandsOn]
    public static int PrintDlgW(PrintingAsked* asked)
    {
        if (Begun((AskedFirst*)asked, sizeof(PrintingAsked), &asked->Flags, PrintingAsked.HasHook, &asked->Hook, out bool onlyDefault) is not { } printer)
        {
            return 0;
        }
        if (!onlyDefault && (asked->Flags & PrintingAsked.Pages) != 0 && !(IsWithin(asked->From, asked) && IsWithin(asked->To, asked)))
        {
            return Fails(NotBegun);
        }
        PrintMode mode = ModeIn(asked->Mode, printer);
        PrintingChosen chosen = new() { Printer = printer, Mode = mode, Flags = asked->Flags, From = asked->From, To = asked->To, Least = asked->Least, Most = asked->Most, Copies = Math.Max(1, asked->Mode != 0 ? (int)mode.Copies : asked->Copies) };
        if (!onlyDefault && !PrintDialog.Ask(chosen, asked->Owner, (nint)asked, (asked->Flags & PrintingAsked.HasHook) != 0 ? asked->Hook : 0, offersThisPage: false))
        {
            return 0;
        }
        Give(chosen, ref asked->Mode, ref asked->Names, ref asked->Context, out int copies);
        (asked->Flags, asked->From, asked->To, asked->Copies) = (chosen.Flags, (ushort)chosen.From, (ushort)chosen.To, (ushort)copies);
        return 1;
    }

    /// <summary>The newer of the two, which also offers the page shown and takes pages in ranges: one here, as there is one pair of boxes.</summary>
    [HandsOn]
    public static int PrintDlgExW(PagesAsked* asked)
    {
        const uint Cancelled = 0, Prints = 1, NoCurrentPage = PrintingAsked.NoCurrentPage;
        if (asked == null || asked->Size != sizeof(PagesAsked) || ((asked->Flags & PrintingAsked.NoPages) == 0 && (asked->MostRanges == 0 || asked->Ranges == null)))
        {
            return Results.InvalidArgument;
        }
        if (Named(asked->Names) is not { } printer)
        {
            return Results.Failed;
        }
        PrintMode mode = ModeIn(asked->Mode, printer);
        PageRange range = asked->RangeCount > 0 && asked->Ranges != null ? asked->Ranges[0] : new PageRange { From = asked->Least, To = asked->Most };
        PrintingChosen chosen = new() { Printer = printer, Mode = mode, Flags = asked->Flags, From = (int)range.From, To = (int)range.To, Least = (int)asked->Least, Most = (int)Math.Max(asked->Least, asked->Most), Copies = Math.Max(1, asked->Mode != 0 ? mode.Copies : (int)asked->Copies) };
        asked->Result = Cancelled;
        if ((asked->Flags & PrintingAsked.OnlyDefault) == 0 && !PrintDialog.Ask(chosen, asked->Owner, (nint)asked, 0, offersThisPage: (asked->Flags & NoCurrentPage) == 0))
        {
            return Results.Ok;
        }
        Give(chosen, ref asked->Mode, ref asked->Names, ref asked->Context, out int copies);
        (asked->Flags, asked->Copies, asked->Result, asked->RangeCount) = (chosen.Flags, (uint)copies, Prints, chosen.Has(PrintingAsked.Pages) ? 1u : 0);
        if (asked->RangeCount == 1)
        {
            asked->Ranges[0] = new PageRange { From = (uint)chosen.From, To = (uint)chosen.To };
        }
        return Results.Ok;
    }

    public static int PageSetupDlgW(PageAsked* asked)
    {
        if (Begun((AskedFirst*)asked, sizeof(PageAsked), &asked->Flags, PageAsked.HasHook, &asked->Hook, out bool onlyDefault) is not { } printer)
        {
            return 0;
        }
        const uint BothMargins = PageAsked.HasLeast | PageAsked.HasMargins;
        (Rect least, Rect margins) = (asked->Least, asked->Margins);
        if ((asked->Flags & BothMargins) == BothMargins && (margins.Left < least.Left || margins.Top < least.Top || margins.Right < least.Right || margins.Bottom < least.Bottom))
        {
            return Fails(NotBegun);
        }
        PrintMode mode = ModeIn(asked->Mode, printer);
        if (!onlyDefault)
        {
            if (PageDialog.Ask(asked, printer, mode) is not var (chosen, set))
            {
                return 0;
            }
            (printer, mode) = (chosen, set);
            // The program hears in what its margins are told, where it left that to the person's country.
            asked->Flags |= PageDialog.IsMetric(asked->Flags) ? PageAsked.InMillimeters : PageAsked.InInches;
        }
        // A printer that makes one copy has none to put in order.
        mode.Collate = printer.MostCopies > 1 || onlyDefault ? mode.Collate : (short)0;
        Keep(ref asked->Mode, mode);
        Keep(ref asked->Names, printer, intoFile: false);
        return 1;
    }
}
