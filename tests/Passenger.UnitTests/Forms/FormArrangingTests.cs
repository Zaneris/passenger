using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.UnitTests.Forms;

/// <summary>Several controls chosen on a form, arranged by the one chosen last.</summary>
public sealed class FormArrangingTests
{
    private static DesignedBox Box(string field, double x, double y, double width, double height, string? parent = "") =>
        new(field, "Button", parent, x, y, width, height, false) { Control = true };

    /// <summary>Each control where its edits leave it, as x, y, width and height.</summary>
    private static string Arranged(FormArrangement how, params DesignedBox[] chosen)
    {
        IReadOnlyList<DesignEdit> edits = FormArranging.Edits(how, chosen);
        return string.Join(" | ", chosen.Select(box => edits.SingleOrDefault(e => e.Components.Single() == box.Field) switch
        {
            { Kind: DesignEditKinds.Move } moved => $"{box.X + moved.X},{box.Y + moved.Y},{box.Width},{box.Height}",
            { } sized => $"{sized.X},{sized.Y},{sized.Width},{sized.Height}",
            null => $"{box.X},{box.Y},{box.Width},{box.Height}",
        }));
    }

    [Theory]
    [InlineData(FormArrangement.Lefts, "50,10,40,20 | 50,60,80,30 | 50,100,60,24")]
    [InlineData(FormArrangement.Centers, "60,10,40,20 | 40,60,80,30 | 50,100,60,24")]
    [InlineData(FormArrangement.Rights, "70,10,40,20 | 30,60,80,30 | 50,100,60,24")]
    [InlineData(FormArrangement.Tops, "10,100,40,20 | 90,100,80,30 | 50,100,60,24")]
    [InlineData(FormArrangement.Middles, "10,102,40,20 | 90,97,80,30 | 50,100,60,24")]
    [InlineData(FormArrangement.Bottoms, "10,104,40,20 | 90,94,80,30 | 50,100,60,24")]
    [InlineData(FormArrangement.SameWidth, "10,10,60,20 | 90,60,60,30 | 50,100,60,24")]
    [InlineData(FormArrangement.SameHeight, "10,10,40,24 | 90,60,80,24 | 50,100,60,24")]
    [InlineData(FormArrangement.SameSize, "10,10,60,24 | 90,60,60,24 | 50,100,60,24")]
    [InlineData(FormArrangement.SpaceDown, "10,10,40,20 | 90,50,80,30 | 50,100,60,24")]
    public void Controls_are_arranged_by_the_one_chosen_last(FormArrangement how, string arranged) =>
        Assert.Equal(arranged, Arranged(how, Box("a", 10, 10, 40, 20), Box("b", 90, 60, 80, 30), Box("c", 50, 100, 60, 24)));

    [Fact]
    public void The_outer_two_stay_as_controls_are_spaced_whatever_order_they_were_chosen_in_and_room_that_does_not_divide_is_shared_out()
    {
        Assert.Equal("104,0,10,10 | 0,0,10,10 | 35,0,10,10 | 69,0,10,10",
            Arranged(FormArrangement.SpaceAcross, Box("d", 104, 0, 10, 10), Box("a", 0, 0, 10, 10), Box("b", 12, 0, 10, 10), Box("c", 90, 0, 10, 10)));
        // More of them than there is room for lie over one another alike.
        Assert.Equal("0,0,50,10 | 20,0,50,10 | 40,0,50,10", Arranged(FormArrangement.SpaceAcross, Box("a", 0, 0, 50, 10), Box("b", 35, 0, 50, 10), Box("c", 40, 0, 50, 10)));
        Assert.Empty(FormArranging.Edits(FormArrangement.SpaceAcross, [Box("a", 0, 0, 50, 10), Box("b", 90, 0, 50, 10)]));
        Assert.Empty(FormArranging.Edits(FormArrangement.Lefts, [Box("a", 0, 0, 50, 10)]));
    }

    [Fact]
    public void A_size_by_so_much_and_an_arrangement_are_worked_out_from_where_the_controls_stand()
    {
        DesignEdit grow = new(DesignEditKinds.Grow) { Components = ["a"], X = 0, Y = 1 };
        Assert.True(FormArranging.Standing(grow, [Box("a", 5, 6, 40, 20)]) is { Kind: DesignEditKinds.Resize, X: 5, Y: 6, Width: 40, Height: 21 });
        // As the one before it left the control, never the size it had as the key was pressed.
        Assert.True(FormArranging.Standing(grow, [Box("a", 5, 6, 40, 21)]) is { Height: 22 });
        Assert.True(FormArranging.Standing(grow with { Components = ["a", "b"] }, [Box("a", 0, 0, 40, 20), Box("b", 0, 50, 30, 10)])
            is { Kind: DesignEditKinds.Arrange, Components.Count: 2, Each: [{ Width: 40, Height: 21 }, { Width: 30, Height: 11 }] });
        DesignEdit lefts = new(DesignEditKinds.Arrange) { Components = ["a", "b"], How = FormArrangement.Lefts };
        Assert.True(FormArranging.Standing(lefts, [Box("a", 7, 0, 40, 20), Box("b", 10, 50, 30, 10)]) is { Each: [{ Kind: DesignEditKinds.Move, X: 3 }] });
        Assert.Null(FormArranging.Standing(lefts, [Box("a", 10, 0, 40, 20), Box("b", 10, 50, 30, 10)]));
        Assert.Null(FormArranging.Standing(grow, []));
        DesignEdit move = new(DesignEditKinds.Move) { Components = ["a"], X = -1 };
        Assert.Same(move, FormArranging.Standing(move, []));
    }

    [Fact]
    public void A_held_keys_steps_join_the_one_of_the_same_controls_still_waiting()
    {
        DesignEdit left = new(DesignEditKinds.Move) { Components = ["a"], X = -1 };
        Assert.True(FormArranging.Joined(FormArranging.Joined(left, left)!, left) is { X: -3, Y: 0 });
        DesignEdit both = new(DesignEditKinds.Arrange) { Components = ["a", "b"], Each = [left, left with { Components = ["b"] }] };
        Assert.True(FormArranging.Joined(both, both) is { Each: [{ X: -2 }, { X: -2, Components: ["b"] }] });
        Assert.Null(FormArranging.Joined(left, left with { Components = ["b"] }));
        Assert.Null(FormArranging.Joined(left, new DesignEdit(DesignEditKinds.Grow) { Components = ["a"], X = -1 }));
        Assert.Null(FormArranging.Joined(left with { Parent = "box" }, left));
        Assert.Null(FormArranging.Joined(new DesignEdit(DesignEditKinds.Delete) { Components = ["a"] }, new DesignEdit(DesignEditKinds.Delete) { Components = ["a"] }));
    }

    [Fact]
    public void A_frame_touches_the_controls_of_its_own_holder_alone_and_the_one_nearest_the_top_left_is_chosen_last()
    {
        DesignedBox[] boxes =
        [
            new("", "Form", null, 0, 0, 300, 200, true) { Control = true },
            Box("low", 10, 100, 40, 20), Box("far", 200, 10, 40, 20), Box("near", 10, 10, 40, 20), Box("inside", 12, 102, 5, 5, "low"),
            Box("undrawn", 0, 0, 0, 0), Box("split.Panel1", 5, 5, 50, 50), Box("item", 10, 10, 40, 20) with { Control = false },
        ];
        string Touched((double, double, double, double)? frame, string holder = "") => string.Join(", ", FormArranging.Touched(boxes, holder, frame).Select(b => b.Field));
        Assert.Equal("low, far, near", Touched(null));
        Assert.Equal("low, near", Touched((0, 0, 11, 101)));
        Assert.Equal(string.Empty, Touched((0, 0, 10, 10)));
        Assert.Equal("inside", Touched((0, 0, 300, 200), "low"));
    }
}
