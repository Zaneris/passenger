using Avalonia.Media;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Showing;

/// <summary>A font file's own face, its letters, digits and signs drawn as its preview draws them, and which it lacks.</summary>
internal static class ShownFont
{
    private const double Wide = 900;

    [VerbatimWords(ShownViews.AgentsWords)]
    public static async Task<ShownPicture> DrawAsync(string file, ShownAs how, CancellationToken cancel)
    {
        UiThread.Check();
        using AssetPreview asset = await BackgroundWork.Run(() => AssetPreview.Load(file), cancel);
        using AssetPreviewControl view = new(asset);
        using UnseenRoot seen = new(view, how);
        seen.LayAsHighAsItAsks(how.Size?.Width ?? Wide);
        GlyphTypeface face = asset.Typeface!;
        string missing = AssetPreviewControl.MissingOf(face);
        return new ShownPicture(file)
        {
            Pixels = seen.Draw(),
            Width = seen.Size.Width,
            Height = seen.Size.Height,
            Notes =
            [
                $"Its family is {face.FamilyName}, {face.Weight}, {face.Style}, of {Numbers.Said(face.GlyphCount)} glyphs",
                missing.Length == 0 ? "It has every letter, digit and sign of ASCII" : $"It has no glyph for {missing}",
            ],
        };
    }
}
