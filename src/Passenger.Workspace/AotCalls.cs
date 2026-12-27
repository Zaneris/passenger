using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Passenger.Workspace;

/// <summary>What the native AOT compiler found that a call of the person's code brings into the program all by itself: the
/// package it is in, or .NET's own assembly, and which of the findings.</summary>
public sealed record AotCall(AotSite Site, string From, IReadOnlyList<int> Findings);

/// <summary>What was found in a package, or an assembly of .NET's, that no one call brings in.</summary>
public sealed record AotUnplaced(string From, IReadOnlyList<int> Findings);

/// <summary>What the native AOT compiler found, at the calls of the person's code that bring it in. The compiler's graph says
/// what each thing in the program asks for, and what is there only once two others are, so what a call brings is followed
/// from it as the compiler would were it the program's only one: what two calls each bring stands at both, and what takes
/// two of them together at neither.</summary>
internal static partial class AotCalls
{
    /// <summary>The most steps through a graph: a minute's or so, in a program of very many calls. Those not followed by then
    /// have what they bring said of the project.</summary>
    private const long MostSteps = 4_000_000_000;

    /// <summary>A generic method's type parameters after its name, never the brackets a closure's or an iterator's own begins with.</summary>
    [GeneratedRegex(@"(?<=\w)<[^<>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex TypeParameters();

    /// <summary>The keys a finding's member may have in the graph: the compiler writes a type and its member with the same dot
    /// between them as inside either, and a property's accessor after its name; last its type's, as what a member's declaration
    /// alone is found wrong with is in the program with the type.</summary>
    public static IEnumerable<ulong> KeysOf(string member)
    {
        int end = member.LastIndexOf(')') < 0 ? -1 : Opening(member);
        string name = TypeParameters().Replace(end < 0 ? member : member[..end], string.Empty);
        for (int dot = name.LastIndexOf('.'); dot > 0; dot = name.LastIndexOf('.', dot - 1))
        {
            // ".cctor" keeps its own dot.
            int cut = name[dot - 1] == '.' ? dot - 1 : dot;
            (string type, string own) = (name[..cut], name[(cut + 1)..]);
            yield return AotNames.OfMember(type, own);
            if (own.Split('`')[0] == type[(type.LastIndexOf('.') + 1)..].Split('`')[0])
            {
                yield return AotNames.OfMember(type, ".ctor");
            }
            if (own.EndsWith(".get", StringComparison.Ordinal) || own.EndsWith(".set", StringComparison.Ordinal))
            {
                yield return AotNames.OfMember(type, $"{own[^3..]}_{own[..^4]}");
            }
            dot = cut;
        }
        for (int dot = end < 0 ? name.Length : name.LastIndexOf('.'); dot > 0; dot = name.LastIndexOf('.', dot - 1))
        {
            yield return AotNames.OfType(name[..dot]);
        }
    }

    /// <summary>Where a member's parameters begin, which may hold parentheses of their own.</summary>
    private static int Opening(string member)
    {
        int depth = 0;
        for (int i = member.Length - 1; i >= 0; i--)
        {
            depth += member[i] == ')' ? 1 : member[i] == '(' ? -1 : 0;
            if (depth == 0 && member[i] == '(')
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>What each statement brings, one entry for each package or assembly in it, under the call that brings the most of
    /// it; and what none does. A finding in the person's own code is in neither: its own place says it all.</summary>
    public static (IReadOnlyList<AotCall> Calls, IReadOnlyList<AotUnplaced> Unplaced) Of(IReadOnlyList<AotFinding> findings, AotGraph graph, AotSites sites, CancellationToken cancel)
    {
        Dictionary<ulong, List<int>> nodes = [];
        string?[] members = [.. findings.Select(f => f.Member).Distinct()];
        HashSet<ulong> wanted = [.. members.OfType<string>().SelectMany(KeysOf)];
        for (int i = 0; i < graph.Keys.Count; i++)
        {
            if (graph.Kinds[i].HasFlag(AotGraph.Node.Itself) && wanted.Contains(graph.Keys[i]))
            {
                (CollectionsMarshal.GetValueRefOrAddDefault(nodes, graph.Keys[i], out _) ??= []).Add(i);
            }
        }
        Dictionary<string, List<int>> byMember = members.OfType<string>().ToDictionary(m => m, m => KeysOf(m).Select(nodes.GetValueOrDefault).FirstOrDefault(n => n is not null) ?? []);
        // Overloads share their nodes, as the graph tells them apart by a number alone.
        Dictionary<int, List<string>> foundAt = [];
        foreach ((string member, List<int> at) in byMember)
        {
            foreach (int node in at)
            {
                (CollectionsMarshal.GetValueRefOrAddDefault(foundAt, node, out _) ??= []).Add(member);
            }
        }
        ILookup<string, int> byName = Enumerable.Range(0, findings.Count).ToLookup(i => findings[i].Member ?? string.Empty);
        string From(string member) => byMember.GetValueOrDefault(member) is [var node, ..] && graph.AssemblyOf(node) is { } assembly ? assembly.Package ?? assembly.Name : graph.Whose(member);

        Reach reach = new(graph, [.. foundAt.Keys], cancel);
        Dictionary<(AotSite Statement, string Member), string> brought = [];
        Dictionary<(AotSite Statement, string From, string Called), int> most = [];
        for (int method = 0; method < graph.Keys.Count && reach.Steps < MostSteps; method++)
        {
            if (graph.Kinds[method].HasFlag(AotGraph.Node.Own) && reach.IsNear(method))
            {
                foreach ((AotSite site, string member) in BroughtBy(method))
                {
                    AotSite statement = site with { Called = string.Empty };
                    if (brought.TryAdd((statement, member), site.Called) || brought[(statement, member)] != site.Called)
                    {
                        CollectionsMarshal.GetValueRefOrAddDefault(most, (statement, From(member), site.Called), out _) += byName[member].Count();
                    }
                }
            }
        }

        AotCall[] calls = [.. brought.Keys.GroupBy(b => (b.Statement, From: From(b.Member)))
            .Select(e => new AotCall(e.Key.Statement with { Called = most.Where(m => m.Key.Statement == e.Key.Statement && m.Key.From == e.Key.From).MaxBy(m => m.Value).Key.Called },
                e.Key.From, [.. e.SelectMany(b => byName[b.Member]).Order()]))
            .OrderBy(c => c.Site.File, StringComparer.Ordinal).ThenBy(c => c.Site.Line).ThenBy(c => c.Site.Column).ThenBy(c => c.From, StringComparer.Ordinal)];
        HashSet<string> placed = [.. brought.Keys.Select(b => b.Member)];
        return (calls, [.. byName.Where(m => !placed.Contains(m.Key) && !(byMember.GetValueOrDefault(m.Key) is [var node, ..] && graph.AssemblyOf(node) is { Own: true }))
            .GroupBy(m => From(m.Key)).OrderBy(u => u.Key, StringComparer.Ordinal).Select(u => new AotUnplaced(u.Key, [.. u.SelectMany(m => m).Order()]))]);

        // What each call of a method brings alone; what the method brings only by several of them stands at the one it is whole with.
        IEnumerable<(AotSite, string)> BroughtBy(int method)
        {
            string[] whole = [.. MembersOf(reach.From([method]))];
            if (whole.Length == 0)
            {
                yield break;
            }
            List<(AotSite Site, int[] Asks)> calls = [.. sites.In(graph.Keys[method]).Select(n => (n.Site, Asks: Asked(method, n))).Where(c => c.Asks.Length > 0)];
            HashSet<string> left = [.. whole];
            foreach ((AotSite site, int[] asks) in calls)
            {
                foreach (string member in MembersOf(reach.From(asks)))
                {
                    left.Remove(member);
                    yield return (site, member);
                }
            }
            HashSet<int> sofar = [];
            foreach ((AotSite site, int[] asks) in calls)
            {
                sofar.UnionWith(asks);
                foreach (string member in left.Count == 0 ? [] : MembersOf(reach.From([.. sofar])))
                {
                    if (left.Remove(member))
                    {
                        yield return (site, member);
                    }
                }
            }
        }

        int[] Asked(int method, AotSites.Named named)
        {
            List<int> asked = [];
            foreach (int node in graph.AskedBy(method))
            {
                if ((graph.Keys[node] == named.Member || graph.Keys[node] == named.Type) && !graph.Kinds[node].HasFlag(AotGraph.Node.Own))
                {
                    asked.Add(node);
                }
            }
            return [.. asked.Distinct().Order()];
        }

        string[] MembersOf(IReadOnlyList<int> found) => [.. found.SelectMany(n => foundAt[n]).Distinct()];
    }

    /// <summary>What comes into a program with some of its nodes: all they ask for, and all that asks for, but for what one of
    /// the person's other methods does, over what .NET's own start brings.</summary>
    private sealed class Reach
    {
        private readonly AotGraph graph;
        private readonly CancellationToken cancel;

        /// <summary>The nodes that may lead to a finding, none but which are ever followed.</summary>
        private readonly bool[] near;
        private readonly bool[] sought;
        private readonly int[] rounds;
        private readonly Dictionary<string, IReadOnlyList<int>> known = [];
        private int round;

        public Reach(AotGraph graph, IReadOnlyList<int> sought, CancellationToken cancel)
        {
            (this.graph, this.cancel) = (graph, cancel);
            (near, this.sought, rounds) = (new bool[graph.Keys.Count], new bool[graph.Keys.Count], new int[graph.Keys.Count]);
            Stack<int> next = new(sought);
            foreach (int node in sought)
            {
                (near[node], this.sought[node]) = (true, true);
            }
            while (next.TryPop(out int node))
            {
                foreach (int asker in graph.AskersOf(node))
                {
                    if (!near[asker])
                    {
                        near[asker] = true;
                        if (!graph.Kinds[asker].HasFlag(AotGraph.Node.Own))
                        {
                            next.Push(asker);
                        }
                    }
                }
            }
            // What nothing asks for is there from the start, and what it brings is in every round's.
            Follow([.. Enumerable.Range(0, near.Length).Where(n => near[n] && graph.AskersOf(n).IsEmpty && !graph.Kinds[n].HasFlag(AotGraph.Node.Own))], Always);
        }

        private const int Always = int.MaxValue;

        public long Steps { get; private set; }

        public bool IsNear(int node) => near[node];

        /// <summary>The findings' nodes that come with some others.</summary>
        public IReadOnlyList<int> From(int[] nodes)
        {
            string asked = string.Join(' ', nodes);
            if (!known.TryGetValue(asked, out IReadOnlyList<int>? found))
            {
                cancel.ThrowIfCancellationRequested();
                known.Add(asked, found = Follow(nodes, ++round));
            }
            return found;
        }

        private List<int> Follow(int[] nodes, int mark)
        {
            List<int> found = [];
            Stack<int> next = new();
            foreach (int node in nodes)
            {
                Take(node);
            }
            while (next.TryPop(out int node))
            {
                foreach (int asked in graph.AskedBy(node))
                {
                    Steps++;
                    if (near[asked] && (!graph.Kinds[asked].HasFlag(AotGraph.Node.Both) || AreThere(graph.AskersOf(asked))))
                    {
                        Take(asked);
                    }
                }
            }
            return found;

            void Take(int node)
            {
                if (!near[node] || IsThere(node))
                {
                    return;
                }
                rounds[node] = mark;
                if (sought[node])
                {
                    found.Add(node);
                }
                // The person's other methods answer for what they bring.
                if (!graph.Kinds[node].HasFlag(AotGraph.Node.Own) || nodes.Contains(node))
                {
                    next.Push(node);
                }
            }

            bool IsThere(int node) => rounds[node] == mark || rounds[node] == Always;

            bool AreThere(ReadOnlySpan<int> askers)
            {
                foreach (int asker in askers)
                {
                    if (!IsThere(asker))
                    {
                        return false;
                    }
                }
                return true;
            }
        }
    }
}
