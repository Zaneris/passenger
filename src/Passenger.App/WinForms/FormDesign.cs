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
/// statement (at its line), or why nothing is drawn. The designer runs only on Windows, where Windows Forms draws, and only
/// for a trusted folder, as it runs the project's code; it rests while the design is not shown. A UI-thread object.</summary>
public sealed class FormDesign : Editors.IRestingView, IDisposable
{
    /// <summary>The namespaces a Windows Forms project's code reads names in when it says none of its own: the SDK's implicit
    /// usings for one.</summary>
    public static readonly IReadOnlyList<string> ImplicitUsings =
        ["System", "System.Collections.Generic", "System.Drawing", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks", "System.Windows.Forms"];

    private readonly Func<string, TextSnapshot?> texts;
    private readonly Func<FormProject> project;

    /// <summary>The window's waits held while the designer draws what it was sent.</summary>
    private readonly AnswerHold drawing = new();
    private FormDesignHost? host;

    /// <summary>The build the designer was last started on, as its project named it then; null for none.</summary>
    private string? startedOn;

    private string? inspected;
    private int sequence;
    private int starts;
    private bool resting;
    private bool disposed;
    private bool listed;

    /// <summary>Whether the last designer ended by itself, so the next edit or build starts another.</summary>
    private bool lapsed;

    /// <summary>The newest request sent, by its sequence: an older one ready after it never takes its place.</summary>
    private int lastSent;

    /// <summary>The edit the designer is making, by its request's sequence, answered when its reply or a later one comes.</summary>
    private (int Sequence, TaskCompletionSource<FormDesignReply?> Answer)? editing;

    /// <summary>The trial layouts asked (<see cref="TrialAsync"/>), by their requests' sequences, answered with their boxes.</summary>
    private readonly Dictionary<int, TaskCompletionSource<FormDesignReply?>> trials = [];

    /// <summary>How the Toolbox makes a new one of each kind the model does not make itself, by the kind as the Toolbox names
    /// it, and how a collection's editor makes an item the model does not make itself (<see cref="ItemKey"/>), asked of the
    /// drawing once each is first added (none where its item made none); forgotten as the Toolbox lists its items again.</summary>
    private readonly Dictionary<string, ToolboxMaking?> templates = new(StringComparer.Ordinal);

    /// <summary>What a localizable form's .resx keeps of each kind, by the kind as the form's code names it (its base's empty),
    /// asked of the drawing as each is first needed (none where it made none); forgotten as the Toolbox lists its items again.</summary>
    private readonly Dictionary<string, LocalizedKind?> localized = new(StringComparer.Ordinal);

    /// <summary>What each request sent read, by its sequence, so an answer's notes are placed at their lines.</summary>
    private readonly Dictionary<int, (TextSnapshot Text, DesignerSource Source)> sent = [];

    /// <param name="texts">A file's text as the editor has it, else as on disk; null for one not there.</param>
    /// <param name="project">What the form's project says as the window holds it now, asked on the window's thread and read off it.</param>
    public FormDesign(FormFiles files, Func<string, TextSnapshot?> texts, Func<FormProject> project)
    {
        Files = files;
        this.texts = texts;
        this.project = project;
    }

    /// <summary>The component whose properties and events the designer lists with each frame (the root's empty); none for none.</summary>
    public string? Inspected => inspected;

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

    /// <summary>Lists a component's properties and events from the next frame on (none: none's), asking for one now.</summary>
    public void Inspect(string? field)
    {
        UiThread.Check();
        if (field == inspected)
        {
            return;
        }
        inspected = field;
        Properties = [];
        Events = [];
        Changed?.Invoke(this, EventArgs.Empty);
        IdeErrors.Observe(UpdateAsync());
    }

    public FormFiles Files { get; }

    /// <summary>The frame, its status, its error, its components or its notes changed; raised on the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>The last frame drawn: its pixels, one a unit of the code.</summary>
    public Bitmap? Frame { get; private set; }

    /// <summary>Each component of the last frame, parents before what they hold, those in the tray last.</summary>
    public IReadOnlyList<DesignedBox> Components { get; private set; } = [];

    /// <summary>What the design is doing, or why it shows nothing.</summary>
    public Words Status { get; private set; } = FormWords.Starting;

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

    /// <summary>The Toolbox's items as the designer listed them from the project's build; none until it has.</summary>
    public IReadOnlyList<ToolboxEntry> Toolbox { get; private set; } = [];

    /// <summary>The Toolbox's items changed; raised on the UI thread.</summary>
    public event EventHandler? ToolboxChanged;

    /// <summary>Whether the last edit was made by the design's model (<see cref="FormEdits"/>), rather than the drawing's designer.</summary>
    public bool LastEditModelled { get; private set; }

    /// <summary>Whether an edit is being made, which the next waits for.</summary>
    public bool Editing => editing is not null;

    /// <summary>The designer started on the project's newest build, once the folder is trusted, on Windows; or says why not.</summary>
    public async Task StartAsync()
    {
        UiThread.Check();
        int start = ++starts;
        lapsed = false;
        if (!OperatingSystem.IsWindows())
        {
            Say(Refusals.FormsDrawOnWindows);
            return;
        }
        if (!WorkspaceTrust.Trusts(Files.Designer))
        {
            Say(Refusals.Untrusted);
            return;
        }
        FormFiles files = Files;
        FormProject now = project();
        string? assembly = await BackgroundWork.Run(() => now.Built(files));
        if (disposed || resting || start != starts)
        {
            return;
        }
        FormDesignHost? started = await FormDesignHost.StartAsync(Path.GetFileName(files.Code), assembly, Say, Answered, Ended);
        if (disposed || resting || start != starts)
        {
            started?.Dispose();
            return;
        }
        host = started;
        startedOn = assembly;
        listed = false;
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
        string? started = startedOn;
        if (await BackgroundWork.Run(() => Outdated(started, running.Build, now.Built(files))) && host == running)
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
        if (disposed || resting || host is null || editing is not null)
        {
            return;
        }
        if (texts(Files.Designer) is not { } designer || texts(Files.Code) is not { } code)
        {
            Say(FormWords.CannotRead(Words.Verbatim(Path.GetFileName(Files.Designer)), Words.Verbatim(Path.GetFileName(Files.Code))));
            return;
        }
        // An edit begun while this was read is answered first, and asks again as it ends.
        if (await RequestAsync(null) is { } request && editing is null)
        {
            Send(request);
        }
    }

    /// <summary>Sends a request, unless one read after it was sent already, which the designer's answer would wait behind.</summary>
    private void Send(FormDesignRequest request)
    {
        if (host is not null && request.Sequence > lastSent)
        {
            lastSent = request.Sequence;
            drawing.Hold();
            host.Send(request);
        }
    }

    /// <summary>A request of the designer code as it stands, read off the window's thread, with an edit to make of it; null,
    /// said in the pane, where the files no longer give the class its code.</summary>
    private async Task<FormDesignRequest?> RequestAsync(DesignEdit? edit, string? trial = null, string? making = null, IReadOnlyList<string>? localizing = null,
        string? describing = null, DesignItem? itemMaking = null)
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
        bool written = asksWritten && edit is null && trial is null;
        string? inspect = trial is null ? inspected : describing;
        FormProject now = project();
        FormDesignRequest? request = await BackgroundWork.Run(() =>
        {
            IReadOnlyList<string> global = now.Usings(files);
            bool annotated = now.Nullable(files);
            if (DesignerCode.Read(trial ?? designer.ToString(), files.Class) is not { } source)
            {
                return null;
            }
            (string Base, IReadOnlyList<string> Usings)? based = DesignerCode.BaseOf(code.ToString(), files.Class) ?? DesignerCode.BaseOf(designer.ToString(), files.Class);
            if (trial is null)
            {
                lock (sent)
                {
                    sent[asked] = (designer, source);
                }
            }
            return new FormDesignRequest
            {
                Sequence = asked,
                Class = files.Class,
                Base = based?.Base,
                Usings = [.. source.Usings, .. based?.Usings ?? [], .. global.Count > 0 ? global : ImplicitUsings],
                Fields = source.Fields,
                Statements = source.Statements,
                Edit = edit,
                Qualified = source.Layout.Qualified,
                Toolbox = toolbox,
                Inspect = inspect,
                Nullable = annotated,
                ResourcesPath = files.Resources,
                Resources = resources,
                Cultures = cultures,
                Language = language,
                Written = written,
                Trial = trial is not null,
                Making = making,
                Localizing = localizing,
                MakingItem = itemMaking,
            };
        });
        if (request is null)
        {
            Say(FormWords.NoInitialize(Words.Verbatim(Path.GetFileName(Files.Designer)), Words.Verbatim(Files.Class)));
        }
        return request;
    }

    /// <summary>An edit made on the surface and written into the designer file as one command of global Undo, named
    /// <paramref name="name"/>, through <paramref name="write"/> (null once written, else why not); what to choose after it, or
    /// why it was not made: the designer not running, an edit under way, the file changed while the designer worked.</summary>
    public async Task<DesignEdited> EditAsync(DesignEdit edit, Words name, Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> write)
    {
        UiThread.Check();
        if (disposed || resting || host is null)
        {
            return new DesignEdited(Status, null);
        }
        if (editing is not null)
        {
            return new DesignEdited(Refusals.DesignerBusy, null);
        }
        if (WhyNotAdded is { } unadded && edit.Kind is DesignEditKinds.Add or DesignEditKinds.Paste or DesignEditKinds.AddItem)
        {
            return new DesignEdited(unadded, null);
        }
        // Held from before the request is read, so no redraw or other edit is sent meanwhile.
        TaskCompletionSource<FormDesignReply?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        editing = (int.MaxValue, answer);
        LastEditModelled = false;
        if (await ModelEditAsync(edit, name, write) is { } modelled)
        {
            LastEditModelled = modelled.Refused is null;
            editing = null;
            IdeErrors.Observe(UpdateAsync());
            return modelled;
        }
        // A paste is the model's alone: the drawing's designer pastes nothing.
        if (edit.Kind == DesignEditKinds.Paste)
        {
            editing = null;
            return new DesignEdited(edit.Text is { } copied && DesignerCode.Designed(copied).Contains(FormEdits.Copies) ? Refusals.NotCopiedOrPasted : Refusals.NothingCopied, null);
        }
        if (await RequestAsync(edit) is not { } request || host is null || answer.Task.IsCompleted)
        {
            editing = null;
            return new DesignEdited(Status, null);
        }
        editing = (request.Sequence, answer);
        Send(request);
        FormDesignReply? reply = await answer.Task;
        editing = null;
        DesignEdited made = await WrittenAsync(request, reply, name, write);
        IdeErrors.Observe(UpdateAsync());
        return made;
    }

    /// <summary>The form a designer code would make, laid out by the drawing's designer and drawn nowhere: each component's
    /// box, which the sizes Windows Forms measures (an auto-sized control's) are read from, how a new one of the Toolbox
    /// kind <paramref name="making"/> names is made (or a new item <paramref name="itemMaking"/> names), what a localizable
    /// form's .resx keeps of each kind <paramref name="localizing"/> names, and the properties and events of the component
    /// <paramref name="describing"/> names as the Properties window lists them; null where it lays out none.</summary>
    private async Task<FormDesignReply?> TrialAsync(string designer, string? making = null, IReadOnlyList<string>? localizing = null, string? describing = null,
        DesignItem? itemMaking = null)
    {
        if (host is null || await RequestAsync(null, designer, making, localizing, describing, itemMaking) is not { } request || host is null)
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

    /// <summary>A control and what it holds as their designer code (<see cref="FormEdits.Copied"/>), read off the window's
    /// thread from the designer code as it stands; null where the model copies none of it.</summary>
    public async Task<string?> CopiedAsync(string component)
    {
        UiThread.Check();
        if (texts(Files.Designer)?.ToString() is not { } designer)
        {
            return null;
        }
        string cls = Files.Class;
        return await BackgroundWork.Run(() => DesignerCode.Read(designer, cls) is { } source
            ? FormEdits.Copied(new FormModel(source.Statements, source.Fields, source.Layout.Qualified), component)
            : null);
    }

    /// <summary>An edit the design's model makes as the classic designer would (<see cref="FormEdits"/>), read and made off the
    /// window's thread and written into the designer file where it still stands as read, a handler it hooks declared in the
    /// form's code where that declares none, all one command of Undo; null where the model leaves it to the drawing's designer.</summary>
    private async Task<DesignEdited?> ModelEditAsync(DesignEdit edit, Words name, Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> write)
    {
        if (texts(Files.Designer) is not { } designer)
        {
            return null;
        }
        FormFiles files = Files;
        string was = designer.ToString();
        string? resx = texts(files.Resources)?.ToString();
        // A localizable form is edited as the plain form it stands for in its language, then written back localized.
        if (FormLocalization.IsLocalizable(resx) || edit is { Kind: DesignEditKinds.Set, Components: [""], Member: Localizing })
        {
            return await LocalizedEditAsync(edit, name, write, was, resx);
        }
        if (await MadeAsync(edit, was) is not { } made)
        {
            return null;
        }
        List<XamlFileChange> changes = [];
        if (made.Changes.Count > 0)
        {
            changes.Add(new XamlFileChange(files.Designer, now => now == was ? DesignerWriter.Edits(now, made.Source, made.Changes) : []));
        }
        changes.AddRange(Declared(made));
        changes.AddRange(Resourced(files, made.Resources, Newline(was)));
        return await WrittenAsync(made, changes, name, write);
    }

    /// <summary>What an edit of the model came to once its changes are known: written as one command of Undo, else nothing to
    /// write but a handler hooked already, else nothing changed.</summary>
    private static async Task<DesignEdited> WrittenAsync(ModelEdit made, IReadOnlyList<XamlFileChange> changes, Words name, Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> write)
    {
        if (changes.Count == 0)
        {
            return made.Handler is { } hooked ? new DesignEdited(null, made.Chosen, hooked.Method) : new DesignEdited(Refusals.DesignChangesNothing, null);
        }
        return new DesignEdited(await write(name, changes), made.Chosen, made.Handler?.Method);
    }

    /// <summary>A handler an edit hooked that the form's code does not declare yet, declared at the end of its class there.</summary>
    private IEnumerable<XamlFileChange> Declared(ModelEdit made)
    {
        FormFiles files = Files;
        if (made.Handler is (string method, string declaration) && !PathNames.Same(files.Code, files.Designer) && texts(files.Code)?.ToString() is { } code
            && DesignerCode.MethodOf(code, files.Class, method) is null)
        {
            string cls = files.Class;
            yield return new XamlFileChange(files.Code, now => DesignerCode.MethodOf(now, cls, method) is null && DesignerWriter.Handler(now, cls, declaration) is { } declared ? [declared] : []);
        }
    }

    /// <summary>An edit the model makes of a plain form's designer code (<paramref name="was"/>), off the window's thread, what
    /// Windows Forms lays out laid out by a trial of the drawing and the edit made again at the bounds measured; null where the
    /// model leaves it to the drawing's designer.</summary>
    private async Task<ModelEdit?> MadeAsync(DesignEdit edit, string was)
    {
        FormFiles files = Files;
        IReadOnlyList<DesignedBox> drawn = Components;
        Inspection? listed = inspected is { } field ? new Inspection(field, Properties, Events) : null;
        string? code = PathNames.Same(files.Code, files.Designer) ? null : texts(files.Code)?.ToString();
        FormProject now = project();
        IReadOnlyCollection<string> usings = await BackgroundWork.Run(() => UsingsOf(now, files, was, code));
        // A hook of a component whose events are not listed (a double click's): one hooked already is the code's to say, else
        // the component's events are read first, as the Properties window lists them.
        if (edit is { Kind: DesignEditKinds.Hook, Components: [var hooked], Member: { } raised }
            && (listed is not { } shown || shown.Field != hooked || shown.Events.All(e => e.Name != raised)))
        {
            if (await BackgroundWork.Run(() => HookedAlready(was, code, files.Class, hooked, raised, edit.Text)) is { } answered)
            {
                return answered;
            }
            listed = await TrialAsync(was, describing: hooked) is { Events: { } events } described ? new Inspection(hooked, described.Properties ?? [], events) : listed;
        }
        // A kind the model makes only as the Toolbox makes one is asked of the drawing as it is first added; an item it makes only
        // as its collection's editor makes one, likewise.
        if (edit is { Kind: DesignEditKinds.Add, Type: { } typed } && FormKinds.Named(typed) is null && !templates.ContainsKey(typed) && await TrialAsync(was, typed) is { } asked)
        {
            templates[typed] = asked.Making;
        }
        if (edit is { Kind: DesignEditKinds.AddItem, Type: { } item, Components: [var owner], Member: { } collection } && !FormEdits.MakesItem(item.Split(',')[0].Trim())
            && ItemKey(owner, collection, item) is var key && !templates.ContainsKey(key) && await TrialAsync(was, making: null, itemMaking: new DesignItem(owner, collection, item)) is { } itemAsked)
        {
            templates[key] = itemAsked.Making;
        }
        Dictionary<string, ToolboxMaking?> toolbox = new(templates, StringComparer.Ordinal);
        if (await BackgroundWork.Run(() => Modelled(was, files.Class, edit, drawn, listed, CultureInfo.CurrentCulture, usings, toolbox, null)) is not { } made)
        {
            return null;
        }
        if (made.Measures.Count == 0 && !made.LaysOut)
        {
            return made;
        }
        // What Windows Forms lays out is laid out by the drawing as the edit would make it, and made again at the bounds measured.
        string trial = TextEdit.Applied(was, DesignerWriter.Edits(was, made.Source, made.Changes));
        if (await TrialAsync(trial) is not { Components: { } laid })
        {
            return null;
        }
        IReadOnlyDictionary<string, DesignBounds> measured = Bounds(laid);
        return made.Measures.Any(m => !measured.ContainsKey(m)) ? null
            : await BackgroundWork.Run(() => Modelled(was, files.Class, edit, drawn, listed, CultureInfo.CurrentCulture, usings, toolbox, laid));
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
        string cls = files.Class;
        bool localizable = FormLocalization.IsLocalizable(resx);
        string? culture = localizable ? designedIn : null;
        if (DesignerCode.Read(was, cls) is not { } source)
        {
            return null;
        }
        IReadOnlyDictionary<string, ResxValue> neutral = FormLocalization.Values(resx);
        IReadOnlyDictionary<string, ResxValue> spoken = FormLocalization.Values(culture is null ? null : texts(files.ResourcesOf(culture))?.ToString());
        string newline = Newline(was);
        if (culture is not null && edit is { Kind: DesignEditKinds.Reset, Components: [var reset], Member: { } member })
        {
            IReadOnlyList<DesignResourceChange> unspoken = FormLocalization.Unspoken(spoken, culture, reset, member);
            return unspoken.Count == 0 ? new DesignEdited(Refusals.DesignChangesNothing, null) : new DesignEdited(await write(name, [.. Resourced(files, unspoken, newline)]), reset);
        }
        FormModel model = new(source.Statements, source.Fields, source.Layout.Qualified);
        if (!await KnowsKindsAsync(was, FormLocalization.KindsOf(model)))
        {
            return null;
        }
        bool making = edit is { Kind: DesignEditKinds.Set, Components: [""], Member: Localizing };
        Dictionary<string, LocalizedKind?> known = new(localized, StringComparer.Ordinal);
        // Read in the language designed in; as it stops being localizable, in its default one.
        IReadOnlyDictionary<string, ResxValue> values = making ? neutral : FormLocalization.Overlaid(neutral, spoken);
        string? plain = !localizable ? was
            : await BackgroundWork.Run(() => FormLocalization.Expanded(model, values, k => known.GetValueOrDefault(k)) is { } expanded ? Rewritten(was, source, expanded) : null);
        if (plain is null)
        {
            return null;
        }
        if (making && bool.TryParse(edit.Text, out bool truth) && truth == localizable)
        {
            return new DesignEdited(Refusals.DesignChangesNothing, null);
        }
        if (making && localizable)
        {
            FormModel unlocalized = await BackgroundWork.Run(() => DesignerCode.Read(plain, cls) is { } read ? new FormModel(read.Statements, read.Fields, read.Layout.Qualified) : model);
            return new DesignEdited(await write(name, [Whole(files.Designer, was, plain), .. Resourced(files, FormLocalization.Unlocalized(unlocalized, neutral), newline)]), string.Empty);
        }
        if ((making ? new ModelEdit(source, [], string.Empty, null) : await MadeAsync(edit, plain)) is not { } made
            || DesignerCode.Read(TextEdit.Applied(plain, DesignerWriter.Edits(plain, made.Source, made.Changes)), cls) is not { } edited)
        {
            return null;
        }
        string after = TextEdit.Applied(plain, DesignerWriter.Edits(plain, made.Source, made.Changes));
        FormModel madePlain = new(edited.Statements, edited.Fields, edited.Layout.Qualified);
        if (!await KnowsKindsAsync(was, FormLocalization.KindsOf(madePlain)))
        {
            return null;
        }
        Dictionary<string, LocalizedKind?> kinds = new(localized, StringComparer.Ordinal);
        (string Text, IReadOnlyList<DesignResourceChange> Resources)? written = await BackgroundWork.Run(() =>
            FormLocalization.Collapsed(madePlain, cls, neutral, spoken, culture, k => kinds.GetValueOrDefault(k)) is { } collapsed && Rewritten(after, edited, collapsed.Statements) is { } text
                ? (text, collapsed.Resources) : ((string, IReadOnlyList<DesignResourceChange>)?)null);
        if (written is not var (localizedText, localizedResources))
        {
            return null;
        }
        // In another language a picture's bytes are that language's own.
        IEnumerable<DesignResourceChange> own = made.Resources.Select(r => culture is not null && r.Kind == "data" && Localizes(madePlain, kinds, r.Name) ? r with { Culture = culture } : r);
        List<XamlFileChange> changes = localizedText == was ? [] : [Whole(files.Designer, was, localizedText)];
        changes.AddRange(Declared(made));
        changes.AddRange(Resourced(files, [.. own, .. localizedResources], newline));
        return await WrittenAsync(made, changes, name, write);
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
        new FormModel(statements, source.Fields, source.Layout.Qualified).Code.Body(statements) is { } lines ? TextEdit.Applied(text, [DesignerWriter.Body(text, source, lines)]) : null;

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
    /// component to choose after it and a handler it hooks with its declaration; null where the model leaves it to the
    /// drawing's designer. A resize is placed in its control's holder by the client area the drawing gives it; a property's
    /// or an event's edit reads them as listed for the component inspected (<paramref name="listed"/>), a value typed in the
    /// person's culture.</summary>
    internal static ModelEdit? Modelled(string text, string cls, DesignEdit edit, IReadOnlyList<DesignedBox> drawn, Inspection? listed, CultureInfo culture,
        IReadOnlyCollection<string> usings, IReadOnlyDictionary<string, ToolboxMaking?> toolbox, IReadOnlyList<DesignedBox>? laid)
    {
        ModelEdit? made = ModelledAlone(text, cls, edit, drawn, listed, culture, usings, toolbox, laid);
        // A design's own property (a field's access, a member made a local) leaves the order Windows Forms meets fields in.
        bool designed = listed?.Properties.FirstOrDefault(p => p.Name == edit.Member)?.DesignOnly == true;
        return made is { Changes.Count: > 0 } && edit.Kind is DesignEditKinds.Set or DesignEditKinds.Reset or DesignEditKinds.Move && !designed ? Remet(text, cls, made) : made;
    }

    /// <summary>A value's edit or a move with the fields Windows Forms then meets in another order declared again where it meets
    /// them (a control given a context menu meets the menu as it is written, a flow's controls in their order).</summary>
    private static ModelEdit Remet(string text, string cls, ModelEdit made) =>
        DesignerCode.Read(TextEdit.Applied(text, DesignerWriter.Edits(text, made.Source, made.Changes)), cls) is { } now
            ? made with { Changes = [.. made.Changes, .. FormEdits.Remet(new FormModel(made.Source.Statements, made.Source.Fields, made.Source.Layout.Qualified), now.Statements)] }
            : made;

    private static ModelEdit? ModelledAlone(string text, string cls, DesignEdit edit, IReadOnlyList<DesignedBox> drawn, Inspection? listed, CultureInfo culture,
        IReadOnlyCollection<string> usings, IReadOnlyDictionary<string, ToolboxMaking?> toolbox, IReadOnlyList<DesignedBox>? laid)
    {
        if (DesignerCode.Read(text, cls) is not { } source)
        {
            return null;
        }
        FormModel model = new(source.Statements, source.Fields, source.Layout.Qualified);
        IReadOnlyDictionary<string, DesignBounds>? measured = laid is null ? null : Bounds(laid);
        Func<string, string> spell = FormKinds.Spelling(source.Layout.Qualified, usings);
        ModelEdit Laid(FormEdited made) => FormDesign.Laid(source, model, made, drawn, laid, spell);
        if (edit.Kind == DesignEditKinds.Paste)
        {
            string holder = edit.Parent ?? string.Empty;
            return edit.Text is { } copied && DesignerCode.Read(copied, FormEdits.Copies) is { } copy && drawn.FirstOrDefault(b => b.Field == holder) is { ClientWidth: { } width, ClientHeight: { } height }
                && FormEdits.Pasted(model, new FormModel(copy.Statements, copy.Fields, copy.Layout.Qualified), holder, ((int)width, (int)height)) is { } pasted
                ? new ModelEdit(source, pasted.Changes, pasted.Name, null)
                : null;
        }
        if (edit.Kind == DesignEditKinds.Add)
        {
            return edit.Type is { } typed && PlaceOf(edit, drawn) is { } place && Added(model, cls, typed, place, drawn, toolbox, spell, measured) is { } added
                ? Laid(added)
                : null;
        }
        if (edit is { Kind: DesignEditKinds.AddItem, Components: [var owner], Member: { } collection, Type: { } item })
        {
            string type = item.Split(',')[0].Trim();
            FormEdited? added = FormEdits.MakesItem(type) ? FormEdits.AddItem(model, owner, collection, type, spell, measured)
                : toolbox.GetValueOrDefault(ItemKey(owner, collection, item)) is { } making && DesignerCode.Read(FormEdits.TemplateText(making), FormEdits.Template) is { } template
                    ? FormEdits.AddItemMade(model, owner, collection, type.Replace('+', '.'), new FormModel(template.Statements, template.Fields, template.Layout.Qualified), making.Resources,
                        spell, measured)
                    : null;
            return added is null ? null : Laid(added);
        }
        if (edit is { Kind: DesignEditKinds.Delete, Components: [_, ..] })
        {
            return FormEdits.Delete(model, edit.Components) is { } taken ? Laid(taken) : null;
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
            return FormEdits.Designed(model, designing, designOnly, designedTo) is { } designed ? Laid(designed) : null;
        }
        if (edit is { Kind: DesignEditKinds.Reset, Components: [var reset], Member: { } member } && listed?.Field == reset
            && (listed.Properties.FirstOrDefault(p => p.Name == member) ?? InPlace(listed.Properties, member)) is { DesignOnly: false, Shown: null })
        {
            return FormEdits.Reset(model, reset, member) is { } unset ? Laid(unset with { LaysOut = FormEdits.Lays(model, reset, member) }) : null;
        }
        // A value Windows Forms lays out by is laid out by the drawing, a control's size taking what the layout made of it.
        if (edit is { Kind: DesignEditKinds.Set, Components: [var set], Member: { } setting } && listed?.Field == set && Given(model, set, edit, listed, culture) is { } setTo)
        {
            string whole = setting.Split('.')[0];
            if (!FormEdits.Lays(model, set, whole))
            {
                return new ModelEdit(source, setTo, set, null);
            }
            IReadOnlyList<DesignerChange> asked = measured is not null && whole == "Size" && set.Length > 0 ? [.. setTo.Where(c => c.At != model.SetAt(set, "Size"))] : setTo;
            return Laid(new FormEdited(asked, set) { LaysOut = true });
        }
        if (edit is { Kind: DesignEditKinds.Picture, Components: [var pictured], Member: { } property, Text: { } file } && listed?.Field == pictured
            && listed.Properties.FirstOrDefault(p => p.Name == property) is { } given && Bytes(file) is { } bytes)
        {
            return FormEdits.Picture(model, cls, pictured, given, bytes) is { } kept ? Laid(kept) : null;
        }
        // A control a layout panel places is moved in its panel's order or cells, which the drawing lays out.
        if (edit is { Kind: DesignEditKinds.Move, Parent: null, Components: [var arranged] }
            && FormEdits.Rearranged(model, arranged, edit.X, edit.Y, Bounds(drawn), CellsOf(model, drawn, model.ParentOf(arranged))) is { } rearranged)
        {
            return Laid(rearranged);
        }
        if (edit is { Kind: DesignEditKinds.Resize, Components: [var sized] })
        {
            return Resized(model, sized, edit, drawn, measured is not null) is { } resized ? Laid(resized) : null;
        }
        if (edit is { Kind: DesignEditKinds.Move, Parent: not null, Components: [var moving] })
        {
            return MovedInto(model, moving, edit, drawn, measured) is { } into ? Laid(into) : null;
        }
        string? first = edit.Components is [var named, ..] ? named : null;
        (string Method, string Declaration)? handler = null;
        IReadOnlyList<DesignerChange>? changes = (edit.Kind, edit.Components) switch
        {
            (DesignEditKinds.Move, _) when edit.Parent is null => FormEdits.Move(model, edit.Components, edit.X, edit.Y),
            (DesignEditKinds.Front or DesignEditKinds.Back, [var ordered]) => FormEdits.Order(model, ordered, edit.Kind == DesignEditKinds.Front),
            (DesignEditKinds.Order, [var moved]) => FormEdits.OrderItem(model, moved, edit.X),
            (DesignEditKinds.Hook, [var hooked]) when listed?.Field == hooked => Hooked(model, cls, hooked, edit, listed, out handler),
            (DesignEditKinds.Unhook, [var unhooked]) when edit.Member is { } raised => FormEdits.Unhook(model, unhooked, raised),
            (DesignEditKinds.Items, [var listing]) when listed?.Field == listing && edit.Member is { } items && listed.Properties.Any(p => p is { Lines: not null } && p.Name == items)
                => FormEdits.Items(model, listing, items, edit.Text ?? string.Empty),
            _ => null,
        };
        if (changes is null)
        {
            return null;
        }
        return new ModelEdit(source, changes, first, handler);
    }

    /// <summary>The key an item's template is kept by among the kinds' (<see cref="templates"/>): its collection's and its type's.</summary>
    private static string ItemKey(string owner, string collection, string type) => $"{owner}.{collection}:{type}";

    /// <summary>A file's bytes as they stand; none where the file cannot be read, which the drawing's designer then says.</summary>
    private static byte[]? Bytes(string file)
    {
        try
        {
            return File.ReadAllBytes(file);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>A Toolbox item's new component added where it goes: a kind the model makes itself (<see cref="FormKinds"/>), else
    /// as the Toolbox makes one (<paramref name="toolbox"/>, by the kind, <see cref="ToolboxMaking"/>); null where neither is.</summary>
    private static FormEdited? Added(FormModel model, string cls, string typed, (string Holder, int X, int Y) place, IReadOnlyList<DesignedBox> drawn,
        IReadOnlyDictionary<string, ToolboxMaking?> toolbox,
        Func<string, string> spell, IReadOnlyDictionary<string, DesignBounds>? measured)
    {
        string type = typed.Split(',')[0].Trim().Replace('+', '.');
        (IReadOnlyList<int>, IReadOnlyList<int>)? cells = CellsOf(model, drawn, place.Holder);
        if (FormKinds.Named(typed) is { } kind)
        {
            return FormEdits.Add(model, kind, place.Holder, place.X, place.Y, spell, measured, cells);
        }
        return toolbox.GetValueOrDefault(typed) is { } making && DesignerCode.Read(FormEdits.TemplateText(making), FormEdits.Template) is { } template
            ? FormEdits.AddMade(model, type, new FormModel(template.Statements, template.Fields, template.Layout.Qualified), making.Resources, cls, place.Holder, place.X, place.Y, spell,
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

    /// <summary>Where a Toolbox item goes: the container chosen, at its client area's corner, or the front-most container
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

    /// <summary>The namespaces the form's code reads names in: its file's usings, its code file's and the project's global
    /// ones (the SDK's implicit ones where its build wrote none), and the form's own namespace and those around it, whose types
    /// (the project's own components) it names alone. Read off the window's thread.</summary>
    private static IReadOnlyCollection<string> UsingsOf(FormProject project, FormFiles files, string designer, string? code)
    {
        IReadOnlyList<string> global = project.Usings(files);
        IReadOnlyList<string> own = DesignerCode.Read(designer, files.Class)?.Usings ?? [];
        IReadOnlyList<string> based = (code is null ? null : DesignerCode.BaseOf(code, files.Class))?.Usings ?? [];
        List<string> around = [];
        string space = files.Class.Split('+')[0];
        while (space.LastIndexOf('.') is > 0 and var dot)
        {
            space = space[..dot];
            around.Add(space);
        }
        return new HashSet<string>([.. own, .. based, .. global.Count > 0 ? global : ImplicitUsings, .. around], StringComparer.Ordinal);
    }

    /// <summary>A property given the value typed, whole or a part of it (a Location's X), as the model writes it.</summary>
    private static IReadOnlyList<DesignerChange>? Given(FormModel model, string component, DesignEdit edit, Inspection listed, CultureInfo culture)
    {
        if (edit.Member is not { } member || edit.Text is not { } text)
        {
            return null;
        }
        int dot = member.IndexOf('.');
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

    /// <summary>A handler hooked to an event: the one named, else the one hooked, else the designer's name for it (the
    /// component's, the form's class's for the form, and the event's), declared as the event's delegate takes it.</summary>
    private static IReadOnlyList<DesignerChange>? Hooked(FormModel model, string cls, string component, DesignEdit edit, Inspection listed, out (string Method, string Declaration)? handler)
    {
        handler = null;
        if (edit.Member is not { } raised || listed.Events.FirstOrDefault(e => e.Name == raised) is not { Returns: { } returns, Parameters: { } parameters } hooked)
        {
            return null;
        }
        string owner = component.Length == 0 ? cls[(cls.LastIndexOfAny(['.', '+']) + 1)..] : component[(component.LastIndexOf('.') + 1)..];
        string method = edit.Text is { Length: > 0 } named ? named : FormEdits.HandlerOf(model, component, raised) ?? $"{owner}_{raised}";
        handler = (method, $"private {returns} {method}({parameters})");
        return FormEdits.Hook(model, component, raised, method, hooked.Delegate);
    }

    /// <summary>A hook of an event the code hooks already, answered from the code alone: its handler, nothing changed, where no
    /// other handler is named and the form's code (<paramref name="code"/>, none where it is the designer file) declares it;
    /// null where the component's events are needed to hook it.</summary>
    private static ModelEdit? HookedAlready(string text, string? code, string cls, string component, string raised, string? named) =>
        DesignerCode.Read(text, cls) is { } source && FormEdits.HandlerOf(new FormModel(source.Statements, source.Fields, source.Layout.Qualified), component, raised) is { } method
            && (named is not { Length: > 0 } || named == method) && (code is null || DesignerCode.MethodOf(code, cls, method) is not null)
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

    /// <summary>An edit's answer written into the designer file, where the file is still as the edit read it.</summary>
    private async Task<DesignEdited> WrittenAsync(FormDesignRequest request, FormDesignReply? reply, Words name, Func<Words, IReadOnlyList<XamlFileChange>, Task<Words?>> write)
    {
        (TextSnapshot Text, DesignerSource Source)? read = null;
        lock (sent)
        {
            if (sent.Remove(request.Sequence, out (TextSnapshot, DesignerSource) asked))
            {
                read = asked;
            }
        }
        if (reply is null || read is not { } made)
        {
            return new DesignEdited(Refusals.DesignChangedMeanwhile, null);
        }
        if (reply.Kind == PreviewKinds.Error)
        {
            return new DesignEdited(reply.Message?.Said ?? Refusals.DesignChangesNothing, null);
        }
        string? chosen = reply.Chosen is [var first, ..] ? first : null;
        string? handler = reply.Handler is { } declared ? declared[(declared.LastIndexOf(' ', declared.IndexOf('(')) + 1)..declared.IndexOf('(')] : null;
        List<XamlFileChange> changes = [];
        if (reply.Changes is { Count: > 0 } lines)
        {
            string was = made.Text.ToString();
            changes.Add(new XamlFileChange(Files.Designer, now => now == was ? DesignerWriter.Edits(now, made.Source, lines) : []));
        }
        // A handler hooked that the form's code does not declare yet is declared at the end of its class there.
        if (reply.Handler is { } declaration && !PathNames.Same(Files.Code, Files.Designer) && texts(Files.Code)?.ToString() is { } code
            && DesignerCode.MethodOf(code, Files.Class, handler!) is null)
        {
            string cls = Files.Class;
            changes.Add(new XamlFileChange(Files.Code, now => DesignerCode.MethodOf(now, cls, handler!) is null && DesignerWriter.Handler(now, cls, declaration) is { } edit ? [edit] : []));
        }
        // What the form's .resx holds goes with its code: a file made whole where it had none, else each element written alone.
        foreach (DesignResourceFile whole in reply.ResourcesMade ?? [])
        {
            changes.Add(new XamlFileChange(Files.ResourcesOf(whole.Culture), null, whole.Text.ReplaceLineEndings(Newline(made.Text.ToString()))));
        }
        foreach (IGrouping<string, DesignResourceChange> culture in (reply.ResourceChanges ?? []).GroupBy(c => c.Culture))
        {
            if ((culture.Key.Length == 0 ? request.Resources : request.Cultures.GetValueOrDefault(culture.Key)) is { } resx)
            {
                List<DesignResourceChange> elements = [.. culture];
                changes.Add(new XamlFileChange(Files.ResourcesOf(culture.Key), now => now == resx ? [TextEdit.Between(now, ResourceFiles.WithElements(now, elements, Newline(now)))] : []));
            }
        }
        if (changes.Count == 0)
        {
            return handler is null ? new DesignEdited(Refusals.DesignChangesNothing, null) : new DesignEdited(null, chosen, handler);
        }
        return new DesignEdited(await write(name, changes), chosen, handler);
    }

    /// <summary>What an edit of the model writes in the form's .resx files, a culture's file at a time: its elements put in and
    /// taken out of a file there, a file made whole, as Windows Forms' resource writer makes one, where none is and the edit
    /// puts any in.</summary>
    private IEnumerable<XamlFileChange> Resourced(FormFiles files, IReadOnlyList<DesignResourceChange> resources, string newline)
    {
        foreach (IGrouping<string, DesignResourceChange> culture in resources.GroupBy(c => c.Culture))
        {
            string path = files.ResourcesOf(culture.Key);
            List<DesignResourceChange> elements = [.. culture];
            if (texts(path)?.ToString() is { } resx)
            {
                yield return new XamlFileChange(path, now => now == resx ? [TextEdit.Between(now, ResourceFiles.WithElements(now, elements, newline))] : []);
            }
            else if (elements.Any(e => e.Xml is not null))
            {
                yield return new XamlFileChange(path, null, ResourceFiles.WithElements(null, elements, newline));
            }
        }
    }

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
        if (trials.Remove(answer.Sequence, out TaskCompletionSource<FormDesignReply?>? trial))
        {
            drawing.Let();
            trial.TrySetResult(answer.Kind == PreviewKinds.Frame ? answer : null);
            return;
        }
        if (answer.Sequence >= lastSent)
        {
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
            localized.Clear();
            Toolbox = toolbox;
            ToolboxChanged?.Invoke(this, EventArgs.Empty);
        }
        if (editing is { } edit && answer.Sequence >= edit.Sequence)
        {
            // The edit's own answer, or a later one that took its place: either ends the wait, a refusal drawing nothing.
            edit.Answer.TrySetResult(answer.Sequence == edit.Sequence ? answer : null);
            if (answer.Kind == PreviewKinds.Error && answer.Sequence == edit.Sequence)
            {
                return;
            }
        }
        (TextSnapshot Text, DesignerSource Source)? read;
        lock (sent)
        {
            read = sent.TryGetValue(answer.Sequence, out (TextSnapshot, DesignerSource) found) ? found : null;
            foreach (int answered in sent.Keys.Where(k => k < answer.Sequence || k == answer.Sequence && editing?.Sequence != k).ToList())
            {
                sent.Remove(answered);
            }
        }
        switch (answer.Kind)
        {
            case PreviewKinds.Frame when answer.Png is { } png:
                using (MemoryStream bytes = new(png))
                {
                    Frame = new Bitmap(bytes);
                }
                Components = answer.Components ?? [];
                Properties = answer.Properties ?? [];
                Events = answer.Events ?? [];
                Notes = [.. (answer.Notes ?? []).Select(n => Placed(n, read))];
                Status = Notes.Count == 0 ? XamlWords.Live : FormWords.LiveNotDrawn(Notes.Count);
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

    /// <summary>A note as the pane says it: at its statement's line in the designer code as it was sent.</summary>
    private static Words Placed(DesignNote note, (TextSnapshot Text, DesignerSource Source)? read) =>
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
        host?.Dispose();
        host = null;
        editing?.Answer.TrySetResult(null);
        foreach (TaskCompletionSource<FormDesignReply?> trial in trials.Values)
        {
            trial.TrySetResult(null);
        }
        trials.Clear();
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

/// <summary>An edit the design's model made: the code it changes, the component to choose after it, a handler it hooks with its
/// declaration, the components whose bounds the drawing is to lay out before it is written (<see cref="DesignedBox.Laid"/>),
/// whether what its layout moves of the others is written too, and what it writes in the form's .resx files.</summary>
public sealed record ModelEdit(DesignerSource Source, IReadOnlyList<DesignerChange> Changes, string? Chosen, (string Method, string Declaration)? Handler)
{
    public IReadOnlyList<string> Measures { get; init; } = [];

    public bool LaysOut { get; init; }

    public IReadOnlyList<DesignResourceChange> Resources { get; init; } = [];
}

/// <summary>The component inspected, with its properties and events as listed, which an edit of one of them reads.</summary>
public sealed record Inspection(string Field, IReadOnlyList<DesignProperty> Properties, IReadOnlyList<DesignEvent> Events);

/// <summary>What an edit of a design came to: why it was not made (null once written), the component to choose after it, and
/// the handler a hook hooked.</summary>
public sealed record DesignEdited(Words? Refused, string? Chosen, string? Handler = null);

/// <summary>What a form's project says, from the projects the window held as it was asked, each read off the window's thread:
/// the assembly its last build made (null for none), the namespaces its global usings bring (none where its build wrote none
/// yet), and whether its code annotates nullability.</summary>
public sealed record FormProject(Func<FormFiles, string?> Built, Func<FormFiles, IReadOnlyList<string>> Usings, Func<FormFiles, bool> Nullable);
