using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>The Pull Members Up and Push Members Down dialogs: the base type to pull up to, or the inheritors to push
/// down to, and the class's members in a table of which go and which are made abstract where they stay (in the base
/// type pulled up to, or the class pushed down from), none of them chosen at first.</summary>
public sealed class MembersMoveDialog : RefactoringDialog
{
    private const string Columns = "*,120";

    private readonly bool up;
    private readonly Hierarchy hierarchy;
    private readonly Func<string, IReadOnlyList<string>, IReadOnlyList<string>, Task<Words?>> make;
    private readonly List<(Member Member, CheckBox Moved, CheckBox Abstract)> members = [];
    private readonly List<CheckChoice> inheritors;
    private readonly ListBox? inheritorList;

    private MembersMoveDialog(Hierarchy hierarchy, bool up, Func<string, IReadOnlyList<string>, IReadOnlyList<string>, Task<Words?>> make)
        : base((up ? ActionTitles.PullMembersUp : ActionTitles.PushMembersDown).TrimmedEnd('…'), up ? AssistWords.SelectBaseAndMembers : AssistWords.ChooseInheritors,
            up ? AssistWords.PullMembersUpAbout(Words.Verbatim(hierarchy.Type)) : AssistWords.PushMembersDownAbout(Words.Verbatim(hierarchy.Type)),
            DialogWidths.Form)
    {
        this.up = up;
        this.hierarchy = hierarchy;
        this.make = make;
        inheritors = [.. hierarchy.Derived.Select(type => new CheckChoice(type.Text, Words.Verbatim(string.Empty), chosen: true, type))];
        BaseBox = new FormDropDown();
        foreach (Member type in hierarchy.Bases)
        {
            BaseBox.Items.Add(type.Text);
        }
        BaseBox.SelectedIndex = hierarchy.Bases.Count > 0 ? 0 : -1;
        BaseBox.SelectionChanged += (_, _) => Changed();

        StackPanel options = new() { Spacing = FormRows.Between };
        if (up)
        {
            options.Children.Add(Row(AssistWords.BaseType, BaseBox));
        }
        else
        {
            inheritorList = CheckList(inheritors, out Control list, highest: 160);
            options.Children.Add(Row(AssistWords.Inheritors, list, top: true));
        }

        ColumnTitles titles = ColumnTitles.Of(Columns, [AssistWords.Members, AssistWords.MakeAbstract]);
        StackPanel rows = new() { Margin = new Thickness(0, Gaps.Tight), Spacing = Gaps.Hair };
        foreach (Member member in hierarchy.Members)
        {
            CheckBox moved = new() { Content = member.Text, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
            CheckBox made = new() { Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
            made[ShownWords.NameProperty] = AssistWords.MakeMemberAbstract(Words.Verbatim(member.Text));
            moved.IsCheckedChanged += (_, _) => Changed();
            made.IsCheckedChanged += (_, _) => Changed();
            Grid.SetColumn(made, 1);
            Grid row = new() { ColumnDefinitions = new ColumnDefinitions(Columns) };
            row.Children.Add(moved);
            row.Children.Add(made);
            members.Add((member, moved, made));
            rows.Children.Add(row);
        }
        Border tableFrame = new()
        {
            Classes = { StyleClasses.Framed },
            ClipToBounds = true,
            Child = new DockPanel { Children = { titles, new ScrollViewer { Content = rows, MaxHeight = 260, MinHeight = 100 } } },
        };
        options.Children.Add(Row(up ? AssistWords.MembersToPullUp : AssistWords.MembersToPushDown, tableFrame, top: true));
        Options = options;
        Changed();
        FocusOnOpen(up ? BaseBox : members.Count > 0 ? members[0].Moved : NextButton);
    }

    public static MembersMoveDialog PullUp(Hierarchy hierarchy, Func<string, IReadOnlyList<string>, IReadOnlyList<string>, Task<Words?>> make) => new(hierarchy, up: true, make);

    public static MembersMoveDialog PushDown(Hierarchy hierarchy, Func<string, IReadOnlyList<string>, IReadOnlyList<string>, Task<Words?>> make) => new(hierarchy, up: false, make);

    /// <summary>The base type pulled up to, for Pull Members Up.</summary>
    public ComboBox BaseBox { get; }

    /// <summary>Each member offered, by how it reads, with its check boxes: whether it goes, and whether it is made abstract.</summary>
    public IReadOnlyList<(string Text, CheckBox Moved, CheckBox Abstract)> Members => [.. members.Select(m => (m.Member.Text, m.Moved, m.Abstract))];

    /// <summary>The classes pushed down to, for Push Members Down, and whether each is checked.</summary>
    public IReadOnlyList<(string Text, bool Chosen)> Inheritors => [.. inheritors.Select(i => (i.Name, i.IsChosen))];

    /// <summary>The check box of the inheritor offered at <paramref name="at"/>, in sight, for a click; null for Pull Members Up.</summary>
    public CheckBox? InheritorBox(int at) => inheritorList is null ? null : CheckRows.BoxOf(inheritorList, at);

    protected override Words? Check()
    {
        bool intoInterface = up && BaseBox.SelectedIndex >= 0 && hierarchy.Bases[BaseBox.SelectedIndex].Kind == "interface";
        foreach ((Member member, CheckBox moved, CheckBox made) in members)
        {
            // An interface declares what is pulled up; a field has no abstract form.
            made.IsEnabled = moved.IsChecked == true && !intoInterface && member.Kind != "field";
            if (!made.IsEnabled && made.IsChecked == true)
            {
                made.IsChecked = false;
            }
        }
        return Checked((up ? null : RefactoringChecks.WhyNotInheritors(inheritors.Count(i => i.IsChosen), hierarchy.Type))
            ?? RefactoringChecks.WhyNotMembersMoved(members.Count(m => m.Moved.IsChecked == true), up));
    }

    protected override Task<Words?> MakeAsync()
    {
        string target = up
            ? hierarchy.Bases[Math.Max(0, BaseBox.SelectedIndex)].Id
            : string.Join("\n", inheritors.Where(i => i.IsChosen).Select(i => ((Member)i.Value).Id));
        return make(target, [.. members.Where(m => m.Moved.IsChecked == true).Select(m => m.Member.Id)],
            [.. members.Where(m => m.Moved.IsChecked == true && m.Abstract.IsChecked == true).Select(m => m.Member.Id)]);
    }
}
