using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.UnitTests.Forms;

/// <summary>A form's controls numbered for the Tab key by pressing them in turn.</summary>
public sealed class FormTabOrderTests
{
    private static DesignedBox Box(string field, int place, string? parent = "") => new(field, "Button", parent, 0, 0, 10, 10, false) { Control = true, TabPlace = place };

    private static readonly DesignedBox[] Boxes =
    [
        new("", "Form", null, 0, 0, 300, 200, true) { Control = true, TabPlace = 0 },
        Box("last", 7), Box("panel", 3), Box("first", 0), Box("second", 3),
        Box("inner", 1, "panel"), Box("other", 0, "panel"), Box("split.Panel1", 0, "first"), Box("deep", 4, "split.Panel1"),
        new("timer", "Timer", null, 0, 0, 0, 0, false),
    ];

    private static string Shown(FormTabOrder order)
    {
        IReadOnlyDictionary<string, int> places = order.Places(Boxes);
        return string.Join(", ", Boxes.Where(b => places.ContainsKey(b.Field)).Select(b => $"{b.Field} {FormTabOrder.Shown(Boxes, places, b.Field)}"));
    }

    [Fact]
    public void Controls_are_numbered_as_they_are_pressed_those_not_pressed_after_them_and_each_holders_own_apart()
    {
        FormTabOrder order = new();
        Assert.Equal("last 7, panel 3, first 0, second 3, inner 3.1, other 3.0, deep 0.4", Shown(order));
        Assert.Null(order.Edit(Boxes));

        order.Press("last");
        Assert.Equal("last 0, panel 2, first 1, second 3, inner 2.1, other 2.0, deep 1.4", Shown(order));
        order.Press("inner");
        order.Press("second");
        Assert.Equal("last 0, panel 3, first 2, second 1, inner 3.0, other 3.1, deep 2.4", Shown(order));
        // One that has its number keeps it, but the last, which gives it back.
        order.Press("last");
        order.Press("second");
        Assert.Equal("last 0, panel 2, first 1, second 3, inner 2.0, other 2.1, deep 1.4", Shown(order));
        Assert.True(order.Has("inner") && !order.Has("second"));

        DesignEdit edit = order.Edit(Boxes)!;
        Assert.Equal("last 0, panel 2, first 1, inner 0, other 1", string.Join(", ", edit.Each!.Select(e => $"{e.Components.Single()} {e.X}")));
        Assert.Equal(edit.Each!.Select(e => e.Components.Single()), edit.Components);
    }
}
