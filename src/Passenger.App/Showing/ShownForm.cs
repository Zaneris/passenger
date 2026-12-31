using Passenger.App.WinForms;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.Text;
using Passenger.Workspace.WinForms;

namespace Passenger.App.Showing;

/// <summary>A Windows Forms form drawn apart from the window: a design of its own over the form's files, in no pane, with
/// nothing chosen in it.</summary>
internal sealed class ShownForm : IShownView
{
    /// <summary>How long a designer may take to start and draw.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private readonly FormDesign design;
    private readonly Func<string, bool> unsaved;
    private bool started;

    /// <param name="design">A design no pane shows, which asks for its components' looks.</param>
    /// <param name="unsaved">Whether a file has changes not saved.</param>
    public ShownForm(FormDesign design, ShownAs how, Func<string, bool> unsaved)
    {
        this.design = design;
        this.unsaved = unsaved;
        design.Scaling = how.Scale;
        design.Speak(how.Language);
    }

    public async Task<ShownPicture> DrawAsync(CancellationToken cancel)
    {
        UiThread.Check();
        if (!started)
        {
            started = true;
            await design.StartAsync();
        }
        else
        {
            await design.FollowBuildAsync();
        }
        await design.UpdateAsync();
        Deadline limit = Deadline.In(Limit);
        while (design.Running && !design.Answers && !limit.Passed)
        {
            await ShownViews.Until(() => !design.Running || design.Answers, limit.Left, cancel, look => design.Changed += look, look => design.Changed -= look);
        }
        if (!design.Running)
        {
            throw new RefusedException(design.Status);
        }
        if (!design.Answers)
        {
            throw ShownViews.Late(Path.GetFileName(design.Files.Code), Limit, design.Status);
        }
        ShownPicture picture = new(design.Files.Designer)
        {
            Unsaved = unsaved(design.Files.Designer) || unsaved(design.Files.Code),
            Mistakes = [.. design.Notes.Select(n => n.English)],
        };
        if (design.Frame is not { } frame || design.Status == FormWords.DidNotLoad)
        {
            return picture.Mistakes.Count > 0 ? picture : picture with { Mistakes = [design.Status.English] };
        }
        DesignedBox root = design.Components.First(c => c.Field.Length == 0);
        return picture with
        {
            Pixels = ShownPixels.Of(frame, frame.PixelSize.Width / root.Width),
            Checked = true,
            Width = root.Width,
            Height = root.Height,
            Origin = (root.ClientX ?? 0, root.ClientY ?? 0),
            Parts = Parts(design, root),
            Notes = design.Scale == FormScale.None ? [] : ["It is drawn scaled, as its app scales it to its font, so its places are not its code's"],
        };
    }

    /// <summary>The form's components that are drawn as its picture's parts: each on the line that sets its place, else the one
    /// that makes it.</summary>
    private static IReadOnlyList<ShownPart> Parts(FormDesign design, DesignedBox root)
    {
        string named = design.Files.Class[(design.Files.Class.LastIndexOfAny(['.', '+']) + 1)..];
        Dictionary<string, int> placed = new(StringComparer.Ordinal);
        List<ShownPart> parts = [];
        foreach (DesignedBox box in design.Components.Where(c => c is { Width: > 0, Height: > 0 }))
        {
            placed[box.Field] = parts.Count;
            LookBox at = new(box.X, box.Y, box.Width, box.Height);
            parts.Add(new ShownPart(box.Type, at)
            {
                Name = box.Field.Length == 0 ? named : box.Field,
                Line = LineOf(design.Source, design.Drawn, box.Field),
                Text = box.Look?.Words is { Count: > 0 } words ? string.Join(' ', words.Select(w => w.Text)) : box.Stopped?.Said.English,
                Holder = box.Field.Length == 0 ? null : placed.TryGetValue(box.Parent ?? string.Empty, out int holder) ? holder : placed.GetValueOrDefault(root.Field),
                Look = box.Look ?? new ElementLook(),
            });
        }
        return parts;
    }

    private static int? LineOf(DesignerSource? source, TextSnapshot? text, string field)
    {
        int? at = source is null ? null : field.Length == 0 ? source.SetAt(field, "ClientSize") ?? source.MadeAt(field) : source.SetAt(field, "Location") ?? source.SetAt(field, "Dock") ?? source.MadeAt(field);
        return at is { } offset && text is not null ? text.GetPosition(offset).Line + 1 : null;
    }

    public void Dispose() => design.Dispose();
}
