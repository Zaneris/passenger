using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Passenger.Core;

namespace Passenger.Debugger;

/// <summary>A stretch of a source file's lines that a method's code reaches, by its first and last (from one), and whether it is a
/// lambda's or local function's written in the method, whose own names the method lacks.</summary>
public readonly record struct MethodStretch(int First, int Last, bool Nested = false);

public partial class ModuleMetadataReader
{
    /// <summary>Each document's methods by the first and last line their statements reach there, and how many updates had been
    /// applied as they were read.</summary>
    private readonly Dictionary<string, (int Generations, (int Token, MethodStretch Reach)[] Methods)> _reaches = new(StringComparer.Ordinal);

    private readonly Dictionary<(int Token, int? Version, string Document), (int Generations, IReadOnlyList<MethodStretch> Lines)> _methodLines = [];

    /// <summary>The stretches of a document's lines a method's code reaches, in order: from its first statement to its last,
    /// those of a lambda or local function in it told apart, and less the lines of any other method written within them (a Razor
    /// file's code between its markup). A line on which a statement of its own begins or ends is its own. Empty where it has none
    /// there.</summary>
    internal IReadOnlyList<MethodStretch> MethodLines(int methodToken, int? version, string document)
    {
        if (_methodLines.TryGetValue((methodToken, version, document), out (int Generations, IReadOnlyList<MethodStretch> Lines) kept) && kept.Generations == _generations.Count)
        {
            return kept.Lines;
        }
        IReadOnlyList<MethodStretch> lines = LinesOwned([.. PointsIn(methodToken, version, document).Select(point => (point.StartLine, point.EndLine))],
            [.. ReachesIn(document).Where(method => method.Token != methodToken).Select(method => method.Reach)]);
        _methodLines[(methodToken, version, document)] = (_generations.Count, lines);
        return lines;
    }

    /// <summary>The lines from the first of a method's statements to the last, in stretches, by the narrower reaches of others
    /// that hold them.</summary>
    internal static List<MethodStretch> LinesOwned(IReadOnlyList<(int First, int Last)> statements, IReadOnlyList<MethodStretch> others)
    {
        List<MethodStretch> owned = [];
        if (statements.Count == 0)
        {
            return owned;
        }
        int first = statements.Min(s => s.First);
        int last = statements.Max(s => s.Last);
        HashSet<int> own = [.. statements.SelectMany(s => new[] { s.First, s.Last })];
        MethodStretch[] within = [.. others.Where(o => o.Last - o.First < last - first && o.First <= last && o.Last >= first)];
        for (int line = first; line <= last; line++)
        {
            MethodStretch[] holding = own.Contains(line) ? [] : [.. within.Where(o => o.First <= line && line <= o.Last)];
            if (holding.Any(o => !o.Nested))
            {
                continue;
            }
            bool nested = holding.Length > 0;
            if (owned.Count > 0 && owned[^1].Last == line - 1 && owned[^1].Nested == nested)
            {
                owned[^1] = owned[^1] with { Last = line };
            }
            else
            {
                owned.Add(new MethodStretch(line, line, nested));
            }
        }
        return owned;
    }

    private (int Token, MethodStretch Reach)[] ReachesIn(string document)
    {
        if (_reaches.TryGetValue(document, out (int Generations, (int, MethodStretch)[] Methods) kept) && kept.Generations == _generations.Count)
        {
            return kept.Methods;
        }
        List<(int Token, MethodStretch Reach)> reaches = [];
        foreach (int token in MethodsWithPoints(document))
        {
            Point[] points = [.. PointsIn(token, null, document)];
            if (points.Length > 0)
            {
                reaches.Add((token, new MethodStretch(points.Min(point => point.StartLine), points.Max(point => point.EndLine), IsNested(token))));
            }
        }
        (int, MethodStretch)[] methods = [.. reaches];
        _reaches[document] = (_generations.Count, methods);
        return methods;
    }

    /// <summary>Whether a method, or the one a state machine's MoveNext runs the body of, is a lambda or a local function.</summary>
    private bool IsNested(int methodToken)
    {
        MethodDefinitionHandle handle = MetadataTokens.MethodDefinitionHandle(GetStateMachineKickoffMethodToken(methodToken) ?? methodToken);
        if (MetadataTokens.GetRowNumber(handle) > _peMetadataReader.GetTableRowCount(TableIndex.MethodDef))
        {
            return false;
        }
        string name = _peMetadataReader.GetString(_peMetadataReader.GetMethodDefinition(handle).Name);
        return CompilerNames.WrittenIn(name) is not null || MadeName.IsVisualBasicLambda(name);
    }

    private IEnumerable<Point> PointsIn(int methodToken, int? version, string document) =>
        Points(methodToken, version).Where(point => !point.IsHidden && point.Document == document);
}
