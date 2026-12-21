using Passenger.Editor;
using Passenger.Text;

namespace Passenger.UnitTests.Editor;

/// <summary>A document's colour swatches are hints of their own: a reading that sets the other hints keeps them, they go
/// with the text through an edit as the other hints do, a swatch at a parameter name's place is drawn after the name, and
/// swatches found again as they are drawn tell the editors nothing.</summary>
public class SwatchHintsTests
{
    private const string Text = "Use(a: Colors.Red, b: Colors.Blue);";

    [Fact]
    public void Swatches_are_hints_of_their_own_that_other_hints_never_take_away() => Cases.All(
        ("setting the other hints keeps the swatches and setting the swatches keeps the others", Setting_the_other_hints_keeps_the_swatches_and_setting_the_swatches_keeps_the_others),
        ("a swatch at a parameter name's place is drawn after the name", A_swatch_at_a_parameter_names_place_is_drawn_after_the_name),
        ("an edit before them carries the swatches with the other hints", An_edit_before_them_carries_the_swatches_with_the_other_hints),
        ("swatches found again as they are drawn tell the editors nothing", Swatches_found_again_as_they_are_drawn_tell_the_editors_nothing));

    private void Setting_the_other_hints_keeps_the_swatches_and_setting_the_swatches_keeps_the_others()
    {
        DocumentDecorations decorations = new(new TextDocument(Text));
        decorations.SetSwatches([Swatch(Text.IndexOf("Colors.Red", StringComparison.Ordinal), "#FFFF0000")]);
        decorations.SetInlayHints([Name(4, "a:")]);
        decorations.SetInlayHints([Name(4, "a:"), Name(19, "b:")]);
        Assert.Equal(["a:", "#FFFF0000", "b:"], decorations.InlayHints.Select(h => h.Label));
        decorations.SetSwatches([]);
        Assert.Equal(["a:", "b:"], decorations.InlayHints.Select(h => h.Label));
        Assert.Equal(["a:", "b:"], decorations.Hints.Select(h => h.Label));
    }

    private void A_swatch_at_a_parameter_names_place_is_drawn_after_the_name()
    {
        DocumentDecorations decorations = new(new TextDocument(Text));
        int red = Text.IndexOf("Colors.Red", StringComparison.Ordinal);
        decorations.SetSwatches([Swatch(red, "#FFFF0000")]);
        decorations.SetInlayHints([Name(red, "a:"), new InlayHint(red, ":Color", Kind: InlayHintKind.Type)]);
        Assert.Equal([":Color", "a:", "#FFFF0000"], decorations.InlayHints.Select(h => h.Label));
    }

    private void An_edit_before_them_carries_the_swatches_with_the_other_hints()
    {
        TextDocument text = new(Text);
        DocumentDecorations decorations = new(text);
        int blue = Text.IndexOf("Colors.Blue", StringComparison.Ordinal);
        decorations.SetSwatches([Swatch(blue, "#FF0000FF")]);
        decorations.SetInlayHints([Name(4, "a:")]);
        text.Edit([new TextEdit(0, 0, "x.")], SelectionSet.Single(0), SelectionSet.Single(2));
        Assert.Equal([blue + 2], decorations.Swatches.Select(h => h.Offset));
        Assert.Equal([6, blue + 2], decorations.InlayHints.Select(h => h.Offset));
    }

    private void Swatches_found_again_as_they_are_drawn_tell_the_editors_nothing()
    {
        DocumentDecorations decorations = new(new TextDocument(Text));
        int red = Text.IndexOf("Colors.Red", StringComparison.Ordinal);
        decorations.SetSwatches([Swatch(red, "#FFFF0000", "found first")]);
        int told = 0;
        decorations.Changed += (_, _) => told++;
        decorations.SetSwatches([Swatch(red, "#FFFF0000", "found again")]);
        Assert.True(told == 0, $"Swatches found again as they are drawn told the editors {told} times, so each reading of the file draws them again");
        Assert.Equal("found again", decorations.Swatches.Single().Data);
        decorations.SetSwatches([Swatch(red, "#FF00FF00")]);
        Assert.Equal(1, told);
    }

    private static InlayHint Swatch(int offset, string colour, object? data = null) => new(offset, colour, Kind: InlayHintKind.Swatch, Data: data);

    private static InlayHint Name(int offset, string label) => new(offset, label, PadRight: true);
}
