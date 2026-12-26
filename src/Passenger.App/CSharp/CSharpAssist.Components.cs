using System.Globalization;
using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What follows Razor components about to move, worked out while they are where they were, or why it could not be.</summary>
internal sealed record ComponentsPlan(IReadOnlyList<(string From, string To)> Moves, IReadOnlyList<string> Components, ComponentsFollow Follow, Words? Why, bool Copies);

/// <summary>What following components came to: the files changed, what the status bar says of it, and what a person is warned of,
/// each by its file.</summary>
internal sealed record ComponentsFollowed(IReadOnlyList<string> Changed, IReadOnlyList<Words> Said, IReadOnlyList<MovedWarning> Warned);

/// <summary>What a person is warned of a file or folder moved: its line, and the reason alone, which others moved with it may
/// share.</summary>
internal sealed record MovedWarning(string Path, string Reason, Words Line);

/// <summary>The files that use a Razor component following it to another folder, whose namespace its class takes: a using of
/// it where each lacks one, the component's code-behind and its own usings, within the command that moves it.</summary>
internal sealed partial class CSharpAssist
{
    private const string ComponentImports = "_Imports.razor";
    private const string PageImports = "_ViewImports.cshtml";

    /// <summary>What follows the Razor components and pages among files and folders about to move, or be copied (<paramref name="copies"/>),
    /// asked of Passenger's extension before they are; null where no component comes to another folder.</summary>
    internal async Task<ComponentsPlan?> ComponentsMovingAsync(IReadOnlyList<(string From, string To)> moving, bool copies = false)
    {
        (string From, string To)[] away = [.. moving.Where(m => !PathNames.Same(Path.GetDirectoryName(m.From) ?? string.Empty, Path.GetDirectoryName(m.To) ?? string.Empty)
            || Directory.Exists(m.From) || m.From.EndsWith(RazorFiles.Page, StringComparison.OrdinalIgnoreCase))];
        IReadOnlyList<string> components = away.Length == 0 ? [] : await BackgroundWork.Run(() => (IReadOnlyList<string>)[.. away.SelectMany(m => ComponentsAt(m.From))]);
        if (components.Count == 0)
        {
            return null;
        }
        if (context.CSharp is not { IsReady: true } service)
        {
            return new ComponentsPlan(moving, components, ComponentsFollow.Nothing, context.CSharp?.State ?? context.WhyNoCSharp, copies);
        }
        if (!copies)
        {
            context.Say(AssistWords.FindingComponentUses(FewNames.Of(components)));
        }
        try
        {
            return new ComponentsPlan(moving, components, await service.ComponentsMovingAsync([.. moving.Select(m => new FileMoving(m.From, m.To))], copies), null, copies);
        }
        catch (LanguageServerFailed failed)
        {
            return new ComponentsPlan(moving, components, ComponentsFollow.Nothing, failed.Why, copies);
        }
    }

    /// <summary>Whether a Razor file moved out of the reach of a file of imports that may have mattered to it, which a move
    /// Passenger could not follow has then lost: attributes, as [Authorize] may be, and any line for a page, whose tag helpers
    /// go with nothing said. What a folder moved holds goes with it, so any name in it stands for its files.</summary>
    private bool LostImports(string from, string to)
    {
        bool page = from.EndsWith(RazorFiles.Page, StringComparison.OrdinalIgnoreCase);
        string name = page ? PageImports : ComponentImports;
        foreach (string folder in FoldersUp.From(Path.GetDirectoryName(from)!).Where(Directory.Exists))
        {
            if (!PathNames.Within(to, folder) && context.ReadOpenOrDisk(Path.Combine(folder, name)).Contains(page ? "@" : "@attribute", StringComparison.Ordinal))
            {
                return true;
            }
            if (Directory.EnumerateFiles(folder, "*.csproj").Any())
            {
                // AuthorizeFolder and the calls beside it say who opens a page by where it lies.
                return page && new[] { "Program.cs", "Startup.cs" }.Any(f => context.ReadOpenOrDisk(Path.Combine(folder, f)) is { } code && (code.Contains(".Authorize", StringComparison.Ordinal) || code.Contains(".AllowAnonymousTo", StringComparison.Ordinal)));
            }
        }
        return false;
    }

    /// <summary>The Razor files a file is or a folder holds whose move is followed: a component by its name, a page or view by
    /// its file's; none that only gives others its lines.</summary>
    private static IEnumerable<string> ComponentsAt(string path) =>
        (Directory.Exists(path) ? PathNames.FilesUnder(path, static folder => Path.GetFileName(folder) is not ("bin" or "obj")).SelectMany(static f => f.Files) : [path])
            .Where(static f => RazorFiles.Is(f) && Path.GetFileName(f) is not (ComponentImports or PageImports or "_ViewStart.cshtml"))
            .Select(static f => f.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(f) : Path.GetFileName(f));

    /// <summary>What was worked out of components now moved made in their command, each file by its path now: the files changed
    /// and what a person is told of it, a file edited since left as it is and said.</summary>
    internal async Task<ComponentsFollowed> ComponentsFollowAsync(ComponentsPlan plan, IReadOnlyList<(string From, string To)> moved,
        CommandHistory.Recording recording)
    {
        if (plan.Why is null && plan.Moves.Any(m => !moved.Any(done => PathNames.Same(done.From, m.From))))
        {
            // Some of them stayed, so what was worked out for all of them holds for none.
            plan = await ComponentsMovingAsync(moved, plan.Copies) ?? plan with { Follow = ComponentsFollow.Nothing };
        }
        if (plan.Why is { } why)
        {
            // Nothing names a page's class, so only what it had from its folder may be lost.
            string[] named = [.. plan.Components.Where(static c => !RazorFiles.Is(c))];
            return new ComponentsFollowed([], named.Length == 0 ? [] : [AssistWords.ComponentUsesUnfollowed(FewNames.Of(named), why)],
                [.. moved.Where(m => Directory.Exists(m.To) ? plan.Components.Select(static c => RazorFiles.Is(c) ? c : c + RazorFiles.Component).Any(c => LostImports(Path.Combine(m.From, c), Path.Combine(m.To, c)))
                    : RazorFiles.Is(m.From) && LostImports(m.From, m.To)).Select(m => new MovedWarning(m.To, why.English, AssistWords.ImportsUnfollowed(file: Words.Verbatim(Path.GetFileName(m.To)), why: why)))]);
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
                return new ComponentsFollowed([], [failed.Why], []);
            }
            // The lines a component was given are said by themselves, over how many files changed.
            said.AddRange(plan.Follow.Gave.Take(2).Select(given => AssistWords.ImportsGiven(file: Words.Verbatim(Path.GetFileName(given.Path)), lines: Plural.Listed([.. given.Lines.Select(Words.Code)]))));
            said.Add(AssistWords.ComponentUsesFollowed(changes.Count));
        }
        if (dropped.Count > 0)
        {
            said.Add(AssistWords.CouldNotFollow(Plural.Listed(Words.Names(dropped.Select(Path.GetFileName).OfType<string>())), Refusals.EditedMeanwhile(dropped.Count)));
        }
        said.AddRange(plan.Follow.Left.Take(3).Select(use => AssistWords.UseLeftAt(Words.Verbatim(Path.GetFileName(use.Path)), use.Why.Said)));
        said.AddRange(plan.Follow.Lacks.Select(lack => AssistWords.ComponentLacks(component: Words.Code(lack.Component), names: FewNames.Of(lack.Names), project: Words.Verbatim(lack.Project))));
        return new ComponentsFollowed([.. changes.Select(c => c.Path)], said,
            [.. plan.Follow.Warned.Select(w => new MovedWarning(PathNames.AfterMoves(PathNames.Canonical(w.Path), moved), w.Why.Said.English, AssistWords.UseLeftAt(Words.Verbatim(Path.GetFileName(w.Path)), w.Why.Said)))]);
    }
}
