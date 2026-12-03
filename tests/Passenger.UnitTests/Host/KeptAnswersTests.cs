using Passenger.Core;
using Passenger.Host;

namespace Passenger.UnitTests.Host;

/// <summary>The project host's kept answers (<see cref="KeptAnswers{T}"/>), as one window's Inspect meets another's: a kept
/// answer's check holds up no ask of another key, two asks of one key that both missed leave it kept once, the later
/// answer in force, and an answer whose check fails is made again. The tests wait for each other with no limit of their
/// own, so one that never comes holds the test, which the run's own limit on a test names.</summary>
public sealed class KeptAnswersTests
{
    [Fact]
    public Task A_kept_answers_check_holds_up_no_other_key_and_a_key_is_kept_once() => Cases.AllAsync(
        ("A kept answers check holds up no ask of another key", A_kept_answers_check_holds_up_no_ask_of_another_key),
        ("Two asks of one key that both missed keep it once, the later answer in force", Two_asks_of_one_key_that_both_missed_keep_it_once_the_later_answer_in_force),
        ("An answer whose check fails is made again and the least lately given goes past the most", An_answer_whose_check_fails_is_made_again_and_the_least_lately_given_goes_past_the_most));

    private static async Task A_kept_answers_check_holds_up_no_ask_of_another_key()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Answer app = new("Passenger.App.csproj");
        Answer core = new("Passenger.Core.csproj");
        using ManualResetEventSlim checkingApp = new();
        using ManualResetEventSlim letAppGo = new();
        KeptAnswers<Answer> kept = new(16, answer =>
        {
            if (ReferenceEquals(answer, app))
            {
                checkingApp.Set();
                letAppGo.Wait(token);
            }
            return true;
        });
        kept.Take("app", () => app);
        kept.Take("core", () => core);

        Task<Answer> appAsked = BackgroundWork.UnheldThread(() => kept.Take("app", () => new Answer("evaluated again")));
        checkingApp.Wait(token);
        // Waits for good where the ask of core waits for the check of app's stamps, which waits for this ask.
        Answer coreGiven = kept.Take("core", () => new Answer("evaluated again"));
        letAppGo.Set();

        Assert.True(ReferenceEquals(coreGiven, core) && ReferenceEquals(await appAsked.WaitAsync(token), app),
            $"Core's kept answer was given as {coreGiven.Name}, so one window's Inspect was evaluated again, or waited, while another project's stamps were checked");
    }

    private static async Task Two_asks_of_one_key_that_both_missed_keep_it_once_the_later_answer_in_force()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        using ManualResetEventSlim firstMissed = new();
        using ManualResetEventSlim letFirstAnswer = new();
        KeptAnswers<Answer> kept = new(16, _ => true);

        Task<Answer> first = BackgroundWork.UnheldThread(() => kept.Take("app", () =>
        {
            firstMissed.Set();
            letFirstAnswer.Wait(token);
            return new Answer("first");
        }));
        firstMissed.Wait(token);
        Answer second = kept.Take("app", () => new Answer("second"));
        letFirstAnswer.Set();
        Answer firstGiven = await first.WaitAsync(token);
        Answer again = kept.Take("app", () => new Answer("third"));

        Assert.True(second.Name == "second" && firstGiven.Name == "first" && kept.Count == 1 && ReferenceEquals(again, firstGiven),
            $"After two asks of one project that both missed, {kept.Count} answers are kept and the next ask was given {again.Name}, "
            + "so the cache keeps one project twice, one of them an answer older than the latest");
    }

    private static Task An_answer_whose_check_fails_is_made_again_and_the_least_lately_given_goes_past_the_most()
    {
        HashSet<string> changed = [];
        KeptAnswers<Answer> kept = new(2, answer => !changed.Contains(answer.Name));
        Answer app = kept.Take("app", () => new Answer("app"));
        kept.Take("core", () => new Answer("core"));
        Assert.True(ReferenceEquals(kept.Take("app", () => new Answer("app again")), app), "An answer whose files are as they were was evaluated again");
        kept.Take("host", () => new Answer("host"));
        changed.Add("app");

        Answer appAgain = kept.Take("app", () => new Answer("app again"));
        Answer core = kept.Take("core", () => new Answer("core again"));

        Assert.True(core.Name == "core again" && appAgain.Name == "app again" && kept.Count == 2,
            $"Core, let go as the least lately given of three past two, was given as {core.Name}, and app, whose files changed, as {appAgain.Name}, "
            + $"with {kept.Count} kept, so a stale answer is given or the cache grows past its most");
        return Task.CompletedTask;
    }

    private sealed record Answer(string Name);
}
