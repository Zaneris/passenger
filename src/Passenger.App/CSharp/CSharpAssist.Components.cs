using System.Globalization;
using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What follows Razor components about to move, worked out while they are where they were, or why it could not be.</summary>
internal sealed record ComponentsPlan(IReadOnlyList<(string From, string To)> Moves, IReadOnlyList<string> Components, ComponentsFollow Follow, Words? Why);

/// <summary>The files that use a Razor component following it to another folder, whose namespace its class takes: a using of
/// it where each lacks one, the component's code-behind and its own usings, within the command that moves it.</summary>
internal sealed partial class CSharpAssist
{
    /// <summary>What follows the Razor components among files and folders about to move, asked of Passenger's extension before
    /// they do; null where no component goes to another folder.</summary>
    internal async Task<ComponentsPlan?> ComponentsMovingAsync(IReadOnlyList<(string From, string To)> moving)
    {
        (string From, string To)[] away = [.. moving.Where(m => !PathNames.Same(Path.GetDirectoryName(m.From) ?? string.Empty, Path.GetDirectoryName(m.To) ?? string.Empty)
            || Directory.Exists(m.From))];
        IReadOnlyList<string> components = away.Length == 0 ? [] : await BackgroundWork.Run(() => (IReadOnlyList<string>)[.. away.SelectMany(m => ComponentsAt(m.From))]);
        if (components.Count == 0)
        {
            return null;
        }
        if (context.CSharp is not { IsReady: true } service)
        {
            return new ComponentsPlan(moving, components, ComponentsFollow.Nothing, context.CSharp?.State ?? context.WhyNoCSharp);
        }
        context.Say(AssistWords.FindingComponentUses(FewNames.Of(components)));
        try
        {
            return new ComponentsPlan(moving, components, await service.ComponentsMovingAsync([.. moving.Select(m => new FileMoving(m.From, m.To))]), null);
        }
        catch (LanguageServerFailed failed)
        {
            return new ComponentsPlan(moving, components, ComponentsFollow.Nothing, failed.Why);
        }
    }

    /// <summary>The names of the Razor components a file is or a folder holds.</summary>
    private static IEnumerable<string> ComponentsAt(string path) =>
        (Directory.Exists(path) ? PathNames.FilesUnder(path, static folder => Path.GetFileName(folder) is not ("bin" or "obj")).SelectMany(static f => f.Files) : [path])
            .Where(static f => f.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase) && !f.EndsWith("_Imports.razor", StringComparison.OrdinalIgnoreCase))
            .Select(static f => Path.GetFileNameWithoutExtension(f));

    /// <summary>What was worked out of components now moved made in their command, each file by its path now: the files changed
    /// and what a person is told of it, a file edited since left as it is and said.</summary>
    internal async Task<(IReadOnlyList<string> Changed, IReadOnlyList<Words> Said)> ComponentsFollowAsync(ComponentsPlan plan, IReadOnlyList<(string From, string To)> moved,
        CommandHistory.Recording recording)
    {
        if (plan.Why is null && plan.Moves.Any(m => !moved.Any(done => PathNames.Same(done.From, m.From))))
        {
            // Some of them stayed, so what was worked out for all of them holds for none.
            plan = await ComponentsMovingAsync(moved) ?? plan with { Follow = ComponentsFollow.Nothing };
        }
        if (plan.Why is { } why)
        {
            return ([], [AssistWords.ComponentUsesUnfollowed(FewNames.Of(plan.Components), why)]);
        }
        Dictionary<string, string?> texts = plan.Follow.Texts.ToDictionary(t => t.Path, t => t.Hash, StringComparer.Ordinal);
        List<FileChange> changes = [];
        List<string> dropped = [];
        foreach (FileChange change in plan.Follow.Changes)
        {
            string now = PathNames.AfterMoves(PathNames.Canonical(change.Path), moved);
            if (File.Exists(now) && TextHash.Of(context.ReadOpenOrDisk(now)) == texts.GetValueOrDefault(change.Path))
            {
                changes.Add(change with { Path = now });
            }
            else
            {
                dropped.Add(now);
            }
        }
        List<Words> said = [];
        if (changes.Count > 0)
        {
            using Asked asked = WorkspaceEdits.Track(context.Editors);
            System.Text.Json.JsonElement edit = RoslynExtension.WorkspaceEdit(new Refactored(null, changes));
            try
            {
                await context.ChangeFilesAsync([.. changes.Select(c => c.Path)], recording, () => WorkspaceEdits.ApplyAsCommand(context.Editors, edit, recording, asked, dropped));
            }
            catch (WorkspaceEditFailed failed)
            {
                return ([], [failed.Why]);
            }
            said.Add(AssistWords.ComponentUsesFollowed(changes.Count));
        }
        if (dropped.Count > 0)
        {
            said.Add(AssistWords.CouldNotFollow(Plural.Listed(Words.Names(dropped.Select(Path.GetFileName).OfType<string>())), Refusals.EditedMeanwhile(dropped.Count)));
        }
        said.AddRange(plan.Follow.Left.Take(3).Select(use => AssistWords.UseLeftAt(Words.Verbatim(Path.GetFileName(use.Path)), use.Why.Said)));
        said.AddRange(plan.Follow.Lacks.Select(lack => AssistWords.ComponentLacks(component: Words.Code(lack.Component), names: FewNames.Of(lack.Names), project: Words.Verbatim(lack.Project))));
        return ([.. changes.Select(c => c.Path)], said);
    }
}
