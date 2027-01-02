using Avalonia.Automation;
using Avalonia.Controls;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Asks before something is done: what happens, what it happens to when there is a list of it (Rollback's files),
/// the button that does it and the one that does not (Cancel, or a choice of its own, as the Android licences' Decline),
/// and, where it offers one, Don't ask again; closing with whether the person agreed. Escape answers no, and Enter as
/// <see cref="Lasting"/> says, which every question declares.</summary>
public sealed class ConfirmDialog : IdeWindow
{
    private readonly Button confirm;
    private readonly Button cancel;
    private readonly CheckBox? notAgain;
    private readonly Words title;
    private bool lasting;
    private bool enterAgrees = true;

    /// <param name="notAgainHere">Don't ask again's words where the answer holds for less than Settings keeps (a console).</param>
    public ConfirmDialog(Words title, Words text, Words yes, Words? no = null, Control? detail = null, bool offersNotAgain = false, Words? notAgainHere = null)
    {
        this.title = title;
        confirm = DialogFooter.Default(yes);
        confirm.Click += (_, _) => Answer(true);
        cancel = DialogFooter.Cancel(() => Answer(false), no);
        notAgain = offersNotAgain || notAgainHere is not null ? DialogFooter.DontAskAgain(notAgainHere) : null;
        TextBlock words = DialogFooter.Paragraph(text);
        if (detail is TextBox box)
        {
            // A box the question asks a value in (a migration's name, an AppHost parameter's) is heard by the question.
            AutomationProperties.SetLabeledBy(box, words);
        }
        DialogFooter.Question(this, title, [words, .. detail is null ? [] : new[] { detail }],
            DialogFooter.Of(confirm, cancel), notAgain);
    }

    /// <summary>Whether Don't ask again is ticked, which the asker keeps only as the person agrees, never on a Cancel.</summary>
    public bool NotAgain => notAgain?.IsChecked == true;

    /// <summary>Whether what it agrees to lasts, no Undo taking it back (a hard reset, a force push, a remote's branch
    /// deleted): Cancel is then its default, Enter cancelling, so neither a stray Enter nor a key meant for something else
    /// does it, which takes a click or its button's Space. A question whose action Undo takes back (a delete to the Trash,
    /// a stash dropped, one command of global undo) has its action the default. Every question says which (UiRulesTests).</summary>
    public required bool Lasting
    {
        get => lasting;
        init
        {
            lasting = value;
            Defaults();
        }
    }

    /// <summary>Whether Enter answers it, as it does a question the person's own action asked; never one that came on its
    /// own (an agent's), which a key meant for something else must not answer.</summary>
    public bool EnterAgrees
    {
        get => enterAgrees;
        init
        {
            enterAgrees = value;
            Defaults();
        }
    }

    /// <summary>The button Enter clicks, where Enter answers, and the one in the accent: the action, or Cancel for an
    /// action that lasts. Their order stays the platform's (<see cref="DialogFooter.Of"/>).</summary>
    private void Defaults()
    {
        confirm.IsDefault = enterAgrees && !lasting;
        cancel.IsDefault = enterAgrees && lasting;
        // Where Enter must not agree, the keys open on what does not.
        FirstKeys = enterAgrees ? null : cancel;
        confirm.Classes.Set(StyleClasses.Primary, !lasting);
        cancel.Classes.Set(StyleClasses.Primary, lasting);
    }

    /// <summary>Whether the person agreed, once they answered: what a question shown without waiting on it reads as it
    /// closes.</summary>
    public bool? Answered { get; private set; }

    /// <summary>Why only the person answers it (an install's, a change of their shell's), which no agent's input reaches
    /// (<see cref="MainWindow.KeptFromAgents"/>); null for a question an agent's input may answer.</summary>
    public Words? PersonsAlone { get; init; }

    /// <summary>Asks over <paramref name="owner"/>, the one way a question is shown, answered without it where nobody is there
    /// (<see cref="WithNobody"/>).</summary>
    public async Task<bool> AskAsync(Window owner)
    {
        if (WithNobody(title, Lasting, PersonsAlone) is not { } agreed)
        {
            return await ShowDialog<bool>(owner);
        }
        Answered = agreed;
        Close();
        return agreed;
    }

    /// <summary>The answer to a question an agent's action asks in a Passenger of its own, where nobody is there to give one; null
    /// where somebody is. The action is its asking, so what Undo takes back is agreed to, while what only the person answers and
    /// what is lost for good is refused, the agent told why.</summary>
    public static bool? WithNobody(Words title, bool loses, Words? personsAlone)
    {
        if (ActionWork.Heard is not { Nobody: true } heard)
        {
            return null;
        }
        if ((personsAlone ?? (loses ? Refusals.NobodyToAgree : null)) is not { } why)
        {
            return true;
        }
        heard.Refuse(title, why);
        return false;
    }

    /// <summary>The answer, which an agent's input never gives to a question only the person answers
    /// (<see cref="AgentAsks.PersonsAlone"/>): it stays asking.</summary>
    private void Answer(bool agreed)
    {
        if (PersonsAlone is { } why && AgentAsks.PersonsAlone(why))
        {
            return;
        }
        Answered = agreed;
        Close(agreed);
    }
}
