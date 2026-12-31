using Passenger.App.Settings;
using Passenger.App.Workspace;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>View, Active Editor: Soft-Wrap and Show Whitespaces for the file the editor shows (Soft-Wrap, with the keys
/// in a diff or a merge, for that view's panes), and Increase, Decrease
/// and Reset Font Size, which Ctrl+wheel (Cmd+wheel on macOS) also does while Settings allows it, as it sizes rendered
/// Markdown's words over What's New and a Markdown preview. A file opens soft-wrapped when Settings' masks match its name
/// and with whitespace shown when Settings shows it; each size is Settings' own, so a zoom reaches every editor or page
/// and is kept as Settings keeps it.</summary>
public partial class MainWindow
{
    private void AddActiveEditor()
    {
        Editors.Opened += (_, document) =>
        {
            document.SoftWrap = settings.WrapsFile(document.Path);
            document.ShowWhitespaces = settingsStore.Effective.ShowWhitespaces;
        };
        actions!.Add(new IdeAction(A.SoftWrap, ActionTitles.SoftWrap, ActionGroups.Editor, context =>
        {
            if (LooksWithKeys(context) is { } looks)
            {
                looks.SoftWrap = !looks.SoftWrap;
            }
            else
            {
                context.File!.SoftWrap = !context.File.SoftWrap;
            }
        })
        {
            WhyNot = context => LooksWithKeys(context) is null ? Refusals.NeedsFile(context) : null,
            IsChecked = context => LooksWithKeys(context)?.SoftWrap ?? context.File?.SoftWrap == true,
            Menus = [new MenuPlace("View/Active Editor", 0, 0)],
        });
        actions.Add(new IdeAction(A.ShowWhitespaces, ActionTitles.ShowWhitespaces, ActionGroups.Editor, context =>
        {
            if (LooksWithKeys(context) is { } looks)
            {
                looks.ShowWhitespaces = !looks.ShowWhitespaces;
            }
            else
            {
                context.File!.ShowWhitespaces = !context.File.ShowWhitespaces;
            }
        })
        {
            WhyNot = context => LooksWithKeys(context) is null ? Refusals.NeedsFile(context) : null,
            IsChecked = context => LooksWithKeys(context)?.ShowWhitespaces ?? context.File?.ShowWhitespaces == true,
            Menus = [new MenuPlace("View/Active Editor", 1, 0)],
        });
        Add(A.IncreaseFontSize, ActionTitles.IncreaseFontSize, ActionGroups.Editor, _ => Zoom(settings.CodeSize() + 1),
            context => Refusals.NeedsTab(context) ?? (settings.CodeSize() >= AppSettings.MaxFontSize ? WindowWords.FontLargest : null),
            ("View/Active Editor", 2, 0));
        Add(A.DecreaseFontSize, ActionTitles.DecreaseFontSize, ActionGroups.Editor, _ => Zoom(settings.CodeSize() - 1),
            context => Refusals.NeedsTab(context) ?? (settings.CodeSize() <= AppSettings.MinFontSize ? WindowWords.FontSmallest : null),
            ("View/Active Editor", 2, 1));
        // Back to the size the theme gives, or Passenger's own: set by nobody.
        Add(A.ResetFontSize, ActionTitles.ResetFontSize, ActionGroups.Editor, _ => ApplySettings(settings with { EditorFontSize = null }), Refusals.NeedsTab, ("View/Active Editor", 2, 2));
        Editors.MarkdownZoomRequested += (_, points) => Zoomed(settings.MarkdownSize() + points, settings.MarkdownSize(), next => settings with { MarkdownFontSize = next });
    }

    /// <summary>The editors' font at a size (<see cref="Zoomed"/>).</summary>
    private void Zoom(double size) => Zoomed(size, settings.CodeSize(), next => settings with { EditorFontSize = next });

    /// <summary>A size Settings keeps, the code's or rendered Markdown's, at another, within what Settings allows, kept as
    /// Settings keeps it.</summary>
    private void Zoomed(double size, double now, Func<double, AppSettings> with)
    {
        double next = Math.Clamp(Math.Round(size), AppSettings.MinFontSize, AppSettings.MaxFontSize);
        if (next != now)
        {
            ApplySettings(with(next));
        }
    }

    /// <summary>The open files take a change to Settings' soft wrap or whitespace where it changes what Settings says of
    /// them, so a file turned on or off from View, Active Editor stays so otherwise.</summary>
    private void FollowViewSettings(AppSettings before, AppSettings next)
    {
        foreach (OpenDocument document in Editors.Documents)
        {
            bool wraps = next.WrapsFile(document.Path);
            if (wraps != before.WrapsFile(document.Path))
            {
                document.SoftWrap = wraps;
            }
            if (next.ShowWhitespaces != before.ShowWhitespaces)
            {
                document.ShowWhitespaces = next.ShowWhitespaces;
            }
        }
    }
}
