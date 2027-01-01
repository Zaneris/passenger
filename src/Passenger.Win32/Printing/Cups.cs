using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.Win32;

/// <summary>CUPS, which prints on macOS and on Linux, by its own library (libcups, version 2's calls): its programs answer in the person's language and may not be
/// there. It is loaded once a program asks after printers; where it isn't there the system has none.</summary>
internal sealed unsafe class Cups : PrintSystem
{
    /// <summary>cups_option_t, and cups_dest_t: a queue, with the options a person set for it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Option
    {
        public byte* Name, Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Destination
    {
        public byte* Name, Instance;
        public int IsDefault, OptionCount;
        public Option* Options;
    }

    /// <summary>cups_size_t: a size of paper and what is left white of it, in hundredths of a millimeter.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public const int NameLength = 128;

        public fixed byte Media[NameLength];
        public int Width, Length, Bottom, Left, Right, Top;
    }

    /// <summary>The connection every call here takes: the library's own, to the system's server (CUPS_HTTP_DEFAULT).</summary>
    private const nint OwnConnection = 0;

    private static readonly Lazy<nint> Library = new(() => NativeLibrary.TryLoad(OperatingSystem.IsMacOS() ? "/usr/lib/libcups.2.dylib" : "libcups.so.2", out nint found) ? found : 0);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, PrinterAbilities> known = new();

    private static nint Of(string name) => NativeLibrary.GetExport(Library.Value, name);

    public override IReadOnlyList<Printer> Printers
    {
        get
        {
            if (Library.Value == 0)
            {
                Failures.Tell("CUPS is not on this machine, so the printer that writes a PDF is the only one");
                return [];
            }
            Destination* found = null;
            int count = ((delegate* unmanaged<nint, Destination**, int>)Of("cupsGetDests2"))(OwnConnection, &found);
            try
            {
                List<Printer> printers = [];
                for (int i = 0; i < count; i++)
                {
                    // One set apart from its queue by a person (an instance) is no printer of its own.
                    if (found[i].Instance == null)
                    {
                        string name = Text(found[i].Name);
                        printers.Add(new Printer(name, () => AbilitiesOf(name)) { IsDefault = found[i].IsDefault != 0 });
                    }
                }
                return printers;
            }
            finally
            {
                ((delegate* unmanaged<int, Destination*, void>)Of("cupsFreeDests"))(count, found);
            }
        }
    }

    /// <summary>What a queue can do, asked of it once: a printer of the network may take its time to answer.</summary>
    private PrinterAbilities AbilitiesOf(string name) => known.GetOrAdd(name, static named =>
    {
        fixed (byte* asked = Encoding.UTF8.GetBytes(named + '\0'))
        {
            Destination* queue = ((delegate* unmanaged<nint, byte*, byte*, Destination*>)Of("cupsGetNamedDest"))(OwnConnection, asked, null);
            nint info = queue == null ? 0 : ((delegate* unmanaged<nint, Destination*, nint>)Of("cupsCopyDestInfo"))(OwnConnection, queue);
            try
            {
                return info == 0 ? new PrinterAbilities(true, false, MostCopies, Paper.Known, Win32.Printers.UsualPaper) : Read(queue, info);
            }
            finally
            {
                if (info != 0)
                {
                    ((delegate* unmanaged<nint, void>)Of("cupsFreeDestInfo"))(info);
                }
                ((delegate* unmanaged<int, Destination*, void>)Of("cupsFreeDests"))(queue == null ? 0 : 1, queue);
            }
        }
    });

    private static PrinterAbilities Read(Destination* queue, nint info)
    {
        IReadOnlyList<Paper> papers = [.. PapersOf(queue, info).DistinctBy(paper => paper.Kind).OrderBy(paper => paper.Kind)];
        Size size;
        string? media = ((delegate* unmanaged<nint, Destination*, nint, uint, Size*, int>)Of("cupsGetDestMediaDefault"))(OwnConnection, queue, info, 0, &size) != 0 ? Text(size.Media) : null;
        papers = papers.Count > 0 ? papers : Paper.Known;
        Paper usual = papers.FirstOrDefault(paper => paper.Media is not null && paper.Media == media) ?? papers.FirstOrDefault(paper => paper.Kind == Win32.Printers.UsualPaper.Kind) ?? papers[0];
        return new PrinterAbilities(Can(queue, info, "print-color-mode", "color"), Can(queue, info, "sides", LongEdge), MostCopies, papers, usual)
        {
            Sides = OptionsOf(queue).LastOrDefault(option => option.Name == "sides").Value switch { LongEdge => Upright, ShortEdge => Tumbled, _ => PrintMode.OneSided },
        };
    }

    private const int MostCopies = 999;

    private const string LongEdge = "two-sided-long-edge", ShortEdge = "two-sided-short-edge";

    private const short Upright = 2, Tumbled = 3;

    private static bool Can(Destination* queue, nint info, string option, string value)
    {
        fixed (byte* named = Encoding.UTF8.GetBytes(option + '\0'), asked = Encoding.UTF8.GetBytes(value + '\0'))
        {
            return ((delegate* unmanaged<nint, Destination*, nint, byte*, byte*, int>)Of("cupsCheckDestSupported"))(OwnConnection, queue, info, named, asked) != 0;
        }
    }

    private static List<Paper> PapersOf(Destination* queue, nint info)
    {
        const int Hundredths = 10;
        List<Paper> papers = [];
        int count = ((delegate* unmanaged<nint, Destination*, nint, uint, int>)Of("cupsGetDestMediaCount"))(OwnConnection, queue, info, 0);
        for (int i = 0; i < count; i++)
        {
            Size size;
            if (((delegate* unmanaged<nint, Destination*, nint, int, uint, Size*, int>)Of("cupsGetDestMediaByIndex"))(OwnConnection, queue, info, i, 0, &size) == 0 || size.Width <= 0 || size.Length <= 0)
            {
                continue;
            }
            byte* shown = ((delegate* unmanaged<nint, Destination*, nint, uint, Size*, byte*>)Of("cupsLocalizeDestMedia"))(OwnConnection, queue, info, 0, &size);
            Rect edges = new(size.Left / Hundredths, size.Top / Hundredths, size.Right / Hundredths, size.Bottom / Hundredths);
            papers.Add(Paper.Of(Text(size.Media), shown == null ? Text(size.Media) : Text(shown), size.Width / Hundredths, size.Length / Hundredths, edges, i));
        }
        return papers;
    }

    private static string Text(byte* text) => Marshal.PtrToStringUTF8((nint)text) ?? string.Empty;

    public override string? Print(PrintAsked asked)
    {
        if (Library.Value == 0)
        {
            return "CUPS";
        }
        Option* options = null;
        int count = 0;
        // What a person set for the queue comes first, and what the program asks over it.
        foreach ((string name, string value) in Set(asked.Printer))
        {
            Add(name, value);
        }
        Add("copies", asked.Copies.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("multiple-document-handling", asked.Collates ? "separate-documents-collated-copies" : "separate-documents-uncollated-copies");
        Add("sides", asked.Duplex switch { Upright => LongEdge, Tumbled => ShortEdge, _ => "one-sided" });
        if (asked.Paper.Media is { } media)
        {
            Add("media", media);
        }
        if (!asked.InColor)
        {
            Add("print-color-mode", "monochrome");
        }
        fixed (byte* printer = Encoding.UTF8.GetBytes(asked.Printer + '\0'), file = Encoding.UTF8.GetBytes(asked.File + '\0'), title = Encoding.UTF8.GetBytes(asked.Title + '\0'))
        {
            int job = ((delegate* unmanaged<nint, byte*, byte*, byte*, int, Option*, int>)Of("cupsPrintFile2"))(OwnConnection, printer, file, title, count, options);
            string? why = job != 0 ? null : Text(((delegate* unmanaged<byte*>)Of("cupsLastErrorString"))());
            ((delegate* unmanaged<int, Option*, void>)Of("cupsFreeOptions"))(count, options);
            return why;
        }

        void Add(string name, string value)
        {
            Option* held = options;
            fixed (byte* named = Encoding.UTF8.GetBytes(name + '\0'), given = Encoding.UTF8.GetBytes(value + '\0'))
            {
                count = ((delegate* unmanaged<byte*, byte*, int, Option**, int>)Of("cupsAddOption"))(named, given, count, &held);
            }
            options = held;
        }
    }

    /// <summary>The options a person set for a queue, by their names.</summary>
    private static List<(string Name, string Value)> OptionsOf(Destination* queue)
    {
        List<(string Name, string Value)> set = [];
        for (int at = 0; queue != null && at < queue->OptionCount; at++)
        {
            set.Add((Text(queue->Options[at].Name), Text(queue->Options[at].Value)));
        }
        return set;
    }

    private static List<(string Name, string Value)> Set(string printer)
    {
        List<(string Name, string Value)> set;
        fixed (byte* asked = Encoding.UTF8.GetBytes(printer + '\0'))
        {
            Destination* queue = ((delegate* unmanaged<nint, byte*, byte*, Destination*>)Of("cupsGetNamedDest"))(OwnConnection, asked, null);
            set = OptionsOf(queue);
            ((delegate* unmanaged<int, Destination*, void>)Of("cupsFreeDests"))(queue == null ? 0 : 1, queue);
        }
        // What CUPS says of a queue comes among them, and is nothing to print by.
        return [.. set.Where(option => !option.Name.StartsWith("printer-", StringComparison.Ordinal) && !option.Name.StartsWith("marker-", StringComparison.Ordinal) && !option.Name.StartsWith("device-", StringComparison.Ordinal))];
    }
}
