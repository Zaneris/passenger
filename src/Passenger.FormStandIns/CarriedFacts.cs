using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.FormStandIns;

/// <summary>Windows Forms' own facts as carried (<see cref="FormFacts"/>, captured on Windows by just winforms-data), each kind
/// found by its type's full name.</summary>
public sealed class CarriedFacts
{
    private readonly Dictionary<string, KindFacts> kinds;
    private readonly Dictionary<string, KindFacts> roots;

    public CarriedFacts(FormFacts facts)
    {
        Facts = facts;
        kinds = facts.Kinds.GroupBy(k => FullName(k.Type), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        roots = facts.Roots.GroupBy(k => FullName(k.Type), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
    }

    public FormFacts Facts { get; }

    /// <summary>The facts this program carries of the Windows Forms of a .NET major version (the newest captured at or below it,
    /// else the oldest; the newest of all for none), which its build embeds.</summary>
    public static CarriedFacts Read(int? major)
    {
        const string Prefix = "Facts.WinForms.";
        const string Suffix = ".json.gz";
        List<(int Major, string Name)> carried = [.. typeof(CarriedFacts).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(Suffix, StringComparison.Ordinal))
            .Select(n => (int.Parse(n[Prefix.Length..^Suffix.Length], CultureInfo.InvariantCulture), n)).OrderBy(c => c.Item1)];
        string name = (major is int asked && carried.LastOrDefault(c => c.Major <= asked) is { Name: not null } fits ? fits : major is null ? carried[^1] : carried[0]).Name;
        using Stream packed = typeof(CarriedFacts).Assembly.GetManifestResourceStream(name)!;
        using GZipStream facts = new(packed, CompressionMode.Decompress);
        return new CarriedFacts(JsonSerializer.Deserialize(facts, FormFactsWire.Facts)!);
    }

    /// <summary>How Windows measures text in the faces Windows Forms draws in (Passenger's own measure, carried beside the
    /// facts), the same for every .NET, read once.</summary>
    public static TextFacts Text => CarriedText.Value;

    private static readonly Lazy<TextFacts> CarriedText = new(() =>
    {
        using Stream packed = typeof(CarriedFacts).Assembly.GetManifestResourceStream("Facts.Text.json.gz")!;
        using GZipStream text = new(packed, CompressionMode.Decompress);
        return JsonSerializer.Deserialize(text, FormFactsWire.Text)!;
    });

    /// <summary>A type's full name, without its assembly's.</summary>
    public static string FullName(string qualified) => qualified.Split(',')[0].Trim();

    /// <summary>A kind by its type's full name; none for no kind of Windows Forms' own.</summary>
    public KindFacts? Kind(string full) => kinds.GetValueOrDefault(full);

    /// <summary>A design's root by its type's full name (a form, a user control), else the root it derives from.</summary>
    public KindFacts? Root(string full) => roots.GetValueOrDefault(full)
        ?? (kinds.GetValueOrDefault(full) is { } kind ? kind.Bases.Select(roots.GetValueOrDefault).FirstOrDefault(r => r is not null) : null);

    /// <summary>Every kind's full name, which a written name is found among.</summary>
    public IEnumerable<string> Names => kinds.Keys.Concat(roots.Keys);

    /// <summary>Whether a kind is, derives from or implements a type (each by its full name).</summary>
    public bool Is(string kind, string type) => kind == type
        || (kinds.GetValueOrDefault(kind) ?? roots.GetValueOrDefault(kind)) is { } facts && (facts.Bases.Contains(type) || facts.Interfaces.Contains(type));

    /// <summary>The Toolbox's entries, in the order Windows Forms' designer lists them.</summary>
    public IReadOnlyList<ToolboxEntry> Toolbox => Facts.Toolbox;
}
