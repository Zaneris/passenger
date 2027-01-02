using System.Globalization;
using Passenger.App.WinForms;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.Text;
using Passenger.Workspace.WinForms;
using Passenger.Xaml.Features;

namespace Passenger.App.Showing;

/// <summary>A Windows Forms form drawn apart from the window: a design of its own over the form's files, in no pane, with
/// nothing chosen in it.</summary>
internal sealed class ShownForm : IShownView
{
    /// <summary>How long a designer may take to start and draw.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private readonly FormDesign design;
    private readonly Func<string, bool> unsaved;
    private readonly DraftTexts draft;
    private bool started;

    /// <param name="design">A design no pane shows, which asks for its components' looks, over the texts of <paramref name="draft"/>.</param>
    /// <param name="unsaved">Whether a file has changes not saved.</param>
    public ShownForm(FormDesign design, DraftTexts draft, ShownAs how, Func<string, bool> unsaved)
    {
        this.design = design;
        this.draft = draft;
        this.unsaved = unsaved;
        design.Scaling = how.Scale;
        design.Speak(how.Language);
    }

    /// <summary>The form changed as its designer changes it, each change made on the form as the one before left it, all of them
    /// written at once by <paramref name="write"/> (null once written, else why not); then drawn. Where one is refused none is
    /// written, and why is thrown. What was added, and what of a change was not made, is told in <paramref name="said"/>.</summary>
    [VerbatimWords(ShownViews.AgentsWords)]
    public async Task<ShownPicture> ChangeAsync(IReadOnlyList<FormChange> changes, Func<IReadOnlyList<XamlFileChange>, Task<Words?>> write, List<string> said, CancellationToken cancel)
    {
        IReadOnlyList<XamlFileChange> come;
        draft.Begin();
        try
        {
            await StandAsync(cancel);
            for (int i = 0; i < changes.Count; i++)
            {
                try
                {
                    await ChangeAsync(changes[i], said, cancel);
                }
                catch (RefusedException refused)
                {
                    throw new InvalidOperationException($"{(changes.Count == 1 ? string.Empty : $"Change {Numbers.Said(i + 1)} of {Numbers.Said(changes.Count)}: ")}{refused.Why.English}. Nothing was changed");
                }
            }
            come = draft.Changes();
        }
        finally
        {
            draft.LetGo();
        }
        if (come.Count == 0)
        {
            throw new RefusedException(Refusals.DesignChangesNothing);
        }
        if (await write(come) is { } unwritten)
        {
            throw new RefusedException(unwritten);
        }
        return await DrawAsync(cancel);
    }

    private async Task ChangeAsync(FormChange change, List<string> said, CancellationToken cancel)
    {
        IReadOnlyList<string> controls = [.. change.Controls.Select(Standing)];
        if (change.Add is { } kind)
        {
            string made = await AddAsync(kind, change.To is { } into ? Standing(into) : string.Empty, change.Name, said, cancel);
            said.Add($"Added {made}, a {kind}");
            controls = [made];
        }
        foreach ((string property, string? text) in change.Set)
        {
            await MakeAsync(new DesignEdit(text is null ? DesignEditKinds.Reset : DesignEditKinds.Set) { Components = controls, Member = property, Text = text }, said, cancel);
        }
        if (change is { Add: null, To: { } holder })
        {
            await MakeAsync(new DesignEdit(DesignEditKinds.Move) { Components = controls, Parent = Standing(holder) }, said, cancel);
        }
        if (change.At is var (x, y))
        {
            await MakeAsync(Pair("Location", x, y), said, cancel);
        }
        if (change.Size is var (width, height))
        {
            await MakeAsync(Pair(controls is [""] ? "ClientSize" : "Size", width, height), said, cancel);
        }
        if (change.Move is var (across, down))
        {
            await MakeAsync(new DesignEdit(DesignEditKinds.Arrange)
            {
                Components = controls, Each = [.. controls.Select(c => new DesignEdit(DesignEditKinds.Move) { Components = [c], X = across, Y = down })],
            }, said, cancel);
        }
        if (change.Arrange is { } how)
        {
            await MakeAsync(new DesignEdit(DesignEditKinds.Arrange) { Components = controls, How = how }, said, cancel);
        }
        if (change.Front is { } front)
        {
            await MakeAsync(new DesignEdit(front ? DesignEditKinds.Front : DesignEditKinds.Back) { Components = controls }, said, cancel);
        }
        foreach ((string raised, string? handler) in change.On)
        {
            await MakeAsync(new DesignEdit(handler is null ? DesignEditKinds.Unhook : DesignEditKinds.Hook) { Components = controls, Member = raised, Text = handler is { Length: > 0 } ? handler : null }, said, cancel);
        }
        if (change.Remove)
        {
            await MakeAsync(new DesignEdit(DesignEditKinds.Delete) { Components = controls }, said, cancel);
        }

        DesignEdit Pair(string member, int first, int second) => new(DesignEditKinds.Set)
        {
            Components = controls, Member = member, Text = WrittenSizes.Text([first, second], CultureInfo.InvariantCulture),
        };
    }

    /// <summary>A control of a Toolbox kind, or an item of a strip's or a menu's own kind, added, called as asked where it is; its field.</summary>
    private async Task<string> AddAsync(string kind, string into, string? called, List<string> said, CancellationToken cancel)
    {
        DesignItems? items = design.Components.FirstOrDefault(c => c.Field == into)?.Items;
        DesignEdit adding = design.Toolbox.FirstOrDefault(e => string.Equals(ShortOf(e.Type), kind, StringComparison.OrdinalIgnoreCase) || string.Equals(e.Type.Split(',')[0], kind, StringComparison.Ordinal)) is { } entry
            ? new DesignEdit(DesignEditKinds.Add) { Type = entry.Type, Parent = into, Called = called }
            : items is not null && string.Equals(ShortOf(items.Usual), kind, StringComparison.OrdinalIgnoreCase)
                ? new DesignEdit(DesignEditKinds.AddItem) { Components = [into], Member = items.Collection, Type = items.Usual, Called = called }
                : throw NoKind(kind);
        return await MakeAsync(adding, said, cancel) ?? throw new RefusedException(Refusals.DesignChangeUnwritten);

        static string ShortOf(string type) => type.Split(',')[0].Split('.', '+')[^1];
    }

    /// <summary>An edit made on the draft and drawn, for the next to be worked out from; the component it says to choose. What of it
    /// the form's settings decide, and so was not made, and that it changes nothing is told in <paramref name="said"/>.</summary>
    [VerbatimWords(ShownViews.AgentsWords)]
    private async Task<string?> MakeAsync(DesignEdit edit, List<string> said, CancellationToken cancel)
    {
        bool changed = false;
        DesignEdited done = await design.EditAsync(edit, FormWords.TheForm, (_, changes) =>
        {
            changed |= draft.Take(changes);
            return Task.FromResult<Words?>(null);
        });
        if (done.Refused is { } why && why != Refusals.DesignChangesNothing)
        {
            throw new RefusedException(why);
        }
        if (!changed)
        {
            // As it stood already, or as what it asks doesn't reach it: the others are made all the same.
            said.Add($"Changed nothing: {(edit.Components is [] or [""] ? "the form" : string.Join(", ", edit.Components))}, {edit.Member ?? edit.How?.ToString() ?? edit.Kind}");
        }
        if (done.Noted is { } noted)
        {
            said.Add($"Not made: {noted.English}");
        }
        await StandAsync(cancel);
        return done.Chosen;
    }

    /// <summary>A component's field as the design has it, the form's by its class's name too.</summary>
    private string Standing(string named) =>
        design.Components.Any(c => c.Field == named) ? named
        : named == design.Files.Class[(design.Files.Class.LastIndexOfAny(['.', '+']) + 1)..] ? string.Empty
        : throw NoControl(named);

    [VerbatimWords(ShownViews.AgentsWords)]
    private ArgumentException NoControl(string named) =>
        new($"{design.Files.Class} has no control {named}: there are {string.Join(", ", design.Components.Where(c => c.Field.Length > 0).Select(c => c.Field))}. Nothing was changed");

    [VerbatimWords(ShownViews.AgentsWords)]
    private ArgumentException NoKind(string kind) =>
        new($"The Toolbox has no {kind}: there are {string.Join(", ", design.Toolbox.Select(e => e.Name).Distinct(StringComparer.Ordinal))}. Nothing was changed");

    /// <summary>Waits until the designer has drawn the form as its texts stand.</summary>
    private async Task StandAsync(CancellationToken cancel)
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
    }

    public async Task<ShownPicture> DrawAsync(CancellationToken cancel)
    {
        await StandAsync(cancel);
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
                // Any control of a form hides what it lies over, a panel too.
                Look = (box.Look ?? new ElementLook()) is var look && box is { Control: true, Field.Length: > 0 } ? look with { Used = true } : look,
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
