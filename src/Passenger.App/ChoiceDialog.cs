using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Asks which of several ways to go on: what each does, a button for each and Cancel after them
/// (DialogFooter.Listed), a way that cannot be taken greyed saying why, what it applies to under the question where it
/// says (a checkout's files), and, where it offers one, Don't ask again; closing with the button chosen (its words, as
/// given), or null for Cancel. Escape cancels.</summary>
public sealed class ChoiceDialog : IdeWindow
{
    private readonly CheckBox? notAgain;
    private readonly IReadOnlyList<Button> answers;

    /// <summary>Asks in words said in the person's language, closing with the Words of the button chosen, or null.</summary>
    /// <param name="chosen">The choice Enter takes, or null for Cancel.</param>
    /// <param name="refused">Why each way that cannot be taken cannot, by its words.</param>
    public ChoiceDialog(Words title, Words text, IReadOnlyList<Words> choices, Words? chosen, bool offersNotAgain = false, IReadOnlyList<Control>? detail = null,
        IReadOnlyDictionary<Words, Words>? refused = null)
        : this(title, text, [.. choices.Select(c => (c, (object)c, refused?.GetValueOrDefault(c)))], chosen, offersNotAgain, detail)
    {
    }

    private ChoiceDialog(Words title, Words text, IReadOnlyList<(Words Said, object Answer, Words? Refused)> choices, object? chosen, bool offersNotAgain,
        IReadOnlyList<Control>? detail)
    {
        List<Button> answers = [];
        this.answers = answers;
        foreach ((Words said, object answer, Words? refused) in choices)
        {
            Button button = new() { [ShownWords.ContentProperty] = said, IsDefault = answer.Equals(chosen) };
            button.Click += (_, _) =>
            {
                Answered = answer as Words;
                Close(answer);
            };
            ToolButtons.Grey(button, refused);
            answers.Add(button);
        }
        Button cancel = DialogFooter.Cancel(() => Close(null));
        cancel.IsDefault = chosen is null;
        answers.Add(cancel);
        foreach (Button button in answers.Where(b => b.IsDefault))
        {
            button.Classes.Add(StyleClasses.Primary);
        }
        notAgain = offersNotAgain ? DialogFooter.DontAskAgain() : null;
        DialogFooter.Question(this, title, [DialogFooter.Paragraph(text), .. detail ?? []], DialogFooter.Listed([.. answers]), notAgain);
    }

    /// <summary>The way chosen, once one was: what a question shown without waiting on it reads as it closes.</summary>
    public Words? Answered { get; private set; }

    /// <summary>Whether Enter answers it, as it does a question the person's own action asked; never one that came on its own (an
    /// agent's), which a key meant for something else must not answer.</summary>
    public bool EnterAnswers
    {
        init
        {
            if (!value)
            {
                foreach (Button button in answers)
                {
                    button.IsDefault = false;
                }
                FirstKeys = answers[^1];
            }
        }
    }

    /// <summary>Whether Don't ask again is ticked, which the asker keeps only as a way on is chosen, never on a Cancel.</summary>
    public bool NotAgain => notAgain?.IsChecked == true;
}
