using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;

namespace Passenger.App.ToolWindows;

/// <summary>What the chosen version's own metadata says, for one deciding on the package: its license, project page and
/// release notes under its description, and its dependencies by framework after them, those of the frameworks the folder's
/// projects take first, the rest folded. Read from the feed chosen while the window is shown; the rest of the details stand
/// until it is there.</summary>
public sealed partial class NuGetView
{
    /// <summary>Reads, while the window is shown, the chosen version's details, and says them once known unless another
    /// package or version was chosen meanwhile; then reads whether its dependencies' versions are deprecated, and marks
    /// those that are.</summary>
    private async Task ChosenDetailsAsync(PackageRow row, Panel about, Panel requires, CancellationTokenSource cancel)
    {
        about.Children.Clear();
        about.IsVisible = false;
        requires.Children.Clear();
        requires.IsVisible = false;
        if (!IsShown || ChosenVersion is not { Length: > 0 } chosen)
        {
            return;
        }
        FeedDetails read = await model.DetailsAsync(Feed, row.Id, chosen);
        bool Current() => !cancel.IsCancellationRequested && Selected == row && ChosenVersion == chosen;
        if (!Current())
        {
            return;
        }
        ShowAbout(read, about);
        if (read.Found is not { } found)
        {
            return;
        }
        ShowDependencies(found.Dependencies, requires);
        if (row.Own.Count > 0)
        {
            // Which frameworks the version is made for greys what one of them could not restore.
            supports = (row.Id, chosen, found.Dependencies);
            ShowProjects(row);
        }
        (string Id, string Version)[] lowest = [.. found.Dependencies.Groups.SelectMany(g => g.Packages)
            .Select(p => (p.Id, Version: Lowest(p.Range))).Where(p => p.Version is not null).Select(p => (p.Id, p.Version!)).Distinct()];
        if (lowest.Length == 0)
        {
            return;
        }
        try
        {
            if (model.AuditAsked is { } auditing)
            {
                await auditing;
            }
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            // The audit unread, no dependency is said vulnerable.
        }
        await model.DeprecationsAsync(lowest);
        if (Current())
        {
            ShowDependencies(found.Dependencies, requires);
        }
    }

    /// <summary>The frameworks a version of a package is made for, by its dependency groups, once its details are read.</summary>
    private (string Id, string Version, PackageDependencies Dependencies)? supports;

    /// <summary>Why a version of a package can't be a framework's, as its details say; null where it can, or they are not read.</summary>
    private Words? WhyNotFor(PackageRow row, string version, IEnumerable<string> frameworks) => supports is { } read && read.Id == row.Id && read.Version == version
        && frameworks.FirstOrDefault(f => !DependencyGroups.Takes(read.Dependencies, f)) is { } refused
            ? ToolWindowWords.VersionNotFor(id: Words.Verbatim(row.Id), version: Words.Verbatim(version), framework: Words.Verbatim(refused),
                supported: Words.Verbatim(string.Join(", ", read.Dependencies.Groups.Select(DependencyGroups.ShortName).OfType<string>()))) : null;

    /// <summary>The license, project page and release notes the version states, or that it states none, or why they
    /// could not be read.</summary>
    private void ShowAbout(FeedDetails read, Panel about)
    {
        about.Children.Clear();
        if (read.Found is not { } found)
        {
            Words why = read.Failed.Count > 0
                ? read.Failed.Select(f => ToolWindowWords.DetailsUnreadFrom(Words.Verbatim(f.Feed), f.Problem)).Aggregate(Clauses.Below)
                : ToolWindowWords.DetailsNotGiven;
            TextBlock unread = MutedText.CaptionWrapped(why);
            unread.Name = "DetailsUnread";
            about.Children.Add(unread);
        }
        else if (found.StatesNothing)
        {
            TextBlock none = MutedText.CaptionWrapped(ToolWindowWords.StatesNoDetails);
            none.Name = "StatesNothing";
            about.Children.Add(none);
        }
        else
        {
            if (found.License is { } license)
            {
                about.Children.Add(license.Page is { } page ? Paged("License", ToolWindowWords.LicenseLabel, page)
                    : Labelled("License", ToolWindowWords.LicenseLabel, license.Expression is { } expression ? Words.Verbatim(expression) : ToolWindowWords.LicenseFileIn(Words.Verbatim(license.File ?? string.Empty))));
            }
            if (found.ProjectPage is { } project)
            {
                about.Children.Add(Paged("ProjectPage", ToolWindowWords.ProjectPageLabel, project));
            }
            if (found.ReleaseNotes is { } notes)
            {
                about.Children.Add(found.ReleaseNotesPage is { } at ? Paged("ReleaseNotes", ToolWindowWords.ReleaseNotesLabel, at) : Notes(notes, found.ReleaseNotesStart));
            }
        }
        about.IsVisible = about.Children.Count > 0;
    }

    /// <summary>A label with what it names after it, under it where the pane is too narrow for both.</summary>
    private static WrapPanel Labelled(string name, Words label, Words said) => new()
    {
        Name = name,
        ItemSpacing = Gaps.Tight,
        Children =
        {
            new TextBlock { Classes = { StyleClasses.Strong }, [ShownWords.TextProperty] = label },
            new WrappingWords { [ShownWords.TextProperty] = said },
        },
    };

    /// <summary>The release notes in words: whole where they are short, else their <paramref name="start"/> with a link under
    /// it that shows them all, and folds them again.</summary>
    private static Control Notes(string notes, string? start)
    {
        WrapPanel said = Labelled("ReleaseNotes", ToolWindowWords.ReleaseNotesLabel, Words.Verbatim(start ?? notes));
        if (start is null)
        {
            return said;
        }
        TextBlock words = (TextBlock)said.Children[1];
        return new StackPanel
        {
            Spacing = Gaps.Tight,
            Children =
            {
                said,
                Fold("ShowReleaseNotes", opened: false, all => ShownWords.Set(words, TextBlock.TextProperty, Words.Verbatim(all ? notes : start)),
                    all => all ? ToolWindowWords.ShowLessReleaseNotes : ToolWindowWords.ShowAllReleaseNotes),
            },
        };
    }

    /// <summary>The link that opens what the details hold folded, and folds it again, each press telling
    /// <paramref name="show"/> which; it says what the next press does (<paramref name="said"/>).</summary>
    private static Button Fold(string name, bool opened, Action<bool> show, Func<bool, Words> said)
    {
        Button fold = new() { Name = name, Classes = { StyleClasses.Link }, HorizontalAlignment = HorizontalAlignment.Left };
        ShownWords.Set(fold, ContentControl.ContentProperty, said(opened));
        fold.Click += (_, _) =>
        {
            opened = !opened;
            show(opened);
            ShownWords.Set(fold, ContentControl.ContentProperty, said(opened));
        };
        return fold;
    }

    /// <summary>A label with the page it names, its whole address a link that a click opens in the browser, or words alone
    /// where the page is not https.</summary>
    private WrapPanel Paged(string name, Words label, PackagePage page)
    {
        if (page.Link is not { } opens)
        {
            return Labelled(name, label, Words.Verbatim(page.Address));
        }
        TextBlock address = new() { Text = page.Address, TextTrimming = TextTrimming.CharacterEllipsis };
        Button link = new() { Classes = { StyleClasses.Link }, Content = address, VerticalAlignment = VerticalAlignment.Center };
        ShownWords.Set(link, ToolTip.TipProperty, Words.Verbatim(page.Address));
        link.Click += (_, _) => LinkClicked?.Invoke(this, opens);
        return new WrapPanel
        {
            Name = name,
            ItemSpacing = Gaps.Tight,
            Children = { new TextBlock { Classes = { StyleClasses.Strong }, [ShownWords.TextProperty] = label, VerticalAlignment = VerticalAlignment.Center }, link },
        };
    }

    /// <summary>The version's dependencies by framework: those of the frameworks the folder's projects take, each a line with
    /// its versions, marked where the least of them is vulnerable or deprecated, then the other frameworks' folded under a
    /// link that opens them.</summary>
    private void ShowDependencies(PackageDependencies dependencies, Panel requires)
    {
        // Marked again as the audit and deprecations are read, the other frameworks stay as the person left them, the keys on their link.
        bool opened = requires.Children.OfType<StackPanel>().Any(p => p.Name == "OtherFrameworks" && p.IsVisible);
        bool hadKeys = requires.Children.OfType<Button>().Any(b => b.IsFocused);
        requires.Children.Clear();
        requires.IsVisible = dependencies.Groups.Count > 0;
        if (dependencies.Groups.Count == 0)
        {
            return;
        }
        requires.Children.Add(new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = ToolWindowWords.DependenciesTitle });
        if (Known.Failed.Count > 0)
        {
            // Unmarked would read as safe.
            TextBlock unknown = MutedText.CaptionWrapped(ToolWindowWords.VulnerabilitiesUnknown(Words.Verbatim(string.Join(", ", Known.Failed.Select(f => f.Feed)))));
            unknown.Name = "VulnerabilitiesUnknown";
            requires.Children.Add(unknown);
        }
        IReadOnlyList<DependencyGroup> used = DependencyGroups.UsedBy(dependencies, model.Projects.Where(p => p.Exists).SelectMany(p => p.TargetFrameworks));
        foreach (DependencyGroup group in used)
        {
            requires.Children.Add(Group(group));
        }
        DependencyGroup[] others = [.. dependencies.Groups.Where(g => !used.Contains(g))];
        if (others.Length == 0)
        {
            return;
        }
        StackPanel folded = new() { Name = "OtherFrameworks", Spacing = Gaps.Normal, IsVisible = opened };
        foreach (DependencyGroup group in others)
        {
            folded.Children.Add(Group(group));
        }
        Button unfold = Fold("ShowOtherFrameworks", opened, open => folded.IsVisible = open,
            open => open ? ToolWindowWords.HideOtherFrameworks : used.Count == 0 ? ToolWindowWords.ShowFrameworks(others.Length) : ToolWindowWords.ShowOtherFrameworks(others.Length));
        requires.Children.Add(unfold);
        requires.Children.Add(folded);
        if (hadKeys)
        {
            unfold.Focus(NavigationMethod.Tab);
        }
    }

    /// <summary>A framework's dependencies under its name, or that it has none.</summary>
    private StackPanel Group(DependencyGroup group)
    {
        StackPanel lines = new() { Spacing = Gaps.Tight };
        lines.Children.Add(new TextBlock
        {
            Classes = { StyleClasses.Strong },
            [ShownWords.TextProperty] = DependencyGroups.ShortName(group) is { } framework ? Words.Verbatim(framework) : ToolWindowWords.AnyFramework,
        });
        if (group.Packages.Count == 0)
        {
            lines.Children.Add(MutedText.Caption(ToolWindowWords.NoDependencies));
        }
        foreach ((string id, string range) in group.Packages)
        {
            lines.Children.Add(Dependency(id, range));
        }
        return lines;
    }

    /// <summary>A dependency's line: its id, its versions muted, a tag where its least version is deprecated and a warning
    /// where it is vulnerable, each saying why on hover.</summary>
    private ShrinkingRow Dependency(string id, string range)
    {
        TextBlock versions = ListRow.BesideText();
        ShownWords.Set(versions, TextBlock.TextProperty, VersionRange.Said(range));
        ShrinkingRow line = new() { Children = { new TextBlock { Text = id, VerticalAlignment = VerticalAlignment.Center }, versions } };
        ShrinkingRow.SetKeepsWidth(versions, true);
        if (Lowest(range) is { } least)
        {
            if (model.DeprecationOf(id, least) is { } deprecation)
            {
                Border tag = Tagged(ToolWindowWords.DeprecatedTag);
                ShownWords.Set(tag, ToolTip.TipProperty, DeprecationTip(least, deprecation));
                ShrinkingRow.SetKeepsWidth(tag, true);
                line.Children.Add(tag);
            }
            if (Known.Of(id, least) is { Count: > 0 } advisories)
            {
                RowIcon warning = Warning(ToolWindowWords.VulnerabilityAt(Words.Verbatim(least), Severity(advisories[0].Severity), Words.Verbatim(advisories[0].Address)));
                warning.Margin = new Thickness(Gaps.Small, 0, 0, 0);
                line.Children.Add(warning);
            }
        }
        return line;
    }

    /// <summary>The version restore takes for a dependency's range, its least where it includes it; null where it names none.</summary>
    private static string? Lowest(string range) =>
        VersionRange.Parse(range) is { Min: { } least, MinIncluded: true, Floating: false } ? least : null;
}
