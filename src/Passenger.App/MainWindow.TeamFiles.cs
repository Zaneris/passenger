using Passenger.App.Editors;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The team files an earlier Passenger kept at the folder's top (<see cref="State.TeamFiles"/>), taken into its
/// .passenger as the folder opens: each Git does not track moved in once; those Git tracks left where they are, their move
/// offered, as Passenger alone would delete them from everyone's checkout at the next pull.</summary>
public partial class MainWindow
{
    /// <summary>The team files Git tracks at the folder's top, each with where it would go in its .passenger.</summary>
    private IReadOnlyList<(string From, string To)> teamFilesLeft = [];

    /// <summary>The folder's team files at its top taken in as it opens, where it keeps its documents in its .passenger,
    /// off the window's thread; those Git tracks said, their move offered.</summary>
    private async Task TeamFilesInAsync(string folder)
    {
        teamFilesLeft = [];
        if (session.State is not { InFolder: true })
        {
            return;
        }
        IReadOnlyList<(string From, string To)> left = await BackgroundWork.Run(() => State.TeamFiles.Left(folder));
        Vcs.VcsController vcs = session.Vcs;
        await vcs.Opened;
        IReadOnlyList<(string Mode, string Blob)?> tracked = left.Count > 0 && vcs.Repository is { } git
            ? await git.IndexEntriesAsync([.. left.Select(l => l.From)]) : [.. left.Select(_ => ((string, string)?)null)];
        if (folder != session.Folder || left.Count == 0)
        {
            return;
        }
        (string From, string To)[] untracked = [.. left.Where((_, at) => tracked[at] is null)];
        await BackgroundWork.Run(() =>
        {
            foreach ((string from, string to) in untracked)
            {
                File.Move(from, to);
            }
        });
        teamFilesLeft = [.. left.Where((_, at) => tracked[at] is not null)];
        if (untracked.Length > 0)
        {
            TeamFilesMoved();
        }
        if (teamFilesLeft.Count > 0)
        {
            status.Say(State.StateWords.TeamFilesTracked(Plural.Listed(Words.Names(teamFilesLeft.Select(f => Path.GetFileName(f.From)))), teamFilesLeft.Count,
                ActionTitles.MoveTeamFilesIn), null, new StatusPlace(ActionTitles.MoveTeamFilesIn, () => Request(AppActions.MoveTeamFilesIn)));
        }
    }

    /// <summary>Move Team Files into .passenger: the team files Git tracks at the folder's top moved into its .passenger, one
    /// command of Undo.</summary>
    private void MoveTeamFilesIn()
    {
        IReadOnlyList<(string From, string To)> moving = teamFilesLeft;
        using CommandHistory.Recording recording = Editors.Commands.Record(WindowWords.MoveTeamFilesCommand(Plural.Listed(Words.Names(moving.Select(f => Path.GetFileName(f.From))))));
        foreach ((string from, string to) in moving)
        {
            if (recording.Move(from, to) is { } refused)
            {
                status.Text = refused;
                return;
            }
        }
        teamFilesLeft = [];
        TeamFilesMoved();
    }

    /// <summary>The runs and layer rules read again from where the team files now are.</summary>
    private void TeamFilesMoved()
    {
        session.Configurations.Configure(Projects);
        ReadLayers();
    }
}
