using System.Reflection;
using System.Windows.Forms.VisualStyles;

namespace Win32Asks;

/// <summary>What VisualStyleRenderer draws and tells beside its parts' pictures: the edges around a rectangle in every style and on every side, each by its rows of pixels from without to within, and
/// the fonts of every part that has one.</summary>
internal static class ThemeEdges
{
    private const int Wide = 24, High = 18;

    public static void Ask()
    {
        VisualStyleRenderer renderer = new(VisualStyleElement.Button.PushButton.Normal);
        foreach (EdgeStyle style in Enum.GetValues<EdgeStyle>())
        {
            foreach (EdgeEffects effect in new[] { EdgeEffects.None, EdgeEffects.FillInterior, EdgeEffects.Flat, EdgeEffects.Soft, EdgeEffects.Mono, EdgeEffects.Soft | EdgeEffects.FillInterior })
            {
                Drawn(renderer, Edges.Left | Edges.Top | Edges.Right | Edges.Bottom, style, effect);
            }
            foreach (Edges sides in new[] { Edges.Left, Edges.Top, Edges.Right, Edges.Bottom, Edges.Diagonal, Edges.Left | Edges.Top })
            {
                Drawn(renderer, sides, style, EdgeEffects.None);
            }
        }
        using Bitmap one = new(1, 1);
        using Graphics on = Graphics.FromImage(one);
        Styles(on);
        foreach (Type classes in typeof(VisualStyleElement).GetNestedTypes().OrderBy(each => each.Name, StringComparer.Ordinal))
        {
            foreach (Type part in classes.GetNestedTypes().OrderBy(each => each.Name, StringComparer.Ordinal))
            {
                List<string> told = [];
                foreach (PropertyInfo state in part.GetProperties(BindingFlags.Public | BindingFlags.Static).OrderBy(each => each.Name, StringComparer.Ordinal))
                {
                    VisualStyleElement element = (VisualStyleElement)state.GetValue(null)!;
                    if (!VisualStyleRenderer.IsElementDefined(element))
                    {
                        told.Add($"{state.Name} none");
                        continue;
                    }
                    told.Add($"{state.Name} {Of(() => Said(new VisualStyleRenderer(element).GetFont(on, FontProperty.GlyphFont)))} {Of(() => Said(new VisualStyleRenderer(element).GetFont(on, FontProperty.TextFont)))}");
                }
                Program.Tell($"the fonts of {classes.Name}.{part.Name}", string.Join("; ", told));
            }
        }
    }

    /// <summary>The words of dialogs (TEXTSTYLE), which .NET names no parts of: by their numbers, each state's font and color.</summary>
    private static void Styles(Graphics on)
    {
        const string classes = "TEXTSTYLE";
        for (int part = 0; part <= 12; part++)
        {
            List<string> told = [];
            for (int state = 0; state <= 4; state++)
            {
                VisualStyleElement element = VisualStyleElement.CreateElement(classes, part, state);
                told.Add(!VisualStyleRenderer.IsElementDefined(element) ? "none"
                    : $"{Of(() => Said(new VisualStyleRenderer(element).GetFont(on, FontProperty.TextFont)))} {Of(() => $"{new VisualStyleRenderer(element).GetColor(ColorProperty.TextColor).ToArgb() & 0xFFFFFF:X6}")}");
            }
            Program.Tell($"the words of {classes} {part}", string.Join("; ", told));
        }
    }

    private static string Said(Font? font) => font is null ? "null" : $"{font.Name} {font.SizeInPoints:0.##} {font.Style}";

    private static string Of(Func<string> asks)
    {
        try
        {
            return asks();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return e.GetType().Name;
        }
    }

    private static void Drawn(VisualStyleRenderer renderer, Edges sides, EdgeStyle style, EdgeEffects effects)
    {
        using Bitmap seen = new(Wide, High);
        string left;
        using (Graphics graphics = Graphics.FromImage(seen))
        {
            graphics.Clear(Color.Magenta);
            left = Of(() => $"{renderer.DrawEdge(graphics, new Rectangle(2, 2, Wide - 4, High - 4), sides, style, effects)}");
        }
        string Row(Func<int, Color> at, int many) => string.Join(' ', Enumerable.Range(0, many).Select(i => at(i) is var color && color.ToArgb() == Color.Magenta.ToArgb() ? "." : $"{color.ToArgb() & 0xFFFFFF:X6}"));
        Program.Tell($"{style} on {sides}, {effects}", $"{left}; across {Row(x => seen.GetPixel(x, High / 2), 6)} … {Row(x => seen.GetPixel(Wide - 6 + x, High / 2), 6)}; down {Row(y => seen.GetPixel(Wide / 2, y), 6)} … {Row(y => seen.GetPixel(Wide / 2, High - 6 + y), 6)}; corners {Row(i => seen.GetPixel(2 + i, 2 + i), 3)} | {Row(i => seen.GetPixel(Wide - 3 - i, 2 + i), 3)} | {Row(i => seen.GetPixel(2 + i, High - 3 - i), 3)} | {Row(i => seen.GetPixel(Wide - 3 - i, High - 3 - i), 3)}");
    }
}
