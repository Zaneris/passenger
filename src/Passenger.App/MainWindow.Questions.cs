using Passenger.App.Settings;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The window's first-time questions (<see cref="FirstTimeQuestions"/>), each asked at its moment over what it is
/// about: continuous testing over the results of the person's first run of tests in a repository, Reformat on save as they
/// first reformat a C# file there by hand, Hot Reload over the console of a program running without it as they first save
/// what it runs, and Godot's script editor as the first Godot project opens (<see cref="OfferGodotEditor()"/>). None is
/// asked of a setting the repository's own settings or the file's .editorconfig decide.</summary>
public partial class MainWindow
{
    private FirstTimeQuestions? questions;

    /// <summary>The window's first-time questions, each asked once in its scope.</summary>
    public FirstTimeQuestions Questions => questions ??= MakeQuestions();

    /// <summary>Where a question about the folder or its files stands: over the window's middle.</summary>
    private QuestionPlace? middleQuestion;

    private QuestionPlace MiddleQuestion => middleQuestion ??= new QuestionPlace(QuestionBanner);

    private FirstTimeQuestions MakeQuestions()
    {
        FirstTimeQuestions made = new(() => keepsWorkspace ? Store() : null, () => StateFolder, () => Unseen, () => settings, ApplySettings);
        made.Changed += (_, question) =>
        {
            if (question == Declared.ContinuousTesting)
            {
                session.Continuous.Turn(made.IsOn(question));
            }
        };
        made.Declined += (_, question) => SayWhereItStays(question);
        made.Opened += (_, question) => ShowSettings().Page = question.Page!;
        // A question goes with its window; one whose window keeps state has let go of it by then.
        Closed += (_, _) => made.Dispose();
        return made;
    }

    /// <summary>A question said no to does not come again, so the status bar names where it stays: its page of Settings, or
    /// the action that does it later, a click going there.</summary>
    private void SayWhereItStays(FirstTimeQuestion question)
    {
        if ((question.Row ?? question.Setting?.Row) is { } row)
        {
            SayWhereItStays(SettingsDialog.PlaceOf(row.Page), row.Page);
        }
        else if (question.Later is { } later && actions?[later] is { Menus: [{ } place, ..] } action)
        {
            Say(SettingsWords.QuestionLeft(MainMenu.PlaceOf(place.Path, action.Title)), new StatusPlace(action.Title.TrimmedEnd('…').Uncapitalized(), () => Request(later)));
        }
    }

    private void SayWhereItStays(Words place, string page) =>
        Say(SettingsWords.QuestionLeft(place), new StatusPlace(SettingsWords.OpenPage(place), () => ShowSettings().Page = page));

    /// <summary>Whether a question's setting is not the person's to turn on here: the repository's own settings set it, or the
    /// .editorconfig of a file (<paramref name="conventions"/>) says over it.</summary>
    private bool Decided(FirstTimeQuestion question, Func<string, string?>? conventions = null) => question.Setting is { } setting
        && (repository?.Sets(setting.MemberPath) == true || (conventions is not null && setting.Row?.Over?.SetIn(conventions) is not null));

    /// <summary>The person's own run of tests came to its end: the first in the folder's repository asks, over its results,
    /// whether to test continuously.</summary>
    private void AskContinuousTesting() => Questions.Ask(Declared.ContinuousTesting, this, Bottom.Tests.Question);

    /// <summary>The person reformatted a whole C# file by hand: the first time in the folder's repository asks whether each
    /// save does.</summary>
    private void AskReformatOnSave(OpenDocument document)
    {
        if (document.Language == Languages.Language.CSharp && !Decided(Declared.SaveFormatting, key => document.Conventions[key]))
        {
            Questions.Ask(Declared.SaveFormatting, this, MiddleQuestion);
        }
    }

    /// <summary>The person saved C# that a program running without Hot Reload runs, which it does not show: the first time in
    /// the folder's repository asks, over its console, whether Run runs with it, a Yes running it again so.</summary>
    private void AskHotReload(IEnumerable<OpenDocument> saved)
    {
        if (Configuration is not { } chosen || !buildRun.IsRunningConfiguration(chosen.Name) || !session.RunProgram.IsRunning || buildRun.WatchesHotReload
            || !buildRun.ReachesHotReload(chosen) || Decided(Declared.RunWithHotReload))
        {
            return;
        }
        HashSet<string> run = Reached(chosen.Project);
        if (saved.Any(d => d.Language == Languages.Language.CSharp && !d.IsModified && session.ProjectOf(d.Path) is { } project && run.Contains(project.Path)))
        {
            Questions.Ask(Declared.RunWithHotReload, this, Bottom.Run.Question, yes: RerunAsync);
        }
    }

    /// <summary>A project and those it references, and theirs.</summary>
    private HashSet<string> Reached(string project)
    {
        HashSet<string> reached = new(PathNames.Comparer);
        Queue<string> next = new([project]);
        while (next.TryDequeue(out string? each))
        {
            if (reached.Add(each))
            {
                foreach (string reference in session.Workspace?.ReferencesOf(each) ?? [])
                {
                    next.Enqueue(reference);
                }
            }
        }
        return reached;
    }
}
