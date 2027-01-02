using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Explorer;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>A changed file's line, as every list of changed files shows one (the Commit window's, a commit's in the Git
/// log, a branch's beside the working tree, a folder's Local History): its icon, its name in its change's colour (struck
/// through when deleted), the change's letter in that colour (<see cref="LetterOf"/>, so it reads without the colour), how
/// many of its changes go in where only some do (<see cref="ShowPart"/>), how much of it git's index holds
/// (<see cref="ShowStaged"/>), the lines it adds and removes once counted, where a moved file came from ("← Shop.cs") or a
/// submodule's commit moved (tagged), and its folder, which gives way first in a narrow list, then where it came from,
/// then the name, each ending in an ellipsis; in a list too narrow for its icon and letter, the letter, the tags and the
/// lines go whole rather than be cut. Made once with its list's container and shown another file in place.</summary>
public sealed class ChangedFileRow
{
    /// <summary>How far the icon sits from its list's edge where nothing comes before it.</summary>
    public const double Inset = Gaps.Normal;

    private readonly RowIcon icon = new() { Margin = new Thickness(0, 0, Gaps.Small, 0) };
    private readonly TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock letter = new() { Classes = { StyleClasses.Caption, StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Small, 0, 0, 0) };
    private string? letterColour;
    private readonly TextBlock part = MutedText.Of(string.Empty);
    private readonly TextBlock came = MutedText.Of(string.Empty);
    private readonly Border staged = Tags.Of(null);
    private readonly Border submodule = Tags.Of(null);
    private readonly LinesText lines = new();
    private readonly TextBlock folder = MutedText.Of(string.Empty);
    private string? colour;

    public ChangedFileRow()
    {
        foreach (TextBlock muted in (TextBlock[])[part, came, folder])
        {
            muted.Classes.Add(StyleClasses.Caption);
            muted.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        }
        part.IsVisible = false;
        came.IsVisible = false;
        ShrinkingRow.SetKeepsWidth(letter, true);
        ShrinkingRow.SetGoesWhole(letter, true);
        ShownWords.Set(Tags.WordsOf(submodule), TextBlock.TextProperty, VcsWords.SubmoduleTag);
        foreach (Border tag in (Border[])[staged, submodule])
        {
            tag.Margin = new Thickness(Gaps.Small, 0, 0, 0);
            tag.IsVisible = false;
            ShrinkingRow.SetKeepsWidth(tag, true);
            ShrinkingRow.SetGoesWhole(tag, true);
        }
        Line = new ShrinkingRow { Height = ListRow.Height, Margin = new Thickness(Inset, 0, 0, 0), Children = { icon, name, letter, part, staged, submodule, lines, came, folder } };
    }

    /// <summary>The line, <see cref="Inset"/> from its list's edge (none where a box comes before it).</summary>
    public ShrinkingRow Line { get; }

    /// <summary>Shows a file by its path and how it changed, with <paramref name="where"/> in its folder's place: its folder
    /// (<see cref="Folder"/>), or why it is as it is; <paramref name="changed"/> the lines the change adds and removes, null
    /// for none, or none counted yet.</summary>
    public void Show(string path, ChangeKind kind, string where, LinesChanged? changed = null)
    {
        icon.DataKey = FileIcons.FileKey(path);
        icon.ForegroundKey = FileIcons.FileBrushKey(path);
        name.Text = Path.GetFileName(path);
        name.Resource(TextBlock.ForegroundProperty, ref colour, KindToken(kind));
        name.TextDecorations = kind is ChangeKind.Deleted ? TextDecorations.Strikethrough : null;
        letter.Text = LetterOf(kind);
        letter.Resource(TextBlock.ForegroundProperty, ref letterColour, KindToken(kind));
        letter[ShownWords.TipProperty] = WordOf(kind);
        letter[ShownWords.NameProperty] = WordOf(kind);
        ShownWords.Set(folder, TextBlock.TextProperty, Words.Verbatim(where));
        came.IsVisible = false;
        came[ShownWords.TipProperty] = null;
        part.IsVisible = false;
        staged.IsVisible = false;
        submodule.IsVisible = false;
        lines.Lines = changed;
    }

    /// <summary>Says beside the file shown how many of its changes go into the commit, its tip in whole words; nothing where
    /// all or none do.</summary>
    public void ShowPart(PartialCommit? going)
    {
        part.IsVisible = going is not null;
        ShownWords.Set(part, TextBlock.TextProperty, going is null ? null : VcsWords.ChangesGoingIn(taken: going.Hunks.Count, all: going.Diff.Hunks.Count));
        part[ShownWords.TipProperty] = going is null ? null : VcsWords.ChangesGoingInTip(taken: going.Hunks.Count, all: going.Diff.Hunks.Count);
    }

    /// <summary>Tags the file shown with how much of its change git's index holds, which a commit takes as staged: part of
    /// it or all of it; no tag where it holds none.</summary>
    public void ShowStaged(StagedState held)
    {
        staged.IsVisible = held is not StagedState.None;
        ShownWords.Set(Tags.WordsOf(staged), TextBlock.TextProperty, held is StagedState.Part ? VcsWords.PartlyStagedTag : VcsWords.StagedTag);
        staged[ShownWords.TipProperty] = held is StagedState.Part ? VcsWords.PartlyStagedTip : VcsWords.StagedTip;
    }

    /// <summary>Shows a changed file of a repository, its folder from the repository's top (<paramref name="why"/> in its
    /// place where given) and, where it moved, where it came from (<see cref="Came"/>), the tip saying its whole old path.</summary>
    public void Show(FileChange change, Git? repository, string? why = null, LinesChanged? changed = null)
    {
        string? relative = repository?.Relative(change.Path);
        Show(change.Path, change.Kind, why ?? (relative is null ? string.Empty : Folder(relative)), changed);
        // A submodule is a folder, its own repository's, shown as the Explorer shows its folder.
        if (change.Submodule != SubmoduleChange.None)
        {
            icon.DataKey = FileIcons.FolderKey(change.Name, open: false);
            icon.ForegroundKey = FileIcons.FolderBrushKey(change.Name);
            submodule.IsVisible = true;
        }
        if (change.Moved is { } moved)
        {
            ShownWords.Set(came, TextBlock.TextProperty, Words.Verbatim($"{GitHashes.Short(moved.From) ?? "∅"} → {GitHashes.Short(moved.To) ?? "∅"}"));
            came.IsVisible = true;
            came[ShownWords.TipProperty] = Said(moved);
            return;
        }
        if (change.From is not { } from)
        {
            return;
        }
        string was = repository?.Relative(from) ?? from;
        ShownWords.Set(came, TextBlock.TextProperty, Words.Verbatim("← " + Came(relative ?? change.Path, was)));
        came.IsVisible = true;
        came[ShownWords.TipProperty] = InPlace(relative ?? change.Path, was) ? VcsWords.RenamedFrom(Words.Verbatim(was)) : VcsWords.MovedFrom(Words.Verbatim(was));
    }

    /// <summary>Where a submodule's commit moved, in words, the commits it moved past below, each marked as git's submodule
    /// log marks it ('>' moved on to, '<' gone back past).</summary>
    public static Words Said(SubmoduleMove moved)
    {
        Words said = moved switch
        {
            { From: null, To: { } to } => VcsWords.SubmoduleAddedAt(Words.Verbatim(GitHashes.Short(to))),
            { From: { } from, To: null } => VcsWords.SubmoduleRemovedFrom(Words.Verbatim(GitHashes.Short(from))),
            _ => VcsWords.SubmoduleMoved(Words.Verbatim(GitHashes.Short(moved.From) ?? string.Empty), Words.Verbatim(GitHashes.Short(moved.To) ?? string.Empty)),
        };
        if (moved.Commits.Count == 0)
        {
            return said;
        }
        Words listed = Words.Verbatim(string.Join('\n', moved.Commits.Take(MostListed).Select(c => $"{(c.Back ? '<' : '>')} {GitHashes.Short(c.Hash)} {c.Subject}")));
        return Clauses.Below(said, moved.Commits.Count > MostListed ? Clauses.Below(listed, VcsWords.SubmoduleCommitsMore(moved.Commits.Count - MostListed)) : listed);
    }

    /// <summary>The most of a submodule's commits its tip lists.</summary>
    private const int MostListed = 10;

    /// <summary>Where a moved file came from as its line names it: its old name where it stayed in its folder, else its
    /// old path, each path from the same top folder.</summary>
    public static string Came(string path, string from) => InPlace(path, from) ? Path.GetFileName(from) : from;

    // Git's names tell case apart, so a folder renamed in its case alone is a move.
    private static bool InPlace(string path, string from) => string.Equals(Path.GetDirectoryName(path), Path.GetDirectoryName(from), StringComparison.Ordinal);

    /// <summary>The folder a path from a top folder (a repository's, the one a history is of) names, with '/' between its
    /// names.</summary>
    public static string Folder(string relative) => Path.GetDirectoryName(relative) is { } folder ? PathNames.Slashed(folder) : string.Empty;

    /// <summary>The letter beside a changed file's name saying how it changed, as its colour does.</summary>
    public static string LetterOf(ChangeKind kind) => kind switch
    {
        ChangeKind.Added => "A",
        ChangeKind.Deleted => "D",
        ChangeKind.Renamed => "R",
        ChangeKind.Unversioned => "U",
        ChangeKind.Conflicted => "!",
        _ => "M",
    };

    /// <summary>How a file changed, in a word.</summary>
    public static Words WordOf(ChangeKind kind) => kind switch
    {
        ChangeKind.Unversioned => VcsWords.ChangeUnversioned,
        ChangeKind.Conflicted => VcsWords.ChangeInConflict,
        ChangeKind.Added => VcsWords.ChangeAdded,
        ChangeKind.Deleted => VcsWords.ChangeDeleted,
        ChangeKind.Renamed => VcsWords.ChangeRenamed,
        _ => VcsWords.ChangeModified,
    };

    /// <summary>A changed file's colour by how it changed (modified, added, deleted, new, conflicted).</summary>
    public static string KindToken(ChangeKind kind) => kind switch
    {
        ChangeKind.Added => TokenKeys.Vcs_File_Added,
        ChangeKind.Deleted => TokenKeys.Vcs_File_Deleted,
        ChangeKind.Unversioned => TokenKeys.Vcs_File_Unversioned,
        ChangeKind.Conflicted => TokenKeys.Vcs_File_Conflicted,
        _ => TokenKeys.Vcs_File_Modified,
    };
}
