using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Vcs;
using Passenger.Workspace;
using FileChange = Passenger.Vcs.FileChange;

namespace Passenger.App.Mcp;

/// <summary>Who uses a piece of code, for an agent: its uses, its callers several levels up, what it calls and derives from,
/// and all a change reaches with the tests that do, for a symbol or for what is not committed.</summary>
public sealed partial class PassengerTools
{
    /// <summary>The directions code_usages answers that are more than a level of a hierarchy.</summary>
    private const string Uses = "uses", Callers = "callers", Reach = "reach";

    /// <summary>How long a climb may take before it answers what it has: what it read is kept, so asked again it goes on.</summary>
    private const int ReachSeconds = 40;

    /// <summary>The most levels up callers are listed, and how many a question of all it reaches lists.</summary>
    private const int MostLevels = 8, ReachLevels = 3;

    /// <summary>The most callers and tests, and the most of what it calls, an answer of reach lists.</summary>
    private const int MostReachListed = 60, MostCalls = 30;

    /// <summary>The most types an answer names one test in.</summary>
    private const int MostRunsIn = 5;

    /// <summary>How many tests that reach something by one hand-over alone are told in a line of their own, and how many of them it names.</summary>
    private const int Crowd = 6, CrowdNamed = 3;

    /// <summary>The most projects of several frameworks an answer names.</summary>
    private const int MostFrameworks = 5;

    /// <summary>The most lines of its code an answer of reach shows.</summary>
    private const int MostCode = 40;

    [McpServerTool(Name = McpTools.CodeUsages, Title = "Usages, callers and tests", ReadOnly = true), Description(
        "Who uses the symbol at a position. direction: uses (the default: every place, by file, XAML and Web Forms pages too; also for a XAML name or " +
        "resource key, a CSS class or id, a script's member, a Reqnroll step), and for C# callers (one at each call; with levels, so many levels up), callees, " +
        "supertypes, subtypes (a member's: what it overrides or implements, or what overrides or implements it), implementations, or reach: its code, its " +
        "callers 3 levels up, what it calls and the tests that reach it by any way, nearest first. changes: reach of every C# member changed since the last " +
        "commit, in place of a symbol.")]
    public async Task<object> CodeUsages(string? path = null, int? line = null, int? column = null, string? symbol = null, string direction = Uses, int? levels = null,
        bool changes = false, string? within = null, int? from = null, CancellationToken cancel = default)
    {
        string way = direction.Trim().ToLowerInvariant();
        if (levels is < 1 or > MostLevels)
        {
            throw new ArgumentException($"levels is how far up callers are followed, from 1 to {Numbers.Said(MostLevels)}", nameof(levels));
        }
        if (levels is not null && way is not (Callers or Reach) && !changes)
        {
            throw new ArgumentException($"levels goes with direction {Callers} or {Reach}, not {way}", nameof(levels));
        }
        if (changes)
        {
            return path is null && line is null && column is null && symbol is null && way is Uses or Reach ? await ReachOfChanges(within, levels ?? ReachLevels, cancel)
                : throw new ArgumentException("changes asks about what is not committed, in place of a symbol, its place and a direction: within narrows it to a folder or file", nameof(changes));
        }
        return way switch
        {
            Uses => await UsesOf(path, line, column, symbol, within, from, cancel),
            Reach => await ReachOf(path, line, column, symbol, within, levels ?? ReachLevels, callersAlone: false, cancel),
            Callers when levels > 1 => await ReachOf(path, line, column, symbol, within, levels.Value, callersAlone: true, cancel),
            _ => await LevelOf(path, line, column, way, symbol, within, cancel),
        };
    }

    /// <summary>A symbol's callers as many levels up as asked, and but where they are asked alone its code, what it calls and
    /// the tests that reach it.</summary>
    private Task<object> ReachOf(string? path, int? line, int? column, string? symbol, string? within, int levels, bool callersAlone, CancellationToken cancel) => OnUi<object>(cancel, async () =>
    {
        string? inside = Within(within);
        CodePlace at = await AskedAt(path, line, column, symbol, cancel);
        ServerServed served = await CodeOrCopy(at.Path, cancel);
        int offset = await SymbolOffset(served, at.Line, at.Column, Offset(served.Document, at.Line, at.Column));
        TextSnapshot text = served.Document.Text.Snapshot;
        LspPosition place = ServerPlaces.ServerPositionOf(text, text.GetPosition(offset));
        ReachFound found = await ReachedAsync(new PathPlace(served.Document.Path, new Roslyn.Extension.Place(place.Line, place.Character)), [], levels, tests: !callersAlone, inside, cancel);
        if (found.From.Count == 0)
        {
            throw new InvalidOperationException($"No type or member of the solution's own code is at {Relative(served.Document.Path)}:{Numbers.Said(at.Line)}:{Numbers.Said(at.Column)}");
        }
        NamedSymbol? named = await served.Lsp.SymbolAtAsync(offset, cancel);
        IReadOnlyList<Place> pages = callersAlone ? [] : await Places([.. await window.Assist.Languages.Xaml.CodeUsesAsync(named, served.Document.Path), .. await window.Assist.Languages.Pages.CodeUsesAsync(named)], cancel);
        List<string> lines = [.. found.From.SelectMany(f => callersAlone ? [Headed(f)] : CodeOf(f))];
        Told(lines, found, inside, levels, callersAlone, [.. pages.Where(p => inside is null || Inside(p.Path, inside))]);
        Noted(lines, found, Unloaded([served.Document.Path, .. found.From.Select(f => f.Path).OfType<string>()]));
        return HeldLines(lines, "line", _ => "within, a folder or file, lists those there");
    });

    /// <summary>What every C# member changed since the last commit reaches, unsaved changes too.</summary>
    private Task<object> ReachOfChanges(string? within, int levels, CancellationToken cancel) => OnUi<object>(cancel, async () =>
    {
        string? inside = Within(within);
        await SettledServer(cancel);
        List<LinesTouched> lines = [];
        List<string> others = [];
        OpenTexts texts = Editors.Texts();
        string? unfollowed = await ChangedAsync(inside, async (vcs, change) =>
        {
            if (change.Kind == ChangeKind.Deleted || Languages.Language.ForPath(change.Path) != Languages.Language.CSharp)
            {
                others.Add(Relative(change.Path));
                return;
            }
            string? head = await vcs.HeadTextAsync(change.Path);
            lines.AddRange(await BackgroundWork.Run(() => texts.Text(change.Path) is { } now ? LinesChangedIn(change.Path, head ?? string.Empty, now) : [], cancel));
        });
        if (lines.Count == 0)
        {
            return string.Join('\n', new[] { others.Count == 0 ? "Nothing is changed since the last commit" : $"No C# is changed since the last commit, only {Plural.Listed([.. others.Take(20)])}", unfollowed }
                .OfType<string>());
        }
        ReachFound found = await ReachedAsync(null, lines, levels, tests: true, null, cancel);
        List<string> said = [$"{Plural.Of(found.From.Count, "member")} changed since the last commit:", .. found.From.Take(MostReachListed).Select(Headed)];
        if (found.From.Count > MostReachListed)
        {
            said.Add($"and {Numbers.Said(found.From.Count - MostReachListed)} more: within narrows them");
        }
        Told(said, found, null, levels, callersAlone: false, []);
        string? beside = others.Count == 0 ? null
            : $"Changed too, not followed: {Plural.Listed([.. others.Take(20)])}{(others.Count > 20 ? $" and {Numbers.Said(others.Count - 20)} more" : string.Empty)}";
        Noted(said, found, [beside, unfollowed, .. Unloaded([.. lines.Select(l => l.Path)])]);
        return HeldLines(said, "line", _ => "within, a folder or file, asks about fewer changes");
    });

    /// <summary>Tells of each file changed since the last commit in every repository the folder holds, a changed submodule's
    /// own in its place, or in the one a path lies in, an open file's changes that no save has written yet too; answers which projects lie in none of them, whose changes nobody
    /// told of, null for none.</summary>
    private async Task<string?> ChangedAsync(string? inside, Func<VcsController, FileChange, Task> told)
    {
        await Session.Vcs.Opened;
        await Session.OthersFound;
        List<VcsController> repositories = [.. Session.Repositories];
        List<FoundRepository> lent = [];
        try
        {
            if (inside is not null && !repositories.Any(r => PathNames.Within(inside, r.Repository!.Root) || PathNames.Within(r.Repository!.Root, inside)))
            {
                FoundRepository there = await Session.RepositoryAtAsync(inside);
                lent.Add(there);
                repositories = there.Vcs is { Repository: not null } beside ? [beside]
                    : throw new InvalidOperationException(there.Refused?.English ?? $"{Relative(inside)} is in no Git repository");
            }
            if (repositories.Count == 0)
            {
                throw new InvalidOperationException(Session.Vcs.NoRepository.English);
            }
            // Git reads the disk: an open file that only its editor has changed is told of by its own repository, a submodule's too.
            List<(string Path, VcsController Of)> unsaved = [];
            foreach (string path in Editors.Documents.Where(d => d is { IsModified: true, HoldsText: true } && (inside is null || PathNames.Within(d.Path, inside))).Select(d => d.Path).ToList())
            {
                FoundRepository its = await Session.RepositoryAtAsync(path);
                lent.Add(its);
                if (its.Vcs is not { Repository: { } root } own)
                {
                    continue;
                }
                VcsController? known = repositories.FirstOrDefault(r => PathNames.Same(r.Repository!.Root, root.Root));
                if (known is null)
                {
                    repositories.Add(known = own);
                }
                unsaved.Add((path, known));
            }
            // A submodule's own is added as its change is met.
            for (int at = 0; at < repositories.Count; at++)
            {
                VcsController vcs = repositories[at];
                await vcs.RefreshAsync();
                List<FileChange> changes = [.. vcs.Changes];
                foreach ((string path, _) in unsaved.Where(u => u.Of == vcs && !changes.Any(c => PathNames.Same(c.Path, u.Path))).ToList())
                {
                    // One no commit has and git doesn't list is ignored, as it is once saved.
                    if (await vcs.HeadTextAsync(path) is not null)
                    {
                        changes.Add(new FileChange(path, ChangeKind.Modified));
                    }
                }
                foreach (FileChange change in changes)
                {
                    if (vcs.Submodules.Contains(change.Path, PathNames.Comparer) && (inside is null || PathNames.Within(change.Path, inside) || PathNames.Within(inside, change.Path)))
                    {
                        FoundRepository module = await Session.RepositoryAtAsync(Path.Combine(change.Path, ".git"));
                        lent.Add(module);
                        if (module.Vcs is { Repository: not null } own && !repositories.Any(r => PathNames.Same(r.Repository!.Root, own.Repository!.Root)))
                        {
                            repositories.Add(own);
                        }
                        await told(vcs, change);
                    }
                    else if (inside is null || PathNames.Within(change.Path, inside))
                    {
                        await told(vcs, change);
                    }
                }
            }
            string[] outside = inside is not null ? [] : [.. Session.Projects.Where(p => !repositories.Any(r => PathNames.Within(p.Path, r.Repository!.Root))).Select(p => Relative(p.Path))];
            return outside.Length == 0 ? null : $"Not looked at, as no repository of the folder holds them: {Plural.Listed([.. outside.Take(20)])}"
                + (outside.Length > 20 ? $" and {Numbers.Said(outside.Length - 20)} more" : string.Empty);
        }
        finally
        {
            lent.ForEach(each => each.Dispose());
        }
    }

    /// <summary>What an answer about code went without where projects that may use it did not load into the language server:
    /// the first user of each file, then every other that did not, one MSBuild cannot read among them.</summary>
    private IEnumerable<string> Unloaded(IReadOnlyList<string> paths)
    {
        string[] users = [.. paths.Distinct(PathNames.Comparer).Select(p => Session.UsesWithout(p)?.English).OfType<string>().Distinct(StringComparer.Ordinal)];
        string[] failed = [.. Session.FailedLoads.Select(f => f.Project).Concat(Session.Projects.Where(p => !p.IsEvaluated).Select(p => Path.GetFileNameWithoutExtension(p.Path)))
            .Distinct(StringComparer.Ordinal).Where(p => !users.Any(u => u.Contains(p, StringComparison.Ordinal)))];
        return failed.Length == 0 ? users : [.. users, $"Not loaded, so callers and tests in them are missing: {Plural.Listed([.. failed.Take(20)])}"];
    }

    /// <summary>The lines of a file its last commit's text has otherwise, as the language server counts them.</summary>
    private static IReadOnlyList<LinesTouched> LinesChangedIn(string path, string head, string now)
    {
        TextSnapshot text = TextSnapshot.From(now);
        return [.. LineDiff.Hunks(LineDiff.Lines(head), LineDiff.Lines(now)).Select(hunk => hunk.NewCount == 0
            ? new LinesTouched(path, LineAt(Math.Max(0, hunk.NewStart - 1)), LineAt(hunk.NewStart), Gone: true)
            : new LinesTouched(path, LineAt(hunk.NewStart), LineAt(hunk.NewStart + hunk.NewCount - 1)))];

        int LineAt(int line) => ServerPlaces.ServerPositionOf(text, new TextPosition(Math.Min(line, text.LineCount - 1), 0)).Line;
    }

    private async Task<ReachFound> ReachedAsync(PathPlace? of, IReadOnlyList<LinesTouched> changed, int levels, bool tests, string? inside, CancellationToken cancel)
    {
        // The attributes a project derives from a framework's are known once its tests were looked for.
        if (tests)
        {
            await Until(() => !Session.Tests.IsLooking, TestsLookLimit, cancel);
        }
        CSharpService csharp = Session.CSharp ?? throw new RefusedException(Session.WhyNoCSharp);
        return await csharp.ReachAsync(of, changed, levels, tests ? [.. TestFrameworks.TestAttributes.Concat(Session.Tests.Finder.OwnAttributes).Distinct(StringComparer.Ordinal)] : [], ReachSeconds,
            // Those of one folder may be farther than the nearest.
            enough: inside is null ? MostReachListed : int.MaxValue, cancel);
    }

    /// <summary>What a climb found, in parts: what it calls, its callers, the pages that use it and the tests, each the nearest
    /// first, of those <paramref name="inside"/> where it is given.</summary>
    private void Told(List<string> lines, ReachFound found, string? inside, int levels, bool callersAlone, IReadOnlyList<Place> pages)
    {
        bool several = found.From.Count > 1;
        HashSet<string> told = [.. found.From.Select(f => f.Name)];
        if (!callersAlone)
        {
            Part(found.Calls, "It calls", MostCalls, c => $"{c.Name} {PlaceOf(c, c.At)}");
        }
        List<ReachedMember> callers = [.. found.Callers.Where(Here)];
        Part(callers, $"Callers, {(levels == 1 ? "one level" : $"{Numbers.Said(levels)} levels")} up, each where it first does, after its level", MostReachListed, c =>
            $"{Numbers.Said(c.Level)} {c.Name} {PlaceOf(c, c.Use!)}{(c.Times > 1 ? $" and {Plural.Of(c.Times - 1, "time")} more" : string.Empty)}{Through(c, c.Level > 1 || several ? 1 : 0)}");
        if (callersAlone)
        {
            return;
        }
        if (pages.Count > 0)
        {
            lines.Add("Pages that use it:");
            lines.AddRange(pages.Take(MostReachListed).Select(p => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{p.Path}:{p.Line}:{p.Column} {p.Text}")));
        }
        told.UnionWith(callers.Take(MostReachListed).Select(c => c.Name));
        ILookup<string, ReachedMember> crowds = found.Tests.Where(Here).Where(t => t.By is not null).ToLookup(t => t.By!);
        Part([.. found.Tests.Where(Here).Where(t => t.By is null || crowds[t.By].Count() < Crowd)], "Tests that reach it by the calls in the code, each with the way from it down to what is told above", MostReachListed, t =>
            $"{TestNamed(t)} {PlaceOf(t, t.At)}{Down(t)}");

        // What many tests go through (a window's constructor) hands on what any of them might do, and tells of none that it does.
        lines.AddRange(crowds.Where(c => c.Count() >= Crowd).Select(c =>
            $"{Numbers.Said(c.Count())} tests come to it only by {c.Key}, which hands {HandedBy(c.First())} on to run later, so nothing here says that they run it: "
            + $"{string.Join(", ", c.Take(CrowdNamed).Select(TestNamed))} and {Numbers.Said(c.Count() - CrowdNamed)} more; {McpTools.CodeUsages} of {c.Key} lists them"));

        // The one below it on the way down.
        static string HandedBy(ReachedMember test) => test.Through!.SkipWhile(name => name != test.By).ElementAt(1);

        bool Here(ReachedMember member) => inside is null || member.Path is { } path && PathNames.Within(path, inside);

        void Part(IReadOnlyList<ReachedMember> members, string title, int most, Func<ReachedMember, string> said)
        {
            lines.Add(members.Count == 0 ? $"{title}: none" : $"{title}:");
            lines.AddRange(members.Take(most).Select(said));
            if (members.Count > most)
            {
                lines.Add($"and {Numbers.Said(members.Count - most)} more, farther");
            }
        }

        string Down(ReachedMember test)
        {
            // The one symbol asked about is at the end of every way.
            List<string> way = [.. (test.Through ?? []).Take(several ? int.MaxValue : test.Level - 1)];
            return string.Concat(way.Take(way.TakeWhile(told.Add).Count() + 1).Select(name => $" > {name}"));
        }

        static string Through(ReachedMember member, int most) => string.Concat((member.Through ?? []).Take(most).Select(name => $" > {name}"));
    }

    /// <summary>What no climb sees, said at its end.</summary>
    private void Noted(List<string> lines, ReachFound found, IEnumerable<string?> without)
    {
        if (found.Whole is { } whole)
        {
            lines.Add($"Not all that reaches it: it followed every call for {Plural.Of(whole, "level")} up and stopped "
                + (found.Timed ? $"after {Durations.Said(TimeSpan.FromSeconds(ReachSeconds))}. Asked again, it goes on from what it read" : "there, as enough does. Tests farther up are not listed"));
        }
        lines.AddRange(without.OfType<string>());
        if (Session.CSharp?.AnalysedFrameworks() is { Count: > 0 } one)
        {
            string[] each = [.. one.OrderBy(p => p.Key, PathNames.Comparer).Select(p => $"{Path.GetFileNameWithoutExtension(p.Key)} ({p.Value})")];
            lines.Add($"Projects of several frameworks are followed in one alone: {string.Join(", ", each.Take(MostFrameworks))}"
                + (each.Length > MostFrameworks ? $" and {Numbers.Said(each.Length - MostFrameworks)} more" : string.Empty));
        }
        lines.Add("Calls by reflection, from Razor components, generated code, Visual Basic and F# are not followed");
    }

    /// <summary>A test as test_run's filter takes it, in each type that runs it, a nested one after a plus sign; a
    /// constructor or a field of its class as that of every test there.</summary>
    private static string TestNamed(ReachedMember test)
    {
        string name = test.Name.Split('(')[0];
        int member = name.LastIndexOf('.');
        string method = name[(member + 1)..].Split('<')[0];
        IReadOnlyList<string> types = [.. (test.RunsIn ?? [name[..member]]).Select(type => type.Replace('.', '+'))];
        string[] named = [.. types.Take(MostRunsIn).Select(type => (test.Kind is "method" ? $"{type}.{method}" : type).Replace("@", string.Empty, StringComparison.Ordinal))];
        string all = string.Join(", ", named) + (types.Count > MostRunsIn ? $" and {Numbers.Said(types.Count - MostRunsIn)} more" : string.Empty);
        return test.Kind is "method" ? all : $"every test of {all} (by its {test.Kind})";
    }

    private string Headed(ReachedMember member) => $"{member.Name} {PlaceOf(member, member.At)}";

    /// <summary>A member with its code, the first lines of it.</summary>
    private IEnumerable<string> CodeOf(ReachedMember member)
    {
        yield return Headed(member);
        if (member.Path is not { } path || Editors.TextOf(path) is not { } text)
        {
            yield break;
        }
        int first = ServerPlaces.PositionOf(text, new LspPosition(member.At.Line, 0)).Line;
        int last = ServerPlaces.PositionOf(text, new LspPosition(member.End, 0)).Line;
        for (int line = first; line <= Math.Min(last, first + MostCode - 1); line++)
        {
            yield return $"{Numbers.Said(line + 1)} {text.GetLineText(line)}";
        }
        if (last >= first + MostCode)
        {
            yield return $"and {Plural.Of(last - first - MostCode + 1, "line")} more";
        }
    }

    private string PlaceOf(ReachedMember member, Roslyn.Extension.Place at) => member.Path is not { } path ? string.Empty
        : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Relative(path)}:{ServerPlaces.PositionOf(Editors, path, new LspPosition(at.Line, at.Character)).Line + 1}");
}
