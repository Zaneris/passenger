using Passenger.App.Containers;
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
            return await StartPublishAsync(request, work, cancel);
        }
        await using SigningPipe pipe = new(password);
        return await StartPublishAsync(request with { Environment = new Dictionary<string, string> { [SigningPipe.Variable] = pipe.Name } }, work, cancel);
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
        string? kept = null;
        try
        {
            (bool there, bool opens) = await BackgroundWork.Run(() =>
            {
                if (!File.Exists(file))
                {
                    return (false, false);
                }
                if (ClickOnceSigning.Opens(file, null))
                {
                    return (true, true);
                }
                kept = SystemCredentials.Read(ClickOnceSigning.CredentialService, file);
                return (true, kept is not null && ClickOnceSigning.Opens(file, kept));
            });
            if (!there)
            {
                return (null, signing.Thumbprint is null ? LaunchWords.ClickOnceKeyGone(name: request.Called, file: file, publish: ActionTitles.Publish) : null);
            }
            if (opens)
            {
                ContainerSecrets.Mark(kept ?? string.Empty);
                return (kept, null);
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return (null, RefusedException.Of(unread));
        }
        work.Say(LaunchWords.AskingSigningPassword(Path.GetFileName(file)));
        if (parts.AskSigningPassword is not { } ask)
        {
            return (null, Refusals.SigningPasswordByThePerson);
        }
        (SigningPassword? given, Words? unasked) = await ask(file, request.Called, work.Stopping);
        if (given is null)
        {
            return (null, unasked ?? LaunchWords.SigningPasswordNotGiven(Path.GetFileName(file)));
        }
        if (given.Keeps)
        {
            await BackgroundWork.Run(() => SystemCredentials.Store(ClickOnceSigning.CredentialService, file, given.Password));
        }
        return (given.Password, null);
    }
}
