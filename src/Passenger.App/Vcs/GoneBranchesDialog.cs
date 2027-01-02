using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>Delete Local Branches Gone from Remote…: the local branches whose upstream the remote no longer has, as last
/// fetched, each by its name, its upstream and whether it has commits of its own, checked unless it has; those checked out
/// here or in another worktree said to be left out. Space checks or clears the row chosen, Enter is Delete and Escape
/// cancels; it closes with the branches checked, or null, nothing deleted before.</summary>
public sealed class GoneBranchesDialog : IdeWindow
{
    private readonly CheckChoice[] choices;

    /// <param name="branches">The branches to offer.</param>
    /// <param name="own">Those with commits of their own, by their full names (<see cref="Git.WithOwnCommitsAsync"/>).</param>
    /// <param name="checkedOut">The names of those left out, checked out somewhere.</param>
    public GoneBranchesDialog(IReadOnlyList<BranchInfo> branches, IReadOnlySet<string> own, IReadOnlyList<string> checkedOut)
    {
        this[ShownWords.TitleProperty] = VcsWords.GoneBranchesTitle;
        Width = DialogWidths.Form;
        Height = 420;
        MinWidth = 420;
        MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        choices = [.. branches.Select(branch => new CheckChoice(branch.Name, Said(branch, own.Contains(branch.Ref.FullName)), !own.Contains(branch.Ref.FullName), branch))];
        ListBox list = CheckRows.List(choices, Accept);
        list.SelectedIndex = 0;
        DeleteButton = DialogFooter.Default(VcsWords.DeleteAnswer);
        DeleteButton.Click += (_, _) => Accept();
        foreach (CheckChoice choice in choices)
        {
            choice.PropertyChanged += OnChecked;
        }
        DockPanel page = new() { [DialogFooter.InsetProperty] = true, Children = { Note(VcsWords.GoneBranchesAbout, Dock.Top) } };
        if (checkedOut.Count > 0)
        {
            page.Children.Add(Note(VcsWords.GoneCheckedOut(count: checkedOut.Count, names: FewNames.Of(checkedOut)), Dock.Bottom));
        }
        if (own.Count > 0)
        {
            page.Children.Add(Note(VcsWords.OwnCommitsAbout, Dock.Bottom));
        }
        page.Children.Add(new Border { Classes = { StyleClasses.Framed }, ClipToBounds = true, Child = list });
        Content = DialogFooter.Page(page, DialogFooter.OkCancel(DeleteButton, () => Close(null)));
        FirstKeys = list;
        Grey();
    }

    public Button DeleteButton { get; }

    /// <summary>The branches offered, each checked while it is to go.</summary>
    public IReadOnlyList<CheckChoice> Choices => choices;

    private void Accept()
    {
        if (DeleteButton.IsEnabled)
        {
            Close((IReadOnlyList<BranchInfo>)[.. choices.Where(c => c.IsChosen).Select(c => (BranchInfo)c.Value)]);
        }
    }

    private void OnChecked(object? sender, PropertyChangedEventArgs e) => Grey();

    private void Grey() => ToolButtons.Grey(DeleteButton, choices.Any(c => c.IsChosen) ? null : VcsWords.NoBranchChecked);

    private static Words Said(BranchInfo branch, bool own)
    {
        Words upstream = Words.Verbatim(branch.Upstream ?? string.Empty);
        return own ? Clauses.Beside(upstream, VcsWords.OwnCommits) : upstream;
    }

    private static TextBlock Note(Words words, Dock at)
    {
        TextBlock note = MutedText.Wrapped(words);
        note[DockPanel.DockProperty] = at;
        note.Margin = at == Dock.Top ? new Thickness(0, 0, 0, Gaps.Wide) : new Thickness(0, Gaps.Normal, 0, 0);
        return note;
    }
}
