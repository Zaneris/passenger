using System.Globalization;
using Avalonia.Media.Imaging;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.Text;
using Passenger.Workspace.WinForms;
using Passenger.Xaml.Features;
using Passenger.Xaml.Localization;

namespace Passenger.App.WinForms;

/// <summary>One form's or user control's design view: its designer code read as it stands (open or on disk) and drawn by
/// Windows Forms' designer (<see cref="FormDesignHost"/>) from its project's last build, followed as its files change; what
/// the pane shows, whatever draws it: the last frame, each component's box in it, what the designer could not make of a
/// statement (at its line), or why nothing is drawn. Windows Forms draws it; the designer
/// runs only for a trusted folder, one rule on every system, and rests while the design is not shown. A UI-thread object.</summary>
public sealed class FormDesign : Editors.IRestingView, IDisposable
{
    /// <summary>The namespaces a Windows Forms project's code reads names in when it says none of its own: the SDK's implicit
    /// usings for one.</summary>
    public static readonly IReadOnlyList<string> ImplicitUsings = SdkUsings.Forms;

    private readonly Func<string, TextSnapshot?> texts;
    private readonly Func<FormProject> project;

    /// <summary>The window's waits held while the designer draws what it was sent.</summary>
    private readonly AnswerHold drawing;
    private FormDesignHost? host;

    /// <summary>The build the designer was last started on and the Windows Forms it was compiled against, as its project named
    /// them then; null for none.</summary>
    private (string? Assembly, string? Forms) startedOn;

    private string? inspected;

    /// <summary>The components chosen beside <see cref="inspected"/>, by their fields.</summary>
    private IReadOnlyList<string> beside = [];
    private int sequence;
    private int starts;
    private bool resting;
    private bool disposed;
    private bool listed;

    /// <summary>Whether the last designer ended by itself, so the next edit or build starts another.</summary>
    private bool lapsed;

    /// <summary>The newest request sent, by its sequence: an older one ready after it never takes its place.</summary>
    private int lastSent;

    /// <summary>Whether an edit is being made, which holds back a redraw and the next edit until it is written, or others wait
    /// their turn after it.</summary>
    private bool editing;

    /// <summary>The trial layouts asked (<see cref="TrialAsync"/>), by their requests' sequences, answered with their boxes.</summary>
    private readonly Dictionary<int, TaskCompletionSource<FormDesignReply?>> trials = [];

    /// <summary>How the Toolbox makes a new one of each kind the model does not make itself, by the kind as the Toolbox names
    /// it, and how a collection's editor makes an item the model does not make itself (<see cref="ItemKey"/>), asked of the
    /// drawing once each is first added (none where its item made none); forgotten as the Toolbox lists its items again.</summary>
    private readonly Dictionary<string, ToolboxMaking?> templates = new(StringComparer.Ordinal);

    /// <summary>Why each Toolbox kind that could not be made was not.</summary>
    private readonly Dictionary<string, Words> unmade = new(StringComparer.Ordinal);

    /// <summary>What a localizable form's .resx keeps of each kind, by the kind as the form's code names it (its base's empty),
    /// asked of the drawing as each is first needed (none where it made none); forgotten as the Toolbox lists its items again.</summary>
    private readonly Dictionary<string, LocalizedKind?> localized = new(StringComparer.Ordinal);

    /// <summary>What the last drawing said of the designer code it drew: the statements it could not make, by their places, and
    /// the names the class takes from its base and its last build; none until one is drawn.</summary>
    private (string Text, IReadOnlySet<int> Undrawn, IReadOnlyList<string> Names)? told;

    /// <summary>What each request sent read, by its sequence, so an answer's notes are placed at their lines and the sizes of
    /// the components it lists, the inspected one's last, are their code's.</summary>
    private readonly Dictionary<int, (TextSnapshot Text, DesignerSource Source, IReadOnlyList<WrittenSizes> Sizes)> sent = [];

    /// <param name="texts">A file's text as the editor has it, else as on disk; null for one not there.</param>
    /// <param name="project">What the form's project says as the window holds it now, asked on the window's thread and read off it.</param>
    public FormDesign(FormFiles files, Func<string, TextSnapshot?> texts, Func<FormProject> project)
    {
        Files = files;
        this.texts = texts;
        this.project = project;
        drawing = new AnswerHold(Silent);
    }

    /// <summary>The component whose properties and events the designer lists with each frame (the root's empty); none for none.</summary>
    public string? Inspected => inspected;

    /// <summary>The components whose properties and events are listed together (<see cref="Shared"/>), the inspected one last;
    /// empty for none.</summary>
    public IReadOnlyList<string> InspectedTogether => inspected is null ? [] : [.. beside, inspected];

    /// <summary>The language a localizable form is designed in, as its Language property names it; none for its default.</summary>
    public string? Language { get; private set; }

    /// <summary>The form designed in a language from the next frame on (none: its default), its edits written to that
    /// language's .resx; one frame asked now.</summary>
    public void Speak(string? language)
    {
        UiThread.Check();
        if (language == Language)
        {
            return;
        }
        Language = language;
        designedIn = language is null ? null : FormLocalization.CultureOf(language);
        Changed?.Invoke(this, EventArgs.Empty);
        IdeErrors.Observe(UpdateAsync());
    }

    /// <summary>The culture the form is designed in, as its Language names one; none for its default, and for a language no
    /// culture is found of, which the drawing draws in the default one too.</summary>
    private string? designedIn;

    /// <summary>Why nothing is added to the form now: it is designed in another language than its default one, where Windows
    /// Forms adds no component either; null where it takes one.</summary>
    public Words? WhyNotAdded => designedIn is null ? null : Refusals.AddedInDefaultLanguage;

    /// <summary>The inspected component's properties as the designer last listed them; none before it has.</summary>
    public IReadOnlyList<DesignProperty> Properties { get; private set; } = [];

    /// <summary>The inspected component's events as the designer last listed them.</summary>
    public IReadOnlyList<DesignEvent> Events { get; private set; } = [];

    /// <summary>The properties the components inspected together have in common, each with the value all hold; the inspected
    /// one's own where it is alone.</summary>
    public IReadOnlyList<DesignProperty> Shared { get; private set; } = [];

    /// <summary>The events they have in common, each with the handler all have.</summary>
    public IReadOnlyList<DesignEvent> SharedEvents { get; private set; } = [];

    /// <summary>The components inspected as the designer last listed them; none before it has.</summary>
    private Inspection? listing;

    /// <summary>Lists a component's properties and events from the next frame on (none: none's), and what it shares with those
    /// chosen <paramref name="besides"/>, asking for one now.</summary>
    public void Inspect(string? field, params IReadOnlyList<string> besides)
    {
        UiThread.Check();
        if (field == inspected && besides.SequenceEqual(beside))
        {
            return;
        }
        (inspected, beside) = (field, [.. besides]);
        Take(null, null);
        Changed?.Invoke(this, EventArgs.Empty);
        IdeErrors.Observe(UpdateAsync());
    }

    /// <summary>Takes what is listed of the components inspected and what they share; none until it is.</summary>
    private void Take(Inspection? listed, DesignTogether? together)
    {
        listing = listed;
        (Properties, Events) = (listed?.Properties ?? [], listed?.Events ?? []);
        (Shared, SharedEvents) = listed is null || together is null ? (Properties, Events) : (SharedListing.Properties(together, listed), SharedListing.Events(together, listed));
    }

    /// <summary>The tab pages brought, by their fields, one to a tab control: each stays shown from frame to frame until another
    /// is brought, the form's code as it is.</summary>
    private readonly List<string> pages = [];

    /// <summary>Shows a tab page from the next frame on, as a click on its tab does, asking for one now.</summary>
    public void Bring(DesignedBox page)
    {
        UiThread.Check();
        Kept(page);
        IdeErrors.Observe(UpdateAsync());
    }

    private void Kept(DesignedBox page)
    {
        pages.RemoveAll(p => Of(p) is not { } kept || kept.Parent == page.Parent);
        pages.Add(page.Field);
    }

    public FormFiles Files { get; }

    /// <summary>The frame, its status, its error, its components or its notes changed; raised on the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>The last frame drawn, its size in the code's units its root's (<see cref="Components"/>): one pixel to each, or
    /// the window's where the system draws finer (<see cref="Scaling"/>).</summary>
    public Bitmap? Frame { get; private set; }

    /// <summary>How many pixels the window the design is shown in has to a unit: another draws the form anew.</summary>
    public double Scaling
    {
        get => scaling;
        set
        {
            if (value != scaling)
            {
                scaling = value;
                IdeErrors.Observe(UpdateAsync());
            }
        }
    }

    private double scaling = 1;

    /// <summary>Whether each component's look is asked for with its box (<see cref="DesignedBox.Look"/>), for whoever reads the
    /// design in place of seeing it.</summary>
    public bool Looks { get; init; }

    /// <summary>The culture properties' values are listed in and typed in; none for the person's own, whatever it is then.</summary>
    public CultureInfo? ValuesIn { get; init; }

    private CultureInfo Culture => ValuesIn ?? CultureInfo.CurrentCulture;

    /// <summary>Whether what stands here is the designer's answer to the last it was asked; not while one is on its way.</summary>
    public bool Answers { get; private set; }

    /// <summary>The designer code what stands here was drawn from, as it was sent; null before any.</summary>
    public TextSnapshot? Drawn { get; private set; }

    /// <summary>That code as it was read.</summary>
    public DesignerSource? Source { get; private set; }

    /// <summary>Each component of the last frame, parents before what they hold, those in the tray last.</summary>
    public IReadOnlyList<DesignedBox> Components { get; private set; } = [];

    /// <summary>The menus open for the component inspected, from the strip outward, each with its picture.</summary>
    public IReadOnlyList<(DesignMenu Menu, Bitmap Picture)> Menus { get; private set; } = [];

    /// <summary>Where the next item of the strip or menu inspected is typed, and where the inspected item's text is typed over.</summary>
    public DesignField? Next { get; private set; }

    public DesignField? Over { get; private set; }

    /// <summary>How much the form was scaled as it was drawn, which an edit made on the drawing is written back by.</summary>
    public FormScale Scale { get; private set; } = FormScale.None;

    private DesignedBox? Of(string? field) => field is null ? null : Components.FirstOrDefault(c => c.Field == field);

    /// <summary>Whether its designer, still running, has let what it was asked go unanswered for as long as <see cref="AnswerLimit"/>.</summary>
    public bool IsSilent { get; private set; }

    /// <summary>How long the designer may take over an answer until the design says that it is silent.</summary>
    public TimeSpan AnswerLimit
    {
        get => drawing.Limit;
        set => drawing.Limit = value;
    }

    private void Silent()
    {
        if (!disposed && !resting && host is not null)
        {
            IsSilent = true;
            Say(FormWords.DesignerSilent);
        }
    }

    /// <summary>What the design is doing, or why it shows nothing.</summary>
    public Words Status { get; private set; } = FormWords.Starting;

    /// <summary>What the windows beside a design say where it gives them nothing to list: that its designer starts, while it does; else
    /// that the design says why itself, which it does once, in its own place.</summary>
    public Words Instead => Status.Key is nameof(FormWords.Starting) or nameof(FormWords.StartingOn) or nameof(FormWords.StartingWithoutBuild)
        ? FormWords.Starting : FormWords.DesignSaysWhy;

    /// <summary>What the designer could not make of the code, each at its line ("line 12: …"); none where it made all of it.</summary>
    public IReadOnlyList<Words> Notes { get; private set; } = [];

    /// <summary>Whether a designer runs for the form, rather than the pane saying why none does.</summary>
    public bool Running => host is not null;

    /// <summary>The assembly of the build the designer draws from; null while none runs, or one runs without a build.</summary>
    public string? DrawnFrom => host?.Build?.Assembly;

    /// <summary>The form's InitializeComponent, fields and .resx files as the drawing's designer last wrote them with Windows
    /// Forms' own serializers, which the design's model is held to; none until asked (<see cref="AskWritten"/>) and answered.</summary>
    public (IReadOnlyList<string> Lines, IReadOnlyList<string> Fields, IReadOnlyList<DesignResourceFile> Resources)? WindowsFormsWrote { get; private set; }

    /// <summary>Whether the next frame is to come with the code Windows Forms writes of the form.</summary>
    private bool asksWritten;

    /// <summary>The next frame asked with the code Windows Forms' own serializers write of the form as drawn (<see cref="WindowsFormsWrote"/>).</summary>
    public void AskWritten()
    {
        UiThread.Check();
        asksWritten = true;
        WindowsFormsWrote = null;
        IdeErrors.Observe(UpdateAsync());
    }

    /// <summary>The Toolbox's items as the designer listed them from the project's build, none until it has, with the components
    /// the project's code declares that the build lacks (<see cref="ToolboxEntry.Unbuilt"/>).</summary>
    public IReadOnlyList<ToolboxEntry> Toolbox { get; private set; } = [];

    /// <summary>Why some of a library's types are not among them, for each library of which not all could be read.</summary>
    public IReadOnlyList<ToolboxLack> ToolboxLacks { get; private set; } = [];

    /// <summary>The items the designer listed, and how often what the project's code declares was asked beside them.</summary>
    private IReadOnlyList<ToolboxEntry> built = [];
    private int declaring;

    /// <summary>Reads again which components of the project's code its build lacks, as the build or the code changed, and lists
    /// them in the Toolbox under the project's own.</summary>
    public async Task FollowDeclaredAsync()
    {
        UiThread.Check();
        if (disposed || resting || built.Count == 0 || project().Declares is not { } declares)
        {
            return;
        }
        int asked = ++declaring;
        FormFiles files = Files;
        FormProject now = project();
        IReadOnlyList<ToolboxEntry> listing = built;
        IReadOnlyList<ToolboxEntry> unbuilt = await BackgroundWork.Run(() => Unbuilt(declares(files), listing, Runtime(now, files)));
        if (asked != declaring || disposed || Toolbox.Where(e => e.Unbuilt).Select(e => e.Type).SequenceEqual(unbuilt.Select(e => e.Type)))
        {
            return;
        }
        // Among the project's own, before what its libraries bring.
        int own = unbuilt.Count == 0 ? 0 : listing.TakeWhile(e => e.Group.English != unbuilt[0].Group.English).Count();
        Toolbox = unbuilt.Count == 0 ? listing : [.. listing.Take(own), .. listing.Skip(own).TakeWhile(e => e.Group.English == unbuilt[0].Group.English).Concat(unbuilt).OrderBy(e => e.Name, StringComparer.Ordinal),
            .. listing.Skip(own).SkipWhile(e => e.Group.English == unbuilt[0].Group.English)];
        ToolboxChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The components a project's code declares that none of the items listed makes, but the class designed.</summary>
    private static IReadOnlyList<ToolboxEntry> Unbuilt((string Assembly, IReadOnlyList<DeclaredClass> Classes)? declared, IReadOnlyList<ToolboxEntry> listed, string designed)
    {
        if (declared is not var (assembly, classes))
        {
            return [];
        }
        HashSet<string> made = [.. listed.Select(e => e.Type.Split(',')[0])];
        DesignerSaid group = DesignerSays.AssemblyComponents(assembly);
        return [.. DeclaredComponents.Offered(classes, listed.Select(e => e.Name).ToHashSet(StringComparer.Ordinal)).Where(c => c != designed && !made.Contains(c))
            .Select(c => new ToolboxEntry(c[(c.LastIndexOf('.') + 1)..], $"{c}, {assembly}", group) { Unbuilt = true })];
    }

    /// <summary>The Toolbox's items changed; raised on the UI thread.</summary>
    public event EventHandler? ToolboxChanged;

    /// <summary>Whether an edit is being made or waits its turn.</summary>
    public bool Editing => editing;

    /// <summary>Done once the edit under way has ended and every one waiting after it.</summary>
    public Task Edited { get; private set; } = Task.CompletedTask;

    /// <summary>The designer's start under way, else its last.</summary>
    private Task starting = Task.CompletedTask;

    /// <summary>The designer started on the project's newest build, once the folder is trusted; or says why not.</summary>
    public Task StartAsync() => starting = StartedAsync();

    private async Task StartedAsync()
    {
        UiThread.Check();
        int start = ++starts;
        lapsed = false;
        if (!WorkspaceTrust.Trusts(Files.Designer))
        {
            Say(Refusals.Untrusted);
            return;
        }
        FormFiles files = Files;
        FormProject now = project();
        (string? assembly, string? forms, IReadOnlyList<string> licences) = await BackgroundWork.Run(async () => (now.Built(files), await now.Forms(files), now.LicensedFrom?.Invoke(files) ?? []));
        if (disposed || resting || start != starts)
        {
            return;
        }
        FormDesignHost? started = await FormDesignHost.StartAsync(Path.GetFileName(files.Code), assembly, forms, licences, Say, Answered, Ended);
        if (disposed || resting || start != starts)
        {
            started?.Dispose();
            return;
        }
        host = started;
        startedOn = (assembly, forms);
        listed = false;
        // What an earlier designer could not make, this one may, on another build.
        told = null;
        lastSent = 0;
        IdeErrors.Observe(UpdateAsync());
        // An evaluation or a build that landed while it started may name another build.
        IdeErrors.Observe(FollowBuildAsync());
    }

    /// <summary>The designer started again where the project's newest build, as the window holds the project now, is not the
    /// one it was started on (<see cref="Outdated"/>): an evaluation landed naming a build where there was none, or a build
    /// made another; one that ended by itself started again.</summary>
    public async Task FollowBuildAsync()
    {
        UiThread.Check();
        if (lapsed && !resting && !disposed)
        {
            await StartAsync();
            return;
        }
        if (host is not { } running)
        {
            return;
        }
        FormFiles files = Files;
        FormProject now = project();
        (string? Assembly, string? Forms) started = startedOn;
        if (await BackgroundWork.Run(async () => Outdated(started.Assembly, running.Build, now.Built(files)) || await now.Forms(files) != started.Forms) && host == running)
        {
            await RestartAsync();
        }
    }

    /// <summary>The designer code as it stands, read off the window's thread and sent to the designer to draw.</summary>
    public async Task UpdateAsync()
    {
        UiThread.Check();
        if (lapsed && !disposed && !resting)
        {
            await StartAsync();
            return;
        }
        // An edit under way is answered first: a request sent meanwhile would take its place; the edit asks again as it ends.
        if (disposed || resting || host is null || editing)
        {
            return;
        }
        if (texts(Files.Designer) is not { } designer || texts(Files.Code) is not { } code)
        {
            Say(FormWords.CannotRead(Words.Verbatim(Path.GetFileName(Files.Designer)), Words.Verbatim(Path.GetFileName(Files.Code))));
            return;
        }
        // An edit begun while this was read is answered first, and asks again as it ends.
        if (await RequestAsync() is { } request && !editing)
        {
            Send(request);
        }
    }

    /// <summary>Sends a request, unless one read after it was sent already, which the designer's answer would wait behind;
    /// whether it was sent.</summary>
    private bool Send(FormDesignRequest request)
    {
        if (host is null || request.Sequence <= lastSent)
        {
            return false;
        }
        lastSent = request.Sequence;
        Answers = false;
        drawing.Hold();
        host.Send(request);
        return true;
    }

    /// <summary>A request of the designer code as it stands, read off the window's thread (a trial's of the code given); null,
    /// said in the pane, where the files no longer give the class its code.</summary>
    private async Task<FormDesignRequest?> RequestAsync(string? trial = null, string? making = null, IReadOnlyList<string>? localizing = null,
        IReadOnlyList<string>? describing = null, DesignItem? itemMaking = null, bool readingResources = false, bool fontFirst = false, string? called = null)
    {
        if (texts(Files.Designer) is not { } designer || texts(Files.Code) is not { } code)
        {
            Say(FormWords.CannotRead(Words.Verbatim(Path.GetFileName(Files.Designer)), Words.Verbatim(Path.GetFileName(Files.Code))));
            return null;
        }
        int asked = ++sequence;
        FormFiles files = Files;
        string? resources = texts(files.Resources)?.ToString();
        Dictionary<string, string> cultures = [];
        foreach (string culture in files.Cultures())
        {
            if (texts(files.ResourcesOf(culture))?.ToString() is { } text)
            {
                cultures[culture] = text;
            }
        }
        string? language = Language;
        // Asked until an answer gives it: a request may be passed over for a later one.
        bool toolbox = !listed && trial is null;
        bool written = asksWritten && trial is null;
        IReadOnlyList<string> inspect = trial is null ? InspectedTogether : describing ?? [];
        IReadOnlyList<string> brought = [.. pages];
        bool looks = Looks && trial is null;
        FormProject now = project();
        FormDesignRequest? request = await BackgroundWork.Run(() =>
        {
            IReadOnlyList<string> global = now.Usings(files);
            bool annotated = now.Nullable(files);
            if (files.Declared.Read(trial ?? designer.ToString()) is not { } source)
            {
                return null;
            }
            (string Base, IReadOnlyList<string> Usings)? based = files.Language.BaseOf(code.ToString(), files.Class) ?? files.Language.BaseOf(designer.ToString(), files.Class);
            if (trial is null)
            {
                IReadOnlyList<WrittenSizes> sizes = SizesOf(source, inspect);
                lock (sent)
                {
                    sent[asked] = (designer, source, sizes);
                }
            }
            IReadOnlyList<string> usings = [.. source.Usings, .. based?.Usings ?? [], .. global.Count > 0 ? global : UsingsWithout(files)];
            IReadOnlyList<DesignerStatement> statements = [.. InOrder(source.Statements, fontFirst).Select(at => source.Statements[at]),
                .. source.Known(files.Language.Handled(code.ToString(), files.Class)).Select(Hooking)];
            return new FormDesignRequest
            {
                Sequence = asked,
                Class = Runtime(now, files),
                Base = based?.Base,
                Usings = usings,
                Fields = source.Fields,
                Statements = statements,
                Qualified = source.Layout.Qualified,
                Toolbox = toolbox,
                Inspect = inspect is [.., var last] ? last : null,
                Beside = [.. inspect.SkipLast(1)],
                Pages = brought,
                TypeHere = trial is null && WhyNotAdded is null ? FormWords.TypeHere.Shown : null,
                Nullable = annotated,
                ResourcesPath = files.Resources,
                Resources = resources,
                Cultures = cultures,
                Language = language,
                Spoken = CultureInfo.CurrentUICulture.Name,
                ValuesIn = ValuesIn?.Name,
                Called = called,
                PixelsPerUnit = (float)scaling,
                Written = written,
                Trial = trial is not null,
                Making = making,
                Localizing = localizing,
                MakingItem = itemMaking,
                ReadingResources = readingResources,
                Looks = looks,
            };
        });
        if (request is null)
        {
            Say(FormWords.NoInitialize(Words.Verbatim(Path.GetFileName(Files.Designer)), Words.Verbatim(Files.Class)));
        }
        return request;
    }

    /// <summary>An event a method says it handles as the drawing hears it, a hook past the designer file's statements.</summary>
    private static DesignerStatement Hooking(FormHandled handled)
    {
        int dot = handled.Component.IndexOf('.');
        return new DesignerStatement(DesignerAct.Hook, dot < 0 ? handled.Component : handled.Component[..dot], dot < 0 ? handled.Event : $"{handled.Component[(dot + 1)..]}.{handled.Event}", 0)
        {
            Value = new DesignerValue(DesignerValueKinds.Name) { Name = handled.Method },
        };
    }

    /// <summary>The form's class as its assembly names it: in Visual Basic within its project's root namespace.</summary>
    private static string Runtime(FormProject project, FormFiles files) => project.Root?.Invoke(files) is { Length: > 0 } root ? $"{root}.{files.Class}" : files.Class;

    /// <summary>The namespaces a form's code reads names in where its project was not read or built yet: the SDK's implicit usings, or the
    /// imports of a new Visual Basic project.</summary>
    private static IReadOnlyList<string> UsingsWithout(FormFiles files) => files.Language == DesignerLanguage.VisualBasic ? SdkUsings.BasicForms : ImplicitUsings;

    /// <summary>The places and sizes the code gives each of some components.</summary>
    private static IReadOnlyList<WrittenSizes> SizesOf(DesignerSource source, IReadOnlyList<string> components)
    {
        FormModel model = source.Model();
        return [.. components.Select(c => new WrittenSizes(model, c))];
    }

    /// <summary>The components an answer lists (<paramref name="sizes"/>, the inspected one's last), their places and sizes as
    /// their code gives them.</summary>
    private static Inspection? Listed(FormDesignReply answer, IReadOnlyList<WrittenSizes> sizes, IReadOnlyList<DesignedBox> boxes, FormScale scale, FormFiles files, CultureInfo culture)
    {
        if (sizes is not [.., { Component: var inspected }] || answer.Properties is not { } properties)
        {
            return null;
        }
        return new Inspection(inspected, Sized(inspected, properties), answer.Events ?? [])
        {
            EventOrder = answer.EventOrder,
            Beside = answer.Together is { } together ? [.. SharedListing.Beside(together, properties).Select(b => b with { Properties = Sized(b.Field, b.Properties) })] : [],
        };

        IReadOnlyList<DesignProperty> Sized(string component, IReadOnlyList<DesignProperty> listed) =>
            Said(sizes.FirstOrDefault(s => s.Component == component)?.Listed(listed, boxes.FirstOrDefault(c => c.Field == component), scale, culture) ?? listed);

        IReadOnlyList<DesignProperty> Said(IReadOnlyList<DesignProperty> listed) => files.Language == DesignerLanguage.VisualBasic ? BasicFormCode.Listed(listed) : listed;
    }

    /// <summary>An edit asked while another is made, until its turn: what it asks, and the edit before it that failed, for none
    /// to be made after; null as its turn comes.</summary>
    private sealed class WaitingEdit(DesignEdit edit)
    {
        public DesignEdit Edit { get; set; } = edit;

        public TaskCompletionSource<DesignEdited?> Turn { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly Queue<WaitingEdit> waiting = new();

    /// <summary>What the edits under way end with, the last of those waiting too.</summary>
    private TaskCompletionSource ending = new();

    /// <summary>An edit made on the design's model (<see cref="FormEdits"/>) and written into the designer file as one command
    /// of global Undo, named <paramref name="name"/>, through <paramref name="write"/> (null once written, else why not); what to
    /// choose after it, or why it was not made. One asked while another is made waits its turn, worked out from the form as
    /// that one left it; where one fails, those waiting go with it. One asked as the designer starts is made once it stands.</summary>
    public async Task<DesignEdited> EditAsync(DesignEdit edit, Words name, Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> write)
    {
        UiThread.Check();
        bool waited = editing;
        if (waited)
        {
            WaitingEdit next = new(edit);
            waiting.Enqueue(next);
            if (await next.Turn.Task is { } failed)
            {
                return failed with { MayPass = true, Passed = true };
            }
            edit = next.Edit;
        }
        else
        {
            if (WhyNotNow(edit, standing: !starting.IsCompleted) is { } why)
            {
                return why;
            }
            // Held from before the code is read, so no redraw or other edit is sent meanwhile.
            editing = true;
            ending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Edited = ending.Task;
        }
        DesignEdited? done = null;
        try
        {
            return done = await MadeOfAsync(edit, name, write, waited);
        }
        finally
        {
            EndEdit(done);
        }
    }

    /// <summary>Puts what a key held down asks again into its step still waiting, so the form stops as the key is let go; false
    /// where none waits.</summary>
    public bool Joins(DesignEdit again)
    {
        if (!again.Held || waiting.LastOrDefault() is not { } last || FormArranging.Joined(last.Edit, again) is not { } joined)
        {
            return false;
        }
        last.Edit = joined;
        return true;
    }

    /// <summary>Why no edit is made now: the designer not running, unless it is <paramref name="standing"/> up, or nothing
    /// added in the language designed in.</summary>
    private DesignEdited? WhyNotNow(DesignEdit edit, bool standing = false) =>
        disposed || resting || host is null && !standing ? new DesignEdited(Status, null) { MayPass = true }
        : WhyNotAdded is { } unadded && edit.Kind is DesignEditKinds.Add or DesignEditKinds.Paste or DesignEditKinds.AddItem ? new DesignEdited(unadded, null)
        : null;

    /// <summary>The next edit waiting has its turn, the form still held for it; none does after one that failed
    /// (<paramref name="done"/>, null where it threw), nor once the last is made.</summary>
    private void EndEdit(DesignEdited? done)
    {
        if (done is { Refused: null } && waiting.TryDequeue(out WaitingEdit? next))
        {
            next.Turn.SetResult(null);
            return;
        }
        editing = false;
        while (waiting.TryDequeue(out WaitingEdit? dropped))
        {
            dropped.Turn.SetResult(done ?? new DesignEdited(Refusals.DesignChangeUnwritten, null));
        }
        ending.SetResult();
        // Whatever it came to: what was chosen while it was made waits for a drawing too.
        IdeErrors.Observe(UpdateAsync());
    }

    private async Task<DesignEdited> MadeOfAsync(DesignEdit edit, Words name, Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> write, bool waited)
    {
        hindered = null;
        DesignEdited? modelled;
        DesignEdit standing = edit;
        int on;
        do
        {
            await starting.Ended();
            if (WhyNotNow(edit) is { } why)
            {
                return why;
            }
            on = starts;
            if (waited)
            {
                await DrawAsync();
                if (edit.Kind == DesignEditKinds.Delete && edit.Components.All(c => Of(c) is null))
                {
                    // Asked twice of what the first took: the same press again, never one of its holder.
                    return new DesignEdited(null, null) { Passed = true };
                }
            }
            if (FormArranging.Standing(edit, Components) is not { } stands)
            {
                return new DesignEdited(Refusals.DesignChangesNothing, null);
            }
            modelled = await ModelEditAsync(standing = stands, name, write);
        }
        while (modelled is null && starts != on);
        return modelled ?? new DesignEdited(standing switch
        {
            _ when hindered?.Refused is { } said => said,
            { Kind: DesignEditKinds.Paste } => standing.Text is { } copied && DesignerCode.Designed(copied).Contains(FormEdits.Copies) ? Refusals.NotCopiedOrPasted : Refusals.NothingCopied,
            { Kind: DesignEditKinds.Add, Type: { } kind } when unmade.TryGetValue(kind, out Words? why) => why,
            _ => Unmade(standing, listing),
        }, null) { Place = hindered?.Place };
    }

    /// <summary>The form drawn as its code stands while an edit holds it, for that edit to be worked out from.</summary>
    private async Task DrawAsync()
    {
        if (await RequestAsync() is not { } request || !Send(request))
        {
            return;
        }
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        awaited = (request.Sequence, answered);
        await answered.Task;
    }

    /// <summary>The drawing an edit waits for, by its request's sequence.</summary>
    private (int Sequence, TaskCompletionSource Answered)? awaited;

    /// <summary>Why the model makes none of an edit of one component, by what is listed of it.</summary>
    private static Words Unmade(DesignEdit edit, Inspection? listed) => edit switch
    {
        { Kind: DesignEditKinds.Set or DesignEditKinds.Reset, Components: [var lacking], Member: not Localizing and { } absent } when listed?.Of(lacking) is { Properties: { Count: > 0 } own } && own.All(p => p.Name != absent.Split('.')[0])
            => Refusals.HasNoProperty(Words.Verbatim(lacking), Words.Verbatim(absent)),
        { Kind: DesignEditKinds.Set, Member: not Localizing and { } property, Text: { } typed } => Refusals.NoValueFor(Words.Verbatim(typed), Words.Verbatim(property)),
        _ => Refusals.DesignChangeUnwritten,
    };

    /// <summary>The form a designer code would make, laid out and drawn nowhere: its boxes, how a Toolbox kind (<paramref name="making"/>) or an
    /// item (<paramref name="itemMaking"/>) is made, what the .resx keeps of the kinds <paramref name="localizing"/>, the properties of
    /// <paramref name="describing"/> (what they share listed as the last one's), and which .resx files can't be read whole; null where none is laid out. With <paramref name="fontFirst"/>
    /// the form has its font before its controls, which scale with it as a standing form's do; its code gives it after them,
    /// which scales nothing.</summary>
    private async Task<FormDesignReply?> TrialAsync(string designer, string? making = null, IReadOnlyList<string>? localizing = null, IReadOnlyList<string>? describing = null,
        DesignItem? itemMaking = null, bool readingResources = false, bool fontFirst = false, string? called = null)
    {
        if (host is null || await RequestAsync(designer, making, localizing, describing, itemMaking, readingResources, fontFirst, called) is not { } request || host is null)
        {
            return null;
        }
        TaskCompletionSource<FormDesignReply?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        trials[request.Sequence] = answer;
        lastSent = Math.Max(lastSent, request.Sequence);
        drawing.Hold();
        host.Send(request);
        return await answer.Task;
    }

    /// <summary>Controls and what they hold as their designer code (<see cref="FormEdits.Copied"/>), read off the window's
    /// thread from the designer code as it stands; null where the model copies none of it.</summary>
    public async Task<string?> CopiedAsync(params IReadOnlyList<string> components)
    {
        UiThread.Check();
        if (texts(Files.Designer)?.ToString() is not { } designer)
        {
            return null;
        }
        DesignerClass cls = Files.Declared;
        return await BackgroundWork.Run(() => cls.Read(designer) is { } source
            ? FormEdits.Copied(source.Model(), components)
            : null);
    }

    /// <summary>Why the last edit the model made none of was not, and where in which file, once something more than that is known.</summary>
    private DesignEdited? hindered;

    private static (string File, int Line)? PlaceOf(string found, FormFiles files, ModelEdit made) =>
        made.KeptAt is int at ? PlaceIn(found, files, made.Source.Model(), at) : null;

    /// <summary>Why a form with a component whose kind the drawing could not say what a .resx keeps of isn't edited localized.</summary>
    private DesignEdited? Unkept(IReadOnlyList<string> kinds) => kinds.Append(string.Empty).FirstOrDefault(k => localized.GetValueOrDefault(k) is null) is { Length: > 0 } unknown
        ? new DesignEdited(Refusals.KindNotLocalized(Words.Verbatim(unknown.Split('.')[^1])), null) : null;

    /// <summary>What of the form's code kept the model from making an edit of it, with its line; null where the code is not why.</summary>
    private static DesignEdited? Hindered(string text, FormFiles files, DesignEdit edit, string found)
    {
        if (edit.Kind is not (DesignEditKinds.Move or DesignEditKinds.Resize or DesignEditKinds.Arrange or DesignEditKinds.Front or DesignEditKinds.Back or DesignEditKinds.Add)
            || files.Declared.Read(text) is not { } source)
        {
            return null;
        }
        FormModel model = source.Model();
        return FormEdits.Hindering(model, edit.Kind == DesignEditKinds.Add ? [] : edit.Components, edit.Kind == DesignEditKinds.Resize ? null : edit.Parent,
            places: edit.Kind is DesignEditKinds.Move or DesignEditKinds.Resize or DesignEditKinds.Arrange) is { } keeping
            ? new DesignEdited(Said(files.Declared, keeping), null) { Place = PlaceIn(found, files, model, keeping.At) } : null;
    }

    /// <summary>Where a statement of a form's code stands in its designer file as found, which may hold it at another place than
    /// the text it was read from; its InitializeComponent for none.</summary>
    private static (string File, int Line)? PlaceIn(string found, FormFiles files, FormModel model, int? statement)
    {
        if (files.Declared.Read(found) is not { } source)
        {
            return null;
        }
        string? written = statement is int at ? model.Code.Statement(model.Statements[at]) : null;
        FormModel holding = source.Model();
        int offset = written is null ? source.Method : statement is int same && same < source.Statements.Count && holding.Code.Statement(source.Statements[same]) == written ? source.Statements[same].At
            : source.Statements.FirstOrDefault(s => holding.Code.Statement(s) == written)?.At ?? source.Method;
        return (files.Designer, TextSnapshot.From(found).GetPosition(offset).Line);
    }

    /// <summary>An edit the design's model makes as the classic designer would (<see cref="FormEdits"/>), read and made off the
    /// window's thread and written into the designer file where it still stands as read, a handler it hooks declared in the
    /// form's code where that declares none, all one command of Undo; null where the model makes none of it.</summary>
    private async Task<DesignEdited?> ModelEditAsync(DesignEdit edit, Words name, Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> write)
    {
        if (texts(Files.Designer) is not { } designer)
        {
            return null;
        }
        FormFiles files = Files;
        string found = designer.ToString();
        FormProject held = project();
        IReadOnlyList<float>? dimensions = Components.FirstOrDefault(c => c.Field.Length == 0)?.Scaling?.Dimensions;
        string was = await BackgroundWork.Run(() => Prepared(found, files.Declared, edit, dimensions, UsingsOf(held, files, found)));
        if (was != found)
        {
            // Made on the code as the designer first sets it up, and written with that as one change of the code found.
            Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> writes = write;
            write = (title, made) => writes(title, [.. made.Select(c => c is { Edits: { } edits } && PathNames.Same(c.Path, files.Designer)
                ? c with { Edits = text => text == found ? [TextEdit.Between(found, TextEdit.Applied(was, edits(was)))] : [] } : c)]);
        }
        if (edit.Kind is DesignEditKinds.Add or DesignEditKinds.Paste && held.Licences is { } licences && await BackgroundWork.Run(() => licences(files)) is { } list)
        {
            IReadOnlyList<string> brought = edit is { Kind: DesignEditKinds.Add, Type: { } added } ? [added] : await BackgroundWork.Run(() => KindsIn(edit.Text));
            // A pasted kind is asked of the drawing as one added is, which here alone says who licenses it.
            foreach (string kind in edit.Kind == DesignEditKinds.Paste ? brought.Where(k => !templates.ContainsKey(k)) : [])
            {
                if (await TrialAsync(was, kind) is { } asked)
                {
                    templates[kind] = asked.Making;
                }
            }
            // With the controls, so one Undo takes all back; what an added one is licensed by is known once its making is.
            Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> writes = write;
            write = (title, made) => writes(title, [.. made, .. Licensed(list, [.. brought.Select(k => templates.GetValueOrDefault(k)?.Licensed).OfType<string>()], Newline(was))]);
        }
        Parts = edit.Kind is DesignEditKinds.Hook or DesignEditKinds.Unhook || (edit.Kind == DesignEditKinds.Delete && files.Language.HandlesInCode) ? await PartsAsync(files) : new FormParts(files, []);
        string? resx = texts(files.Resources)?.ToString();
        // A localizable form is edited as the plain form it stands for in its language, then written back localized.
        if (FormLocalization.IsLocalizable(resx) || edit is { Kind: DesignEditKinds.Set, Components: [""], Member: Localizing })
        {
            return await LocalizedEditAsync(edit, name, write, was, resx);
        }
        if (await MadeAsync(edit, was) is not { } made)
        {
            hindered ??= await BackgroundWork.Run(() => Hindered(was, files, edit, found));
            return null;
        }
        if (made.Refused is { } kept)
        {
            return new DesignEdited(kept, null) { Place = await BackgroundWork.Run(() => PlaceOf(found, files, made)) };
        }
        if (await MisreadAsync(was, made.Resources) is { } misread)
        {
            return new DesignEdited(misread, null);
        }
        List<XamlFileChange> changes = [];
        if (made.Changes.Count > 0 || made.Whole is not null)
        {
            changes.Add(new XamlFileChange(files.Designer, now => now == was ? EditsOf(now, files.Declared, made) : []));
        }
        changes.AddRange(Declared(made));
        changes.AddRange(Resourced(files, made.Resources, Newline(was)));
        return await WrittenAsync(made, changes, name, write);
    }

    /// <summary>A form's designer code with what the designer writes at its first change, where it lacks it (<see cref="FormEdits.Prepared"/>).</summary>
    private static string Prepared(string text, DesignerClass cls, DesignEdit edit, IReadOnlyList<float>? dimensions, IReadOnlyCollection<string> usings) =>
        cls.Read(text) is { } source && FormEdits.Prepared(source.Model(), cls.Name, dimensions,
            holds: edit.Kind is DesignEditKinds.Add or DesignEditKinds.Paste or DesignEditKinds.AddItem || edit is { Kind: DesignEditKinds.Move, Parent: not null },
            FormKinds.Spelling(source.Layout.Qualified, usings)) is { Count: > 0 } changes ? TextEdit.Applied(text, DesignerWriter.Edits(text, source, changes)) : text;

    /// <summary>Why an edit puts nothing into the form's .resx files: one it writes in cannot be read whole, so a value beside
    /// what it holds could lose it; null where each can be, as Windows Forms reads them.</summary>
    private async Task<Words?> MisreadAsync(string designer, IReadOnlyList<DesignResourceChange> resources)
    {
        List<string> written = [.. resources.Where(r => r.Xml is not null).Select(r => r.Culture).Distinct().Where(c => texts(Files.ResourcesOf(c)) is not null)];
        return written.Count > 0 && await TrialAsync(designer, readingResources: true) is { Misread: { } misread } && written.FirstOrDefault(misread.Contains) is { } culture
            ? Refusals.FormFileKept(Words.Verbatim(Path.GetFileName(Files.ResourcesOf(culture)))) : null;
    }

    /// <summary>An edit's changes as edits of the designer file's text it read, a component the text then names before it makes
    /// it made first (<see cref="FormEdits.MadeFirst"/>).</summary>
    private static IReadOnlyList<TextEdit> EditsOf(string was, DesignerClass cls, ModelEdit made)
    {
        if (made.Whole is { } whole)
        {
            return whole == was ? [] : [TextEdit.Between(was, whole)];
        }
        IReadOnlyList<TextEdit> edits = DesignerWriter.Edits(was, made.Source, made.Changes);
        string now = TextEdit.Applied(was, edits);
        return cls.Read(now) is { } read && FormEdits.MadeFirst(read.Model()) is { Count: > 0 } first
            ? [TextEdit.Between(was, TextEdit.Applied(now, DesignerWriter.Edits(now, read, first)))] : edits;
    }

    /// <summary>What an edit of the model came to once its changes are known: written as one command of Undo, else nothing to
    /// write but a handler hooked already, else nothing changed.</summary>
    private static async Task<DesignEdited> WrittenAsync(ModelEdit made, IReadOnlyList<XamlFileChange> changes, Words name, Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> write)
    {
        if (changes.Count == 0)
        {
            return made.Handler is { } hooked ? new DesignEdited(null, made.Chosen, hooked.Method) : new DesignEdited(Refusals.DesignChangesNothing, null);
        }
        Words? unwritten = await write(name, changes);
        return new DesignEdited(unwritten, made.Chosen, made.Handler?.Method) { Noted = made.Noted, Together = made.Together, MayPass = unwritten is not null };
    }

    /// <summary>The other files that declare what the form has, as they stood when a handler was last asked for.</summary>
    public FormParts Parts { get => field ?? new FormParts(Files, []); private set; }

    private async Task<FormParts> PartsAsync(FormFiles files)
    {
        IReadOnlyList<(string File, string Class)> named = project().Parts is { } asked ? await BackgroundWork.Run(() => asked(files)) : [];
        return new FormParts(files, [.. named.Where(p => !PathNames.Same(p.File, files.Code)).Select(p => (p.File, p.Class, Text: texts(p.File)?.ToString()))
            .Where(p => p.Text is not null).Select(p => new FormPart(p.File, p.Class, p.Text!))]);
    }

    /// <summary>A handler an edit hooked that the form's code does not declare yet, declared at the end of its class there, and in Visual
    /// Basic what its methods now say they handle.</summary>
    private IEnumerable<XamlFileChange> Declared(ModelEdit made)
    {
        FormFiles files = Files;
        if (made.Handles.Count + made.Drops.Count > 0)
        {
            string path = PathNames.Same(files.Code, files.Designer) ? files.Designer : files.Code;
            List<FormHandled> here = [.. made.Handles];
            foreach (FormPart part in Parts.Own.Where(p => !PathNames.Same(p.Path, path)))
            {
                // A method of another part of the class says itself what it handles, there.
                List<FormHandled> there = [.. here.Where(h => Parts.Declares(part, h.Method))];
                here.RemoveAll(there.Contains);
                if (files.Language.Handle(part.Text, files.Class, made.Drops, there, null).Count > 0)
                {
                    yield return new XamlFileChange(part.Path, now => files.Language.Handle(now, files.Class, made.Drops, there, null));
                }
            }
            string? declared = here.Count > 0 ? made.Handler?.Declaration : null;
            if (texts(path)?.ToString() is { } handling && files.Language.Handle(handling, files.Class, made.Drops, here, declared).Count > 0)
            {
                yield return new XamlFileChange(path, now => files.Language.Handle(now, files.Class, made.Drops, here, declared));
            }
            yield break;
        }
        if (made.Handler is (string method, string declaration) && !PathNames.Same(files.Code, files.Designer) && texts(files.Code)?.ToString() is { } code
            && !files.Declared.Has(code, method) && Parts.Declaring(method) is null)
        {
            DesignerClass cls = files.Declared;
            yield return new XamlFileChange(files.Code, now => !cls.Has(now, method) && DesignerWriter.Handler(now, cls.FullName, declaration, cls.Language) is { } declared ? [declared] : []);
        }
    }

    /// <summary>Components' properties and events listed by a trial of the designer code, as the design lists those inspected;
    /// null where none was laid out.</summary>
    private async Task<Inspection?> DescribedAsync(string was, IReadOnlyList<string> fields)
    {
        DesignerClass cls = Files.Declared;
        if (await TrialAsync(was, describing: fields) is not { Properties: not null } described)
        {
            return null;
        }
        return Listed(described, await BackgroundWork.Run(() => cls.Read(was) is { } source ? SizesOf(source, fields) : []), described.Components ?? [], FormScale.Of(described.Scale), Files, Culture);
    }

    /// <summary>An edit the model makes of a plain form's designer code (<paramref name="was"/>), off the window's thread, what
    /// Windows Forms lays out laid out by a trial of the drawing and the edit made again at the bounds measured; null where the
    /// model makes none of it.</summary>
    private async Task<ModelEdit?> MadeAsync(DesignEdit edit, string was)
    {
        if (edit is { Components: [_, _, ..], Kind: DesignEditKinds.Front or DesignEditKinds.Back } or { Components: [_, _, ..], Kind: DesignEditKinds.Move, Parent: not null }
            or { Components: [_, _, ..], Member: GeneratesMember })
        {
            return await MadeInTurnAsync(edit, was);
        }
        FormFiles files = Files;
        IReadOnlyList<DesignedBox> drawn = Components;
        FormScale scale = Scale;
        Inspection? listed = listing;
        string? code = PathNames.Same(files.Code, files.Designer) ? null : texts(files.Code)?.ToString();
        FormProject now = project();
        FormParts parts = Parts;
        IReadOnlyCollection<string> usings = await BackgroundWork.Run(() => UsingsOf(now, files, was));
        // A double click's component may have no events listed: the code answers a hook it has, a trial lists the events.
        if (edit is { Kind: DesignEditKinds.Hook, Components: [var hooked], Member: { } raised }
            && (listed is not { } shown || shown.Field != hooked || shown.Events.All(e => e.Name != raised)))
        {
            if (await BackgroundWork.Run(() => HookedAlready(was, code, files.Declared, hooked, raised, edit.Text, parts)) is { } answered)
            {
                return answered;
            }
            listed = await DescribedAsync(was, [hooked]) ?? listed;
        }
        // A value typed for one component and left for another is that one's still, which is no longer the one listed.
        if (edit is { Kind: DesignEditKinds.Set or DesignEditKinds.Reset, Components: [var given] } && (listed is not { Properties.Count: > 0 } standing || standing.Field != given)
            || Values(edit) && edit.Components.Any(c => listed?.Of(c) is not { Properties.Count: > 0 }))
        {
            listed = await DescribedAsync(was, edit.Components) ?? listed;
        }
        // A kind or an item the model knows only as Windows Forms makes one is asked of the drawing as it is first added.
        if (edit is { Kind: DesignEditKinds.Add, Type: { } typed } && FormKinds.Named(typed) is null && !templates.ContainsKey(typed) && await TrialAsync(was, typed) is { } asked)
        {
            templates[typed] = asked.Making;
            if (asked.Unmade is { } why)
            {
                unmade[typed] = why.Said;
            }
        }
        if (edit is { Kind: DesignEditKinds.AddItem, Type: { } item, Components: [var owner], Member: { } collection } && !FormEdits.MakesItem(item.Split(',')[0].Trim())
            && ItemKey(owner, collection, item) is var key && !templates.ContainsKey(key) && await TrialAsync(was, making: null, itemMaking: new DesignItem(owner, collection, item)) is { } itemAsked)
        {
            templates[key] = itemAsked.Making;
        }
        Dictionary<string, ToolboxMaking?> toolbox = new(templates, StringComparer.Ordinal);
        // Code typed since the last drawing is read by one of its own; a localizable form's is the plain form's, every line of it a designer's.
        IReadOnlySet<int> undrawn = new HashSet<int>();
        if (told is { } last && last.Text == was)
        {
            undrawn = last.Undrawn;
        }
        else if (!FormLocalization.IsLocalizable(texts(files.Resources)?.ToString()) && await TrialAsync(was) is { } trialled)
        {
            (undrawn, drawn, scale) = (Undrawn(trialled), trialled.Components ?? drawn, FormScale.Of(trialled.Scale));
        }
        // What the class's base and its last build call so is the drawing's to know.
        IReadOnlyList<string> used = edit.Called is { } called && await TrialAsync(was, called: called) is { Names: { } uses } ? uses : told?.Names ?? [];
        IReadOnlyList<string> reserved = [.. used, .. await BackgroundWork.Run(() => files.Language.NamesOf(code ?? was, files.Class))];
        CodeRead reading = new(undrawn, reserved) { Handled = await BackgroundWork.Run<IReadOnlyList<FormHandled>>(() => [.. files.Language.Handled(code ?? was, files.Class), .. parts.Handled]), Called = edit.Called };
        if (await BackgroundWork.Run(() => Modelled(was, files.Declared, edit, drawn, listed, Culture, usings, toolbox, null, scale, reading)) is not { } made)
        {
            return null;
        }
        // What sets a value or puts something somewhere runs code that may refuse it: tried first, so nothing the form fails with is written.
        bool brings = edit.Kind is DesignEditKinds.Add or DesignEditKinds.Paste or DesignEditKinds.AddItem or DesignEditKinds.Set or DesignEditKinds.Items or DesignEditKinds.Picture
            || edit is { Kind: DesignEditKinds.Move, Parent: not null };
        bool measures = made.Measures.Count > 0 || made.LaysOut;
        if (made.Refused is not null || !measures && (!brings || made.Changes.Count == 0 && made.Whole is null))
        {
            return made;
        }
        // What Windows Forms lays out is laid out by the drawing as the edit would make it, and made again at the bounds measured.
        string trial = TextEdit.Applied(was, EditsOf(was, files.Declared, made));
        bool refonted = edit is { Kind: DesignEditKinds.Set, Components: [""], Member: { } changed } && changed.Split('.')[0] == "Font";
        FormDesignReply? tried = await TrialAsync(trial, fontFirst: refonted);
        if (tried is not null && await BackgroundWork.Run(() => Failing(was, trial, files.Declared, tried, drawn, fontFirst: refonted)) is var (thrown, by))
        {
            hindered = new DesignEdited(Values(edit) && edit.Components.Contains(by) ? Refusals.KeptByOne(control: Words.Verbatim(by), why: thrown) : Refusals.ChangeFailed(thrown), null);
            return null;
        }
        if (!measures)
        {
            return made;
        }
        if (tried is not { Components: { } laid })
        {
            hindered = new DesignEdited(Refusals.NotLaidOut, null);
            return null;
        }
        IReadOnlyDictionary<string, DesignBounds> measured = Bounds(laid);
        return made.Measures.Any(m => !measured.ContainsKey(m)) ? null
            : await BackgroundWork.Run(() => Modelled(was, files.Declared, edit, drawn, listed, Culture, usings, toolbox, laid, scale, reading));
    }

    /// <summary>Whether an edit gives several components one value or handler, or takes it off them.</summary>
    private static bool Values(DesignEdit edit) => edit is { Components: [_, _, ..], Kind: DesignEditKinds.Set or DesignEditKinds.Reset or DesignEditKinds.Picture or DesignEditKinds.Hook or DesignEditKinds.Unhook };

    /// <summary>The design's own property that makes a component a field of the class, or a local, which the lines naming others name too.</summary>
    private const string GeneratesMember = "GenerateMember";

    /// <summary>An edit of several controls the model makes one at a time (brought to the front, put into another container), each
    /// made on the code the one before it leaves, written as one; null where one of them isn't made.</summary>
    private async Task<ModelEdit?> MadeInTurnAsync(DesignEdit edit, string was)
    {
        string text = was;
        List<DesignResourceChange> resources = [];
        ModelEdit? last = null;
        foreach (string component in edit.Kind is not (DesignEditKinds.Front or DesignEditKinds.Back) ? edit.Components : FormArranging.Restacked(Components, edit.Components, edit.Kind == DesignEditKinds.Front))
        {
            last = await MadeAsync(edit with { Components = [component] }, text);
            if (last is not { Refused: null })
            {
                return last;
            }
            text = TextEdit.Applied(text, EditsOf(text, Files.Declared, last));
            resources.AddRange(last.Resources);
        }
        return last! with { Changes = [], Whole = text == was ? null : text, Resources = resources, Chosen = edit.Components[^1], Together = edit.Components };
    }

    /// <summary>The order statements are sent to the designer in, by their places in the code: that giving the form its font before all others where asked.</summary>
    private static IEnumerable<int> InOrder(IReadOnlyList<DesignerStatement> statements, bool fontFirst) =>
        Enumerable.Range(0, statements.Count).OrderBy(at => fontFirst && statements[at] is { Act: DesignerAct.Assign, Target: "", Member: "Font" } ? 0 : 1);

    /// <summary>What a change made the form fail with as the designer tried it: a line it brought that threw, or a control there
    /// before that its own code stopped then, with the component it is of. Null where all it brought ran, or could not be run for another reason (a type not
    /// built yet, code the designer doesn't read), which the form's app may well run.</summary>
    private static (Words Why, string Of)? Failing(string was, string trial, DesignerClass cls, FormDesignReply tried, IReadOnlyList<DesignedBox> drawn, bool fontFirst)
    {
        if (cls.Read(was) is not { } before || cls.Read(trial) is not { } after)
        {
            return null;
        }
        FormModel model = after.Model();
        FormCode code = model.Code;
        // Words with no key are Windows Forms' own or the control's, which threw them, and a call nothing takes doesn't build; a line reading the .resx was tried without what the edit puts there.
        int[] sent = [.. InOrder(after.Statements, fontFirst)];
        List<(DesignNote Note, int At)> threw = [.. (tried.Notes ?? []).Where(n => n.Message.Key is null or nameof(DesignerSays.NoOverload) && n.Statement < sent.Length).Select(n => (n, sent[n.Statement!.Value]))
            .Where(n => !model.ResourcesRead(after.Statements[n.Item2]).Any())];
        HashSet<string?> had = threw.Count == 0 ? [] : [.. before.Statements.Select(code.Statement)];
        if (threw.FirstOrDefault(n => !had.Contains(code.Statement(after.Statements[n.At]))) is { Note: { } brought, At: var at })
        {
            return (brought.Message.Said, model.Owner(at));
        }
        return (tried.Components ?? []).FirstOrDefault(c => c.Stopped is { Key: nameof(DesignerSays.Failed) } && drawn.Any(d => d.Field == c.Field && d.Stopped is null)) is { } stopped
            ? (stopped.Stopped!.Said, stopped.Field) : null;
    }

    /// <summary>The form's own property that makes it localizable.</summary>
    private const string Localizing = "Localizable";

    /// <summary>An edit of a localizable form, or one making a form localizable or not, as the model makes it: the form read as
    /// the plain form it stands for in its language (<see cref="FormLocalization.Expanded"/>), edited as any plain form, and
    /// written back localized (<see cref="FormLocalization.Collapsed"/>), its code and every .resx one command of Undo; in
    /// another language a value reset is that language's own taken out. Null where the model knows a kind or a value too
    /// little to write it.</summary>
    private async Task<DesignEdited?> LocalizedEditAsync(DesignEdit edit, Words name, Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> write, string was, string? resx)
    {
        FormFiles files = Files;
        DesignerClass cls = files.Declared;
        bool localizable = FormLocalization.IsLocalizable(resx);
        string? culture = localizable ? designedIn : null;
        if (cls.Read(was) is not { } source)
        {
            return null;
        }
        // What a rename left under a component's old name goes with this edit, in every language: else it is lost to all but the one designed in.
        string standing = was;
        IReadOnlyList<(string Old, string Name)> left = localizable ? FormLocalization.LeftBehind(source.Model()) : [];
        if (left.Count > 0)
        {
            was = TextEdit.Applied(was, left.SelectMany(l => DesignerWriter.Rekeyed(was, source, l.Old, l.Name)));
            source = cls.Read(was) ?? source;
        }
        IReadOnlyDictionary<string, ResxValue> neutral = FormLocalization.Values(Followed(resx, left));
        IReadOnlyDictionary<string, ResxValue> spoken = FormLocalization.Values(culture is null ? null : Followed(texts(files.ResourcesOf(culture))?.ToString(), left));
        string newline = Newline(was);
        if (culture is not null && edit is { Kind: DesignEditKinds.Reset, Components: [.., var reset], Member: { } member })
        {
            IReadOnlyList<DesignResourceChange> unspoken = [.. edit.Components.SelectMany(c => FormLocalization.Unspoken(spoken, culture, c, member))];
            return unspoken.Count == 0 ? new DesignEdited(Refusals.DesignChangesNothing, null)
                : new DesignEdited(await write(name, [.. Coded(was), .. Resourced(files, unspoken, newline, left)]), reset) { Together = edit.Components };
        }
        FormModel model = source.Model();
        if (!await KnowsKindsAsync(was, FormLocalization.KindsOf(model)))
        {
            hindered = Unkept(FormLocalization.KindsOf(model));
            return null;
        }
        bool making = edit is { Kind: DesignEditKinds.Set, Components: [""], Member: Localizing };
        Dictionary<string, LocalizedKind?> known = new(localized, StringComparer.Ordinal);
        // Read in the language designed in; as it stops being localizable, in its default one.
        IReadOnlyDictionary<string, ResxValue> values = making ? neutral : FormLocalization.Overlaid(neutral, spoken);
        (string? plain, string? unread) = !localizable ? (was, null)
            : await BackgroundWork.Run(() => (FormLocalization.Expanded(model, values, k => known.GetValueOrDefault(k), out string? stopping) is { } expanded ? Rewritten(was, source, expanded) : null, stopping));
        if (plain is null)
        {
            if (unread is not null)
            {
                // Said of the language's own .resx where that is the one that keeps it.
                string file = culture is not null && spoken.ContainsKey(unread) ? files.ResourcesOf(culture) : files.Resources;
                TextSnapshot? keeping = texts(file);
                int at = keeping?.ToString().IndexOf($"name=\"{unread}\"", StringComparison.Ordinal) ?? -1;
                hindered = new DesignEdited(Refusals.ResxValueUnread(name: Words.Verbatim(unread), file: Words.Verbatim(Path.GetFileName(file))), null) { Place = at < 0 ? null : (file, keeping!.GetPosition(at).Line) };
            }
            return null;
        }
        if (making && bool.TryParse(edit.Text, out bool truth) && truth == localizable)
        {
            return new DesignEdited(Refusals.DesignChangesNothing, null);
        }
        if (making && localizable)
        {
            FormModel unlocalized = await BackgroundWork.Run(() => cls.Read(plain) is { } read ? read.Model() : model);
            return new DesignEdited(await write(name, [.. Coded(plain), .. Resourced(files, FormLocalization.Unlocalized(unlocalized, neutral), newline, left)]), string.Empty);
        }
        ModelEdit? modelled = making ? new ModelEdit(source, [], string.Empty, null) : await MadeAsync(edit, plain);
        if (modelled?.Refused is { } kept)
        {
            return new DesignEdited(kept, null) { Place = await BackgroundWork.Run(() => PlaceOf(was, files, modelled)) };
        }
        if (modelled is null)
        {
            hindered ??= await BackgroundWork.Run(() => Hindered(plain, files, edit, was));
            return null;
        }
        if (modelled is not { } made || cls.Read(TextEdit.Applied(plain, EditsOf(plain, cls, made))) is not { } edited)
        {
            return null;
        }
        string after = TextEdit.Applied(plain, EditsOf(plain, cls, made));
        FormModel madePlain = edited.Model();
        if (!await KnowsKindsAsync(was, FormLocalization.KindsOf(madePlain)))
        {
            hindered = Unkept(FormLocalization.KindsOf(madePlain));
            return null;
        }
        Dictionary<string, LocalizedKind?> kinds = new(localized, StringComparer.Ordinal);
        int? unwritten = null;
        (string Text, IReadOnlyList<DesignResourceChange> Resources)? written = await BackgroundWork.Run(() =>
            FormLocalization.Collapsed(madePlain, cls.Name, neutral, spoken, culture, model, k => kinds.GetValueOrDefault(k), out unwritten) is { } collapsed && Written(after, edited, collapsed.Statements) is { } text
                ? (text, collapsed.Resources) : ((string, IReadOnlyList<DesignResourceChange>)?)null);
        if (written is not var (localizedText, localizedResources))
        {
            hindered = unwritten is int held ? new DesignEdited(Said(cls, new FormKept(madePlain.Owner(held), madePlain.KeyOf(held))), null) { Place = PlaceIn(was, files, madePlain, held) } : null;
            return null;
        }
        // In another language a picture's bytes are that language's own.
        IEnumerable<DesignResourceChange> own = made.Resources.Select(r => culture is not null && r.Kind == "data" && Localizes(madePlain, kinds, r.Name) ? r with { Culture = culture } : r);
        if (await MisreadAsync(was, [.. own, .. localizedResources]) is { } misread)
        {
            return new DesignEdited(misread, null);
        }
        List<XamlFileChange> changes = [.. Coded(localizedText), .. Declared(made), .. Resourced(files, [.. own, .. localizedResources], newline, left)];
        return await WrittenAsync(made, changes, name, write);

        IEnumerable<XamlFileChange> Coded(string now) => now == standing ? [] : [Whole(files.Designer, standing, now)];

        // Code that says what the file's says already leaves the file as it is written.
        string? Written(string after, DesignerSource edited, IReadOnlyList<DesignerStatement> statements) =>
            edited.Fields.Select(model.Code.Declaration).SequenceEqual(source.Fields.Select(model.Code.Declaration)) && model.Code.Body(statements) is { } lines && model.Code.Body(source.Statements) is { } held
                && lines.SequenceEqual(held) ? was : Rewritten(after, edited, statements);
    }

    /// <summary>Whether a .resx value's name is a component's localizable property's (<c>pictureBox1.Image</c>).</summary>
    private static bool Localizes(FormModel model, IReadOnlyDictionary<string, LocalizedKind?> kinds, string name) =>
        name.LastIndexOf('.') is > 0 and var dot && (name[..dot] == FormLocalization.Root ? kinds.GetValueOrDefault(string.Empty)
            : model.TypeOf(name[..dot]) is { } type ? kinds.GetValueOrDefault(type) : null) is { } kind && kind.Properties.Any(p => p.Property.Name == name[(dot + 1)..]);

    /// <summary>A designer file written whole from the text it holds, where it still holds that.</summary>
    private static XamlFileChange Whole(string path, string was, string now) => new(path, text => text == was ? [TextEdit.Between(was, now)] : []);

    /// <summary>A designer file's text with its InitializeComponent written whole from statements, as the model's serializer
    /// writes them; null where one is a statement no designer writes.</summary>
    private static string? Rewritten(string text, DesignerSource source, IReadOnlyList<DesignerStatement> statements) =>
        source.Written(statements).Code.Body(statements) is { } lines ? TextEdit.Applied(text, [DesignerWriter.Body(text, source, lines)]) : null;

    /// <summary>What a localizable form's .resx keeps of each kind its code makes and of its base, asked of the drawing for those
    /// not known yet (<see cref="localized"/>); whether every one is known.</summary>
    private async Task<bool> KnowsKindsAsync(string designer, IReadOnlyList<string> kinds)
    {
        List<string> asking = [.. kinds.Append(string.Empty).Where(k => !localized.ContainsKey(k))];
        if (asking.Count > 0 && await TrialAsync(designer, localizing: asking) is { } told)
        {
            foreach (string kind in asking)
            {
                localized[kind] = told.Localized?.FirstOrDefault(k => k.Kind == kind);
            }
        }
        return kinds.Append(string.Empty).All(k => localized.GetValueOrDefault(k) is not null);
    }

    /// <summary>Each component's bounds as Windows Forms laid it out, by its field, and its place in the component tray, by the
    /// name the form's .resx keeps it by.</summary>
    private static Dictionary<string, DesignBounds> Bounds(IReadOnlyList<DesignedBox> boxes)
    {
        Dictionary<string, DesignBounds> bounds = new(StringComparer.Ordinal);
        foreach (DesignedBox box in boxes)
        {
            if (box.Laid is { } laid)
            {
                bounds.TryAdd(box.Field, laid);
            }
            if (box.Tray is { } tray)
            {
                bounds.TryAdd(FormEdits.TrayOf(box.Field), tray);
            }
        }
        return bounds;
    }

    /// <summary>An edit made on the model of the designer code it reads (<see cref="FormEdits"/>): the code it changes, the
    /// component to choose after it and a handler it hooks with its declaration; null where the model makes none of it. The
    /// edit and the drawing are taken in the code's units first (<paramref name="scale"/>, as the form was drawn), so what it
    /// writes is the code's; a property's or an event's edit reads them as listed for the components it is of
    /// (<paramref name="listed"/>), a value typed in the person's culture.</summary>
    internal static ModelEdit? Modelled(string text, DesignerClass cls, DesignEdit edit, IReadOnlyList<DesignedBox> drawn, Inspection? listed, CultureInfo culture,
        IReadOnlyCollection<string> usings, IReadOnlyDictionary<string, ToolboxMaking?> toolbox, IReadOnlyList<DesignedBox>? laid, FormScale scale, CodeRead? reading = null)
    {
        CodeRead read = reading ?? CodeRead.Whole;
        ModelEdit? made = ModelledAlone(text, cls, edit, drawn, listed, culture, usings, toolbox, laid, scale, read);
        if (made is { Refused: null } && Held(made, cls, edit, read) is { } kept)
        {
            return made with { Changes = [], Resources = [], Measures = [], LaysOut = false, Refused = Said(cls, kept), KeptAt = kept.At };
        }
        // A design's own property (a field's access, a member made a local) leaves the order Windows Forms meets fields in.
        bool designed = listed?.Properties.FirstOrDefault(p => p.Name == edit.Member)?.DesignOnly == true;
        return made is { Changes.Count: > 0 } && edit.Kind is DesignEditKinds.Set or DesignEditKinds.Reset or DesignEditKinds.Move && !designed ? Remet(text, cls, made) : made;
    }

    /// <summary>A value's edit or a move with the fields Windows Forms then meets in another order declared again where it meets
    /// them (a control given a context menu meets the menu as it is written, a flow's controls in their order).</summary>
    private static ModelEdit Remet(string text, DesignerClass cls, ModelEdit made) =>
        cls.Read(TextEdit.Applied(text, DesignerWriter.Edits(text, made.Source, made.Changes))) is { } now
            ? made with { Changes = [.. made.Changes, .. FormEdits.Remet(made.Source.Model(), now.Statements)] }
            : made;

    private static ModelEdit? ModelledAlone(string text, DesignerClass cls, DesignEdit edit, IReadOnlyList<DesignedBox> drawn, Inspection? listed, CultureInfo culture,
        IReadOnlyCollection<string> usings, IReadOnlyDictionary<string, ToolboxMaking?> toolbox, IReadOnlyList<DesignedBox>? laid, FormScale scale, CodeRead read)
    {
        if (cls.Read(text) is not { } source)
        {
            return null;
        }
        FormModel model = read.Model(source);
        if (model.Called is { } called && (model.IsNoName(called) ? Refusals.NotAComponentsName(Words.Verbatim(called))
            : model.TakenNames().Contains(called) || model.Code.Names.Equals(called, cls.Name) ? Refusals.NameUsedInForm(Words.Verbatim(called)) : null) is { } uncalled)
        {
            return new ModelEdit(source, [], null, null) { Refused = uncalled };
        }
        if (ElsewhereSaid(model, edit, listed) is { } elsewhere)
        {
            return new ModelEdit(source, [], null, null) { Refused = Said(cls, elsewhere), KeptAt = elsewhere.At };
        }
        (string Holder, int X, int Y)? place = edit.Kind == DesignEditKinds.Add ? PlaceOf(edit, drawn) : null;
        if (scale != FormScale.None)
        {
            FormUnits units = new(model, scale, drawn);
            place = place is var (into, x, y) && units.Place(x, y) is var (across, down) ? (into, across, down) : null;
            (edit, drawn, laid) = (units.Written(edit), units.Boxes, laid is null ? null : units.After(laid));
        }
        IReadOnlyDictionary<string, DesignBounds>? measured = laid is null ? null : Bounds(laid);
        Func<string, string> spell = FormKinds.Spelling(source.Layout.Qualified, usings);
        ModelEdit Laid(FormEdited made) => FormDesign.Laid(source, model, made, drawn, laid, spell);
        if (edit.Kind == DesignEditKinds.Paste)
        {
            string holder = edit.Parent ?? string.Empty;
            return edit.Text is { } clipped && DesignerCode.Read(clipped, FormEdits.Copies) is { } copy && drawn.FirstOrDefault(b => b.Field == holder) is { ClientWidth: { } width, ClientHeight: { } height }
                && copy.Model() is var copied && FormEdits.Pasting(model, copied, holder, ((int)width, (int)height)) is { } pasting
                ? Pasted(text, cls, source, model, edit, read, copied, pasting, holder) : null;
        }
        if (edit.Kind == DesignEditKinds.Add)
        {
            return edit.Type is { } typed && place is { } at && Added(model, cls, typed, edit.Parent is null ? at : Standing(model, edit, typed, drawn), drawn, toolbox, spell, measured) is { } added
                ? Laid(added)
                : null;
        }
        if (edit is { Kind: DesignEditKinds.AddItem, Components: [var owner], Member: { } collection, Type: { } item })
        {
            string type = item.Split(',')[0].Trim();
            FormEdited? added = FormEdits.MakesItem(type) ? FormEdits.AddItem(model, owner, collection, type, spell, measured, edit.Text)
                : toolbox.GetValueOrDefault(ItemKey(owner, collection, item)) is { } making && DesignerCode.Read(FormEdits.TemplateText(making), FormEdits.Template) is { } template
                    ? FormEdits.AddItemMade(model, owner, collection, type.Replace('+', '.'), template.Model(), making.Resources,
                        spell, measured)
                    : null;
            return added is null ? null : Laid(added);
        }
        if (edit is { Kind: DesignEditKinds.Delete, Components: [_, ..] })
        {
            if (edit.Components.FirstOrDefault(c => c.Contains('.') && model.Components.Contains(c)) is { } part)
            {
                return new ModelEdit(source, [], null, null) { Refused = Refusals.PartOf(Words.Verbatim(part), Words.Verbatim(part[..part.LastIndexOf('.')])) };
            }
            return FormEdits.Delete(model, edit.Components) is not { } taken ? null
                : taken.Kept is { } naming ? new ModelEdit(source, [], null, null) { Refused = Said(cls, naming), KeptAt = naming.At }
                // What its methods handled of what goes is handled no more.
                : Laid(taken) with { Drops = FormEdits.Gone(model, edit.Components) is var gone ? [.. model.Handled.Where(h => gone.Contains(h.Component))] : [] };
        }
        if (Values(edit))
        {
            ModelEdit together = ValuedTogether(source, model, cls, edit, drawn, listed, culture, spell, scale, measured);
            return together.Refused is null
                ? Laid(new FormEdited(together.Changes, together.Chosen) { LaysOut = together.LaysOut, Resources = together.Resources }) with { Handler = together.Handler, Handles = together.Handles, Drops = together.Drops, Noted = together.Noted, Together = edit.Components }
                : together;
        }
        if (edit is { Kind: DesignEditKinds.Set or DesignEditKinds.Reset or DesignEditKinds.Picture or DesignEditKinds.Hook or DesignEditKinds.Unhook, Components: [_] })
        {
            return Valued(source, model, cls, edit, drawn, listed, culture, spell, scale, measured, Laid);
        }
        // A control a layout panel places is moved in its panel's order or cells, which the drawing lays out.
        if (edit is { Kind: DesignEditKinds.Move, Parent: null, Components: [var arranged] }
            && FormEdits.Rearranged(model, arranged, edit.X, edit.Y, Bounds(drawn), CellsOf(model, drawn, model.ParentOf(arranged))) is { } rearranged)
        {
            return Laid(rearranged);
        }
        if (edit is { Kind: DesignEditKinds.TabOrder, Each: { } numbered })
        {
            return new ModelEdit(source, [.. numbered.SelectMany(n => FormEdits.TabPlaced(model, n.Components[0], n.X))], edit.Components[^1], null);
        }
        if (edit is { Kind: DesignEditKinds.Arrange, Each: { } each })
        {
            return Arranged(model, each, drawn, measured is not null) is not { } arranging ? null
                : Laid(arranging with { Chosen = edit.Components[^1] }) is var done && done.Changes.Count == 0 && (measured is not null || !done.LaysOut) && each.Select(e => Following(model, e)).FirstOrDefault(f => f is not null) is { } following
                    ? done with { Refused = following } : done;
        }
        if (edit is { Kind: DesignEditKinds.Resize, Components: [var sized] })
        {
            return Resized(model, sized, edit, drawn, measured is not null) is not { } resized ? null
                : Laid(resized) is var laidOut && measured is not null && laidOut.Changes.Count == 0 && (FormEdits.Decides(model, sized, across: true) ?? FormEdits.Decides(model, sized, across: false)) is { } deciding
                    ? laidOut with { Refused = Refusals.FollowsSetting(Words.Verbatim($"{sized}.Size"), Words.Verbatim($"{sized}.{deciding}")) } : laidOut;
        }
        if (edit is { Kind: DesignEditKinds.Move, Parent: not null, Components: [var moving] })
        {
            return MovedInto(model, moving, edit, drawn, measured) is { } into ? Laid(into) : null;
        }
        string? first = edit.Components is [var named, ..] ? named : null;
        IReadOnlyList<DesignerChange>? changes = (edit.Kind, edit.Components) switch
        {
            (DesignEditKinds.Move, _) when edit.Parent is null => FormEdits.Move(model, edit.Components, edit.X, edit.Y),
            (DesignEditKinds.Front or DesignEditKinds.Back, [var ordered]) => FormEdits.Order(model, ordered, edit.Kind == DesignEditKinds.Front),
            (DesignEditKinds.Order, [var moved]) => FormEdits.OrderItem(model, moved, edit.X),
            (DesignEditKinds.Items, [var listing]) when listed?.Field == listing && edit.Member is { } items && listed.Properties.FirstOrDefault(p => p is { Lines: not null } && p.Name == items) is { } words
                => FormEdits.Items(model, listing, items, edit.Text ?? string.Empty, words.LinesOf ?? "object"),
            _ => null,
        };
        if (changes is null)
        {
            return null;
        }
        if (changes.Count == 0 && edit is { Kind: DesignEditKinds.Move, Components: [var held] } && FormEdits.Places(model, held) is { } placing)
        {
            return new ModelEdit(source, [], null, null) { Refused = Refusals.FollowsSetting(Words.Verbatim($"{held}.Location"), Words.Verbatim(placing)) };
        }
        return new ModelEdit(source, changes, first, null);
    }

    /// <summary>One value or handler given to several components, or taken off them, as one edit of the model, in the order the
    /// code makes them; refused whole, by its name, where one of them doesn't take it. What it changes is yet to be laid out.</summary>
    private static ModelEdit ValuedTogether(DesignerSource source, FormModel model, DesignerClass cls, DesignEdit edit, IReadOnlyList<DesignedBox> drawn, Inspection? listed, CultureInfo culture,
        Func<string, string> spell, FormScale scale, IReadOnlyDictionary<string, DesignBounds>? measured)
    {
        List<ModelEdit> each = [];
        List<DesignerChange> changes = [];
        HashSet<DesignerChange> made = [];
        List<string> order = [.. model.Components];
        string? shared = edit.Kind == DesignEditKinds.Hook ? HandlerFor(model, cls, edit) : null;
        foreach (string component in edit.Components.OrderBy(order.IndexOf))
        {
            DesignEdit own = edit with { Components = [component], Text = shared is null ? edit.Text : edit.Text is { Length: > 0 } ? shared : FormEdits.HandlerOf(model, component, edit.Member!) ?? shared };
            Inspection? its = listed?.Of(component);
            ModelEdit? one = ElsewhereSaid(model, own, its) is { } elsewhere ? new ModelEdit(source, [], null, null) { Refused = Said(cls, elsewhere), KeptAt = elsewhere.At }
                : Valued(source, model, cls, own, drawn, its, culture, spell, scale, measured, m => new ModelEdit(source, m.Changes, m.Chosen, null) { LaysOut = m.LaysOut, Resources = m.Resources });
            if (one is not { Refused: null })
            {
                // A file that is no picture is none for any of them.
                return edit.Kind == DesignEditKinds.Picture && one is not null ? one
                    : new ModelEdit(source, [], null, null) { Refused = Refusals.KeptByOne(control: Words.Verbatim(component), why: one?.Refused ?? Unmade(own, listed)), KeptAt = one?.KeptAt };
            }
            each.Add(one);
            Add(one.Changes);
        }
        if (edit.Kind == DesignEditKinds.Reset)
        {
            Add(FormEdits.Unread(model, changes.Where(c => c.Kind == DesignerChangeKinds.Remove).Select(c => c.At).ToHashSet()));
        }
        return new ModelEdit(source, changes, edit.Components[^1], each.FirstOrDefault(e => e.Handler?.Method == shared)?.Handler)
        {
            LaysOut = each.Any(e => e.LaysOut), Resources = [.. each.SelectMany(e => e.Resources).Distinct()], Handles = [.. each.SelectMany(e => e.Handles)], Drops = [.. each.SelectMany(e => e.Drops)], Noted = each.Select(e => e.Noted).FirstOrDefault(n => n is not null),
        };

        // What the form needs once (its resource manager, for a picture) is asked for by each.
        void Add(IEnumerable<DesignerChange> own)
        {
            List<DesignerChange> added = [.. own.Where(c => !made.Contains(c))];
            changes.AddRange(added);
            made.UnionWith(added);
        }
    }

    /// <summary>The handler several components' event is given: the one named, else the one the last chosen has, else one of the
    /// others has, else the designer's name for the last one's.</summary>
    private static string HandlerFor(FormModel model, DesignerClass cls, DesignEdit edit) => edit.Text is { Length: > 0 } named ? named
        : edit.Components.Reverse().Select(c => FormEdits.HandlerOf(model, c, edit.Member!)).FirstOrDefault(h => h is not null) ?? Usual(cls, edit.Components[^1], edit.Member!);

    /// <summary>A component's property given a value, a picture or its default, or its event a handler or none, as
    /// <paramref name="listed"/> lists it, what the drawing lays out put to <paramref name="laid"/>; null where the model makes none of it.</summary>
    private static ModelEdit? Valued(DesignerSource source, FormModel model, DesignerClass cls, DesignEdit edit, IReadOnlyList<DesignedBox> drawn, Inspection? listed, CultureInfo culture,
        Func<string, string> spell, FormScale scale, IReadOnlyDictionary<string, DesignBounds>? measured, Func<FormEdited, ModelEdit> laid)
    {
        if (edit is { Kind: DesignEditKinds.Hook, Components: [var hooked] })
        {
            return listed?.Field == hooked ? Hooked(source, model, cls, hooked, edit, listed) : null;
        }
        if (edit is { Kind: DesignEditKinds.Unhook, Components: [var unhooked], Member: { } raised })
        {
            return new ModelEdit(source, FormEdits.Unhook(model, unhooked, raised), unhooked, null) { Drops = [.. model.Handled.Where(h => h.Component == unhooked && h.Event == raised)] };
        }
        // Another component's property on this one (a tool tip's ToolTip on a control) is that one's call.
        if (edit is { Kind: DesignEditKinds.Set or DesignEditKinds.Reset, Components: [var extended], Member: { } extending } && listed?.Field == extended
            && listed.Properties.FirstOrDefault(p => p.Name == extending) is { Provider: { } provider } offered)
        {
            DesignerValue? extendedTo = edit.Kind == DesignEditKinds.Reset ? null : edit.Text is { } extendedText ? FormValues.Of(offered, extendedText, model.Code.Qualified, culture) : null;
            return edit.Kind == DesignEditKinds.Set && extendedTo is null || FormEdits.Extended(model, extended, provider, extending, extendedTo) is not { } calls
                ? null : new ModelEdit(source, calls, extended, null);
        }
        // A design's own property (Modifiers, GenerateMember, Locked) is kept where the design keeps it, its reset its default.
        if (edit is { Kind: DesignEditKinds.Set or DesignEditKinds.Reset, Components: [var designing], Member: { } own } && listed?.Field == designing
            && listed.Properties.FirstOrDefault(p => p.Name == own) is { DesignOnly: true } designOnly
            && (edit.Kind == DesignEditKinds.Set ? edit.Text : designOnly.Default) is { } designedTo)
        {
            return FormEdits.Designed(model, designing, designOnly, designedTo) is { } designed ? laid(designed) : null;
        }
        if (edit is { Kind: DesignEditKinds.Reset, Components: [var reset], Member: { } member } && listed?.Field == reset
            && (listed.Properties.FirstOrDefault(p => p.Name == member) ?? InPlace(listed.Properties, member)) is { DesignOnly: false, Shown: null })
        {
            return FormEdits.Reset(model, reset, member) is { } unset ? laid(unset with { LaysOut = FormEdits.Lays(model, reset, member) }) : null;
        }
        // A value Windows Forms lays out by is laid out by the drawing, a control's size taking what the layout made of it.
        if (edit is { Kind: DesignEditKinds.Set, Components: [var set], Member: { } setting } && listed?.Field == set && Given(model, set, edit, listed, culture) is { } setTo)
        {
            string whole = setting.Split('.')[0];
            if (whole == "Location" && FormEdits.Places(model, set) is { } places)
            {
                return new ModelEdit(source, [], null, null) { Refused = Refusals.FollowsSetting(Words.Verbatim($"{set}.{setting}"), Words.Verbatim(places)) };
            }
            (int? Width, int? Height) typed = TypedSize(listed, edit, culture);
            if (whole == "Size" && set.Length == 0 && SizeOf(listed, culture) is { } window && FormEdits.Framed(model, window, (typed.Width ?? window.Width, typed.Height ?? window.Height)) is { } framed)
            {
                return laid(new FormEdited(framed, set) { LaysOut = true });
            }
            if (whole == "Size" && set.Length > 0 && measured?.GetValueOrDefault(set) is { } after && drawn.FirstOrDefault(b => b.Field == set)?.Laid is { } before)
            {
                (int, int) off = scale == FormScale.None ? (0, 0) : ((int)Math.Ceiling(1 / scale.Width), (int)Math.Ceiling(1 / scale.Height));
                (IReadOnlyList<DesignerChange> resized, string? untaken) = FormEdits.Resized(model, set, typed, before, after, off);
                Words? follows = untaken is not null && FormEdits.Decides(model, set, untaken == "Width") is { } decides
                    ? Refusals.FollowsSetting(Words.Verbatim($"{set}.{untaken}"), Words.Verbatim($"{set}.{decides}")) : null;
                ModelEdit sizedTo = laid(new FormEdited(resized, set) { LaysOut = true });
                return follows is null ? sizedTo : sizedTo.Changes.Count == 0 ? sizedTo with { Refused = follows } : sizedTo with { Noted = follows };
            }
            setTo = [.. setTo, .. FormEdits.Styled(model, set, setting, edit.Text ?? string.Empty, spell)];
            if (!FormEdits.Lays(model, set, whole))
            {
                return new ModelEdit(source, setTo, set, null);
            }
            // Measured with no dimensions of the way it scaled before, which would scale it; one that scales no more has none.
            IReadOnlyList<DesignerChange> asked = (measured is null || edit.Text is "None" or "Inherit") && whole == "AutoScaleMode" && set.Length == 0 && model.SetAt(set, "AutoScaleDimensions") is { } scaledAt
                    ? [.. setTo, new DesignerChange(DesignerChangeKinds.Remove, scaledAt)] : setTo;
            return laid(new FormEdited(asked, set) { LaysOut = true });
        }
        if (edit is { Kind: DesignEditKinds.Picture, Components: [var pictured], Member: { } property, Text: { } file } && listed?.Field == pictured
            && listed.Properties.FirstOrDefault(p => p.Name == property) is { } given)
        {
            (byte[]? bytes, Words? unread) = Bytes(file);
            bool icon = given.Type == "Icon";
            if (bytes is null || !FormEdits.IsPicture(bytes, icon))
            {
                Words name = Words.Verbatim(Path.GetFileName(file));
                return new ModelEdit(source, [], null, null) { Refused = unread is not null ? Refusals.PictureUnread(name, unread) : icon ? Refusals.NotAnIcon(name) : Refusals.NotAPicture(name) };
            }
            return FormEdits.Picture(model, cls.Name, pictured, given, bytes) is { } kept ? laid(kept) : null;
        }
        return null;
    }

    /// <summary>Why the code an edit sets a value or fills a list in keeps it as it is, read before the edit is made: words it
    /// takes from elsewhere, or a list it fills by hand; null for none.</summary>
    private static FormKept? ElsewhereSaid(FormModel model, DesignEdit edit, Inspection? listed) => edit switch
    {
        { Kind: DesignEditKinds.Items, Components: [var filled], Member: { } items } => FormEdits.FilledByHand(model, filled, items),
        { Kind: DesignEditKinds.Set or DesignEditKinds.Reset, Components: [var set], Member: { } member } when listed?.Field == set
            && listed.Properties.FirstOrDefault(p => p.Name == member.Split('.')[0]) is { } property => FormEdits.Elsewhere(model, set, property, part: member.Contains('.')),
        _ => null,
    };

    /// <summary>Why the code an edit would write over keeps it as it is (<see cref="FormEdits.Kept"/>); null where it may.</summary>
    private static FormKept? Held(ModelEdit made, DesignerClass cls, DesignEdit edit, CodeRead read)
    {
        FormModel model = read.Model(made.Source);
        IReadOnlySet<string> gone = edit.Kind == DesignEditKinds.Delete ? FormEdits.Gone(model, edit.Components) : new HashSet<string>();
        return FormEdits.Kept(model, made.Changes, gone);
    }

    /// <summary>Why code no designer writes keeps an edit from being made, in words: the property or list it sets, or the
    /// component it still names.</summary>
    private static Words Said(DesignerClass cls, FormKept kept)
    {
        string component = kept.Component.Length > 0 ? kept.Component : cls.Name;
        return kept.Why switch
        {
            FormKeeps.Unset => Refusals.SetNowhere(Words.Verbatim($"{component}.{kept.Member}")),
            FormKeeps.Unheld => Refusals.AddedNowhere(Words.Verbatim(component)),
            FormKeeps.InParts => Refusals.HoldsInParts(Words.Verbatim(component)),
            _ => Unread(),
        };

        Words Unread() => kept.Member is { } member ? Refusals.KeptAsWritten(Words.Verbatim($"{component}.{member}")) : Refusals.StillUsedUnread(Words.Verbatim(component));
    }

    /// <summary>The key an item's template is kept by among the kinds' (<see cref="templates"/>): its collection's and its type's.</summary>
    private static string ItemKey(string owner, string collection, string type) => $"{owner}.{collection}:{type}";

    /// <summary>A file's bytes as they stand; none where the file cannot be read.</summary>
    private static (byte[]? Bytes, Words? Unread) Bytes(string file)
    {
        try
        {
            return (File.ReadAllBytes(file), null);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (null, SystemFailures.Of(unread));
        }
    }

    /// <summary>A component's Size as listed; null for one with none, or none of two whole numbers.</summary>
    private static (int Width, int Height)? SizeOf(Inspection listed, CultureInfo culture) =>
        listed.Properties.FirstOrDefault(p => p.Name == "Size") is { } size && Numbered(size.Text, culture) is [int width, int height] ? (width, height) : null;

    /// <summary>A Size typed whole, or one side of it: each side typed, none for the other.</summary>
    private static (int? Width, int? Height) TypedSize(Inspection listed, DesignEdit edit, CultureInfo culture) =>
        (edit.Member, Numbered(edit.Text ?? string.Empty, culture)) switch
        {
            ("Size", [int width, int height]) => (width, height),
            ("Size.Width", [int width]) => (width, null),
            ("Size.Height", [int height]) => (null, height),
            _ => (null, null),
        };

    private static int?[] Numbered(string text, CultureInfo culture) =>
        [.. text.Split(culture.TextInfo.ListSeparator).Select(n => int.TryParse(n, NumberStyles.Integer, culture, out int number) ? number : (int?)null)];

    /// <summary>A Toolbox item's new component added where it goes: a kind the model makes itself (<see cref="FormKinds"/>), else
    /// as the Toolbox makes one (<paramref name="toolbox"/>, by the kind, <see cref="ToolboxMaking"/>); null where neither is.</summary>
    private static FormEdited? Added(FormModel model, DesignerClass cls, string typed, (string Holder, int X, int Y) place, IReadOnlyList<DesignedBox> drawn,
        IReadOnlyDictionary<string, ToolboxMaking?> toolbox,
        Func<string, string> spell, IReadOnlyDictionary<string, DesignBounds>? measured)
    {
        string type = typed.Split(',')[0].Trim().Replace('+', '.');
        (IReadOnlyList<int>, IReadOnlyList<int>)? cells = CellsOf(model, drawn, place.Holder);
        if (FormKinds.Named(typed) is { } kind)
        {
            return FormEdits.Add(model, kind, place.Holder, place.X, place.Y, spell, measured, cells, isSegoe: FormUnits.Dimensions(drawn) is null or [7F, 15F]);
        }
        return toolbox.GetValueOrDefault(typed) is { } making && DesignerCode.Read(FormEdits.TemplateText(making), FormEdits.Template) is { } template
            ? FormEdits.AddMade(model, type, template.Model(), making.Resources, cls.Name, place.Holder, place.X, place.Y, spell,
                measured, cells)
            : null;
    }

    /// <summary>A table's columns' widths and rows' heights in the room it was drawn in; none for a holder of no cells.</summary>
    private static (IReadOnlyList<int> Columns, IReadOnlyList<int> Rows)? CellsOf(FormModel model, IReadOnlyList<DesignedBox> drawn, string? holder) =>
        holder is not null && drawn.FirstOrDefault(b => b.Field == holder) is { Laid: { } laid } ? FormEdits.Cells(model, holder, laid.Width, laid.Height) : null;

    /// <summary>An addition the model made: to be laid out by the drawing where it measures something and is not yet
    /// (<paramref name="laid"/> none), else with what its layout moved, sized or scaled of the others written too (types named as
    /// <paramref name="spell"/> names them), their tray places too.</summary>
    private static ModelEdit Laid(DesignerSource source, FormModel model, FormEdited made, IReadOnlyList<DesignedBox> drawn, IReadOnlyList<DesignedBox>? laid, Func<string, string> spell)
    {
        if (laid is null)
        {
            return new ModelEdit(source, made.Changes, made.Chosen, null) { Measures = made.Measures, LaysOut = made.LaysOut, Resources = made.Resources };
        }
        IReadOnlyDictionary<string, DesignBounds> measured = Bounds(laid);
        IReadOnlyList<DesignerChange> relaid = FormEdits.Relaid(model, Bounds(drawn), measured, made.Changes);
        return new ModelEdit(source, [.. made.Changes, .. relaid, .. FormEdits.Rescaled(model, drawn, laid, [.. made.Changes, .. relaid], spell)], made.Chosen, null)
        {
            Resources = [.. made.Resources, .. FormEdits.Retrayed(Bounds(drawn), measured, made.Resources)],
        };
    }

    /// <summary>Where a Toolbox item goes: the container chosen, its place there <see cref="Standing"/>'s to say, or the front-most container
    /// under the point it was dropped at, the point in its client area; null where the drawing gives no client area.</summary>
    private static (string Holder, int X, int Y)? PlaceOf(DesignEdit edit, IReadOnlyList<DesignedBox> drawn)
    {
        if (edit.Parent is { } chosen)
        {
            return (chosen, 0, 0);
        }
        DesignedBox? holder = drawn.FirstOrDefault(b => b.Field.Length == 0);
        for (DesignedBox? inside = holder; inside is not null; )
        {
            holder = inside;
            inside = drawn.FirstOrDefault(b => b.Parent == holder.Field && b.Holds && b.Width > 0 && b.X <= edit.X && edit.X < b.X + b.Width && b.Y <= edit.Y && edit.Y < b.Y + b.Height);
        }
        return holder is { ClientX: { } x, ClientY: { } y } ? (holder.Field, edit.X - (int)x, edit.Y - (int)y) : null;
    }

    /// <summary>Where a Toolbox item of no point of its own goes in the container chosen for it (<see cref="FormEdits.Standing"/>).</summary>
    private static (string Holder, int X, int Y) Standing(FormModel model, DesignEdit edit, string typed, IReadOnlyList<DesignedBox> drawn)
    {
        string holder = edit.Parent ?? string.Empty;
        (int, int) room = drawn.FirstOrDefault(b => b.Field == holder) is { ClientWidth: { } width, ClientHeight: { } height } ? ((int)width, (int)height) : (int.MaxValue, int.MaxValue);
        (int x, int y) = FormEdits.Standing(model, holder, edit.Beside, room, FormKinds.Named(typed) is { } kind ? (kind.Width, kind.Height) : (0, 0));
        return (holder, x, y);
    }

    /// <summary>The namespaces the designer file names a type alone in: its own usings and the project's global ones (the SDK's
    /// implicit ones where it was not built yet), never its code file's, and the form's own namespace and those around it,
    /// whose types (the project's own components) it names alone. Read off the window's thread.</summary>
    private static IReadOnlyCollection<string> UsingsOf(FormProject project, FormFiles files, string designer)
    {
        IReadOnlyList<string> global = project.Usings(files);
        IReadOnlyList<string> own = files.Declared.Read(designer)?.Usings ?? [];
        List<string> around = [];
        string space = Runtime(project, files).Split('+')[0];
        while (space.LastIndexOf('.') is > 0 and var dot)
        {
            space = space[..dot];
            around.Add(space);
        }
        return new HashSet<string>([.. own, .. global.Count > 0 || project.Built(files) is not null ? global : UsingsWithout(files), .. around], StringComparer.Ordinal);
    }

    /// <summary>A property given the value typed, whole or a part of it (a Location's X), as the model writes it.</summary>
    private static IReadOnlyList<DesignerChange>? Given(FormModel model, string component, DesignEdit edit, Inspection listed, CultureInfo culture)
    {
        if (edit.Member is not { } member || edit.Text is not { } text)
        {
            return null;
        }
        int dot = member.IndexOf('.');
        // One flag of several, each component's others as they are.
        if (dot > 0 && listed.Properties.FirstOrDefault(p => p.Name == member[..dot]) is { Flags: not null } flagged)
        {
            return bool.TryParse(text, out bool on) ? Given(model, component, edit with { Member = flagged.Name, Text = FormValues.Flagged(flagged, member[(dot + 1)..], on) }, listed, culture) : null;
        }
        if (dot < 0)
        {
            return listed.Properties.FirstOrDefault(p => p.Name == member) is { } property
                && (FormValues.Of(property, text, model.Code.Qualified, culture) ?? Referenced(model, property, text)) is { } value
                ? FormEdits.Set(model, component, property, text, value, listed.Properties)
                : null;
        }
        return listed.Properties.FirstOrDefault(p => p.Name == member[..dot]) is { Parts: { } parts } whole && parts.FirstOrDefault(p => p.Name == member) is { } part
            && FormValues.OfPart(whole, member[(dot + 1)..], text, model.Code.Qualified, culture) is { } made
            ? FormEdits.Set(model, component, part, text, made, listed.Properties)
            : null;
    }

    /// <summary>A part of a value set in place, listed among its value's parts (a button's FlatAppearance.BorderSize); none for
    /// any other name.</summary>
    private static DesignProperty? InPlace(IReadOnlyList<DesignProperty> listed, string name) =>
        name.IndexOf('.') is > 0 and var dot && listed.FirstOrDefault(p => p.Name == name[..dot]) is { Content: true, Parts: { } parts } ? parts.FirstOrDefault(p => p.Name == name) : null;

    /// <summary>A property naming another of the form's components (a control's context menu, the form's accept button) given
    /// one of those it lists, or none, its default.</summary>
    private static DesignerValue? Referenced(FormModel model, DesignProperty property, string text) =>
        property.Choices?.Contains(text) == true && (model.Components.Contains(text) && text.Length > 0 || text == property.Default)
            ? new DesignerValue(DesignerValueKinds.Name) { Name = text } : null;

    /// <summary>The designer's name for an event's handler: the component's (the form's class's for the form) and the event's.</summary>
    private static string Usual(DesignerClass cls, string component, string raised) =>
        $"{(component.Length == 0 ? cls.Name : component[(component.LastIndexOf('.') + 1)..])}_{raised}";

    /// <summary>The name a handler made for an event of the component inspected is given.</summary>
    public string UsualHandler(DesignEvent raised) => Usual(Files.Declared, inspected ?? string.Empty, raised.Name);

    /// <summary>What an event of the component inspected may be handled by: the handler that would be made for it, or is, then
    /// the form's own methods that fit it, by name.</summary>
    public IReadOnlyList<string> HandlersOf(DesignEvent raised)
    {
        UiThread.Check();
        IEnumerable<string> fitting = raised is { Returns: { } returns, Parameters: { } parameters }
            ? new[] { Files.Code, Files.Designer }.Distinct(PathNames.Comparer).Select(texts).OfType<TextSnapshot>().SelectMany(t => Files.Language.Handling(t.ToString(), Files.Class, returns, parameters)) : [];
        return [.. fitting.Order(StringComparer.OrdinalIgnoreCase).Prepend(UsualHandler(raised)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>A handler hooked to an event: the one named, else the one hooked, else the designer's name for it (the
    /// component's, the form's class's for the form, and the event's), declared as the event's delegate takes it.</summary>
    private static ModelEdit? Hooked(DesignerSource source, FormModel model, DesignerClass cls, string component, DesignEdit edit, Inspection listed)
    {
        if (edit.Member is not { } raised || listed.Events.FirstOrDefault(e => e.Name == raised) is not { Returns: { } returns, Parameters: { } parameters } hooked)
        {
            return null;
        }
        string method = edit.Text is { Length: > 0 } named ? named : FormEdits.HandlerOf(model, component, raised) ?? Usual(cls, component, raised);
        (string, string) handler = (method, cls.Language.Declaration(returns, method, parameters));
        // Visual Basic's methods say themselves what they handle of a field; what the designer file hooks stays hooked there, as a local's is.
        int field = source.Fields.ToList().FindIndex(f => f.Name == component.Split('.')[0]);
        if (!cls.Language.HandlesInCode || component.Length > 0 && field < 0 || FormEdits.Unhook(model, component, raised).Count > 0)
        {
            return new ModelEdit(source, FormEdits.Hook(model, component, raised, method, hooked.Delegate, listed.EventOrder), component, handler);
        }
        List<FormHandled> had = [.. model.Handled.Where(h => h.Component == component && h.Event == raised)];
        return new ModelEdit(source, field >= 0 && source.Fields[field].Mute ? FormEdits.Heard(model, field) : [], component, handler)
        {
            Handles = had.Any(h => h.Method.Equals(method, StringComparison.OrdinalIgnoreCase)) ? [] : [new FormHandled(component, raised, method)],
            Drops = [.. had.Where(h => !h.Method.Equals(method, StringComparison.OrdinalIgnoreCase))],
        };
    }

    /// <summary>A hook of an event the code hooks already, answered from the code alone: its handler, nothing changed, where no
    /// other handler is named and the form's code (<paramref name="code"/>, none where it is the designer file) or another of its files declares it;
    /// null where the component's events are needed to hook it.</summary>
    private static ModelEdit? HookedAlready(string text, string? code, DesignerClass cls, string component, string raised, string? named, FormParts parts) =>
        cls.Read(text) is { } source && FormEdits.HandlerOf(new CodeRead(new HashSet<int>(), []) { Handled = [.. cls.Language.Handled(code ?? text, cls.FullName), .. parts.Handled] }.Model(source), component, raised) is { } method
            && (named is not { Length: > 0 } || named == method) && (code is null || cls.Has(code, method) || parts.Declaring(method) is not null)
            ? new ModelEdit(source, [], component, (method, string.Empty))
            : null;

    /// <summary>A control moved by a distance into another holder, its place there in that one's client area, as the drawing
    /// places both client areas in the frame and the control in its holder's; what the layout made of it once laid out
    /// (<paramref name="measured"/>).</summary>
    private static FormEdited? MovedInto(FormModel model, string moved, DesignEdit edit, IReadOnlyList<DesignedBox> drawn, IReadOnlyDictionary<string, DesignBounds>? measured) =>
        edit.Parent is { } into && model.ParentOf(moved) is { } holder
            && (drawn.FirstOrDefault(b => b.Field == moved)?.Laid is { } was ? (was.X, was.Y) : FormModel.PairOf(model.ValueOf(moved, "Location"))) is { } at
            && drawn.FirstOrDefault(b => b.Field == holder) is { ClientX: { } fromX, ClientY: { } fromY } && drawn.FirstOrDefault(b => b.Field == into) is { ClientX: { } toX, ClientY: { } toY }
            ? FormEdits.MoveInto(model, moved, into, at.Item1 + edit.X + (int)fromX - (int)toX, at.Item2 + edit.Y + (int)fromY - (int)toY, Bounds(drawn), measured, CellsOf(model, drawn, into))
            : null;

    /// <summary>A copy's controls pasted one after another, each into the code the one before it leaves, all of them chosen after;
    /// null where one of them is not.</summary>
    private static ModelEdit? Pasted(string was, DesignerClass cls, DesignerSource source, FormModel model, DesignEdit edit, CodeRead read, FormModel copy, FormPaste paste, string holder)
    {
        if (paste.Tops is [var only])
        {
            return FormEdits.Pasted(model, copy, paste, only, holder) is { } alone ? new ModelEdit(source, alone, paste.Names[only], null) : null;
        }
        string text = was;
        foreach (string top in FormEdits.PasteTurn(model, paste, holder))
        {
            if (cls.Read(text) is not { } now || FormEdits.Pasted(now.Model(), copy, paste, top, holder) is not { } changes)
            {
                return null;
            }
            ModelEdit made = new(now, changes, null, null);
            // The first is written into the code as the person has it, whose lines may be kept; the rest beside it.
            if (text == was && Held(made, cls, edit, read) is { } kept)
            {
                return new ModelEdit(source, [], null, null) { Refused = Said(cls, kept), KeptAt = kept.At };
            }
            text = TextEdit.Applied(text, EditsOf(text, cls, made));
        }
        List<string> together = [.. paste.Tops.OrderByDescending(t => paste.Places[t].Tab).Select(t => paste.Names[t])];
        return new ModelEdit(source, [], together[^1], null) { Whole = text, Together = together };
    }

    /// <summary>Several controls' moves and resizes as one edit of the model, one that its dock or its layout panel places left as
    /// it is; null where the model makes one of them not.</summary>
    private static FormEdited? Arranged(FormModel model, IReadOnlyList<DesignEdit> each, IReadOnlyList<DesignedBox> drawn, bool measured)
    {
        List<DesignerChange> changes = [];
        bool laysOut = false;
        foreach (DesignEdit one in each)
        {
            FormEdited? made = one.Kind == DesignEditKinds.Resize ? Resized(model, one.Components[0], one, drawn, measured)
                : FormEdits.Move(model, one.Components, one.X, one.Y) is { } moved ? new FormEdited(moved, null) : null;
            if (made is null)
            {
                return null;
            }
            changes.AddRange(made.Changes);
            laysOut |= made.LaysOut;
        }
        return new FormEdited(changes, null) { LaysOut = laysOut };
    }

    /// <summary>What a control's place or size follows in place of its own, in words, for a move or a resize it kept from being made.</summary>
    private static Words? Following(FormModel model, DesignEdit edit)
    {
        string component = edit.Components[0];
        return edit.Kind == DesignEditKinds.Move
            ? FormEdits.Places(model, component) is { } places ? Refusals.FollowsSetting(Words.Verbatim($"{component}.Location"), Words.Verbatim(places)) : null
            : (FormEdits.Decides(model, component, across: true) ?? FormEdits.Decides(model, component, across: false)) is { } decides
                ? Refusals.FollowsSetting(Words.Verbatim($"{component}.Size"), Words.Verbatim($"{component}.{decides}")) : null;
    }

    /// <summary>A resize's box in the frame as its control's place in its holder's client area and its size; the form's own,
    /// its client area's size under its title bar.</summary>
    private static FormEdited? Resized(FormModel model, string sized, DesignEdit edit, IReadOnlyList<DesignedBox> drawn, bool measured)
    {
        if (sized.Length == 0)
        {
            int bar = (int)(drawn.FirstOrDefault(b => b.Field.Length == 0)?.ClientY ?? 0);
            return bar > 0 && model.SetAt(string.Empty, "ClientSize") is null ? null : FormEdits.Resize(model, sized, 0, 0, edit.Width, Math.Max(0, edit.Height - bar), measured);
        }
        if (drawn.FirstOrDefault(b => b.Field == sized)?.Parent is not { } holder || drawn.FirstOrDefault(b => b.Field == holder) is not { ClientX: { } x, ClientY: { } y })
        {
            return null;
        }
        return FormEdits.Resize(model, sized, edit.X - (int)x, edit.Y - (int)y, edit.Width, edit.Height, measured);
    }

    /// <summary>What an edit of the model writes in the form's .resx files, a culture's file at a time: its elements put in and
    /// taken out of a file there, a file made whole, as Windows Forms' resource writer makes one, where none is and the edit
    /// puts any in; in every language what a rename <paramref name="left"/> under a component's old name.</summary>
    private IEnumerable<XamlFileChange> Resourced(FormFiles files, IReadOnlyList<DesignResourceChange> resources, string newline, IReadOnlyList<(string Old, string Name)>? left = null)
    {
        left ??= [];
        foreach (string culture in resources.Select(r => r.Culture).Concat(left.Count > 0 ? files.Cultures().Prepend(string.Empty) : []).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string path = files.ResourcesOf(culture);
            List<DesignResourceChange> elements = [.. resources.Where(r => r.Culture.Equals(culture, StringComparison.OrdinalIgnoreCase))];
            if (texts(path)?.ToString() is { } resx)
            {
                if (elements.Count > 0 || Followed(resx, left) != resx)
                {
                    yield return new XamlFileChange(path, now => now == resx ? [TextEdit.Between(now, ResourceFiles.WithElements(Followed(now, left), elements, newline))] : []);
                }
            }
            else if (elements.Any(e => e.Xml is not null))
            {
                yield return new XamlFileChange(path, null, ResourceFiles.WithElements(null, elements, newline));
            }
        }
    }

    /// <summary>A .resx's text with what a rename left under components' old names under their own.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(resx))]
    private static string? Followed(string? resx, IReadOnlyList<(string Old, string Name)> left) =>
        resx is null || left.Count == 0 ? resx : TextEdit.Applied(resx, ResourceFiles.Rekeyed(resx, left, values: true));

    /// <summary>The lines of licensed kinds put in the file their project's build takes licences by, made where there is none; nothing for
    /// those named there already, whatever version that says.</summary>
    private IReadOnlyList<XamlFileChange> Licensed(string list, IReadOnlyList<string> kinds, string newline)
    {
        string? there = texts(list)?.ToString();
        HashSet<string> named = [.. there?.Split('\n').Select(l => l.Split(',')[0].Trim()) ?? []];
        string lines = string.Concat(kinds.Where(k => named.Add(k.Split(',')[0])).Select(k => k + newline));
        return lines.Length == 0 ? [] : there is null ? [new XamlFileChange(list, null, lines)]
            : [new XamlFileChange(list, now => now == there ? [new TextEdit(now.Length, 0, (now.Length == 0 || now.EndsWith('\n') ? string.Empty : newline) + lines)] : [])];
    }

    /// <summary>The kinds of the components copied controls' code makes that Windows Forms' own model does not know.</summary>
    private static IReadOnlyList<string> KindsIn(string? copied) => copied is null || DesignerCode.Read(copied, FormEdits.Copies) is not { } copy ? []
        : [.. copy.Statements.Where(s => s.Act == DesignerAct.Create).Select(s => s.Value?.Type).OfType<string>().Where(t => FormKinds.Named(t) is null).Distinct()];

    /// <summary>The line break a text writes, CRLF where it has one, as a file made beside it takes it.</summary>
    private static string Newline(string text) => text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    /// <summary>The designer started again on the project's newest build, the last frame shown until the new one comes.</summary>
    public Task RestartAsync()
    {
        UiThread.Check();
        if (disposed || resting)
        {
            return Task.CompletedTask;
        }
        Stop();
        return StartAsync();
    }

    /// <summary>Whether the project's newest build (<paramref name="newest"/>) is not the one a designer was started on
    /// (<paramref name="started"/>, drawing from <paramref name="drawn"/>): another, one where it had none, or the build it
    /// draws from written again since (<see cref="PreviewedBuild.Stands(string)"/>). A project naming none (another
    /// configuration chosen, not built yet) leaves it drawing from the one it has. Read off the window's thread.</summary>
    private static bool Outdated(string? started, PreviewedBuild? drawn, string? newest) =>
        newest is not null && (started is null || !PathNames.Same(started, newest) || drawn is not null && !drawn.Stands(newest));

    /// <summary>The design is no longer shown: its designer ends, the last frame kept for when it shows again.</summary>
    public void Rest()
    {
        UiThread.Check();
        if (disposed || resting)
        {
            return;
        }
        resting = true;
        lapsed = false;
        starts++;
        Stop();
        Say(FormWords.Rests);
    }

    /// <summary>The design is shown again: a designer that rested starts on the project's newest build.</summary>
    public Task WakeAsync()
    {
        UiThread.Check();
        if (disposed || !resting)
        {
            return Task.CompletedTask;
        }
        resting = false;
        Say(FormWords.Starting);
        return StartAsync();
    }

    private void Answered(FormDesignReply answer)
    {
        if (disposed)
        {
            return;
        }
        IsSilent = false;
        if (awaited is var (asked, answered) && answer.Sequence >= asked)
        {
            answered.TrySetResult();
        }
        if (trials.Remove(answer.Sequence, out TaskCompletionSource<FormDesignReply?>? trial))
        {
            drawing.Let();
            trial.TrySetResult(answer.Kind == PreviewKinds.Frame ? answer : null);
            return;
        }
        if (answer.Sequence >= lastSent)
        {
            Answers = true;
            drawing.Let();
        }
        if (answer.Written is { } lines)
        {
            asksWritten = false;
            WindowsFormsWrote = (lines, answer.WrittenFields ?? [], answer.WrittenResources ?? []);
        }
        if (answer.Toolbox is { } toolbox)
        {
            listed = true;
            templates.Clear();
            unmade.Clear();
            localized.Clear();
            (built, Toolbox, ToolboxLacks) = (toolbox, toolbox, answer.ToolboxLacks ?? []);
            ToolboxChanged?.Invoke(this, EventArgs.Empty);
            IdeErrors.Observe(FollowDeclaredAsync());
        }
        (TextSnapshot Text, DesignerSource Source, IReadOnlyList<WrittenSizes> Sizes)? read;
        lock (sent)
        {
            read = sent.TryGetValue(answer.Sequence, out (TextSnapshot, DesignerSource, IReadOnlyList<WrittenSizes>) found) ? found : null;
            foreach (int before in sent.Keys.Where(k => k <= answer.Sequence).ToList())
            {
                sent.Remove(before);
            }
        }
        (Drawn, Source) = read is { } of ? (of.Text, of.Source) : (Drawn, Source);
        switch (answer.Kind)
        {
            case PreviewKinds.Frame when answer.Png is { } png:
                Frame = Pictured(png);
                Components = answer.Components ?? [];
                Menus = [.. (answer.Menus ?? []).Select(m => (m, Pictured(m.Png)))];
                (Next, Over) = (answer.Next, answer.Over);
                // The page the inspected component lies in, which the drawing showed for it, stays as another is chosen.
                for (DesignedBox? at = Of(inspected); at is not null; at = Of(at.Parent))
                {
                    if (at.Tab is not null)
                    {
                        Kept(at);
                    }
                }
                Scale = FormScale.Of(answer.Scale);
                // Asked before another component was chosen, it lists the one before, whose values must not pass for this one's.
                if ((read?.Sizes ?? []).Select(s => s.Component).SequenceEqual(InspectedTogether))
                {
                    Take(Listed(answer, read?.Sizes ?? [], Components, Scale, Files, Culture), answer.Together);
                }
                Notes = [.. (answer.Notes ?? []).Select(n => Placed(n, read))];
                told = read is { } said ? (said.Text.ToString(), Undrawn(answer), answer.Names ?? []) : told;
                // Statements not drawn are counted; a note of the form as a whole (its base drawn as a Form) is none.
                int undrawn = (answer.Notes ?? []).Count(n => n.Statement is not null);
                int stopped = Components.Count(c => c.Stopped is not null);
                Status = (stopped, undrawn) switch
                {
                    (0, 0) => XamlWords.Live,
                    (0, _) => FormWords.LiveNotDrawn(undrawn),
                    (_, 0) => FormWords.LiveControlsNotDrawn(stopped),
                    _ => FormWords.LiveNeitherDrawn(controls: stopped, statements: undrawn),
                };
                break;
            case PreviewKinds.Error:
                Notes = [answer.Message?.Said ?? FormWords.DidNotLoad];
                Status = FormWords.DidNotLoad;
                break;
            default:
                Frame = null;
                Components = [];
                Notes = [];
                Status = answer.Message?.Said ?? XamlWords.NothingToDraw;
                break;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static Bitmap Pictured(byte[] png)
    {
        using MemoryStream bytes = new(png);
        return new Bitmap(bytes);
    }

    /// <summary>The statements an answer says the drawing could not make, by their places in the code it was sent.</summary>
    private static HashSet<int> Undrawn(FormDesignReply answer) => [.. (answer.Notes ?? []).Select(n => n.Statement).OfType<int>(), .. answer.Passed ?? []];

    /// <summary>A note as the pane says it: at its statement's line in the designer code as it was sent.</summary>
    private static Words Placed(DesignNote note, (TextSnapshot Text, DesignerSource Source, IReadOnlyList<WrittenSizes> Sizes)? read) =>
        note.Statement is int index && read is { } sent && index < sent.Source.Statements.Count
            ? FormWords.AtLine(Numbers.Words(sent.Text.GetPosition(sent.Source.Statements[index].At).Line + 1), note.Message.Said)
            : note.Message.Said;

    /// <summary>The designer ended by itself: let go of, the pane saying how, so the next edit or build starts another.</summary>
    private void Ended(Words words)
    {
        if (disposed)
        {
            return;
        }
        Stop();
        lapsed = true;
        Say(words);
    }

    /// <summary>Says what the design is doing, or why it shows nothing.</summary>
    private void Say(Words status)
    {
        if (disposed)
        {
            return;
        }
        Status = status;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Stop()
    {
        drawing.Let();
        IsSilent = false;
        host?.Dispose();
        host = null;
        foreach (TaskCompletionSource<FormDesignReply?> trial in trials.Values)
        {
            trial.TrySetResult(null);
        }
        trials.Clear();
        awaited?.Answered.TrySetResult();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        Stop();
    }
}

/// <summary>What is known of a designer file's code beside its text: the statements the drawing could not make of it, by their
/// places, and the names the class uses in its other file and its base.</summary>
public sealed record CodeRead(IReadOnlySet<int> Undrawn, IReadOnlyCollection<string> Reserved)
{
    /// <summary>Code drawn whole, of a class that uses no other name.</summary>
    public static readonly CodeRead Whole = new(new HashSet<int>(), []);

    /// <summary>The design's model of the code as read.</summary>
    public FormModel Model(DesignerSource source) => new(source.Statements, source.Fields, source.Layout.Qualified, source.IsBasic)
    {
        Undrawn = Undrawn, Reserved = Reserved, Handled = source.Known(Handled), Called = Called,
    };

    /// <summary>What the component an edit adds is called; none for the designer's own name for it.</summary>
    public string? Called { get; init; }

    /// <summary>The events its other file's methods say they handle, as it names them.</summary>
    public IReadOnlyList<FormHandled> Handled { get; init; } = [];
}

/// <summary>An edit the design's model made: the code it changes, the component to choose after it, a handler it hooks with its
/// declaration, the components whose bounds the drawing is to lay out before it is written (<see cref="DesignedBox.Laid"/>),
/// whether what its layout moves of the others is written too, and what it writes in the form's .resx files; or why the
/// form's code keeps it from being made.</summary>
public sealed record ModelEdit(DesignerSource Source, IReadOnlyList<DesignerChange> Changes, string? Chosen, (string Method, string Declaration)? Handler)
{
    public Words? Refused { get; init; }

    /// <summary>All the components to choose after it, the last of them <see cref="Chosen"/>; none where that is the only one.</summary>
    public IReadOnlyList<string> Together { get; init; } = [];

    /// <summary>The designer file's text it makes, for one made in several turns, in place of its changes; none for any other.</summary>
    public string? Whole { get; init; }

    /// <summary>The statement of <see cref="Source"/> that keeps it from being made; none for a refusal no line is behind.</summary>
    public int? KeptAt { get; init; }

    /// <summary>What of the edit the form's layout did not take, said beside what is written.</summary>
    public Words? Noted { get; init; }

    public IReadOnlyList<string> Measures { get; init; } = [];

    public bool LaysOut { get; init; }

    public IReadOnlyList<DesignResourceChange> Resources { get; init; } = [];

    /// <summary>What methods of the class are to say they handle from now on, and no longer.</summary>
    public IReadOnlyList<FormHandled> Handles { get; init; } = [];

    public IReadOnlyList<FormHandled> Drops { get; init; } = [];
}

/// <summary>What an edit of a design came to: why it was not made (null once written), the component to choose after it, and
/// the handler a hook hooked.</summary>
public sealed record DesignEdited(Words? Refused, string? Chosen, string? Handler = null)
{
    /// <summary>The file and line (from 0) that kept it from being made, to go to; none where none did.</summary>
    public (string File, int Line)? Place { get; init; }

    /// <summary>Whether it was refused for what may pass, the designer not running or a file not written, rather than for what
    /// it asks, which is refused as often as it is asked.</summary>
    public bool MayPass { get; init; }

    /// <summary>Whether nothing more is to be said or chosen for it: it went with the edit before it that failed, whose reason
    /// is said, or asked again for what that one had done.</summary>
    public bool Passed { get; init; }

    /// <summary>What of the edit the form's layout did not take, for one written all the same.</summary>
    public Words? Noted { get; init; }

    /// <summary>All the components to choose after it, the last of them <see cref="Chosen"/>; none where that is the only one.</summary>
    public IReadOnlyList<string> Together { get; init; } = [];
}

/// <summary>What a form's project says, from the projects the window held as it was asked, each read off the window's thread:
/// the assembly its last build made (null for none), the reference assembly of the Windows Forms it is compiled against (null
/// where it is not known, or not yet), the namespaces its global usings bring (none where its build wrote none
/// yet), and whether its code annotates nullability.</summary>
public sealed record FormProject(Func<FormFiles, string?> Built, Func<FormFiles, Task<string?>> Forms, Func<FormFiles, IReadOnlyList<string>> Usings, Func<FormFiles, bool> Nullable)
{
    /// <summary>The project's assembly's name and the classes its own files declare, as they stand; none where the form is in no
    /// project.</summary>
    public Func<FormFiles, (string Assembly, IReadOnlyList<DeclaredClass> Classes)?>? Declares { get; init; }

    /// <summary>The files that declare the form's class, or one of the project's it derives from, each with that class.</summary>
    public Func<FormFiles, IReadOnlyList<(string File, string Class)>>? Parts { get; init; }

    /// <summary>The namespace its project puts every class of its in without its files' saying so; none but in Visual Basic.</summary>
    public Func<FormFiles, string?>? Root { get; init; }

    /// <summary>The file that names the licensed controls a .NET Framework project's build takes licences of (licenses.licx), there or to be
    /// made; none for any other project, whose build takes none.</summary>
    public Func<FormFiles, string?>? Licences { get; init; }

    /// <summary>The folders of the libraries its project references by their files that hold licence files (.lic), which the controls of
    /// those libraries look for there as they are designed.</summary>
    public Func<FormFiles, IReadOnlyList<string>>? LicensedFrom { get; init; }
}
