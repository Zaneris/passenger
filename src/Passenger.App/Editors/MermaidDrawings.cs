using Meziantou.Framework.Diagrams;
using Meziantou.Framework.Mermaid;
using Meziantou.Framework.VectorGraphics;
using Passenger.Core;

namespace Passenger.App.Editors;

/// <summary>A Mermaid block drawn: its picture with its words in the order drawn, for a screen reader, and the size of its
/// smallest, or why its code is shown instead.</summary>
internal sealed record MermaidRender(SvgPicture? Picture, string Said, double SmallestWords, Words? Problem)
{
    /// <summary>Where its text does not read, a line of the block's from 1, and what its reader says there; null where it reads.</summary>
    public (int Line, string Why)? Unread { get; init; }

    /// <summary>A block that is not drawn, and why.</summary>
    public static MermaidRender Undrawn(Words why) => new(null, string.Empty, 0, why);
}

/// <summary>Mermaid's text drawn as a picture in a look (<see cref="MermaidTheme"/>), off the window's thread. A text is
/// a repository's: nothing it names is fetched, opened or run, what a drawing asks to measure is bounded
/// (<see cref="MermaidMeasurer"/>), and one that asks more says so.</summary>
internal static class MermaidDrawings
{
    /// <summary>The most characters of a diagram's words a screen reader is told.</summary>
    private const int MostSaid = 1000;

    /// <summary>The most characters of the reader's words on a text that does not read, which may quote it whole.</summary>
    private const int LongestWhy = 200;

    /// <summary>Whether a fenced code block's info string names Mermaid.</summary>
    public static bool IsMermaid(string info) => ColouredCode.LanguageOf(info) == Languages.Language.Mermaid;

    /// <summary>A block's height before it is drawn, from its lines.</summary>
    public static double Estimate(string source) => Math.Clamp(120 + (12 * source.AsSpan().Count('\n')), 160, 360);

    /// <summary>A diagram's text drawn, on a stack its nesting can't run out of.</summary>
    public static MermaidRender Render(string source, MermaidTheme theme) => DeepText.Read(source.Length, () => Rendering(source, theme));

    [VerbatimWords("what Mermaid's reader says of the person's own text, in its words")]
    private static MermaidRender Rendering(string source, MermaidTheme theme)
    {
        try
        {
            if (!MermaidDocument.TryParse(source, new MermaidParseOptions { DefaultTheme = theme.Value }, out MermaidDocument? document, out MermaidParseError error))
            {
                string said = TextCuts.To(error.Message, LongestWhy);
                return MermaidRender.Undrawn(EditorWords.MermaidUnread(error.Line, error.Column, Words.Verbatim(said))) with { Unread = (error.Line, said) };
            }
            InPagesLook(document.Content, theme);
            Scene scene = document.Content.CreateScene(new MermaidMeasurer(theme));
            if (scene.Width > SvgPicture.Largest || scene.Height > SvgPicture.Largest)
            {
                return MermaidRender.Undrawn(EditorWords.MermaidTooLarge);
            }
            double smallest = MermaidTheme.WordsSize;
            foreach (SceneElement element in MermaidContrast.Elements(scene.Root))
            {
                // Where a click on it would lead is no part of a picture, and nothing here opens it.
                element.Hyperlink = null;
                smallest = element is SceneText { Font.Size: > 0 and var size } ? Math.Min(smallest, size) : smallest;
            }
            MermaidContrast.Hold(scene, theme.Ground);
            (SvgPicture? picture, Words? problem) = SvgPicture.Read(InLanguage(SvgSceneRenderer.Render(scene), theme.Language), file: null, theme.Faces);
            return picture is not null
                ? new MermaidRender(picture, SaidOf(scene), smallest, null)
                : MermaidRender.Undrawn(problem is null ? EditorWords.MermaidTooLarge : EditorWords.MermaidUndrawn(problem));
        }
        catch (RefusedException refused)
        {
            return MermaidRender.Undrawn(refused.Why);
        }
        catch (Exception failure)
        {
            // Whatever a repository's text makes the library throw is why this block shows its code.
            return MermaidRender.Undrawn(EditorWords.MermaidUndrawn(RefusedException.Of(failure)));
        }
    }

    /// <summary>A diagram's words in the window's font, whichever one its text asks for, as every other block's are, and a
    /// chart's parts in the theme's colours for lines and slices where its text chose neither a theme nor their own.</summary>
    private static void InPagesLook(ISceneSource content, MermaidTheme theme)
    {
        if (content is Diagram diagram)
        {
            diagram.Theme = diagram.Theme with { FontFamily = null };
        }
        else if (content is MermaidChart chart)
        {
            chart.Theme = chart.Theme with { FontFamily = null };
            if (chart.Theme.Palette.SequenceEqual(theme.Value.Palette))
            {
                Colour(chart, theme.Value);
            }
        }
    }

    private static void Colour(MermaidChart chart, DiagramTheme theme)
    {
        switch (chart)
        {
            case PieChart pie:
                for (int slice = 0; slice < pie.Slices.Count; slice++)
                {
                    pie.SliceColors.TryAdd(slice, theme.GetPaletteColor(slice));
                }
                break;
            case XyChart { PlotColors: { Count: 0 } plots }:
                foreach (SceneColor colour in theme.Palette)
                {
                    plots.Add(colour);
                }
                break;
            case SankeyChart sankey:
                foreach (string node in sankey.Links.SelectMany(link => (string[])[link.Source, link.Target]))
                {
                    sankey.NodeColors.TryAdd(node, theme.GetPaletteColor(sankey.NodeColors.Count));
                }
                break;
            case RadarChart radar:
                radar.GraticuleColor ??= theme.SecondaryBorderColor;
                break;
        }
    }

    /// <summary>The SVG with the language whose forms of letters its words take.</summary>
    private static string InLanguage(string svg, string language) =>
        language.Length > 0 && svg.StartsWith("<svg ", StringComparison.Ordinal) ? $"<svg xml:lang=\"{language}\" {svg.AsSpan(5)}" : svg;

    /// <summary>A diagram's words in the order drawn, each once, as far as a reader is told them.</summary>
    private static string SaidOf(Scene scene)
    {
        List<string> said = [];
        HashSet<string> heard = new(StringComparer.Ordinal);
        int length = 0;
        foreach (SceneText text in MermaidContrast.Elements(scene.Root).OfType<SceneText>())
        {
            string words = text.Text.Trim();
            if (words.Length > 0 && heard.Add(words))
            {
                said.Add(words);
                length += words.Length + 2;
            }
            if (length > MostSaid)
            {
                break;
            }
        }
        return TextCuts.To(string.Join(", ", said), MostSaid);
    }
}
