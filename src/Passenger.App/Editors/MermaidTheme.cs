using Meziantou.Framework.Diagrams;
using Meziantou.Framework.VectorGraphics;
using Passenger.Core;

namespace Passenger.App.Editors;

/// <summary>The look a diagram is drawn in: the theme's colours by their tokens, the page's own under it, the window's
/// typeface and the language whose forms of letters its words take. Equal looks draw a text alike.</summary>
internal sealed record MermaidTheme(DiagramTheme Value, uint Ground, string Family, string Language)
{
    /// <summary>The size a diagram's words are drawn at in its own units: a paragraph's, as the page is first drawn.</summary>
    public const double WordsSize = 14;

    /// <summary>What draws the family, before the platform is asked for it.</summary>
    public MermaidFaces? Faces => MermaidFaces.Of(Family);

    public bool Equals(MermaidTheme? other) =>
        other is not null && Ground == other.Ground && Family == other.Family && Language == other.Language
        && Value.Palette.SequenceEqual(other.Value.Palette) && (Value with { Palette = other.Value.Palette }) == other.Value;

    public override int GetHashCode() =>
        HashCode.Combine(Value.IsDark, Value.PrimaryColor, Value.TextColor, Value.LineColor, Ground, Family, Language);

    /// <summary>The look of a page in its theme's colours, each asked for by its token with the one to take where the theme
    /// gives none, and its typeface.</summary>
    public static MermaidTheme Of(bool isDark, string family, Func<string, SceneColor, SceneColor> colourOf)
    {
        DiagramTheme baseTheme = isDark ? DiagramTheme.Dark : DiagramTheme.Default;
        SceneColor surface = colourOf(TokenKeys.Button, baseTheme.NodeBackground);
        SceneColor border = colourOf(TokenKeys.FieldBorder, baseTheme.NodeBorderColor);
        SceneColor text = colourOf(TokenKeys.Text, baseTheme.TextColor);
        SceneColor muted = colourOf(TokenKeys.TextMuted, baseTheme.TertiaryTextColor);
        SceneColor icon = colourOf(TokenKeys.Icon, baseTheme.LineColor);
        SceneColor field = colourOf(TokenKeys.Field, baseTheme.ClusterBackground);
        SceneColor list = colourOf(TokenKeys.List, baseTheme.SecondaryColor);
        SceneColor separator = colourOf(TokenKeys.Separator, baseTheme.SecondaryBorderColor);
        SceneColor ground = colourOf(TokenKeys.Editor_Background, baseTheme.EdgeLabelBackground);
        DiagramTheme theme = baseTheme with
        {
            IsDark = isDark,
            Background = null,
            FontSize = WordsSize,
            TitleFontSize = TypeRamp.Page,
            PrimaryColor = surface,
            PrimaryBorderColor = border,
            PrimaryTextColor = text,
            SecondaryColor = list,
            SecondaryBorderColor = separator,
            SecondaryTextColor = text,
            TertiaryColor = field,
            TertiaryBorderColor = separator,
            TertiaryTextColor = muted,
            NodeBackground = surface,
            NodeBorderColor = border,
            NodeTextColor = text,
            LineColor = icon,
            ArrowheadColor = icon,
            TextColor = text,
            TitleColor = text,
            EdgeLabelBackground = ground,
            ClusterBackground = field,
            ClusterBorderColor = border,
            NoteBackground = colourOf(TokenKeys.Banner, baseTheme.NoteBackground),
            NoteBorderColor = colourOf(TokenKeys.Accent, baseTheme.NoteBorderColor),
            NoteTextColor = text,
            RowOddBackground = field,
            RowEvenBackground = list,
            SpecialStateColor = text,
            InnerEndBackground = ground,
            CompositeBackground = field,
            CompositeTitleBackground = surface,
            AlternateBackground = list,
            Palette =
            [
                colourOf(TokenKeys.Graph_0, baseTheme.Palette[0]),
                colourOf(TokenKeys.Graph_1, baseTheme.Palette[1]),
                colourOf(TokenKeys.Graph_2, baseTheme.Palette[2]),
                colourOf(TokenKeys.Graph_3, baseTheme.Palette[3]),
                colourOf(TokenKeys.Graph_4, baseTheme.Palette[4]),
                colourOf(TokenKeys.Graph_5, baseTheme.Palette[5]),
            ],
        };
        uint page = 0xFF000000 | ((uint)ground.R << 16) | ((uint)ground.G << 8) | ground.B;
        return new MermaidTheme(theme, page, family, UiLanguage.InForce.Letters.Name);
    }
}
