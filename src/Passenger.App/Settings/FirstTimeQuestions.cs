using Avalonia.Controls;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>A window's first-time questions (<see cref="FirstTimeQuestion"/>): each asked the first time it matters in its
/// scope, the repository of the window's folder or Passenger's state, over what it is about (<see cref="QuestionPlace"/>),
/// and never again there once asked, answered or not (<see cref="UnpromptedQuestion"/>), as that scope's state keeps
/// (<see cref="FirstTimeAnswersState"/>); its answer the setting Settings shows, or what its Yes did. Never in a window
/// nobody sees, nor for an agent's call, which waits for the person's own first time. A UI-thread object.</summary>
/// <param name="store">The store the window keeps its state in; null for one keeping none, which reads the answers kept in
/// <paramref name="stateFolder"/> with nothing written there, and holds those given in memory.</param>
public sealed class FirstTimeQuestions(Func<StateStore?> store, Func<string> stateFolder, Func<bool> unseen, Func<AppSettings> settings, Action<AppSettings> apply) : IDisposable
{
    /// <summary>The repository top the window's folder is in, and its answers, held in the store they are kept in while the
    /// window has the folder; in none where the window keeps no state.</summary>
    private (string Top, StateDocument<FirstTimeAnswersState> Answers, StateStore? Held)? repository;

    /// <summary>Passenger's own answers, for a window keeping no state.</summary>
    private StateDocument<FirstTimeAnswersState>? unkept;

    /// <summary>Counts the folders opened, so an opening overtaken by the next lands nothing.</summary>
    private int opened;

    /// <summary>The window's question showing now; null with none, or one of another window's.</summary>
    private (FirstTimeQuestion Question, QuestionPlace Place, UnpromptedQuestion Shown)? showing;

    /// <summary>An answer was given or changed, in this window or its Settings.</summary>
    public event EventHandler<FirstTimeQuestion>? Changed;

    /// <summary>The person said no to a question, which left everything as it was.</summary>
    public event EventHandler<FirstTimeQuestion>? Declined;

    /// <summary>The way to a question's page in Settings was taken.</summary>
    public event EventHandler<FirstTimeQuestion>? Opened;

    /// <summary>The top of the repository whose answers the window keeps, its folder's own where it is in none; null with no folder.</summary>
    public string? Repository => repository?.Top;

    /// <summary>The window's folder's repository, its answers read off the window's thread; the one before let go.</summary>
    public async Task OpenAsync(string? folder)
    {
        UiThread.Check();
        LetGo();
        int opening = ++opened;
        if (folder is null)
        {
            return;
        }
        string top = await BackgroundWork.Run(() => PassengerFolder.TopOf(folder));
        if (opening != opened)
        {
            return;
        }
        StateStore? held = store();
        string root = stateFolder();
        StateDocument<FirstTimeAnswersState> answers = held is null ? await BackgroundWork.Run(() => ProjectState.AnswersUnwritten(root, top))
            : (await held.HoldAsync(top)).FirstTimeAnswers;
        if (opening != opened)
        {
            held?.LetGo(top);
            return;
        }
        repository = (top, answers, held);
        await answers.ValueAsync();
        foreach (FirstTimeQuestion question in Declared.Questions.Where(q => q.Scope == QuestionScope.Repository))
        {
            Changed?.Invoke(this, question);
        }
    }

    /// <summary>The answer a question that keeps its own was given in its scope; null where none was, or the window has no
    /// folder for a repository's.</summary>
    public bool? Answered(FirstTimeQuestion question)
    {
        UiThread.Check();
        return Of(question)?.Value.Answers.TryGetValue(question.Id, out bool answer) == true ? answer : null;
    }

    /// <summary>Whether the question was asked in its scope, whatever the answer was, none among them.</summary>
    public bool WasAsked(FirstTimeQuestion question) =>
        Answered(question) is not null || Of(question)?.Value.Asked.Contains(question.Id, StringComparer.Ordinal) == true;

    /// <summary>What the question stands at: its setting's value, else its answer, else its value until answered.</summary>
    public bool IsOn(FirstTimeQuestion question) => question.Setting?.Of(settings()) ?? Answered(question) ?? question.Default;

    /// <summary>Keeps an answer in the question's scope, as the question, its row in Settings or its action gives it.</summary>
    public void Set(FirstTimeQuestion question, bool on)
    {
        UiThread.Check();
        if (!question.KeepsAnswer || Of(question) is not { } answers || Answered(question) == on)
        {
            return;
        }
        answers.Set(answers.Value with { Answers = new(answers.Value.Answers, StringComparer.Ordinal) { [question.Id] = on } });
        Leave(question);
        Changed?.Invoke(this, question);
    }

    /// <summary>Whether the question would be shown now: it was not asked in its scope, no question shows, its setting is not
    /// on, the window is one the person sees and no agent's call asks it.</summary>
    public bool WouldAsk(FirstTimeQuestion question) =>
        !unseen() && !AgentAsks.Beside && !AgentAsks.Inputting && Of(question) is not null && !WasAsked(question) && !UnpromptedQuestion.IsInTheWay
        && question.Setting?.Of(settings()) != true;

    /// <summary>Asks the question at <paramref name="place"/> in <paramref name="owner"/> where it <see cref="WouldAsk"/> and
    /// the place is in sight, in words of its moment's own where <paramref name="asked"/> gives them; true where it is shown
    /// now. Its answer is kept as it is given, a Yes then doing <paramref name="yes"/>. One asked already that still stands
    /// unanswered goes, its moment having come again.</summary>
    public bool Ask(FirstTimeQuestion question, Window owner, QuestionPlace place, Words? asked = null, Func<Task>? yes = null)
    {
        UiThread.Check();
        Leave(question);
        if (!WouldAsk(question) || !place.IsInSight)
        {
            return false;
        }
        place.Ask(asked ?? question.Asked, question.Yes, question.No, Answer, question.Page is null ? null : () => Opened?.Invoke(this, question));
        showing = (question, place, UnpromptedQuestion.Show(place, owner, () => Keep(question)));
        return true;

        void Answer(bool answer)
        {
            UnpromptedQuestion? shown = showing?.Shown;
            showing = null;
            shown?.Gone();
            if (question.KeepsAnswer)
            {
                Set(question, answer);
            }
            else if (answer && question.Setting is { } setting)
            {
                apply(setting.With(settings(), true));
            }
            if (!question.KeepsAnswer)
            {
                Changed?.Invoke(this, question);
            }
            if (!answer)
            {
                Declined?.Invoke(this, question);
            }
            else if (yes is not null)
            {
                IdeErrors.Observe(yes());
            }
        }
    }

    /// <summary>The question showing now taken away unanswered, where it is this one: what it is about is over.</summary>
    public void Leave(FirstTimeQuestion question)
    {
        if (showing is { } now && now.Question == question)
        {
            showing = null;
            now.Shown.TakeBack();
        }
    }

    /// <summary>The question kept as asked in its scope.</summary>
    private void Keep(FirstTimeQuestion question)
    {
        if (Of(question) is { } answers && !WasAsked(question))
        {
            answers.Set(answers.Value with { Asked = [.. answers.Value.Asked, question.Id] });
        }
    }

    /// <summary>Where the question shows now; null while it does not.</summary>
    public QuestionPlace? Showing(FirstTimeQuestion question) =>
        showing is { } now && now.Question == question && now.Shown == UnpromptedQuestion.Showing ? now.Place : null;

    /// <summary>Where the question's answer is kept: its repository's top folder's state, or Passenger's.</summary>
    private StateDocument<FirstTimeAnswersState>? Of(FirstTimeQuestion question) =>
        question.Scope == QuestionScope.Repository ? repository?.Answers
            : store()?.FirstTimeAnswers ?? (unkept ??= new(System.IO.Path.Combine(stateFolder(), ProjectState.FirstTimeAnswersFile), unwritten: true));

    private void LetGo()
    {
        if (showing is { } now)
        {
            showing = null;
            now.Shown.TakeBack();
        }
        if (repository is { } was)
        {
            repository = null;
            was.Held?.LetGo(was.Top);
        }
    }

    public void Dispose() => LetGo();
}
