using Passenger.App.Containers;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>What signs: the passwords of the certificates' files (.pfx) that sign a publish by ClickOnce or give a build's assemblies
/// their strong names, asked of the person once, and those files' keys for the build under way (<see cref="StrongNameKeys"/>).</summary>
public sealed partial class BuildRunController
{
    /// <summary>The passwords that opened certificates' files since the folder was opened, in memory alone.</summary>
    private readonly Dictionary<string, string> passwords = new(PathNames.Comparer);

    /// <summary>The keys the build under way signs with; null where nothing it builds needs any.</summary>
    private StrongNameKeys? signingKeys;

    /// <summary>The last build's keys being deleted, which the next one's wait for.</summary>
    private Task keysGoing = Task.CompletedTask;

    /// <summary>The password that opens a certificate's file, null where it needs none: the one given before, else the one kept in the
    /// system's store of secrets, else the person's answer. Why nobody was asked, else whether the person canceled; an
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> for a file that doesn't read.</summary>
    private async Task<(string? Password, Words? Unasked, bool Canceled)> PasswordOfAsync(string file, string name, bool publishes, Working? work)
    {
        string? given = passwords.GetValueOrDefault(file);
        (bool opens, string? known) = await BackgroundWork.Run(() =>
        {
            if (CertificateFile.Opens(file, null))
            {
                return (true, null);
            }
            if (given is not null && CertificateFile.Opens(file, given))
            {
                return (true, given);
            }
            return SystemCredentials.Read(ClickOnceSigning.CredentialService, file) is { } kept && CertificateFile.Opens(file, kept) ? (true, kept) : (false, (string?)null);
        });
        if (known is not null)
        {
            ContainerSecrets.Mark(known);
            passwords[file] = known;
        }
        if (opens)
        {
            return (known, null, false);
        }
        // A build the person didn't ask for asks them nothing.
        if (keptBehind || parts.AskSigningPassword is not { } ask)
        {
            return (null, Refusals.SigningPasswordByThePerson, false);
        }
        work?.Say(LaunchWords.AskingSigningPassword(Path.GetFileName(file)));
        // A question that waits for the person is no work of the build's: a picture of it, or a test, is taken as it stands.
        counted?.TrySetResult();
        SigningPassword? answered;
        Words? unasked;
        try
        {
            (answered, unasked) = await ask(file, name, publishes, work?.Stopping ?? CancellationToken.None);
        }
        finally
        {
            if (building is not null)
            {
                Count();
            }
        }
        if (answered is null)
        {
            return (null, unasked, unasked is null);
        }
        passwords[file] = answered.Password;
        if (answered.Keeps)
        {
            await BackgroundWork.Run(() => SystemCredentials.Store(ClickOnceSigning.CredentialService, file, answered.Password));
        }
        return (answered.Password, null, false);
    }

    /// <summary>Has the build under way hold what waits for the work to end, from now on.</summary>
    private void Count()
    {
        counted = new TaskCompletionSource();
        BackgroundWork.Track(counted.Task);
    }

    /// <summary>Has the keys of the build under way ready, for the projects asked for (the whole for none) and those they reference.
    /// Why it doesn't start, where the person canceled the question or the keys can't be written; a file nobody could be asked for,
    /// or that isn't there, is left to the build, which says so of the project it signs.</summary>
    private async Task<Words?> UnsignedAsync(IReadOnlyList<string>? asked, Working? work)
    {
        ProjectModel[] chosen = asked is null ? [] : [.. session.Projects.Where(p => asked.Contains(p.Path, PathNames.Comparer))];
        (string File, string Name)[] files = [.. (chosen.Length < (asked?.Count ?? 1) ? session.Projects : chosen.SelectMany(p => p.WithReferenced(session.Projects)))
            .Where(p => string.Equals(p.Property(MSBuildNames.SignAssembly), "true", StringComparison.OrdinalIgnoreCase))
            .Select(p => (File: p.Property(MSBuildNames.AssemblyOriginatorKeyFile), Project: p)).Where(p => p.File?.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase) == true)
            .Select(p => (PublishProfiles.Full(p.Project.Path, p.File!), p.Project.Name)).DistinctBy(p => p.Item1, PathNames.Comparer)];
        if (files.Length == 0 || buildKind == BuildKind.Clean)
        {
            return null;
        }
        List<(string File, string? Password)> opened = [];
        foreach ((string file, string name) in files)
        {
            try
            {
                (string? password, Words? unasked, bool canceled) = await PasswordOfAsync(file, name, publishes: false, work);
                if (canceled)
                {
                    return LaunchWords.BuildPasswordNotGiven(Path.GetFileName(file));
                }
                if (unasked is null)
                {
                    opened.Add((file, password));
                }
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                IdeErrors.Write($"The certificate's file {file} was not read: {unread.Message}");
            }
        }
        string state = parts.StateFolder(), folder = session.Folder!;
        await keysGoing.Ended();
        try
        {
            signingKeys = opened.Count == 0 ? null : await BackgroundWork.Run(() => StrongNameKeys.Write(state, folder, opened));
            return null;
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            return RefusedException.Of(unwritten);
        }
    }

    /// <summary>What a build's program is started with beside its own: where its keys are listed.</summary>
    private IReadOnlyDictionary<string, string>? Signing(IReadOnlyDictionary<string, string>? environment) =>
        signingKeys is { } keys ? new Dictionary<string, string>(environment ?? new Dictionary<string, string>()) { [StrongNameKeys.Variable] = keys.List } : environment;

    /// <summary>The build ended: its keys go.</summary>
    private void LetKeysGo()
    {
        if (signingKeys is { } keys)
        {
            signingKeys = null;
            keysGoing = BackgroundWork.Run(keys.Dispose);
            IdeErrors.Observe(keysGoing);
        }
    }
}
