using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>winspool's functions: which printers there are, what each can do, and how one is set.</summary>
[Answers]
internal static unsafe class SpoolCalls
{
    private const int InvalidPrinter = 1801, RoomTooSmall = 122, WrongLevel = 124;

    /// <summary>A printer opened by its name.</summary>
    private sealed record Opened(Printer Printer);

    /// <summary>PRINTER_INFO_1, _4 and _5: the ones that name a printer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Described
    {
        public uint Flags;
        public char* Description, Name, Comment;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Named
    {
        public char* Name, Server;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Ported
    {
        public char* Name, Port;
        public uint Attributes, NotSelected, Retry;
    }

    /// <summary>What a program is told a printer is reached by, and which driver it has: Windows' words for its own, as programs pass them on.</summary>
    public const string Driver = "winspool", Port = "PORTPROMPT:";

    /// <summary>The printers, each described as a level says, into the caller's room: its rows first, their words after them.</summary>
    public static int EnumPrintersW(uint kinds, char* server, uint level, [HasText] byte* into, uint room, uint* needed, uint* count)
    {
        const uint IsLocal = 0x40, IsDefault = 0x4, HasIcon = 0x00800000;
        (*needed, *count) = (0, 0);
        int row = level switch { 1 => sizeof(Described), 4 => sizeof(Named), 5 => sizeof(Ported), _ => 0 };
        if (row == 0)
        {
            return LastError.Is(WrongLevel);
        }
        IReadOnlyList<Printer> printers = Printers.All;
        *needed = (uint)printers.Sum(printer => row + (sizeof(char) * (printer.Name.Length + Port.Length + 2)));
        if (into == null || room < *needed)
        {
            return LastError.Is(RoomTooSmall);
        }
        char* words = (char*)(into + (row * printers.Count));
        for (int i = 0; i < printers.Count; i++)
        {
            char* name = Put(printers[i].Name);
            byte* at = into + (i * row);
            uint attributes = IsLocal | (printers[i].IsDefault ? IsDefault : 0);
            switch (level)
            {
                case 1:
                    *(Described*)at = new Described { Flags = HasIcon, Description = name, Name = name, Comment = Put(string.Empty) };
                    break;
                case 4:
                    *(Named*)at = new Named { Name = name, Attributes = attributes };
                    break;
                default:
                    *(Ported*)at = new Ported { Name = name, Port = Put(Port), Attributes = attributes };
                    break;
            }
        }
        *count = (uint)printers.Count;
        return 1;

        char* Put(string text)
        {
            char* start = words;
            words += Strings.Put(text, start, text.Length + 1) + 1;
            return start;
        }
    }

    /// <summary>The texts a printer told of has, by where each is.</summary>
    internal static nint[] TextsOf(uint level, byte* printers, uint at) => level switch
    {
        1 => ((Described*)printers)[at] is var told ? [(nint)told.Description, (nint)told.Name, (nint)told.Comment] : [],
        4 => [(nint)((Named*)printers)[at].Name],
        _ => [(nint)((Ported*)printers)[at].Name, (nint)((Ported*)printers)[at].Port],
    };

    public static int GetDefaultPrinterW(char* into, uint* room)
    {
        const int NoneSet = 2;
        if (Printers.Default is not { } printer)
        {
            return LastError.Is(NoneSet);
        }
        (uint given, *room) = (*room, (uint)printer.Name.Length + 1);
        if (into == null || given < *room)
        {
            return LastError.Is(RoomTooSmall);
        }
        Strings.Put(printer.Name, into, (int)given);
        return 1;
    }

    public static int OpenPrinterW(char* name, nint* printer, void* defaults)
    {
        Printer? found = name == null ? null : Printers.Find(new string(name));
        *printer = found is null ? 0 : Handles.Add(new Opened(found));
        return found is null ? LastError.Is(InvalidPrinter) : 1;
    }

    public static int ClosePrinter(nint printer) => Handles.Remove(printer) ? 1 : 0;

    /// <summary>What a printer can do, one thing at a time (DC_): a number, or a list written where the caller has room for it.</summary>
    public static int DeviceCapabilitiesW(char* device, char* port, ushort what, [HasText] void* into, PrintMode* mode)
    {
        const int PaperNameLength = 64, Turn = 90;
        if (device == null || Printers.Find(new string(device)) is not { } printer)
        {
            return LastError.Is(InvalidPrinter) - 1;
        }
        IReadOnlyList<Paper> papers = printer.Papers;
        switch (what)
        {
            case 1:
                return (int)PrintMode.Of(printer).Fields;
            case 2 or 3 or 16:
                for (int i = 0; into != null && i < papers.Count; i++)
                {
                    switch (what)
                    {
                        case 2:
                            ((ushort*)into)[i] = (ushort)papers[i].Kind;
                            break;
                        case 3:
                            ((Point*)into)[i] = new Point(papers[i].Width, papers[i].Height);
                            break;
                        default:
                            Strings.Put(papers[i].Name, (char*)into + (i * PaperNameLength), PaperNameLength);
                            break;
                    }
                }
                return papers.Count;
            case 4:
                return Pair(papers.Min(paper => paper.Width), papers.Min(paper => paper.Height));
            case 5:
                return Pair(papers.Max(paper => paper.Width), papers.Max(paper => paper.Height));
            case 6 or 9 or 12:
                return 0;
            case 7:
                return printer.HasDuplex ? 1 : 0;
            case 8:
                return sizeof(PrintMode);
            case 13:
                if (into != null)
                {
                    *(Point*)into = new Point(PrintMode.Dots, PrintMode.Dots);
                }
                return 1;
            case 17:
                return Turn;
            case 18:
                return printer.MostCopies;
            case 22:
                return printer.MostCopies > 1 ? 1 : 0;
            case 32:
                return printer.HasColor ? 1 : 0;
            default:
                return -1;
        }

        static int Pair(int width, int height) => (width & 0xFFFF) | (height << 16);
    }

    /// <summary>How a printer is set: how large that is, or its settings with what a program asks for put in; there is no dialog of a driver's to ask with.</summary>
    public static int DocumentPropertiesW(nint owner, nint opened, char* device, PrintMode* into, PrintMode* given, uint asks)
    {
        const uint Gives = 0x2, Takes = 0x8;
        Printer? printer = Handles.Of<Opened>(opened)?.Printer ?? (device == null ? null : Printers.Find(new string(device)));
        if (printer is null)
        {
            return LastError.Is(InvalidPrinter) - 1;
        }
        if (asks == 0)
        {
            return sizeof(PrintMode);
        }
        if ((asks & Gives) != 0 && into != null)
        {
            *into = PrintMode.Of(printer).With((asks & Takes) != 0 ? given : null, printer);
        }
        return 1;
    }
}
