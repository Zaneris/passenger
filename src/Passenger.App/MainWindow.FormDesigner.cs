using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Navigation;
using Passenger.App.Workspace;
using Passenger.App.State;
using Passenger.App.WinForms;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.WinForms;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;
using Passenger.Xaml.Projects;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>A Windows Forms form's or user control's design (<see cref="FormDesignPane"/>): its code file and its designer
/// file show its design beside their code or alone in the editor's place, as the form layout on the tab strip and under View
/// says (View Code, Code and Design, View Designer), the choice kept in the store's previews.json; the design follows the
/// designer code as it is typed, saved or changed on disk, and the project's builds; each file's design lasts while it is
/// open, its designer running while the design is shown or was the last hidden. Its edits (a gesture, a key, the Toolbox, Delete, Bring to Front,
/// Send to Back) are written into the designer file as one command of global Undo each, which Undo in the design takes back.</summary>
public partial class MainWindow
{
    private ToolboxView? toolbox;
    private FormProperties? formProperties;

    /// <summary>The properties and events of the component chosen in the design shown, in the Properties window, made as a
    /// design first shows.</summary>
    public FormProperties? FormProperties => formProperties;

    /// <summary>The Toolbox tool window, built as it is first shown or asked for.</summary>
    public ToolboxView ToolboxWindow => toolbox ?? (ToolboxView)Dock[ToolWindowIds.Toolbox].Content;

    /// <summary>How long typing pauses before the designer is sent the code.</summary>
    private static readonly TimeSpan DesignSettle = TimeSpan.FromMilliseconds(400);

    /// <summary>Each open form's design, by the file shown, while it lasts.</summary>
    private readonly Dictionary<OpenDocument, ShownDesign> designs = [];

    /// <summary>The form each open file is one of the files of (none for any other, and none while unread), read off the
    /// window's thread as it is first asked and again as a file of it is written, comes or goes.</summary>
    private readonly ConditionalWeakTable<OpenDocument, FormRead> formsOf = [];

    /// <summary>A file's design while it lasts.</summary>
    public FormDesignPane? DesignPaneOf(OpenDocument document) => designs.TryGetValue(document, out ShownDesign? shown) ? shown.Pane : null;

    private void AddFormDesigner()
    {
        AddFormLayout(A.FormCodeOnly, ActionTitles.FormCodeOnly, PaneView.Editor, ["Code Only", "Form's Code", "Hide Form Designer"]);
        AddFormLayout(A.FormCodeAndDesign, ActionTitles.FormCodeAndDesign, PaneView.Split, ["Form Designer Beside the Code", "Form Designer Under the Code"]);
        AddFormLayout(A.FormDesignOnly, ActionTitles.FormDesignOnly, PaneView.Preview, ["Design Only", "Windows Forms Designer", "Form Designer"]);
        Editors.Designs = document => FormOf(document) is not null;
        Editors.DesignOf = DesignOf;
        Editors.LayoutChanged += (_, changed) =>
        {
            if (changed.Kind == PaneKind.Form)
            {
                FollowDesigners();
                structure?.FollowActive();
            }
        };
        Editors.ActiveChanged += (_, _) => FollowDesigners();
        AddDesignEdits();
        // Built as it is first shown, over the design shown then.
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Toolbox, ToolWindowTitles.Toolbox, IconKeys.FormsApp, () =>
        {
            ToolboxView view = new();
            toolbox = view;
            view.AddRequested += (_, entry) => AddFromToolbox(entry, null);
            view.Dragging += (_, dragged) => DesignUnder(dragged.Pointer, out Point? at)?.ShowDrop(at);
            view.Dropped += (_, dropped) =>
            {
                HideDrops();
                if (DesignUnder(dropped.Pointer, out Point? at) is { } pane && at is { } point)
                {
                    AddFromToolbox(dropped.Entry, (pane, point));
                }
            };
            view.DragLost += (_, _) => HideDrops();
            FollowToolbox();
            return view;
        }, Docking.ToolAnchor.LeftBottom)
        {
            Purpose = ToolWindowPurposes.Toolbox,
            Serves = ToolWindowServes.FormsProjects,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithFiles,
            Action = A.ShowToolbox,
            ExpandAll = () => ToolboxWindow.ExpandAll(),
            CollapseAll = () => ToolboxWindow.CollapseAll(),
        });
        Editors.Closed += (_, document) =>
        {
            EndDesign(document);
            if (designs.Count == 0)
            {
                Dock.Go(ToolWindowIds.Toolbox);
            }
        };
        Closed += (_, _) =>
        {
            foreach (OpenDocument document in designs.Keys.ToList())
            {
                EndDesign(document);
            }
        };
    }

    /// <summary>The designs follow a session from now: its builds and evaluations, its trust and what changes its files on
    /// disk. Those made before it (a form opened as its folder opens) end, each one shown made again for it.</summary>
    private void BindDesigns(ProjectSession next)
    {
        foreach (OpenDocument document in designs.Keys.ToList())
        {
            EndDesign(document);
        }
        next.TrustChanged += (_, _) => WhileBound(next, () =>
        {
            foreach (ShownDesign shown in designs.Values)
            {
                IdeErrors.Observe(shown.Design.RestartAsync());
            }
        });
        buildRun.BuildFinished += (_, _) => WhileBound(next, () => IdeErrors.Observe(DesignsFollowBuildsAsync()));
        next.ProjectsEvaluated += (_, _) => WhileBound(next, () => IdeErrors.Observe(DesignsFollowBuildsAsync()));
        Editors.FollowSidePanes();
        FollowDesigners();
    }

    /// <summary>A form's layout as an action, checked while it is in force (<see cref="ChooseLayout"/>).</summary>
    private void AddFormLayout(string id, Words title, PaneView view, IReadOnlyList<string> words) =>
        actions!.Add(new IdeAction(id, title, ActionGroups.Editor, _ => ChooseLayout(PaneKind.Form, view))
        {
            WhyNot = context => context.File is null ? Refusals.NoFile : FormOf(context.File) is null ? Refusals.NoForm : null,
            IsChecked = context => context.File is { } file && FormOf(file) is not null && Editors.ViewOf(PaneKind.Form) == view,
            Menus = view == PaneView.Preview ? [new MenuPlace("View", 4, 4)] : [],
            Words = words,
        });

    /// <summary>The form a file is one of the files of, as last read (<see cref="ReadFormAsync"/>), its first read begun as it
    /// is first asked; null for any other file, and while it is unread.</summary>
    private FormFiles? FormOf(OpenDocument document)
    {
        if (DesignerLanguage.Of(document.Path) is null || document.OfNoFile)
        {
            return null;
        }
        if (!formsOf.TryGetValue(document, out FormRead? known))
        {
            known = new FormRead();
            formsOf.Add(document, known);
            IdeErrors.Observe(ReadFormAsync(document, known));
        }
        return known.Files;
    }

    /// <summary>Reads which form a file is one of the files of off the window's thread, from the editor's texts where they
    /// are open; where the last read asked finds it otherwise than it was, its group shows or leaves its design, as its
    /// opening asked where it is still the file shown (<see cref="ShowFormAsOpened"/>).</summary>
    private async Task ReadFormAsync(OpenDocument document, FormRead known)
    {
        int asked = ++known.Asked;
        OpenTexts texts = Editors.Texts();
        string path = document.Path;
        FormFiles? read = await BackgroundWork.Run(() => FormFiles.Of(path, texts.Text));
        if (asked != known.Asked)
        {
            return;
        }
        OpenedAs? opened = known.Opened;
        known.Opened = null;
        if (read == known.Files)
        {
            return;
        }
        known.Files = read;
        if (read is not null && opened is { } how && Editors.ActiveFile == document)
        {
            ShowFormView(read, document, how);
        }
        Editors.FollowSidePanes();
        FollowDesigners();
    }

    /// <summary>A file just opened, where it is a form's, shows what its opening asks: its code where it was opened at a place
    /// in it; opened whole, the form's own file its design on Windows while Settings opens forms in the designer, and its
    /// designer file its code. A file not read yet as a form's is shown so once it is (<see cref="ReadFormAsync"/>).</summary>
    private void ShowFormAsOpened(OpenDocument document, OpenedAs opened)
    {
        if (FormOf(document) is { } files)
        {
            ShowFormView(files, document, opened);
        }
        else if (formsOf.TryGetValue(document, out FormRead? reading))
        {
            reading.Opened = opened;
        }
    }

    /// <summary>The form layout turned to show what an opening of one of a form's files asks, where it hides it: the design
    /// and the code shown together stay so.</summary>
    private void ShowFormView(FormFiles files, OpenDocument document, OpenedAs opened)
    {
        PaneView? asked = opened == OpenedAs.AtPlace ? PaneView.Editor
            : settings.OpenFormsInDesigner && PathNames.Same(document.Path, files.Code) ? PaneView.Preview : PaneView.Editor;
        PaneLayout layout = Editors.LayoutOf(PaneKind.Form);
        if (asked is { } view && layout.View != PaneView.Split && layout.View != view)
        {
            Editors.SetLayout(PaneKind.Form, layout with { View = view });
        }
    }

    /// <summary>A form's design over its files as the window has them and its project as it stands, not started; with
    /// <paramref name="looks"/>, telling how each component is drawn, for an agent; over other <paramref name="texts"/> where given.</summary>
    private FormDesign DesignOver(FormFiles files, bool looks = false, Func<string, TextSnapshot?>? texts = null)
    {
        return new FormDesign(files, texts ?? (path => Editors.TextOf(path)), () =>
        {
            IReadOnlyList<ProjectModel> projects = session.Projects;
            Func<string, ProjectEvaluation?>? evaluations = session.Xaml.Evaluations;
            return new FormProject(form => BuiltFor(projects, form), form => FormsOfAsync(projects, evaluations, form), form => GlobalUsingsOf(projects, form),
                form => ProjectModel.Owning(projects, form.Designer)?.Property(Passenger.Host.CarriedProperties.Nullable) is "enable" or "annotations")
            {
                Root = form => form.Language == DesignerLanguage.VisualBasic ? ProjectModel.Owning(projects, form.Designer)?.Property(Passenger.Host.CarriedProperties.RootNamespace) : null,
                Licences = form => ProjectModel.Owning(projects, form.Designer) is { } licensed ? LicencesOf(licensed, form.Language) : null,
                LicensedFrom = form => [.. (ProjectModel.Owning(projects, form.Designer)?.AssemblyReferences ?? []).Select(a => a.Path).OfType<string>().Where(FoundPaths.Askable)
                    .Select(Path.GetDirectoryName).OfType<string>().Distinct(PathNames.Comparer).Where(f => Directory.Exists(f) && Directory.EnumerateFiles(f, "*.lic").Any())],
                Declares = form => ProjectModel.Owning(projects, form.Designer) is { } own ? (own.Evaluated?.AssemblyName ?? own.Name, SourceComponents.Of(own, form.Language)) : null,
                Parts = form => ProjectModel.Owning(projects, form.Designer) is { } whose ? SourceComponents.PartsOf(whose, form.Language, form.Class, GlobalUsingsOf(projects, form)) : [],
            };
        })
        {
            Looks = looks,
            // What an agent reads and writes of values means the same on every machine.
            ValuesIn = looks ? System.Globalization.CultureInfo.InvariantCulture : null,
        };
    }

    /// <summary>A form's file's design, made as it is first asked for; null for any other file.</summary>
    private FormDesignPane? DesignOf(OpenDocument document)
    {
        if (designs.TryGetValue(document, out ShownDesign? kept))
        {
            return kept.Pane;
        }
        if (FormOf(document) is not { } files)
        {
            return null;
        }
        FormDesign design = DesignOver(files);
        FormDesignPane pane = new(design, id => Request(id));
        Debounce typing = new(DesignSettle, design.UpdateAsync);
        EventHandler<DocumentChangedEventArgs> changed = (_, _) => typing.Restart();
        foreach (OpenDocument open in Editors.Documents.Where(d => files.Reads(d.Path)))
        {
            open.Text.Changed += changed;
        }
        ShownDesign shown = new(design, pane, typing, changed);
        designs[document] = shown;
        pane.ComponentChosen += (_, chosen) =>
        {
            announcer.Tell(pane.Ordering && pane.NumbersShown.TryGetValue(chosen.Field, out string? number) ? FormWords.TabPlaceOf(control: Words.Verbatim(chosen.Field), place: Words.Verbatim(number))
                : pane.AllChosen is { Count: > 1 } all ? FormWords.ChosenTogether(count: all.Count, last: Words.Verbatim(chosen.Field)) : Said(chosen), Urgency.Polite, pane);
            FollowChoice(shown, chosen.Field);
        };
        pane.TextTyped += (_, text) => TypeOnForm(shown, text);
        pane.EditRequested += (_, edit) => IdeErrors.Observe(EditDesignAsync(shown, edit));
        pane.Typed = async (edit, keeps) => (await EditDesignAsync(shown, edit, keeps: keeps)).Refused is null;
        pane.KindsRequested += (_, from) =>
        {
            List<Control> kinds = ItemKindsOf(shown);
            if (kinds.Count > 0)
            {
                Open(new ContextMenu { ItemsSource = kinds, PlacementTarget = from }, from);
            }
        };
        pane.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            ShowDesignMenu(pane);
        };
        pane.DefaultEventRequested += (_, box) => IdeErrors.Observe(HookAsync(shown, [box.Field], box.DefaultEvent!, null));
        pane.NeedsChanged += (_, _) =>
        {
            if (Editors.ActiveGroup.Side == pane)
            {
                Dock.EditorsNeed = pane.Needs;
            }
        };
        design.ToolboxChanged += (_, _) => FollowToolbox();
        design.Changed += (_, _) =>
        {
            FollowToolbox();
            if (Editors.ActiveGroup.Side == pane)
            {
                structure?.Invalidate();
            }
        };
        IdeErrors.Observe(design.StartAsync());
        return pane;
    }

    /// <summary>A component chosen in a design: its properties, or what it shares with those chosen beside it, listed in the Properties window and its row chosen in the
    /// Structure window's outline, where the design is the one shown.</summary>
    private void FollowChoice(ShownDesign shown, string field)
    {
        shown.Design.Inspect(field, shown.Pane.ChosenBeside);
        if (Editors.ActiveGroup.Side == shown.Pane)
        {
            structure?.ChooseRow(row => DesignOutline.FieldOf(row) == field);
            ShowProperties(PropertiesOf(shown));
        }
    }

    /// <summary>The Structure window's outline of a file while its design is shown in the active group: its components.</summary>
    private Navigation.FileOutline? DesignOutlineOf(OpenDocument document) =>
        designs.TryGetValue(document, out ShownDesign? shown) && Editors.ActiveGroup.Side == shown.Pane ? new DesignOutline(shown.Design) : null;

    /// <summary>A row of the Structure window chosen: where it is a design's component, chosen in the design too, its properties
    /// and events in the Properties window; false for a row of any other outline.</summary>
    private bool ComponentRowChosen(Navigation.SymbolRow? row)
    {
        if (row is null || DesignOutline.FieldOf(row) is not { } field || Editors.ActiveGroup.Side is not FormDesignPane pane
            || designs.Values.FirstOrDefault(d => d.Pane == pane) is not { } shown)
        {
            return false;
        }
        pane.Choose(field);
        shown.Design.Inspect(field, pane.ChosenBeside);
        ShowProperties(PropertiesOf(shown));
        return true;
    }

    /// <summary>Find Usages on a row of the Structure window: where it is a design's component, of the field its designer
    /// file declares, or of the form's class for the form itself, gone to first as any member's is; false for a row of
    /// any other outline.</summary>
    private bool FindComponentUsages(Navigation.SymbolRow row)
    {
        if (DesignOutline.FieldOf(row) is not { } field || Editors.Active is not { } document || !designs.TryGetValue(document, out ShownDesign? shown))
        {
            return false;
        }
        FormFiles files = shown.Design.Files;
        string declares = field.Length == 0 ? files.Code : files.Designer;
        string? text = Editors.TextOf(declares)?.ToString();
        int? at = text is null ? null : field.Length == 0 ? files.Language.NameOf(text, files.Class)
            : files.Declared.Read(text) is { } source && source.Fields.ToList().FindIndex(f => f.Name == field) is >= 0 and int nth ? source.Layout.Fields[nth].Named : null;
        Words gone = FormWords.DeclaresNoField(Words.Verbatim(Path.GetFileName(declares)), Words.Verbatim(field.Length == 0 ? files.Class : field));
        if (at is not int named)
        {
            Refuse(gone);
            return true;
        }
        NavigateTo(declares, TextSnapshot.From(text!).GetPosition(named));
        RequestOnShown(AppActions.FindUsages, declares, now => now.ToString() == text, gone);
        return true;
    }

    /// <summary>The design the active group shows has its chosen component's properties in the Properties window, the first
    /// time one shows, its Toolbox and Properties beside it (<see cref="Docking.DockHost.Offer"/>), and the room it needs to
    /// show the form whole, which the side windows give it down to their least (<see cref="Docking.DockHost.EditorsNeed"/>);
    /// with none shown, the Properties window lets a design's go.</summary>
    private void FollowDesignWindows()
    {
        Dock.EditorsNeed = Editors.ActiveGroup.Side is FormDesignPane designed ? designed.Needs : 0;
        if (Editors.ActiveGroup.Side is FormDesignPane pane && designs.Values.FirstOrDefault(d => d.Pane == pane) is { } shown)
        {
            Dock.Offer(ToolWindowIds.Toolbox);
            ShowProperties(PropertiesOf(shown));
        }
        else
        {
            LetGoOfProperties(formProperties);
        }
    }

    /// <summary>The properties pane over a design, made once and wired to its edits.</summary>
    private FormProperties PropertiesOf(ShownDesign shown)
    {
        if (formProperties is null)
        {
            formProperties = new FormProperties(popups.ShowUnder, () => popups.Close());
            formProperties.SetRequested += (_, set) => DesignShown(shown => Spoken(shown.Design.Inspected, set.Property)
                ? Speak(shown, set.Text)
                : EditDesignAsync(shown, Edit(shown, DesignEditKinds.Set, set.Property, set.Text)));
            formProperties.ResetRequested += (_, property) => DesignShown(shown => Spoken(shown.Design.Inspected, property)
                ? Speak(shown, null)
                : EditDesignAsync(shown, Edit(shown, DesignEditKinds.Reset, property, null)));
            formProperties.UnhookRequested += (_, raised) => DesignShown(shown => EditDesignAsync(shown, Edit(shown, DesignEditKinds.Unhook, raised, null)));
            formProperties.HookRequested += (_, hook) => DesignShown(shown => HookAsync(shown, Inspected(shown), hook.Event, hook.Handler));
            formProperties.Typed = async typed => designs.Values.FirstOrDefault(d => d.Design == typed.Design) is { } of && await WriteTypedAsync(of, typed);
            formProperties.ItemsRequested += (_, items) => DesignShown(shown => EditDesignAsync(shown, Edit(shown, DesignEditKinds.Items, items.Property, items.Lines)));
            formProperties.AddItemRequested += (_, item) => DesignShown(shown => EditDesignAsync(shown, Edit(shown, DesignEditKinds.AddItem, item.Property, null) with { Type = item.Type }));
            formProperties.PictureRequested += (_, property) => DesignShown(shown => PictureAsync(shown, Edit(shown, DesignEditKinds.Picture, property, null)));
        }
        formProperties.Show(shown.Design);
        return formProperties;

        static DesignEdit Edit(ShownDesign shown, string kind, string member, string? text) =>
            new(kind) { Components = Inspected(shown), Member = member, Text = text };

        static IReadOnlyList<string> Inspected(ShownDesign shown) => shown.Design.InspectedTogether is { Count: > 0 } all ? Standing(shown, all) : [string.Empty];

        static Task Speak(ShownDesign shown, string? language)
        {
            shown.Design.Speak(language);
            return Task.CompletedTask;
        }

        void DesignShown(Func<ShownDesign, Task> act)
        {
            if (formProperties?.Shown is { } design && designs.Values.FirstOrDefault(d => d.Design == design) is { } now)
            {
                IdeErrors.Observe(act(now));
            }
        }
    }

    /// <summary>Components chosen together, those the form no longer has left out.</summary>
    private static IReadOnlyList<string> Standing(ShownDesign shown, IReadOnlyList<string> chosen) =>
        chosen.Count == 1 ? chosen : [.. chosen.Where(c => c == chosen[^1] || shown.Design.Components.Any(d => d.Field == c))];

    /// <summary>What is typed on a form with a component chosen, typed in its property's row of the Properties window, which comes
    /// where it isn't shown; the form has the keys again once it is entered.</summary>
    private void TypeOnForm(ShownDesign shown, string text)
    {
        if (Dock[ToolWindowIds.Properties] is { IsShown: false })
        {
            Dock.ShowBehind(ToolWindowIds.Properties);
        }
        FormProperties properties = PropertiesOf(shown);
        ShowProperties(properties);
        UpdateLayout();
        properties.Type(text, () => shown.Pane.Focus());
        // Afloat, its window has the keys while it is typed in.
        if (TopLevel.GetTopLevel(properties) is Window apart && apart != this)
        {
            apart.Activate();
        }
    }

    /// <summary>What was typed in a row of Properties or Events written to the components it was typed for, once the edits under
    /// way have ended, none of which takes it along as it fails, why not said. False only where it may be written yet: a value that is none
    /// holds back no save, close or build after it, which would find it no better.</summary>
    private async Task<bool> WriteTypedAsync(ShownDesign shown, FormTyped typed)
    {
        // Entered over values that differ with nothing typed, which would empty each of them.
        if (typed.Row.Property is { Differs: true } && typed.Text.Length == 0)
        {
            return true;
        }
        await MadeAsync(shown.Design);
        string named = typed.Text.Trim();
        IReadOnlyList<string> components = Standing(shown, typed.Components);
        if (typed.Row.Naming)
        {
            return await RenameComponentAsync(shown, components[^1], named) || components[^1].Length == 0 || !CSharpNames.Starts(named.FirstOrDefault()) || !named.All(CSharpNames.Continues);
        }
        if (typed.Row.Event is { } raised)
        {
            return !(await HookAsync(shown, components, raised.Name, named.Length == 0 ? null : named, goes: typed.Entered)).MayPass;
        }
        if (Spoken(components[^1], typed.Row.Name))
        {
            shown.Design.Speak(typed.Text);
            return true;
        }
        DesignEdit edit = new(DesignEditKinds.Set) { Components = components, Member = typed.Row.Name, Text = typed.Text };
        return !(await EditDesignAsync(shown, edit, follows: false)).MayPass;
    }

    /// <summary>A localizable form's Language is the language it is designed in, which no code writes: the design is drawn in it.</summary>
    private static bool Spoken(string? component, string property) => component?.Length == 0 && property == "Language";

    /// <summary>A picture's property given the picture in a file the person picks, which the designer keeps in the form's .resx.</summary>
    private async Task PictureAsync(ShownDesign shown, DesignEdit edit)
    {
        IReadOnlyList<string> picked = await PickFiles(FormWords.ChoosePictureFor(Words.Verbatim(edit.Member ?? string.Empty)),
            [Pickers.Type(FormWords.Pictures, ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.ico", "*.tif", "*.tiff"])], false);
        if (picked is [var file])
        {
            await EditDesignAsync(shown, edit with { Text = file });
        }
    }

    /// <summary>A handler hooked to an event of a component, or of several (the one named, else the one hooked or the designer's name for it),
    /// declared in the form's code where it declares none, all one command of Undo; then gone to in the code, which the
    /// form's file shows, unless it was named by a row being left (<paramref name="goes"/>).</summary>
    private async Task<DesignEdited> HookAsync(ShownDesign shown, IReadOnlyList<string> fields, string raised, string? handler, bool goes = true)
    {
        DesignEdited done = await EditDesignAsync(shown, new DesignEdit(DesignEditKinds.Hook) { Components = fields, Member = raised, Text = handler },
            follows: goes);
        if (goes && done.Refused is null && done.Handler is { } method)
        {
            GoToHandler(shown.Design, method);
        }
        return done;
    }

    /// <summary>The form's code shown at a handler's body, the design giving way to it as to any place in the code.</summary>
    private void GoToHandler(FormDesign design, string method)
    {
        FormFiles files = design.Files;
        // In the code where it declares it, else in the file that does: another part of the class, or a form it derives from.
        (string path, string declaring) = Editors.TextOf(files.Code) is { } code && files.Declared.Has(code.ToString(), method) ? (files.Code, files.Class)
            : design.Parts.Declaring(method) is { } part ? (part.Path, part.Class) : (files.Code, files.Class);
        if (Editors.TextOf(path) is not { } text || files.Language.MethodOf(text.ToString(), declaring, method) is not { } declared)
        {
            Refuse(FormWords.DeclaresNoMethod(Words.Verbatim(Path.GetFileName(files.Code)), Words.Verbatim(method)));
            return;
        }
        string written = text.ToString();
        int body = Passenger.Text.TextNavigation.NextLineStart(written, declared.Body);
        NavigateTo(path, text.GetPosition(Passenger.Text.TextNavigation.LineEnd(written, body)));
    }

    /// <summary>A component renamed as (Name) asks: its field through a rename of the code, which takes its Name and its
    /// section's comment along, one command of Undo; the form itself keeps its class's name. Whether it was, why not said.</summary>
    private async Task<bool> RenameComponentAsync(ShownDesign shown, string field, string name)
    {
        if (field.Length == 0)
        {
            Refuse(Refusals.FormNameIsItsClass);
            return false;
        }
        FormFiles files = shown.Design.Files;
        (OpenDocument document, IDisposable hold) = Editors.Lend(files.Designer, goes: true);
        try
        {
            if (files.Declared.Read(document.Text.Snapshot.ToString()) is not { } source
                || source.Fields.ToList().FindIndex(f => f.Name == field) is not (>= 0 and var at))
            {
                Refuse(FormWords.DeclaresNoField(Words.Verbatim(Path.GetFileName(files.Designer)), Words.Verbatim(field)));
                return false;
            }
            RefactorOutcome renamed = await Assist.Actions.RenameSymbolAsync(document, source.Layout.Fields[at].Named, name, renameFiles: false, patience: null);
            if (renamed.Problem is { } why)
            {
                Refuse(why);
                return false;
            }
            // Another chosen meanwhile stays so.
            if (shown.Design.Inspected == field)
            {
                shown.Design.Inspect(name);
                shown.Pane.Choose(name);
            }
            announcer.Tell(renamed.Said, Urgency.Polite, shown.Pane);
            return true;
        }
        finally
        {
            hold.Dispose();
        }
    }

    /// <summary>What the person typed in place and hasn't entered, made now, so what is asked next has it: a table's cell at once,
    /// a form's item and a value in the Properties window (of <paramref name="of"/>'s design or page alone where named) in time,
    /// and the <paramref name="steps"/> asked of a design still being made; whether all of it was, null where there is none.
    /// Asked for the person alone: an agent's build never ends a word they are typing.</summary>
    private Task<bool>? TakeTyped(OpenDocument? of = null, bool steps = true)
    {
        TakeTypedCell();
        List<Task<bool>> making = [.. designs.Where(d => of is null || d.Key == of).Select(d => d.Value.Pane.TakeTyped()).OfType<Task<bool>>()];
        making.AddRange(designs.Where(d => steps && d.Value.Design.Editing && (of is null || d.Key == of)).Select(d => MadeAsync(d.Value.Design)));
        if (formProperties is { } listed && (of is null || designs.TryGetValue(of, out ShownDesign? closing) && closing.Design == listed.Shown) && listed.TakeTyped() is { } writing)
        {
            making.Add(writing);
        }
        if (xamlValues is { } page && (of is null || page.Target?.Document == of) && page.TakeTyped() is { } written)
        {
            making.Add(written);
        }
        return making.Count == 0 ? null : AllAsync(making);

        static async Task<bool> AllAsync(List<Task<bool>> making) => (await Task.WhenAll(making)).All(made => made);
    }

    /// <summary>The table's cell being typed in written as it stands, which waits for nothing, so the system's end of the session keeps it.</summary>
    private void TakeTypedCell() => (actions!.Context().Focused as Visual)?.FindAncestorOfType<Tables.CellGrid>()?.TakeTyped();

    /// <summary>A tab closed over what is typed on its design closes once that is made, its design gone after it; it stays open
    /// where that can't be, saying why, and closes as it is asked again.</summary>
    private bool ClosesOnceTyped(EditorGroup group, OpenDocument document)
    {
        if (TakeTyped(document) is not { } making)
        {
            return false;
        }
        IdeErrors.Observe(CloseAsync());
        return true;

        async Task CloseAsync()
        {
            if (await making)
            {
                Editors.CloseTab(group, document);
            }
        }
    }

    /// <summary>The changed files of the form whose design is shown for a file, but itself: a change on the design is written
    /// into the designer file and the .resx, so Save takes them with it.</summary>
    private List<OpenDocument> FormUnsaved(OpenDocument? shown) =>
        shown is not null && designs.TryGetValue(shown, out ShownDesign? design) && Editors.ActiveGroup.Side == design.Pane
            ? [.. Editors.Documents.Where(d => d.IsModified && d != shown && design.Design.Files.Reads(d.Path))] : [];

    /// <summary>Delete, Bring to Front, Send to Back, Move Up and Move Down of the components chosen in the design with the
    /// keys, in its menu and Find Action; Delete takes the Delete key there.</summary>
    private void AddDesignEdits()
    {
        actions!.Add(new IdeAction(A.FormDelete, ActionTitles.FormDelete, ActionGroups.Design, context => Edit(context, DesignEditKinds.Delete))
        {
            WhyNot = context => DesignWhyNot(context),
            KeysOf = () => Passenger.Editor.EditorActions.Delete,
            Words = ["Delete Component", "Remove Control"],
        });
        actions.Add(new IdeAction(A.FormBringToFront, ActionTitles.FormBringToFront, ActionGroups.Design, context => Edit(context, DesignEditKinds.Front))
        {
            WhyNot = context => DesignWhyNot(context, orders: true),
            Words = ["Order", "Z-order"],
        });
        actions.Add(new IdeAction(A.FormSendToBack, ActionTitles.FormSendToBack, ActionGroups.Design, context => Edit(context, DesignEditKinds.Back))
        {
            WhyNot = context => DesignWhyNot(context, orders: true),
            Words = ["Order", "Z-order"],
        });

        actions.Add(new IdeAction(A.FormMoveUp, ActionTitles.FormMoveUp, ActionGroups.Design, context => Edit(context, DesignEditKinds.Order, -1))
        {
            WhyNot = context => DesignWhyNot(context) ?? DesignWith(context)?.Pane.Chosen switch
            {
                { Place: null } => Refusals.NotInList,
                { Place: 0 } => Refusals.FirstInList,
                _ => null,
            },
            Words = ["Move Item Up", "Order"],
        });
        actions.Add(new IdeAction(A.FormMoveDown, ActionTitles.FormMoveDown, ActionGroups.Design, context => Edit(context, DesignEditKinds.Order, 1))
        {
            WhyNot = context => DesignWhyNot(context) ?? DesignWith(context)?.Pane.Chosen switch
            {
                { Place: null } => Refusals.NotInList,
                { Place: var place, Places: var places } when place == places - 1 => Refusals.LastInList,
                _ => null,
            },
            Words = ["Move Item Down", "Order"],
        });
        actions.Add(new IdeAction(A.FormTabOrder, ActionTitles.FormTabOrder, ActionGroups.Design, context => DesignWith(context)?.Pane.ToggleOrdering())
        {
            WhyNot = context => DesignWith(context) is not { } shown ? Refusals.NoFormDesign : !shown.Design.Running ? shown.Design.Status
                : shown.Design.Components.Any(FormTabOrder.Numbers) ? null : Refusals.NoControlsToNumber,
            IsChecked = context => DesignWith(context)?.Pane.Ordering == true,
            Words = ["TabIndex", "Tab Index", "Focus Order"],
        });
        foreach ((string id, Words title, FormArrangement how, IReadOnlyList<string> words) in Arrangements)
        {
            actions.Add(new IdeAction(id, title, ActionGroups.Design, context =>
            {
                if (DesignWith(context) is { } shown)
                {
                    Arrange(shown, how, title);
                }
            })
            {
                WhyNot = context => DesignWhyNot(context) ?? (DesignWith(context)!.Pane.AllChosen.Count >= FormArranging.Least(how) ? null
                    : FormArranging.Least(how) > 2 ? Refusals.ThreeControlsChosen : Refusals.TwoControlsChosen),
                Words = words,
            });
        }

        void Edit(ActionContext context, string kind, int by = 0)
        {
            if (DesignWith(context) is { } shown && shown.Pane.Chosen is { } chosen)
            {
                IdeErrors.Observe(EditDesignAsync(shown, new DesignEdit(kind) { Components = kind == DesignEditKinds.Order ? [chosen.Field] : [.. shown.Pane.AllChosen.Select(c => c.Field)], X = by }));
            }
        }
    }

    /// <summary>What lines up, sizes alike and spaces out the controls chosen in a design, in its menu's order.</summary>
    private static readonly IReadOnlyList<(string Id, Words Title, FormArrangement How, IReadOnlyList<string> Words)> Arrangements =
    [
        (A.FormAlignLefts, ActionTitles.FormAlignLefts, FormArrangement.Lefts, ["Align Lefts"]),
        (A.FormAlignCenters, ActionTitles.FormAlignCenters, FormArrangement.Centers, ["Align Centers Vertically", "Center Horizontally"]),
        (A.FormAlignRights, ActionTitles.FormAlignRights, FormArrangement.Rights, ["Align Rights"]),
        (A.FormAlignTops, ActionTitles.FormAlignTops, FormArrangement.Tops, ["Align Tops"]),
        (A.FormAlignMiddles, ActionTitles.FormAlignMiddles, FormArrangement.Middles, ["Align Middles", "Center Vertically"]),
        (A.FormAlignBottoms, ActionTitles.FormAlignBottoms, FormArrangement.Bottoms, ["Align Bottoms"]),
        (A.FormSameWidth, ActionTitles.FormSameWidth, FormArrangement.SameWidth, ["Same Width"]),
        (A.FormSameHeight, ActionTitles.FormSameHeight, FormArrangement.SameHeight, ["Same Height"]),
        (A.FormSameSize, ActionTitles.FormSameSize, FormArrangement.SameSize, ["Same Size"]),
        (A.FormSpaceAcross, ActionTitles.FormSpaceAcross, FormArrangement.SpaceAcross, ["Horizontal Spacing", "Distribute Horizontally"]),
        (A.FormSpaceDown, ActionTitles.FormSpaceDown, FormArrangement.SpaceDown, ["Vertical Spacing", "Distribute Vertically"]),
    ];

    /// <summary>The controls chosen in a design arranged by the one chosen last, one command of Undo.</summary>
    private void Arrange(ShownDesign shown, FormArrangement how, Words title)
    {
        IdeErrors.Observe(EditDesignAsync(shown, new DesignEdit(DesignEditKinds.Arrange) { Components = [.. shown.Pane.AllChosen.Select(c => c.Field)], How = how }, title));
    }

    /// <summary>The design with the keys, as an action is asked of it.</summary>
    private ShownDesign? DesignWith(ActionContext context) =>
        (context.Focused as Visual)?.FindAncestorOfType<FormDesignPane>(includeSelf: true) is { } pane ? designs.Values.FirstOrDefault(d => d.Pane == pane) : null;

    /// <summary>Why an action on a design's chosen component greys: no design has the keys, none of its components is chosen,
    /// the form itself is, or its designer does not run.</summary>
    private Words? DesignWhyNot(ActionContext context, bool orders = false) => DesignWith(context) is not { } shown ? Refusals.NoFormDesign
        : shown.Pane.Chosen is not { } chosen ? Refusals.NoComponentChosen
        : chosen.Field.Length == 0 ? Refusals.FormItselfStays
        : orders && FormDesignPane.InTray(chosen) ? Refusals.TrayHasNoOrder
        : orders && !chosen.Control ? Refusals.ItemHasNoOrder
        : !shown.Design.Running ? shown.Design.Status
        : null;

    /// <summary>A design's menu: with several controls chosen how they are arranged, Cut, Copy, Paste and Delete, Bring to Front,
    /// Send to Back, Move Up, Move Down, then Tab Order and View Code.</summary>
    private void ShowDesignMenu(FormDesignPane pane)
    {
        ActionContext context = actions!.Context();
        MenuEntry separator = new(null);
        List<Control> items = [.. new[] { new MenuEntry(Passenger.Editor.EditorActions.Cut), new MenuEntry(Passenger.Editor.EditorActions.Copy), new MenuEntry(Passenger.Editor.EditorActions.Paste),
            new MenuEntry(A.FormDelete), separator, new MenuEntry(A.FormBringToFront), new MenuEntry(A.FormSendToBack),
            new MenuEntry(A.FormMoveUp), new MenuEntry(A.FormMoveDown), separator, new MenuEntry(A.FormTabOrder), new MenuEntry(A.FormCodeOnly) }.Select(entry => FlyoutEntry(entry, context))];
        if (designs.Values.FirstOrDefault(d => d.Pane == pane) is { } shown && ItemKindsOf(shown) is { Count: > 0 } kinds)
        {
            items.InsertRange(0, [ToolWindows.ListMenus.Sub(FormWords.AddItemMenu, kinds), new Separator()]);
        }
        if (pane.AllChosen.Count > 1)
        {
            items.InsertRange(0, [Arranging(FormWords.AlignMenu, 0, 6), Arranging(FormWords.SameSizeMenu, 6, 3), Arranging(FormWords.SpaceMenu, 9, 2), new Separator()]);
        }
        Open(new ContextMenu { ItemsSource = items, PlacementTarget = pane }, pane);

        MenuItem Arranging(Words title, int from, int count) => ToolWindows.ListMenus.Sub(title, Arrangements.Skip(from).Take(count).Select(a => FlyoutEntry(new MenuEntry(a.Id), context)));
    }

    /// <summary>The kinds of item the strip or menu chosen in a design takes, a row each, its usual one first; none for any other
    /// component, and where nothing may be added.</summary>
    private static List<Control> ItemKindsOf(ShownDesign shown) =>
        shown.Pane.Chosen is { Items: { } items } owner && shown.Design.WhyNotAdded is null && shown.Design.Inspected == owner.Field
            && shown.Design.Properties.FirstOrDefault(p => p.Name == items.Collection) is { Adds: { } adds }
            ? [.. FormKinds.UsualFirst(items.Usual, adds).Select(kind => ToolWindows.ListMenus.Item(Words.Verbatim(kind.Split(',')[0].Split('.', '+')[^1]), () => shown.Pane.AddItem(kind)))] : [];

    /// <summary>An edit of a design made and written as one command of global Undo, named as the Edit menu names it; said to
    /// a screen reader once made, the component it made or moved chosen (or the one it <paramref name="keeps"/> chosen, or, where it
    /// doesn't <paramref name="follows"/>, whichever is by then); why not in the status bar.</summary>
    private async Task<DesignEdited> EditDesignAsync(ShownDesign shown, DesignEdit edit, Words? titled = null, string? keeps = null, bool follows = true)
    {
        Words named = edit.Components switch
        {
            [var only] => only.Length == 0 ? FormWords.TheForm : Words.Verbatim(only),
            [] => Words.Verbatim(string.Empty),
            { Count: > 3 } many => FormWords.ControlsCounted(many.Count),
            _ => Words.Names(edit.Components).Aggregate(Clauses.Beside),
        };
        Words member = Words.Verbatim(edit.Member ?? string.Empty);
        Words type = Words.Verbatim(edit.Type?.Split(',')[0].Split('.')[^1] ?? string.Empty);
        Words title = titled ?? edit.Kind switch
        {
            DesignEditKinds.Add => FormWords.EditAdd(type),
            DesignEditKinds.Move => edit.Parent is { } into ? FormWords.EditMoveInto(named, into.Length == 0 ? FormWords.TheForm : Words.Verbatim(into)) : FormWords.EditMove(named),
            DesignEditKinds.Arrange => edit.Each is [{ Kind: DesignEditKinds.Resize }, ..] ? FormWords.EditResize(named) : FormWords.EditMove(named),
            DesignEditKinds.TabOrder => ActionTitles.FormTabOrder,
            DesignEditKinds.Resize or DesignEditKinds.Grow => FormWords.EditResize(named),
            DesignEditKinds.Delete => FormWords.EditDelete(named),
            DesignEditKinds.Front => FormWords.EditFront(named),
            DesignEditKinds.Back => FormWords.EditBack(named),
            DesignEditKinds.Set => FormWords.EditSet(named, member),
            DesignEditKinds.Reset => FormWords.EditReset(named, member),
            DesignEditKinds.Hook => FormWords.EditHook(named, member),
            DesignEditKinds.Items or DesignEditKinds.Picture => FormWords.EditSet(named, member),
            DesignEditKinds.AddItem when edit.Text is { } typed => FormWords.EditAddTyped(text: Words.Verbatim(typed), owner: named),
            DesignEditKinds.AddItem => FormWords.EditAddItem(type, named, member),
            DesignEditKinds.Order => edit.X < 0 ? FormWords.EditUp(named) : FormWords.EditDown(named),
            _ => FormWords.EditUnhook(named, member),
        };
        string? before = shown.Pane.Chosen?.Field;
        DesignEdited done = await shown.Design.EditAsync(edit, title, (name, changes) => Assist.ApplyFileChangesAsync(name, changes));
        if (done.Passed)
        {
            return done;
        }
        if (done.Refused is { } why)
        {
            Refuse(why, done.Place is (string file, int line) ? new StatusPlace(FormWords.OpenAtLine(file: Words.Verbatim(Path.GetFileName(file)), line: Numbers.Words(line + 1)), () => NavigateTo(file, new TextPosition(line, 0))) : null);
            return done;
        }
        // The designer code as it landed reaches the apps running the form, as any written file of theirs does.
        IdeErrors.Observe(XamlWrittenAsync([shown.Design.Files.Designer]));
        // Another chosen meanwhile stays so, for the keys pressed on it, but where the edit makes what is chosen after it.
        bool chosenSince = keeps is null && shown.Pane.Chosen is { } since && since.Field != before && edit.Kind is not (DesignEditKinds.Add or DesignEditKinds.AddItem or DesignEditKinds.Paste);
        if (follows && !chosenSince && (keeps ?? done.Chosen) is { } chosen)
        {
            if (keeps is null && done.Together.Count > 1)
            {
                shown.Pane.Choose(done.Together);
            }
            else
            {
                shown.Pane.Choose(chosen);
            }
            FollowChoice(shown, chosen);
        }
        announcer.Tell(shown.Pane.Chosen is { } now && edit.Kind != DesignEditKinds.Delete ? FormWords.EditDone(title, Said(now)) : title, Urgency.Polite, shown.Pane);
        if (done.Noted is { } noted)
        {
            Refuse(noted);
        }
        return done;
    }

    /// <summary>A Toolbox item added to the design shown: where it was dropped on one, else into the chosen container of the
    /// active group's (the chosen component's holder where it holds none), a step from the control chosen there. The design has the keys after.</summary>
    private void AddFromToolbox(ToolboxEntry entry, (FormDesignPane Pane, Point At)? dropped)
    {
        if (entry.Unbuilt)
        {
            Refuse(FormWords.BuildToUse(Words.Verbatim(entry.Name)), new StatusPlace(ActionTitles.Build, () => Request(A.Build)));
            return;
        }
        FormDesignPane? pane = dropped?.Pane ?? Editors.ActiveGroup.Side as FormDesignPane;
        if (pane is null || designs.Values.FirstOrDefault(d => d.Pane == pane) is not { } shown)
        {
            Refuse(Refusals.NoFormDesign);
            return;
        }
        DesignEdit edit = dropped is { At: var at }
            ? new DesignEdit(DesignEditKinds.Add) { Type = entry.Type, X = (int)at.X, Y = (int)at.Y }
            : new DesignEdit(DesignEditKinds.Add) { Type = entry.Type, Parent = pane.Holder, Beside = pane.Chosen is { } chosen && chosen.Parent == pane.Holder ? chosen.Field : null };
        // The keys go with what was added: the arrows move it, Delete and Undo take it back.
        pane.Focus();
        IdeErrors.Observe(EditDesignAsync(shown, edit));
    }

    /// <summary>The design shown under a pointer, with the point of its frame there; none (and its drop mark hidden) elsewhere.</summary>
    private FormDesignPane? DesignUnder(PointerEventArgs pointer, out Point? at)
    {
        at = null;
        FormDesignPane? found = null;
        foreach (ShownDesign shown in designs.Values)
        {
            if (found is null && shown.Pane.FrameAt(pointer) is { } point)
            {
                found = shown.Pane;
                at = point;
                continue;
            }
            shown.Pane.ShowDrop(null);
        }
        return found;
    }

    private void HideDrops()
    {
        foreach (ShownDesign shown in designs.Values)
        {
            shown.Pane.ShowDrop(null);
        }
    }

    /// <summary>The Toolbox lists the items of the design the active group shows, or says why it lists none: a design that draws
    /// nothing yet, or whose designer does not run (<see cref="FormDesign.Instead"/>); one designed in another language than its
    /// default one takes no component.</summary>
    private void FollowToolbox()
    {
        if (toolbox is null)
        {
            return;
        }
        FormDesign? design = Editors.ActiveGroup.Side is FormDesignPane pane ? pane.Design : null;
        // A design that takes nothing now (designed in another language) offers nothing to add, saying why.
        toolbox.Show(design is { WhyNotAdded: null } ? design.Toolbox : [],
            design is null ? Refusals.NoFormDesign : design.WhyNotAdded ?? (design is { Running: true, Frame: not null } ? design.Status : design.Instead), design?.ToolboxLacks);
    }

    /// <summary>The editor's actions a design with the keys takes (<see cref="DesignTakes"/>).</summary>
    private static readonly HashSet<string> DesignEdits =
    [
        Passenger.Editor.EditorActions.Undo, Passenger.Editor.EditorActions.Redo, Passenger.Editor.EditorActions.Delete, Passenger.Editor.EditorActions.Backspace,
        Passenger.Editor.EditorActions.SelectAll, Passenger.Editor.EditorActions.Copy, Passenger.Editor.EditorActions.Cut, Passenger.Editor.EditorActions.Paste,
    ];

    /// <summary>The keys a design with the keys takes from the editor's actions: Undo and Redo take back or make again its
    /// file's changes, Delete deletes its chosen component.</summary>
    private bool DesignTakes(FormDesignPane pane, string action)
    {
        switch (action)
        {
            case Passenger.Editor.EditorActions.Undo when pane.Ordering:
                pane.TakeBackNumber();
                return true;
            case Passenger.Editor.EditorActions.Redo or Passenger.Editor.EditorActions.Delete or Passenger.Editor.EditorActions.Backspace or Passenger.Editor.EditorActions.SelectAll or Passenger.Editor.EditorActions.Copy
                or Passenger.Editor.EditorActions.Cut or Passenger.Editor.EditorActions.Paste when pane.Ordering:
                return true;
            case Passenger.Editor.EditorActions.Undo or Passenger.Editor.EditorActions.Redo:
                return UndoDesign(pane, action == Passenger.Editor.EditorActions.Redo);
            // The field typed in tells an erased word's last Backspace from one that deletes.
            case Passenger.Editor.EditorActions.Backspace when pane.Field is { IsKeyboardFocusWithin: true }:
                return false;
            case Passenger.Editor.EditorActions.Delete or Passenger.Editor.EditorActions.Backspace:
                Request(A.FormDelete);
                return true;
            case Passenger.Editor.EditorActions.SelectAll:
                pane.ChooseAll();
                return true;
            case Passenger.Editor.EditorActions.Copy or Passenger.Editor.EditorActions.Cut:
                IdeErrors.Observe(CopyDesignAsync(pane, action == Passenger.Editor.EditorActions.Cut));
                return true;
            case Passenger.Editor.EditorActions.Paste:
                IdeErrors.Observe(PasteDesignAsync(pane));
                return true;
            default:
                return false;
        }
    }

    /// <summary>The controls chosen in a design copied, with what they hold, to the clipboard as their designer code; a cut takes
    /// them out after, one command of Undo named as Cut.</summary>
    private async Task CopyDesignAsync(FormDesignPane pane, bool cut)
    {
        if (designs.Values.FirstOrDefault(d => d.Pane == pane) is not { } shown || pane.Chosen is not { } chosen)
        {
            Refuse(Refusals.NoComponentChosen);
            return;
        }
        if (chosen.Field.Length == 0)
        {
            Refuse(Refusals.FormItselfStays);
            return;
        }
        List<string> fields = [.. pane.AllChosen.Select(c => c.Field)];
        if (await shown.Design.CopiedAsync(fields) is not { } copied)
        {
            Refuse(Refusals.NotCopiedOrPasted);
            return;
        }
        await ClipboardText.CopyAsync(pane, copied);
        if (cut)
        {
            await EditDesignAsync(shown, new DesignEdit(DesignEditKinds.Delete) { Components = fields }, actions![Passenger.Editor.EditorActions.Cut]?.Title);
        }
    }

    /// <summary>The controls the clipboard holds the designer code of pasted into the container chosen in a design (the chosen
    /// control's holder where it holds none), one command of Undo named as Paste.</summary>
    private async Task PasteDesignAsync(FormDesignPane pane)
    {
        if (designs.Values.FirstOrDefault(d => d.Pane == pane) is not { } shown)
        {
            return;
        }
        string? copied = await ClipboardText.ReadAsync(pane);
        await EditDesignAsync(shown, new DesignEdit(DesignEditKinds.Paste) { Text = copied, Parent = pane.Holder }, actions![Passenger.Editor.EditorActions.Paste]?.Title);
    }

    /// <summary>Undo or Redo asked in a design: the design's file's own step where it is open, unless a command that changed its .resx came after, else the last
    /// command, where it changed either, taken back unasked, as the design shows what it takes back; true once taken.</summary>
    private bool UndoDesign(FormDesignPane pane, bool redo)
    {
        if (designs.Values.FirstOrDefault(d => d.Pane == pane) is not { } shown)
        {
            return false;
        }
        if (shown.Design.Editing)
        {
            // Pressed after steps still waiting, it takes back the last of them.
            IdeErrors.Observe(OnceMadeAsync(shown.Design));
            return true;
        }
        FormFiles files = shown.Design.Files;
        string file = files.Designer;
        if (Editors.Find(file) is { } open)
        {
            // A change of a localizable form may write its .resx alone, which is no step of the designer file's.
            if (Editors.Commands.Latest(open, redo) is { } latest && latest.Texts.All(t => t.Document != open) && Kept(latest))
            {
                UndoCommand(redo, null, asks: false);
                return true;
            }
            if (!UndoCommand(redo, open, asks: false))
            {
                if (!(redo ? open.Text.CanRedo : open.Text.CanUndo))
                {
                    Refuse(redo ? Refusals.NothingToRedo : Refusals.NothingToUndo);
                }
                Editors.Step(open, redo);
            }
            return true;
        }
        if ((redo ? Editors.Commands.ToRedo(null) : Editors.Commands.ToUndo(null)) is { } command && (command.Texts.Any(t => PathNames.Same(t.Path, file)) || Kept(command)))
        {
            UndoCommand(redo, null, asks: false);
            return true;
        }
        Refuse(redo ? Refusals.NothingToRedo : Refusals.NothingToUndo);
        return true;

        bool Kept(CommandHistory.Command command) => command.Moves.Count == 0 && command.Texts.Select(t => t.Path).Concat(command.Created.Select(c => c.Path)).Any(path => path.EndsWith(".resx", StringComparison.OrdinalIgnoreCase) && files.Reads(path));

        async Task OnceMadeAsync(FormDesign design)
        {
            await MadeAsync(design);
            UndoDesign(pane, redo);
        }
    }

    /// <summary>A design's edits under way and those waiting made, or let go of.</summary>
    private static async Task<bool> MadeAsync(FormDesign design)
    {
        while (design.Editing)
        {
            await design.Edited;
        }
        return true;
    }

    /// <summary>A component chosen in a design as a screen reader hears it: its field, its type and its box.</summary>
    private static Words Said(DesignedBox chosen) => FormWords.ComponentAt(chosen.Field.Length == 0 ? FormWords.FormItself : Words.Verbatim(chosen.Field), Words.Verbatim(chosen.Type),
        Number(chosen.X), Number(chosen.Y), Number(chosen.Width), Number(chosen.Height));

    /// <summary>A place or size of a design in units, as the screen reader is told it.</summary>
    private static Words Number(double units) => Numbers.Words(units, 0);

    /// <summary>The designers run for the designs shown and the last hidden, as the previewers do (<see cref="FollowPreviewers"/>);
    /// every other one rests, its last frame kept.</summary>
    private void FollowDesigners()
    {
        FollowToolbox();
        FollowDesignWindows();
        FollowPreviewers();
    }

    /// <summary>Files changed on disk: the designs reading them draw them again, a .resx of the form's too (an open file's
    /// change is its text's own), and an open file whose form files were written, came or went is read again for its form.</summary>
    private void FormFilesChanged(IReadOnlyCollection<string> paths, bool every)
    {
        foreach (ShownDesign shown in designs.Values)
        {
            if (every || paths.Any(shown.Design.Files.Reads))
            {
                shown.Typing.Restart();
            }
            // A control of the project's own written, or gone, is in its Toolbox, or no longer.
            if (every || paths.Any(p => DesignerLanguage.Of(p) == shown.Design.Files.Language))
            {
                IdeErrors.Observe(shown.Design.FollowDeclaredAsync());
            }
        }
        foreach ((OpenDocument document, FormRead known) in formsOf)
        {
            if (Editors.Documents.Contains(document) && (every || paths.Any(p => FormFiles.ReadFor(document.Path, p))))
            {
                IdeErrors.Observe(ReadFormAsync(document, known));
            }
        }
    }

    /// <summary>A build ended or evaluations landed: each design whose project names another build than the one its designer
    /// was started on starts it again on that one (a form opened before its project's evaluation landed, on the build it names).</summary>
    private async Task DesignsFollowBuildsAsync()
    {
        foreach (ShownDesign shown in designs.Values.ToList())
        {
            await shown.Design.FollowBuildAsync();
            await shown.Design.FollowDeclaredAsync();
        }
    }

    /// <summary>The assembly a form's project's last build made, or left unfinished where only Windows can finish it (in one of the SDK's
    /// formats, in its obj folder), the later of the two; null where it has none. Read off the window's thread.</summary>
    private static string? BuiltFor(IReadOnlyList<ProjectModel> projects, FormFiles files)
    {
        if (ProjectModel.Owning(projects, files.Designer) is not { } project || project.Property(Passenger.Host.CarriedProperties.TargetPath) is not { } built)
        {
            return null;
        }
        string? unfinished = project.Property(Passenger.Host.CarriedProperties.PassengerDrawnFrom)
            ?? (project.TargetFrameworks.Any(FrameworkNames.IsNetFramework) && project.Property(Passenger.Host.CarriedProperties.ProjectAssetsFile) is { } assets
                ? Path.Combine(Path.GetDirectoryName(assets)!, "passenger.drawn", Path.GetFileName(built)) : null);
        return ((string?[])[built, unfinished]).OfType<string>().Where(File.Exists).MaxBy(File.GetLastWriteTimeUtc);
    }

    /// <summary>The licenses.licx of a .NET Framework project: the one it has, else in the folder of its properties, as Visual Studio makes
    /// it, for one of the format from before the SDK; none for one of the SDK's that has none, nor for any other. Read off the window's thread.</summary>
    private static string? LicencesOf(ProjectModel project, DesignerLanguage language)
    {
        const string Named = "licenses.licx";
        if (!project.TargetFrameworks.Any(FrameworkNames.IsNetFramework))
        {
            return null;
        }
        string properties = Path.Combine(project.Folder, language == DesignerLanguage.VisualBasic ? "My Project" : "Properties");
        return project.Evaluated?.Items.FirstOrDefault(i => PathNames.HasExtension(i.Path, [".licx"]))?.Path
            ?? (project.Evaluated?.IsClassic == true ? Path.Combine(Directory.Exists(properties) ? properties : project.Folder, Named) : null);
    }

    /// <summary>The reference assembly of the Windows Forms a form's project is compiled against; null where its evaluation has
    /// not landed, or names none. Read off the window's thread.</summary>
    private static async Task<string?> FormsOfAsync(IReadOnlyList<ProjectModel> projects, Func<string, ProjectEvaluation?>? evaluations, FormFiles files) =>
        ProjectModel.Owning(projects, files.Designer) is { } project && evaluations?.Invoke(project.Path) is { } evaluation
            ? ProjectInputs.Read(project.Path, await Passenger.App.Xaml.XamlService.DotnetAsync(project.Path), evaluation).References.FirstOrDefault(r => Path.GetFileName(r) == "System.Windows.Forms.dll") : null;

    /// <summary>The namespaces a form's project's global usings bring: those its build last wrote (its obj folder's
    /// GlobalUsings.g.cs, else the SDK's implicit ones where it has written none) and those its own C# files declare; a Visual
    /// Basic project's imports.
    /// Read off the window's thread.</summary>
    private static IReadOnlyList<string> GlobalUsingsOf(IReadOnlyList<ProjectModel> projects, FormFiles files)
    {
        if (ProjectModel.Owning(projects, files.Designer) is not { } project)
        {
            return [];
        }
        if (files.Language == DesignerLanguage.VisualBasic)
        {
            return project.Evaluated?.Imports ?? [];
        }
        IReadOnlyList<string> declared = SourceGlobalUsings.Of(project);
        if (project.Property(Passenger.Host.CarriedProperties.ProjectAssetsFile) is not { } assets
            || Path.GetDirectoryName(assets) is not { } obj || !Directory.Exists(obj))
        {
            return declared.Count == 0 ? [] : [.. FormDesign.ImplicitUsings.Union(declared, StringComparer.Ordinal)];
        }
        try
        {
            FileInfo? newest = new DirectoryInfo(obj).EnumerateFiles("*.GlobalUsings.g.cs", SearchOption.AllDirectories).MaxBy(f => f.LastWriteTimeUtc);
            if (newest is null)
            {
                return declared.Count == 0 ? [] : [.. FormDesign.ImplicitUsings.Union(declared, StringComparer.Ordinal)];
            }
            return [.. File.ReadLines(newest.FullName).Select(SourceGlobalUsings.Named).OfType<string>().Union(declared, StringComparer.Ordinal)];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return declared;
        }
    }

    private void EndDesign(OpenDocument document)
    {
        if (!designs.Remove(document, out ShownDesign? shown))
        {
            return;
        }
        shown.Typing.Stop();
        foreach (OpenDocument open in Editors.Documents)
        {
            open.Text.Changed -= shown.Changed;
        }
        document.Text.Changed -= shown.Changed;
        shown.Design.Dispose();
        foreach (EditorGroup group in Editors.Groups.Where(g => g.Side == shown.Pane))
        {
            group.Side = null;
        }
    }

    /// <summary>The form an open file was last read to be one of the files of, how many reads were asked of it, and how it was
    /// opened while unread, which the next read shows it as.</summary>
    private sealed class FormRead
    {
        public FormFiles? Files { get; set; }

        public int Asked { get; set; }

        public OpenedAs? Opened { get; set; }
    }

    /// <summary>A file's design while it lasts: the design, its pane, the pause typing waits for, and its handler of the files' changes.</summary>
    private sealed record ShownDesign(FormDesign Design, FormDesignPane Pane, Debounce Typing, EventHandler<DocumentChangedEventArgs> Changed);
}
