extern alias inspector;

using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Maui;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Maui;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Passenger.Core;
using AvaloniaWindow = Avalonia.Controls.Window;
using Element = Microsoft.Maui.Controls.Element;
using InspectorDetails = inspector::Passenger.Inspector.Maui.Details;
using ContentPage = Microsoft.Maui.Controls.ContentPage;
using MauiApplication = Microsoft.Maui.Controls.Application;
using MauiNameScope = Microsoft.Maui.Controls.Internals.NameScope;
using ResourceDictionary = Microsoft.Maui.Controls.ResourceDictionary;

namespace Passenger.MauiPreview;

/// <summary>Draws the file each request brings: App.xaml's text loaded onto the project's App (again only when its text,
/// platform or idiom changes), the file's text loaded onto its x:Class made without its constructor (its
/// InitializeComponent and whatever it asks of the app's services never run) by MAUI's runtime loader with design
/// properties on, each of the project's views it includes drawn from its text too (<see cref="Include(object, MauiPreviewRequest)"/>),
/// its handler's Avalonia control laid out in a headless window of the screen's size and rendered at the request's scale to
/// a PNG, with each of the file's elements' boxes by its line and column in the XAML.</summary>
internal sealed partial class Previewer(Assembly project, Type? appType, IMauiContext context, TextWriter protocol)
{
    /// <summary>How many rounds of the dispatcher's jobs and the render timer a frame is given to settle (images load in
    /// their own job).</summary>
    private const int Settling = 5;

    private const string Xaml2009 = "http://schemas.microsoft.com/winfx/2009/xaml";
    private const string Xaml2006 = "http://schemas.microsoft.com/winfx/2006/xaml";
    private const string Xmlns = "http://www.w3.org/2000/xmlns/";
    private const string Compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private (string Xaml, string Platform, string Idiom)? applicationLoaded;
    private string? applicationProblem;

    /// <summary>The theme App.xaml asks for (its UserAppTheme); Unspecified where it asks for none.</summary>
    private AppTheme ownTheme = AppTheme.Unspecified;

    /// <summary>A failure of the project's code while the page was laid out or drawn (a converter, a handler).</summary>
    private Exception? failed;

    /// <summary>The newest request's page drawn and answered.</summary>
    public void Draw(MauiPreviewRequest request)
    {
        PreviewReply reply;
        try
        {
            reply = Drawn(request);
        }
        catch (Exception error)
        {
            // The project's code failing as its page is made or drawn is the preview's error, never the previewer's end.
            StandardOutput.Log.WriteLine(error);
            reply = Error(request.Sequence, error);
        }
        PreviewWire.Answer(protocol, reply);
    }

    private PreviewReply Drawn(MauiPreviewRequest request)
    {
        PreviewDevice.Use(request.Platform, request.Idiom);
        PreviewLanguage.Speak(request.Language);
        MauiApplication application = Application(request);
        bool dark = request.Dark ?? (ownTheme == AppTheme.Unspecified ? request.SystemDark : ownTheme == AppTheme.Dark);
        Avalonia.Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        application.UserAppTheme = dark ? AppTheme.Dark : AppTheme.Light;
        if (Root(request.Xaml, request.Extensions) is not { } root)
        {
            return Nothing(request.Sequence, "A file with no root has nothing to draw");
        }
        List<PreviewNote> notes = applicationProblem is { } problem ? [new PreviewNote(problem)] : [];
        notes.AddRange(Include(root, request));
        if (root is MauiApplication or ResourceDictionary)
        {
            return Nothing(request.Sequence, root is MauiApplication
                ? "App.xaml's resources are drawn with every page of the app"
                : "A resource dictionary is drawn with the pages that use it");
        }
        if (root is not IView view)
        {
            return Nothing(request.Sequence, $"A {root.GetType().Name} has nothing to draw");
        }
        double scale = Math.Clamp(request.Scale, 0.25, 4);
        if (PreviewWire.TooLarge(request.Width, request.Height, scale) is { } large)
        {
            return new PreviewReply { Kind = PreviewKinds.Error, Sequence = request.Sequence, Message = large };
        }
        double width = Math.Max(request.Width, 1);
        double height = Math.Max(request.Height, 1);
        failed = null;
        IElementHandler handler = view.ToHandler(context);
        Control control = (handler as IViewHandler)?.ContainerView as Control ?? (Control)handler.PlatformView!;
        AvaloniaWindow window = new()
        {
            Content = control,
            Width = width,
            Height = height,
            WindowDecorations = WindowDecorations.None,
            CanResize = false,
        };
        try
        {
            window.SetRenderScaling(scale);
            window.Show();
            Settle();
            Uri? file = VisualDiagnostics.GetSourceInfo(root)?.SourceUri;
            PreviewShown? parts = root is IVisualTreeElement page ? Choose(page, window, request, file, notes) : null;
            if (failed is { } failure)
            {
                return Error(request.Sequence, failure);
            }
            List<PreviewBox> boxes = [];
            List<Avalonia.Visual> drawn = [];
            if (root is IVisualTreeElement tree)
            {
                Walk(tree, window, boxes, drawn, file);
            }
            if (request.Looks)
            {
                HashSet<Avalonia.Visual> ours = [.. drawn];
                boxes = [.. boxes.Select((box, i) => box with { Look = Inspector.Looks.Of(drawn[i], window, ours.Contains) })];
            }
            PixelSize pixels = new(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
            using RenderTargetBitmap bitmap = new(pixels, new Vector(96 * scale, 96 * scale));
            bitmap.Render(window);
            using MemoryStream png = new();
            bitmap.Save(png, PngBitmapEncoderOptions.Default);
            return new PreviewReply
            {
                Kind = PreviewKinds.Frame,
                Sequence = request.Sequence,
                Png = png.ToArray(),
                Scale = scale,
                Elements = boxes,
                Asked = request.Asked,
                Shown = parts,
                Values = request.Asked is { } asked && root is IVisualTreeElement made && At(made, asked, file) is { } element ? ValuesOf(element) : null,
                Notes = notes.Count > 0 ? notes : null,
            };
        }
        finally
        {
            window.Close();
            handler.DisconnectHandler();
        }
    }

    private static void Settle()
    {
        for (int round = 0; round < Settling; round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>The parts of the page chosen shown, and the one pressed on where the frame was; what the frame then shows of them.</summary>
    private static PreviewShown Choose(IVisualTreeElement page, AvaloniaWindow window, MauiPreviewRequest request, Uri? file, List<PreviewNote> notes)
    {
        IReadOnlyList<PreviewSwitch> Read() => Switches.In(page, made => VisualDiagnostics.GetSourceInfo(made) is { } at && at.SourceUri == file
            ? new PreviewPlace(at.LineNumber, at.LinePosition, at.LinePosition) : null);
        return PreviewSwitches.Put(request.Choices ?? [], Read, Settle, request.Pressed, at => Switches.At(window, new Point(at.X, at.Y), Read()),
            error => notes.Add(new PreviewNote($"A part of the page was not shown: {CauseOf(error).Message}")));
    }

    /// <summary>A failure of the project's code in the dispatcher's jobs as the page is laid out, kept as the frame's error.</summary>
    public void Failed(Exception error) => failed ??= error;

    /// <summary>The project's App with App.xaml's text as it stands loaded onto it, its resources what the page is drawn
    /// with; loaded again only when the text, platform or idiom changes (its OnPlatform and OnIdiom are read as it loads).
    /// A text that does not load leaves the last that did, and says so with the frame.</summary>
    private MauiApplication Application(MauiPreviewRequest request)
    {
        MauiApplication application = MauiApplication.Current ?? (MauiApplication)Uninitialized(appType ?? typeof(MauiApplication));
        if (request.Application is not { } source || applicationLoaded == (source.Xaml, request.Platform, request.Idiom))
        {
            return application;
        }
        applicationLoaded = (source.Xaml, request.Platform, request.Idiom);
        applicationProblem = null;
        // The theme drawn in before is none App.xaml asked for.
        application.UserAppTheme = AppTheme.Unspecified;
        try
        {
            Load(application, source.Xaml);
            ownTheme = application.UserAppTheme;
        }
        catch (Exception error) when (error is XamlParseException or TargetInvocationException or XmlException or InvalidOperationException)
        {
            Exception cause = error is TargetInvocationException { InnerException: { } inner } ? inner : error;
            applicationProblem = $"Drawn without App.xaml's resources, which did not load: {Message(cause)}";
        }
        return application;
    }

    /// <summary>The file's root: its x:Class made without its constructor, or MAUI's own type of the root's name where it
    /// names no class of the project's, the text loaded onto it and the C# extension properties it sets set; null for a file
    /// with no root.</summary>
    private object? Root(string xaml, IReadOnlyList<MauiPreviewExtension>? extensions)
    {
        if (RootOf(xaml) is not ({ } rootName, var xClass))
        {
            return null;
        }
        Type? type = (xClass is null ? null : project.GetType(xClass)) ?? typeof(ContentPage).Assembly.GetType("Microsoft.Maui.Controls." + rootName);
        if (type is null)
        {
            throw new XamlParseException($"Type {rootName} not found: the file's x:Class is not in the project's last build");
        }
        object root = typeof(MauiApplication).IsAssignableFrom(type) ? MauiApplication.Current ?? Uninitialized(type) : Uninitialized(type);
        if (root is MauiApplication)
        {
            return root;
        }
        Load(root, xaml);
        if (extensions is { Count: > 0 } && root is IVisualTreeElement tree)
        {
            SetExtensions(tree, extensions, VisualDiagnostics.GetSourceInfo(root)?.SourceUri);
        }
        return root;
    }

    /// <summary>The name of a text's root element and its x:Class; null for a text with no root.</summary>
    private static (string Name, string? Class)? RootOf(string xaml)
    {
        using XmlReader reader = XmlReader.Create(new StringReader(xaml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        return reader.MoveToContent() == XmlNodeType.Element
            ? (reader.LocalName, reader.GetAttribute("Class", Xaml2009) ?? reader.GetAttribute("Class", Xaml2006))
            : null;
    }

    /// <summary>A view the page includes edited since the build: its type's text as sent, the source its elements are made
    /// from, and why that text does not load once tried (null where it loads), said once.</summary>
    private sealed class Viewed(MauiPreviewView view, Uri source)
    {
        public MauiPreviewView View { get; } = view;

        public Uri Source { get; } = source;

        public bool Tried { get; set; }

        public string? Refused { get; set; }

        public bool Said { get; set; }
    }

    /// <summary>Each of the project's own views the page includes that was edited since the build, wherever the page's text
    /// or an included view's makes one, drawn from its text as sent (<see cref="MauiPreviewRequest.Included"/>): MAUI's
    /// runtime loader makes it by its constructor, from the last build's XAML, so its text is loaded again onto it
    /// (<see cref="Remade"/>); every other view stays as built, its text placing what it holds. The notes returned say
    /// what a view remade leaves out, or why one is drawn as built.</summary>
    private List<PreviewNote> Include(object root, MauiPreviewRequest request)
    {
        List<PreviewNote> notes = [];
        if (request.Included is not { Count: > 0 } included || root is not IVisualTreeElement tree || VisualDiagnostics.GetSourceInfo(root) is not { SourceUri: { } page })
        {
            return notes;
        }
        Dictionary<Type, Viewed> views = [];
        Dictionary<Uri, string> texts = new() { [page] = request.Xaml };
        foreach (MauiPreviewView view in included)
        {
            if (RootOf(view.Xaml) is (_, { } name) && project.GetType(name) is { } type && type != root.GetType() && typeof(BindableObject).IsAssignableFrom(type)
                && SourceOf(type) is { } source)
            {
                texts.TryAdd(source, view.Xaml);
                if (view.Edited)
                {
                    views.TryAdd(type, new Viewed(view, source));
                }
            }
        }
        if (views.Count > 0)
        {
            Include(tree, views, texts, page, [], notes);
        }
        return notes;
    }

    /// <summary>The source MAUI gives the elements made from a class's XAML, its build's and its text's alike: the file its
    /// code-behind names, in its assembly; null for a class of no XAML file.</summary>
    private static Uri? SourceOf(Type type) => type.GetCustomAttribute<XamlFilePathAttribute>(inherit: false)?.FilePath is { Length: > 0 } path
        ? new Uri($"{path};assembly={type.Assembly.GetName().Name}", UriKind.Relative)
        : null;

    /// <summary>The views under an element remade from their text, then those under each in turn; a view is never remade
    /// inside one of its own type.</summary>
    /// <param name="texts">The texts elements were made from, by the source their places name.</param>
    private void Include(IVisualTreeElement element, Dictionary<Type, Viewed> views, Dictionary<Uri, string> texts, Uri page, HashSet<Type> making, List<PreviewNote> notes)
    {
        foreach (IVisualTreeElement child in element.GetVisualChildren().ToList())
        {
            Type type = child.GetType();
            bool remade = child is BindableObject view && !making.Contains(type) && views.TryGetValue(type, out Viewed? viewed) && Remade(view, viewed, texts, page, notes);
            if (remade)
            {
                making.Add(type);
            }
            Include(child, views, texts, page, making, notes);
            if (remade)
            {
                making.Remove(type);
            }
        }
    }

    /// <summary>A view made from the last build's XAML loaded again from its text, in place, so what holds it (a layout,
    /// a binding, an x:Reference) holds it still: what its build's XAML and constructor set on it is cleared, and its root's
    /// handlers unhooked, but what the text making it sets (an attribute, a property element, content), which stands after
    /// its own text as MAUI sets it; its place stays the one that text gives it. Whether it was remade: not where its text
    /// does not load, nor where the text making it is not one sent.</summary>
    private bool Remade(BindableObject view, Viewed viewed, Dictionary<Uri, string> texts, Uri page, List<PreviewNote> notes)
    {
        if (VisualDiagnostics.GetSourceInfo(view) is not { SourceUri: { } holder } place || !texts.TryGetValue(holder, out string? making))
        {
            return false;
        }
        string file = Path.GetFileName(viewed.View.Path);
        if (!viewed.Tried)
        {
            viewed.Tried = true;
            viewed.Refused = Refusal(view.GetType(), viewed.View.Xaml);
        }
        if (!viewed.Said)
        {
            viewed.Said = true;
            notes.Add(new PreviewNote(viewed.Refused is { } refused
                ? $"{file} did not load, so it is drawn as last built: {refused}"
                : $"{file} is drawn as edited, without what its constructor sets on it", holder == page ? place.LineNumber : null));
        }
        if (viewed.Refused is not null)
        {
            return false;
        }
        HashSet<string> set = SetBy(making, place.LineNumber, place.LinePosition, view.GetType());
        List<(BindableProperty Property, object? Value)> kept = [];
        foreach (BindableProperty property in PropertiesOf(view.GetType()))
        {
            if (!view.IsSet(property))
            {
                continue;
            }
            if (set.Contains(property.PropertyName))
            {
                kept.Add((property, view.GetValue(property)));
            }
            else if (!property.IsReadOnly)
            {
                view.ClearValue(property);
            }
        }
        if (view is VisualElement visual && !set.Contains(nameof(VisualElement.Resources)))
        {
            visual.Resources = [];
        }
        MauiNameScope.SetNameScope(view, new MauiNameScope());
        Unhook(view, viewed.View.Xaml);
        try
        {
            Load(view, viewed.View.Xaml);
        }
        catch (Exception error) when (error is XamlParseException or TargetInvocationException or XmlException or InvalidOperationException)
        {
            throw new InvalidOperationException($"{file} did not load: {Described(error)}", error);
        }
        VisualDiagnostics.RegisterSourceInfo(view, holder, place.LineNumber, place.LinePosition);
        foreach ((BindableProperty property, object? value) in kept)
        {
            if (!Equals(view.GetValue(property), value))
            {
                view.SetValue(property, value);
            }
        }
        if (viewed.View.Extensions is { Count: > 0 } extensions && view is IVisualTreeElement tree)
        {
            SetExtensions(tree, extensions, viewed.Source);
        }
        return true;
    }

    /// <summary>Each handler a view's text gives its root's events let go of before the text is loaded again, as its build
    /// hooked the same where that text did, so none runs twice.</summary>
    private static void Unhook(object view, string xaml)
    {
        using XmlReader reader = XmlReader.Create(new StringReader(xaml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        if (reader.MoveToContent() != XmlNodeType.Element)
        {
            return;
        }
        Type type = view.GetType();
        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI.Length == 0 && type.GetEvent(reader.LocalName) is { EventHandlerType: { } handler } handled
                && type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(m => m.Name == reader.Value)
                    .Select(m => Delegate.CreateDelegate(handler, view, m, throwOnBindFailure: false)).OfType<Delegate>().FirstOrDefault() is { } hooked)
            {
                handled.RemoveEventHandler(view, hooked);
            }
        }
    }

    /// <summary>Why a view's text does not load, tried on an instance of its own made without its constructor; null where it
    /// loads.</summary>
    private string? Refusal(Type type, string xaml)
    {
        try
        {
            Load(Uninitialized(type), xaml);
            return null;
        }
        catch (Exception error) when (error is XamlParseException or TargetInvocationException or XmlException or InvalidOperationException)
        {
            return Described(error);
        }
    }

    /// <summary>The properties a text sets on the element it makes at a line and column, by name: each attribute's (a
    /// design one's too, which the loader sets), each property element's, and the content property's where it holds
    /// content.</summary>
    private static HashSet<string> SetBy(string xaml, int line, int column, Type type)
    {
        HashSet<string> set = new(StringComparer.Ordinal);
        using XmlReader reader = XmlReader.Create(new StringReader(xaml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, IgnoreComments = true });
        IXmlLineInfo at = (IXmlLineInfo)reader;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || at.LineNumber != line || at.LinePosition != column)
            {
                continue;
            }
            string name = reader.LocalName;
            bool empty = reader.IsEmptyElement;
            int depth = reader.Depth;
            while (reader.MoveToNextAttribute())
            {
                if (reader.NamespaceURI is not (Xmlns or Xaml2009 or Xaml2006 or Compatibility))
                {
                    set.Add(reader.LocalName);
                }
            }
            if (empty)
            {
                return set;
            }
            string? content = type.GetCustomAttribute<ContentPropertyAttribute>(inherit: true)?.Name;
            while (reader.Read() && reader.Depth > depth)
            {
                if (reader.Depth != depth + 1)
                {
                    continue;
                }
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName.StartsWith(name + ".", StringComparison.Ordinal))
                {
                    set.Add(reader.LocalName[(name.Length + 1)..]);
                }
                else if (reader.NodeType is XmlNodeType.Element or XmlNodeType.Text or XmlNodeType.CDATA && content is not null)
                {
                    set.Add(content);
                }
            }
            return set;
        }
        return set;
    }

    /// <summary>The bindable properties a type and its bases declare.</summary>
    private static IEnumerable<BindableProperty> PropertiesOf(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(f => f.FieldType == typeof(BindableProperty)).Select(f => f.GetValue(null)).OfType<BindableProperty>();

    /// <summary>Each C# extension property set on an element, or one under it, that MAUI made at its place in the text of
    /// <paramref name="document"/>, by its class's own static setter, its value converted as its type converts text; one
    /// whose class or setter the build lacks, or whose type converts no text, is left unset, as the text sent left it out.</summary>
    private static void SetExtensions(IVisualTreeElement element, IReadOnlyList<MauiPreviewExtension> extensions, Uri? document)
    {
        if (VisualDiagnostics.GetSourceInfo(element) is { } source && source.SourceUri == document)
        {
            foreach (MauiPreviewExtension set in extensions)
            {
                if (set.Line == source.LineNumber && set.From <= source.LinePosition && source.LinePosition <= set.To)
                {
                    Set(element, set);
                }
            }
        }
        foreach (IVisualTreeElement child in element.GetVisualChildren())
        {
            SetExtensions(child, extensions, document);
        }
    }

    private static void Set(object element, MauiPreviewExtension set)
    {
        MethodInfo? setter = Type.GetType(set.Class)?.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m => m.Name == "set_" + set.Property
            && m.GetParameters() is [{ ParameterType: var receiver }, _] && receiver.FullName == set.Receiver && receiver.IsInstanceOfType(element));
        if (setter?.GetParameters()[1].ParameterType is not { } type)
        {
            return;
        }
        if (type == typeof(string))
        {
            setter.Invoke(null, [element, set.Value]);
        }
        else if (TypeDescriptor.GetConverter(type) is { } converter && converter.CanConvertFrom(typeof(string)))
        {
            setter.Invoke(null, [element, converter.ConvertFromInvariantString(set.Value)]);
        }
    }

    /// <summary>A class made as its nearest base of MAUI's own makes it: its own constructor never run.</summary>
    private static object Uninitialized(Type type)
    {
        object made = RuntimeHelpers.GetUninitializedObject(type);
        Type? maui = type;
        while (maui is not null && maui.Assembly != typeof(ContentPage).Assembly)
        {
            maui = maui.BaseType;
        }
        ConstructorInfo constructor = maui?.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Type.EmptyTypes)
            ?? throw new InvalidOperationException($"{type.Name} derives from no class of MAUI's that can be made without arguments");
        constructor.Invoke(made, null);
        return made;
    }

    /// <summary>The text loaded onto an object by MAUI's runtime loader with its design properties (d:Text,
    /// d:BindingContext) honoured, as a designer asks, the project's assembly where its namespaces are mapped.</summary>
    private void Load(object root, string xaml)
    {
        MethodInfo? design = typeof(Extensions).Assembly.GetType("Microsoft.Maui.Controls.Xaml.XamlLoader")?
            .GetMethod("Load", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, [typeof(object), typeof(string), typeof(Assembly), typeof(bool)]);
        if (design is not null)
        {
            design.Invoke(null, [root, xaml, project, true]);
            return;
        }
        typeof(Extensions).GetMethods().Single(m => m.Name == "LoadFromXaml" && m.GetParameters()[1].ParameterType == typeof(string))
            .MakeGenericMethod(root.GetType()).Invoke(null, [root, xaml]);
    }

    /// <summary>Each element MAUI made from the file's text (<paramref name="file"/>, not a view's it includes), with its line
    /// and column there and its box in the window, and the control that draws it.</summary>
    private static void Walk(IVisualTreeElement element, AvaloniaWindow window, List<PreviewBox> boxes, List<Avalonia.Visual> drawn, Uri? file)
    {
        if (VisualDiagnostics.GetSourceInfo(element) is { } source && source.SourceUri == file && element is IView { Handler: { } handler })
        {
            Control? control = (handler as IViewHandler)?.ContainerView as Control ?? handler.PlatformView as Control;
            if (control is not null && control.TranslatePoint(new Point(0, 0), window) is { } at)
            {
                boxes.Add(new PreviewBox(source.LineNumber, source.LinePosition, at.X, at.Y, control.Bounds.Width, control.Bounds.Height));
                drawn.Add(control);
            }
        }
        foreach (IVisualTreeElement child in element.GetVisualChildren())
        {
            Walk(child, window, boxes, drawn, file);
        }
    }

    /// <summary>The first element MAUI made at a place of the file's text; null where it made none there.</summary>
    private static Element? At(IVisualTreeElement element, PreviewPlace place, Uri? file)
    {
        if (element is Element made && VisualDiagnostics.GetSourceInfo(element) is { } source && source.SourceUri == file && source.LineNumber == place.Line
            && place.From <= source.LinePosition && source.LinePosition <= place.To)
        {
            return made;
        }
        foreach (IVisualTreeElement child in element.GetVisualChildren())
        {
            if (At(child, place, file) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    /// <summary>Every bindable property of an element with its value, as the inspector in a running app tells them.</summary>
    private static JsonElement ValuesOf(Element element) => JsonSerializer.SerializeToElement(InspectorDetails.Properties(element), PeerJson.Options);

    /// <summary>An assembly's types that load here: a platform's build has types of its platform (an Android activity)
    /// that no plain .NET has, which no page needs.</summary>
    internal static IEnumerable<Type> Loadable(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partly)
        {
            return partly.Types.OfType<Type>();
        }
    }

    private static PreviewReply Nothing(int sequence, string why) => new() { Kind = PreviewKinds.Nothing, Sequence = sequence, Message = why };

    /// <summary>What a failure came from, past the reflection that invoked it.</summary>
    private static Exception CauseOf(Exception error) => error is TargetInvocationException { InnerException: { } inner } ? inner : error;

    /// <summary>The line and column a failure's XAML reader gave it; null where it gave none.</summary>
    private static (int Line, int Column)? PlaceOf(Exception cause) => cause switch
    {
        XamlParseException { XmlInfo: { } info } when info.HasLineInfo() => (info.LineNumber, info.LinePosition),
        XmlException xml when xml.LineNumber > 0 => (xml.LineNumber, xml.LinePosition),
        _ => null,
    };

    /// <summary>A view's failure as a note or an error says it: its type and message, then its place in the view's text.</summary>
    private static string Described(Exception error)
    {
        Exception cause = CauseOf(error);
        return PlaceOf(cause) is (int line, int column)
            ? $"{cause.GetType().Name}: {Message(cause)} (line {line}, column {column})"
            : $"{cause.GetType().Name}: {Message(cause)}";
    }

    /// <summary>An error's answer: its type and message, with its line and column where the XAML's reader gave them.</summary>
    private static PreviewReply Error(int sequence, Exception error)
    {
        Exception cause = CauseOf(error);
        (int Line, int Column)? at = PlaceOf(cause);
        return new PreviewReply
        {
            Kind = PreviewKinds.Error,
            Sequence = sequence,
            Message = $"{cause.GetType().Name}: {Message(cause)}",
            Line = at?.Line,
            Column = at?.Column,
        };
    }

    /// <summary>An error's message without the place MAUI's loader writes before it, or an XML reader after it, which the
    /// answer gives apart.</summary>
    private static string Message(Exception error) => PlaceSuffix().Replace(PlacePrefix().Replace(error.Message, string.Empty), string.Empty);

    [GeneratedRegex(@"^Position \d+:\d+\. ")]
    private static partial Regex PlacePrefix();

    [GeneratedRegex(@"\s*Line \d+, position \d+\.$")]
    private static partial Regex PlaceSuffix();
}
