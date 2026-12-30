using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The XAML previewer beside the editor: View, XAML Preview shows each editor group's XAML file of an Avalonia,
/// WPF or .NET MAUI project with its design view to its right, drawn from the project's last build by its framework's previewer
/// and following the text as typing pauses; its layouts on the tab strip show the editor alone, both or the preview alone.
/// Where the previewer places the file's elements, a click on one selects its start tag in the editor and the element at
/// the caret is outlined. A file's preview is kept while the file is open and the preview on, and ends as either goes; its
/// previewer runs while the preview is shown, or was the last hidden. The layout is kept in the store's previews.json.</summary>
public partial class MainWindow
{
    /// <summary>How long typing pauses before the previewer is sent the text.</summary>
    private static readonly TimeSpan PreviewSettle = TimeSpan.FromMilliseconds(400);

    private readonly Dictionary<OpenDocument, ShownPreview> previews = [];

    /// <summary>Whether XAML files show their preview, beside their editor or alone.</summary>
    private bool Previewing => Editors.LayoutOf(PaneKind.Xaml).View != PaneView.Editor;

    /// <summary>What the last MAUI page's preview was chosen to be drawn as, which each MAUI preview opened since starts as.</summary>
    private MauiLook mauiLook = MauiLook.AsBuilt;

    /// <summary>The theme the last preview was chosen to be drawn in, dark or light, which each opened since starts in; null
    /// for the app's own.</summary>
    private bool? previewDark;

    /// <summary>The preview of a file while it is kept: shown, or hidden since.</summary>
    public XamlPreview? PreviewOf(OpenDocument document) => previews.TryGetValue(document, out ShownPreview? shown) ? shown.Preview : null;

    /// <summary>The preview pane of a file while it is kept.</summary>
    public XamlPreviewPane? PreviewPaneOf(OpenDocument document) => previews.TryGetValue(document, out ShownPreview? shown) ? shown.Pane : null;

    private void AddPreview()
    {
        AddPreviewToggle(A.XamlPreview, ActionTitles.XamlPreview, PaneKind.Xaml, 0, []);
        actions!.Add(new IdeAction(A.BuildForPreview, ActionTitles.BuildForPreview, ActionGroups.Editor, context => IdeErrors.Observe(BuildForPreviewAsync(context.File!)))
        {
            WhyNot = context => WhyNotPreview(context, PaneKind.Xaml)
                ?? (ProjectModel.Owning(session.Projects, context.File!.Path) is null ? Refusals.PreviewIsFor(PaneKind.Xaml) : Untrusted()),
            Words = ["preview", "build", "framework"],
        });
        actions!.Add(new IdeAction(A.AddDesignData, ActionTitles.AddDesignData, ActionGroups.Editor, context => IdeErrors.Observe(AddDesignDataAsync(context.File!)))
        {
            WhyNot = context => WhyNotPreview(context, PaneKind.Xaml)
                ?? (PreviewOf(context.File!)?.Missing is not { } missing ? Refusals.NoDesignDataToAdd
                    : missing.Add is null ? XamlWords.BlankData(Words.Verbatim(missing.Type))
                    : context.File!.ReadOnlyWhy),
            Words = ["preview", "data context", "binding", "blank"],
        });
        Editors.HasXamlPreview = document => session.Xaml.For(document) is { IsLibrary: false };
        Editors.XamlPaneOf = document => session.Xaml.For(document) is { IsLibrary: false } xaml ? PaneFor(document, xaml) : null;
        Editors.ActionAsked += (_, action) => Request(action);
        Editors.ActiveChanged += (_, _) => FollowPreviewers();
        Editors.LayoutChanged += (_, changed) =>
        {
            if (changed.Kind == PaneKind.Xaml)
            {
                FollowXamlLayout();
            }
        };
        Editors.Closed += (_, document) => EndPreview(document);
        Editors.ForEachEditor(editor => editor.SelectionChanged += (_, _) => OutlineAtCaret(editor));
        Closed += (_, _) =>
        {
            apart.Dispose();
            foreach (OpenDocument document in previews.Keys.ToList())
            {
                EndPreview(document);
            }
        };
    }

    /// <summary>The completion list closed: what a preview's text does not load for, held back while a word was half typed, is
    /// said once that rests.</summary>
    private void PreviewsTyped()
    {
        foreach (ShownPreview kept in previews.Values)
        {
            kept.Pane.Typed();
        }
    }

    /// <summary>The previews follow a session's XAML from now: the last session's end with it, and its own are made as its
    /// files are read, and again from each build it finishes.</summary>
    private void BindPreviews(ProjectSession next)
    {
        foreach (OpenDocument document in previews.Keys.ToList())
        {
            EndPreview(document);
        }
        next.Xaml.ProjectChanged += (_, _) => WhileBound(next, () =>
        {
            FollowPreviews();
            // A preview with no previewer may have read the project before its restore landed, or seen its previewer end.
            foreach (XamlPreview preview in previews.Values.Select(p => p.Preview).Where(p => !p.Running))
            {
                IdeErrors.Observe(preview.RestartAsync());
            }
        });
        // A view a page includes is drawn there from its text: an edit of it draws the page again as typing pauses.
        next.Xaml.Edited += (_, edited) => WhileBound(next, () =>
        {
            foreach ((OpenDocument page, ShownPreview shown) in previews)
            {
                if (page != edited && shown.Preview.Includes(edited.Path))
                {
                    shown.Typing.Restart();
                }
            }
        });
        buildRun.BuildFinished += (_, outcome) => WhileBound(next, () => PreviewsBuilt(outcome));
        apart.LetGo();
        next.TrustChanged += (_, _) => WhileBound(next, apart.LetGo);
        buildRun.LettingGo = () =>
        {
            apart.LetGo();
            return Task.WhenAll(previews.Values.Select(shown => shown.Preview.LetGoForBuildAsync()));
        };
        FollowPreviews();
    }

    /// <summary>Another XAML layout chosen: with the editor alone no preview is kept, and the caret's element is followed
    /// while one is shown.</summary>
    private void FollowXamlLayout()
    {
        if (!Previewing)
        {
            foreach (OpenDocument document in previews.Keys.ToList())
            {
                EndPreview(document);
            }
        }
        FollowPreviewers();
        FollowXamlValues();
    }

    /// <summary>Each editor group shows its XAML file's preview as the session reads its XAML now (a file read since, or one
    /// no longer the previewer's), and the previewers follow.</summary>
    private void FollowPreviews()
    {
        Editors.FollowSidePanes();
        FollowPreviewers();
    }

    /// <summary>The previewers and designers run as the one policy of the views beside the editor says (<see cref="RestingViews"/>):
    /// those of the previews and designs shown, and the last hidden; every other one rests.</summary>
    private void FollowPreviewers() => restingViews.Follow([.. previews.Values.Select(p => ((IRestingView)p.Preview, Shows(p.Pane))),
        .. designs.Values.Select(d => ((IRestingView)d.Design, Editors.Groups.Any(g => g.Side == d.Pane)))]);

    /// <summary>Which previews and designs keep their programs while hidden.</summary>
    private readonly RestingViews restingViews = new();

    /// <summary>Whether an editor group shows a preview's pane beside its file.</summary>
    private bool Shows(XamlPreviewPane pane) => Editors.Groups.Any(g => g.Side == pane);

    /// <summary>The programs on this machine that run a library project's code, in the folder's order: a desktop app's, not
    /// one of a device or the browser; none for a project that runs itself.</summary>
    private IReadOnlyList<ProjectModel> ProgramsOf(ProjectModel library) =>
        library.IsRunnable ? [] : [.. library.ProgramsRunning(session.Projects).Where(p => Run.Devices.DeviceTargets.PlatformsOf(p.TargetFrameworks).Count == 0 && !p.RunsInBrowser)];

    /// <summary>The programs running a library project's code (<see cref="ProgramsOf"/>), each by the assembly its build makes.</summary>
    private IReadOnlyList<string> ProgramsRunning(string project) =>
        session.Projects.FirstOrDefault(p => Passenger.Core.PathNames.Same(p.Path, project)) is { } library
            ? [.. ProgramsOf(library).Select(p => p.Property(Passenger.Host.CarriedProperties.TargetPath)).OfType<string>()]
            : [];

    private XamlPreviewPane PaneFor(OpenDocument shown, XamlDocument document)
    {
        if (previews.TryGetValue(shown, out ShownPreview? kept))
        {
            return kept.Pane;
        }
        XamlPreview preview = new(document) { ProgramsRunning = ProgramsRunning, Look = mauiLook, Dark = previewDark };
        XamlPreviewPane pane = new(preview, action => actions![action]!.Title) { Completing = () => assist.IsCompletionOpen && Editors.Active == shown };
        pane.LookChosen += (_, _) => (mauiLook, previewDark) = (preview.Look, preview.Dark);
        pane.ElementChosen += (_, element) => ChooseInEditor(pane, element);
        pane.PlaceChosen += (_, at) => GoInEditor(pane, at);
        pane.ActionRequested += (_, action) => Request(action);
        preview.Changed += (_, _) => OutlineAtCaret(pane, preview);
        preview.PartsTold += (_, _) =>
        {
            if (Editors.Groups.FirstOrDefault(g => g.Side == pane) is { } group)
            {
                preview.CaretAt(group.Editor.Selections.Primary.Caret);
            }
        };
        preview.PartPressed += (_, part) =>
        {
            // Pressed where no element of the text is drawn (a MAUI page's tab): the caret goes to the page it shows.
            if (Editors.Groups.FirstOrDefault(g => g.Side == pane) is { } group && group.Editor.Selections.Primary.Caret is var caret && (caret < part.Whole.Start || caret >= part.Whole.End))
            {
                ChooseInEditor(pane, part);
            }
        };
        Debounce typing = new(PreviewSettle, () =>
        {
            preview.Update();
            return Task.CompletedTask;
        });
        EventHandler<DocumentChangedEventArgs> changed = (_, _) =>
        {
            typing.Restart();
            pane.Typed();
        };
        shown.Text.Changed += changed;
        previews[shown] = new(preview, pane, typing, changed);
        IdeErrors.Observe(preview.StartAsync());
        return pane;
    }

    /// <summary>The element at the caret of an editor beside a preview, outlined in its frame.</summary>
    private void OutlineAtCaret(CodeEditor editor)
    {
        if (previews.Count > 0 && Editors.Groups.FirstOrDefault(g => g.Editor == editor) is { Side: XamlPreviewPane pane, Active: { } shown }
            && previews.TryGetValue(shown, out ShownPreview? kept) && kept.Pane == pane)
        {
            pane.ShowOutline(kept.Preview.ElementAround(editor.Selections.Primary.Caret));
            if (!choosingInEditor)
            {
                kept.Preview.CaretAt(editor.Selections.Primary.Caret);
            }
        }
    }

    /// <summary>A preview's frame or elements changed: the element at its editor's caret outlined again.</summary>
    private void OutlineAtCaret(XamlPreviewPane pane, XamlPreview preview)
    {
        foreach (EditorGroup group in Editors.Groups.Where(g => g.Side == pane))
        {
            pane.ShowOutline(preview.ElementAround(group.Editor.Selections.Primary.Caret));
        }
    }

    /// <summary>Whether the caret is being put on an element pressed in a preview, whose press says itself which part shows.</summary>
    private bool choosingInEditor;

    /// <summary>An element clicked in a preview: its start tag selected in the editor beside it, the caret at its start.</summary>
    private void ChooseInEditor(XamlPreviewPane pane, PreviewElement element)
    {
        if (Editors.Groups.FirstOrDefault(g => g.Side == pane) is not { } group)
        {
            return;
        }
        choosingInEditor = true;
        group.Editor.Selections = SelectionSet.Single(new Selection(element.Tag.End, element.Tag.Start));
        choosingInEditor = false;
        // The preview alone keeps the keys: the editor behind it takes the caret, which the Properties window follows.
        group.FocusShown();
    }

    /// <summary>The place a preview's error speaks of clicked: the caret goes there in the editor beside it.</summary>
    private void GoInEditor(XamlPreviewPane pane, int at)
    {
        if (Editors.Groups.FirstOrDefault(g => g.Side == pane) is not { } group)
        {
            return;
        }
        TextSnapshot text = group.Editor.Document.Snapshot;
        group.Editor.GoTo(text.GetPosition(Math.Min(at, text.Length)));
        group.FocusShown();
    }

    /// <summary>Add Design-Time Data: the page read as it stands and given its data as one change.</summary>
    private async Task AddDesignDataAsync(OpenDocument document)
    {
        TextSnapshot text = document.Text.Snapshot;
        if (session.Xaml.For(document) is not { } xaml || await xaml.FileAsync() is not { } file
            || await BackgroundWork.Run(() => Passenger.Xaml.Features.DesignData.Missing(file)) is not { Add: { } add }
            || document.Text.Snapshot != text || Editors.Groups.FirstOrDefault(g => g.Active == document) is not { } group)
        {
            return;
        }
        group.Editor.ApplyEdits(LineEndings.Fit(text, [add], document.LineEnding));
        // The button that asked goes with what it offered: the keys go to the page, where Undo takes it back.
        group.FocusShown();
    }

    /// <summary>Build for XAML Preview: a XAML file's project built for what its preview draws alone, a multi-targeted one's
    /// framework chosen, so no other framework's build holds the preview up, a MAUI project of platforms alone for none
    /// (<see cref="MauiPreviewHost.PlainBuild"/>); each preview then draws the build it made.</summary>
    private async Task BuildForPreviewAsync(OpenDocument document)
    {
        if (ProjectModel.Owning(session.Projects, document.Path) is not { } owning)
        {
            return;
        }
        // A MAUI project of platforms alone is built for none, which its preview draws and no platform's SDK is needed for.
        if (session.Xaml.For(document)?.Loading.Builder is { IsCompletedSuccessfully: true } loaded && loaded.Result?.Dialect is Passenger.Xaml.Dialects.MauiDialect
            && MauiPreviewHost.PlainBuild(owning) is { } plain)
        {
            if (work.Begin(A.BuildForPreview, WindowWords.BuildingForNoPlatform(owning.Name)) is not { } plainWork)
            {
                Say(work.Busy(A.BuildForPreview));
                return;
            }
            using (plainWork)
            {
                BuildOutcome built = await buildRun.BuildForAsync(new BuildStep(owning.Path, null) { Properties = plain }, plainWork);
                plainWork.Tell(built.Succeeded, built.Message);
            }
            return;
        }
        // A library's views are drawn in a program that runs them, whose build builds the library too.
        ProjectModel project = owning.IsRunnable ? owning : ProgramsOf(owning).FirstOrDefault() ?? owning;
        string? framework = session.Frameworks.PreviewedOf(project);
        if (work.Begin(A.BuildForPreview, framework is null ? WindowWords.BuildingForPreview(project.Shown) : WindowWords.BuildingForFramework(project.Shown, framework))
            is not { } working)
        {
            Say(work.Busy(A.BuildForPreview));
            return;
        }
        using (working)
        {
            BuildOutcome built = await buildRun.BuildForAsync(new BuildStep(project.Path, framework), working);
            working.Tell(built.Succeeded, built.Message);
        }
    }

    /// <summary>A build that succeeded is what each preview draws from then on: a shown preview whose build it changed
    /// starts its previewer again, and a hidden one's ends, to start as it is shown; after any other end, a previewer
    /// that ended for the build starts again on the build that stands.</summary>
    private void PreviewsBuilt(BuildOutcome outcome)
    {
        foreach (ShownPreview shown in previews.Values)
        {
            IdeErrors.Observe(outcome.Status == BuildStatus.Succeeded ? shown.Preview.BuiltAsync(Shows(shown.Pane)) : shown.Preview.BuildFailedAsync(Shows(shown.Pane)));
        }
    }

    /// <summary>A project's framework chosen (null: every project's): its previews start again on that framework's build,
    /// one resting doing so as it is shown.</summary>
    private void RestartPreviews(string? project)
    {
        foreach (XamlPreview preview in previews.Values.Select(p => p.Preview)
            .Where(p => project is null || Passenger.Core.PathNames.Same(p.Document.Loading.ProjectPath, project)))
        {
            IdeErrors.Observe(preview.RestartAsync());
        }
    }

    private void EndPreview(OpenDocument document)
    {
        if (!previews.Remove(document, out ShownPreview? shown))
        {
            return;
        }
        document.Text.Changed -= shown.Changed;
        shown.Typing.Stop();
        shown.Preview.Dispose();
        foreach (EditorGroup group in Editors.Groups.Where(g => g.Side == shown.Pane))
        {
            group.Side = null;
        }
    }

    /// <summary>A file's preview while it is kept: its pane, the pause in typing that sends the previewer the text, and
    /// the handler of the text's changes that restarts it.</summary>
    private sealed record ShownPreview(XamlPreview Preview, XamlPreviewPane Pane, Debounce Typing, EventHandler<DocumentChangedEventArgs> Changed);
}
