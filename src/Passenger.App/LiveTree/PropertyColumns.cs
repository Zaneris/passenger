using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Passenger.App.LiveTree;

/// <summary>A property list's name column, one width for every row of the list (<see cref="PropertyRow.Columns"/>): as wide
/// as its widest name, with what stands before it (<see cref="Fit"/>), so every name shows whole, but never so wide that a
/// value beside it has less than <see cref="ValueLeast"/>; a row whose name is wider than that puts its value under its
/// name rather than cut the name (<see cref="PropertyRow.Stacked"/>). A list wide enough says where each value comes from
/// in a column beside it (<see cref="SourceColumn"/>), each property one line. Measured in the list's own font, again as it
/// changes (the list joining the window, a new font or size), and fitted again as the list's width changes.</summary>
public sealed class PropertyColumns
{
    /// <summary>The least a value beside its name is given: a short value's words, or a list of choices' box showing a word.</summary>
    public const double ValueLeast = 112;

    /// <summary>The least a value's source is given in a column beside it: a short source's words, or a file's name and line.</summary>
    public const double SourceLeast = 128;

    /// <summary>The share of what the name leaves that the source takes beside the value.</summary>
    private const double SourceShare = 0.4;

    private readonly Control list;
    private readonly Dictionary<string, double> measured = new(StringComparer.Ordinal);
    private (FontFamily? Family, double Size) font;
    private IReadOnlyList<(string Name, double Before)> names = [];
    private IReadOnlyList<(string Name, double Before)> widening = [];
    private double widest;

    /// <summary>The name the column and the list's least are held to whatever the rows' own, with what stands before it, so the
    /// list keeps its width and its column as other rows come: a longer name has its value under it; none for a list as wide
    /// as its rows.</summary>
    public (string Name, double Before)? Steady { get; init; }

    /// <summary>The columns of the rows <paramref name="list"/> shows, followed as it is resized and as its font changes.</summary>
    public PropertyColumns(Control list)
    {
        this.list = list;
        list.SizeChanged += (_, _) => Follow();
        list.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextElement.FontFamilyProperty || e.Property == TextElement.FontSizeProperty)
            {
                InFont();
            }
        };
    }

    /// <summary>The name column's width, its margin after the name with it; 0 until the list's names were fitted.</summary>
    public double NameColumn { get; private set; }

    /// <summary>The width of the column beside the value that says where it comes from, in a list wide enough for each
    /// property's one line; 0 where the list says it under the name and value.</summary>
    public double SourceColumn { get; private set; }

    /// <summary>The name column's or the source column's width changed: each row lays itself out again.</summary>
    public event Action? Changed;

    /// <summary>The least the list may be across with every name whole, its value under it: the widest name with what stands
    /// across it in the list (<see cref="Around"/>) and the list's margin; 0 until the names were measured.</summary>
    public double Least => widest <= 0 ? 0 : widest + Around + list.Margin.Left + list.Margin.Right;

    /// <summary>What a row's grid is narrower than the list by: the row's edges, its container's padding (a property list's
    /// rows are a tree's, <see cref="ListRow.TreePadding"/>), and the list's own padding and border.</summary>
    private double Around => PropertyRow.Edges.Left + PropertyRow.Edges.Right + ListRow.TreePadding.Left + ListRow.TreePadding.Right
        + (list is TemplatedControl edged ? edged.Padding.Left + edged.Padding.Right + edged.BorderThickness.Left + edged.BorderThickness.Right : 0);

    /// <summary>The widest name changed, and with it <see cref="Least"/>.</summary>
    public event Action? LeastChanged;

    /// <summary>The list's names now, each with the width of what stands before it in its row (an indent, a chevron), and of
    /// those the ones that widen a <see cref="Steady"/> list all the same.</summary>
    public void Fit(IEnumerable<(string Name, double Before)> names, IEnumerable<(string Name, double Before)>? widening = null)
    {
        this.names = [.. names];
        this.widening = [.. widening ?? []];
        TakeFont();
        Widen();
        Follow();
    }

    /// <summary>The width a name's column needs to show it whole, in the list's font as it is now: what stands before it, its
    /// words drawn as strong ones (the widest weight a name takes), and the margin after it.</summary>
    public double Needs(string name, double before)
    {
        InFont();
        return Measured(name, before);
    }

    /// <summary>The list's font as it is now: one other than the names were measured in has them measured again, and every
    /// row laid out again by them, however wide the column stays, as a name may now be wider or narrower than it.</summary>
    private void InFont()
    {
        if (!TakeFont())
        {
            return;
        }
        Widen();
        double was = NameColumn;
        Follow();
        if (NameColumn == was)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Takes the list's font as it is now, forgetting what was measured in another; false where it is the same.</summary>
    private bool TakeFont()
    {
        (FontFamily, double) now = (TextElement.GetFontFamily(list), TextElement.GetFontSize(list));
        if (now == font)
        {
            return false;
        }
        font = now;
        measured.Clear();
        return true;
    }

    /// <summary>The widest of the names the list shows, in the font taken last.</summary>
    private void Widen()
    {
        double was = widest;
        widest = 0;
        foreach ((string name, double before) in Steady is { } steady ? [steady, .. widening] : names)
        {
            widest = Math.Max(widest, Measured(name, before));
        }
        if (widest != was)
        {
            LeastChanged?.Invoke();
        }
    }

    private double Measured(string name, double before)
    {
        if (!measured.TryGetValue(name, out double width))
        {
            Typeface face = new(font.Family ?? FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
            using TextLayout layout = new(name, face, font.Size, null, letterSpacing: WindowTracking.At(font.Size));
            width = Math.Ceiling(layout.WidthIncludingTrailingWhitespace);
            measured[name] = width;
        }
        return before + width + Gaps.Normal;
    }

    private void Follow()
    {
        double across = list.Bounds.Width - Around;
        double column = widest <= 0 || across <= 0 ? 0 : Math.Min(widest, Math.Max(across - ValueLeast, across * 0.4));
        double source = column > 0 && (across - column) * SourceShare >= SourceLeast ? (across - column) * SourceShare : 0;
        if (column != NameColumn || source != SourceColumn)
        {
            NameColumn = column;
            SourceColumn = source;
            Changed?.Invoke();
        }
    }
}
