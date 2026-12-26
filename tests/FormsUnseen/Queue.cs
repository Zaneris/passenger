using System.Collections.Concurrent;
using System.Globalization;
using Passenger.Win32;

namespace FormsUnseen;

/// <summary>A system's printers that are none: one that takes a document and keeps what it was asked, and one whose queue takes none.</summary>
internal sealed class Queue : PrintSystem
{
    private readonly ConcurrentQueue<string> printed = new();

    public static Queue Held { get; } = new();

    private static PrinterAbilities Office()
    {
        const int EdgeAll = 42;
        Paper[] papers = [.. Paper.Known.Where(paper => paper.Kind is Paper.Letter or Paper.A4).Select(paper => paper with { Media = $"stand-in_{paper.Name}", Edges = new Passenger.Win32.Rect(EdgeAll, EdgeAll, EdgeAll, EdgeAll) })];
        return new PrinterAbilities(true, true, 99, papers, papers[^1]);
    }

    public override IReadOnlyList<Printer> Printers => [new Printer("Office", Office) { IsDefault = true }, new Printer("Refuses", Office)];

    public override string? Print(PrintAsked asked)
    {
        if (asked.Printer == "Refuses")
        {
            return "Out of order";
        }
        string text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(asked.File));
        int pages = text.Split("/MediaBox").Length - 1;
        printed.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{asked.Printer};{asked.Title};{asked.Paper.Media};{asked.Copies};{asked.Collates};{asked.Duplex};{asked.InColor};{pages}"));
        return null;
    }

    /// <summary>What was printed since it was last asked.</summary>
    public string Said()
    {
        List<string> lines = [];
        while (printed.TryDequeue(out string? line))
        {
            lines.Add(line);
        }
        return lines.Count == 0 ? "nothing" : string.Join('|', lines);
    }
}
