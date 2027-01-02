using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.UnitTests.Forms;

/// <summary>What components chosen together on a form have in common, as Properties lists it.</summary>
public sealed class SharedListingTests
{
    private static DesignProperty Property(string name, string text, bool set = false, params DesignProperty[] parts) => new(name, "Layout", "Size", text) { Set = set, Parts = parts.Length == 0 ? null : parts };

    /// <summary>One property of components, the last the inspected one, merged as listed.</summary>
    private static DesignProperty Merged(params DesignProperty[] each)
    {
        Inspection inspected = new("last", [each[^1]], []) { Beside = [.. each.SkipLast(1).Select((p, i) => new Inspection($"other{i}", [p], []))] };
        return Assert.Single(SharedListing.Properties(new DesignTogether([each[0].Name], [], []), inspected));
    }

    [Fact]
    public void A_value_all_hold_is_listed_and_one_they_differ_in_is_none_and_says_so_each_part_by_itself()
    {
        Assert.Equal(("90, 23", false, false), Told(Merged(Property("Size", "90, 23"), Property("Size", "90, 23"))));
        DesignProperty size = Merged(Property("Size", "90, 23", false, Property("Size.Width", "90"), Property("Size.Height", "23")), Property("Size", "80, 23", true, Property("Size.Width", "80"), Property("Size.Height", "23")));
        Assert.Equal((string.Empty, true, true), Told(size));
        Assert.Equal([(string.Empty, true, false), ("23", false, false)], size.Parts!.Select(Told));

        static (string, bool, bool) Told(DesignProperty property) => (property.Text, property.Differs, property.Set);
    }

    [Fact]
    public void Flags_that_differ_say_which_all_hold_and_which_only_some_and_one_turned_leaves_the_rest()
    {
        DesignProperty Anchor(string text) => Property("Anchor", text) with { Flags = ["Top", "Bottom", "Left", "Right"], Enum = true };
        Assert.Equal([("Left", false), ("Right", false), ("Top", true)], Merged(Anchor("Top, Left"), Anchor("Top, Right")).Held!.Select(f => (f.Key, f.Value)).OrderBy(f => f.Key, StringComparer.Ordinal));
        Assert.Null(Merged(Anchor("Top, Left"), Anchor("Top, Left")).Held);
        Assert.Equal(["Top, Bottom, Left", "Left", "None", "Right"],
            [FormValues.Flagged(Anchor("Top, Left"), "Bottom", true), FormValues.Flagged(Anchor("Top, Left"), "Top", false), FormValues.Flagged(Anchor("Top"), "Top", false), FormValues.Flagged(Anchor("None"), "Right", true)]);
    }

    [Fact]
    public void Only_what_all_share_is_listed_and_an_event_with_other_handlers_says_so()
    {
        DesignTogether together = new(["Text"], ["Click", "Enter"], []);
        Inspection inspected = new("last", [Property("Text", "One"), Property("FlatStyle", "Flat")], [new DesignEvent("Click", "Action") { Handler = "Pressed" }, new DesignEvent("Enter", "Focus"), new DesignEvent("Popup", "Action")])
        {
            Beside = [new Inspection("other", [Property("Text", "One")], [new DesignEvent("Click", "Action"), new DesignEvent("Enter", "Focus")])],
        };
        Assert.Equal(["Text"], SharedListing.Properties(together, inspected).Select(p => p.Name));
        Assert.Equal([("Click", null, true), ("Enter", null, false)], SharedListing.Events(together, inspected).Select(e => (e.Name, e.Handler, e.Differs)));
    }
}
