using Passenger.App.Bdd;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Workspace.Gherkin;

namespace Passenger.App.CSharp;

internal sealed partial class GherkinAssist
{
    /// <summary>A step's card: the definition binding it, with its documentation's summary, or why none binds it.</summary>
    public override async Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel)
    {
        if (!IsFeature(document) || Bdd is not { } bdd || await bdd.AnalysisAsync(document) is not { } analysis)
        {
            return false;
        }
        cancel.ThrowIfCancellationRequested();
        if (analysis.StepAt(offset) is not { } step)
        {
            return false;
        }
        if (!analysis.Matches.TryGetValue(step, out StepMatch? match))
        {
            card.AddText(analysis.Steps is null ? AssistWords.NoReqnrollProjectHolds : AssistWords.StepNotRead);
            return true;
        }
        switch (match.Status)
        {
            case MatchStatus.Defined:
                foreach (BoundStep bound in match.Bindings)
                {
                    card.AddCode(Words.Code($"[{bound.Binding.Kind}({(bound.Binding.Expression is { } expression ? CSharpLiterals.Quoted(expression) : string.Empty)})]\n{bound.Binding.Shown}"));
                    if (bound.Binding.Summary is { } summary)
                    {
                        card.AddText(Words.Verbatim(summary));
                    }
                }
                card.AddText(match.Bindings.Count > 1 ? BddWords.StepCardExamples : BddWords.StepCardBound(step.Kind.ToString()));
                break;
            case MatchStatus.Ambiguous:
                card.AddCode(Words.Verbatim(string.Join('\n', match.Bindings.Select(b => b.Binding.Shown))));
                card.AddText(BddWords.StepCardAmbiguous);
                break;
            default:
                card.AddText(match.Why is { } why ? BddWords.StepCardUnboundWhy(step.Kind.ToString(), why) : BddWords.StepCardUnbound(step.Kind.ToString()));
                break;
        }
        return true;
    }

    public override Task<Action?> DefinitionAsync(int offset) => GoToDeclarationAsync(context, navigation, offset, IsFeature);

    /// <summary>From a step, the definitions that bind it (every example's for an outline's); from a feature's, rule's,
    /// scenario's or examples' header or tags, the hooks that run for it; null in any other file.</summary>
    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (!IsFeature(document) || Bdd is not { } bdd || await bdd.AnalysisAsync(document) is not { } analysis)
        {
            return null;
        }
        if (analysis.StepAt(offset) is { } step)
        {
            if (!analysis.Matches.TryGetValue(step, out StepMatch? match) || match.Bindings.Count == 0)
            {
                return new Declared([], analysis.Steps is null ? AssistWords.NoStepDefinitionsRead : AssistWords.NoStepDefinitionBinds);
            }
            BoundStep[] placed = [.. match.Bindings.Where(b => b.Binding.MethodPlace is not null)];
            return new Declared([.. placed.Select(b => BddSource.PlaceOf(b.Binding.MethodPlace)!)], AssistWords.StepDefinitionInNoFile)
            {
                Names = [.. placed.Select(b => (Words?)Words.Verbatim(b.Binding.Shown))],
                Title = AssistWords.StepDefinitions,
            };
        }
        int line = analysis.Text.GetLineFromOffset(Math.Min(offset, analysis.Text.Length));
        if (HooksAt(analysis, line) is not { } hooks)
        {
            return null;
        }
        StepHook[] found = [.. hooks.Where(h => h.MethodPlace is not null)];
        return new Declared([.. found.Select(h => BddSource.PlaceOf(h.MethodPlace)!)], AssistWords.NoHookRuns)
        {
            Names = [.. found.Select(h => (Words?)Words.Verbatim($"[{h.Kind}] {TypeNames.Short(h.Type)}.{h.Method}"))],
            Title = AssistWords.Hooks,
        };
    }

    /// <summary>The hooks that run for the part whose header or tags are on a line, in the order they run; null for a line of
    /// no header.</summary>
    private static IReadOnlyList<StepHook>? HooksAt(FeatureAnalysis analysis, int line)
    {
        FeatureReading reading = analysis.Reading;
        if (!analysis.Projects.Any())
        {
            return null;
        }
        string[] kinds;
        IReadOnlyList<string> tags;
        string? scenarioTitle = null;
        if (reading.Scenarios.FirstOrDefault(s => s.Line == line || s.Tags.Any(t => t.Line == line)) is { } scenario)
        {
            kinds = ["BeforeScenario", "BeforeScenarioBlock", "BeforeStep", "AfterStep", "AfterScenarioBlock", "AfterScenario"];
            tags = scenario.AllTags;
            scenarioTitle = scenario.Title;
        }
        else if (reading.Feature is { } feature && (feature.Line == line || feature.Tags.Any(t => t.Line == line)))
        {
            kinds = ["BeforeTestRun", "BeforeFeature", "AfterFeature", "AfterTestRun"];
            tags = [.. feature.Tags.Select(t => t.Name)];
        }
        else
        {
            return null;
        }
        StepContext context = new(reading.Feature?.Title, scenarioTitle, tags);
        return [.. StepLibrary.Hooks(analysis.Projects).Where(h => kinds.Contains(h.Kind) && Fits(h, context))
            .OrderBy(h => Array.IndexOf(kinds, h.Kind)).ThenBy(h => h.Order)];
    }

    /// <summary>Whether a hook runs in a context: one of its scopes (its tags among them) fits, or it has none.</summary>
    private static bool Fits(StepHook hook, StepContext context) => hook.Scopes.Count == 0 || hook.Scopes.Any(scope => scope.Fits(context, anyScenario: true));

    /// <summary>The steps a step in a feature shares its definitions with, or a step definition's expression in C# binds.
    /// On its method's name the C# that calls it is asked for too, so they are listed beside that
    /// (<see cref="BoundStepsAsync"/>).</summary>
    public override async Task<bool> UsagesAsync(int offset, bool inPopup)
    {
        if (context.Editors.Active is not { } shown || Bdd is not { } bdd)
        {
            return false;
        }
        using ChangeTracker asked = new(shown.Text);
        if ((IsFeature(shown) ? await UsesAsync(bdd, shown, offset)
            : await DefinitionAtAsync(bdd, shown, offset) is { ExpressionPlace: not null } definition && OnExpression(shown.Text.Snapshot, definition, asked.MapOffset(offset)) ? await UsesOfAsync(bdd, [definition])
            : null) is not ({ } title, { } places))
        {
            return false;
        }
        if (places.Count == 0)
        {
            context.Say(AssistWords.NoStepBoundTo(Words.Verbatim(title)));
        }
        else
        {
            context.ShowUsages(AssistWords.StepsBoundTo(Words.Verbatim(title)), places, inPopup ? asked.MapOffset(offset) : null);
        }
        return true;
    }

    /// <summary>Every step the definitions of the step at an offset of a feature bind; null where no step a definition
    /// binds is there.</summary>
    private static async Task<(string Title, IReadOnlyList<LspLocation> Places)?> UsesAsync(BddSource bdd, OpenDocument feature, int offset)
    {
        using ChangeTracker asked = new(feature.Text);
        if (await bdd.AnalysisAsync(feature) is not { } analysis || analysis.StepAt(asked.MapOffset(offset)) is not { } step
            || !analysis.Matches.TryGetValue(step, out StepMatch? match) || match.Bindings.Count == 0)
        {
            return null;
        }
        return await UsesOfAsync(bdd, [.. match.Bindings.Select(b => b.Binding)]);
    }

    /// <summary>The step definition a C# file declares at an offset, the bindings read first where a read is due; null
    /// for any other file, and at once in a folder with no project of steps, as every C# Find Usages asks.</summary>
    private static async Task<StepBinding?> DefinitionAtAsync(BddSource bdd, OpenDocument document, int offset)
    {
        if (!bdd.HasProjects || !PathNames.HasExtension(document.Path, [".cs"]))
        {
            return null;
        }
        using ChangeTracker asked = new(document.Text);
        await bdd.StepsAsync();
        return bdd.BindingAt(document, asked.MapOffset(offset));
    }

    /// <summary>The steps the step definition at an offset of a C# file binds, which no language server knows of, for its
    /// usages beside the C# that names it; none where none is declared there.</summary>
    public async Task<IReadOnlyList<LspLocation>> BoundStepsAsync(OpenDocument document, int offset) =>
        Bdd is { } bdd && await DefinitionAtAsync(bdd, document, offset) is { } definition ? (await UsesOfAsync(bdd, [definition])).Places : [];

    /// <summary>Every step the bindings given bind in the features of the projects that see them, and their names as a title.</summary>
    private static async Task<(string Title, IReadOnlyList<LspLocation> Places)> UsesOfAsync(BddSource bdd, IReadOnlyList<StepBinding> bindings)
    {
        List<LspLocation> places = [];
        foreach ((string path, FeatureAnalysis analysis) in await bdd.FeaturesAsync(bindings.SelectMany(bdd.ProjectsSeeing)))
        {
            foreach ((FeatureStep step, StepMatch match) in analysis.Matches)
            {
                if (match.Bindings.Any(b => bindings.Any(b.Binding.SameAs)))
                {
                    places.Add(bdd.PlaceOf(path, analysis, step));
                }
            }
        }
        return (string.Join(", ", bindings.Select(b => b.Shown).Distinct()), places);
    }

    /// <summary>An agent's usages of a step of a feature (<see cref="UsesAsync"/>); null where no step a definition binds
    /// is there.</summary>
    internal async Task<(string Title, IReadOnlyList<LspLocation> Places)?> AgentUsesAsync(OpenDocument feature, int offset)
    {
        if (Bdd is not { } bdd)
        {
            return null;
        }
        await bdd.StepsAsync();
        return await UsesAsync(bdd, feature, offset);
    }

    /// <summary><see cref="BoundStepsAsync"/> once each project is evaluated, before which an agent, or a person at once, may ask.</summary>
    internal async Task<IReadOnlyList<LspLocation>> AgentBoundStepsAsync(OpenDocument document, int offset) =>
        Bdd is { } bdd && await bdd.HasProjectsAsync() ? await BoundStepsAsync(document, offset) : [];

    /// <summary>Find Unused Step Definitions: every step definition of the solution's code that no step of the features of
    /// the projects seeing it binds, listed as usages are.</summary>
    public async Task ShowUnusedAsync()
    {
        if (Bdd is not { } bdd)
        {
            return;
        }
        IReadOnlyList<StepBinding> unused = await UnusedAsync(bdd);
        if (unused.Count == 0)
        {
            context.Say(bdd.Session.Steps.Projects.Any(p => p.Bindings.Count > 0) ? AssistWords.NoUnusedStepDefinitions : AssistWords.NoStepDefinitions);
            return;
        }
        context.ShowUsages(AssistWords.UnusedStepDefinitions, [.. unused.Select(b => BddSource.PlaceOf(b.MethodPlace)!)], null);
    }

    /// <summary>The step definitions written in the solution's code that no step binds, each once, the window's and an agent's alike.</summary>
    internal static async Task<IReadOnlyList<StepBinding>> UnusedAsync(BddSource bdd)
    {
        StepCatalog catalog = await bdd.StepsAsync();
        List<StepBinding> used = [];
        foreach ((string _, FeatureAnalysis analysis) in await bdd.FeaturesAsync(catalog.Projects))
        {
            used.AddRange(analysis.Matches.Values.SelectMany(m => m.Bindings).Select(b => b.Binding));
        }
        List<StepBinding> unused = [];
        foreach (StepBinding binding in catalog.Projects.SelectMany(p => p.Bindings).Where(b => b.MethodPlace is not null))
        {
            if (!unused.Any(binding.SameAs) && !used.Any(binding.SameAs))
            {
                unused.Add(binding);
            }
        }
        return unused;
    }
}
