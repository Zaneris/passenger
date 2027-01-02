using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.ComponentModel.Design.Serialization;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using System.Windows.Forms.Design;
using Passenger.Core;
using Passenger.Inspector.WinForms;
using Passenger.Win32;

namespace Passenger.WinFormsDesigner;

/// <summary>A form or user control made from its designer code on Windows Forms' own design surface: its base type the root,
/// each component made through the surface's designer host (so it is in design mode, as its designer has it), and each
/// statement of InitializeComponent run in order against them (properties through their descriptors, so the designers'
/// shadowing holds; calls by reflection; hooks through the event binding service); then drawn, a form under a title bar like
/// the system's, with each component's box, or laid out alone for a trial. A statement that fails is noted by its place and
/// the rest made. What it writes of the form is the judge of the design's model, and what it makes on a blank form is data
/// the model reads; it edits no form itself. The surface lives in a window never shown.</summary>
internal sealed class Designer(Assembly? project) : IDisposable
{
    private DesignSurface? surface;
    private Form? holder;

    /// <summary>The surface's types and resources as its code was run, which what it makes is written with.</summary>
    private (Types Types, FormResources Resources)? ran;

    /// <summary>What the surface's designers tell of their failures.</summary>
    private Untold? untold;

    /// <summary>Why the Toolbox's kind last asked for was not made.</summary>
    private DesignerSaid? unmade;

    /// <summary>What failed in a window's own procedure as the form was drawn, no designer of a control's hearing it, and the control to stop for it where its stack names none.</summary>
    private readonly List<(Exception Failed, Control? At)> thrown = [];

    private readonly Pump pump = new();

    /// <summary>A failure Windows Forms would ask a person about at a box of its own, taken and said in the log: no one sees a
    /// box of a designer that shows nothing, which would wait for an answer for good.</summary>
    public void Threw(Exception failure)
    {
        thrown.Add((failure, pump.Failed()));
        StandardOutput.Log.WriteLine($"The design failed as it was drawn: {failure}");
    }

    /// <summary>What a control's own thread, or a finalizer, throws and nobody takes ends a program: this one goes on without it, where .NET lets it (10 and later). Asked by name, as the designer runs on each
    /// .NET a project does.</summary>
    public static void TakeUnheard()
    {
        Thread own = Thread.CurrentThread;
        Func<Exception, bool> takes = failed =>
        {
            StandardOutput.Log.WriteLine($"A control of the design failed on a thread of its own: {failed}");
            return Thread.CurrentThread != own;
        };
        Type.GetType("System.Runtime.ExceptionServices.ExceptionHandling")?.GetMethod("SetUnhandledExceptionHandler", [typeof(Func<Exception, bool>)])?.Invoke(null, [takes]);
    }

    /// <summary>The class a blank form the Toolbox's kinds are made on is drawn as.</summary>
    private const string Blank = "Blank";

    /// <summary>A blank form of a base type (its full name) drawn in a qualified file, on which the Toolbox's kinds are made.</summary>
    public static Designer BlankOf(string based)
    {
        Designer blank = new(null);
        blank.Draw(new FormDesignRequest { Sequence = 0, Class = Blank, Base = based, Qualified = true });
        return blank;
    }

    /// <summary>The surface's host and root as its code made them; none where it made none.</summary>
    public (IDesignerHost Host, Control Root)? Designed =>
        surface?.GetService(typeof(IDesignerHost)) is IDesignerHost { RootComponent: Control root } host ? (host, root) : null;

    public FormDesignReply Draw(FormDesignRequest request)
    {
        if (request.Spoken is { Length: > 0 } spoken)
        {
            // The languages a form may be designed in are named as Passenger, which reads one chosen back, names them.
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(spoken);
        }
        Inspecting.Culture = request.ValuesIn is { } named ? CultureInfo.GetCultureInfo(named) : CultureInfo.CurrentCulture;
        FormsScreen.Scale = Math.Max(1, request.PixelsPerUnit);
        int looked = Types.Looked;
        try
        {
            FormDesignReply drawn = Drawn(request);
            return drawn with { Looked = Types.Looked - looked };
        }
        catch (DesignerException refused)
        {
            return new FormDesignReply { Kind = PreviewKinds.Error, Sequence = request.Sequence, Message = refused.Said };
        }
    }

    /// <summary>The form drawn, again with a box in the place of each control that stopped more than itself, until none does. A project's and its libraries' own code runs all through a drawing and
    /// may throw anything anywhere: what no place nearer to it took is taken here, so it costs the control it is of, or this drawing, and never the designer.</summary>
    private FormDesignReply Drawn(FormDesignRequest request)
    {
        Dictionary<string, Stop> stopped = new(StringComparer.Ordinal);
        while (true)
        {
            int known = stopped.Count;
            Dictionary<string, object> made = new(StringComparer.Ordinal);
            try
            {
                FormDesignReply drawn = Drawn(request, stopped, made);
                if (stopped.Count == known)
                {
                    return drawn;
                }
            }
            catch (Exception failed) when (failed is not DesignerException)
            {
                StandardOutput.Log.WriteLine($"{request.Class} was not drawn: {failed}");
                if (!Stopped.Add(stopped, failed, made, this))
                {
                    throw new DesignerException(Stopped.Said(request.Class[(request.Class.LastIndexOfAny(['.', '+']) + 1)..], failed), failed);
                }
            }
        }
    }

    /// <param name="stopped">Why each control drawn as a box is, by its field, where one found to stop others is added.</param>
    /// <param name="made">What the form's code makes, by its names, as far as it came.</param>
    private FormDesignReply Drawn(FormDesignRequest request, Dictionary<string, Stop> stopped, Dictionary<string, object> made)
    {
        Close();
        thrown.Clear();
        List<DesignNote> notes = [];
        List<int> passed = [];
        string name = request.Class[(request.Class.LastIndexOfAny(['.', '+']) + 1)..];
        int dot = request.Class.LastIndexOf('.');
        Types types = new(dot > 0 ? request.Class[..dot] : null, request.Usings, project);
        Type based = request.Base is { } written ? Based(written, types, notes) : typeof(Form);
        if (stopped.TryGetValue(string.Empty, out Stop? baseless))
        {
            notes.Add(new DesignNote(baseless.Why));
            while (based.Assembly != typeof(Form).Assembly)
            {
                based = based.BaseType!;
            }
        }
        if (!typeof(Control).IsAssignableFrom(based))
        {
            return new FormDesignReply { Kind = PreviewKinds.Nothing, Sequence = request.Sequence, Message = DesignerSays.NoSurface(name, based.Name) };
        }
        if (request.Running)
        {
            return Ran(request, based, types, notes);
        }
        surface = new DesignSurface();
        IServiceContainer services = (IServiceContainer)surface.GetService(typeof(IServiceContainer))!;
        services.AddService(typeof(INameCreationService), new Names());
        services.AddService(typeof(IUIService), untold = new Untold());
        Events events = new(surface);
        services.AddService(typeof(IEventBindingService), events);
        Resolution resolution = new(types);
        FormResources resources = new(request, resolution);
        services.AddService(typeof(IResourceService), resources);
        services.AddService(typeof(ITypeResolutionService), resolution);
        ran = (types, resources);
        Members? loadedMembers = null;
        // Run as the surface loads, as Windows Forms' own loader does, so the form's ResumeLayout scales it as its app's does.
        surface.BeginLoad(new Loading(based, loading =>
        {
            Localized(loading, request, resources);
            if (loading.RootComponent is Control loaded)
            {
                loaded.Site!.Name = name;
                loadedMembers = new(loading);
                (loading.GetService(typeof(IExtenderProviderService)) as IExtenderProviderService)?.AddExtenderProvider(loadedMembers);
                Run(request, loaded, made, types, values => new Surface(loading, values, events, resources, stopped), loading.Container, notes, stopped, passed);
            }
        }));
        if (!surface.IsLoaded || surface.GetService(typeof(IDesignerHost)) is not IDesignerHost host || host.RootComponent is not Control root || loadedMembers is not { } members)
        {
            Blamed(this);
            foreach (Exception failed in surface.LoadErrors?.OfType<Exception>() ?? [])
            {
                // Without what only its base could give it, the form is drawn on what Windows Forms has under that.
                if (!Stopped.Add(stopped, failed, made, this) && based.Assembly != typeof(Form).Assembly && Stopped.Missing(based.Name, failed) is { } unloaded)
                {
                    stopped.TryAdd(string.Empty, new Stop(based.Name, unloaded));
                }
            }
            string why = string.Join("; ", surface.LoadErrors?.Cast<object>().Select(e => e is Exception error ? Stopped.Deepest(error).Message : e.ToString()) ?? []);
            return new FormDesignReply { Kind = PreviewKinds.Error, Sequence = request.Sequence, Message = DesignerSays.DidNotLoad(based.Name, why) };
        }
        // What each component is as a member of the class: its field's access, or a local of InitializeComponent.
        foreach (DesignerField declared in request.Fields)
        {
            if (made.GetValueOrDefault(declared.Name) is IComponent fielded)
            {
                members.SetModifiers(fielded, Members.Of(declared.Modifiers));
            }
        }
        foreach (DesignerStatement local in request.Statements.Where(s => s is { Act: DesignerAct.Other, Target.Length: > 0 }))
        {
            if (made.GetValueOrDefault(local.Target) is IComponent unfielded)
            {
                members.SetGenerateMember(unfielded, false);
            }
        }
        foreach (string brought in request.Inspect is { } shownField ? request.Pages.Append(shownField) : request.Pages)
        {
            Components.Reveal(Components.Find(host, root, brought));
        }
        Show(root);
        foreach ((Control heard, Exception failed) in Stopped.Heard(root, host))
        {
            Stopped.Add(stopped, failed, made, heard);
        }
        LaidOutAsMade(root);
        Placed(resources, host, root, notes);
        int bar = Bar(root);
        Point origin = root.PointToScreen(Point.Empty);
        origin.Offset(0, -bar);
        // A type as the form's code names it: CodeDOM's full name in a qualified file.
        Func<Type, string> spell = request.Qualified ? t => (t.FullName ?? t.Name).Replace('+', '.') : types.Spelled;
        // The judge of the design's model: the code Windows Forms' own serializers write of the form as drawn.
        (List<string> Lines, List<string> Fields, List<DesignResourceFile> Resources)? asked = request.Written ? Written(host, new CodeText(request.Qualified, types), resources) : null;
        IComponent? inspected = request.Inspect is { } field ? Components.Find(host, root, field) : null;
        if (request.Trial)
        {
            LaidOut(root, (at, failed) => thrown.Add((failed, at)));
            Blamed(root);
            return Listing(new FormDesignReply
            {
                Kind = PreviewKinds.Frame, Sequence = request.Sequence, Components = Components.Boxes(host, root, origin, bar), Scale = ScaleOf(root, request), Notes = notes, Passed = passed,
                Making = request.Making is { } kind && Named(types, kind) is { } making ? Made(request, making)
                    : request.MakingItem is { } item && Components.Find(host, root, item.Owner) is { } owner && Named(types, item.Type) is { } itemType
                        ? ItemMade(request, owner.GetType(), item.Collection, itemType) : null,
                Unmade = unmade,
                Names = request.Called is null ? null : Taken(request, based),
                Localized = request.Localizing is { } kinds ? Localized(request, kinds) : null,
                Misread = request.ReadingResources ? [.. request.Cultures.Keys.Prepend(string.Empty).Where(resources.Misread)] : null,
            });
        }
        (byte[] png, List<DesignedBox> boxes) = Drawn(host, root, bar, origin);
        Menus.Open opened = Menus.Opened(inspected, root, origin, request.TypeHere);
        (List<ToolboxEntry> items, List<ToolboxLack> lacks) = request.Toolbox ? Toolbox.Listed(project, based) : default;
        Blamed(root);
        return Listing(new FormDesignReply
        {
            Kind = PreviewKinds.Frame,
            Sequence = request.Sequence,
            Png = png,
            Components = request.Looks ? Looks.Told(boxes, host, root, origin) : boxes,
            Scale = ScaleOf(root, request),
            Notes = notes,
            Passed = passed,
            Menus = opened.Menus,
            Next = opened.Next,
            Over = opened.Over,
            Names = Taken(request, based),
            Toolbox = items,
            ToolboxLacks = lacks is { Count: > 0 } ? lacks : null,
            Written = asked?.Lines,
            WrittenFields = asked?.Fields,
            WrittenResources = asked?.Resources,
        });

        // The component inspected as listed, and what those chosen beside it share with it.
        FormDesignReply Listing(FormDesignReply reply)
        {
            if (inspected is null)
            {
                return reply;
            }
            Inspection listed = Listed(request.Inspect!, inspected);
            List<(string, IComponent)> beside = [.. request.Beside.Select(b => (Field: b, Component: Components.Find(host, root, b))).Where(b => b.Component is not null).Select(b => (b.Field, b.Component!))];
            return reply with
            {
                Properties = listed.Properties, Events = listed.Events, EventOrder = listed.EventOrder,
                Together = beside.Count == 0 ? null : Inspecting.Together(beside, inspected, Listed),
            };
        }

        Inspection Listed(string field, IComponent component) =>
            new(field, Inspecting.Properties(component, host, member => Written(request, resources, field, member), spell), Inspecting.Events(component, events, spell, types.Spelled, request.Nullable))
            {
                EventOrder = Inspecting.EventOrder(component),
            };

        void Blamed(object other)
        {
            foreach ((Exception failed, Control? at) in thrown.ToList())
            {
                if (!Stopped.Add(stopped, failed, made, other))
                {
                    Stopped.AddAt(stopped, failed, made, at);
                }
            }
        }
    }

    /// <summary>The type a form's code names its base, or a form where it isn't found or can't be loaded, which a note says.</summary>
    private static Type Based(string written, Types types, List<DesignNote> notes)
    {
        try
        {
            return types.Find(written) ?? Missing(written, notes);
        }
        catch (Exception unloaded) when (Types.Unloaded(unloaded))
        {
            notes.Add(new DesignNote(Stopped.Said(written[(written.LastIndexOf('.') + 1)..], unloaded)));
            return typeof(Form);
        }
    }

    /// <summary>A kind asked about by its name; null where none is found, or where it can't be loaded, which is then why none is made.</summary>
    private Type? Named(Types types, string kind)
    {
        try
        {
            return types.Named(kind);
        }
        catch (Exception unloaded) when (Types.Unloaded(unloaded))
        {
            unmade = Stopped.Said(kind.Split(',')[0] is var full ? full[(full.LastIndexOf('.') + 1)..] : kind, unloaded);
            return null;
        }
    }

    /// <summary>A form's code run in order against it where it runs (<paramref name="placeOf"/>, given the values it reads), each
    /// name it writes the form's, a component's or the class's container, a statement that fails noted by its place, one that
    /// names a component not made passed over in whole or in part (<paramref name="passed"/>), and the rest run.</summary>
    private static void Run(FormDesignRequest request, Control root, Dictionary<string, object> made, Types types, Func<Values, IStatementPlace> placeOf,
        IContainer container, List<DesignNote> notes, Dictionary<string, Stop>? stopped = null, List<int>? passed = null)
    {
        Func<string, object?> named = field => field == "this" ? root : made.GetValueOrDefault(field) ?? (field == "components" ? container : null);
        Values values = new(types, named);
        Statements statements = new(root, made, values, named, placeOf(values));
        Unmade unmade = new();
        for (int i = 0; i < request.Statements.Count; i++)
        {
            DesignerStatement? without = unmade.Without(request.Statements[i]);
            if (without != request.Statements[i])
            {
                passed?.Add(i);
            }
            if (without is not { } statement)
            {
                continue;
            }
            if (statement.Act == DesignerAct.Create && stopped?.GetValueOrDefault(statement.Target) is { Stands: false } left)
            {
                unmade.Add(statement.Target);
                notes.Add(new DesignNote(left.Why, i));
                continue;
            }
            try
            {
                if (!Renames(statement, named))
                {
                    statements.Run(statement);
                }
            }
            catch (Exception failed)
            {
                // The project's own code runs here, and may throw anything.
                Tell(failed, statement, i);
            }
        }

        void Tell(Exception failed, DesignerStatement statement, int place)
        {
            object on = named(statement.Target) ?? root;
            string type = on.GetType().Name;
            if (statement is { Act: DesignerAct.Create, Value.Type: { } written })
            {
                type = written[(written.LastIndexOf('.') + 1)..];
                if (stopped is not null && Unmade.Placed(request, statement.Target))
                {
                    stopped[statement.Target] = new Stop(type, Stopped.Said(type, failed));
                    return;
                }
                unmade.Add(statement.Target);
            }
            if (stopped is null || !Stopped.Add(stopped, failed, made, on))
            {
                notes.Add(new DesignNote(Stopped.Missing(type, failed) ?? DesignerException.Of(Stopped.Deepest(failed)), place));
            }
        }
    }

    /// <summary>Whether a statement gives a component another Name than its field's, as a refactoring that renamed the field
    /// alone leaves one: set on the surface it would rename the component, so it is passed over, as Windows Forms' own
    /// designers do while they load a form, and the field's name stands.</summary>
    private static bool Renames(DesignerStatement statement, Func<string, object?> named) =>
        statement is { Act: DesignerAct.Assign, Member: "Name", Value: { Kind: DesignerValueKinds.Literal, Text: { } name } }
            && named(statement.Target.Length == 0 ? "this" : statement.Target) is IComponent { Site: { } site } && site.Name != name;

    /// <summary>The names a new component may not take beside those the designer file says: its base's that the class sees, and
    /// those only the project's last build knows (another file's part of the class; a component's field there may be one
    /// deleted since, as may the property Visual Basic makes of one declared WithEvents).</summary>
    private List<string> Taken(FormDesignRequest request, Type based)
    {
        const BindingFlags Own = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        IEnumerable<MemberInfo> inherited = based.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(m => m is not (FieldInfo { IsPrivate: true } or MethodBase { IsPrivate: true }));
        MemberInfo[] built = project?.GetType(request.Class, throwOnError: false)?.GetMembers(Own) ?? [];
        HashSet<string?> heard = [.. built.OfType<FieldInfo>().Where(Component).Select(f => f.GetCustomAttribute<AccessedThroughPropertyAttribute>()?.PropertyName)];
        return [.. inherited.Select(m => m.Name).Concat(built.Where(m => !(m is FieldInfo field ? Component(field) : m is PropertyInfo && heard.Contains(m.Name))).Select(m => m.Name))
            .Where(n => char.IsAsciiDigit(n[^1]) || n.Equals(request.Called, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal)];

        static bool Component(FieldInfo field)
        {
            try
            {
                return typeof(IComponent).IsAssignableFrom(field.FieldType);
            }
            catch (Exception missing) when (missing is FileNotFoundException or FileLoadException or TypeLoadException or BadImageFormatException)
            {
                return true;
            }
        }
    }

    /// <summary>How much a form was scaled as it loaded: its scale dimensions now (its font's or the screen's) over those its
    /// code writes; none for a form its code scales by neither, or at the scale it is drawn at.</summary>
    private static float[]? ScaleOf(Control root, FormDesignRequest request)
    {
        if (root is not ContainerControl { AutoScaleMode: AutoScaleMode.Font or AutoScaleMode.Dpi } scaled
            || request.Statements.LastOrDefault(s => s is { Act: DesignerAct.Assign, Member: "AutoScaleDimensions" } && s.Target.Length == 0)?.Value
                is not { Kind: DesignerValueKinds.New, Arguments: [{ Text: { } across }, { Text: { } down }] }
            || !float.TryParse(across.TrimEnd('F', 'f'), NumberStyles.Float, CultureInfo.InvariantCulture, out float writtenWidth)
            || !float.TryParse(down.TrimEnd('F', 'f'), NumberStyles.Float, CultureInfo.InvariantCulture, out float writtenHeight) || writtenWidth == 0 || writtenHeight == 0)
        {
            return null;
        }
        SizeF now = scaled.CurrentAutoScaleDimensions;
        return now.Width == writtenWidth && now.Height == writtenHeight ? null : [now.Width / writtenWidth, now.Height / writtenHeight];
    }

    /// <summary>The form as its app lays it out at 96 DPI, the judge of the design's layout: its base type made outside any
    /// design surface (a user control in a form), its code run as InitializeComponent runs it, then shown off every screen as
    /// an app shows it and each control's bounds read once it has loaded; the root's client area its box's.</summary>
    private FormDesignReply Ran(FormDesignRequest request, Type based, Types types, List<DesignNote> notes)
    {
        Control root = (Control)Activator.CreateInstance(based)!;
        using Form shown = root as Form ?? new Form();
        using Container components = new();
        if (root != shown)
        {
            shown.Controls.Add(root);
        }
        Dictionary<string, object> made = new(StringComparer.Ordinal);
        Run(request, root, made, types, values => new Running(values, new FormResources(request, new Resolution(types))), components, notes);
        shown.StartPosition = FormStartPosition.Manual;
        shown.Location = new Point(-32000, -32000);
        shown.ShowInTaskbar = false;
        shown.Show();
        pump.Run();
        List<DesignedBox> boxes = [new DesignedBox(string.Empty, based.Name, null, 0, 0, root.Width, root.Height, true) { ClientWidth = root.ClientSize.Width, ClientHeight = root.ClientSize.Height }];
        foreach ((string field, object component) in made)
        {
            if (component is Control { Parent: { } parent } control)
            {
                string holder = parent == root ? string.Empty : made.FirstOrDefault(m => m.Value == parent).Key ?? string.Empty;
                boxes.Add(new DesignedBox(field, control.GetType().Name, holder, control.Left, control.Top, control.Width, control.Height, control.Controls.Count > 0)
                {
                    Control = true,
                    Laid = new DesignBounds(control.Left, control.Top, control.Width, control.Height),
                });
            }
        }
        shown.Close();
        return new FormDesignReply { Kind = PreviewKinds.Frame, Sequence = request.Sequence, Components = boxes, Notes = notes };
    }

    /// <summary>A running app as designer code runs in it: a component made as the code makes it, a handler left unhooked (the
    /// form's own methods are code the judge does not run), the resource manager the one over the form's .resx.</summary>
    private sealed class Running(Values values, FormResources resources) : IStatementPlace
    {
        public object Made(Type type, string field, DesignerValue made) => values.Of(made) ?? throw new DesignerException(DesignerSays.MadeNull(field));

        public void Hook(object on, EventDescriptor raised, string handler)
        {
        }

        public object Resources() => resources.Manager();

        public bool MakesLocals => true;
    }

    /// <summary>A new one of a kind as the Toolbox makes it, made on a blank form of a surface of its own (<see cref="Made(Type)"/>):
    /// data the design's model makes a kind it does not know from.</summary>
    private ToolboxMaking? Made(FormDesignRequest request, Type type)
    {
        using Designer blank = new(project);
        blank.Draw(new FormDesignRequest { Sequence = request.Sequence, Class = Blank, Usings = request.Usings, Qualified = true });
        ToolboxMaking? made = blank.Made(type);
        unmade = blank.unmade;
        return made;
    }

    /// <summary>A new one of a kind as the Toolbox makes it on this blank form, written as Windows Forms' serializers write the
    /// form then (types whole), with what the form's .resx keeps of it but its tray place; none where its item or its designer
    /// makes none.</summary>
    internal ToolboxMaking? Made(Type type)
    {
        if (surface?.GetService(typeof(IDesignerHost)) is not IDesignerHost host || host.RootComponent is not Control root || host.GetDesigner(root) is not ParentControlDesigner designer
            || ran is not var (types, resources))
        {
            return null;
        }
        try
        {
            if (Toolbox.Made(designer, type, Point.Empty, placed: false).Length == 0)
            {
                unmade = untold?.Failed is { } told ? Stopped.Said(type.Name, told) : null;
                return null;
            }
            pump.Run();
            (List<string> lines, List<string> fields, List<DesignResourceFile> files) = Written(host, new CodeText(qualified: true, types), resources);
            return new ToolboxMaking(lines, fields)
            {
                Resources = [.. FormResources.Elements(files.FirstOrDefault(f => f.Culture.Length == 0)?.Text)
                    .Where(e => !e.Key.Name.EndsWith(".TrayLocation", StringComparison.Ordinal)).Select(e => new DesignResourceChange(e.Key.Kind, e.Key.Name, e.Value))],
                // A project's own classes are licensed by nobody.
                Licensed = type.Assembly != project && TypeDescriptor.GetAttributes(type)[typeof(LicenseProviderAttribute)] is LicenseProviderAttribute { LicenseProvider: not null }
                    ? $"{type.FullName}, {type.Assembly.FullName}" : null,
            };
        }
        catch (Exception failed)
        {
            // The kind's own code ran, which may throw anything.
            StandardOutput.Log.WriteLine($"The Toolbox made no {type.Name} on a blank form: {failed}");
            unmade = Stopped.Said(type.Name, failed);
            return null;
        }
    }

    /// <summary>A new item of a collection as its editor makes one, made on a blank form of a surface of its own holding a new
    /// one of the collection's owner's type (<see cref="ItemMade(Type, string, Type)"/>): data the design's model makes an item
    /// it does not know from.</summary>
    private ToolboxMaking? ItemMade(FormDesignRequest request, Type owner, string collection, Type type)
    {
        using Designer blank = new(project);
        blank.Draw(new FormDesignRequest { Sequence = request.Sequence, Class = Blank, Usings = request.Usings, Qualified = true });
        return blank.ItemMade(owner, collection, type);
    }

    /// <summary>A new item of a type added as its collection's editor adds one to a new one of its owner's type on this blank
    /// form, made as the Toolbox makes one, written as Windows Forms' serializers write the form then (types whole), with what
    /// the form's .resx keeps of it, its own tray place but no other's; none where either is not made.</summary>
    internal ToolboxMaking? ItemMade(Type owner, string collection, Type type)
    {
        if (surface?.GetService(typeof(IDesignerHost)) is not IDesignerHost host || host.RootComponent is not Control root || host.GetDesigner(root) is not ParentControlDesigner designer
            || ran is not var (types, resources))
        {
            return null;
        }
        try
        {
            if (Toolbox.Made(designer, owner, Point.Empty, placed: false) is not [var held, ..])
            {
                return null;
            }
            string item = Components.NameOf(Toolbox.ItemAdded(host, root, held, collection, type), root);
            pump.Run();
            (List<string> lines, List<string> fields, List<DesignResourceFile> files) = Written(host, new CodeText(qualified: true, types), resources);
            return new ToolboxMaking(lines, fields)
            {
                Resources = [.. FormResources.Elements(files.FirstOrDefault(f => f.Culture.Length == 0)?.Text)
                    .Where(e => !e.Key.Name.EndsWith(".TrayLocation", StringComparison.Ordinal) || e.Key.Name == $"{item}.TrayLocation")
                    .Select(e => new DesignResourceChange(e.Key.Kind, e.Key.Name, e.Value))],
            };
        }
        catch (Exception unmade)
        {
            StandardOutput.Log.WriteLine($"No {type.Name} was added to a new {owner.Name}'s {collection} on a blank form: {unmade}");
            return null;
        }
    }

    /// <summary>What a localizable form's .resx keeps of each kind asked and of the form's base, read on a blank form of that
    /// base, of a surface of its own, in the form's namespace (<see cref="Localized(IReadOnlyList{string}, bool)"/>): data the
    /// design's model writes a localizable form by.</summary>
    private List<LocalizedKind> Localized(FormDesignRequest request, IReadOnlyList<string> kinds)
    {
        int dot = request.Class.LastIndexOf('.');
        using Designer blank = new(project);
        blank.Draw(new FormDesignRequest
        {
            Sequence = request.Sequence, Class = dot > 0 ? $"{request.Class[..dot]}.{Blank}" : Blank, Base = request.Base, Usings = request.Usings, Qualified = request.Qualified,
        });
        try
        {
            return blank.Localized(kinds, request.Qualified);
        }
        catch (Exception unwritten)
        {
            StandardOutput.Log.WriteLine($"A blank form was not written localizable: {unwritten}");
            return [];
        }
    }

    /// <summary>A new one of each kind made on this blank form (a control in it), the form written by Windows Forms' serializers
    /// as it is and again made localizable: each kind's type as that .resx names it, its localizable properties as listed (their
    /// types as a .resx writes them), those the .resx keeps where the plain code sets none (<see cref="LocalizedProperty.Always"/>),
    /// and the localizable properties it gives the form. A kind no type is found of is left out.</summary>
    internal List<LocalizedKind> Localized(IReadOnlyList<string> kinds, bool qualified)
    {
        if (surface?.GetService(typeof(IDesignerHost)) is not IDesignerHost host || host.RootComponent is not Control root || ran is not var (types, resources))
        {
            return [];
        }
        List<(string Kind, IComponent Component)> made = [(string.Empty, root)];
        foreach (string kind in kinds.Where(k => k.Length > 0).Distinct(StringComparer.Ordinal))
        {
            try
            {
                if (types.Find(kind) is not { IsAbstract: false } type || !typeof(IComponent).IsAssignableFrom(type) || typeof(Form).IsAssignableFrom(type))
                {
                    continue;
                }
                IComponent component = host.CreateComponent(type);
                Asked(component, root);
                if (component is Control control)
                {
                    root.Controls.Add(control);
                }
                made.Add((kind, component));
            }
            catch (Exception unmade)
            {
                StandardOutput.Log.WriteLine($"No {kind} was made on a blank form: {unmade}");
            }
        }
        pump.Run();
        CodeText text = new(qualified, types);
        Serialized plain = Serialized.Of(host, text, resources);
        TypeDescriptor.GetProperties(root)["Localizable"]?.SetValue(root, true);
        Dictionary<string, string> kept = FormResources.Values(Serialized.Of(host, text, resources).Resources.GetValueOrDefault(string.Empty));
        Func<Type, string> spell = qualified ? t => (t.FullName ?? t.Name).Replace('+', '.') : types.Spelled;
        List<LocalizedKind> localized = [];
        foreach ((string kind, IComponent component) in made)
        {
            string name = component == root ? string.Empty : component.Site?.Name ?? string.Empty;
            string key = component == root ? "$this" : name;
            HashSet<string> set = [.. plain.Lines.Select(l => l.Key).OfType<string>().Where(k => k.StartsWith($"set {name}.", StringComparison.Ordinal))
                .Select(k => k[$"set {name}.".Length..].Split('.')[0])];
            List<LocalizedProperty> properties = [.. TypeDescriptor.GetProperties(component).Cast<PropertyDescriptor>()
                .Where(p => Localizable(p) && OwnForms.Lists(component.GetType(), p.Name) && p.Attributes[typeof(ExtenderProvidedPropertyAttribute)] is not ExtenderProvidedPropertyAttribute { Provider: not null })
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => Localizing(component, p, host, spell) with { Always = set.Contains(p.Name) ? null : kept.GetValueOrDefault($"{key}.{p.Name}") })];
            // What a provider gives the others, as the form's own properties list it.
            List<LocalizedProperty> gives = component is IExtenderProvider ? [.. TypeDescriptor.GetProperties(root).Cast<PropertyDescriptor>()
                .Where(p => Localizable(p) && p.Attributes[typeof(ExtenderProvidedPropertyAttribute)] is ExtenderProvidedPropertyAttribute { Provider: var giver } && giver == component)
                .Select(p => Localizing(root, p, host, spell))] : [];
            localized.Add(new LocalizedKind(kind, OwnForms.IsFrameworks && component.GetType().Assembly == typeof(Form).Assembly ? FormResources.Framework(component.GetType()) : kept.GetValueOrDefault($">>{key}.Type") ?? component.GetType().AssemblyQualifiedName ?? component.GetType().FullName!)
            {
                Control = component is Control && component != root,
                Properties = properties,
                Gives = gives,
            });
        }
        return localized;
    }

    /// <summary>Whether a localizable form's resource serializers write a property: localizable, and written by its code.</summary>
    private static bool Localizable(PropertyDescriptor property) =>
        property.Attributes[typeof(LocalizableAttribute)] is LocalizableAttribute { IsLocalizable: true } && !property.DesignTimeOnly && !property.IsReadOnly
        && property.SerializationVisibility == DesignerSerializationVisibility.Visible;

    /// <summary>A localizable property as listed, with the type a .resx writes its value as (none for a string).</summary>
    private static LocalizedProperty Localizing(IComponent component, PropertyDescriptor property, IDesignerHost host, Func<Type, string> spell)
    {
        Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return new LocalizedProperty(Inspecting.Described(component, property, host, spell)) { Resx = type == typeof(string) ? null : FormResources.Framework(type) };
    }

    /// <summary>The surface's InitializeComponent as Windows Forms' serializers write it, a section's comment over its first
    /// statement, its components' fields, the container's left out, and the .resx files they write with it.</summary>
    private static (List<string> Lines, List<string> Fields, List<DesignResourceFile> Resources) Written(IDesignerHost host, CodeText text, FormResources resources)
    {
        Serialized serialized = Serialized.Of(host, text, resources);
        List<string> lines = [];
        string? section = null;
        foreach (SerializedLine line in serialized.Lines)
        {
            if (line.Section is { } heading && heading != section)
            {
                lines.AddRange(["// ", $"// {heading}", "// "]);
            }
            section = line.Section;
            lines.AddRange(line.Text.Split('\n'));
        }
        return (lines, [.. serialized.Fields.Where(f => f.Name != "components").Select(f => f.Text)], [.. serialized.Resources.Select(r => new DesignResourceFile(r.Key, r.Value))]);
    }

    /// <summary>Whether the code the request was read from sets a component's member (its dotted name, a part of it set or
    /// called counting), or, for a localizable form, its .resx in the form's language does: what shows a property set in the
    /// Properties.</summary>
    private static bool Written(FormDesignRequest request, FormResources resources, string field, string member) =>
        request.Statements.Any(s => s is { Act: DesignerAct.Assign or DesignerAct.Call, Member: { } written } && s.Target == field
            && (written == member || written.StartsWith(member + ".", StringComparison.Ordinal)))
        || resources.Holds($"{(field.Length == 0 ? "$this" : field)}.{member}");

    /// <summary>A control's layout and every one's it holds performed, from the outside in, as a design surface lays out what
    /// an edit changes: code loaded with its layout suspended places a docked control only where its own values say.</summary>
    /// <param name="holder">The outermost.</param>
    /// <param name="failed">Told of each whose layout throws; the rest are laid out.</param>
    private static void LaidOut(Control holder, Action<Control, Exception> failed)
    {
        try
        {
            holder.PerformLayout();
        }
        catch (Exception unlaid)
        {
            failed(holder, unlaid);
        }
        foreach (Control held in holder.Controls)
        {
            LaidOut(held, failed);
        }
    }

    /// <summary>What a component says of itself asked at once, as all that lists and draws it asks it: where its designer, an attribute or what it gives others throws at that, it is stopped alone, and
    /// not the form as that is asked.</summary>
    private static void Asked(IComponent made, IComponent root)
    {
        TypeDescriptor.GetProperties(made);
        TypeDescriptor.GetEvents(made);
        TypeDescriptor.GetDefaultEvent(made);
        (made as IExtenderProvider)?.CanExtend(root);
    }

    /// <summary>Each holder of a control whose window, made, resizes it (a combo box; a multi-line text box lower than a line of
    /// its font, for a moment) laid out, as a running app lays it out then; a design surface makes those before its code runs.</summary>
    private static void LaidOutAsMade(Control holder)
    {
        if (holder.Controls.Cast<Control>().Any(c => c is ComboBox || (c is TextBoxBase { Multiline: true } box && box.Height < box.PreferredHeight + 2
            && !box.Anchor.HasFlag(AnchorStyles.Top | AnchorStyles.Bottom))))
        {
            holder.PerformLayout();
        }
        foreach (Control held in holder.Controls)
        {
            LaidOutAsMade(held);
        }
    }

    /// <summary>How tall a form's title bar is drawn over its client area: none for a form without one or another control.</summary>
    private static int Bar(Control root) => root is Form { FormBorderStyle: not FormBorderStyle.None } ? SystemInformation.CaptionHeight : 0;

    /// <summary>The type drawn for a base type not found (the project not built yet): a form, said in a note.</summary>
    private static Type Missing(string written, List<DesignNote> notes)
    {
        notes.Add(new DesignNote(DesignerSays.DrawnAsForm(written)));
        return typeof(Form);
    }

    /// <summary>The form's localizer made as its root loads, and the language it is designed in set then, which Windows Forms'
    /// resource serializers read as the language it was loaded in and write its values for.</summary>
    private static void Localized(IDesignerLoaderHost host, FormDesignRequest request, FormResources resources)
    {
        resources.Localizer = new CodeDomLocalizationProvider(host, CodeDomLocalizationModel.PropertyReflection);
        IComponent root = host.RootComponent;
        // The root's properties were listed as it was made: listed again, they take the localizer's Localizable and Language.
        TypeDescriptor.Refresh(root);
        if (TypeDescriptor.GetProperties(root)["Language"] is { } language && request.Language is { } spoken
            && language.Converter.ConvertFromString(spoken) is CultureInfo chosen && !chosen.Equals(CultureInfo.InvariantCulture))
        {
            resources.Language = chosen;
            language.SetValue(root, chosen);
        }
    }

    /// <summary>The surface's root made of its type, as the surface's own loader makes it, with what must be set while the host
    /// still loads.</summary>
    private sealed class Loading(Type based, Action<IDesignerLoaderHost> load) : DesignerLoader
    {
        public override void BeginLoad(IDesignerLoaderHost host)
        {
            List<Exception> errors = [];
            try
            {
                host.CreateComponent(based);
                load(host);
            }
            catch (Exception failed)
            {
                // Said as the surface's load errors, which the reply names.
                errors.Add(failed);
            }
            host.EndLoad(based.FullName ?? based.Name, errors.Count == 0, errors);
        }

        public override void Dispose()
        {
        }
    }

    /// <summary>What only the designer reads of the form's .resx put back: each tray component's place in the tray, and each
    /// design-time property kept there (whether the form is localizable, a control locked).</summary>
    private static void Placed(FormResources resources, IDesignerHost host, Control root, List<DesignNote> notes)
    {
        foreach ((string name, object? value) in resources.Metadata())
        {
            int dot = name.LastIndexOf('.');
            IComponent? held = dot <= 0 ? null : name[..dot] == "$this" ? root : Components.Find(host, root, name[..dot]);
            if (held is not null && TypeDescriptor.GetProperties(held)[name[(dot + 1)..]] is { } kept && (kept.DesignTimeOnly || kept.Name == "TrayLocation")
                && value is not null && kept.PropertyType.IsInstanceOfType(value))
            {
                kept.SetValue(held, value);
            }
        }
        if (resources.Unread is { } why)
        {
            notes.Add(new DesignNote(why));
        }
    }

    /// <summary>The design surface as designer code runs there: a component made in the surface's container under its
    /// field's name, a handler's name kept by the binding service (a handler runs in the app, never on the surface), the
    /// resource manager the one over the form's .resx as it stands.</summary>
    private sealed class Surface(IDesignerHost host, Values values, Events events, FormResources resources, Dictionary<string, Stop> stopped) : IStatementPlace
    {
        public object Made(Type type, string field, DesignerValue made)
        {
            if (made.Arguments is null or { Count: 0 } or [{ Kind: DesignerValueKinds.Name, Name: "components" }] && typeof(IComponent).IsAssignableFrom(type))
            {
                return Sited(type, field);
            }
            object component = values.Of(made) ?? throw new DesignerException(DesignerSays.MadeNull(field));
            if (component is IComponent sited)
            {
                host.Container.Add(sited, field);
                Asked(sited, host.RootComponent);
            }
            return component;
        }

        /// <summary>A component made on the surface; for a control its own code stops, a box that says why in its place.</summary>
        private IComponent Sited(Type type, string field)
        {
            try
            {
                IComponent made = host.CreateComponent(type, field);
                Asked(made, host.RootComponent);
                return made;
            }
            catch (Exception unmade)
            {
                StandardOutput.Log.WriteLine($"{field} was not made: {unmade}");
                if (!typeof(Control).IsAssignableFrom(type))
                {
                    // One that is there but can't be asked would stop whatever asks it: it goes, and its line says why.
                    if (host.Container.Components[field] is { } half)
                    {
                        host.DestroyComponent(half);
                    }
                    ExceptionDispatchInfo.Throw(unmade);
                }
                try
                {
                    return Boxed(field, new Stop(type.Name, Stopped.Said(type.Name, unmade)));
                }
                catch (ArgumentException)
                {
                    // One that failed as it was sited keeps its name on the surface, though no list there has it: its own failure is what the person is told, and the form is drawn anew with its box.
                    ExceptionDispatchInfo.Throw(unmade);
                    throw;
                }
            }
        }

        public object? Standing(string field) => stopped.TryGetValue(field, out Stop? stop) && stop.Stands ? Boxed(field, stop) : null;

        private Absent Boxed(string field, Stop stop)
        {
            if (host.Container.Components[field] is { } half)
            {
                host.DestroyComponent(half);
            }
            Absent box = (Absent)host.CreateComponent(typeof(Absent), field);
            box.Stands = stop;
            return box;
        }

        public bool StandsFor(object made) => made is Absent;

        public void Hook(object on, EventDescriptor raised, string handler) => ((IEventBindingService)events).GetEventProperty(raised).SetValue(on, handler);

        public object Resources() => resources.Manager();

        public bool MakesLocals => true;

        /// <summary>Where Windows Forms' second anchor layout is on, the distances of each anchored control a holder holds taken as
        /// its layout resumes, as a running app takes them: a design surface takes them as the control is added, before its own
        /// size and the form's scale, and keeps them. Moved and back with every layout held, so nothing is laid out meanwhile.</summary>
        public void Called(object on, string method)
        {
            if (method != nameof(Control.ResumeLayout) || on is not Control holder || !AppContext.TryGetSwitch(WindowsFormsSwitches.AnchorLayoutV2, out bool second) || !second)
            {
                return;
            }
            holder.SuspendLayout();
            foreach (Control anchored in holder.Controls.Cast<Control>().Where(c => c.Dock == DockStyle.None && c.Anchor != (AnchorStyles.Top | AnchorStyles.Left)))
            {
                Point at = anchored.Location;
                anchored.Location = at with { X = at.X + 1 };
                anchored.Location = at;
            }
            holder.ResumeLayout(false);
        }
    }

    /// <summary>The surface's view in a window of its own that is never shown, off every screen, every control's window made
    /// and laid out, and what the designers queued run.</summary>
    private void Show(Control root)
    {
        Control view = (Control)surface!.View;
        holder = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            Size = new Size(root.Width + 200, root.Height + 200),
        };
        view.Dock = DockStyle.Fill;
        holder.Controls.Add(view);
        _ = holder.Handle;
        view.CreateControl();
        root.CreateControl();
        pump.Run();
    }

    /// <summary>The root drawn (a form's title bar over its client area) as a PNG, and each component's box in it, parents first,
    /// those in the tray last.</summary>
    private static (byte[] Png, List<DesignedBox> Boxes) Drawn(IDesignerHost host, Control root, int bar, Point origin)
    {
        Size client = root.ClientSize + ControlDrawing.BarsOf(root);
        using Bitmap picture = new(Math.Max(1, client.Width), Math.Max(1, bar + client.Height), PixelFormat.Format32bppArgb);
        using (Graphics drawing = Graphics.FromImage(picture))
        {
            if (bar > 0)
            {
                TitleBar(drawing, root.Text, client.Width, bar);
            }
            ControlDrawing.Client(drawing, root, new Point(0, bar));
        }
        return (AsDrawn(picture), Components.Boxes(host, root, origin, bar));
    }

    /// <summary>A picture drawn here for Passenger to show, as a PNG as fine as it was drawn (<see cref="FormsScreen.SavesFine"/>): for this
    /// save alone, as a picture a form's own code or its .resx saves is as Windows makes it.</summary>
    internal static byte[] AsDrawn(Bitmap picture)
    {
        using MemoryStream png = new();
        FormsScreen.SavesFine = true;
        try
        {
            picture.Save(png, ImageFormat.Png);
        }
        finally
        {
            FormsScreen.SavesFine = false;
        }
        return png.ToArray();
    }

    /// <summary>A title bar like the system's, drawn above the client area: it is no part of what the form holds. Its title is
    /// drawn over the bar's own colour, which the letters' smoothed edges are blended into: told no colour, in a bitmap, GDI
    /// draws them heavy and run together.</summary>
    private static void TitleBar(Graphics drawing, string title, int width, int height)
    {
        Color bar = SystemColors.ControlLightLight;
        using SolidBrush ground = new(bar);
        drawing.FillRectangle(ground, 0, 0, width, height);
        using Pen edge = new(SystemColors.ControlLight);
        drawing.DrawLine(edge, 0, height - 1, width, height - 1);
        TextRenderer.DrawText(drawing, title, SystemFonts.CaptionFont ?? Control.DefaultFont, new Rectangle(10, 0, Math.Max(0, width - 20), height), SystemColors.ControlText, bar,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }

    private void Close()
    {
        ran = null;
        LetGo(holder);
        holder = null;
        LetGo(surface);
        surface = null;
    }

    /// <summary>Lets go of what was drawn before. A control that throws at that has been drawn all the same, and its form is gone: it is said in the log, and the next is drawn.</summary>
    private void LetGo(IDisposable? drawn)
    {
        try
        {
            drawn?.Dispose();
        }
        catch (Exception failed)
        {
            Threw(failed);
        }
    }

    public void Dispose() => Close();

    /// <summary>Types by their names for Windows Forms' serializers, which write what a type asks of its code (an
    /// ISupportInitialize's BeginInit and EndInit) only where its name is found: the project's and the framework's.</summary>
    private sealed class Resolution(Types types) : ITypeResolutionService
    {
        public Assembly? GetAssembly(AssemblyName name) => GetAssembly(name, false);

        public Assembly? GetAssembly(AssemblyName name, bool throwOnError)
        {
            try
            {
                return Assembly.Load(name);
            }
            catch (Exception missing) when (!throwOnError && missing is FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                return null;
            }
        }

        public string? GetPathOfAssembly(AssemblyName name) => GetAssembly(name)?.Location is { } location ? DesignLicences.PathOf(name, location) ?? location : null;

        public Type? GetType(string name) => GetType(name, false, false);

        public Type? GetType(string name, bool throwOnError) => GetType(name, throwOnError, false);

        public Type? GetType(string name, bool throwOnError, bool ignoreCase)
        {
            try
            {
                return types.Named(name, ignoreCase) ?? (throwOnError ? throw new TypeLoadException($"No type {name} is found") : null);
            }
            catch (Exception unloaded) when (!throwOnError && Types.Unloaded(unloaded))
            {
                return null;
            }
        }

        public void ReferenceAssembly(AssemblyName name)
        {
        }
    }

    /// <summary>The handlers hooked to components' events, by their methods' names: the code names them, the surface runs none.</summary>
    private sealed class Events(IServiceProvider services) : EventBindingService(services)
    {
        protected override string CreateUniqueMethodName(IComponent component, EventDescriptor e) => $"{component.Site?.Name}_{e.Name}";

        protected override ICollection GetCompatibleMethods(EventDescriptor e) => Array.Empty<string>();

        protected override bool ShowCode() => false;

        protected override bool ShowCode(int lineNumber) => false;

        protected override bool ShowCode(IComponent component, EventDescriptor e, string methodName) => false;
    }

    /// <summary>Names for what the surface makes unnamed, as the designer names a new component: its type's, camel cased, and
    /// the first number free.</summary>
    private sealed class Names : INameCreationService
    {
        public string CreateName(IContainer? container, Type dataType)
        {
            string stem = char.ToLowerInvariant(dataType.Name[0]) + dataType.Name[1..];
            if (container is null)
            {
                // A local's, which the serializer numbers itself.
                return stem;
            }
            for (int number = 1; ; number++)
            {
                if (container.Components[stem + number] is null)
                {
                    return stem + number;
                }
            }
        }

        public bool IsValidName(string name) => name.Length > 0;

        public void ValidateName(string name)
        {
            if (!IsValidName(name))
            {
                throw new ArgumentException("A component's name is not empty", nameof(name));
            }
        }
    }
}
