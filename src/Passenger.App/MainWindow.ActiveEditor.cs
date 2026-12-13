using Passenger.App.Settings;
using Passenger.App.Workspace;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>View, Active Editor: Soft-Wrap and Show Whitespaces for the file the editor shows (Soft-Wrap, with the keys
/// in a diff or a merge, for that view's panes), and Increase, Decrease
/// and Reset Font Size, which Ctrl+wheel (Cmd+wheel on macOS) also does while Settings allows it. A file opens
/// soft-wrapped when Settings' masks match its name and with whitespace shown when Settings shows it; the font size is
/// Settings' own, so a zoom reaches every editor and is kept as Settings keeps it.</summary>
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
            if (DiffWithKeys(context) is { } diff)
            {
                diff.SoftWrap = !diff.SoftWrap;
            }
            else if (MergeWithKeys(context) is { } merge)
            {
                merge.SoftWrap = !merge.SoftWrap;
            }
            else
            {
                context.File!.SoftWrap = !context.File.SoftWrap;
            }
        })
        {
            WhyNot = context => DiffWithKeys(context) is null && MergeWithKeys(context) is null ? Refusals.NeedsFile(context) : null,
            IsChecked = context => DiffWithKeys(context)?.SoftWrap ?? MergeWithKeys(context)?.SoftWrap ?? context.File?.SoftWrap == true,
            Menus = [new MenuPlace("View/Active Editor", 0, 0)],
        });
        actions.Add(new IdeAction(A.ShowWhitespaces, ActionTitles.ShowWhitespaces, ActionGroups.Editor, context => context.File!.ShowWhitespaces = !context.File.ShowWhitespaces)
        {
            WhyNot = Refusals.NeedsFile,
            IsChecked = context => context.File?.ShowWhitespaces == true,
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
    }

    /// <summary>The editors' font at a size, within what Settings allows, kept as Settings keeps it.</summary>
    private void Zoom(double size)
    {
        double next = Math.Clamp(Math.Round(size), AppSettings.MinFontSize, AppSettings.MaxFontSize);
        if (next != settings.CodeSize())
        {
            ApplySettings(settings with { EditorFontSize = next });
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
