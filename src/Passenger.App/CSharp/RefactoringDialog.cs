using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.CSharp;

/// <summary>The frame of the refactoring dialogs: the refactoring's name in the title bar and over what it does, its
/// options, and Cancel and a button of that same name below, with why the options will not do beside them. The button makes
/// the refactoring with the options as they stand and closes the dialog with true once it is made; refused, the dialog
/// stays open saying why. Escape cancels.</summary>
public abstract class RefactoringDialog : IdeWindow
{
    private readonly TextBlock problem = new WrappingWords { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Wide, 0) };
    private readonly Decorator body = new();
    private bool running;

    protected RefactoringDialog(Words title, Words description, double width = DialogWidths.Form)
    {
        FormRows.Scope(this);
        this[ShownWords.TitleProperty] = title;
        DialogWidths.Fix(this, width);

        MakeButton = DialogFooter.Default(title);
        MakeButton.Click += (_, _) => IdeErrors.Observe(MakeNow());
        problem.Classes.Add(StyleClasses.Error);
        TextBlock about = new WrappingWords { [ShownWords.TextProperty] = description, Classes = { StyleClasses.Muted } };
        Content = DialogFooter.Headed(title, about, body, DialogFooter.OkCancel(MakeButton, () => Close(false), problem));
    }

    /// <summary>Makes the refactoring with the options as they stand.</summary>
    public Button MakeButton { get; }

    /// <summary>Why the options will not do, or why the refactoring was refused, in the person's language; empty when neither.</summary>
    public string Problem => problem.Text ?? string.Empty;

    /// <summary>The page's options, between its title and its buttons.</summary>
    protected Control? Options
    {
        get => body.Child;
        set => body.Child = value;
    }

    /// <summary>Why the options as they stand will not do, checked as they change; null when they will.</summary>
    protected abstract Words? Check();

    /// <summary>What <see cref="Check"/> has to say of what the person has finished writing: a part still being written is
    /// refused by the button alone until it is left.</summary>
    protected virtual Words? CheckWritten() => Check();

    /// <summary>The refactoring made with the options as they stand: null once it is, else why not.</summary>
    protected abstract Task<Words?> MakeAsync();

    /// <summary>Checks the options again, for a dialog whose options just changed: the button refuses them while they will not do,
    /// saying why once the person has had a hand in them (the options it opens with say nothing yet).</summary>
    protected void Changed()
    {
        Words? why = Check();
        Refuse(IsVisible && why is not null ? CheckWritten() : null);
        GreyMake(why);
    }

    private void Refuse(Words? why)
    {
        ShownWords.Set(problem, TextBlock.TextProperty, why);
        GreyMake(why);
    }

    /// <summary>The button greyed, saying why, while the options will not do or what it makes is under way.</summary>
    private void GreyMake(Words? why) => ToolButtons.Grey(MakeButton, why ?? (running ? Refusals.UnderWay : null));


    private async Task MakeNow()
    {
        if (running)
        {
            return;
        }
        if (Check() is { } wrong)
        {
            Refuse(wrong);
            return;
        }
        running = true;
        GreyMake(null);
        BackgroundWork.Begin();
        Words? refused;
        try
        {
            refused = await MakeAsync();
        }
        finally
        {
            running = false;
            BackgroundWork.End();
        }
        if (refused is null)
        {
            Close(true);
            return;
        }
        Refuse(refused);
    }

    /// <summary>A list of choices to check, as every list of check rows is (<see cref="CheckRows.List"/>): one stop of Tab,
    /// arrows within it, Space checking the chosen row and Enter making the refactoring; the options checked again as a
    /// choice changes, the list framed and scrolling past <paramref name="highest"/>, under its column's title where given.</summary>
    protected ListBox CheckList(IReadOnlyList<CheckChoice> choices, out Control framed, Words? title = null, double highest = 240)
    {
        ListBox list = CheckRows.List(choices, () => IdeErrors.Observe(MakeNow()));
        list.SelectedIndex = choices.Count > 0 ? 0 : -1;
        foreach (CheckChoice choice in choices)
        {
            choice.PropertyChanged += (_, _) => Changed();
        }
        Control rows = title is null ? list : new DockPanel { Children = { ColumnTitles.Of("*", [title]), list } };
        framed = new Border { Classes = { StyleClasses.Framed }, ClipToBounds = true, Child = rows, MaxHeight = highest };
        return list;
    }

    /// <summary>A label and what it names, a form's row (<see cref="FormRows"/>), the label at the top of a tall field.</summary>
    protected static Control Row(Words? label, Control editor, bool top = false) => FormRows.Of(label, editor, top);

    protected static TextBox Field(string text) => new() { Text = text };

    /// <summary>A check of Passenger's extension (<see cref="Passenger.Roslyn.Extension.RefactoringChecks"/>), by which the
    /// language server refuses the refactoring too, said in the person's language.</summary>
    protected static Words? Checked(Passenger.Roslyn.Extension.Wording? why) => why?.Said;
}
