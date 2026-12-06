using System.Reflection;
using Passenger.Core;

namespace Passenger.Inspector.WinUI;

/// <summary>A picture of one of a WinUI app's windows as the app itself draws it, through WinUI's own RenderTargetBitmap, so
/// it is the same on the screen, behind other windows or on a desktop of its own: the window's content and all it holds,
/// drawn whole at the scale <see cref="Serving.PictureOf"/> gives, the most WinUI draws it at, then cropped to the part it
/// keeps. WinUI draws it on its UI thread in a frame of its own, which the inspector waits for off that thread.</summary>
internal static class Pictures
{
    /// <summary>How long WinUI has to draw a picture.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>What a picture draws: the window's content, its size in the window's units, the pixels a unit asked for, and
    /// the part of it kept.</summary>
    private sealed record Plan(object Content, double Width, double Height, double Scale, Box Area);

    public static async Task<Reply> TakeAsync(Inspector inspector, UiQueue ui, Request request)
    {
        try
        {
            Plan plan = await ui.Run(() => PlanOf(inspector, request));
            (object bitmap, Task rendered) = await ui.Run(() =>
            {
                object made = Activator.CreateInstance(Projected.Type("Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap")
                    ?? throw new TypeLoadException("The app's WinUI has no RenderTargetBitmap"))!;
                object rendering = Projected.Call(made, "RenderAsync", plan.Content, (int)Math.Ceiling(plan.Width * plan.Scale), (int)Math.Ceiling(plan.Height * plan.Scale))!;
                return (made, Awaited(rendering, null));
            });
            await rendered.WaitAsync(Patience);
            (Task pixels, int width, int height) = await ui.Run(() => (Awaited(Projected.Call(bitmap, "GetPixelsAsync")!, Projected.Type("Windows.Storage.Streams.IBuffer")),
                Projected.Get(bitmap, "PixelWidth") is int across ? across : 0, Projected.Get(bitmap, "PixelHeight") is int down ? down : 0));
            await pixels.WaitAsync(Patience);
            byte[] bytes = Bytes(pixels.GetType().GetProperty("Result")!.GetValue(pixels)!);
            if (width < 1 || height < 1 || bytes.Length < width * height * 4)
            {
                throw new Refusal("WinUI drew the window empty");
            }
            return new Reply { Id = request.Id, Picture = Cropped(bytes, width, height, plan) };
        }
        catch (TimeoutException)
        {
            return new Reply { Id = request.Id, Error = $"WinUI drew no picture of the window within {Patience.TotalSeconds:0} s" };
        }
        catch (Exception error)
        {
            return Serving.Failed(request, error);
        }
    }

    private static Plan PlanOf(Inspector inspector, Request request)
    {
        Visual shown = inspector.Find(request.Element) ?? throw new Refusal(Words.ElementGone);
        Visual top = Inspector.TopOf(shown) ?? throw Serving.NoWindow(Shown.Called(inspector, shown));
        object? xamlRoot = inspector.ContentObjectOf(top) is { } made ? Projected.Get(made, "XamlRoot") : null;
        object content = (xamlRoot is null ? null : Projected.Get(xamlRoot, "Content")) ?? throw new Refusal($"{top} shows nothing yet");
        double scaling = Projected.Get(xamlRoot!, "RasterizationScale") is double rasterized ? rasterized : 1;
        object? size = Projected.Get(xamlRoot!, "Size");
        double width = Projected.Number(size, "Width");
        double height = Projected.Number(size, "Height");
        if (width < 1 || height < 1)
        {
            throw new Refusal($"{top} is not laid out yet");
        }
        Box? box = Inspector.IsWindow(shown) || inspector.ContentOf(top) == shown ? null : inspector.ObjectOf(shown) is { } element ? Shown.BoxIn(element) : null;
        (Box area, double scale) = Serving.PictureOf(request, box, Shown.Called(inspector, shown), width, height, scaling);
        return new Plan(content, width, height, scale, area);
    }

    /// <summary>A WinRT action's or operation's task, through the projection's own AsTask; an operation's of the result type
    /// named.</summary>
    private static Task Awaited(object operation, Type? result)
    {
        MethodInfo[] asTask = Projected.Type("System.WindowsRuntimeSystemExtensions")?.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == "AsTask" && m.GetParameters().Length == 1).ToArray() ?? [];
        MethodInfo method = result is null
            ? asTask.First(m => !m.IsGenericMethodDefinition && m.GetParameters()[0].ParameterType.IsInstanceOfType(operation))
            : asTask.First(m => m.IsGenericMethodDefinition && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1").MakeGenericMethod(result);
        return (Task)method.Invoke(null, [operation])!;
    }

    /// <summary>An IBuffer's bytes, through the projection's own ToArray.</summary>
    private static byte[] Bytes(object buffer) =>
        (byte[])Projected.CallStatic("System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions", "ToArray", buffer)!;

    private static Picture Cropped(byte[] pixels, int drawnWidth, int drawnHeight, Plan plan)
    {
        PicturePart part = Serving.PartOf(plan.Area, drawnWidth / plan.Width, drawnWidth, drawnHeight);
        int stride = drawnWidth * 4;
        byte[] png = PngFiles.OfBgra(pixels.AsSpan((part.Y * stride) + (part.X * 4)), part.Width, part.Height, stride);
        return new Picture(png, part.Width, part.Height, part.Scale, part.Area);
    }
}
