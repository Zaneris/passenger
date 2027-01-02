using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>Who reaches a member, up through the uses the map reads: a level at a time, of each project that may use what is
/// looked for only the documents whose index of names holds one of them, each bound once however often it is asked about.</summary>
internal static partial class DependencyMap
{
    /// <summary>The most members climbed to: beyond them everything reaches it, and no list of them helps.</summary>
    private const int MostReached = 4_000;

    /// <summary>How many may reach something before its tests are looked for no farther than the nearest found: more come by
    /// what all code goes through (a window's constructor), which tell nothing of it.</summary>
    private const int Wide = 200;

    /// <summary>A type of the solution's, or a member of it, by the assembly declaring it and their ids, and by the project that
    /// compiles it where it is known: two may build an assembly of one name.</summary>
    private readonly record struct Key(string Assembly, string Type, string? Member, string? Project = null)
    {
        /// <summary>Whether a use, which tells an assembly alone, may be of this.</summary>
        public bool Is(Key used) => Assembly == used.Assembly && Type == used.Type && Member == used.Member;
    }

    /// <summary>A member reached: what is declared of it, and the use in it that reached, of one reached before it.</summary>
    private sealed record Node(Key Key, string Name, string Kind, string? Path, Place At, (int First, int Last) Lines, DeclaredMember? Member)
    {
        public int Level { get; init; }

        public Node? Through { get; init; }

        public Place? Use { get; init; }

        public int Times { get; init; }

        /// <summary>Whether it only hands the one below on to run later (<see cref="Use.Handed"/>).</summary>
        public bool Hands { get; init; }

        /// <summary>The types deriving from a test's that run it, where its own runs none (<see cref="Climb.RunsInAsync"/>).</summary>
        public IReadOnlyList<string>? RunsIn { get; init; }

        /// <summary>The attributes of the members of its type, of a constructor or a field, which each of the type's tests runs.</summary>
        public IReadOnlyList<string> Before { get; init; } = [];
    }

    /// <summary>What a symbol or a change reaches (<see cref="ReachAsked"/>), <paramref name="names"/> telling what a document may use.</summary>
    public static async Task<ReachFound> ReachAsync(Solution solution, ReachAsked asked, IReadOnlySet<ProjectId> unchosen,
        Func<Document, CancellationToken, Task<INamesHeld>> names, CancellationToken cancel)
    {
        Climb climb = new(solution, Chosen.Of(solution, unchosen), names);
        using CancellationTokenSource timeUp = new(TimeSpan.FromSeconds(asked.Seconds));
        using CancellationTokenSource limited = CancellationTokenSource.CreateLinkedTokenSource(cancel, timeUp.Token);
        List<Node> from = [.. asked.Of is { } place ? await climb.AtAsync(place, cancel).ConfigureAwait(false) : [], .. await climb.ChangedAsync(asked.Changed, cancel).ConfigureAwait(false)];
        IReadOnlyList<Node> calls = await climb.CallsAsync(from, cancel).ConfigureAwait(false);
        HashSet<string> tests = new(asked.Tests, StringComparer.Ordinal);
        bool ended = false, timed = false;
        try
        {
            ended = await climb.UpAsync(from, GoesOn, limited.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            timed = true;
        }
        List<Node> reached = [.. climb.Reached.OrderBy(n => n.Level).ThenBy(n => n.Path, StringComparer.Ordinal).ThenBy(n => n.Use?.Line)];
        List<Node> testing = [];
        foreach (Node test in from.Concat(reached).Where(IsTest).DistinctBy(n => (n.Name, n.Path, n.At)))
        {
            IReadOnlyList<string>? runs = await climb.RunsInAsync(test, cancel).ConfigureAwait(false);
            // A type that runs none itself, and that nothing derives from, runs none at all.
            testing.AddRange(runs is { Count: 0 } ? [] : [test with { RunsIn = runs }]);
        }
        return new ReachFound(Told(from), Told(reached.Where(n => n.Level <= asked.Levels && !IsTest(n))), Told(calls), Told(testing), ended || tests.Count == 0 && climb.Whole >= asked.Levels ? null : climb.Whole, timed);

        // Callers alone are climbed as far as they are asked for, tests until there are enough, the nearest found first.
        bool GoesOn(int level) => level < asked.Levels
            || tests.Count > 0 && climb.Reached.Count(IsTest) is int found && found < asked.Enough && (found == 0 || climb.Reached.Count() <= Wide);

        bool IsTest(Node node) => node.Before.Concat(node.Member?.Attributes ?? []).Any(a => tests.Contains(a.EndsWith("Attribute", StringComparison.Ordinal) ? a[..^"Attribute".Length] : a));

        // What several projects compile is told once, the nearest.
        static IReadOnlyList<ReachedMember> Told(IEnumerable<Node> nodes) => [.. nodes.DistinctBy(n => (n.Name, n.Path, n.At)).Select(Said)];

        static ReachedMember Said(Node node)
        {
            List<string> between = [];
            string? by = null;
            for (Node? below = node.Through; below is not null; below = below.Through)
            {
                between.Add(below.Name);
                by ??= below.Hands ? below.Name : null;
            }
            return new ReachedMember(node.Name, node.Kind, node.Path, node.At, node.Lines.Last, node.Use, node.Times, node.Level, between.Count == 0 ? null : between, node.RunsIn, by);
        }
    }

    /// <summary>One climb over a solution: what it has read of it so far, and what it has reached.</summary>
    private sealed class Climb(Solution solution, Chosen chosen, Func<Document, CancellationToken, Task<INamesHeld>> names)
    {
        private readonly Dictionary<Key, Node> reached = [];
        private readonly HashSet<Key> begun = [];

        public IEnumerable<Node> Reached => reached.Values;

        /// <summary>How many levels up it has climbed whole.</summary>
        public int Whole { get; private set; }

        /// <summary>The member or type named at a place, else declared around it, in each project that compiles it: a linked or
        /// shared file's is each one's own, with callers of its own. None where none of the solution's is there.</summary>
        public async Task<IReadOnlyList<Node>> AtAsync(PathPlace place, CancellationToken cancel)
        {
            List<Node> named = [], around = [];
            foreach ((Project project, Document document) in DocumentsAt(place.Path))
            {
                SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
                int position = Changes.OffsetIn(text, place.At);
                if (Target(await SymbolFinder.FindSymbolAtPositionAsync(document, position, cancel).ConfigureAwait(false)) is not { } symbol)
                {
                    DocumentDependencies read = (await ReadsOfAsync(project, [document], cancel).ConfigureAwait(false))[0];
                    around.AddRange(NodesOn(project, read, new LinesTouched(place.Path, place.At.Line, place.At.Line)).Take(1));
                    continue;
                }
                INamedTypeSymbol type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
                if (type.ContainingAssembly?.Name is { } assembly && await DeclaredAsync(new Key(assembly, IdOf(type), symbol is INamedTypeSymbol ? null : IdOf(symbol)),
                    symbol.Locations.FirstOrDefault(l => l.IsInSource)?.SourceTree?.FilePath, cancel).ConfigureAwait(false) is { } declared)
                {
                    named.Add(declared);
                }
            }
            // Named in a file of one project's, it may be declared in one that others compile too.
            foreach (Node node in named.ToList())
            {
                foreach ((Project project, Document document) in node.Path is { } path ? DocumentsAt(path) : [])
                {
                    DocumentDependencies read = (await ReadsOfAsync(project, [document], cancel).ConfigureAwait(false))[0];
                    named.AddRange(Declared(project, read, node.Key.Type, node.Key.Member) is { } copy ? [copy] : []);
                }
            }
            return [.. (named.Count > 0 ? named : around).DistinctBy(n => n.Key)];
        }

        /// <summary>The members whose lines changed, a type where its own lines did, in each project that compiles them.</summary>
        public async Task<IReadOnlyList<Node>> ChangedAsync(IReadOnlyList<LinesTouched> changed, CancellationToken cancel)
        {
            List<Node> found = [];
            foreach (IGrouping<string, LinesTouched> file in changed.GroupBy(c => c.Path, PathNames.Comparer))
            {
                foreach ((Project project, Document document) in DocumentsAt(file.Key))
                {
                    DocumentDependencies read = (await ReadsOfAsync(project, [document], cancel).ConfigureAwait(false))[0];
                    found.AddRange(file.SelectMany(lines => NodesOn(project, read, lines)));
                }
            }
            return [.. found.DistinctBy(n => n.Key)];
        }

        private IEnumerable<(Project Project, Document Document)> DocumentsAt(string path) =>
            chosen.ByPath.Values.SelectMany(project => project.Documents.Where(d => d.FilePath is { } file && PathNames.Same(file, path)).Select(d => (project, d)));

        /// <summary>What a document declares on lines: the members they are in, else the innermost type.</summary>
        private static IEnumerable<Node> NodesOn(Project project, DocumentDependencies read, LinesTouched lines)
        {
            List<DeclaredMember> members = [.. read.Members.Where(m => On(m.Lines))];
            return members.Count > 0 ? members.Select(m => NodeOf(project, read, m))
                : read.Types.Where(t => On(t.Lines)).OrderBy(t => t.Lines.Last - t.Lines.First).Take(1).Select(t => NodeOf(project, t));

            bool On((int First, int Last) declared) => lines.Gone ? declared.First <= lines.First && declared.Last >= lines.Last : declared.First <= lines.Last && declared.Last >= lines.First;
        }

        private readonly Dictionary<(string Assembly, string Type), IReadOnlyList<string>?> runs = [];

        /// <summary>The types a test runs in where its own is abstract or generic, which a runner makes none of: those deriving
        /// from it that are neither, by name; null where its own runs it.</summary>
        public async Task<IReadOnlyList<string>?> RunsInAsync(Node test, CancellationToken cancel)
        {
            if (runs.TryGetValue((test.Key.Assembly, test.Key.Type), out IReadOnlyList<string>? known))
            {
                return known;
            }
            IReadOnlyList<string>? found = null;
            foreach (Project project in Building(test.Key.Assembly))
            {
                if (found is null && await project.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation
                    && DocumentationCommentId.GetFirstSymbolForDeclarationId(test.Key.Type, compilation) is INamedTypeSymbol type && !Made(type))
                {
                    found = [.. (await SymbolFinder.FindDerivedClassesAsync(type, solution, transitive: true, projects: null, cancel).ConfigureAwait(false))
                        .Where(Made).Select(d => d.ToDisplayString(ListedNames.Type)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
                }
            }
            return runs[(test.Key.Assembly, test.Key.Type)] = found;

            // A static type's tests run with none made of it.
            static bool Made(INamedTypeSymbol type) => (!type.IsAbstract || type.IsStatic) && !type.IsGenericType;
        }

        /// <summary>What the members begun from use of the solution's, in the order of the code.</summary>
        public async Task<IReadOnlyList<Node>> CallsAsync(IReadOnlyList<Node> from, CancellationToken cancel)
        {
            List<Node> called = [];
            foreach (Node node in from.Where(n => n.Member is not null))
            {
                foreach ((Project project, Document document) in node.Path is { } path ? DocumentsAt(path).Where(d => d.Project.AssemblyName == node.Key.Assembly) : [])
                {
                    DocumentDependencies read = (await ReadsOfAsync(project, [document], cancel).ConfigureAwait(false))[0];
                    foreach (Use use in read.Uses.Where(u => u.FromMember == node.Key.Member && u.ToMember is not null).OrderBy(u => u.At.Line).ThenBy(u => u.At.Character))
                    {
                        Key key = new(use.ToAssembly, use.ToType, use.ToMember);
                        if (!called.Concat(from).Any(c => c.Key.Is(key)) && await DeclaredAsync(key, use.ToFile, cancel).ConfigureAwait(false) is { } target)
                        {
                            called.Add(target with { Use = use.At, Times = use.Count });
                        }
                    }
                }
            }
            return called;
        }

        /// <summary>Climbs from members to all that reach them, past each level climbed whole only as <paramref name="goesOn"/>
        /// says and while they are not too many; false where more was left to climb.</summary>
        public async Task<bool> UpAsync(IReadOnlyList<Node> from, Func<int, bool> goesOn, CancellationToken cancel)
        {
            begun.UnionWith(from.Select(n => n.Key));
            IReadOnlyList<Node> now = from;
            for (int level = 1; now.Count > 0; level++)
            {
                if (reached.Count > MostReached || !goesOn(level - 1))
                {
                    return false;
                }
                // What is looked for: each member, and those it overrides or implements, a call of which may come to it.
                Dictionary<(string Assembly, string Id), Node> sought = [];
                foreach (Node node in now)
                {
                    sought.TryAdd((node.Key.Assembly, node.Key.Member ?? node.Key.Type), node);
                    foreach ((string Assembly, string Id) above in node.Member?.Above ?? [])
                    {
                        sought.TryAdd(above, node);
                    }
                }
                List<Node> next = [];
                foreach (Project project in UsersOf(sought.Keys.Select(s => s.Assembly)))
                {
                    foreach (DocumentDependencies read in await HoldingAsync(project, sought.Keys.Select(s => s.Id), cancel).ConfigureAwait(false))
                    {
                        Take(project, read, sought, level, next);
                    }
                }
                now = next;
                Whole = level;
            }
            return true;
        }

        private void Take(Project project, DocumentDependencies read, Dictionary<(string Assembly, string Id), Node> sought, int level, List<Node> next)
        {
            foreach (Use use in read.Uses)
            {
                // A type is reached through any of its members.
                Node? below = use.ToMember is { } member && sought.TryGetValue((use.ToAssembly, member), out Node? used) ? used : sought.GetValueOrDefault((use.ToAssembly, use.ToType));
                Key key = new(project.AssemblyName, use.FromType, use.FromMember, project.FilePath);
                if (below is null || begun.Contains(key) || key.Type == below.Key.Type && below.Key.Member is null || reached.ContainsKey(key))
                {
                    continue;
                }
                if (Declared(project, read, use.FromType, use.FromMember) is { } user)
                {
                    reached[key] = user = user with
                    {
                        Level = level, Through = below, Use = use.At, Times = use.Count,
                        // Called in one place, it is called, whatever else hands it on.
                        Hands = use.Handed && read.Uses.All(u => u.Handed || (u.FromType, u.FromMember, u.ToType, u.ToMember) != (use.FromType, use.FromMember, use.ToType, use.ToMember)),
                    };
                    // What a type says of itself (its bases, its attributes) is not what its every user runs.
                    if (user.Member is not null)
                    {
                        next.Add(user);
                    }
                }
            }
        }

        /// <summary>The projects whose code may use what assemblies declare: those building them, and every one that
        /// references one of those, through others too.</summary>
        private IEnumerable<Project> UsersOf(IEnumerable<string> assemblies)
        {
            HashSet<string> users = new(assemblies.Distinct(StringComparer.Ordinal).SelectMany(Building).Select(p => p.FilePath!), PathNames.Comparer);
            bool more = users.Count > 0;
            while (more)
            {
                more = false;
                foreach ((string path, Project project) in chosen.ByPath)
                {
                    more |= !users.Contains(path) && project.ProjectReferences.Any(r => solution.GetProject(r.ProjectId)?.FilePath is { } other && users.Contains(other)) && users.Add(path);
                }
            }
            return users.Select(path => chosen.ByPath[path]);
        }

        /// <summary>The projects building an assembly of a name, which several may share (two samples' App).</summary>
        private IEnumerable<Project> Building(string assembly) => chosen.ByPath.Values.Where(p => p.AssemblyName == assembly);

        /// <summary>What is declared of a key, in the file it is known to be in first, else in any of its project's that names it;
        /// null where none is found.</summary>
        private async Task<Node?> DeclaredAsync(Key key, string? file, CancellationToken cancel)
        {
            foreach (Project project in Building(key.Assembly))
            {
                Document[] known = [.. project.Documents.Where(d => d.FilePath is { } path && file is not null && PathNames.Same(path, file))];
                // Else another part of a partial type.
                if ((In(project, await ReadsOfAsync(project, known, cancel).ConfigureAwait(false))
                    ?? In(project, await HoldingAsync(project, [key.Member ?? key.Type], cancel).ConfigureAwait(false))) is { } there)
                {
                    return there;
                }
            }
            return null;

            Node? In(Project project, IReadOnlyList<DocumentDependencies> reads) => reads.Select(read => Declared(project, read, key.Type, key.Member)).FirstOrDefault(found => found is not null);
        }

        /// <summary>What the documents of a project that may use any of some members hold, as their names tell.</summary>
        private async Task<IReadOnlyList<DocumentDependencies>> HoldingAsync(Project project, IEnumerable<string> ids, CancellationToken cancel)
        {
            Sought sought = Sought.Of(ids);
            List<Document> holding = [];
            foreach (Document document in project.Documents)
            {
                if (sought.MayBeIn(await names(document, cancel).ConfigureAwait(false)))
                {
                    holding.Add(document);
                }
            }
            return await ReadsOfAsync(project, holding, cancel).ConfigureAwait(false);
        }

        private static Node? Declared(Project project, DocumentDependencies read, string type, string? member) =>
            member is null ? read.Types.FirstOrDefault(t => t.Id == type) is { } named ? NodeOf(project, named) : null
                : read.Members.FirstOrDefault(m => m.Id == member) is { } declared ? NodeOf(project, read, declared) : null;

        private static Task<IReadOnlyList<DocumentDependencies>> ReadsOfAsync(Project project, IReadOnlyList<Document> documents, CancellationToken cancel) =>
            Reads.OfAsync(project, documents, ReadAsync, cancel);

        private static Node NodeOf(Project project, DocumentDependencies read, DeclaredMember member) =>
            new(new Key(project.AssemblyName, member.Type, member.Id, project.FilePath), $"{read.Types.FirstOrDefault(t => t.Id == member.Type)?.Name ?? member.Type}.{member.Name}", member.Kind, member.Path, member.At, member.Lines, member)
            {
                // Run before each of its type's tests.
                Before = member.Id.Contains(".#ctor", StringComparison.Ordinal) || member.Kind == "field" ? [.. read.Members.Where(m => m.Type == member.Type).SelectMany(m => m.Attributes)] : [],
            };

        private static Node NodeOf(Project project, DeclaredType type) => new(new Key(project.AssemblyName, type.Id, null, project.FilePath), type.Name, type.Kind, type.Path, type.At, type.Lines, null);
    }

    /// <summary>What a document using any of some members holds, for its index of names to tell those that can't: their names,
    /// or the syntax that uses one unnamed.</summary>
    private sealed record Sought(IReadOnlySet<string> Words, bool Makes, bool Indexes, bool Any)
    {
        public static Sought Of(IEnumerable<string> ids)
        {
            HashSet<string> words = new(StringComparer.Ordinal);
            bool makes = false, indexes = false, any = false;
            foreach (string id in ids)
            {
                // "M:Shop.Box`1.Take``1(System.Int32)": the kind, the type's path, the member's name, then its parameters.
                int parameters = id.IndexOf('(', StringComparison.Ordinal);
                string[] path = (parameters < 0 ? id : id[..parameters]).Split(':')[^1].Split('.', '#');
                string last = Bare(path[^1]);
                if (path[^1] is "ctor" or "cctor")
                {
                    makes = true;
                    last = Bare(path.SkipLast(1).Last(p => p.Length > 0));
                }
                // An operator's use has no name, and an id that is none tells nothing of it.
                any |= last.StartsWith("op_", StringComparison.Ordinal) || !id.Contains(':', StringComparison.Ordinal);
                indexes |= parameters >= 0 && id.StartsWith("P:", StringComparison.Ordinal);
                words.Add(last);
                // An attribute is used without the end of its name.
                if (last.EndsWith("Attribute", StringComparison.Ordinal))
                {
                    words.Add(last[..^"Attribute".Length]);
                }
            }
            return new Sought(words, makes, indexes, any);

            static string Bare(string part) => part.IndexOf('`', StringComparison.Ordinal) is var at and >= 0 ? part[..at] : part;
        }

        public bool MayBeIn(INamesHeld held) => Any || Words.Any(held.MayHold) || Indexes && held.Indexes || Makes && held.Makes;
    }
}

/// <summary>What a document's index of names says it may hold: a name, a constructor called with no name (<c>new()</c>, or
/// <c>this</c> or <c>base</c> before a constructor's body), and an indexer's use.</summary>
internal interface INamesHeld
{
    bool MayHold(string name);

    bool Makes { get; }

    bool Indexes { get; }
}
