using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Containers;

/// <summary>An image's Details tab: the engine's word of it and its known vulnerabilities through the person's own Docker
/// Scout (<see cref="DockerScout"/>), asked only by the person's Check with Docker Scout, which says first what Scout
/// sends: their counts by severity, then each CVE with the package that brings it and the version that fixes it. What Scout
/// said of an image is kept for it while the window is open.</summary>
public sealed class ImageDetailsPane : DetailsTables
{
    private readonly Func<ContainerEngine> engine;
    private readonly Dictionary<string, ScoutReport> reports = new(StringComparer.Ordinal);
    private EngineObject? image;
    private string? checking;

    public ImageDetailsPane(Func<ContainerEngine> engine) => this.engine = engine;

    /// <summary>What Scout said of the image shown, once asked; null before.</summary>
    public ScoutReport? Report => image is { } shown ? reports.GetValueOrDefault(shown.Name) : null;

    /// <summary>Whether Scout is checking the image shown.</summary>
    public bool IsChecking => image is { } shown && checking == shown.Name;

    /// <summary>Shows an image, or nothing.</summary>
    public void Show(EngineObject? shown)
    {
        UiThread.Check();
        if (shown?.Id == image?.Id && shown?.Name == image?.Name)
        {
            return;
        }
        image = shown;
        Fill();
    }

    /// <summary>Check with Docker Scout: the image shown asked of Scout, its report kept and shown once it lands.</summary>
    public async Task CheckAsync()
    {
        UiThread.Check();
        if (image is not { } asked || checking is not null)
        {
            return;
        }
        checking = asked.Name;
        Fill();
        ContainerEngine with = engine();
        try
        {
            reports[asked.Name] = await BackgroundWork.Run(() => DockerScout.CheckAsync(with, asked.Name, CancellationToken.None));
        }
        finally
        {
            checking = null;
        }
        Fill();
    }

    private void Fill()
    {
        if (image is not { } shown)
        {
            Say(null);
            return;
        }
        Show(() =>
        {
            List<(Words, Avalonia.Controls.Control)> about = [(ContainerWords.DetailsName, Words(shown.Name)), (ContainerWords.DetailsId, Words(shown.Id, code: true))];
            if (shown.Bytes is not null || shown.Detail.Length > 0)
            {
                about.Add((ContainerWords.DetailsSize, Words(shown.SizeShown)));
            }
            if (shown.Created is { } created)
            {
                about.Add((ContainerWords.DetailsCreated, Words(ContainerDetailsPane.When(created))));
            }
            Section(ContainerWords.DetailsImage, about);
            Words none = Core.Words.Verbatim(string.Empty);
            if (engine().Known is { IsWslc: true })
            {
                Section(ContainerWords.DetailsVulnerabilities, [(ContainerWords.ScoutName, Words(Refusals.WslcNoScout))]);
            }
            else if (checking == shown.Name)
            {
                Section(ContainerWords.DetailsVulnerabilities, [(ContainerWords.ScoutName, Words(ContainerWords.ScoutCheckingImage(shown.Name)))]);
            }
            else if (reports.GetValueOrDefault(shown.Name) is not { } report)
            {
                Section(ContainerWords.DetailsVulnerabilities, [(ContainerWords.ScoutName, Words(DockerScout.Sends)),
                    (none, Link(ContainerWords.CheckWithScout, ContainerWords.ScoutAsk(shown.Name), () => IdeErrors.Observe(CheckAsync()), "imageScout"))]);
            }
            else if (report.Problem is { } problem)
            {
                Section(ContainerWords.DetailsVulnerabilities, [(ContainerWords.ScoutName, Words(problem, brush: TokenKeys.Error)),
                    (none, Link(ContainerWords.CheckAgain, ContainerWords.ScoutAskAgain(shown.Name), () => IdeErrors.Observe(Again()), "imageScout"))]);
            }
            else
            {
                List<(Words, Avalonia.Controls.Control)> rows = [(ContainerWords.DetailsFound, Words(report.Counts, brush: report.Grave ? TokenKeys.Error : null))];
                if (report.Recommended is { } tag)
                {
                    rows.Add((ContainerWords.DetailsBaseImage, Words(ContainerWords.ScoutRecommendsTag(tag))));
                }
                rows.AddRange(report.Cves.Select(cve => (Core.Words.Verbatim(cve.Id), (Avalonia.Controls.Control)Words(Cve(cve),
                    brush: cve.Severity is "critical" or "high" ? TokenKeys.Error : null))));
                rows.Add((none, Link(ContainerWords.CheckAgain, ContainerWords.ScoutAskAgain(shown.Name), () => IdeErrors.Observe(Again()), "imageScout")));
                Section(ContainerWords.DetailsVulnerabilities, rows);
            }
        });

        Task Again()
        {
            reports.Remove(shown.Name);
            return CheckAsync();
        }
    }

    /// <summary>A vulnerability as Scout says it: its severity, the package at its version, and the version that fixes it.</summary>
    private static Words Cve(ScoutCve cve)
    {
        string package = cve.Version is { } at ? $"{cve.Package} {at}" : cve.Package;
        return cve.FixedIn is { } fixedIn ? ContainerWords.CveFixed(cve.Severity, package, fixedIn) : ContainerWords.CveUnfixed(cve.Severity, package);
    }
}
