using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>A configuration with those it names to run before it starts and after it ends (<see
/// cref="RunConfiguration.Before"/>, <see cref="RunConfiguration.After"/>), each with its own in turn.</summary>
public sealed record RunStep(RunConfiguration Configuration, IReadOnlyList<RunStep> Before, IReadOnlyList<RunStep> After)
{
    /// <summary>Every step run before it, or after it, in the order they run, each with its own around it.</summary>
    public static IEnumerable<RunStep> InOrder(IEnumerable<RunStep> steps) => steps.SelectMany(s => (IEnumerable<RunStep>)[.. InOrder(s.Before), s, .. InOrder(s.After)]);
}

/// <summary>Works out what a configuration runs before and after itself, from the names it and those name.</summary>
public static class RunSteps
{
    /// <summary>A configuration with its steps among <paramref name="all"/>, or why it can't start with them: it names one that
    /// is not there, one that is not a program of this machine that ends or cannot run here, or comes to run itself.</summary>
    public static (RunStep? Step, Words? Problem) Of(RunConfiguration chosen, IReadOnlyList<RunConfiguration> all, IReadOnlyList<ProjectModel> projects)
    {
        List<string> way = [];
        Words? problem = null;
        RunStep? made = Made(chosen);
        return problem is null ? (made, null) : (null, problem);

        RunStep? Made(RunConfiguration each)
        {
            way.Add(each.Name);
            RunStep step = new(each, Named(each.Before), Named(each.After));
            way.RemoveAt(way.Count - 1);
            return step;
        }

        List<RunStep> Named(List<string> names)
        {
            List<RunStep> steps = [];
            foreach (string name in names)
            {
                RunConfiguration? found = all.FirstOrDefault(c => Same(c.Name, name));
                if (problem is not null)
                {
                    break;
                }
                int round = way.FindIndex(w => Same(w, name));
                problem = round >= 0 ? LaunchWords.StepsGoRound(Words.Verbatim(string.Join(" → ", [.. way[round..], name])))
                    : found is null ? LaunchWords.StepGone(name)
                    : found.IsOneProgram ? found.WhyNotHere(projects) is { } why ? LaunchWords.CannotRunHere(name, why) : null
                    : LaunchWords.StepNotOneProgram(name);
                if (problem is null && Made(found!) is { } step)
                {
                    steps.Add(step);
                }
            }
            return steps;
        }
    }

    /// <summary>Whether two names are one configuration's, as the list tells them apart.</summary>
    public static bool Same(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
}
