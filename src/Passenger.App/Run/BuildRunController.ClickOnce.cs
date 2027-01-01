using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>An older project published for ClickOnce to install: its certificate looked at before anything is built, its file's
/// password taken from the system's store of secrets or asked for, and given to what signs on a pipe of its own.</summary>
public sealed partial class BuildRunController
{
    private async Task<BuildOutcome> PublishClickOnceAsync(PublishRequest request, ClickOnceSigning signing, Working work, CancellationToken cancel)
    {
        (string? password, Words? refused) = OperatingSystem.IsWindows() ? await SignsAsync(request, signing, work) : (null, LaunchWords.ClickOnceOnWindows);
        if (refused is null && (session.IsEnded || IsBuilding))
        {
            refused = session.IsEnded ? Refusals.SolutionClosed : Refusals.Building;
        }
        if (refused is not null || work.IsStopped)
        {
            Words said = work.IsStopped ? BuildWords.Stopped("publish") : refused!;
            work.Tell(false, said);
            work.Dispose();
            return Said(new BuildOutcome(work.IsStopped ? BuildStatus.Stopped : BuildStatus.Refused, said));
        }
        if (password is null)
        {
            return await CountedAsync(request, await StartPublishAsync(request, work, cancel));
        }
        await using SigningPipe pipe = new(password);
        return await CountedAsync(request, await StartPublishAsync(request with { Environment = new Dictionary<string, string> { [SigningPipe.Variable] = pipe.Name } }, work, cancel));
    }

    /// <summary>A version that counts by itself, published, is one higher in its profile for the next publish, as Visual Studio has
    /// it: with the same again, nobody who installed it would get what is published then. One not kept is said.</summary>
    private async Task<BuildOutcome> CountedAsync(PublishRequest request, BuildOutcome ended)
    {
        if (ended.Succeeded && request.Counted is var (file, number) && parts.KeepCount is { } keep && await keep(file, number + 1) is { } unkept)
        {
            parts.Views.Build.Say(LaunchWords.ClickOnceCountNotKept(number: number + 1, why: unkept));
        }
        return ended;
    }

    /// <summary>The password of the certificate file, null where it needs none or a certificate in Windows signs; or why the
    /// publish has nothing to sign with.</summary>
    private async Task<(string? Password, Words? Refused)> SignsAsync(PublishRequest request, ClickOnceSigning signing, Working work)
    {
        if (signing is { KeyFile: null, Thumbprint: null })
        {
            return (null, LaunchWords.ClickOnceUnsigned(name: request.Called, publish: ActionTitles.Publish));
        }
        if (signing.KeyFile is not { } file)
        {
            return (null, null);
        }
        try
        {
            if (!await BackgroundWork.Run(() => File.Exists(file)))
            {
                return (null, signing.Thumbprint is null ? LaunchWords.ClickOnceKeyGone(name: request.Called, file: file, publish: ActionTitles.Publish) : null);
            }
            (string? password, Words? unasked, bool canceled) = await PasswordOfAsync(file, request.Called, publishes: true, work);
            return (password, canceled ? LaunchWords.SigningPasswordNotGiven(Path.GetFileName(file)) : unasked);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return (null, RefusedException.Of(unread));
        }
    }
}
