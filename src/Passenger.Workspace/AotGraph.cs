using System.Buffers.Text;
using System.Runtime.InteropServices;

namespace Passenger.Workspace;

/// <summary>An assembly the native AOT compiler was given: its file, the package it is of (null for .NET's own and the
/// project's), and whether it is the person's own code.</summary>
public sealed record AotAssembly(string Path, string? Package, bool Own)
{
    public string Name { get; } = System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>What the native AOT compiler says of why each thing is in a program: each node of its graph and all that ask for
/// it, read as it writes them, millions of lines of them, a node kept as its name's key, its assembly and what it is, never
/// as text.</summary>
internal sealed class AotGraph
{
    [Flags]
    public enum Node : byte
    {
        None = 0,

        /// <summary>A method of the person's own.</summary>
        Own = 1,

        /// <summary>It is in the program only once both that ask for it are.</summary>
        Both = 2,

        /// <summary>The thing itself, not what comes with it: a member's code, a type.</summary>
        Itself = 4,

        /// <summary>A generic virtual member called, which the compiler links to each of its implementations in the program.</summary>
        GenericCall = 8,
    }

    private static readonly byte[] GenericCall = "__GVMDependenciesNode_"u8.ToArray(), GenericAnswer = "__GVMImplNode_"u8.ToArray();
    private static readonly byte[] Pair = "Reason=\"Primary\""u8.ToArray();

    /// <summary>The start the compiler writes for a program, of nobody's code.</summary>
    private static readonly byte[] Startup = "_Module_"u8.ToArray();

    private readonly AotAssembly[] assemblies;

    /// <summary>The assemblies by the first byte of their names as the graph writes them, the longest first.</summary>
    private readonly (byte[] Name, short Index)[][] byFirst = new (byte[], short)[128][];
    private readonly List<int> froms = [];
    private readonly List<int> tos = [];

    /// <summary>The types made, by key, until the links come, and what answers a call of a generic virtual member: its node, by
    /// the keys its type may have, the likeliest first.</summary>
    private readonly Dictionary<ulong, List<int>> made = [];
    private readonly Dictionary<int, ulong[]> answers = [];
    private byte[] label = new byte[1024];
    private (int[] Starts, int[] Nodes) askers = ([], []);
    private (int[] Starts, int[] Nodes) asked = ([], []);

    private AotGraph(IReadOnlyList<AotAssembly> assemblies)
    {
        this.assemblies = [.. assemblies];
        foreach (IGrouping<byte, (byte[] Name, short Index)> first in assemblies.Select((a, i) => (Name: System.Text.Encoding.UTF8.GetBytes(AotNames.OfAssembly(a.Name) + "_"), Index: (short)i)).GroupBy(a => a.Name[0]))
        {
            byFirst[first.Key & 0x7F] = [.. first.OrderByDescending(a => a.Name.Length)];
        }
    }

    public List<ulong> Keys { get; } = [];

    public List<short> Assemblies { get; } = [];

    public List<Node> Kinds { get; } = [];

    public AotAssembly? AssemblyOf(int node) => Assemblies[node] is >= 0 and short index ? assemblies[index] : null;

    /// <summary>The package, or the assembly of .NET's, a name no node has is of, by its beginning; empty where none is known.</summary>
    public string Whose(string name) => assemblies.Where(a => name == a.Name || name.StartsWith(a.Name + ".", StringComparison.Ordinal)).MaxBy(a => a.Name.Length) is { } whose ? whose.Package ?? whose.Name : string.Empty;

    /// <summary>The nodes that ask for one.</summary>
    public ReadOnlySpan<int> AskersOf(int node) => askers.Nodes.AsSpan(askers.Starts[node], askers.Starts[node + 1] - askers.Starts[node]);

    /// <summary>The nodes one asks for.</summary>
    public ReadOnlySpan<int> AskedBy(int node) => asked.Nodes.AsSpan(asked.Starts[node], asked.Starts[node + 1] - asked.Starts[node]);

    /// <summary>Reads a graph to its end, as the compiler writes it; null for one that ends before its own does.</summary>
    /// <param name="links">Whether its links are read too; its nodes alone say whose each thing is.</param>
    /// <param name="read">Told each time some of it has come.</param>
    public static async Task<AotGraph?> ReadAsync(Stream stream, IReadOnlyList<AotAssembly> assemblies, bool links, Func<Task> read)
    {
        AotGraph graph = new(assemblies);
        byte[] buffer = new byte[1 << 20];
        int held = 0;
        bool whole = false;
        while (!whole)
        {
            if (held == buffer.Length)
            {
                Array.Resize(ref buffer, buffer.Length * 2);
            }
            int came = await stream.ReadAsync(buffer.AsMemory(held)).ConfigureAwait(false);
            if (came == 0)
            {
                break;
            }
            await read().ConfigureAwait(false);
            held += came;
            int taken = graph.Take(buffer.AsSpan(0, held), links, out whole);
            buffer.AsSpan(taken, held - taken).CopyTo(buffer);
            held -= taken;
        }
        if (whole)
        {
            graph.Link();
        }
        return whole ? graph : null;
    }

    /// <summary>Takes the whole lines there are; how many bytes they were, and whether the last to read was among them.</summary>
    private int Take(ReadOnlySpan<byte> text, bool links, out bool whole)
    {
        int at = 0;
        whole = false;
        while (!whole && text[at..].IndexOf((byte)'\n') is >= 0 and int length)
        {
            ReadOnlySpan<byte> line = text.Slice(at, length).Trim(" \r"u8);
            at += length + 1;
            if (line.StartsWith("<Node Id=\""u8))
            {
                TakeNode(line["<Node Id=\""u8.Length..]);
            }
            else if (line.StartsWith("<Link Source=\""u8))
            {
                TakeLink(line["<Link Source=\""u8.Length..]);
            }
            whole = line.StartsWith(links ? "</Links>"u8 : "<Links>"u8);
        }
        return at;
    }

    private void TakeNode(ReadOnlySpan<byte> line)
    {
        if (!Utf8Parser.TryParse(line, out int id, out int digits) || line[digits..] is not { Length: > 9 } rest || !rest.StartsWith("\" Label=\""u8))
        {
            return;
        }
        rest = rest["\" Label=\""u8.Length..];
        ReadOnlySpan<byte> written = Unescaped(rest[..Math.Max(0, rest.LastIndexOf("\" />"u8))]);
        while (Keys.Count <= id)
        {
            Keys.Add(0);
            Assemblies.Add(-1);
            Kinds.Add(Node.None);
        }
        if (AotNames.VirtualCall(written) is { } called)
        {
            Keys[id] = called;
            return;
        }
        bool answer = written.StartsWith(GenericAnswer);
        Kinds[id] = written.StartsWith(GenericCall) ? Node.GenericCall : Node.None;
        ReadOnlySpan<byte> named = answer ? written[GenericAnswer.Length..] : AotNames.Named(written);
        (byte[] Name, short Index)[]? names = named.IsEmpty ? null : byFirst[named[0] & 0x7F];
        foreach ((byte[] name, short index) in names ?? [])
        {
            if (named.StartsWith(name))
            {
                ReadOnlySpan<byte> own = named[name.Length..];
                (Keys[id], Assemblies[id]) = (AotNames.Key(own), index);
                if (answer)
                {
                    answers[id] = TypesOf(own);
                    break;
                }
                bool type = written.StartsWith("_ZTV"u8), itself = type && written.EndsWith(" constructed"u8) || named.Length == written.Length || written.StartsWith("Tentative "u8);
                Kinds[id] = !itself ? Node.None
                    : assemblies[index].Own && !type && own.IndexOf("__"u8) > 0 && !own.StartsWith(Startup) ? Node.Own | Node.Itself : Node.Itself;
                if (type && written.EndsWith(" constructed"u8))
                {
                    if (!made.TryGetValue(Keys[id], out List<int>? nodes))
                    {
                        made.Add(Keys[id], nodes = []);
                    }
                    nodes.Add(id);
                }
                break;
            }
        }
    }

    /// <summary>The keys a member's type may have, whose name ends at one of the "__" in the member's.</summary>
    private static ulong[] TypesOf(ReadOnlySpan<byte> member)
    {
        List<ulong> types = [];
        for (int end = member.LastIndexOf("__"u8); end > 0; end = member[..(end + 1)].LastIndexOf("__"u8))
        {
            types.Add(AotNames.Key(member[..end]));
        }
        return [.. types.Distinct()];
    }

    private int Joined(params ReadOnlySpan<int> askers)
    {
        int id = Keys.Count;
        Keys.Add(0);
        Assemblies.Add(-1);
        Kinds.Add(Node.None);
        foreach (int asker in askers)
        {
            froms.Add(asker);
            tos.Add(id);
        }
        return id;
    }

    private void TakeLink(ReadOnlySpan<byte> line)
    {
        if (Utf8Parser.TryParse(line, out int from, out int digits) && line[digits..] is { Length: > 10 } rest && rest.StartsWith("\" Target=\""u8)
            && Utf8Parser.TryParse(rest["\" Target=\""u8.Length..], out int to, out _) && from < Keys.Count && to < Keys.Count)
        {
            if (Kinds[from].HasFlag(Node.GenericCall) && answers.TryGetValue(to, out ulong[]? types) && types.Select(made.GetValueOrDefault).FirstOrDefault(m => m is not null) is { } any)
            {
                // The compiler links the call to every answer in the program, saying nothing of the type that has it there.
                from = Joined(from, any is [var alone] ? alone : Joined(CollectionsMarshal.AsSpan(any)));
                Kinds[from] = Node.Both;
            }
            froms.Add(from);
            tos.Add(to);
            if (rest.IndexOf(Pair) >= 0)
            {
                Kinds[to] |= Node.Both;
            }
        }
    }

    private void Link()
    {
        made.Clear();
        answers.Clear();
        (askers, asked) = (By(tos, froms), By(froms, tos));
        froms.Clear();
        tos.Clear();
        froms.TrimExcess();
        tos.TrimExcess();
    }

    /// <summary>The links' <paramref name="others"/> by their <paramref name="ends"/>: where each node's begin, and all of them.</summary>
    private (int[] Starts, int[] Nodes) By(List<int> ends, List<int> others)
    {
        int[] starts = new int[Keys.Count + 1], nodes = new int[ends.Count];
        foreach (int end in ends)
        {
            starts[end + 1]++;
        }
        for (int i = 0; i < Keys.Count; i++)
        {
            starts[i + 1] += starts[i];
        }
        int[] next = starts[..^1];
        for (int i = 0; i < ends.Count; i++)
        {
            nodes[next[ends[i]]++] = others[i];
        }
        return (starts, nodes);
    }

    /// <summary>A label as it was before XML had it: its angle brackets, ampersands and quotes.</summary>
    private ReadOnlySpan<byte> Unescaped(ReadOnlySpan<byte> escaped)
    {
        if (!escaped.Contains((byte)'&'))
        {
            return escaped;
        }
        if (label.Length < escaped.Length)
        {
            label = new byte[escaped.Length * 2];
        }
        int length = 0;
        while (!escaped.IsEmpty)
        {
            int plain = escaped.IndexOf((byte)'&');
            plain = plain < 0 ? escaped.Length : plain;
            escaped[..plain].CopyTo(label.AsSpan(length));
            length += plain;
            escaped = escaped[plain..];
            if (escaped.IsEmpty)
            {
                break;
            }
            (byte sign, int taken) = escaped.StartsWith("&lt;"u8) ? ((byte)'<', 4) : escaped.StartsWith("&gt;"u8) ? ((byte)'>', 4) : escaped.StartsWith("&quot;"u8) ? ((byte)'"', 6)
                : escaped.StartsWith("&amp;"u8) ? ((byte)'&', 5) : ((byte)'&', 1);
            label[length++] = sign;
            escaped = escaped[taken..];
        }
        return label.AsSpan(0, length);
    }
}
