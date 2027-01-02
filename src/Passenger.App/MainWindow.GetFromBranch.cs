using Passenger.App.Editors;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>Get from Branch: files take a branch's, tag's or revision's version whole, as one command of global Undo,
/// which puts the person's own back.</summary>
public partial class MainWindow
{
    /// <summary>Each file takes <paramref name="revision"/>'s text of it (at <c>Then</c>, else at <c>Origin</c>, where the last
    /// commit has a file renamed since), written in that version's encoding and line breaks, the open ones showing it; a file
    /// the revision has none of goes to the Trash. One command Undo takes back whole; refused, nothing written, where a file is
    /// binary in the revision, a symbolic link in it or here (whose text is a link's target, never a file's), in a folder not
    /// trusted stored through a filter, or git could not say what the revision has. What came of it is in the status bar.</summary>
    public async Task<VcsOutcome> GetFromAsync(string revision, string version, IReadOnlyList<(string Path, string Then, string? Origin)> files)
    {
        VcsController vcs = session.Vcs;
        if (vcs.Repository is null)
        {
            return Told(false, vcs.NoRepository);
        }
        if (await vcs.WhyNotWrittenOutAsync([.. files.Select(f => f.Path)]) is { } filtered)
        {
            return Told(false, filtered);
        }
        List<(string Path, FileText Text)> writes = [];
        List<string> deletes = [];
        foreach ((string path, string then, string? origin) in files)
        {
            if (new FileInfo(path).LinkTarget is not null)
            {
                return Told(false, VcsWords.LinkHere(Path.GetFileName(path)));
            }
            FileVersion? was;
            bool link;
            try
            {
                string at = then;
                was = await vcs.VersionAsync(revision, then, path);
                if (was is null && origin is not null && !PathNames.Same(origin, then))
                {
                    at = origin;
                    was = await vcs.VersionAsync(revision, origin, path);
                }
                link = was is not null && await vcs.IsLinkAtAsync(revision, at);
            }
            catch (GitUnreadException unread)
            {
                return Told(false, VcsWords.DidNotTakeVersion(Words.Verbatim(Path.GetFileName(path)), version, unread.Why));
            }
            if (link)
            {
                return Told(false, VcsWords.LinkInVersion(Path.GetFileName(path), version));
            }
            if (was is { Stored: null })
            {
                return Told(false, VcsWords.BinaryInVersionTaken(Path.GetFileName(path), version));
            }
            if (was?.Stored is { } stored)
            {
                writes.Add((path, stored));
            }
            else if (File.Exists(path))
            {
                deletes.Add(path);
            }
        }
        Words what = Plural.Listed(Words.Names(files.Select(f => Path.GetFileName(f.Path))));
        if (vcs != session.Vcs)
        {
            return new VcsOutcome(false, VcsWords.WindowLeftFolder);
        }
        using CommandHistory.Recording made = Editors.Commands.Record(VcsWords.GetFrom(what, version));
        if (writes.Count > 0 && await ChangeFileAsync([.. writes.Select(w => w.Path)], () =>
        {
            foreach ((string path, FileText text) in writes)
            {
                FileText.Save(path, text.Text, text.Encoding, text.HasBom, text.CrBreaks);
            }
            return null;
        }, made) is { } problem)
        {
            return Told(false, VcsWords.DidNotTakeVersion(what, version, await made.TakenBackAsync(problem)));
        }
        if (deletes.Count > 0 && await TrashAsync(deletes, made) is not [])
        {
            return Told(false, VcsWords.DidNotTakeVersion(what, version, await made.TakenBackAsync(status.Text ?? VcsWords.NoTrashMove)));
        }
        IReadOnlyList<Words> taken = Words.Names(writes.Select(w => Path.GetFileName(w.Path)));
        IReadOnlyList<Words> trashed = Words.Names(deletes.Select(Path.GetFileName).OfType<string>());
        Words[] said =
        [
            .. taken.Count == 0 ? [] : new[] { VcsWords.TookVersion(taken.Count, Plural.Listed(taken), version) },
            .. trashed.Count == 0 ? [] : new[] { VcsWords.TrashedNotInVersion(Plural.Listed(trashed), version) },
        ];
        return Told(true, VcsWords.UndoPutsYoursBack(said.Length == 0 ? Words.Verbatim(string.Empty) : said.Aggregate(Clauses.Then)));

        VcsOutcome Told(bool succeeded, Words message)
        {
            status.Text = message;
            ActionWork.Tell(succeeded, message);
            return new VcsOutcome(succeeded, message);
        }
    }
}
