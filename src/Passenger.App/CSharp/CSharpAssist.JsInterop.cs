using System.Text.RegularExpressions;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>JavaScript called from C# and Razor through JS interop (<see cref="JsInteropSource"/>'s calls, bound by Roslyn):
/// Go to Declaration from a call's identifier goes to the function it names, in the module the object reference was
/// imported from where that is known, else in the component's collocated script first and then the scripts of its project
/// and those near it; from an import's path, to the module's file.</summary>
internal sealed partial class CSharpAssist
{
    /// <summary>Where Go to Declaration goes from a JS interop call's string at an offset; null elsewhere, asking nothing
    /// where the offset's line holds no string around it.</summary>
    private async Task<Declared?> JsInteropDeclaredAsync(LspDocument lsp, OpenDocument document, int offset)
    {
        TextSnapshot asked = lsp.Text.Snapshot;
        if (!InString(asked, offset) || context.CSharp is not { } csharp || await csharp.JsInteropAsync(document.Path, CancellationToken.None) is not { } found
            || lsp.Text.Snapshot != asked)
        {
            return null;
        }
        if (found.Calls.FirstOrDefault(c => lsp.OffsetOf(new LspPosition(c.At.Line, c.At.Character)) <= offset
            && offset <= lsp.OffsetOf(new LspPosition(c.End.Line, c.End.Character))) is not { } call)
        {
            return null;
        }
        OpenTexts texts = context.Editors.Texts();
        string path = document.Path;
        List<string> stopped = [];
        IReadOnlyList<(string Path, int Start, string Name)> places = await BackgroundWork.Run(() => Places(call, path, found.Projects, texts, stopped));
        if (stopped.Count > 0)
        {
            return new Declared([], Refusals.RegexStoppedIn(Plural.Listed(Words.Names(stopped.Select(Path.GetFileName).OfType<string>()))));
        }
        List<LspLocation> located = [];
        foreach ((string file, int start, _) in places)
        {
            LspPosition at = texts.TextOf(file) is { } text ? ServerLines.Of(text).PositionOf(Math.Min(start, text.Length)) : new LspPosition(0, 0);
            located.Add(new LspLocation(DocumentUris.FromPath(file), new LspRange(at, at)));
        }
        bool import = call.Module is not null && call.Identifier == JsInteropNames.Import;
        return new Declared(located, import ? AssistWords.NoProjectServesModule(Words.Verbatim(call.Module ?? string.Empty)) : AssistWords.NoScriptDeclares(Words.Verbatim(call.Identifier)))
        {
            Names = [.. places.Select(p => (Words?)Words.Verbatim(p.Name))],
            Title = import ? AssistWords.Modules : AssistWords.Declarations,
        };
    }

    /// <summary>The places a call leads: an import's module files that are there, at their start; else the declarations of the
    /// function it names in its module, or in the file's collocated script and then every script of its projects, those whose
    /// search stopped at the regex's time limit put in <paramref name="stopped"/>.</summary>
    private static IReadOnlyList<(string Path, int Start, string Name)> Places(JsInteropCall call, string path, IReadOnlyList<string> projects, OpenTexts texts,
        List<string> stopped)
    {
        List<(string, int, string)> places = [];
        if (call.Module is { } module)
        {
            IEnumerable<string> files = JsFunctions.ModuleFiles(module, projects).Where(f => texts.TextOf(f) is not null);
            if (call.Identifier == JsInteropNames.Import)
            {
                return [.. files.Take(1).Select(f => (f, 0, Path.GetFileName(f)))];
            }
            foreach (string file in files.Take(1))
            {
                Add(file);
            }
            return places;
        }
        HashSet<string> read = new(PathNames.Comparer);
        if (JsFunctions.CollocatedOf(path) is { } collocated && read.Add(collocated))
        {
            Add(collocated);
            if (places.Count > 0)
            {
                return places;
            }
        }
        foreach (string project in projects)
        {
            foreach ((_, IReadOnlyList<string> files) in PathNames.FilesUnder(Path.GetDirectoryName(project)!, ProjectFolders.IsOwn))
            {
                foreach (string file in files.Where(f => JsFunctions.IsScript(f) && read.Add(f)))
                {
                    Add(file);
                }
            }
        }
        return places;

        void Add(string file)
        {
            if (texts.TextOf(file) is not { } text)
            {
                return;
            }
            string script = text.ToString();
            IReadOnlyList<(int Start, int Length)> declared;
            try
            {
                declared = JsFunctions.Declared(script, call.Identifier);
            }
            catch (RegexMatchTimeoutException)
            {
                stopped.Add(file);
                return;
            }
            foreach ((int start, _) in declared)
            {
                places.Add((file, start, $"{Path.GetFileName(file)}: {text.GetLineText(text.GetLineFromOffset(start)).Trim()}"));
            }
        }
    }

    /// <summary>The projects' C# and Razor that names a script moved by its path as a page is served it, a component's own
    /// gone with it or any other, naming it where it is now within the command (<see cref="JsModuleMoves"/>). Null once they follow, else why
    /// one could not; a path whose script is another project's now said into <paramref name="left"/>.</summary>
    internal async Task<Words?> ScriptsFollowAsync(IReadOnlyList<(string From, string To)> moved, CommandHistory.Recording recording, List<string> left)
    {
        if (!moved.Any(m => JsFunctions.IsScript(m.To) || Directory.Exists(m.To)))
        {
            return null;
        }
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        OpenTexts open = context.Editors.Texts();
        IReadOnlyList<ProjectModel> projects = context.Projects();
        IReadOnlyList<(string Path, string Text, IReadOnlyList<TextEdit> Edits, IReadOnlyList<string> Left)> followed = await BackgroundWork.Run(() => ScriptsFollowed(moved, projects, open));
        left.AddRange(followed.Where(f => f.Left.Count > 0).Select(f => AssistWords.XamlSourceLeft(file: Words.Verbatim(Path.GetFileName(f.Path)), sources: Plural.Listed(Words.Names(f.Left))).Shown));
        return await FollowedAsync([.. followed.Where(f => f.Edits.Count > 0).Select(f => (f.Path, ServerPlaces.EditsOf(TextSnapshot.From(f.Text), f.Edits)))], recording, asked);
    }

    /// <summary>What each file takes of scripts moved, its text as its editor has it; off the window's thread.</summary>
    private static IReadOnlyList<(string Path, string Text, IReadOnlyList<TextEdit> Edits, IReadOnlyList<string> Left)> ScriptsFollowed(IReadOnlyList<(string From, string To)> moved,
        IReadOnlyList<ProjectModel> projects, OpenTexts open)
    {
        Dictionary<string, string> scripts = new(PathNames.Comparer);
        foreach (string script in moved.SelectMany(m => Directory.Exists(m.To) ? FolderWalk.Files(m.To, built: true) : [m.To]).Where(JsFunctions.IsScript))
        {
            scripts[PathNames.BeforeMoves(script, moved)] = script;
        }
        if (scripts.Count == 0)
        {
            return [];
        }
        // Listed as they were or, read again by now, as they are.
        List<(ProjectModel Model, ScriptProject Project)> all = [.. projects.Select(p => (p, new ScriptProject(PathNames.AfterMoves(p.Path, moved), PathNames.BeforeMoves(p.Path, moved))))];
        List<(string, string, IReadOnlyList<TextEdit>, IReadOnlyList<string>)> followed = [];
        foreach ((ProjectModel model, ScriptProject project) in all)
        {
            // Its own scripts, then those of the projects it references and of those that reference it, as its calls reach.
            List<ScriptProject> serving = [project, .. all.Where(o => !ReferenceEquals(o.Model, model) && (model.ProjectReferences.Any(r => PathNames.Same(r, o.Model.Path))
                || o.Model.ProjectReferences.Any(r => PathNames.Same(r, model.Path)))).Select(o => o.Project)];
            if (!scripts.Keys.Any(s => serving.Any(p => PathNames.IsUnder(s, Path.GetDirectoryName(p.Was)!))))
            {
                continue;
            }
            foreach (string file in FolderWalk.Files(project.Folder, built: true, enters: folder => !ProjectFolders.HoldsProject(folder))
                .Where(f => RazorFiles.Is(f) || PathNames.HasExtension(f, [".cs"])))
            {
                if (open.Text(file) is { } text && JsModuleMoves.Followed(text, scripts, serving, [.. all.Select(a => a.Project)], File.Exists) is var (edits, left) && edits.Count + left.Count > 0)
                {
                    followed.Add((file, text, edits, left));
                }
            }
        }
        return followed;
    }

    /// <summary>Whether an offset lies between two double quotes on its line, where a call's identifier or a module's path is.</summary>
    private static bool InString(TextSnapshot text, int offset)
    {
        int line = text.GetLineFromOffset(Math.Min(offset, text.Length));
        string row = text.GetLineText(line);
        int column = offset - text.GetLine(line).Start;
        return column >= 0 && column <= row.Length && row.LastIndexOf('"', Math.Max(0, column - 1)) >= 0 && row.IndexOf('"', column) >= 0;
    }
}
