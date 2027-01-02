using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.App.Settings;

/// <summary>Where a first-time question's answer stands: for the repository a folder is in (keyed by the top of the
/// innermost work tree holding it, as its .passenger is, <see cref="State.PassengerFolder.TopOf"/>, a folder in none its
/// own), or for the whole of Passenger's state.</summary>
public enum QuestionScope
{
    Repository,
    State,
}

/// <summary>A choice Passenger asks the person about the first time it matters in its scope (<see cref="FirstTimeQuestions"/>),
/// declared once in <see cref="Declared"/>: its id, under which it is kept as asked, its scope, and the question as asked:
/// its words, and its two answers. Its answer is one of three: kept by the question itself, its value until answered
/// <see cref="Default"/> and its row in Settings <see cref="Row"/>; a setting (<see cref="Setting"/>), whose own row shows it;
/// or, with neither, what its Yes does where it is asked, as an action does later (<see cref="Later"/>).</summary>
public sealed record FirstTimeQuestion(string Id, QuestionScope Scope, Words Asked, Words Yes, Words No)
{
    /// <summary>The answer's value until it is given, where the question keeps it.</summary>
    public bool Default { get; init; }

    /// <summary>The row in Settings that shows and changes the answer, where the question keeps it.</summary>
    public SettingRow? Row { get; init; }

    /// <summary>The setting the answer is: Yes turns it on, No leaves it as it stands; asked only while it is off.</summary>
    public ToggleSetting? Setting { get; init; }

    /// <summary>The action that does what its Yes does whenever the person wants it, where no setting shows the answer.</summary>
    public string? Later { get; init; }

    /// <summary>The page in Settings that has its answer; null where only an action does (<see cref="Later"/>).</summary>
    public string? Page => (Row ?? Setting?.Row)?.Page;

    /// <summary>Whether the question keeps its answer itself, rather than in a setting or by what its Yes does.</summary>
    public bool KeepsAnswer => Row is not null;
}

/// <summary>The first-time questions answered in one scope: each kept answer by its question's id, and the ids of those asked
/// whose answer is a setting or an act: a repository's, kept in its top folder's state, or Passenger's own.</summary>
public sealed record FirstTimeAnswersState : IStateDocument<FirstTimeAnswersState>
{
    public Dictionary<string, bool> Answers { get; init; } = [];

    public List<string> Asked { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>The questions asked, each apart: two processes asking two questions keep both.</summary>
    public static IReadOnlyList<string> Sets { get; } = [nameof(Asked)];

    public FirstTimeAnswersState Clamped() => this with { Answers = Answers ?? [], Asked = Asked ?? [] };
}
