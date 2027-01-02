using Passenger.Core;

namespace Passenger.App.Containers;

/// <summary>The question a container run asks when its Compose project has containers of the services it would start that
/// this Passenger did not make for its folder (the person's own <c>docker compose up</c>'s, or another window's run): Compose
/// would make them again with this run's labels and settings, and Stop would remove them, which no Undo brings back. Replace
/// Them lets it, after which they are the run's; Cancel, the default, runs nothing and leaves them as they are, as Enter,
/// Escape and closing do.</summary>
public static class ReplaceContainersQuestion
{
    public static ConfirmDialog Of(string configuration, string project, IReadOnlyList<string> containers) =>
        new ConfirmDialog(ContainerWords.NotMadeTitle(containers.Count),
            ContainerWords.WouldReplace(containers.Count, configuration, Plural.Listed(Words.Names(containers)), project), ContainerWords.ReplaceThem,
            detail: DialogFooter.Paragraph(ContainerWords.ReplaceThenRun(containers.Count)))
        {
            Lasting = true,
        };

    /// <summary>The same question where the engine didn't say whose the project's containers are (<paramref name="why"/>).</summary>
    public static ConfirmDialog OfUnseen(string configuration, string project, Words why) =>
        new ConfirmDialog(ContainerWords.NotSeenTitle, ContainerWords.MightReplace(configuration, project, why), ContainerWords.RunAllTheSame,
            detail: DialogFooter.Paragraph(ContainerWords.RunAllTheSameThen))
        {
            Lasting = true,
        };
}
