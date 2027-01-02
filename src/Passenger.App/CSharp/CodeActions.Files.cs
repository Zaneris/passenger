using Passenger.App.Bdd;
using Passenger.App.Editors;
using Passenger.App.Godot;
using Passenger.App.History;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What a run over many files does to each: Reformat Code, Code Cleanup or Optimize Imports.</summary>
public enum Tidying
{
    Reformat,
    Cleanup,
    OptimizeImports,
}

/// <summary>Why a run over many files passed a file over.</summary>
public enum PassedOver
{
    ReadOnly,
    Generated,
    NotTakenIn,
    Unread,
    NotLaidOut,
    Unsaved,
}

/// <summary>What the Explorer has chosen for a run over many files: what the words call it ("of src/App"), the files of
/// it a run takes, walked off the window's thread, and why a run cannot take it (null where it can).</summary>
public sealed record ChosenFiles(Words Of, Func<Tidying, IReadOnlyList<string>> Files, Func<Tidying, Words?> WhyNot);

/// <summary>A file a run over many files passed over, or that no formatter would lay out, with why in the words an agent is told it.</summary>
public sealed record FileLeft(string Path, PassedOver Why, Words Said);

/// <summary>A file a run over many files changed, with what it did there in the status bar's words.</summary>
public sealed record FileTidied(string Path, Words Done);

/// <summary>What a run over many files came to: how many it was asked of, those it changed, those it passed over, and
/// whether it was stopped partway, what it did by then kept.</summary>
public sealed record FilesTidied(int Files, IReadOnlyList<FileTidied> Changed, IReadOnlyList<FileLeft> Left, bool Stopped)
{
    /// <summary>What the run came to in the status bar's words, <paramref name="of"/> naming what it ran over ("of src/App").</summary>
    public Words Said(Tidying kind, Words of)
    {
        Words said = AssistWords.TidiedChanged(CodeActions.TitleOf(kind), Changed.Count, Files, of);
        List<Words> passed = [];
        foreach (IGrouping<PassedOver, FileLeft> why in Left.GroupBy(l => l.Why).OrderBy(g => g.Key))
        {
            passed.Add(why.Key switch
            {
                PassedOver.ReadOnly => AssistWords.PassedReadOnly(why.Count()),
                PassedOver.Generated => AssistWords.PassedGenerated(why.Count()),
                PassedOver.NotTakenIn => AssistWords.PassedNotTakenIn(why.Count()),
                PassedOver.Unread => AssistWords.PassedUnread(why.Count()),
                PassedOver.NotLaidOut => AssistWords.PassedNotLaidOut(why.Count(), why.First().Said),
                _ => AssistWords.PassedUnsaved(why.Count()),
            });
        }
        if (passed.Count > 0)
        {
            said = AssistWords.PassingOver(said, Plural.Listed(passed));
        }
        return Stopped ? AssistWords.StoppedSaid(said) : said;
    }
}

/// <summary>Reformat Code, Code Cleanup and Optimize Imports over many files, the Explorer's and an agent's alike: each
/// file as its own command makes it, those open in their editors and the rest read without a tab and saved, as one
/// command that Undo takes back whole and one change set of Local History; one read-only, generated or held in no
/// project by the language server yet passed over, saying why.</summary>
internal sealed partial class CodeActions
{
    /// <summary>A run's title, as its action is named.</summary>
    public static Words TitleOf(Tidying kind) => kind switch
    {
        Tidying.Reformat => ActionTitles.Reformat,
        Tidying.Cleanup => ActionTitles.CodeCleanup,
        _ => ActionTitles.OptimizeUsings,
    };

    /// <summary>The action a run's work is held under.</summary>
    public static string ActionOf(Tidying kind) => kind switch
    {
        Tidying.Reformat => AppActions.Reformat,
        Tidying.Cleanup => AppActions.CodeCleanup,
        _ => AppActions.OptimizeUsings,
    };

    /// <summary>Whether a run takes a file, by its name: Optimize Imports a C# file, Reformat Code and Code Cleanup, which lays
    /// out as it does, any file of a language Reformat Code lays out.</summary>
    public static bool Takes(Tidying kind, string path)
    {
        bool csharp = path.EndsWith(".cs", PathNames.Comparison);
        return csharp || kind != Tidying.OptimizeImports && (XamlAssist.LaysOut(path) || GodotScriptTypes.IsScript(path) || FeatureChecks.IsFeature(path)
            || Language.ForPath(path) is var language && language.Told is null && language.Service is LanguageService.CSharp or LanguageService.TypeScript or LanguageService.Html or LanguageService.Css
                or LanguageService.Json or LanguageService.Yaml or LanguageService.FSharp);
    }

    /// <summary>A run over <paramref name="files"/> (canonical paths of files a run takes, <see cref="Takes"/>). The C#
    /// language server is waited for first where a C# file is among them (<paramref name="settled"/>, which gives why a file
    /// it holds in no project yet is left, null for one it holds); <paramref name="relative"/> names a file as the words
    /// say it, <paramref name="stage"/> hears each file as it begins, and <paramref name="stop"/> ends the run between files.</summary>
    internal async Task<FilesTidied> TidyFilesAsync(Tidying kind, IReadOnlyList<string> files, Func<CancellationToken, Task<Func<string, string?>>> settled,
        Func<string, string> relative, LocalHistory? history, Action<Words>? stage, CancellationToken stop)
    {
        Words name = TitleOf(kind);
        List<FileTidied> changed = [];
        List<FileLeft> left = [];
        List<string> code = [.. files.Where(f => f.EndsWith(".cs", PathNames.Comparison))];
        Func<string, string?> untaken = _ => null;
        IReadOnlySet<string> generated = new HashSet<string>();
        if (code.Count > 0)
        {
            stage?.Invoke(AssistWords.WaitingForCSharp);
            untaken = await settled(stop);
            CSharpService service = context.CSharp ?? throw new RefusedException(context.WhyNoCSharp);
            generated = await service.Generated.GeneratedAmongAsync(code, stop);
        }
        bool stopped = false;
        EditorArea editors = context.Editors;
        // dotnet format lays the C# files out in one run once each is ready, Code Cleanup's usings tidied first.
        bool dotnet = kind != Tidying.OptimizeImports && context.CSharpFormatter == Settings.CSharpFormatter.DotnetFormat;
        List<string> formatting = [];
        Words? failed = null;
        using (CommandHistory.Recording recording = editors.Commands.RecordWrites(name))
        using (LocalHistory.Activity? named = history?.Over(name.Shown, files))
        using (named?.Own())
        {
            if (await recording.ClearAsync(files) is { } held)
            {
                throw new RefusedException(Refusals.NotApplied(name, held));
            }
            HashSet<string> open = new(editors.Documents.Select(d => d.Path), PathNames.Comparer);
            // Those open first, each in its editor; then the rest, read without a tab and saved.
            List<string> ordered = [.. files.Where(open.Contains), .. files.Where(f => !open.Contains(f))];
            for (int i = 0; i < ordered.Count; i++)
            {
                if (stop.IsCancellationRequested)
                {
                    stopped = true;
                    break;
                }
                string file = ordered[i];
                stage?.Invoke(AssistWords.TidyingFile(name, i + 1, ordered.Count, Words.Verbatim(Path.GetFileName(file))));
                if (generated.Contains(file))
                {
                    left.Add(new FileLeft(file, PassedOver.Generated, Refusals.GeneratedLeft(Words.Verbatim(relative(file)))));
                    continue;
                }
                if (untaken(file) is { } notTaken)
                {
                    left.Add(new FileLeft(file, PassedOver.NotTakenIn, Words.Verbatim(notTaken)));
                    continue;
                }
                if (ReadOnlyFiles.Holds(file))
                {
                    left.Add(new FileLeft(file, PassedOver.ReadOnly, ReadOnlyFiles.Refused(file, relative(file)) ?? Refusals.ReadOnly(Words.Verbatim(relative(file)))));
                    continue;
                }
                recording.Watch(file);
                bool laidApart = dotnet && UsesDotnetFormat(file);
                if (laidApart)
                {
                    if (editors.Find(file)?.ReadOnlyWhy is { } readOnly)
                    {
                        left.Add(new FileLeft(file, PassedOver.ReadOnly, AssistWords.FileWhy(Words.Verbatim(relative(file)), readOnly)));
                        continue;
                    }
                    formatting.Add(file);
                    if (kind == Tidying.Reformat)
                    {
                        continue;
                    }
                }
                if (editors.Find(file) is { } shown)
                {
                    if (!await TidiedAsync(shown, !laidApart))
                    {
                        formatting.Remove(file);
                    }
                    // Its step taken now, so what the person types there next stays theirs.
                    recording.TakeOpen();
                    continue;
                }
                if (editors.Borrow(file) is not ({ } borrowed, { } hold))
                {
                    formatting.Remove(file);
                    left.Add(new FileLeft(file, PassedOver.Unread, AssistWords.FileWhy(Words.Verbatim(relative(file)), AssistWords.NotReadAsText)));
                    continue;
                }
                using (hold)
                {
                    if (!await TidiedAsync(borrowed, !laidApart))
                    {
                        formatting.Remove(file);
                    }
                    if (borrowed.IsModified && editors.SaveSaying(borrowed) is { } unsaved)
                    {
                        changed.RemoveAll(c => PathNames.Same(c.Path, file));
                        left.Add(new FileLeft(file, PassedOver.Unsaved, AssistWords.FileWhy(Words.Verbatim(relative(file)), AssistWords.NotSaved(unsaved))));
                    }
                }
            }
            if (!stopped && formatting.Count > 0)
            {
                stage?.Invoke(AssistWords.TidyingDotnetFormat(name, formatting.Count));
                Dictionary<string, string?> was = formatting.ToDictionary(f => f, TextOf, PathNames.Comparer);
                (failed, IReadOnlyList<(string Path, string Break)> mixed) = await DotnetFormattedAsync(formatting, kind, stop);
                recording.TakeOpen();
                foreach ((string path, string kept) in mixed)
                {
                    recording.Change(path, text => LineEndings.In(text, kept));
                }
                foreach (string file in formatting.Where(f => TextOf(f) != was[f] && !changed.Any(c => PathNames.Same(c.Path, f))))
                {
                    changed.Add(new FileTidied(file, AssistWords.DotnetFormatted));
                }
            }
            foreach ((string unsaved, Exception refused) in await recording.LandedAsync(null))
            {
                changed.RemoveAll(c => PathNames.Same(c.Path, unsaved));
                left.Add(new FileLeft(unsaved, PassedOver.Unsaved, AssistWords.FileWhy(Words.Verbatim(relative(unsaved)), AssistWords.NotSaved(RefusedException.Of(refused)))));
            }
        }
        return failed is null ? new FilesTidied(files.Count, changed, left, stopped) : throw new RefusedException(Refusals.NotApplied(name, failed));

        string? TextOf(string file) => editors.Find(file)?.Text.Snapshot.ToString() ?? FileText.Load(file)?.Text;

        // Whether the file was taken, not passed over.
        async Task<bool> TidiedAsync(OpenDocument document, bool layOut)
        {
            if (document.ReadOnlyWhy is { } readOnly)
            {
                left.Add(new FileLeft(document.Path, PassedOver.ReadOnly, AssistWords.FileWhy(Words.Verbatim(relative(document.Path)), readOnly)));
                return false;
            }
            // Its text's version says whether the run changed it, never the text made into a string twice.
            int before = document.Text.Version;
            Reformatted? done = await TidyOneAsync(kind, document, layOut, stop);
            if (done is null)
            {
                left.Add(new FileLeft(document.Path, PassedOver.Unread, AssistWords.FileWhy(Words.Verbatim(relative(document.Path)), AssistWords.ServerReadsNot)));
                return false;
            }
            if (document.Text.Version != before)
            {
                changed.Add(new FileTidied(document.Path, done.Said));
            }
            if (!done.Applied || done.Why is not null)
            {
                // Its usings may be tidied all the same.
                left.Add(new FileLeft(document.Path, PassedOver.NotLaidOut, AssistWords.FileWhy(Words.Verbatim(relative(document.Path)), done.Why ?? done.Said)));
            }
            return done.Applied;
        }
    }

    /// <summary>A run over what the Explorer has chosen, held as its action's work from its first moment until it tells what
    /// it came to, Stop ending it between files with what it did kept.</summary>
    internal async Task TidyChosenAsync(Tidying kind, ChosenFiles chosen)
    {
        using IDisposable held = BackgroundWork.Scope();
        Words name = TitleOf(kind);
        if (context.Work?.Of(ActionOf(kind)) is { } busy)
        {
            context.Say(ActionWork.Busy(busy));
            return;
        }
        using Working? working = context.Work?.Begin(ActionOf(kind), AssistWords.FindingFiles(name, chosen.Of));
        CancellationToken stop = working?.Stopping ?? CancellationToken.None;
        Words said;
        bool done = false;
        try
        {
            IReadOnlyList<string> files = await BackgroundWork.Run(() => chosen.Files(kind), stop);
            if (files.Count == 0)
            {
                said = Refusals.NothingToTidy(name, chosen.Of);
            }
            else
            {
                FilesTidied tidied = await TidyFilesAsync(kind, files, context.WholeCode ?? (cancel => Task.FromResult<Func<string, string?>>(file => null)), Relative,
                    context.History(), stage => working?.Say(AssistWords.Waiting(stage)), stop);
                said = tidied.Said(kind, chosen.Of);
                done = !tidied.Stopped;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            said = AssistWords.StoppedBeforeChange(name);
        }
        catch (Exception refused) when (refused is InvalidOperationException or TimeoutException)
        {
            said = RefusedException.Of(refused);
        }
        catch (LanguageServerFailed failed)
        {
            said = SharedWords.Failed(name, failed.Why);
        }
        context.Say(said);
        working?.Tell(done, said);
    }

    /// <summary>A file as a run's words name it: by its path from the open folder where it is under it.</summary>
    private string Relative(string path) => context.Root is { } root && PathNames.IsUnder(path, root) ? Path.GetRelativePath(root, path) : path;

    /// <summary>Whether Settings' C# formatter has dotnet format lay out a file: a C# file of the folder's, when it is chosen.</summary>
    private bool UsesDotnetFormat(OpenDocument document) => UsesDotnetFormat(document.Path);

    private bool UsesDotnetFormat(string path) =>
        context.CSharpFormatter == Settings.CSharpFormatter.DotnetFormat && path.EndsWith(".cs", PathNames.Comparison) && !GeneratedCode.IsCopy(path);

    /// <summary>A file Reformat Code or Code Cleanup has dotnet format lay out, as one undoable step of its own; one with
    /// a selection laid out whole, saying so.</summary>
    private async Task<Reformatted> DotnetFormatOneAsync(OpenDocument document, Tidying kind, bool selection, CancellationToken cancel)
    {
        Words what = TitleOf(kind);
        if (await context.Editors.ClearAsync([document.Path]) is { } held)
        {
            return Reformatted.Refused(what, held);
        }
        using LocalHistory.Activity? named = context.History()?.Over(what.Shown, [document.Path]);
        using IDisposable? own = named?.Own();
        string before = document.Text.Snapshot.ToString();
        if ((await DotnetFormattedAsync([document.Path], kind, cancel)).Why is { } failed)
        {
            return Reformatted.Refused(what, failed);
        }
        bool changed = document.Text.Snapshot.ToString() != before;
        Words said = changed ? AssistWords.DotnetFormatted : AssistWords.AlreadyFormatted;
        return new Reformatted(true, changed, selection ? AssistWords.WholeFileDotnetFormat(said) : said);
    }

    /// <summary>dotnet format over C# files, as Settings' C# formatter asks: each open one holding what is not saved saved
    /// first, as dotnet format reads the disk, then taken from disk again as one undoable step of its own, what dotnet format
    /// wrote. Each file keeps its own line breaks, where dotnet format writes the system's into the lines it changes unless
    /// an .editorconfig says: an open one taken in its own (<see cref="TakeFormatted"/>), and those not open given back for
    /// the caller's command to write in theirs. Why not, null once it ran.</summary>
    private async Task<(Words? Why, IReadOnlyList<(string Path, string Break)> Mixed)> DotnetFormattedAsync(IReadOnlyList<string> files, Tidying kind,
        CancellationToken cancel)
    {
        if (context.DotnetFormat is not { } run)
        {
            return (Refusals.NoFolder, []);
        }
        foreach (OpenDocument unsaved in files.Select(context.Editors.Find).OfType<OpenDocument>().Where(d => d.IsModified))
        {
            if (context.Editors.SaveSaying(unsaved) is { } why)
            {
                return (AssistWords.FileWhy(Words.Verbatim(unsaved.Name), AssistWords.NotSaved(why)), []);
            }
        }
        if (await EditorArea.LandedAsync(files, null) is [(string path, Exception refused), ..])
        {
            return (AssistWords.FileWhy(Words.Verbatim(Path.GetFileName(path)), AssistWords.NotSaved(RefusedException.Of(refused))), []);
        }
        Dictionary<string, string> breaks = files.ToDictionary(f => f, f => context.Editors.Find(f)?.Text.LineEnding ?? FileText.Load(f)?.Break ?? "\n", PathNames.Comparer);
        Dictionary<OpenDocument, long> places = files.Select(context.Editors.Find).OfType<OpenDocument>().ToDictionary(d => d, d => d.Text.UndoPlace);
        Words? failed;
        try
        {
            failed = await run(files, kind == Tidying.Reformat, cancel);
        }
        finally
        {
            // What it wrote before it failed or was stopped is taken too.
            foreach (OpenDocument open in files.Select(context.Editors.Find).OfType<OpenDocument>())
            {
                TakeFormatted(open, breaks[open.Path], places.TryGetValue(open, out long place) ? place : open.Text.UndoPlace);
            }
        }
        List<(string Path, string Break)> mixed = [];
        foreach (string file in files.Where(f => context.Editors.Find(f) is null))
        {
            if (FileText.Load(file)?.Text is { } written && LineEndings.In(written, breaks[file]) != written)
            {
                mixed.Add((file, breaks[file]));
            }
        }
        return (failed, mixed);
    }

    /// <summary>An open file takes what dotnet format wrote as one undoable step: read again in its encoding from disk where every break is
    /// its own, else in its own breaks over the lines that differ and saved so; joined with what the folder's watcher took
    /// of it while dotnet format ran (its steps since <paramref name="since"/>), so one Undo puts back the text before.</summary>
    private void TakeFormatted(OpenDocument open, string kept, long since)
    {
        if (FileText.Load(open.Path, open.Encoding)?.Text is not { } written || LineEndings.In(written, kept) is var fitted && fitted == written)
        {
            open.Reload();
        }
        else
        {
            if (fitted != open.Text.Snapshot.ToString())
            {
                open.Text.SetText(fitted, open.Selections);
            }
            context.Editors.SaveOver(open);
        }
        open.Text.JoinUndoSince(since);
    }

    /// <summary>One file of a run, as its own command makes it; null where no language server reads a file that needs one.</summary>
    private async Task<Reformatted?> TidyOneAsync(Tidying kind, OpenDocument document, bool layOut, CancellationToken stop)
    {
        if (kind == Tidying.Reformat)
        {
            return await ReformatAsync(document, null, () => ServedAsync(document, stop), stop);
        }
        if (kind == Tidying.Cleanup)
        {
            return await CleanUpAsync(document, () => ServedAsync(document, stop), null, layOut, stop);
        }
        if (context.CSharp?.For(document)?.Lsp is not { } lsp)
        {
            return null;
        }
        (bool removed, bool sorted) = await TidyUsings(lsp, document);
        return new Reformatted(true, removed || sorted, Optimized(removed, sorted));
    }

    /// <summary>How long a run waits for a web language's server to take a file it read without a tab.</summary>
    private static TimeSpan WebServed => Waits.Of(TimeSpan.FromSeconds(30));

    /// <summary>The language server of a file a run lays out, a web language's waited for while it starts; null for none.</summary>
    private async Task<LspDocument?> ServedAsync(OpenDocument document, CancellationToken stop)
    {
        if (context.CSharp?.For(document)?.Lsp is { } csharp)
        {
            return csharp;
        }
        if (context.Web?.Invoke() is not { } web || web.For(document) is not { } served)
        {
            return null;
        }
        // A script's server is the Godot editor's, which a run never starts.
        if (served.Kind == Web.WebServerKind.GDScript)
        {
            return served.Lsp;
        }
        Deadline until = Deadline.In(WebServed);
        // Looked at every 50 ms: a web server's document comes as the server starts, raising nothing.
        while (served.Lsp is null && !web.CannotStart(document) && !until.Passed && !stop.IsCancellationRequested)
        {
            await Task.Delay(50, CancellationToken.None);
        }
        return served.Lsp;
    }
}
