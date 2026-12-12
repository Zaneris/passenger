using Avalonia.Interactivity;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The window's share of IDE Internal Errors: the status bar's red mark counting what was caught, its popup,
/// and the C# server's restarts said where the person looks.</summary>
public partial class MainWindow
{
    private void AddErrors()
    {
        IdeErrors.Install();
        IdeErrors.Raised += OnIdeError;
        Closed += (_, _) =>
        {
            IdeErrors.Raised -= OnIdeError;
            IdeErrors.SayRepeats();
        };
        ShowErrorCount();
        actions!.Add(new IdeAction(AppActions.ShowLog, ActionTitles.ShowLog(FileManager.Name), ActionGroups.Help, _ => ShowLog())
        {
            Menus = [new MenuPlace("Help", 1, 0)],
        });
        // The page opens in the person's browser, in front of their windows, and nobody reads it from an agent's own Passenger.
        actions.Add(new IdeAction(AppActions.ReportProblem, ActionTitles.ReportProblem, ActionGroups.Help, _ => ReportProblem(null))
        {
            WhyNot = context => AskedByAgent(context) ? Refusals.ReportIsThePersons : null,
            Menus = [new MenuPlace("Help", 1, 1)],
        });
    }

    /// <summary>Every window counts it; the one in front says it, where the person looks.</summary>
    private void OnIdeError(object? sender, IdeError error)
    {
        ShowErrorCount();
        if (PassengerApp.Front is not { IsVisible: true } front || front == this)
        {
            Say(WindowWords.IdeError(error.Worded ?? Words.Verbatim(error.Message)), ErrorsPlace);
        }
    }

    /// <summary>The different errors listed, a repeat counting once; more past the list's limit, which only the log has.</summary>
    private void ShowErrorCount()
    {
        int count = IdeErrors.Errors.Count;
        ErrorsButton.IsVisible = count > 0;
        ShownWords.SetText(ErrorsCount, IdeErrors.Unlisted > 0 ? WindowWords.CountAndMore(count) : Numbers.Words(count));
    }

    private void OnErrorsClicked(object? sender, RoutedEventArgs e) => ShowErrors();

    /// <summary>The errors caught since the last Clear All, the latest chosen.</summary>
    public ErrorsPopup ShowErrors()
    {
        ErrorsPopup popup = new(IdeErrors.Errors, IdeErrors.Unlisted);
        popup.LogAsked += (_, _) => ShowLog();
        popup.ReportAsked += (_, error) => ReportProblem(error);
        popup.Done += (_, _) =>
        {
            popups.Close();
            ShowErrorCount();
        };
        popups.Show(popup);
        return popup;
    }

    /// <summary>Opens the person's browser at GitHub's new issue page for Passenger filled in (<see cref="ProblemReport"/>), of
    /// an error IDE Internal Errors shows, or Help's with none, for the person to read, change and submit there; the address
    /// is made off the window's thread, nothing private in it and no open folder's path. Refused to an agent's input, as
    /// an agent's ide_action is.</summary>
    public void ReportProblem(IdeError? error)
    {
        UiThread.Check();
        if (RefusedToAgentsInput(Refusals.ReportIsThePersons))
        {
            return;
        }
        Func<(ReportFacts Facts, ReportPrivacy Privacy)> gathered = ReportGathered();
        IdeErrors.Observe(BrowseReportAsync());

        async Task BrowseReportAsync()
        {
            Uri address = await BackgroundWork.Run(() =>
            {
                (ReportFacts facts, ReportPrivacy privacy) = gathered();
                return ProblemReport.Address(error, facts, privacy, ProblemReport.Longest);
            });
            Browse(address);
            Say(WindowWords.ReportOpened);
        }
    }

    /// <summary>What a report says of this Passenger and keeps private, as the window has them now: the theme and language in
    /// force, and every window's open folders. Called on the window's thread, its answer read off it, as Linux names its
    /// distribution in a file (<see cref="ReportFacts.Of"/>).</summary>
    private Func<(ReportFacts Facts, ReportPrivacy Privacy)> ReportGathered()
    {
        UiThread.Check();
        string theme = ReportFacts.ThemeOf(Themes.Look, Themes.Scheme, ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark, Themes.InHighContrast);
        string language = ReportFacts.LanguageOf(UiLanguage.InForce);
        List<string> folders = [];
        foreach (MainWindow window in PassengerApp.Windows.Append(this).Distinct())
        {
            folders.AddRange(window.session.Folder is { } open ? [open, .. window.session.Reached] : window.session.Reached);
        }
        return () => (ReportFacts.Of(theme, language), ReportPrivacy.OfThisMachine(folders));
    }

    /// <summary>Help, Show Log in Finder (Explorer on Windows): the log chosen in the logs folder.</summary>
    public void ShowLog()
    {
        IdeErrors.Flush();
        Directory.CreateDirectory(IdeErrors.LogFolder);
        ShowInFileManager(File.Exists(IdeErrors.LogPath) ? IdeErrors.LogPath : IdeErrors.LogFolder);
    }
}
