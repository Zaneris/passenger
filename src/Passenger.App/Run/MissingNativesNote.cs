using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>Under Publish's choices, the packages of the project with no native library for a system chosen: each said as
/// Problems says it, with a button moving it to the version that has one once the feeds have named it. It takes no room
/// while there is none, and nothing waits for it.</summary>
public sealed class MissingNativesNote : StackPanel
{
    private readonly ProjectModel project;
    private readonly FolderPackages packages;
    private IReadOnlyList<ProjectMissingNative> missing = [];
    private (string Runtimes, string? Framework)? asked;
    private int generation;

    public MissingNativesNote(ProjectModel project, FolderPackages packages)
    {
        this.project = project;
        this.packages = packages;
        Spacing = Gaps.Small;
        IsVisible = false;
    }

    /// <summary>A package is being moved, or no longer is, however that ended: with how it went, null where it met an error.</summary>
    public event EventHandler<(bool UnderWay, PackageOutcome? Ended)>? Moving;

    /// <summary>The packages said now.</summary>
    public IReadOnlyList<ProjectMissingNative> Missing => missing;

    /// <summary>Says what is missing for these runtime identifiers, in one target framework where the publish names one.</summary>
    public void Follow(IReadOnlyList<string> runtimes, string? framework)
    {
        (string, string?) now = (string.Join(';', runtimes), framework);
        if (asked != now)
        {
            asked = now;
            IdeErrors.Observe(LookAsync(runtimes, framework));
        }
    }

    private async Task LookAsync(IReadOnlyList<string> runtimes, string? framework)
    {
        int mine = ++generation;
        IReadOnlyList<ProjectMissingNative> found = runtimes.Count == 0 ? [] : await BackgroundWork.Run(() => (ProjectMissingNative[])[.. runtimes
            .SelectMany(runtime => packages.MissingNatives(project, runtime, f => framework is null || f.Equals(framework, StringComparison.OrdinalIgnoreCase)))]);
        if (mine != generation)
        {
            return;
        }
        missing = found;
        Show();
        foreach (ProjectMissingNative one in found)
        {
            await packages.NativeVersionAsync(one);
        }
        if (mine == generation && found.Count > 0)
        {
            Show();
        }
    }

    private void Show()
    {
        Children.Clear();
        foreach (ProjectMissingNative one in missing)
        {
            NativeVersion? newer = packages.KnownNativeVersion(one);
            Children.Add(new WrappingWords { Classes = { StyleClasses.Warning }, [ShownWords.TextProperty] = one.Said(newer) });
            if (newer is not null)
            {
                Button move = new()
                {
                    [ShownWords.ContentProperty] = PackagesWords.MoveToNative(Words.Verbatim(one.Id), Words.Verbatim(newer.Version)), HorizontalAlignment = HorizontalAlignment.Left,
                };
                move.Click += (_, _) => IdeErrors.Observe(MoveAsync(one, newer));
                Children.Add(move);
            }
        }
        IsVisible = Children.Count > 0;
    }

    private async Task MoveAsync(ProjectMissingNative one, NativeVersion newer)
    {
        foreach (Button move in Children.OfType<Button>())
        {
            ToolButtons.Grey(move, Refusals.PackageChangeUnderWay);
        }
        Moving?.Invoke(this, (true, null));
        PackageOutcome? ended = null;
        try
        {
            ended = await packages.MoveToNativeAsync(one, newer);
            if (asked is { } last)
            {
                await LookAsync(last.Runtimes.Split(';', StringSplitOptions.RemoveEmptyEntries), last.Framework);
            }
        }
        finally
        {
            // The buttons made again, greyed no more, whatever became of the move.
            Show();
            Moving?.Invoke(this, (false, ended));
        }
    }
}
