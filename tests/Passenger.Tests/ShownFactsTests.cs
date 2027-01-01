using Passenger.App.Showing;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What an agent is pointed to in a picture (<see cref="ShownFacts"/>): what is cut off and by what, what lies over
/// what, words short of room and words too faint, and nothing where a person would find nothing.</summary>
[Collection(Beside.Name)]
public sealed class ShownFactsTests
{
    [Fact]
    public void What_is_wrong_in_a_picture_is_pointed_out_and_nothing_else() => Cases.All(
        ("a button past its window's edge is cut off by the window and not by the panel between", A_button_past_its_windows_edge_is_cut_off_by_the_window_and_not_by_the_panel_between),
        ("a holder cut off is told by what it holds", A_holder_cut_off_is_told_by_what_it_holds),
        ("two controls over each other are one overlap", Two_controls_over_each_other_are_one_overlap),
        ("a text beside a button in one cell overlaps nothing", A_text_beside_a_button_in_one_cell_overlaps_nothing),
        ("a control holding another is not under it", A_control_holding_another_is_not_under_it),
        ("what is scrolled away lies over nothing", What_is_scrolled_away_lies_over_nothing),
        ("words short of room are told", Words_short_of_room_are_told),
        ("faint words are told but a disabled controls and large ones as WCAG has it", Faint_words_are_told_but_a_disabled_controls_and_large_ones_as_wcag_has_it),
        ("words another control lies over are not judged by its colors", Words_another_control_lies_over_are_not_judged_by_its_colors),
        ("with parts out of sight left out each other stands under what held it", With_parts_out_of_sight_left_out_each_other_stands_under_what_held_it));

    private static void With_parts_out_of_sight_left_out_each_other_stands_under_what_held_it()
    {
        IReadOnlyList<ShownPart> parts = ShownPart.InSight(
        [
            Part("Window", 0, 0, 100, 100), Part("Button", 0, 0, 0, 0, holder: 0), Part("List", 0, 20, 100, 200, holder: 0),
            Part("Row", 0, 20, 100, 20, holder: 2), Part("Button", 80, 20, 20, 20, holder: 3),
            Part("Row", 0, 120, 100, 20, holder: 2), Part("Button", 80, 90, 20, 50, holder: 5),
        ], new LookBox(0, 0, 100, 100));
        // The last button's row is out of sight, so it stands under the list.
        Assert.Equal([("Window", (int?)null), ("List", 0), ("Row", 1), ("Button", 2), ("Button", 1)], parts.Select(part => (part.Type, part.Holder)));
    }

    private static void A_button_past_its_windows_edge_is_cut_off_by_the_window_and_not_by_the_panel_between()
    {
        ShownFact fact = Assert.Single(Facts(
            Part("Window", 0, 0, 420, 260),
            Part("Grid", 0, 0, 420, 260, holder: 0),
            Part("StackPanel", 224, 200, 180, 40, holder: 1),
            Part("Button", 350, 200, 120, 40, holder: 2, look: new ElementLook { Used = true, Seen = new LookBox(350, 200, 70, 40) })));
        Assert.Equal((ShownFault.CutOff, 3, 0), (fact.Fault, fact.Part, fact.Other));
        Assert.Contains("50", fact.Said, StringComparison.Ordinal);
    }

    private static void A_holder_cut_off_is_told_by_what_it_holds()
    {
        LookBox seen = new(350, 0, 70, 40);
        ShownFact fact = Assert.Single(Facts(
            Part("Window", 0, 0, 420, 260),
            Part("Border", 350, 0, 120, 40, holder: 0, look: new ElementLook { Seen = seen }),
            Part("Button", 350, 0, 120, 40, holder: 1, look: new ElementLook { Used = true, Seen = seen })));
        Assert.Equal((ShownFault.CutOff, 2), (fact.Fault, fact.Part));
    }

    private static void Two_controls_over_each_other_are_one_overlap()
    {
        ShownFact fact = Assert.Single(Facts(Part("Form", 0, 0, 300, 200), Used("Button", 10, 10, 100, 30), Used("Button", 60, 20, 100, 30), Used("Button", 160, 20, 40, 30)));
        Assert.Equal((ShownFault.Overlaps, 1, 2), (fact.Fault, fact.Part, fact.Other));
    }

    private static void A_text_beside_a_button_in_one_cell_overlaps_nothing() => Assert.Empty(Facts(
        Part("Grid", 0, 0, 300, 40),
        Part("TextBlock", 0, 0, 300, 20, holder: 0, look: new ElementLook { Used = true, Words = [new LookWords("Total", new LookBox(0, 0, 40, 20), 14)] }),
        Used("Button", 200, 0, 100, 30)));

    private static void A_control_holding_another_is_not_under_it() =>
        Assert.Empty(Facts(Used("ListBox", 0, 0, 300, 200), Part("Button", 10, 10, 50, 20, holder: 0, look: new ElementLook { Used = true })));

    private static void What_is_scrolled_away_lies_over_nothing() => Assert.Empty(Facts(
        Part("Button", 0, 280, 80, 30, look: new ElementLook { Used = true, InView = new LookBox(0, 240, 80, 0) }),
        Used("TabItem", 0, 240, 70, 60)));

    private static void Words_short_of_room_are_told()
    {
        ShownFact fact = Assert.Single(Facts(Part("Button", 0, 0, 62, 30, look: new ElementLook { Used = true, Words = [new LookWords("Place the order", new LookBox(3, 3, 56, 20), 14) { AsksWidth = 100 }] })));
        Assert.Equal((ShownFault.WordsCut, 0), (fact.Fault, fact.Part));
    }

    private static void Words_another_control_lies_over_are_not_judged_by_its_colors()
    {
        ShownPart label = Part("Label", 0, 0, 80, 20, look: new ElementLook { Used = true, Words = [new LookWords("Postcode", new LookBox(0, 0, 60, 20), 14)] });
        Assert.Equal(ShownFault.Faint, Assert.Single(ShownFacts.Of([label, Used("Panel", 0, 60, 300, 50)], (_, _) => (0xFF0000, 0xF0F0F0))).Fault);
        Assert.Equal(ShownFault.Overlaps, Assert.Single(ShownFacts.Of([label, Used("Panel", 0, 10, 300, 50)], (_, _) => (0xFF0000, 0xF0F0F0))).Fault);
    }

    private static void Faint_words_are_told_but_a_disabled_controls_and_large_ones_as_wcag_has_it()
    {
        // #767676 on white is 4.54:1, #949494 3.03:1 and #dddddd 1.36:1.
        Assert.Empty(Said(0x767676, 14));
        Assert.Equal(ShownFault.Faint, Assert.Single(Said(0x949494, 14)).Fault);
        Assert.Empty(Said(0x949494, 24));
        Assert.Empty(Said(0x949494, 19, bold: true));
        Assert.Equal(ShownFault.Faint, Assert.Single(Said(0xDDDDDD, 24)).Fault);
        Assert.Empty(Said(0xDDDDDD, 14, disabled: true));
        // In the color of their ground they can't be seen at all, unless a sliver of them alone is in view.
        Assert.Equal(ShownFault.Faint, Assert.Single(Said(0xFFFFFF, 14)).Fault);
        Assert.Empty(Said(0xFFFFFF, 14, inView: new LookBox(0, 0, 40, 4)));

        static IReadOnlyList<ShownFact> Said(uint ink, double size, bool bold = false, bool disabled = false, LookBox? inView = null) => ShownFacts.Of(
            [Part("TextBlock", 0, 0, 100, 20, look: new ElementLook { Used = true, InView = inView, Disabled = disabled ? true : null, Words = [new LookWords("Total", new LookBox(0, 0, 40, 20), size) { Bold = bold ? true : null }] })],
            (_, _) => (0xFF000000 | ink, 0xFFFFFFFF));
    }

    private static IReadOnlyList<ShownFact> Facts(params IReadOnlyList<ShownPart> parts) => ShownFacts.Of(parts, (_, _) => null);

    private static ShownPart Used(string type, double x, double y, double width, double height) => Part(type, x, y, width, height, look: new ElementLook { Used = true });

    private static ShownPart Part(string type, double x, double y, double width, double height, int? holder = null, ElementLook? look = null) =>
        new(type, new LookBox(x, y, width, height)) { Holder = holder, Look = look ?? new ElementLook() };
}
