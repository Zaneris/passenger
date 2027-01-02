using System.Buffers.Binary;
using System.Collections.Concurrent;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The typefaces a family's name comes to: the program's own, the machine's, and where the machine lacks one of
/// Windows', Selawik (Segoe UI's widths in an open face) or a face of the machine's as wide in every letter.</summary>
internal static class Typefaces
{
    private const string SegoeUi = "Segoe UI", Semibold = "Segoe UI Semibold";

    private static readonly ConcurrentDictionary<(string Name, int Weight, bool Italic), SKTypeface> Found = new();
    private static readonly ConcurrentDictionary<string, List<SKTypeface>> Added = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lazy<HashSet<string>> Installed = new(() => new HashSet<string>(SKFontManager.Default.FontFamilies, StringComparer.OrdinalIgnoreCase));

    /// <summary>The families every Windows 11 has, by Microsoft's list of them: a font naming one is of it, whatever face this
    /// machine draws it in.</summary>
    internal static readonly HashSet<string> Windows = new(StringComparer.OrdinalIgnoreCase)
    {
        "Arial", "Arial Black", "Bahnschrift", "Calibri", "Calibri Light", "Cambria", "Cambria Math", "Candara", "Candara Light", "Comic Sans MS", "Consolas", "Constantia", "Corbel", "Corbel Light",
        "Courier New", "Ebrima", "Franklin Gothic Medium", "Gabriola", "Gadugi", "Georgia", "Impact", "Ink Free", "Javanese Text", "Leelawadee UI", "Leelawadee UI Semilight", "Lucida Console",
        "Lucida Sans Unicode", "Marlett", "Malgun Gothic", "Malgun Gothic Semilight", "Microsoft Himalaya", "Microsoft JhengHei", "Microsoft JhengHei UI", "Microsoft New Tai Lue", "Microsoft PhagsPa",
        "Microsoft Sans Serif", "Microsoft Tai Le", "Microsoft YaHei", "Microsoft YaHei UI", "Microsoft Yi Baiti", "MingLiU-ExtB", "Mongolian Baiti", "MS Gothic", "MS PGothic", "MS UI Gothic", "MV Boli",
        "Myanmar Text", "Nirmala UI", "Nirmala UI Semilight", "Palatino Linotype", "Segoe Fluent Icons", "Segoe MDL2 Assets", "Segoe Print", "Segoe Script", SegoeUi, "Segoe UI Black", "Segoe UI Emoji",
        "Segoe UI Historic", "Segoe UI Light", "Segoe UI Semibold", "Segoe UI Semilight", "Segoe UI Symbol", "Segoe UI Variable Display", "Segoe UI Variable Small", "Segoe UI Variable Text", "SimSun",
        "NSimSun", "Sitka Banner", "Sitka Display", "Sitka Heading", "Sitka Small", "Sitka Subheading", "Sitka Text", "Sylfaen", "Symbol", "Tahoma", "Times New Roman", "Trebuchet MS", "Verdana",
        "Webdings", "Wingdings", "Yu Gothic", "Yu Gothic Light", "Yu Gothic Medium", "Yu Gothic UI",
    };

    /// <summary>The families whose letters are Arial's but for a hair: what stands in for that draws them where a machine hasn't got them.</summary>
    private static readonly HashSet<string> LikeArial = new(StringComparer.OrdinalIgnoreCase) { "Microsoft Sans Serif", "MS Sans Serif" };

    private static readonly HashSet<string> EvenlySpaced = new(StringComparer.OrdinalIgnoreCase) { "Consolas", "Courier New", "Lucida Console" };

    /// <summary>Faces a program gives of its own (a file, a resource), found by their family's name before any other.</summary>
    public static void Add(SKTypeface typeface)
    {
        List<SKTypeface> family = Added.GetOrAdd(typeface.FamilyName, _ => []);
        lock (family)
        {
            family.Add(typeface);
        }
        foreach ((string, int, bool) key in Found.Keys.Where(key => key.Name.Equals(typeface.FamilyName, StringComparison.OrdinalIgnoreCase)))
        {
            Found.TryRemove(key, out _);
        }
    }

    /// <summary>Whether a font may be made of a family: one of the program's, the machine's or Windows' own.</summary>
    public static bool IsKnown(string family) => Added.ContainsKey(family) || IsInstalled(family) || Windows.Contains(family);

    /// <summary>Whether this machine has a family. A Mac's own, as the one its windows are written in (.AppleSystemUIFont), have a name with a dot before it and aren't in its list.</summary>
    private static bool IsInstalled(string family) => Installed.Value.Contains(family)
        || (OperatingSystem.IsMacOS() && family.StartsWith('.') && SKFontManager.Default.MatchFamily(family, SKFontStyle.Normal) is not null);

    /// <summary>A family's name as it writes it itself, however a program did.</summary>
    public static string NameOf(string family) => Added.Keys.FirstOrDefault(each => each.Equals(family, StringComparison.OrdinalIgnoreCase))
        ?? (Installed.Value.TryGetValue(family, out string? own) || Windows.TryGetValue(family, out own) ? own : family);

    /// <summary>Whether a family's one face is between the regular and the bold carried here, and so is drawn as the regular made heavier, asked for in bold or not.</summary>
    public static bool IsHeavy(string family) => family.Equals(Semibold, StringComparison.OrdinalIgnoreCase);

    /// <summary>The families a program is told are installed.</summary>
    public static string[] Families => [.. Installed.Value.Where(name => !name.StartsWith('.')).Union(Windows, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    public static SKTypeface Of(string family, int weight, bool italic) => Found.GetOrAdd((family.ToUpperInvariant(), weight, italic), _ => Find(family, weight, italic));

    private static SKTypeface Find(string family, int weight, bool italic)
    {
        if (Added.TryGetValue(family, out List<SKTypeface>? added))
        {
            lock (added)
            {
                return added.OrderBy(face => Math.Abs(face.FontWeight - weight) + (face.IsItalic == italic ? 0 : 1000)).First();
            }
        }
        SKFontStyle style = new(weight, (int)SKFontStyleWidth.Normal, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
        if (IsInstalled(family) && SKFontManager.Default.MatchFamily(family, style) is { } own)
        {
            return own;
        }
        if (EvenlySpaced.Contains(family))
        {
            string[] even = OperatingSystem.IsMacOS() ? ["Menlo"] : ["Liberation Mono", "DejaVu Sans Mono", "Noto Sans Mono", "monospace"];
            return even.Select(name => SKFontManager.Default.MatchFamily(name, style)).FirstOrDefault(face => face is not null) ?? Selawik(weight);
        }
        // Windows has one face of them, and makes the bold and the slanted from that.
        if (LikeArial.Contains(family) && SKFontManager.Default.MatchFamily("Arial", SKFontStyle.Normal) is { } arial)
        {
            return arial;
        }
        if (IsHeavy(family))
        {
            return Selawik((int)SKFontStyleWeight.Normal);
        }
        // Where a Linux system names a face of the same widths for another maker's (Arial's, Times New Roman's), its choice stands.
        bool segoe = family.StartsWith(SegoeUi, StringComparison.OrdinalIgnoreCase);
        return (segoe || OperatingSystem.IsMacOS() ? null : SKFontManager.Default.MatchFamily(family, style)) ?? Selawik(weight);
    }

    private static SKTypeface Selawik(int weight)
    {
        using Stream font = typeof(Typefaces).Assembly.GetManifestResourceStream(weight >= Face.Bold ? "selawkb.ttf" : "selawk.ttf")!;
        return SKTypeface.FromStream(font) ?? throw new InvalidDataException("Selawik does not read as a font");
    }

    /// <summary>A typeface's design units: its em, its cell above and below the line as Windows takes them (OS/2's), and its lines'
    /// spacing, the header's gap with it.</summary>
    public static DesignMetrics MetricsOf(SKTypeface typeface)
    {
        const int WinAscentAt = 74, WinDescentAt = 76, AscenderAt = 4, DescenderAt = 6, GapAt = 8;
        int em = typeface.UnitsPerEm;
        if (typeface.TryGetTableData(Tag("OS/2"), out byte[] os2) && os2.Length >= WinDescentAt + 2 && typeface.TryGetTableData(Tag("hhea"), out byte[] header) && header.Length >= GapAt + 2)
        {
            int ascent = BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(WinAscentAt));
            int descent = BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(WinDescentAt));
            int line = BinaryPrimitives.ReadInt16BigEndian(header.AsSpan(AscenderAt)) - BinaryPrimitives.ReadInt16BigEndian(header.AsSpan(DescenderAt)) + BinaryPrimitives.ReadInt16BigEndian(header.AsSpan(GapAt));
            return new DesignMetrics(em, ascent, descent, Math.Max(ascent + descent, line));
        }
        using SKFont font = new(typeface, em);
        SKFontMetrics metrics = font.Metrics;
        (int up, int down) = ((int)MathF.Round(-metrics.Ascent), (int)MathF.Round(metrics.Descent));
        return new DesignMetrics(em, up, down, up + down + (int)MathF.Round(metrics.Leading));
    }

    private static uint Tag(string name) => BinaryPrimitives.ReadUInt32BigEndian(System.Text.Encoding.ASCII.GetBytes(name));
}

/// <summary>A typeface's em, its cell above and below the line and its lines' spacing, in design units.</summary>
internal readonly record struct DesignMetrics(int Em, int Ascent, int Descent, int LineSpacing);
