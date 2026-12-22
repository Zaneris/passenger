using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Editor;

namespace Passenger.App.Editors;

/// <summary>A part of a long block's words, whole lines of it, selectable to copy and its links followed as a block of
/// Markdown's words (<see cref="MarkdownText"/>): laid out through a text source of its own over the block's words, no
/// run made of them, its words shaped once for every layout of it (a selection's, an arrange's) until their look changes.</summary>
public sealed class MarkdownLines : SelectableWords
{
    private readonly TextRunCache shaped = new();
    private readonly Dictionary<int, TextRunProperties> looks = [];
    private MarkdownWords words;
    private int start;
    private int limit;

    internal MarkdownLines(MarkdownWords words, int start, int limit, MarkdownPage page)
    {
        this.words = words;
        this.start = start;
        this.limit = limit;
        TextWrapping = TextWrapping.Wrap;
        Follow = link => page.Follow((Uri)link.Target);
        Tokens.Follow(this, Restyle);
        Show(limit);
    }

    /// <summary>The words as drawn.</summary>
    public string Shown => Text ?? "";

    /// <summary>Where its words begin in the block's.</summary>
    internal int Start => start;

    /// <summary>Where a link's first word is drawn among the lines, for a click on it.</summary>
    public Point PointOf(Uri target) => PointOf(WordLinks.First(l => Equals(l.Target, target)));

    /// <summary>Select All, in the menu or by its keys, selects the block's words whole, every part's.</summary>
    public override void SelectWhole()
    {
        if (Parent is LongMarkdownText block)
        {
            block.SelectAll();
        }
        else
        {
            base.SelectWhole();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Application.Current?.PlatformSettings?.HotkeyConfiguration.SelectAll.Any(keys => keys.Matches(e)) == true)
        {
            SelectWhole();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    /// <summary>Lays the part out at a width: its lines kept but the last, which the words past it could break otherwise,
    /// unless they end the block, and ending at <paramref name="preferred"/> where one of them does; where it ends and how
    /// tall it is, null where it kept no line.</summary>
    internal (int End, double Height)? Lay(double width, int? preferred)
    {
        using TextLayout laid = Layout(width, 0);
        IReadOnlyList<TextLine> lines = laid.TextLines;
        int keep = limit < words.Text.Length ? lines.Count - 1 : lines.Count;
        (int End, double Height, int Count)? chosen = null;
        int at = start;
        double height = 0;
        for (int i = 0; i < keep; i++)
        {
            at = Math.Min(at + lines[i].Length, limit);
            height += lines[i].Height;
            if (chosen is null || chosen.Value.End != preferred)
            {
                chosen = (at, height, i + 1);
            }
        }
        if (chosen is not { } part)
        {
            return null;
        }
        // The block's last lines hold the rest of its words, however few of them a line without room shows.
        int end = part.Count == keep && limit == words.Text.Length ? limit : part.End;
        MaxLines = end == limit ? 0 : part.Count;
        Show(end);
        return (end, part.Height);
    }

    /// <summary>Takes the block's changed words, its own alike in them, its place moved by <paramref name="shift"/>.</summary>
    internal void Take(MarkdownWords next, int shift)
    {
        words = next;
        start += shift;
        limit += shift;
    }

    /// <summary>Its words to a place, and the links among them.</summary>
    private void Show(int end)
    {
        Text = words.Text[start..end];
        List<WordsLink> mine = [];
        foreach (WordsLink link in words.Links)
        {
            if (link.End > start && link.Start < end)
            {
                mine.Add(new WordsLink(Math.Max(link.Start, start) - start, Math.Min(link.End, end) - start, link.Target));
            }
        }
        WordLinks = mine;
    }

    protected override TextLayout CreateTextLayout(string? text)
    {
        Size room = GetMaxSizeFromConstraint();
        return Layout(room.Width, MaxLines, room.Height);
    }

    private TextLayout Layout(double width, int maxLines, double height = double.PositiveInfinity)
    {
        GenericTextRunProperties plain = new(new Typeface(FontFamily, FontStyle, FontWeight, FontStretch, FontVariations), FontSize,
            TextDecorations, Foreground, fontFeatures: FontFeatures);
        GenericTextParagraphProperties paragraph = new(FlowDirection, TextAlignment, true, false, plain, TextWrapping, LineHeight, 0, LetterSpacing);
        return new TextLayout(new Source(this), paragraph, TextTrimming, width, height, maxLines, shaped);
    }

    /// <summary>A look's properties beside the part's own, as a run of it would take them.</summary>
    private TextRunProperties PropertiesOf(MarkdownWords.Look look, bool linked)
    {
        int key = ((int)look << 1) | (linked ? 1 : 0);
        if (looks.TryGetValue(key, out TextRunProperties? made))
        {
            return made;
        }
        bool code = (look & MarkdownWords.Look.Code) != 0;
        FontFamily family = code ? this.TryFindResource(CodeFonts.Key, ActualThemeVariant, out object? font) && font is FontFamily coded ? coded : CodeEditor.CodeFont : FontFamily;
        Typeface typeface = new(family, (look & MarkdownWords.Look.Italic) != 0 ? FontStyle.Italic : FontStyle,
            (look & MarkdownWords.Look.Bold) != 0 ? FontWeight.Bold : FontWeight, FontStretch, FontVariations);
        IBrush? ink = linked ? Tokens.Find(this, TokenKeys.Link) ?? Foreground
            : (look & MarkdownWords.Look.Muted) != 0 ? Tokens.Find(this, TokenKeys.TextMuted) ?? Foreground : Foreground;
        made = new GenericTextRunProperties(typeface, FontSize, (look & MarkdownWords.Look.Underline) != 0 ? Avalonia.Media.TextDecorations.Underline : TextDecorations,
            ink, code ? Tokens.Find(this, TokenKeys.Hover) : null, fontFeatures: FontFeatures);
        looks[key] = made;
        return made;
    }

    /// <summary>Its look changed (the theme, the code font, its own font): shaped again.</summary>
    private void Restyle()
    {
        shaped.Invalidate();
        looks.Clear();
        InvalidateTextLayout();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FontSizeProperty || change.Property == FontWeightProperty || change.Property == FontStyleProperty
            || change.Property == FontFamilyProperty || change.Property == FontStretchProperty || change.Property == FontVariationsProperty
            || change.Property == FlowDirectionProperty || change.Property == LetterSpacingProperty || change.Property == TextDecorationsProperty
            || change.Property == FontFeaturesProperty || change.Property == ForegroundProperty || change.Property == LetterForms.LanguageProperty)
        {
            Restyle();
        }
    }

    /// <summary>The part's words from the block's, a stretch of one look a run, to the end it is laid out to.</summary>
    private readonly struct Source(MarkdownLines lines) : ITextSource
    {
        public TextRun? GetTextRun(int textSourceIndex)
        {
            int at = lines.start + textSourceIndex;
            if (at >= lines.limit)
            {
                return new TextEndOfParagraph();
            }
            MarkdownWords.Piece piece = lines.words.Pieces[lines.words.PieceAt(at)];
            int end = Math.Min(piece.End, lines.limit);
            return new TextCharacters(lines.words.Text.AsMemory(at, end - at), lines.PropertiesOf(piece.Look, piece.Link is not null));
        }
    }
}
