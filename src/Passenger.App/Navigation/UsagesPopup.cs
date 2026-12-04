using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;

namespace Passenger.App.Navigation;

/// <summary>Show Usages: a symbol's usages under the caret, its declaration first and those in generated code last, each
/// its file and line (the file told apart from another of its name, <see cref="Workspace.NamesApart"/>) with its line of
/// code (the usage in bold) and what it does there, narrowed as a file's name or code is typed, with what the search went
/// without above them; Up and Down move, Enter or a double-click goes to one, Escape leaves, and Open in Find Window (or
/// Find Usages' keys) lists them in the Find window instead.</summary>
public sealed class UsagesPopup : SearchPopup<Usage>
{
    private readonly IReadOnlyList<Usage> all;
    private readonly string? note;

    /// <summary>What tells each usage's file apart from another of its name among them, by its path.</summary>
    private readonly IReadOnlyDictionary<string, string> apart;

    public UsagesPopup(Words title, IReadOnlyList<Usage> usages, string? note)
        : base(usages.Count(u => u.Generated) is > 0 and int made ? NavigationWords.UsagesGenerated(title, usages.Count, made) : NavigationWords.Usages(title, usages.Count),
            NavigationWords.UsagesPlaceholder, PopupFrame.Wide)
    {
        all = [.. usages.OrderBy(u => u.Generated).ThenBy(u => u.Kind == UsageKind.Declaration ? 0 : 1).ThenBy(u => u.Path, StringComparer.Ordinal).ThenBy(u => u.Line).ThenBy(u => u.Column)];
        Dictionary<string, string> projects = all.DistinctBy(u => u.Path).ToDictionary(u => u.Path, u => u.Project, PathNames.Comparer);
        apart = Workspace.NamesApart.OfEach(projects.Keys, path => projects.GetValueOrDefault(path));
        this.note = note;
        FindWindow = new Button { Classes = { StyleClasses.Link, StyleClasses.Caption }, [ShownWords.ContentProperty] = NavigationWords.OpenInFindWindow, VerticalAlignment = VerticalAlignment.Center };
        FindWindow.Click += (_, _) => FindWindowRequested?.Invoke(this, EventArgs.Empty);
        AddToHeading(FindWindow);
        QueryChanged();
    }

    /// <summary>The link that lists the usages in the Find window.</summary>
    public Button FindWindow { get; }

    /// <summary>The usages asked for in the Find window, by the link or Find Usages' keys.</summary>
    public event EventHandler? FindWindowRequested;

    protected override void QueryChanged()
    {
        string typed = Query.Trim();
        Show([.. all.Where(u => typed.Length == 0 || Path.GetFileName(u.Path).Contains(typed, StringComparison.OrdinalIgnoreCase)
            || u.LineText.Contains(typed, StringComparison.OrdinalIgnoreCase))], NavigationWords.NoUsagesMatch);
        if (note is not null && Rows.Count > 0)
        {
            Say(note);
        }
    }

    protected override bool TakesKey(KeyEventArgs e)
    {
        if (!AppActions.Presses(AppActions.FindUsages, e))
        {
            return false;
        }
        FindWindowRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>A usage's row: its file's icon, name and line, its line of code with the usage in bold, and what it does
    /// there at the right, muted.</summary>
    protected override Control Row()
    {
        RowIcon icon = new() { Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
        TextBlock place = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Wide, 0) };
        TextBlock code = new() { Classes = { StyleClasses.Code }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock kind = ListRow.DetailText();
        DockPanel row = new() { Height = ListRow.Height, Margin = ListRow.Inset };
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(place, Dock.Left);
        row.Children.Add(icon);
        row.Children.Add(place);
        row.Children.Add(kind);
        row.Children.Add(code);
        return row.Showing<Usage>(usage =>
        {
            icon.DataKey = Explorer.FileIcons.FileKey(usage.Path);
            icon.ForegroundKey = Explorer.FileIcons.FileBrushKey(usage.Path);
            ShownWords.Set(place, TextBlock.TextProperty, Placed(usage));
            ShownWords.Set(kind, TextBlock.TextProperty, !usage.Generated ? KindOf(usage.Kind) : KindOf(usage.Kind) is { IsEmpty: false } does ? NavigationWords.KindInGenerated(does) : NavigationWords.InGenerated);
            ShownWords.Set(row, ToolTip.TipProperty, Words.Verbatim(usage.Path));
            code.Inlines = Code(usage);
        });
    }

    /// <summary>A usage's file and line ("Program.cs:4"), with what tells its file apart from another of its name among them
    /// ("Program.cs:4 (Shop.Web)").</summary>
    private Words Placed(Usage usage)
    {
        Words place = Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(usage.Path)}:{usage.Line + 1}"));
        return apart.TryGetValue(usage.Path, out string? told) ? Editors.EditorWords.FileToldApart(place, Words.Verbatim(told)) : place;
    }

    /// <summary>A usage's line without its indent, the usage itself in bold.</summary>
    private static InlineCollection Code(Usage usage)
    {
        string line = usage.LineText.TrimEnd();
        int indent = line.Length - line.TrimStart().Length;
        int start = Math.Clamp(usage.Column, indent, line.Length);
        int end = Math.Clamp(usage.Column + usage.Length, start, line.Length);
        InlineCollection inlines = [new Avalonia.Controls.Documents.Run(line[indent..start])];
        if (end > start)
        {
            inlines.Add(new Avalonia.Controls.Documents.Run(line[start..end]) { FontWeight = FontWeight.Bold });
        }
        inlines.Add(new Avalonia.Controls.Documents.Run(line[end..]));
        return inlines;
    }

    /// <summary>What a usage does where it is, in the Find window's words for its groups.</summary>
    private static Words KindOf(UsageKind kind) => kind switch
    {
        UsageKind.Declaration => SharedWords.UsageDeclaration,
        UsageKind.Write => SharedWords.UsageWrite,
        UsageKind.Read => SharedWords.UsageRead,
        UsageKind.Invocation => SharedWords.UsageInvocation,
        UsageKind.Import => SharedWords.UsageImport,
        _ => Words.Verbatim(string.Empty),
    };
}
