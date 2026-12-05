using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The question a folder opened untrusted asks once (<see cref="Passenger.Core.WorkspaceTrust"/>): whether the
/// person trusts its code, naming the folder, with a sentence each for trusting it and not, every tool trusting lets run
/// listed under What runs, which opens and closes, and Trust, Trust Parent Folder and Open Without Trusting. A folder below
/// the top of a Git repository asks of the repository, which Trust trusts
/// (<see cref="Passenger.Core.WorkspaceTrust.FolderToTrust"/>), saying why. Trust wears the accent, yet no key answers it:
/// Enter is no answer, and Escape opens the folder without trusting it. Closed unanswered, the folder stays untrusted and
/// is asked of at its next open.</summary>
public sealed class WorkspaceTrustDialog : IdeWindow
{
    public const string Trust = "Trust";
    public const string TrustParent = "Trust Parent Folder";
    public const string Untrusted = "Open Without Trusting";

    public WorkspaceTrustDialog(string folder)
    {
        Folder = folder;
        Trusting = Passenger.Core.WorkspaceTrust.FolderToTrust(folder);
        Above = ParentOf(Trusting);
        Button trust = new() { [ShownWords.ContentProperty] = WindowWords.Trust, Classes = { StyleClasses.Primary } };
        Button parent = new() { [ShownWords.ContentProperty] = WindowWords.TrustParent, IsVisible = Above is not null };
        Button untrusted = DialogFooter.Cancel(() => Answer(TrustAnswer.Untrusted), WindowWords.OpenWithoutTrusting);
        trust.Click += (_, _) => Answer(TrustAnswer.Trusted);
        parent.Click += (_, _) => Answer(TrustAnswer.ParentTrusted);
        string name = NameOf(Trusting);
        List<Control> said = [DialogFooter.Paragraph(Welcome.RecentRow.Home(Trusting))];
        if (Passenger.Core.PathNames.IsUnder(folder, Trusting))
        {
            said.Add(DialogFooter.Paragraph(InRepository(folder, Trusting)));
        }
        said.Add(DialogFooter.Paragraph(Above is not null
            ? WindowWords.TrustedRunsParent(WindowWords.TrustParent, Path.GetFileName(Above))
            : WindowWords.TrustedRuns));
        TextBlock runs = DialogFooter.Paragraph(Refusals.TrustRuns);
        // In from the link, under its words, as what it opens.
        runs.Margin = ListRow.Indent(1);
        WhatRuns.Rows.Children.Add(runs);
        said.Add(new StackPanel { Spacing = Gaps.Tight, Children = { WhatRuns.Opener, WhatRuns.Rows } });
        said.Add(DialogFooter.Paragraph(WindowWords.UntrustedReads));
        DialogFooter.Question(this, WindowWords.TrustAsked(name), said, DialogFooter.Answers(trust, parent, untrusted));
    }

    /// <summary>What runs: every tool trusting the folder lets run, a line each, shown while it is open.</summary>
    public FormFold WhatRuns { get; } = new() { Said = WindowWords.WhatRuns };

    /// <summary>What the question says of a folder opened below the top of the Git repository it trusts.</summary>
    public static Words InRepository(string folder, string repository) =>
        WindowWords.TrustInRepository(NameOf(repository), Passenger.Core.PathNames.Relative(folder, repository) ?? string.Empty, NameOf(folder));

    /// <summary>The folder a folder's Trust Parent Folder trusts: the one it is in, but never a whole disk.</summary>
    private static string? ParentOf(string folder) =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)) is { } above && Path.GetDirectoryName(above) is not null ? above : null;

    /// <summary>The folder Trust trusts: the one asked of, or the top of the Git repository it is in.</summary>
    public string Trusting { get; }

    /// <summary>The folder Trust Parent Folder trusts, the one <see cref="Trusting"/> is in; null where that is a disk's root.</summary>
    public string? Above { get; }

    /// <summary>The folder asked of, canonical.</summary>
    public string Folder { get; }

    /// <summary>The person's answer, once they gave one; null while it asks, or closed unanswered.</summary>
    public TrustAnswer? Answered { get; private set; }

    /// <summary>A folder's name, or its path where it has none (a disk's root).</summary>
    private static string NameOf(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) is { Length: > 0 } own ? own : folder;

    /// <summary>The person's answer, which an agent's input never gives (<see cref="AgentAsks.PersonsAlone"/>): the question
    /// stays for the person.</summary>
    private void Answer(TrustAnswer said)
    {
        if (AgentAsks.PersonsAlone(Refusals.TrustAnsweredByThePerson))
        {
            return;
        }
        Answered = said;
        Close(said);
    }
}

/// <summary>What the person answered of a folder's trust.</summary>
public enum TrustAnswer
{
    Trusted,
    ParentTrusted,
    Untrusted,
}
