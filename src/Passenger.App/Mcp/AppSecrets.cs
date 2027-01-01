using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.App.Containers;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;
using SkiaSharp;

namespace Passenger.App.Mcp;

/// <summary>An app's tree as an agent is told it, its words masked, and which of its elements show a secret, by id.</summary>
public sealed record ToldTree(AppTree Tree, IReadOnlySet<long> Secret);

/// <summary>What an app's windows show, kept from telling an agent a secret: its words masked by the one rule
/// (<see cref="ContainerSecrets.Masking"/>), and in a picture the place of each thing whose words that changes painted
/// over, so a picture never tells more than the words would.</summary>
public static class AppSecrets
{
    /// <summary>The longest text an element's line carries to an agent.</summary>
    public const int LongestShown = 200;

    /// <summary>What a place is painted over with, seen on a light window and a dark one.</summary>
    private static readonly SKColor Painted = new(0x80, 0x80, 0x80);

    /// <summary>A tree read whole, masked, then cut to what an agent's line carries: cut first, half a secret would read as
    /// none. One whose text goes on past what was read is taken to hold one, as nothing looked through the rest.</summary>
    public static ToldTree Told(AppTree tree, Func<string, string> masking)
    {
        List<Element> elements = [];
        List<int> held = [];
        HashSet<long> secret = [];
        foreach ((Element element, _, _) in AppTree.Walk(tree.Roots))
        {
            string? text = element.Text is { } whole ? masking(whole) : null;
            if (text is not null && (element.Text!.Length >= Element.LongestText || !string.Equals(text, element.Text, StringComparison.Ordinal)))
            {
                secret.Add(element.Id);
            }
            held.Add(element.Children.Count);
            elements.Add(element with
            {
                Children = [],
                Text = text is null ? null : TextCuts.To(text, LongestShown, "..."),
                Values = element.Values?.ToDictionary(v => v.Key, v => Value(v.Key, v.Value, masking), StringComparer.Ordinal),
            });
        }
        return new ToldTree(AppTree.Flat(elements, held) with { Bases = tree.Bases }, secret);
    }

    /// <summary>A property's value masked: whole where it is text and the property's name is a secret's, one cut short, which has no quote at its end, too.</summary>
    public static string Value(string name, string value, Func<string, string> masking) =>
        value is ['"', _, _, ..] && ContainerSecrets.Secret(name[(name.LastIndexOf('.') + 1)..]) ? $"\"{ContainerSecrets.Masked}\"" : masking(value);

    /// <summary>The elements of a tree a person sees that show a secret, but for a window's own title, which its picture
    /// leaves out.</summary>
    public static IEnumerable<AppNode> Shown(ToldTree told) => told.Secret.Count == 0 ? []
        : AppQuery.Flatten(told.Tree).Where(node => node is { Shows: true, Parent: not null, Element.OutOfView: not true } && told.Secret.Contains(node.Element.Id));

    /// <summary>Where a window of Passenger's, or a view in one, draws a secret itself, in its units: each line in view whose words are
    /// masked, in every view drawing its own text but the editors <paramref name="readable"/> says an agent reads as a file, and
    /// a table's columns named as secrets.</summary>
    public static List<Box> DrawnIn(Visual window, Func<string, string> masking, Func<CodeEditor, bool> readable)
    {
        List<Box> places = [];
        foreach (Control view in window.GetSelfAndVisualDescendants().OfType<Control>().Where(c => c is IDrawsText && c.IsEffectivelyVisible && !(c is CodeEditor editor && readable(editor))))
        {
            if (view.TransformToVisual(window) is not { } placed)
            {
                continue;
            }
            AccessibleText text = ((IDrawsText)view).AccessibleText;
            Rect whole = new(view.Bounds.Size);
            // A column named as a secret holds them whatever its values look like, as a query's answer has it.
            foreach (Rect column in view is Tables.CellGrid table ? table.CellsUnder(ContainerSecrets.Secret) : [])
            {
                Rect at = column.TransformToAABB(placed);
                places.Add(new Box(at.X, at.Y, at.Width, at.Height));
            }
            foreach ((string line, Passenger.Text.TextRange range) in text.LinesInView())
            {
                if (line.Length < AccessibleText.MostRead && string.Equals(masking(line), line, StringComparison.Ordinal))
                {
                    continue;
                }
                places.AddRange(text.BoundsOf(range).Select(row => row.Intersect(whole)).Where(row => row is { Width: > 0, Height: > 0 })
                    .Select(row => row.TransformToAABB(placed)).Select(row => new Box(row.X, row.Y, row.Width, row.Height)));
            }
        }
        return places;
    }

    /// <summary>A PNG with places of its window painted over, given in the window's units, of which it shows the part from
    /// <paramref name="x"/>, <paramref name="y"/> at <paramref name="scale"/> pixels each.</summary>
    public static byte[] Cover(byte[] png, double x, double y, double scale, IReadOnlyList<Box> places)
    {
        using SKBitmap bitmap = SKBitmap.Decode(png) ?? throw new InvalidDataException("The picture could not be read to paint over what it must not show");
        Cover(bitmap, x, y, scale, places);
        using SKData covered = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return covered.ToArray();
    }

    /// <summary>Paints over places of a picture's pixels (<see cref="Cover(byte[], double, double, double, IReadOnlyList{Box})"/>).</summary>
    internal static void Cover(SKBitmap bitmap, double x, double y, double scale, IReadOnlyList<Box> places)
    {
        using SKCanvas canvas = new(bitmap);
        using SKPaint paint = new() { Color = Painted, IsAntialias = false };
        foreach (Box place in places)
        {
            // To whole pixels and one more each way, so no letter's edge is left.
            canvas.DrawRect(SKRect.Create((float)Math.Floor((place.X - x) * scale) - 1, (float)Math.Floor((place.Y - y) * scale) - 1,
                (float)Math.Ceiling(place.Width * scale) + 3, (float)Math.Ceiling(place.Height * scale) + 3), paint);
        }
    }
}
