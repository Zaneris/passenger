using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>A file in conflict as the Conflicts dialog lists it: its name and folder, and what yours and theirs did to it.</summary>
public sealed record ConflictRow(GitConflict Conflict, string Folder, string Yours, string Theirs)
{
    /// <summary>Whether both sides have the file, so there is something to merge.</summary>
    public bool CanMerge => Conflict.CanMerge;
}

/// <summary>The Conflicts dialog: what is under way (Merging branch feature into branch main), the files in conflict
/// with what yours and theirs did to each (the branches named over the columns, yours the rebased branch in a rebase),
/// and Accept Yours, Accept Theirs and Merge... for the chosen ones; a double-click merges. It follows the working tree,
/// a file resolved leaving the list, and closes once none is left. Escape closes it.</summary>
public sealed class ConflictsDialog : IdeWindow
{
    private const double StatusWidth = 170;

    /// <summary>The name's column, then yours and theirs.</summary>
    private static readonly string ColumnWidths = string.Create(CultureInfo.InvariantCulture, $"*,{StatusWidth},{StatusWidth}");

    /// <summary>Where a cell's words start in its column.</summary>
    private const double CellInset = Gaps.Normal;

    private readonly VcsController vcs;
    private readonly Func<GitConflict, Task> merge;
    private readonly ObservableCollection<ConflictRow> rows = [];
    private readonly ListBox list;
    private readonly TextBlock description;
    private readonly TextBlock yoursColumn;
    private readonly TextBlock theirsColumn;
    private readonly Button acceptYours;
    private readonly Button acceptTheirs;
    private readonly Button mergeButton;

    /// <summary>Why the last thing pressed here did nothing, at the footer's left, until another file is chosen or another
    /// button pressed: the status bar, which says it too, is behind the dialog.</summary>
    private readonly TextBlock problem = new WrappingWords { Classes = { StyleClasses.Error }, VerticalAlignment = VerticalAlignment.Center };
    private bool filling;

    /// <param name="merge">Opens the merge window on a file, done when it closes.</param>
    public ConflictsDialog(VcsController vcs, Func<GitConflict, Task> merge)
    {
        this.vcs = vcs;
        this.merge = merge;
        this[ShownWords.TitleProperty] = VcsWords.ConflictsTitle;
        Width = DialogWidths.Wide;
        Height = 420;
        MinWidth = 520;
        MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        description = new WrappingWords { [DockPanel.DockProperty] = Avalonia.Controls.Dock.Top, Margin = new Thickness(0, 0, 0, Gaps.Wide) };
        ColumnTitles titles = ColumnTitles.Of(ColumnWidths, [VcsWords.NameLabel, Words.Verbatim(string.Empty), Words.Verbatim(string.Empty)], ColumnTitles.OverList, CellInset);
        yoursColumn = titles.Titles[1];
        theirsColumn = titles.Titles[2];
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = rows,
            SelectionMode = SelectionMode.Multiple,
        };
        ReusedRows.Use(list, Row);
        list.SelectionChanged += (_, _) =>
        {
            if (!filling)
            {
                Say(null);
            }
            UpdateButtons();
        };
        ListKeys.Act(list, new ListActs { Open = () => IdeErrors.Observe(MergeAsync()), Copied = row => (row as ConflictRow)?.Conflict.Path });
        Border table = new()
        {
            Classes = { StyleClasses.Framed },
            ClipToBounds = true,
            Child = new DockPanel { Children = { titles, list } },
        };

        acceptYours = ActionButton(VcsWords.AcceptYoursActivity, () => AcceptAsync(yours: true));
        acceptTheirs = ActionButton(VcsWords.AcceptTheirsActivity, () => AcceptAsync(yours: false));
        mergeButton = ActionButton(VcsWords.MergeEllipsis, MergeAsync);
        StackPanel actions = new()
        {
            [DockPanel.DockProperty] = Avalonia.Controls.Dock.Right,
            Spacing = Gaps.Normal,
            Margin = new Thickness(Gaps.Wide, 0, 0, 0),
            Children = { acceptYours, acceptTheirs, mergeButton },
        };
        Button close = DialogFooter.Cancel(Close, SharedWords.Close);
        Content = DialogFooter.Page(new DockPanel { [DialogFooter.InsetProperty] = true, Children = { description, actions, table } }, DialogFooter.Bar(DialogFooter.Listed(close), problem));

        EventHandler changed = (_, _) => Fill();
        EventHandler busy = (_, _) => UpdateButtons();
        vcs.Changed += changed;
        vcs.BusyChanged += busy;
        Closed += (_, _) =>
        {
            vcs.Changed -= changed;
            vcs.BusyChanged -= busy;
        };
        FirstKeys = list;
        Fill();
    }

    /// <summary>The files in conflict, as listed.</summary>
    public IReadOnlyList<ConflictRow> Rows => rows;

    /// <summary>What the dialog says is under way, over the list.</summary>
    public string Description => description.Text ?? string.Empty;

    /// <summary>Why the last thing pressed did nothing, as the dialog says it; empty where it did, or nothing was.</summary>
    public string Problem => problem.Text ?? string.Empty;

    /// <summary>Says why what was pressed here did nothing; null once that is past.</summary>
    public void Say(Words? why) => problem[ShownWords.TextProperty] = why;

    /// <summary>The columns' titles: Name, then yours and theirs with their branches.</summary>
    public IReadOnlyList<string> Columns => [VcsWords.NameLabel.Shown, yoursColumn.Text ?? string.Empty, theirsColumn.Text ?? string.Empty];

    /// <summary>The rows chosen, which the buttons act on.</summary>
    public IReadOnlyList<ConflictRow> Chosen
    {
        get => [.. list.SelectedItems?.OfType<ConflictRow>() ?? []];
        set
        {
            list.SelectedItems?.Clear();
            foreach (ConflictRow row in value)
            {
                list.SelectedItems?.Add(row);
            }
        }
    }

    /// <summary>Accept Yours or Accept Theirs for the files chosen.</summary>
    public async Task AcceptAsync(bool yours)
    {
        IReadOnlyList<ConflictRow> chosen = Chosen;
        if (chosen.Count > 0)
        {
            Say(null);
            Say((await vcs.AcceptAsync([.. chosen.Select(r => r.Conflict)], yours)).Problem);
        }
    }

    /// <summary>Merge...: the merge window on the file chosen, done once it closes; one with nothing to merge line by line said
    /// so here (<see cref="Say"/>), by what opens it, as several chosen are.</summary>
    public async Task MergeAsync()
    {
        if (Chosen.Count > 1)
        {
            Say(VcsWords.MergesOneFile);
        }
        else if (Chosen is [{ } row] && !vcs.IsBusy)
        {
            Say(null);
            await merge(row.Conflict);
        }
    }

    /// <summary>Lists the conflicts as git has them now, the chosen files still chosen; none left, the dialog is done.</summary>
    private void Fill()
    {
        if (vcs.Conflicts.Count == 0)
        {
            Close();
            return;
        }
        ConflictSides sides = vcs.Sides;
        ShownWords.Set(description, TextBlock.TextProperty, sides.Description);
        ShownWords.Set(yoursColumn, TextBlock.TextProperty, sides.YoursColumn);
        ShownWords.Set(theirsColumn, TextBlock.TextProperty, sides.TheirsColumn);
        HashSet<string> chosen = [.. Chosen.Select(r => r.Conflict.Path)];
        filling = true;
        rows.Clear();
        foreach (GitConflict conflict in vcs.Conflicts.OrderBy(c => c.Path, NameOrder.Instance))
        {
            string folder = vcs.Repository is { } repository ? ChangedFileRow.Folder(repository.Relative(conflict.Path)) : string.Empty;
            rows.Add(new ConflictRow(conflict, folder, Change(sides.YoursHas(conflict)), Change(sides.TheirsHas(conflict))));
        }
        Chosen = [.. rows.Where(r => chosen.Contains(r.Conflict.Path))];
        if (Chosen.Count == 0)
        {
            list.SelectedIndex = 0;
        }
        filling = false;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool any = Chosen.Count > 0 && !vcs.IsBusy;
        acceptYours.IsEnabled = any;
        acceptTheirs.IsEnabled = any;
        mergeButton.IsEnabled = any && Chosen is [{ CanMerge: true }];
    }

    /// <summary>A row for whichever file in conflict the list hands its container: its icon, its name in the conflicted
    /// colour, its folder, and what yours and theirs did to it.</summary>
    private static Control Row()
    {
        RowIcon icon = new() { Margin = new Thickness(0, 0, Gaps.Small, 0), [DockPanel.DockProperty] = Dock.Left };
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, [DockPanel.DockProperty] = Dock.Left };
        name.Bind(TextBlock.ForegroundProperty, name.GetResourceObservable(TokenKeys.Vcs_File_Conflicted));
        TextBlock folder = ListRow.BesideText(path: true);
        // The file narrows to its column, its folder giving way first, rather than running into what the sides did.
        DockPanel file = new() { Margin = new Thickness(CellInset, 0, 0, 0), Children = { icon, name, folder } };
        TextBlock yours = Status(1);
        TextBlock theirs = Status(2);
        Grid line = new() { ColumnDefinitions = new ColumnDefinitions(ColumnWidths), Height = ListRow.Height, Children = { file, yours, theirs } };
        return line.Showing<ConflictRow>(row =>
        {
            icon.DataKey = Explorer.FileIcons.FileKey(row.Conflict.Path);
            icon.ForegroundKey = Explorer.FileIcons.FileBrushKey(row.Conflict.Path);
            name.Text = row.Conflict.Name;
            folder.Text = row.Folder;
            yours.Text = row.Yours;
            theirs.Text = row.Theirs;
        });

        static TextBlock Status(int column)
        {
            TextBlock status = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(CellInset, 0, 0, 0) };
            Grid.SetColumn(status, column);
            return status;
        }
    }

    /// <summary>What a side did to a file in conflict, as its column says it.</summary>
    private static string Change(bool has) => (has ? VcsWords.ChangeModified : VcsWords.ChangeDeleted).Shown;

    private static Button ActionButton(Words label, Func<Task> run)
    {
        // The column's buttons one width, the widest's.
        Button button = new() { [ShownWords.ContentProperty] = label, MinWidth = 120, HorizontalAlignment = HorizontalAlignment.Stretch };
        button.Click += (_, _) => IdeErrors.Observe(run());
        return button;
    }
}
