using System.Diagnostics;

namespace Passenger.Win32;

/// <summary>What a printer can do, and the paper it has.</summary>
internal sealed record PrinterAbilities(bool HasColor, bool HasDuplex, int MostCopies, IReadOnlyList<Paper> Papers, Paper Usual)
{
    /// <summary>On which sides it prints where a program says none, as the person set it (DMDUP_).</summary>
    public short Sides { get; init; } = PrintMode.OneSided;
}

/// <summary>A printer as a program hears of it: the name it is chosen and kept by, and what it can do, which is asked of it only once somebody wants to know.</summary>
internal sealed class Printer(string name, Func<PrinterAbilities> asks)
{
    private readonly Lazy<PrinterAbilities> abilities = new(asks);

    public string Name { get; } = name;

    /// <summary>The one that is always there and writes a PDF: what it prints becomes a file the program or the person names.</summary>
    public bool WritesFile { get; init; }

    public bool IsDefault { get; set; }

    public bool HasColor => abilities.Value.HasColor;

    public bool HasDuplex => abilities.Value.HasDuplex;

    public short Sides => abilities.Value.Sides;

    public int MostCopies => abilities.Value.MostCopies;

    public IReadOnlyList<Paper> Papers => abilities.Value.Papers;

    /// <summary>The paper it takes where none is asked for.</summary>
    public Paper Usual => abilities.Value.Usual;
}

/// <summary>What is printed on the system's own queue: a finished PDF, under a title, as the program set its printer.</summary>
internal sealed record PrintAsked(string Printer, string File, string Title, Paper Paper, int Copies, bool Collates, int Duplex, bool InColor);

/// <summary>The system's printers and its queue; the one way there, so what stands in for it is all a test has to give. There are none until whoever shows the program's
/// windows to a person names the system's: a program nobody sees prints on nothing that is real.</summary>
internal abstract class PrintSystem
{
    public static PrintSystem It
    {
        get;
        set
        {
            field = value;
            Win32.Printers.Forget();
        }
    } = new Nothing();

    /// <summary>A system with no printer.</summary>
    public static PrintSystem None => new Nothing();

    private sealed class Nothing : PrintSystem
    {
        public override IReadOnlyList<Printer> Printers => [];

        public override string? Print(PrintAsked asked) => asked.Printer;
    }

    public abstract IReadOnlyList<Printer> Printers { get; }

    /// <summary>Hands a file to a printer's queue, which has its own copy once this returns: null, or the system's own word for why it can't.</summary>
    public abstract string? Print(PrintAsked asked);
}

/// <summary>The printers a program is told of: the system's, and one that is always there, which writes a PDF as the one every Windows has does.</summary>
internal static class Printers
{
    /// <summary>What that one is called wherever a program stores it, whatever the language, and Windows' own, by which programs ask for it too. A person reads <see cref="ShownAs"/>.</summary>
    public const string Pdf = "Print to PDF", WindowsPdf = "Microsoft Print to PDF";

    private static readonly TimeSpan KeptFor = TimeSpan.FromSeconds(5);
    private static readonly Lock Reading = new();
    private static IReadOnlyList<Printer> read = [];
    private static long? readAt;

    /// <summary>Every printer, the system asked again only now and then, as a program asks after one thing at a time.</summary>
    public static IReadOnlyList<Printer> All
    {
        get
        {
            lock (Reading)
            {
                if (readAt is not { } last || Stopwatch.GetElapsedTime(last) > KeptFor)
                {
                    (read, readAt) = (Together(PrintSystem.It.Printers), Stopwatch.GetTimestamp());
                }
                return read;
            }
        }
    }

    /// <summary>Has the system asked again at the next question.</summary>
    internal static void Forget()
    {
        lock (Reading)
        {
            readAt = null;
        }
    }

    public static Printer? Default => All.FirstOrDefault(printer => printer.IsDefault);

    /// <summary>A printer by the name a program has of it; none where it isn't there.</summary>
    public static Printer? Find(string? name) => string.IsNullOrEmpty(name) ? null
        : All.FirstOrDefault(printer => printer.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? (name.Equals(WindowsPdf, StringComparison.OrdinalIgnoreCase) ? All.FirstOrDefault(printer => printer.WritesFile) ?? Find(Pdf) : null);

    /// <summary>What a person reads of a printer.</summary>
    public static string ShownAs(Printer printer) => printer.WritesFile ? BoxWords.Of(BoxWords.PrintToPdf) : printer.Name;

    /// <summary>The system's, and ours beside them unless the system has one of that name; the default where the system names none.</summary>
    internal static IReadOnlyList<Printer> Together(IReadOnlyList<Printer> system)
    {
        bool isTaken = system.Any(printer => printer.Name.Equals(Pdf, StringComparison.OrdinalIgnoreCase));
        IReadOnlyList<Printer> all = isTaken ? system : [.. system, new Printer(Pdf, () => new PrinterAbilities(true, false, 1, Paper.Known, UsualPaper)) { WritesFile = true }];
        if (!all.Any(printer => printer.IsDefault))
        {
            all[^1].IsDefault = true;
        }
        return all;
    }

    /// <summary>The countries whose paper is Letter, by Unicode's data on them (CLDR's paper sizes): more than measure in inches, Canada and Mexico among them.</summary>
    private static readonly string[] OnLetter = ["BZ", "CA", "CL", "CO", "CR", "GT", "MX", "NI", "PA", "PH", "PR", "SV", "US", "VE"];

    /// <summary>The paper of the person's country: Letter there, and A4 elsewhere.</summary>
    public static Paper UsualPaper => Usual(System.Globalization.RegionInfo.CurrentRegion);

    internal static Paper Usual(System.Globalization.RegionInfo country) => Paper.Known.First(paper => paper.Kind == (OnLetter.Contains(country.TwoLetterISORegionName, StringComparer.Ordinal) ? Paper.Letter : Paper.A4));
}
