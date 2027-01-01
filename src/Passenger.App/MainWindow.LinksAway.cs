using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A folder not trusted is looked at for links that lead to another computer (<see cref="LinksAway"/>) before
/// anything of it is read, the window's folder staying open meanwhile. Where it has one that the person wasn't told of, the
/// trust question comes first, naming the computer: Trust and Open Without Trusting open the folder, Cancel leaves it
/// closed; an agent's open of it is refused.</summary>
public partial class MainWindow
{
    /// <summary>Ends the look under way, as a later open or the window's close does; null while nothing is looked at.</summary>
    private CancellationTokenSource? looking;

    /// <summary>The folder about to open whose trust question was answered before it opened, so it isn't asked again.</summary>
    private string? answeredFor;

    /// <summary>What the person was told of folders' links in a window that keeps no state.</summary>
    private State.TrustState linksTold = new();

    /// <summary>Opens a folder not trusted once it was looked at: at once where it has no link to another computer, or where the
    /// person was told of each; else as they answer. Given up where another folder opens here meanwhile, or another window
    /// has opened this one.</summary>
    private async Task OpenOnceLookedAsync(string path, string opening, AgentConnection? opener, Action? opened)
    {
        using CancellationTokenSource look = new();
        looking = look;
        try
        {
            if (session.Folder is null)
            {
                (this.opening, openingAt) = (opening, opens);
            }
            status.Text = WindowWords.OpeningFolder(Path.GetFileName(opening));
            IReadOnlyList<LinkAway> away;
            // Held while it looks, so a screenshot or a test finds the folder open or asked of rather than the moment between.
            using (BackgroundWork.Scope())
            {
                await TakeKeptTrustAsync();
                if (looking == look)
                {
                    TrustLaunchedWorktree(opening);
                }
                away = looking == look ? await LinksNotToldAsync(opening, look.Token) : [];
            }
            if (looking != look || (away.Count > 0 && !await AnswersLinksAsync(opening, away, look, opener)))
            {
                return;
            }
            if (PassengerApp.Windows.Any(w => w != this && w.FolderHeld is { } other && PathNames.Same(other, opening)))
            {
                LeaveClosed(opening);
                PassengerApp.OpenProject(path, OpenTarget.ThisWindow, this, opened is null ? null : _ => opened());
                return;
            }
        }
        finally
        {
            looking = looking == look ? null : looking;
        }
        await OpenFolder(path, opener, opened, looked: true);
    }

    /// <summary>The trust question of a folder with links to other computers, once the window shows: whether the folder opens.
    /// With nobody to ask, an agent's open among them, it doesn't, refused saying why.</summary>
    private async Task<bool> AnswersLinksAsync(string folder, IReadOnlyList<LinkAway> away, CancellationTokenSource look, AgentConnection? opener)
    {
        if (opener is not null || AgentsOwn)
        {
            Words refused = Refusals.LinksAway(Path.GetFileName(folder), away);
            LeaveClosed(folder);
            status.Text = refused;
            throw new RefusedException(refused);
        }
        await ShownAsync();
        bool answered = looking == look && await AnswersTrustAsync(folder, away);
        if (looking != look)
        {
            return false;
        }
        if (!answered)
        {
            LeaveClosed(folder);
            return false;
        }
        answeredFor = folder;
        return true;
    }

    /// <summary>The links of a folder not trusted that lead to computers the person wasn't told of, each logged; none of one
    /// trusted, nor once the look was ended.</summary>
    private async Task<IReadOnlyList<LinkAway>> LinksNotToldAsync(string folder, CancellationToken cancel)
    {
        if (WorkspaceTrust.Trusts(folder))
        {
            return [];
        }
        State.TrustState answers = keepsWorkspace ? Store().Trust.Value : linksTold;
        return await BackgroundWork.Run<IReadOnlyList<LinkAway>>(() =>
        {
            try
            {
                string trusting = WorkspaceTrust.FolderToTrust(folder);
                LinkAway[] away = [.. LinksAway.Under(folder, cancel).Where(link => !answers.Told(trusting, link.Computer))];
                foreach (LinkAway link in away)
                {
                    IdeErrors.Write($"{folder} is not trusted, and its {link.Link} leads to another computer, {link.Address}");
                }
                return away;
            }
            catch (OperationCanceledException)
            {
                return [];
            }
        });
    }

    /// <summary>Keeps that the person was told of a folder's links, as they answered its question.</summary>
    private void KeepLinksTold(string trusting, IReadOnlyList<LinkAway> away)
    {
        string[] computers = [.. away.Select(link => link.Computer)];
        if (keepsWorkspace)
        {
            state!.Trust.Set(state.Trust.Value.Telling(trusting, computers));
        }
        else
        {
            linksTold = linksTold.Telling(trusting, computers);
        }
    }

    /// <summary>Ends the look under way for a folder that no longer opens here.</summary>
    private void StopLooking()
    {
        looking?.Cancel();
        looking = null;
    }

    /// <summary>A folder that was to open here stays closed: what waited for it goes, and the window shows what it did before.</summary>
    private void LeaveClosed(string folder)
    {
        if (openingAt == opens)
        {
            opening = null;
        }
        waitingToOpen.RemoveAll(waiting => PathNames.Same(waiting.Folder, folder));
        status.Text = null;
        UpdateStatus();
        if (session.Folder is null && Editors.Documents.Count == 0)
        {
            Welcome.IsVisible = true;
            Welcome.FocusSearch();
        }
    }

    /// <summary>Done once the window shows, at once where it does: a question is asked over it.</summary>
    private Task ShownAsync()
    {
        if (IsVisible)
        {
            return Task.CompletedTask;
        }
        TaskCompletionSource shown = new();
        EventHandler? told = null;
        told = (_, _) =>
        {
            Opened -= told;
            shown.TrySetResult();
        };
        Opened += told;
        return shown.Task;
    }
}
