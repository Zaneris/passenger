using System.Text;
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

    /// <summary>What ends the run a save began of a file, by the file's path, while it runs.</summary>
    private readonly Dictionary<string, CancellationTokenSource> savedRuns = new(PathNames.Comparer);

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
            Editors.MakesOnSave(SayAsync(SavedCodeAsync(project, item)));
        }
        string[] included = [.. written.Where(TemplateTool.MayBeIncluded)];
        if (included.Length > 0 && (session.Workspace?.Projects ?? []).SelectMany(p => CustomTool.TemplatesOf(p).Select(i => (p, i))).ToList() is { Count: > 0 } templates)
        {
            Editors.MakesOnSave(IncludingAsync(included, templates));
        }

        async Task IncludingAsync(string[] files, IReadOnlyList<(ProjectModel Project, EvaluatedItem Item)> among)
        {
            OpenTexts texts = Editors.Texts();
            (ProjectModel, EvaluatedItem)[] including = await BackgroundWork.Run(() => among.Where(t => texts.Text(t.Item.Path) is { } text
                && files.Any(f => !PathNames.Same(f, t.Item.Path) && TemplateTool.Includes(new ToolAsk(t.Project, t.Item, text, texts.Text) { Solution = Solution?.Path }, f))).ToArray());
            foreach ((ProjectModel project, EvaluatedItem item) in including)
            {
                await SayAsync(SavedCodeAsync(project, item));
            }
        }

        async Task SayAsync(Task<CodeMade> asked)
        {
            if (await asked is { Said: { } said })
            {
                status.Text = said;
            }
        }
    }

    /// <summary>The code of a file made again as it is saved: one whose tool runs the folder's code is work the person sees and can stop,
    /// and ends as the file is saved once more, as that text's code is what stands.</summary>
    private async Task<CodeMade> SavedCodeAsync(ProjectModel project, EvaluatedItem item)
    {
        if (CustomTool.Of(item) is not { RunsCode: true })
        {
            return await NextCodeAsync(project, item, CancellationToken.None);
        }
        savedRuns.GetValueOrDefault(item.Path)?.Cancel();
        using CancellationTokenSource saved = CancellationTokenSource.CreateLinkedTokenSource(session.Aspire.ClosingToken);
        savedRuns[item.Path] = saved;
        try
        {
            // Each is work of its own, which Stop ends, so one waits for the one before.
            while (actions!.Work.Of(AppActions.RunCustomTool) is { } before)
            {
                await before.Ended;
            }
            if (saved.IsCancellationRequested)
            {
                return new CodeMade([], null);
            }
            using Working work = actions.Work.Begin(AppActions.RunCustomTool, WindowWords.MakingCode(Plural.Listed(Words.Names([Path.GetFileName(item.Path)]))))!;
            using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(work.Stopping, saved.Token);
            return await NextCodeAsync(project, item, ending.Token);
        }
        finally
        {
            if (savedRuns.GetValueOrDefault(item.Path) == saved)
            {
                savedRuns.Remove(item.Path);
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
            // The run this save would begin is the one asked for here.
            savedRuns.GetValueOrDefault(document.Path)?.Cancel();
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
        string? solution = Solution?.Path;
        FileText from;
        ToolMade answer;
        IReadOnlyList<(ToolFile File, FileText? Had)> changed;
        try
        {
            (from, answer, changed) = await BackgroundWork.Run(async () =>
            {
                FileText read = FileText.Load(source) ?? throw new NotTextFileException(source);
                ToolMade made = await tool.MakeAsync(new ToolAsk(project, item, read.Text, texts.Text) { Solution = solution }, stopping);
                return (read, made, made.Files.Select(f => (File: f, Had: File.Exists(f.Path) ? FileText.Load(f.Path) : null)).Where(f => f.Had is null || !Alike(f.Had.Text, f.File.Text)).ToList());
            });
        }
        catch (CustomToolFailure failed)
        {
            asked.ToolSaid(source, failed.Said);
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
        asked.ToolSaid(source, answer.Said);
        string[] gone = [.. answer.Gone ?? []];
        if (changed.Count == 0 && gone.Length == 0 || session != asked)
        {
            return new CodeMade([], answer.Note);
        }
        string[] fresh = [.. changed.Where(c => c.Had is null).Select(c => c.File.Path)];
        string? text = fresh.Length + gone.Length == 0 ? null : EditorArea.ReadText(project.Path);
        IReadOnlyList<AddedItem> items = text is null ? [] : [.. ExistingItems.Needed(project, text, fresh, fresh.ToDictionary(f => f, _ => source, PathNames.Comparer)),
            .. answer.Gone is not null ? ExistingItems.Under(project, text, fresh, source) : []];
        bool updated = text is not null && gone.Length > 0 && SharedProjects.WithoutUpdates(text, project.Path, gone) != text;
        string[] paths = [.. changed.Select(c => c.File.Path), .. items.Count > 0 || updated ? (string[])[project.Path] : []];
        Words? refused = fresh.Length + gone.Length == 0 ? await ChangeFileAsync(paths, Write, null) : await AsCommandAsync();
        return refused is null ? new CodeMade([.. changed.Select(c => c.File.Path)], answer.Note) : NotMade(WindowWords.CodeNotMade(file: Path.GetFileName(source), why: refused));

        CodeMade NotMade(Words why)
        {
            notMade[source] = why;
            return new CodeMade([], why, Failed: true);
        }

        // Files that come and go are one command with their items, and those that go are in the Trash, so its Undo brings them back.
        async Task<Words?> AsCommandAsync()
        {
            using CommandHistory.Recording made = Editors.Commands.RecordWrites(WindowWords.MakeCodeCommand(Path.GetFileName(source)));
            Words? failed = await ChangeFileAsync(paths, Write, made);
            if (failed is null && gone.Length > 0)
            {
                IReadOnlyList<(string Path, Words Why)>? stayed = await TrashAsync(gone, made);
                failed = stayed is null ? status.Text : stayed is [(_, { } why), ..] ? why : null;
            }
            return failed is null ? null : await made.TakenBackAsync(failed);
        }

        Words? Write()
        {
            foreach ((ToolFile file, FileText? had) in changed)
            {
                // A new file is stored as the one it is made of: its encoding and its line breaks.
                FileText stored = had ?? from;
                string text = LineEndings.In(file.Text, stored.Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");
                _ = file.Encoding is { } named && Encoding.GetEncoding(named) is { } encoding ? FileText.Save(file.Path, text, encoding, encoding.GetPreamble().Length > 0, crBreaks: false) : FileText.SaveOver(file.Path, stored, text);
            }
            return (updated ? ProjectEdits.RemoveUpdates(project.Path, gone) : null) ?? (items.Count > 0 ? ProjectEdits.AddItems(project.Path, items) : null);
        }

        static bool Alike(string text, string other) => LineEndings.In(text, "\n") == LineEndings.In(other, "\n");
    }
}
