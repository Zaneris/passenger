using Avalonia.Controls;
using Passenger.Core;

namespace Passenger.App.Containers;

/// <summary>The question a container run asks when its Compose project has containers of the services it would start that
/// this Passenger did not make for its folder (the person's own <c>docker compose up</c>'s, or another window's run): Compose
/// would make them again with this run's labels and settings, and Stop would remove them. Replace Them (the default) lets it, after which they are the run's;
/// Cancel runs nothing and leaves them as they are, as Escape and closing do.</summary>
public sealed class ReplaceContainersDialog : IdeWindow
{
    public const string Replace = "Replace Them";

    public ReplaceContainersDialog(string configuration, string project, IReadOnlyList<string> containers)
    {
        ReplaceButton = DialogFooter.Default(Replace);
        CancelButton = DialogFooter.Cancel(() => Close(false));
        ReplaceButton.Click += (_, _) => Close(true);

        DialogFooter.Question(this, ContainerWords.NotMadeTitle(containers.Count),
        [
            DialogFooter.Paragraph(ContainerWords.WouldReplace(containers.Count, configuration, Plural.Listed(Words.Names(containers)), project)),
            DialogFooter.Paragraph(ContainerWords.ReplaceThenRun(containers.Count)),
        ], DialogFooter.Answers(ReplaceButton, CancelButton));
    }

    public Button ReplaceButton { get; }

    public Button CancelButton { get; }
}
