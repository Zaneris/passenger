using System.ComponentModel;
using System.Diagnostics;
using Passenger.Core;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;
using Velopack.Logging;
using Velopack.Sources;

namespace Passenger.App.Updates;

/// <summary>Windows' update, through Velopack as the installer is: the full package the release's feed names for this
/// install's channel (<c>releases.win-x64.json</c> or <c>-arm64</c>), downloaded into <c>packages\</c> and checked
/// against its size and SHA-256. As Passenger ends, Velopack's Update.exe replaces the install, tried again while it is
/// refused (<see cref="UpdateHandOff"/>), and, for Restart to Update, starts the new version; it outlives Passenger. What it said of an
/// update it did not apply is read from Velopack's log (<paramref name="log"/>, by default where Update.exe writes it on
/// Windows: <c>%LocalAppData%\velopack\velopack_PassengerIDE.log</c>).</summary>
public sealed class VelopackUpdater(IVelopackLocator locator, string? log = null) : Updater
{
    /// <summary>The most of Velopack's log's end read for why an update was not applied: a few applies' lines.</summary>
    private const int LogRead = 1 << 20;

    private UpdateManager? manager;
    private VelopackAsset? package;

    public override string Installed => locator.RootAppDir ?? AppContext.BaseDirectory;

    public override Words? WhyNotInstalled(string version)
    {
        if (locator.AppId is not { } app)
        {
            return null;
        }
        string path = log ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "velopack", $"velopack_{app}.log");
        string text;
        try
        {
            // Velopack's writers may hold it open still.
            using FileStream read = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            read.Seek(Math.Max(0, read.Length - LogRead), SeekOrigin.Begin);
            using StreamReader reader = new(read);
            text = reader.ReadToEnd();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Updates: Velopack's log {path} could not be read: {unread.Message}");
            return null;
        }
        return VelopackLog.WhyNotApplied(text.Split('\n', StringSplitOptions.TrimEntries), app, version) is { } said
            ? UpdatesWords.UpdateExeFailed(Words.Verbatim(said)) : null;
    }

    protected override async Task<UpdateOutcome> PrepareAsync(LatestRelease release, Action<int> progress, CancellationToken cancel)
    {
        manager = null;
        package = null;
        // tools/package-win.sh packs each system as a channel of its own, named by its runtime.
        string feed = $"releases.{locator.Channel ?? "win"}.json";
        if (release.File(feed) is null)
        {
            return new UpdateOutcome.Unavailable($"Passenger {release.Version} is only announced: its release carries no {feed}");
        }
        UpdateManager updates = new(new ReleaseSource(release, feed, cancel), new UpdateOptions(), locator);
        UpdateInfo? found = await updates.CheckForUpdatesAsync().ConfigureAwait(false);
        if (found is null)
        {
            return new UpdateOutcome.Unavailable($"Passenger {release.Version} is only announced: its {feed} offers nothing newer than {locator.CurrentlyInstalledVersion}");
        }
        VelopackAsset target = found.TargetFullRelease;
        if (target.Version.ToString() != release.Version)
        {
            throw new UpdateRefusedException(UpdatesWords.FeedOffersOther(Words.Verbatim(feed), Words.Verbatim(target.Version.ToString()), Words.Verbatim(release.Version)));
        }
        // Velopack takes a package already there as downloaded; one left from before is checked again instead.
        string local = Path.Combine(locator.PackagesDir!, target.FileName);
        if (File.Exists(local) && !string.Equals(await Releases.Sha256Async(local, cancel).ConfigureAwait(false), target.SHA256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(local);
        }
        try
        {
            await updates.DownloadUpdatesAsync(found, progress, cancel).ConfigureAwait(false);
        }
        catch (ChecksumFailedException failed)
        {
            string why = failed.Message.EndsWith($" ({failed.FilePath})", StringComparison.Ordinal) ? failed.Message[..^(failed.FilePath.Length + 3)] : failed.Message;
            throw new UpdateRefusedException(UpdatesWords.FeedNoMatch(Words.Verbatim(target.FileName), Words.Verbatim(feed)), why);
        }
        manager = updates;
        package = target;
        return new UpdateOutcome.Ready($"Passenger {release.Version} downloaded to {local}: its size and SHA-256 are {feed}'s {target.SHA256}");
    }

    protected override void InstallReady(bool restart)
    {
        if (manager is null || package is null || Ready is not { } version)
        {
            return;
        }
        IReadOnlyList<OtherCopy> others = Others();
        // None runs from a locator with no content folder (RunningHere).
        if (HeldBack(others, version, locator.AppContentDir ?? Installed))
        {
            StartAgain(restart);
            IdeErrors.Flush();
            return;
        }
        // Update.exe would find their files in use.
        EndRelays(others, version);
        try
        {
            if (locator.UpdateExePath is not { } update || !File.Exists(update))
            {
                throw new HelperMissingException(UpdatesWords.UpdateExeMissing, locator.UpdateExePath ?? "Update.exe");
            }
            // Velopack's own words for it: quiet when only closing, its progress shown while a person waits for the restart.
            List<string> apply = restart ? [] : ["--silent"];
            apply.AddRange(["apply", "--package", Path.Combine(locator.PackagesDir!, package.FileName),
                "--waitPid", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--norestart", "--rootDir", locator.RootAppDir!, "--packageDir", locator.PackagesDir!]);
            UpdateHandOff.Start(update, apply, restart);
            IdeErrors.Write($"Updates: Update.exe installs Passenger {version} in {Installed} once Passenger has ended, up to {Numbers.Said(UpdateHandOff.Tries)} times while refused{(restart ? ", and starts it" : string.Empty)}");
        }
        catch (Exception error) when (error is IOException or Win32Exception or InvalidOperationException)
        {
            Words why = UpdatesWords.UpdateExeNotStarted(RefusedException.Of(error));
            LeftAsItWas(why);
            IdeErrors.Write($"Updates: Passenger {version} was not installed: {why.English}");
            StartAgain(restart);
        }
        IdeErrors.Flush();
    }

    /// <summary>For Restart to Update where Update.exe was handed no update to apply: this version started again through
    /// Update.exe's start, as the hand-off's own restart starts it, why it did not install kept already; a failure logged.</summary>
    private void StartAgain(bool restart)
    {
        if (!restart)
        {
            return;
        }
        try
        {
            if (locator.UpdateExePath is not { } update || !File.Exists(update))
            {
                throw new HelperMissingException(UpdatesWords.UpdateExeMissing, locator.UpdateExePath ?? "Update.exe");
            }
            ChildProcesses.StartApart(ChildProcesses.Command(update, ["start"], Path.GetDirectoryName(update)));
        }
        catch (Exception error) when (error is IOException or Win32Exception or InvalidOperationException)
        {
            IdeErrors.Write($"Updates: Passenger could not be started again: {error.Message}");
        }
    }

    public override Task DiscardAsync()
    {
        Ready = null;
        manager = null;
        package = null;
        if (locator.PackagesDir is not { } packages || !Directory.Exists(packages))
        {
            return Task.CompletedTask;
        }
        // The package the installed version came with stays, as Velopack keeps it.
        foreach (VelopackAsset newer in locator.GetLocalPackages().Where(p => p.Version > locator.CurrentlyInstalledVersion))
        {
            Delete(Path.Combine(packages, newer.FileName));
        }
        foreach (string partial in Directory.EnumerateFiles(packages, "*.partial"))
        {
            Delete(partial);
        }
        return Task.CompletedTask;
    }

    protected override IReadOnlyList<int> RunningHere()
    {
        if (!OperatingSystem.IsWindows() || locator.AppContentDir is not { } content)
        {
            return [];
        }
        return OthersRunning(path => PathNames.IsUnder(path, content));
    }

    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Updates: {path} could not be removed: {error.Message}");
        }
    }

    /// <summary>The release the check found, as Velopack's source of updates: its feed for this channel and the full
    /// packages that feed names, each downloaded from the release by its name over HTTPS, with nothing in the request
    /// but Passenger's name and version. A feed that gives a package no SHA-256 is refused, so Velopack never settles
    /// for its SHA-1.</summary>
    private sealed class ReleaseSource(LatestRelease release, string feed, CancellationToken cancel) : IUpdateSource
    {
        public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel, Guid? stagingId = null, VelopackAsset? latestLocalRelease = null)
        {
            string json = await Releases.ReadTextAsync(release.File(feed)!, cancel).ConfigureAwait(false);
            VelopackAssetFeed parsed;
            try
            {
                parsed = VelopackAssetFeed.FromJson(json);
            }
            catch (System.Text.Json.JsonException error)
            {
                throw new UpdateRefusedException(UpdatesWords.NotUpdateFeed(Words.Verbatim(feed)), error.Message);
            }
            // Full packages alone: a package Velopack patches together from deltas is not checked against a SHA-256 of its own.
            VelopackAsset[] full = [.. parsed.Assets.Where(a => a.Type == VelopackAssetType.Full)];
            if (full.FirstOrDefault(a => string.IsNullOrWhiteSpace(a.SHA256)) is { } unhashed)
            {
                throw new UpdateRefusedException(UpdatesWords.FeedNoSum(Words.Verbatim(feed), Words.Verbatim(unhashed.FileName)));
            }
            return parsed with { Assets = full };
        }

        public Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile, Action<int> progress, CancellationToken cancelToken = default)
        {
            ReleaseFile file = release.File(releaseEntry.FileName)
                ?? throw new UpdateRefusedException(UpdatesWords.FeedNamesMissing(Words.Verbatim(feed), Words.Verbatim(releaseEntry.FileName)));
            return Releases.DownloadAsync(file, localFile, progress, cancelToken);
        }
    }
}
