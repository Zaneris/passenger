using System.Diagnostics;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>An error the render loop says at every tick (<see cref="RepeatedErrors"/>, which Passenger's Avalonia log sink
/// takes its render errors through): written whole once, then counted, its count said once it stops coming or when
/// asked, and named, not written whole, when it comes back; another place's error written whole as it comes. Its moments
/// are made up, a tick apart, so no clock is read.</summary>
public class RepeatedErrorsTests
{
    private const string Said = "Avalonia Error [Visual] Exception in render loop: {Error}";
    private static readonly long Tick = Stopwatch.Frequency * 350 / 1000;

    [Fact]
    public void A_render_loop_error_said_at_every_tick_is_written_once_whole_then_counted() => Cases.All(
        ("The same error 500 times is one entry, then its count once asked", The_same_error_500_times_is_one_entry_then_its_count_once_asked),
        ("Its count is said once it stops coming, and coming back it is named, not written whole", Its_count_is_said_once_it_stops_coming_and_coming_back_it_is_named_not_written_whole),
        ("An error of another place is written whole as it comes", An_error_of_another_place_is_written_whole_as_it_comes));

    private static void The_same_error_500_times_is_one_entry_then_its_count_once_asked()
    {
        Exception lost = Thrown(() => throw new InvalidOperationException("eglCreateWindowSurface failed with error EGL_CONTEXT_LOST"));
        RepeatedErrors repeats = new(TimeSpan.FromSeconds(5));
        List<string> lines = [.. Enumerable.Range(0, 500).SelectMany(n => repeats.Heard(Said, lost, n * Tick))];
        lines.AddRange(repeats.Ended());

        Assert.True(lines.Count == 2 && lines[0] == $"{Said} {lost}" && lines[1].EndsWith($": 499 times more in {Over(499)}", StringComparison.Ordinal)
            && lines[1].Contains($"{typeof(InvalidOperationException).FullName} at {RepeatedErrors.PlaceOf(lost)}", StringComparison.Ordinal),
            $"500 of one render-loop error left the log {lines.Count} lines, where it should hold the error whole once and then its count, "
            + $"as a window whose GPU context is lost for good writes both exceptions' stacks at every tick:\n{string.Join('\n', lines.Take(4))}");
        Assert.True(repeats.Ended().Count == 0 && !repeats.Counting, "A count said once was said again");
    }

    private static void Its_count_is_said_once_it_stops_coming_and_coming_back_it_is_named_not_written_whole()
    {
        Exception lost = Thrown(() => throw new InvalidOperationException("EGL_CONTEXT_LOST"));
        RepeatedErrors repeats = new(TimeSpan.FromSeconds(5));
        List<string> lines = [.. Enumerable.Range(0, 10).SelectMany(n => repeats.Heard(Said, lost, n * Tick))];
        long last = 9 * Tick;
        IReadOnlyList<string> early = repeats.Quieted(last + Stopwatch.Frequency * 4);
        lines.AddRange(repeats.Quieted(last + Stopwatch.Frequency * 5));
        lines.AddRange(repeats.Heard(Said, lost, last + Stopwatch.Frequency * 60));

        Assert.True(early.Count == 0, $"A count was said 4 s after its error last came, under the quiet of 5 s: {string.Join('\n', early)}");
        Assert.True(lines.Count == 3 && lines[1].EndsWith($": 9 times more in {Over(9)}", StringComparison.Ordinal) && lines[2].EndsWith(", again", StringComparison.Ordinal)
            && !lines[2].Contains(lost.StackTrace!, StringComparison.Ordinal),
            $"An error that stopped coming was not counted once quiet, or coming back a minute later was written whole again:\n{string.Join('\n', lines)}");
    }

    private static void An_error_of_another_place_is_written_whole_as_it_comes()
    {
        Exception lost = Thrown(() => throw new InvalidOperationException("EGL_CONTEXT_LOST"));
        Exception current = Thrown(() => throw new InvalidOperationException("Unable to make the render interface current"));
        RepeatedErrors repeats = new(TimeSpan.FromSeconds(5));
        List<string> lines = [.. Enumerable.Range(0, 6).SelectMany(n => repeats.Heard(Said, n % 2 == 0 ? lost : current, n * Tick))];
        lines.AddRange(repeats.Ended());

        Assert.True(lines.Count == 4 && lines[0] == $"{Said} {lost}" && lines[1] == $"{Said} {current}"
            && lines.Skip(2).All(line => line.EndsWith($": 2 times more in {Over(4)}", StringComparison.Ordinal)),
            $"Two render-loop errors thrown from different places, each said three times, were not each written whole once and counted:\n{string.Join('\n', lines)}");
    }

    /// <summary>The while of so many ticks, as a count says it.</summary>
    private static string Over(int ticks) => Durations.Said(Stopwatch.GetElapsedTime(0, ticks * Tick));

    /// <summary>An exception thrown and caught, so its stack names the place it was thrown from, as a render loop's does.</summary>
    private static Exception Thrown(Action @throw)
    {
        try
        {
            @throw();
        }
        catch (InvalidOperationException error)
        {
            return error;
        }
        throw new InvalidOperationException("nothing was thrown");
    }
}
