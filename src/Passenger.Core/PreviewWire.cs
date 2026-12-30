using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

// What Passenger and its own previewers (WPF's, MAUI's) say to each other, one definition for every end: the App compiles
// it with Core, each previewer as a linked file. One JSON object a line each way over the previewer's standard input and
// output: Passenger sends the file's text as it stands (a PreviewRequest of the previewer's own) whenever it, the window's
// scale or what the preview is drawn as changes; the previewer answers the newest it has read (PreviewReply, by its
// sequence): a frame, the error that kept the XAML from loading, or why there is nothing to draw.
namespace Passenger.Core;

/// <summary>A XAML file to draw: its text as it stands, the application's definition (App.xaml) whose resources it sees,
/// and the scale the pane's window draws at; what else a previewer is told is its own request's.</summary>
public abstract record PreviewRequest
{
    public required int Sequence { get; init; }

    public required string Path { get; init; }

    public required string Xaml { get; init; }

    public PreviewSource? Application { get; init; }

    public double Scale { get; init; } = 1;

    /// <summary>Whether the page is drawn dark or light; null for the theme the app asks for, else the system's.</summary>
    public bool? Dark { get; init; }

    public bool SystemDark { get; init; }

    /// <summary>The element whose properties are asked for with the frame; null for none.</summary>
    public PreviewPlace? Asked { get; init; }

    /// <summary>The page's parts chosen to be shown (a tab not its first), one inside another after it.</summary>
    public IReadOnlyList<PreviewChoice>? Choices { get; init; }

    /// <summary>Where the frame was pressed, which shows the part pressed on; null for no press.</summary>
    public PreviewPoint? Pressed { get; init; }

    /// <summary>Whether each element's look is asked for with its box (<see cref="PreviewBox.Look"/>).</summary>
    public bool Looks { get; init; }

    /// <summary>The language the page is drawn in, by its culture's name; null for the system's.</summary>
    public string? Language { get; init; }
}

/// <summary>Another XAML file the drawing reads (App.xaml): its path, its text, open or on disk, and the URI it has in its
/// project's assembly where the previewer resolves URIs in it against one.</summary>
public sealed record PreviewSource(string Path, string Xaml, string? BaseUri = null);

/// <summary>The previewer's answer to the newest request it read. A frame is a PNG at 96 DPI of <see cref="Scale"/> times
/// the design's size, with the boxes of the file's elements drawn in it; an error says what the XAML did not load for,
/// with its line and column (from 1, as XML readers count the text sent) when it has them; nothing says why there is
/// nothing to draw; values follow a frame (<see cref="PreviewKinds.Values"/>).</summary>
public sealed record PreviewReply
{
    public required string Kind { get; init; }

    public required int Sequence { get; init; }

    public byte[]? Png { get; init; }

    public double Scale { get; init; } = 1;

    public IReadOnlyList<PreviewBox>? Elements { get; init; }

    public string? Message { get; init; }

    public int? Line { get; init; }

    public int? Column { get; init; }

    /// <summary>The element whose properties were asked for (<see cref="PreviewRequest.Asked"/>).</summary>
    public PreviewPlace? Asked { get; init; }

    /// <summary>Its properties, each as the framework's inspector tells it of a running app (its PropertyValue), where the frame
    /// has the element: with the frame, or after it (<see cref="PreviewKinds.Values"/>).</summary>
    public JsonElement? Values { get; init; }

    /// <summary>Which of the page's parts the frame shows (<see cref="PreviewSwitches"/>).</summary>
    public PreviewShown? Shown { get; init; }

    /// <summary>Whether the page's theme can be chosen, else why not (<see cref="PreviewThemes"/>), from a previewer whose
    /// framework leaves it to the app; null from one that draws any page in either.</summary>
    public string? Theme { get; init; }

    /// <summary>What the frame was drawn without (App.xaml's resources, a design-time data context that did not load).</summary>
    public IReadOnlyList<PreviewNote>? Notes { get; init; }
}

/// <summary>Something the frame was drawn without and why, with the line of the file's element it is about where it has
/// one (from 1, as XML readers count, in the text sent).</summary>
public sealed record PreviewNote(string Message, int? Line = null);

/// <summary>An element of the file the frame draws: where its start tag is (line and column from 1, as XML readers count,
/// at its name) and its box in the frame, in the design's units (the frame's pixels over its scale).</summary>
public sealed record PreviewBox(int Line, int Column, double X, double Y, double Width, double Height)
{
    /// <summary>How it is drawn, where the request asks (<see cref="PreviewRequest.Looks"/>).</summary>
    public ElementLook? Look { get; init; }
}

/// <summary>Whether a page is drawn in the theme chosen for it, or what keeps it in one.</summary>
public static class PreviewThemes
{
    public const string Chosen = "chosen";

    /// <summary>The app asks for no theme, and a choice would change how all its controls look.</summary>
    public const string Unasked = "unasked";

    /// <summary>The framework the app runs on has none.</summary>
    public const string Missing = "missing";

    /// <summary>The page asks for one itself, which wins over the app's in the running app too.</summary>
    public const string Page = "page";
}

public static class PreviewKinds
{
    public const string Frame = "frame";
    public const string Error = "error";
    public const string Nothing = "nothing";

    /// <summary>The properties asked for with the frame just answered, told after it, so none slow to read holds it.</summary>
    public const string Values = "values";
}

/// <summary>The wire's rules: its answers' type, the largest frame drawn, and a previewer's start, which keeps standard
/// output for the protocol alone.</summary>
public static class PreviewWire
{
    /// <summary>The largest side a frame is drawn at, in pixels.</summary>
    public const int Largest = 8192;

    /// <summary>An answer's line as Passenger reads it.</summary>
    public static JsonTypeInfo<PreviewReply> Reply { get; } = PeerJson.Of<PreviewReply>();

    /// <summary>Why a design of this size, in its units, is not drawn at this scale; null for one that is.</summary>
    public static string? TooLarge(double width, double height, double scale) =>
        width * scale > Largest || height * scale > Largest ? string.Create(CultureInfo.InvariantCulture, $"The design is too large to draw: {width:0} × {height:0}") : null;

    /// <summary>A previewer's exit code where the project's assembly did not load.</summary>
    public const int ProjectUnloaded = 3;

    /// <summary>The project's assembly a previewer draws, loaded by <paramref name="load"/>; null where it does not load, why
    /// said in its log, the previewer then ending with <see cref="ProjectUnloaded"/>.</summary>
    public static System.Reflection.Assembly? Project(string path, Func<string, System.Reflection.Assembly> load)
    {
        try
        {
            return load(path);
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or ArgumentException)
        {
            StandardOutput.Log.WriteLine($"The project's assembly {path} did not load: {error.Message}");
            return null;
        }
    }

    /// <summary>The project's assembly by its name, as its dependencies list it, so it is the one the runtime binds its types
    /// to; from its path when they do not.</summary>
    public static System.Reflection.Assembly ByName(string path)
    {
        try
        {
            return System.Reflection.Assembly.Load(new System.Reflection.AssemblyName(Path.GetFileNameWithoutExtension(path)));
        }
        catch (FileNotFoundException)
        {
            return System.Reflection.Assembly.LoadFrom(path);
        }
    }

    /// <summary>The previewer's start: an exception that ends it said whole in its log, then in the one line Passenger
    /// shows of a previewer that ended; standard output the protocol's alone, in UTF-8 (<see cref="StandardOutput.Take(string)"/>),
    /// whatever else writes there (the project's own code, a program it starts, the C library) said in the log as the
    /// previewed code's. The protocol's writer and the requests' reader; the previewer's own words go to
    /// <see cref="StandardOutput.Log"/>.</summary>
    public static (TextWriter Protocol, TextReader Requests) Start()
    {
        TextWriter log = StandardOutput.Log;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            log.WriteLine(e.ExceptionObject);
            log.WriteLine(e.ExceptionObject is Exception error ? $"The previewer failed: {error.GetType().Name}: {error.Message}" : "The previewer failed");
        };
        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        TextWriter protocol = new StreamWriter(StandardOutput.Take(PreviewedCodeWrote), utf8) { AutoFlush = true };
        TextReader requests = new StreamReader(Console.OpenStandardInput(), utf8);
        return (protocol, requests);
    }

    /// <summary>How the log begins a line the previewed code wrote to the console or the standard output.</summary>
    public const string PreviewedCodeWrote = "the previewed code wrote: ";

    /// <summary>An answer written as its line, whole, whichever thread answers.</summary>
    public static void Answer(TextWriter protocol, PreviewReply reply)
    {
        string line = JsonSerializer.Serialize(reply, Reply);
        lock (protocol)
        {
            protocol.WriteLine(line);
        }
    }
}
