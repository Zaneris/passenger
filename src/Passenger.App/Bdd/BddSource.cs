using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace.Gherkin;

namespace Passenger.App.Bdd;

/// <summary>What the editor's commands read of the folder's BDD: an open feature's reading, a project's bindings, the
/// binding a C# file declares at a place, and the features a binding's project sees, open ones as the editor holds them and
/// the rest from disk. Of the window's thread; reading is off it.</summary>
internal sealed class BddSource(Func<ProjectSession> session, EditorArea editors, Func<CancellationToken, Task<StepCatalog>> readSteps,
    Func<string, string> namespaceFor)
{
    public ProjectSession Session => session();

    public EditorArea Editors => editors;

    public FeatureChecks Checks => session().Features;

    /// <summary>The namespace a folder's code takes, as New Class names it.</summary>
    public string NamespaceFor(string folder) => namespaceFor(folder);

    /// <summary>The bindings as they stand, read first where a read is due.</summary>
    public Task<StepCatalog> StepsAsync(CancellationToken cancel = default) => readSteps(cancel);

    /// <summary>Whether the folder has a project of steps: one whose bindings were read, or, as none is read before a feature is
    /// open, one that compiles features.</summary>
    public bool HasProjects => Session.Steps.Projects.Any() || Session.Projects.Any(p => p.FeatureFiles is { Count: > 0 });

    /// <summary><see cref="HasProjects"/> once each project was evaluated, for a question asked as the folder opens.</summary>
    public async Task<bool> HasProjectsAsync()
    {
        if (!HasProjects && Session.Projects.Any(p => p.FeatureFiles is null))
        {
            await Session.EvaluatedAsync();
        }
        return HasProjects;
    }

    /// <summary>An open feature's reading of its text and the bindings as they stand, a read of the bindings that is due made first.</summary>
    public async Task<FeatureAnalysis?> AnalysisAsync(OpenDocument document)
    {
        if (session().Steps.Wants)
        {
            await readSteps(CancellationToken.None);
        }
        return await Checks.CurrentAsync(document);
    }

    /// <summary>The step definition a C# file declares at an offset: on its method's name or its expression's string.</summary>
    public StepBinding? BindingAt(OpenDocument document, int offset)
    {
        TextSnapshot text = document.Text.Snapshot;
        int line = text.GetLineFromOffset(Math.Min(offset, text.Length));
        LspPosition at = ServerPlaces.ServerPositionOf(text, new TextPosition(line, offset - text.GetLineStart(line)));
        foreach (ProjectSteps steps in session().Steps.Projects)
        {
            foreach (StepBinding binding in steps.Bindings)
            {
                if (On(binding.MethodPlace, binding.Method.Length) || On(binding.ExpressionPlace, binding.ExpressionLength))
                {
                    return binding;
                }
            }
        }
        return null;

        bool On(BindingPlace? place, int length) => place is not null && PathNames.Same(place.Path, document.Path) && place.Line == at.Line
            && at.Character >= place.Column && at.Character <= place.Column + length;
    }

    /// <summary>The projects that see a binding in their own assembly or one their configuration names.</summary>
    public IReadOnlyList<ProjectSteps> ProjectsSeeing(StepBinding binding) =>
        [.. session().Steps.Projects.Where(p => p.Bindings.Any(b => b.SameAs(binding)))];

    /// <summary>Each physical file once, with the matches from every project that compiles it.</summary>
    public async Task<IReadOnlyList<(string Path, FeatureAnalysis Analysis)>> FeaturesAsync(IEnumerable<ProjectSteps> projects)
    {
        List<(string, FeatureAnalysis)> read = [];
        HashSet<string> wanted = projects.Select(p => p.Project).ToHashSet(PathNames.Comparer);
        IEnumerable<string> files = session().Projects
            .Where(p => wanted.Contains(p.Path) && p.FeatureFiles is not null)
            .SelectMany(p => p.FeatureFiles!)
            .Distinct(PathNames.Comparer);
        foreach (string file in files)
        {
            read.Add((file, await AnalysisOfAsync(file)));
        }
        return read;
    }

    /// <summary>A feature file's reading: an open one's as the editor holds it, any other's from disk off the window's thread,
    /// as the editor reads a file (<see cref="EditorArea.Read"/>).</summary>
    public async Task<FeatureAnalysis> AnalysisOfAsync(string path)
    {
        OpenDocument? open = editors.Find(path);
        if (open is not null && await Checks.CurrentAsync(open) is { } analysis)
        {
            return analysis;
        }
        TextSnapshot text = open is { HoldsText: true } ? open.Text.Snapshot : await BackgroundWork.Run(() => EditorArea.Read(path)) ?? TextSnapshot.From(string.Empty);
        return await Checks.ReadAsync(path, text);
    }

    /// <summary>A step's place in its feature file as the server names places, for the usages and declarations lists.</summary>
    public LspLocation PlaceOf(string path, FeatureAnalysis analysis, FeatureStep step) =>
        Declared.Served([(path, new TextPosition(step.Line, step.TextColumn))], p => PathNames.Same(p, path) ? analysis.Text : ServerPlaces.Texts(editors)(p))[0];

    /// <summary>A binding's method as a place to go to.</summary>
    public static LspLocation? PlaceOf(BindingPlace? place) => place is null ? null
        : new LspLocation(DocumentUris.FromPath(place.Path), new LspRange(new LspPosition(place.Line, place.Column), new LspPosition(place.Line, place.Column)));
}
