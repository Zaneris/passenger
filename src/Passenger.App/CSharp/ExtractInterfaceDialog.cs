using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>Extract Interface: the interface's name and the file it goes in, which follows the name until it is typed
/// in, and the type's members to give it, each checked to go, all of them at first.</summary>
public sealed class ExtractInterfaceDialog : RefactoringDialog
{
    private readonly Func<string, string, IReadOnlyList<string>, Task<Words?>> make;
    private readonly List<CheckChoice> members;
    private readonly ListBox memberList;
    private bool fileTyped;

    public ExtractInterfaceDialog(InterfaceSource source, Func<string, string, IReadOnlyList<string>, Task<Words?>> make)
        : base(ActionTitles.ExtractInterface.TrimmedEnd('…'), AssistWords.SelectBaseAndMembers, AssistWords.ExtractInterfaceAbout(Words.Verbatim(source.Type)))
    {
        this.make = make;
        NameBox = Field(source.Name);
        FileBox = Field(source.FileName);
        TypedText.Hear(NameBox, () =>
        {
            if (!fileTyped)
            {
                TypedText.Set(FileBox, $"{NameBox.Text?.Trim()}.cs");
            }
            Changed();
        });
        TypedText.Hear(FileBox, () =>
        {
            fileTyped = true;
            Changed();
        });
        members = [.. source.Members.Select(member => new CheckChoice(member.Text, Words.Verbatim(string.Empty), chosen: true, member))];
        memberList = CheckList(members, out Control listFrame, AssistWords.Members);
        SelectAllButton = new Button { [ShownWords.ContentProperty] = AssistWords.SelectAll };
        SelectNoneButton = new Button { [ShownWords.ContentProperty] = AssistWords.SelectNone };
        SelectAllButton.Click += (_, _) => Check(true);
        SelectNoneButton.Click += (_, _) => Check(false);

        Options = new StackPanel
        {
            Spacing = FormRows.Between,
            Children =
            {
                Row(AssistWords.InterfaceName, NameBox),
                Row(AssistWords.FileName, FileBox),
                Row(AssistWords.MembersToFormInterface, listFrame, top: true),
                Row(null, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { SelectAllButton, SelectNoneButton } }),
            },
        };
        Changed();
        FocusOnOpen(NameBox);
    }

    public TextBox NameBox { get; }

    public TextBox FileBox { get; }

    public Button SelectAllButton { get; }

    public Button SelectNoneButton { get; }

    /// <summary>Each member offered, by how it reads, and whether it is checked to go.</summary>
    public IReadOnlyList<(string Text, bool Chosen)> Members => [.. members.Select(m => (m.Name, m.IsChosen))];

    /// <summary>The check box of the member offered at <paramref name="at"/>, in sight, for a click.</summary>
    public CheckBox? MemberBox(int at) => CheckRows.BoxOf(memberList, at);

    protected override Words? Check() => Checked(RefactoringChecks.WhyNotInterfaceName(NameBox.Text?.Trim() ?? string.Empty)
        ?? RefactoringChecks.WhyNotFileName(FileBox.Text?.Trim() ?? string.Empty)
        ?? RefactoringChecks.WhyNotInterfaceMembers(members.Count(m => m.IsChosen)));

    protected override Task<Words?> MakeAsync() => make(NameBox.Text?.Trim() ?? string.Empty, FileBox.Text?.Trim() ?? string.Empty,
        [.. members.Where(m => m.IsChosen).Select(m => ((Member)m.Value).Id)]);

    private void Check(bool on)
    {
        foreach (CheckChoice member in members)
        {
            member.IsChosen = on;
        }
    }
}
