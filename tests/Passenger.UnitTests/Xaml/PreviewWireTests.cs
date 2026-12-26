using System.Globalization;
using System.Text.Json;
using Passenger.Core;
using Passenger.Inspector;

namespace Passenger.UnitTests.Xaml;

/// <summary>What every previewer shares of its wire: the newest request read is the one drawn, those it replaced never,
/// and a design larger than a frame is drawn at is said, never cut.</summary>
public class PreviewWireTests
{
    [Fact]
    public void Of_requests_read_while_one_is_drawn_only_the_newest_waits_and_a_design_past_the_largest_frame_is_too_large() => Cases.All(
        ("of requests read while one is drawn only the newest waits and the end says none", Of_requests_read_while_one_is_drawn_only_the_newest_waits_and_the_end_says_none),
        ("the properties told after a frame are read with where each comes from", The_properties_told_after_a_frame_are_read_with_where_each_comes_from),
        ("a design larger than the largest frame is said too large", () => Cases.Each<(double, double, double, bool)>(
        [
            (2049, 100, 4, true),
        ], row => A_design_larger_than_the_largest_frame_is_said_too_large(row.Item1, row.Item2, row.Item3, row.Item4))));

    private void Of_requests_read_while_one_is_drawn_only_the_newest_waits_and_the_end_says_none()
    {
        PreviewRequests<Asked> requests = new();
        int arrived = 0;
        requests.Read(new StringReader("""
            {"sequence":1,"path":"/App/Page.xaml","xaml":"<Grid />"}
            not a request

            {"sequence":2,"path":"/App/Page.xaml","xaml":"<Grid Width=\"2\" />","scale":2}
            {"sequence":3,"path":"/App/Page.xaml","xaml":"<Grid Width=\"3\" />","scale":2}

            """), () => arrived++);

        Assert.Equal(3, arrived);
        Assert.True(requests.Waiting, "The newest request read is not waiting to be drawn");
        Asked? next = requests.Next();
        Assert.Equal((3, "<Grid Width=\"3\" />", 2.0), (next?.Sequence, next?.Xaml, next?.Scale));
        Assert.Null(requests.Take());
        Assert.True(requests.Next() is null, "A drawing waiting on requests that have ended waits on");
    }

    private void The_properties_told_after_a_frame_are_read_with_where_each_comes_from()
    {
        PropertyValue[] told =
        [
            new("Foreground", "Control", false, "Brush", "#FF000000", InspectorSays.Source(ValueSources.Theme), InspectorSays.DefaultStyleOf("Button"), null),
            new("Width", "FrameworkElement", false, "Double", "NaN", InspectorSays.Source(ValueSources.Default), null, null),
        ];
        StringWriter protocol = new();
        PreviewWire.Answer(protocol, new PreviewReply { Kind = PreviewKinds.Values, Sequence = 4, Asked = new PreviewPlace(3, 5, 12), Values = JsonSerializer.SerializeToElement(told, PeerJson.Options) });

        PreviewReply? read = JsonSerializer.Deserialize(protocol.ToString(), PreviewWire.Reply);

        Assert.Equal((PreviewKinds.Values, 4, new PreviewPlace(3, 5, 12)), (read?.Kind, read?.Sequence, read?.Asked));
        Assert.Equal(told, read?.Values?.Deserialize<PropertyValue[]>(PeerJson.Options));
    }

    private void A_design_larger_than_the_largest_frame_is_said_too_large(double width, double height, double scale, bool large)
    {
        string? said = PreviewWire.TooLarge(width, height, scale);

        Assert.True((said is not null) == large, $"A {width} × {height} design at {scale}× was {(said is null ? "drawn" : said)}");
        Assert.True(said is null || said.Contains(string.Create(CultureInfo.InvariantCulture, $"{width:0} × {height:0}"), StringComparison.Ordinal), $"The design's size is missing from {said}");
    }

    private sealed record Asked : PreviewRequest;
}
