using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Passenger.App.CSharp;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.Mcp;

/// <summary>Code clones for an agent, as Find Code Clones and Find Clones of Selection find them in the window, after the
/// same wait for the C# language server (<see cref="WholeCodeServerAsync"/>): one request of Passenger's extension where an
/// agent would read every file.</summary>
public sealed partial class PassengerTools
{
    /// <summary>The most clones a group lists over the solution: a statement repeated hundreds of times lists the rest only
    /// where an agent asks of one of them.</summary>
    private const int MostClonesListed = 20;

    /// <summary>A group of clones as an agent reads it: exact or renamed, the percent of tokens written alike, how many
    /// statements and lines each clone has, and each clone's place.</summary>
    public sealed record ClonesAnswer(string Kind, int Alike, int Statements, int Lines, IReadOnlyList<CloneAnswer> Clones)
    {
        /// <summary>How many more clones the group has, left out, and how to read them.</summary>
        public string? More { get; init; }
    }

    /// <summary>A clone's file, first and last lines, and the member it is in.</summary>
    public sealed record CloneAnswer(string Path, int Line, int EndLine, string Member);

    [McpServerTool(Name = McpTools.CodeDuplicates, Title = "Duplicated code", ReadOnly = true), Description(
        "Code clones in the C# code (within may name a project file, for its project's): runs of whole statements the same (exact) or the same but " +
        "for names and literals (renamed; alike, the percent of tokens written alike), the most code repeated first, each " +
        "clone's lines and member. path with line and endLine finds the statements on those lines anywhere in the solution. " +
        "tokens is the fewest a clone holds (50).")]
    public Task<CallToolResult> Clones(string? within = null, string? path = null, int? line = null, int? endLine = null, int tokens = CloneSearch.LeastTokens,
        int? from = null, CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        string? inside = Within(within);
        CloneRun? selection = null;
        int skipped = (from ?? 1) - 1;
        if (skipped < 0)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"from {from} is no group: they count from 1"), nameof(from));
        }
        if (path is not null)
        {
            if (from is not null)
            {
                throw new ArgumentException("from reads on the groups of a search: the statements path names make one group", nameof(from));
            }
            string full = Resolve(path);
            int first = line ?? throw new ArgumentException("line is the first line of the statements path names", nameof(line));
            TextSnapshot text = Editors.TextOf(full) ?? throw new ArgumentException($"{path} could not be read", nameof(path));
            int last = Math.Clamp(endLine ?? first, first, text.LineCount);
            if (first < 1 || first > text.LineCount)
            {
                throw new ArgumentException($"{path} has {Numbers.Said(text.LineCount)} lines", nameof(line));
            }
            selection = CloneSearch.Selection(full, text, new TextPosition(first - 1, 0), new TextPosition(last - 1, text.GetLine(last - 1).Length));
        }
        (RoslynSession roslyn, IReadOnlyList<(string Path, string Project)> untaken) = await WholeCodeServerAsync(cancel);
        Passenger.App.Editors.OpenTexts open = Editors.Texts();
        FoundClones found = await BackgroundWork.Run(() => CloneSearch.FindAsync(roslyn, inside is null ? [] : [inside], selection, within is null ? ToolWindowWords.ClonesInSolution : Core.Words.Verbatim(within),
            Math.Max(1, tokens), skipped, open, cancel), cancel);
        if (found.Problem is { } problem)
        {
            throw new InvalidOperationException(problem.English);
        }
        if (skipped > 0 && skipped >= found.Total)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"from {from} is past the {Plural.Of(found.Total, "group")} found"), nameof(from));
        }
        List<ClonesAnswer> groups = [];
        foreach (CloneSet set in found.Sets)
        {
            List<CloneAnswer> clones = [.. set.Clones.Select(c => new CloneAnswer(Relative(c.Path), c.Start.Line + 1, c.End.Line + 1, c.Member))];
            // A selection's one group takes the room a list has; a group among many its first few.
            (IReadOnlyList<CloneAnswer> kept, string? more) = selection is not null
                ? AgentAnswers.Within(clones, Size, AgentAnswers.MostCharacters - WordsRoom, "clone", "within narrowed lists fewer")
                : clones.Count > MostClonesListed
                    ? ([.. clones.Take(MostClonesListed)], AgentAnswers.More(clones.Count - MostClonesListed, "clone", "path with the line and endLine of one lists them"))
                    : (clones, null);
            groups.Add(new ClonesAnswer(set.Exact ? "exact" : "renamed", set.Alike, set.Statements, set.Lines, kept) { More = more });
        }
        // The extension lists so many groups at once; those past them are counted, and read on from the first.
        const string Narrowed = "tokens raised or within narrowed lists fewer";
        int beyond = found.Total - skipped - groups.Count;
        string read = $"{Plural.Of(found.Files, "file")} read in {Durations.Said(found.Took)}";
        return Held(groups, "group", Narrowed, beyond, string.Create(CultureInfo.InvariantCulture, $"from {skipped + groups.Count + 1} reads on; {Narrowed}"),
            readOn: last => string.Create(CultureInfo.InvariantCulture, $"from {skipped + groups.FindIndex(g => ReferenceEquals(g, last)) + 2} reads on"),
            note: WentWithout(untaken) is { } without ? $"{read}. {without.English}" : read);
    });
}
