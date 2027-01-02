using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What is left of an element by what it lies in (<see cref="LookRoom"/>): cut off for good by what clips it, and only
/// out of view where something scrolls to it.</summary>
public sealed class LookRoomTests
{
    private static readonly LookBox Window = new(0, 0, 400, 300);

    [Fact]
    public void What_is_left_of_a_box_is_what_every_clip_around_it_leaves_but_a_scroller_can_show_the_rest() => Cases.Each(
    [
        ("inside its window", new LookBox(10, 10, 100, 30), Clips(Window), null, null),
        ("past its windows right", new LookBox(350, 10, 100, 30), Clips(Window), new LookBox(350, 10, 50, 30), new LookBox(350, 10, 50, 30)),
        ("a rounded pixel past it", new LookBox(300, 10, 100.6, 30), Clips(Window), null, new LookBox(300, 10, 100, 30)),
        ("past a panel that does not clip", new LookBox(80, 10, 100, 30), [new LookHolder(new LookBox(0, 0, 100, 50), Clips: false), new LookHolder(Window, Clips: true)], null, null),
        ("cut by a border and then by the window", new LookBox(380, 10, 100, 30), Clips(new LookBox(370, 0, 100, 50), Window), new LookBox(380, 10, 20, 30), new LookBox(380, 10, 20, 30)),
        ("below what its scroller shows", new LookBox(0, 280, 100, 30), Scrolls(new LookBox(0, 0, 400, 200)), null, new LookBox(0, 280, 100, 0)),
        ("wider than a scroller that goes down alone", new LookBox(0, 20, 500, 30), Scrolls(new LookBox(0, 0, 400, 200)), new LookBox(0, 20, 400, 30), new LookBox(0, 20, 400, 30)),
        ("wholly past its window", new LookBox(450, 10, 100, 30), Clips(Window), new LookBox(450, 10, 0, 30), new LookBox(450, 10, 0, 30)),
    ], row =>
    {
        (string where, LookBox box, IReadOnlyList<LookHolder> around, LookBox? seen, LookBox? inView) = row;
        (LookBox? Seen, LookBox? InView) left = LookRoom.Of(box, around);
        Assert.True(left == (seen, inView), $"Of a box {where}, {left.Seen} is seen for good and {left.InView} is in view, where {seen} and {inView} are");
    });

    private static LookHolder[] Clips(params IReadOnlyList<LookBox> boxes) => [.. boxes.Select(box => new LookHolder(box, Clips: true))];

    /// <summary>A scroll viewer that goes up and down, in the window.</summary>
    private static LookHolder[] Scrolls(LookBox viewer) => [new LookHolder(viewer, Clips: true, Along: true), new LookHolder(Window, Clips: true)];
}
