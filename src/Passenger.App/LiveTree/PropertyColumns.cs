using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Passenger.App.LiveTree;

/// <summary>A property list's name column, one width for every row of the list (<see cref="PropertyRow.Columns"/>): as wide
/// as its widest name, with what stands before it (<see cref="Fit"/>), so every name shows whole, but never so wide that a
/// value beside it has less than <see cref="ValueLeast"/>; a row whose name is wider than that puts its value under its
/// name rather than cut the name (<see cref="PropertyRow.Stacked"/>). Measured again as the list's width changes.</summary>
public sealed class PropertyColumns
{
    /// <summary>The least a value beside its name is given: a short value's words, or a list of choices' box showing a word.</summary>
    public const double ValueLeast = 112;

    private readonly Control list;
    private readonly Dictionary<string, double> measured = new(StringComparer.Ordinal);
    private (FontFamily? Family, double Size) font;
    private double widest;

    /// <summary>The columns of the rows <paramref name="list"/> shows, followed as it is resized.</summary>
    public PropertyColumns(Control list)
    {
        this.list = list;
        list.SizeChanged += (_, _) => Follow();
    }

    /// <summary>The name column's width, its margin after the name with it; 0 until the list's names were fitted.</summary>
    public double NameColumn { get; private set; }

    /// <summary>The name column's width changed: each row lays itself out again.</summary>
    public event Action? Changed;

    /// <summary>The list's names now, each with the width of what stands before it in its row (an indent, a chevron).</summary>
    public void Fit(IEnumerable<(string Name, double Before)> names)
    {
        widest = 0;
        foreach ((string name, double before) in names)
        {
            widest = Math.Max(widest, Needs(name, before));
        }
        Follow();
    }

    /// <summary>The width a name's column needs to show it whole: what stands before it, its words drawn as strong ones (the
    /// widest weight a name takes), and the margin after it.</summary>
    public double Needs(string name, double before)
    {
        FontFamily family = TextElement.GetFontFamily(list);
        double size = TextElement.GetFontSize(list);
        if ((family, size) != font)
        {
            font = (family, size);
            measured.Clear();
        }
        if (!measured.TryGetValue(name, out double width))
        {
            Typeface face = new(family, FontStyle.Normal, FontWeight.SemiBold);
            using TextLayout layout = new(name, face, size, null, letterSpacing: WindowTracking.At(size));
            width = Math.Ceiling(layout.WidthIncludingTrailingWhitespace);
            measured[name] = width;
        }
        return before + width + Gaps.Normal;
    }

    private void Follow()
    {
        double across = list.Bounds.Width - PropertyRow.Edges.Left - PropertyRow.Edges.Right;
        double column = widest <= 0 || across <= 0 ? 0 : Math.Min(widest, Math.Max(across - ValueLeast, across * 0.4));
        if (column != NameColumn)
        {
            NameColumn = column;
            Changed?.Invoke();
        }
    }
}
