using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>Whom one web view asks, one question after the other, on a thread that nobody waits for.</summary>
/// <param name="may">Whether a page may go there, whether that is in a window of its own, and whether in a frame.</param>
internal sealed class PageAsker(Func<Uri, bool, bool, bool> may)
{
    private Task last = Task.CompletedTask;

    public void Ask(Uri to, bool isNew, bool isFrame, Action<bool> answers) => Unawaited.Observe(last = AfterAsync(last, to, isNew, isFrame, answers));

    private async Task AfterAsync(Task before, Uri to, bool isNew, bool isFrame, Action<bool> answers)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.SuppressThrowing);
        bool does = false;
        try
        {
            does = may(to, isNew, isFrame);
        }
        finally
        {
            answers(does);
        }
    }
}
