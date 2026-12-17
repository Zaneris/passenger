using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Passenger.Core;

namespace Passenger.FormStandIns;

/// <summary>The designer's start where Windows Forms does not run: Windows Forms' own facts read, Avalonia set up headless
/// with Skia to draw, and requests read from standard input on a thread of their own until Passenger closes it, the newest
/// answered on this one. Standard output is the protocol's alone.</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        (TextWriter protocol, TextReader input) = PreviewWire.Start();
        int? major = null;
        if (args is ["--windows-forms", { } version] && int.TryParse(version, NumberStyles.Integer, CultureInfo.InvariantCulture, out int given))
        {
            major = given;
        }
        else if (args.Length > 0)
        {
            StandardOutput.Log.WriteLine("Usage: Passenger.FormStandIns [--windows-forms MAJOR]");
            return 2;
        }
        OwnNatives.Use(typeof(SkiaSharp.SKImageInfo).Assembly, typeof(HarfBuzzSharp.Blob).Assembly);
        AppBuilder.Configure<Application>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia()
            .UseHarfBuzz()
            .WithInterFont()
            .SetupWithoutStarting();
        StandInDesigner designer = new(CarriedFacts.Read(major));
        PreviewRequests<FormDesignRequest> requests = new();
        Thread reading = new(() => requests.Read(input)) { IsBackground = true, Name = "Passenger designer requests" };
        reading.Start();
        while (requests.Next() is { } request)
        {
            FormDesignWire.Answer(protocol, designer.Draw(request));
        }
        return 0;
    }
}
