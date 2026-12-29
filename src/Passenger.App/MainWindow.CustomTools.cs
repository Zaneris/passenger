using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Workspace.CustomTools;

namespace Passenger.App;

/// <summary>The code a project has made of a file by the custom tool its item names (<see cref="CustomTool"/>), made again as the
/// window writes the file (a save, a command, its Undo, an agent's edit) and by Run Custom Tool. It follows its file, so it is no step
/// of Undo; a code file made for the first time is one, with its item in the project. A file another program wrote is left to that
/// program.</summary>
public partial class MainWindow
{
    /// <summary>The making under way, each after the one before, so the last text written is what stands.</summary>
    private Task making = Task.CompletedTask;

    /// <summary>Why the code of a file wasn't made as it was last written, by the file's path.</summary>
    private readonly Dictionary<string, Words> notMade = new(PathNames.Comparer);

    /// <summary>What the code's making came to: the files written, and what it tells besides (why it made none, where it didn't).</summary>
    private sealed record CodeMade(IReadOnlyList<string> Written, Words? Said, bool Failed = false);

    /// <summary>Why the code of a file wasn't made as it was last written; null where it was, or none is made of it.</summary>
    public Words? WhyNotMade(string path) => notMade.GetValueOrDefault(path);

    private void AddCustomTools() => Editors.Opened += (_, document) => document.Saved += (_, _) => MakeCode([document.Path]);

    private void AddRunCustomTool() => actions!.Add(new IdeAction(AppActions.RunCustomTool, ActionTitles.RunCustomTool, ActionGroups.Explorer, c => IdeErrors.Observe(RunCustomToolAsync(MadeOf(c))))
    {
        WhyNot = c => Untrusted() ?? (MadeOf(c) is { Count: > 0 } files && files.All(f => ToolItems(f).Any()) ? null
            : MadeOf(c).FirstOrDefault(f => !ToolItems(f).Any()) is { } none ? Refusals.NoCustomTool(Path.GetFileName(none)) : RowOf(c) is { } row ? Refusals.NoCustomTool(row.Name) : Refusals.NoFile),
    });

    /// <summary>The files an action asks code of: those chosen in the Explorer with the row asked, else the one shown.</summary>
    private IReadOnlyList<string> MadeOf(ActionContext context) => RowOf(context) is { } row
        ? [.. (Explorer.SelectedNodes.Contains(row) ? Explorer.SelectedNodes : [row]).Where(n => n is { Kind: NodeKind.File, Path: not null }).Select(n => n.Path!)]
        : context.File?.Path is { } shown ? [shown] : [];

    /// <summary>The projects' items of a file that a custom tool makes code of.</summary>
    private IEnumerable<(ProjectModel Project, EvaluatedItem Item)> ToolItems(string path)
    {
        foreach (ProjectModel project in session.Workspace?.Projects ?? [])
        {
            if (CustomTool.ItemOf(project, path) is { } item)
            {
                yield return (project, item);
            }
        }
    }

    /// <summary>Makes the code again of each of the files the window wrote that a project's item gives a custom tool.</summary>
    private void MakeCode(IReadOnlyCollection<string> written)
    {
        foreach ((ProjectModel project, EvaluatedItem item) in written.SelectMany(ToolItems).ToList())
        {
            Editors.MakesOnSave(SayAsync(NextCodeAsync(project, item, CancellationToken.None)));
        }

        async Task SayAsync(Task<CodeMade> asked)
        {
            if (await asked is { Said: { } said })
            {
                status.Text = said;
            }
        }
    }

    /// <summary>Run Custom Tool: the files saved, then the code of each made again whether or not it changed, what it came to told.</summary>
    private async Task RunCustomToolAsync(IReadOnlyList<string> files)
    {
        Words named = Plural.Listed(Words.Names(files.Select(f => Path.GetFileName(f)!)));
        using Working? work = actions!.Work.Begin(AppActions.RunCustomTool, WindowWords.MakingCode(named));
        if (work is null)
        {
            status.Text = actions.Work.Busy(AppActions.RunCustomTool);
            return;
        }
        foreach (OpenDocument document in Editors.Documents.Where(d => d.IsModified && files.Any(f => PathNames.Same(f, d.Path))).ToList())
        {
            if (Editors.SaveSaying(document) is { } unsaved)
            {
                work.Tell(false, EditorWords.CouldNotBeSaved(document.Name, unsaved));
                return;
            }
        }
        List<CodeMade> each = [];
        foreach ((ProjectModel project, EvaluatedItem item) in files.SelectMany(ToolItems).ToList())
        {
            each.Add(await NextCodeAsync(project, item, work.Stopping));
        }
        string[] written = [.. each.SelectMany(m => m.Written).Distinct(PathNames.Comparer).Select(f => Path.GetFileName(f)!)];
        work.Tell(!each.Any(m => m.Failed), each.FirstOrDefault(m => m.Failed)?.Said ?? each.Select(m => m.Said).FirstOrDefault(s => s is not null)
            ?? (written.Length > 0 ? WindowWords.CodeMade(Plural.Listed(Words.Names(written))) : WindowWords.CodeAsItWas(named)));
    }

    private Task<CodeMade> NextCodeAsync(ProjectModel project, EvaluatedItem item, CancellationToken stopping)
    {
        Task<CodeMade> next = MakeCodeAsync(making, project, item, stopping);
        making = next;
        return next;
    }

    private async Task<CodeMade> MakeCodeAsync(Task before, ProjectModel project, EvaluatedItem item, CancellationToken stopping)
    {
        ProjectSession asked = session;
        await before.Ended();
        string source = item.Path;
        if (FileText.Landed(source) is { } landing)
        {
            await landing;
        }
        CustomTool tool = CustomTool.Of(item)!;
        if (tool.RunsCode && !asked.Trusted)
        {
            return NotMade(WindowWords.CodeNotMade(file: Path.GetFileName(source), why: Refusals.Untrusted));
        }
        OpenTexts texts = Editors.Texts();
        FileText from;
        ToolMade answer;
        IReadOnlyList<(ToolFile File, FileText? Had)> changed;
        try
        {
            (from, answer, changed) = await BackgroundWork.Run(async () =>
            {
                FileText read = FileText.Load(source) ?? throw new NotTextFileException(source);
                ToolMade made = await tool.MakeAsync(new ToolAsk(project, item, read.Text, texts.Text), stopping);
                return (read, made, made.Files.Select(f => (File: f, Had: File.Exists(f.Path) ? FileText.Load(f.Path) : null)).Where(f => f.Had is null || !Alike(f.Had.Text, f.File.Text)).ToList());
            });
        }
        catch (CustomToolFailure failed)
        {
            return NotMade(failed.Line > 0 ? WindowWords.CodeNotMadeAt(file: Path.GetFileName(source), line: Numbers.Words(failed.Line), why: failed.Why) : WindowWords.CodeNotMade(file: Path.GetFileName(source), why: failed.Why));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            return NotMade(WindowWords.CodeNotMade(file: Path.GetFileName(source), why: RefusedException.Of(unread)));
        }
        catch (OperationCanceledException)
        {
            return NotMade(WindowWords.CodeNotMade(file: Path.GetFileName(source), why: WindowWords.CodeStopped));
        }
        notMade.Remove(source);
        if (changed.Count == 0 || session != asked)
        {
            return new CodeMade([], answer.Note);
        }
        string[] fresh = [.. changed.Where(c => c.Had is null).Select(c => c.File.Path)];
        IReadOnlyList<AddedItem> items = fresh.Length == 0 || EditorArea.ReadText(project.Path) is not { } text ? []
            : ExistingItems.Needed(project, text, fresh, fresh.ToDictionary(f => f, _ => source, PathNames.Comparer));
        string[] paths = [.. changed.Select(c => c.File.Path), .. items.Count > 0 ? (string[])[project.Path] : []];
        Words? refused = fresh.Length == 0 ? await ChangeFileAsync(paths, Write, null) : await ChangeFileAsync(WindowWords.MakeCodeCommand(Path.GetFileName(source)), paths, Write);
        return refused is null ? new CodeMade([.. changed.Select(c => c.File.Path)], answer.Note) : NotMade(WindowWords.CodeNotMade(file: Path.GetFileName(source), why: refused));

        CodeMade NotMade(Words why)
        {
            notMade[source] = why;
            return new CodeMade([], why, Failed: true);
        }

        Words? Write()
        {
            foreach ((ToolFile file, FileText? had) in changed)
            {
                // A new file is stored as the one it is made of: its encoding and its line breaks.
                FileText stored = had ?? from;
                _ = FileText.SaveOver(file.Path, stored, LineEndings.In(file.Text, stored.Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n"));
            }
            return items.Count > 0 ? ProjectEdits.AddItems(project.Path, items) : null;
        }

        static bool Alike(string text, string other) => LineEndings.In(text, "\n") == LineEndings.In(other, "\n");
    }
}
