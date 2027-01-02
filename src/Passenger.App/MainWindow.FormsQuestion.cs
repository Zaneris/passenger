using Passenger.App.Conversion;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App;

/// <summary>Whether a solution's Windows Forms apps are to run on macOS and Linux too, asked once for each solution, on every
/// system: a bar over the editors once its projects are loaded, answered from what those say, whose Show What Changes opens
/// the look at it all (<see cref="ShowFormsAnywhere"/>). One for .NET Framework goes there by way of the upgrade to a newer
/// .NET, one look after the other, each a command of its own that Undo takes back. The answer is the person's, kept with
/// the banners they hid and never in the folder; an agent is not asked and doesn't answer.</summary>
public partial class MainWindow
{
    /// <summary>How long Remind Me Later waits before the solution's next opening asks again.</summary>
    private static readonly TimeSpan FormsReminder = TimeSpan.FromDays(7);

    /// <summary>The solution's apps it may be asked about, whatever was answered; none until its projects are loaded.</summary>
    private IReadOnlyList<ProjectModel> formsApps = [];

    /// <summary>When the folder was bound, which a reminder is held against: one that falls due later waits for the next opening.</summary>
    private DateTimeOffset formsBound;

    /// <summary>The session whose projects are waited for before the banners about them show; null while none is.</summary>
    private ProjectSession? stepsAwaited;

    /// <summary>The session whose upgrade to a newer .NET, begun from the bar, has built, so the second look follows.</summary>
    private ProjectSession? formsNext;

    private void AddFormsQuestion()
    {
        FormsBanner.Link(StepWords.FormsShowChanges, () => AnswerForms(ShowFormsSteps));
        FormsBanner.Link(StepWords.FormsLater, () => AnswerForms(() => PutOffBanner(FormsKey, FormsReminder)));
        FormsBanner.Link(StepWords.FormsNo, () => AnswerForms(() =>
        {
            // What the same words said of the older format or .NET is answered with them.
            List<ProjectModel> spoken = Older(FormsSpeaksFor);
            HideBanner(FormsKey);
            spoken.ForEach(project => HideBanner(ClassicKey(project)));
        }));
    }

    /// <summary>What the answer is kept by: the solution, or the folder opened without one.</summary>
    private string FormsKey => HiddenBanner.Key(HiddenBanner.FormsAnywhere, Solution?.Path ?? Folder ?? string.Empty);

    /// <summary>Whether the question stands, asked or put off.</summary>
    private bool FormsSpeaks => formsApps.Count > 0 && !BannerHidden(FormsKey);

    /// <summary>Whether the question speaks for a project of an older .NET too, so its own banner waits: every one where an app is for
    /// .NET Framework, as the upgrade that comes first then takes the whole solution, else the apps and what uses them.</summary>
    private bool FormsSpeaksFor(ProjectModel older) => FormsSpeaks && (formsApps.Any(IsForNetFramework)
        || older.WithReferenced(session.Projects).Any(each => formsApps.Any(app => IsForOlder(app) && PathNames.Same(app.Path, each.Path))));

    private static bool IsForOlder(ProjectModel app) => !app.TargetFrameworks.Any(FormsPackage.Serves);

    private static bool IsForNetFramework(ProjectModel app) => app.TargetFrameworks.All(FrameworkNames.IsNetFramework);

    private void AnswerForms(Action answer)
    {
        if (!RefusedToAgentsInput(Refusals.FormsAnswerIsThePersons))
        {
            answer();
            ShowStepBanners();
        }
    }

    /// <summary>Has the banners about the projects show what those say once all are loaded, one wait for however many land meanwhile.</summary>
    private void FollowSteps(ProjectSession next)
    {
        if (stepsAwaited != next)
        {
            stepsAwaited = next;
            IdeErrors.Observe(ReadStepsAsync(next));
        }
    }

    private async Task ReadStepsAsync(ProjectSession next)
    {
        try
        {
            await next.EvaluatedAsync();
        }
        finally
        {
            if (stepsAwaited == next)
            {
                stepsAwaited = null;
            }
        }
        if (session != next)
        {
            return;
        }
        IReadOnlyList<ProjectModel> projects = next.Projects;
        IReadOnlyList<ProjectModel> apps = AgentsOwn || Untrusted() is not null ? [] : [.. projects.Where(p => FormsAnywhere.IsAsked(p, projects))];
        if (apps.Count > 0 && !BannerHidden(FormsKey))
        {
            // A COM component is in the files alone.
            apps = await BackgroundWork.Run(() => FormsAnywhere.WithoutComponents(apps, projects, TextOnDisk));
            if (session != next || stepsAwaited is not null)
            {
                return;
            }
        }
        formsApps = apps;
        ShowStepBanners();
        if (formsNext == next)
        {
            formsNext = null;
            // The bar stays to lead on where the person is at another dialog, or chose to stay on .NET Framework.
            if (!OwnedWindows.Any(w => w.IsVisible && w.IsDialog) && formsApps.Any(app => !IsForNetFramework(app)))
            {
                ShowFormsAnywhere(null);
            }
        }
    }

    private void ShowStepBanners()
    {
        ShowFormsBanner();
        ShowClassicBanner();
    }

    private void ShowFormsBanner()
    {
        Words? said = !FormsSpeaks || BannerPutOff(FormsKey, formsBound) ? null
            : formsApps.Any(IsForOlder) ? StepWords.FormsBannerOlder(count: formsApps.Count, project: formsApps[0].Name)
            : StepWords.FormsBanner(count: formsApps.Count, project: formsApps[0].Name);
        FormsBanner.Say(said, said is null ? null : StepWords.FormsBannerTip(ActionTitles.FormsAnywhere.TrimmedEnd('…')));
    }

    /// <summary>The look the bar leads to: at all the solution's apps, after the upgrade that those of .NET Framework need first.</summary>
    private void ShowFormsSteps()
    {
        if (!formsApps.Any(IsForNetFramework))
        {
            ShowFormsAnywhere(null);
        }
        else if (WhyNotUpgrade(null) is { } refused)
        {
            Refuse(refused);
        }
        else
        {
            ShowStep(new FrameworkUpgrade(), UpgradeScope(null), FormsUpgradeWording);
        }
    }

    /// <summary>The upgrade as the first of the two looks, which says that another follows.</summary>
    private static StepWording FormsUpgradeWording => UpgradeWording with
    {
        About = looked => Words.Joined(" ", UpgradeWording.About(looked), StepWords.FormsAfterUpgrade),
        Follows = window =>
        {
            window.formsNext = window.session;
            window.FollowSteps(window.session);
        },
    };
}
