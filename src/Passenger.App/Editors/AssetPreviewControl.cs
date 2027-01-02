using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Editors;

/// <summary>A group's own view of a document's shared image or local font face: an image in a <see cref="ZoomedPicture"/>,
/// fitted but never enlarged until it is zoomed, its zoom's buttons and its size in a bar over it and its keys its own. The
/// control owns its glyph runs, not the asset, so closing one split leaves the other splits' previews intact.</summary>
public sealed class AssetPreviewControl : DockPanel, IDisposable, IOwnKeys
{
    /// <summary>The image's picture, null for a font.</summary>
    private readonly ZoomedPicture? picture;

    private const string Uppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string Lowercase = "abcdefghijklmnopqrstuvwxyz";
    private const string Digits = "0123456789";
    private const string Symbols = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";
    private const double Gap = Gaps.Normal;
    private const double SampleSize = 30;

    private readonly List<FontSample> samples = [];

    /// <summary>Shows the borrowed asset as a fitted image with dimensions, or as labelled samples of its own font; a
    /// stand-in whose decode is still under way as the ring that says so, which the group replaces once it lands.</summary>
    public AssetPreviewControl(AssetPreview asset)
    {
        Focusable = true;
        LastChildFill = true;
        Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Editor_Background));
        if (asset.IsPending)
        {
            Words loadingWords = asset.Kind == AssetKind.Font ? EditorWords.LoadingFont : EditorWords.LoadingImage;
            TextBlock loading = MutedText.Of(loadingWords);
            loading.VerticalAlignment = VerticalAlignment.Center;
            StackPanel waiting = new()
            {
                Orientation = Orientation.Horizontal,
                Spacing = Gap,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { new WorkingRing { Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Center }, loading },
            };
            ShownWords.Set(waiting, AutomationProperties.NameProperty, loadingWords);
            Children.Add(waiting);
            return;
        }
        if (asset.Bitmap is { } bitmap)
        {
            Words width = Words.Verbatim(bitmap.PixelSize.Width.ToString(CultureInfo.InvariantCulture));
            Words height = Words.Verbatim(bitmap.PixelSize.Height.ToString(CultureInfo.InvariantCulture));
            TextBlock dimensions = MutedText.Caption(asset.Frames > 1 ? EditorWords.PixelsOfFrames(width, height, asset.Frames) : EditorWords.Pixels(width, height));
            dimensions.Margin = new Thickness(Gaps.Normal, 0);
            dimensions.HorizontalAlignment = HorizontalAlignment.Right;
            picture = new ZoomedPicture { Picture = bitmap };
            ShownWords.Set(picture, AutomationProperties.NameProperty, EditorWords.ImagePreview);
            SetDock(picture.Tools, Dock.Left);
            Children.Add(ToolWindows.ToolBars.OverEditor(new DockPanel { Children = { picture.Tools, dimensions } }));
            Children.Add(picture);
            // Shrunk to fit but never enlarged, so a small icon shows as it is rather than blurred.
            picture.FitDown();
            KeyDown += (_, e) =>
            {
                if (picture.CommandFor(e) is { } zoom)
                {
                    zoom();
                    e.Handled = true;
                }
            };
            return;
        }
        if (asset.Typeface is not { } typeface)
        {
            return;
        }
        StackPanel content = new() { Spacing = Gaps.Wide, Margin = new Thickness(Gaps.Group) };
        content.Children.Add(Label(EditorWords.LocalFont(typeface.FamilyName)));
        AddSample(content, typeface, EditorWords.FontUppercase, Uppercase);
        AddSample(content, typeface, EditorWords.FontLowercase, Lowercase);
        AddSample(content, typeface, EditorWords.FontDigits, Digits);
        AddSample(content, typeface, EditorWords.FontSymbols, Symbols);
        string missing = MissingOf(typeface);
        content.Children.Add(Label(missing.Length == 0 ? EditorWords.AllGlyphsPresent : EditorWords.MissingGlyphs(missing)));
        Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = content,
        });
    }

    /// <summary>Which of the sample's characters a face has no glyph for, each by its number; empty for none.</summary>
    internal static string MissingOf(GlyphTypeface typeface) => string.Join(" ", (Uppercase + Lowercase + Digits + Symbols + " ")
        .Where(character => typeface.CharacterToGlyphMap.GetGlyph(character) == 0)
        .Select(character => $"U+{(int)character:X4}"));

    private void AddSample(StackPanel content, GlyphTypeface typeface, Words label, string text)
    {
        content.Children.Add(Label(label));
        FontSample sample = new(typeface, text);
        samples.Add(sample);
        content.Children.Add(sample);
    }

    private static TextBlock Label(Words text)
    {
        TextBlock label = new WrappingWords { [ShownWords.TextProperty] = text, Margin = new Thickness(Gap) };
        label.Bind(TextBlock.ForegroundProperty, label.GetResourceObservable(TokenKeys.Text));
        return label;
    }

    /// <summary>The picture's zoom, while it shows an image.</summary>
    public ZoomedPicture? Picture => picture;

    /// <summary>An image's zoom keys are its own, ahead of the IDE's keymap (whose ⌘- is Back).</summary>
    public bool TakesKey(Avalonia.Input.KeyEventArgs e) => picture?.CommandFor(e) is not null;

    /// <summary>Releases this group's glyph runs and visuals, leaving the document's shared asset alive.</summary>
    public void Dispose()
    {
        foreach (FontSample sample in samples)
        {
            sample.Dispose();
        }
        samples.Clear();
        Children.Clear();
    }

    /// <summary>A sample drawn from the local face's glyphs directly, so missing characters cannot use a fallback font.</summary>
    private sealed class FontSample : TemplatedControl, IDisposable
    {
        private readonly GlyphRun run;
        private readonly Rect bounds;

        static FontSample() => AffectsRender<FontSample>(ForegroundProperty);

        public FontSample(GlyphTypeface typeface, string text)
        {
            ushort[] glyphs = [.. text.Select(character => typeface.CharacterToGlyphMap.GetGlyph(character))];
            run = new GlyphRun(typeface, SampleSize, text.AsMemory(), glyphs);
            bounds = run.Bounds.Union(run.InkBounds);
            AutomationProperties.SetName(this, text);
            Bind(ForegroundProperty, this.GetResourceObservable(TokenKeys.Text));
        }

        /// <inheritdoc/>
        protected override Size MeasureOverride(Size availableSize) => new(bounds.Width + (2 * Gap), bounds.Height + (2 * Gap));

        /// <inheritdoc/>
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            using (context.PushTransform(Matrix.CreateTranslation(Gap - bounds.X, Gap - bounds.Y)))
            {
                context.DrawGlyphRun(Foreground, run);
            }
        }

        /// <inheritdoc/>
        public void Dispose() => run.Dispose();
    }
}
