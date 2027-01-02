using Passenger.Core;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.App.Debugging;

/// <summary>A module's update as a page's .NET runtime takes it, by the names the SDK's browser agent reads: byte arrays go
/// as base64.</summary>
public sealed record BrowserDelta(Guid ModuleId, byte[] MetadataDelta, byte[] IlDelta, byte[] PdbDelta, IReadOnlyList<int> UpdatedTypes);

/// <summary>What a web program's pages made of an update (<see cref="BrowserRefresh.ApplyAsync"/>): how many run it now, and
/// why one never will; with no reason, a page that has not started its .NET code takes it as it does.</summary>
public sealed record BrowserTook(int Pages, string? Refused);

/// <summary>The files whose edits a web program's pages run now, and in how many pages (none where no page has started its
/// .NET code yet).</summary>
public sealed record BrowserEdits(IReadOnlyList<string> Files, int Pages);

/// <summary>The half of a web program its pages run in the browser (<see cref="ProjectModel.InBrowser"/>), under Hot Reload:
/// each update the server took goes on to the pages, in order, through the SDK's browser refresh
/// (<see cref="BrowserRefresh"/>), waiting while either half is stopped, since a page is reached through the server. An
/// update builds on the one before, so once the pages miss one they take no later one, and keep the old code of each file
/// edited since until the program restarts. <paramref name="now"/> is a file's text as edited and <paramref name="built"/>
/// as it was built (null for one not known). A UI-thread object.</summary>
public sealed class BrowserHalf(Func<string, string?> now, Func<string, string?> built)
{
    /// <summary>The first .NET whose pages take an update through the SDK's own agent, which says what became of it.</summary>
    private const int FirstTaking = 10;

    /// <summary>What .NET's WebAssembly runtime takes, as its SDK's targets list it (WebAssemblyHotReloadCapabilities).</summary>
    private static readonly HashSet<string> Takes = new(StringComparer.Ordinal)
    {
        "Baseline", "AddMethodToExistingType", "AddStaticFieldToExistingType", "NewTypeDefinition", "ChangeCustomAttributes", "AddInstanceFieldToExistingType",
        "GenericAddMethodToExistingType", "GenericUpdateMethod", "UpdateParameters", "GenericAddFieldToExistingType",
    };

    /// <summary>How long a page has to say what became of an update, while both halves run, and how often they are looked at.</summary>
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(200);

    /// <summary>An update for the pages: its files, each one's text as edited, and its modules.</summary>
    private sealed record Edited(IReadOnlyList<string> Files, IReadOnlyDictionary<string, string?> Texts, IReadOnlyList<BrowserDelta> Deltas);

    private readonly Queue<Edited> waiting = new();

    /// <summary>The update the pages have been sent and not answered yet.</summary>
    private (Edited Edited, Task<BrowserTook> Answer)? asked;

    private readonly SemaphoreSlim sending = new(1, 1);

    /// <summary>The text of each file whose edits the pages took, as they run it.</summary>
    private readonly Dictionary<string, string?> runs = new(PathNames.Comparer);

    /// <summary>The files of an update some page did not answer or refused: another may run it, and it may still, so none is
    /// told to read as the pages run it.</summary>
    private readonly HashSet<string> unsure = new(PathNames.Comparer);

    /// <summary>Whether the pages missed an update.</summary>
    private bool missed;

    /// <summary>The way to the program's pages; null where it has none, which leaves them the old code.</summary>
    public Func<IReadOnlyList<BrowserDelta>, Task<BrowserTook>>? Pages { get; set; }

    /// <summary>Whether the server and the page debugged beside it both run on, so an update reaches the pages.</summary>
    public Func<bool> BothRun { get; set; } = () => true;

    /// <summary>The pages said what became of an update while a half stood at a stop, which <see cref="SendAsync"/> tells. A page of an
    /// SDK before .NET 11 speaks to Passenger itself, so its word comes though the server stands; from .NET 11 it goes through the
    /// app, and comes only once the server goes on.</summary>
    public Action? Answered { get; set; }

    /// <summary>The files whose old code the pages keep until the program restarts.</summary>
    public IReadOnlyList<string> Kept { get; private set; } = [];

    /// <summary>The files whose edits the pages take once both halves run on.</summary>
    public IReadOnlyList<string> Waiting => [.. (asked is { } sent ? waiting.Prepend(sent.Edited) : waiting).SelectMany(w => w.Files).Distinct(PathNames.Comparer)];

    /// <summary>Takes in the modules of an update the server took that the pages run too, on <paramref name="framework"/>, for
    /// <see cref="SendAsync"/>.</summary>
    public void Add(string? framework, IReadOnlyList<HotReloadModuleUpdate> updates)
    {
        UiThread.Check();
        List<string> files = [.. updates.SelectMany(u => u.Files).Select(PathNames.Canonical).Distinct(PathNames.Comparer)];
        missed |= Pages is null || FrameworkNames.Major(framework) is not >= FirstTaking || updates.Any(u => !u.RequiredCapabilities.All(Takes.Contains));
        if (missed)
        {
            Keep(files);
            return;
        }
        waiting.Enqueue(new Edited(files, files.ToDictionary(f => f, now, PathNames.Comparer), [.. updates.Select(u => new BrowserDelta(u.Module, u.Metadata, u.IL, u.Pdb, u.UpdatedTypes))]));
    }

    /// <summary>Sends the pages what waits while both halves run: the files they run now, and in how many pages.</summary>
    public async Task<BrowserEdits> SendAsync()
    {
        UiThread.Check();
        List<string> taken = [];
        int most = 0;
        await sending.WaitAsync();
        try
        {
            while (true)
            {
                if (asked is null)
                {
                    if (!BothRun() || !waiting.TryDequeue(out Edited? next))
                    {
                        break;
                    }
                    asked = (next, missed || Pages is not { } pages ? Task.FromResult(new BrowserTook(0, "an update before it was missed")) : pages(next.Deltas));
                }
                (Edited edited, Task<BrowserTook> answer) = asked.Value;
                if (await AnsweredAsync(answer) is not { } took)
                {
                    IdeErrors.Observe(HearAsync(answer));
                    break;
                }
                asked = null;
                if (took.Refused is { } why)
                {
                    IdeLog.Write(IdeLog.Debugger, $"Hot Reload: the browser did not take {string.Join(", ", edited.Files.Select(Path.GetFileName))}: {why}");
                    if (!missed)
                    {
                        unsure.UnionWith(edited.Files);
                    }
                    missed = true;
                    Keep(edited.Files);
                    continue;
                }
                most = Math.Max(most, took.Pages);
                taken.AddRange(edited.Files);
                foreach ((string file, string? text) in edited.Texts)
                {
                    runs[file] = text;
                }
            }
        }
        finally
        {
            sending.Release();
        }
        return new BrowserEdits([.. taken.Distinct(PathNames.Comparer).Where(f => !Kept.Contains(f, PathNames.Comparer))], most);
    }

    /// <summary>The pages' answer to an update, waited for while both halves run: null once either is stopped, the answer
    /// still to come; a refusal where a page says nothing in <see cref="AnswerLimit"/> of their running.</summary>
    private async Task<BrowserTook?> AnsweredAsync(Task<BrowserTook> answer)
    {
        for (TimeSpan ran = TimeSpan.Zero; !answer.IsCompleted; ran += Look)
        {
            if (!BothRun())
            {
                return null;
            }
            if (ran >= Waits.Of(AnswerLimit))
            {
                return new BrowserTook(0, "a page did not answer");
            }
            await Task.WhenAny(answer, Task.Delay(Look));
        }
        return await answer;
    }

    private async Task HearAsync(Task<BrowserTook> answer)
    {
        await answer.Ended();
        UiThread.Post(() =>
        {
            if (asked?.Answer == answer)
            {
                Answered?.Invoke();
            }
        });
    }

    /// <summary>A page that came later could not take the updates before it, so it has every file of them as built.</summary>
    public void Missed()
    {
        UiThread.Check();
        missed = true;
        unsure.UnionWith(runs.Keys);
        Keep(runs.Keys.ToList());
    }

    /// <summary>Files join those the pages keep the old code of; those that read again as the pages run them leave.</summary>
    public void Keep(IEnumerable<string> files) => Kept = [.. Kept.Concat(files).Distinct(PathNames.Comparer)
        .Where(f => unsure.Contains(f) || now(f) is not { } text || text != (runs.TryGetValue(f, out string? ran) ? ran : built(f))).Order(StringComparer.Ordinal)];
}
