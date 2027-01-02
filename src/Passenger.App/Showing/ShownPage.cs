using Avalonia.Media.Imaging;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Syntax;

namespace Passenger.App.Showing;

/// <summary>A XAML page drawn apart from the window: a preview of its own over the page's document, in no pane, told what to
/// draw it as before it starts.</summary>
internal sealed class ShownPage : IShownView
{
    /// <summary>How long a previewer may take to start and draw.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private readonly OpenDocument document;
    private readonly XamlPreview preview;
    private readonly ShownAs how;
    private bool started;

    public ShownPage(OpenDocument document, XamlDocument xaml, ShownAs how, Func<string, IReadOnlyList<string>> programsRunning)
    {
        this.document = document;
        this.how = how;
        preview = new XamlPreview(xaml)
        {
            Looks = true,
            Language = how.Language,
            ProgramsRunning = programsRunning,
            Scaling = how.Scale,
            Dark = how.Dark,
        };
        if (how.Size is { } size)
        {
            preview.Size = new PreviewSize(size.Name, size.Width, size.Height);
            preview.Look = new MauiLook(new MauiScreen(Words.Verbatim(size.Name), size.Width, size.Height, Idiom(size)), null);
        }
    }

    /// <summary>The kind of device a MAUI page's OnIdiom reads at a size: a phone's up to 600 units across the shorter side.</summary>
    private static string Idiom(ShownSize size) => Math.Min(size.Width, size.Height) < 600 ? MauiPreview.MauiPreviewDevices.Phone : MauiPreview.MauiPreviewDevices.Tablet;

    public async Task<ShownPicture> DrawAsync(CancellationToken cancel)
    {
        UiThread.Check();
        if (XmlTree.Parse(document.Text.Snapshot.ToString()).Root?.LocalName == "Application")
        {
            throw ShownViews.OfTheApplication(document.Name);
        }
        if (!started)
        {
            started = true;
            await preview.StartAsync();
        }
        else
        {
            // A build made since, from a shell too, is drawn from; then the text as it stands now.
            await preview.BuiltAsync(shown: true);
            preview.Update();
        }
        Deadline limit = Deadline.In(Limit);
        // Looked at again as the wait ends: another load may have begun since, as the inspector's connection asks for one.
        while (preview.Running && preview.Answered != document.Text.Snapshot && !limit.Passed)
        {
            await ShownViews.Until(() => !preview.Running || preview.Answered == document.Text.Snapshot, limit.Left, cancel, look => preview.Changed += look, look => preview.Changed -= look);
        }
        if (!preview.Running)
        {
            throw preview.Offers == AppActions.RunProgram ? ShownViews.OnlyRunning(document.Name) : new RefusedException(preview.Status);
        }
        TextSnapshot text = document.Text.Snapshot;
        if (preview.Answered != text)
        {
            throw ShownViews.Late(document.Name, Limit, preview.Status);
        }
        ShownPicture picture = new(document.Path) { Unsaved = document.IsModified };
        if (preview.Error is { } error)
        {
            return picture with { Mistakes = [error.English] };
        }
        if (preview.Frame is not { } shown)
        {
            return picture with { Mistakes = [preview.Status.English] };
        }
        // Of one moment with the places told, where the previewer draws it with them; its frame may lack what they tell of.
        (Bitmap frame, Avalonia.Size drawn) = preview.Drawn ?? (shown, preview.FrameSize);
        if (how.Size is not null && !preview.TakesSizes && !preview.TakesLooks)
        {
            throw new ArgumentException($"{document.Name} is drawn at its own size: size is for a page of Avalonia or .NET MAUI");
        }
        List<string> notes = [];
        if (preview.Notice is { } notice)
        {
            notes.Add(notice.English);
        }
        if (preview.WithoutDataFor is { } blank)
        {
            notes.Add(blank.English);
        }
        else if (preview.Missing is { } missing)
        {
            notes.Add($"It has no design-time data, so what is bound to {missing.Type} is blank");
        }
        else if (Blank(text, preview.Elements) is { Length: > 0 } lines)
        {
            notes.Add($"What is bound shows nothing, as the page is drawn without its app's data: {Plural.Noun(lines.Length, "line")} {string.Join(", ", lines)}");
        }
        if (preview.TakesLooks && text.ToString().Contains("OnPlatform", StringComparison.Ordinal))
        {
            notes.Add($"OnPlatform is read as on {preview.Look.Platform ?? preview.BuiltPlatform}");
        }
        if (how.Dark is not null && !preview.TakesThemes)
        {
            notes.Add($"Its theme is its own, not the one asked{(preview.WhyOneTheme is { } why ? $": {why.English}" : string.Empty)}");
        }
        return picture with
        {
            Pixels = ShownPixels.Of(frame, frame.PixelSize.Width / drawn.Width),
            Checked = true,
            Width = drawn.Width,
            Height = drawn.Height,
            Parts = Parts(text, preview.Elements),
            Notes = notes,
        };
    }

    /// <summary>The lines of the elements whose words or items are bound and that show none, each once.</summary>
    private static int[] Blank(TextSnapshot text, IReadOnlyList<PreviewElement> elements)
    {
        Dictionary<int, XmlElement> byStart = XmlTree.Parse(text.ToString()).Elements.GroupBy(e => e.Start).ToDictionary(e => e.Key, e => e.First());
        return [.. elements.Where(e => e.Look is { } look && look.Words is not { Count: > 0 } && byStart.GetValueOrDefault(e.Whole.Start) is { } written
                && new[] { "Text", "Content", "ItemsSource" }.Any(name => written.Attribute(name)?.Value.StartsWith("{Binding", StringComparison.Ordinal) == true))
            .Select(e => text.GetLineFromOffset(e.Whole.Start) + 1).Distinct().Order()];
    }

    /// <summary>The page's elements as its picture's parts, each under the last before it whose markup holds its own.</summary>
    private static IReadOnlyList<ShownPart> Parts(TextSnapshot text, IReadOnlyList<PreviewElement> elements)
    {
        XmlTree tree = XmlTree.Parse(text.ToString());
        Dictionary<int, XmlElement> byStart = tree.Elements.GroupBy(e => e.Start).ToDictionary(e => e.Key, e => e.First());
        List<ShownPart> parts = [];
        Stack<int> open = new();
        foreach (PreviewElement element in elements)
        {
            while (open.TryPeek(out int above) && !Holds(elements[above].Whole, element.Whole))
            {
                open.Pop();
            }
            XmlElement? written = byStart.GetValueOrDefault(element.Whole.Start);
            string? name = written is null ? null : XamlFile.Directive(written, "Name")?.Value ?? written.Attribute("Name")?.Value;
            ElementLook look = element.Look ?? new ElementLook();
            parts.Add(new ShownPart(written?.LocalName ?? "Element", new LookBox(element.Box.X, element.Box.Y, element.Box.Width, element.Box.Height))
            {
                Name = name is { Length: > 0 } ? name : null,
                Line = text.GetLineFromOffset(element.Whole.Start) + 1,
                Text = look.Words is { Count: > 0 } words ? string.Join(' ', words.Select(w => w.Text)) : null,
                Holder = open.TryPeek(out int holder) ? holder : null,
                Look = look,
            });
            open.Push(parts.Count - 1);
        }
        return parts;
    }

    private static bool Holds(TextRange whole, TextRange inner) => whole.Start < inner.Start && inner.End <= whole.End;

    public void Dispose() => preview.Dispose();
}
