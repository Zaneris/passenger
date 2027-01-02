using Passenger.Core;

namespace Passenger.UnitTests.Xaml;

/// <summary>The choices a preview's parts are put to, whatever framework drew them: tabs by their place, one inside another's,
/// tabs with no place by their holder's, and an expander.</summary>
public class PreviewSwitchesTests
{
    /// <summary>A holder of tabs drawn: its place, its tabs' places, the one shown and what each holds; one tab of its own place
    /// alone stands for an expander, shown or not.</summary>
    private sealed class Drawn(PreviewPlace? place, bool opens, params (PreviewPlace? Place, Drawn? Holds)[] tabs)
    {
        public int Shown { get; private set; } = opens ? -1 : 0;

        public bool Fails { get; init; }

        public IEnumerable<PreviewSwitch> Parts()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                yield return new PreviewSwitch(this, i, tabs[i].Place, place, Shown == i, opens, shown =>
                {
                    if (Fails)
                    {
                        throw new InvalidOperationException("Not today");
                    }
                    Shown = shown ? index : -1;
                });
            }
            foreach (PreviewSwitch inner in Shown >= 0 && tabs[Shown].Holds is { } held ? held.Parts() : [])
            {
                yield return inner;
            }
        }
    }

    private static PreviewPlace At(int line) => new(line, 4, 5);

    private static readonly PreviewPoint Press = new(3, 4);

    private static PreviewShown Put(Drawn page, IReadOnlyList<PreviewChoice> choices, Func<PreviewSwitch?>? pressed = null, List<Exception>? failures = null) =>
        PreviewSwitches.Put(choices, () => [.. page.Parts()], () => { }, pressed is null ? null : Press, _ => pressed!(), error => (failures ?? throw error).Add(error));

    [Fact]
    public void Parts_are_shown_as_chosen_and_pressed_and_said_with_those_hidden() => Cases.All(
        ("a tab inside another shows with the one that holds it", () =>
        {
            Drawn inner = new(At(4), false, (At(5), null), (At(6), null));
            Drawn page = new(At(1), false, (At(2), null), (At(3), inner));
            PreviewShown shown = Put(page, [new(At(3)), new(At(6))]);
            Assert.Equal((1, 1), (page.Shown, inner.Shown));
            Assert.Equal([new(At(3)), new(At(6))], shown.Chosen);
            Assert.Equal([At(2), At(5)], shown.Hidden);
            Assert.True(shown.Changed && shown.Any, "A page whose tabs were switched is said to be as it was");
        }),
        ("a tab no longer there is let go of, and the last chosen of one holder stands", () =>
        {
            Drawn page = new(At(1), false, (At(2), null), (At(3), null));
            Assert.Equal([new(At(2))], Put(page, [new(At(9)), new(At(3)), new(At(2))]).Chosen);
            Assert.Equal(0, page.Shown);
        }),
        ("a tab with no place, or the place of all a template makes, is chosen by its holder's and its index", () =>
        {
            foreach (PreviewPlace? place in (PreviewPlace?[])[null, At(7)])
            {
                Drawn page = new(At(1), false, (place, null), (place, null));
                PreviewShown shown = Put(page, [], () => page.Parts().Last());
                Assert.Equal([new(At(1), 1)], shown.Chosen);
                Assert.Empty(shown.Hidden);
                Drawn again = new(At(1), false, (place, null), (place, null));
                Put(again, shown.Chosen);
                Assert.Equal(1, again.Shown);
            }
        }),
        ("a press opens an expander and closes it again, which the next drawing keeps", () =>
        {
            Drawn page = new(null, true, (At(2), null));
            Assert.Equal([new(At(2))], Put(page, [], () => page.Parts().First()).Chosen);
            PreviewShown closed = Put(page, [], () => page.Parts().First());
            Assert.Equal((-1, At(2), Press), (page.Shown, closed.Pressed, closed.Taken));
            Assert.Equal([new(At(2), PreviewChoice.Closed)], closed.Chosen);
        }),
        ("a part that fails to show is told and left as it was", () =>
        {
            List<Exception> failures = [];
            Drawn page = new(At(1), false, (At(2), null), (At(3), null)) { Fails = true };
            Assert.Empty(Put(page, [new(At(3))], failures: failures).Chosen);
            Assert.Single(failures);
            Assert.Equal(0, page.Shown);
        }));
}
