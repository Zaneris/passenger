using System.ComponentModel;
using System.Globalization;
using System.Text;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Passenger.App.Database;
using Passenger.App.LiveTree;
using Passenger.App.Showing;
using Passenger.App.WinForms;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Inspector;

namespace Passenger.App.Mcp;

/// <summary>What a file looks like, for an agent that names the file: its picture, drawn apart from any window
/// (<see cref="MainWindow.DrawApartAsync"/>), and beside it in words each of its parts with its place and its line, and what
/// is cut off, covered, short of room or faint (<see cref="ShownFacts"/>), so an agent that takes no pictures sees it
/// too.</summary>
public sealed partial class PassengerTools
{
    /// <summary>The longest side of a picture an agent is given, in pixels, where it asks for no scale.</summary>
    private const int LongestSide = 1600;

    /// <summary>The most parts an answer lists, and the most things it points out.</summary>
    private const int MostParts = 250, MostFacts = 40;

    /// <summary>How far around an element its picture reaches, in units, so what is beside it is seen.</summary>
    private const double Around = 12;

    [McpServerTool(Name = McpTools.UiShow, Title = "How a file or an app looks", ReadOnly = true), Description(
        "Shows how a file (path) looks as it stands, or an app that runs.\n" +
        "path: a XAML page, a Windows Forms form (any of its files), HTML, Markdown, Mermaid, an SVG, image, font, class diagram (.cd), Godot scene (words alone), solution (its projects) " +
        "or database (its file or connection); or one of Passenger's tool windows by name (git, problems, database), a page of it after its name (profiler flame graph), shown or not, moving nothing; or diff and a file, its changes side by side. " +
        "A picture, and in words each element's name, type, text, place and line, what is cut off, covered, short of room or faint, or the mistake that " +
        "keeps it from being drawn. theme: light, dark. size: phone, tablet, 800x600. language: fr. picture false: words alone.\n" +
        "With no path, a window of app (as ui_tree takes it), its popups drawn over it, as the app draws it, off-screen too (a Godot game's whole window, " +
        "none of a headless one), or an area of it (x, y, width, height in its units); its text maps the picture's pixels to the window's units, which ui_use takes.\n" +
        "element: one part, by name, text or control's query. scale: pixels a unit, by default up to 1600 pixels a side.")]
    public Task<CallToolResult> UiShow(string? path = null, string? element = null, string? theme = null, string? size = null, double? scale = null, string? language = null,
        bool picture = true, string? app = null, string? window = null, int? x = null, int? y = null, int? width = null, int? height = null, CancellationToken cancel = default)
    {
        string of = Chosen(McpTools.UiShow, nameof(path), path is null ? "app" : "path", ["path", "app"],
            new Taken(nameof(theme), theme is not null, ["path"]), new Taken(nameof(size), size is not null, ["path"]), new Taken(nameof(language), language is not null, ["path"]),
            new Taken(nameof(picture), !picture, ["path"]), new Taken(nameof(app), app is not null, ["app"]), new Taken(nameof(window), window is not null, ["app"]),
            new Taken(nameof(x), x is not null, ["app"]), new Taken(nameof(y), y is not null, ["app"]), new Taken(nameof(width), width is not null, ["app"]), new Taken(nameof(height), height is not null, ["app"]));
        return of == "app" ? AppScreenshot(app, window, element, scale, x, y, width, height, cancel) : FileShown(path!, element, theme, size, scale, language, picture, cancel);
    }

    private Task<CallToolResult> FileShown(string path, string? element, string? theme, string? size, double? scale, string? language, bool picture, CancellationToken cancel) => OnUi(cancel, async () =>
    {
        ShownAs how = new(ThemeAsked(theme), SizeAsked(size), scale is null or (>= 0.25 and <= 4) ? scale ?? 2 : throw new ArgumentException("scale is pixels a unit, from 0.25 to 4"), LanguageAsked(language));
        return await ShownAnswerAsync(await DrawnAsync(path, how, cancel), element, scale, picture, string.Empty, cancel);
    });

    /// <summary>A picture as its tool answers it, words after what is <paramref name="first"/> said.</summary>
    private async Task<CallToolResult> ShownAnswerAsync(ShownPicture shown, string? element, double? scale, bool picture, string first, CancellationToken cancel)
    {
        Func<string, string> masking = Masking();
        if (shown.Pixels is null && shown.Parts.Count > 0)
        {
            return Answer(null, first + Told(shown, element, masking));
        }
        if (shown.Pixels is not { } drawn)
        {
            return Answer(null, $"{first}{Titled(shown)} can't be drawn as it stands:\n{string.Join('\n', shown.Mistakes.Select(m => $"- {masking(m)}"))}");
        }
        using ShownPixels pixels = drawn;
        (List<ShownPart> parts, List<LookBox> secrets) = MaskedParts(shown.Parts, masking);
        secrets.AddRange(shown.Covered);
        int? chosen = element is { Length: > 0 } query ? PartNamed(parts, query, Titled(shown)) : null;
        LookBox? part = chosen is { } at ? Reaching(parts, at) : shown.Opens;
        (IReadOnlyList<ShownFact> facts, (byte[] Png, double Scale, LookBox Part) cut) = await BackgroundWork.Run(() =>
        {
            pixels.Cover(secrets);
            // Painted over, a secret's words have no color of their own left to judge.
            return (ShownFacts.Of(parts, (at, size) => secrets.Any(s => s.Shared(at) is { Width: > 0, Height: > 0 }) ? null : pixels.Inks(at, size)), pixels.Cut(part, scale is null ? LongestSide : int.MaxValue));
        }, cancel);
        StringBuilder said = new(first + Headed(shown, cut.Scale, scale, cut.Part, picture));
        Listed(said, parts, chosen, shown.Origin);
        Pointed(said, shown, parts, facts, chosen, masking);
        if (chosen is null && shown.Opens is { } opens && picture)
        {
            said.Append($"\nThe picture is its first {ShownFacts.Number(opens.Height)} of {ShownFacts.Number(shown.Height)} down: name a part with element for the rest.");
        }
        if (picture && secrets.Any(s => s.Shared(cut.Part) is { Width: > 0, Height: > 0 }))
        {
            said.Append("\nWhat is painted over in gray shows a secret");
        }
        return Answer(picture ? cut.Png : null, said.ToString());
    }

    /// <summary>What nothing here draws, told by its parts alone, which have a line and no place.</summary>
    private string Told(ShownPicture shown, string? element, Func<string, string> masking)
    {
        (List<ShownPart> parts, _) = MaskedParts(shown.Parts, masking);
        StringBuilder said = new($"{Titled(shown)} as it stands{(shown.Unsaved ? ", unsaved changes too" : string.Empty)}, by its text alone; :n is each line.");
        int? chosen = element is { Length: > 0 } query ? PartNamed(parts, query, Titled(shown)) : null;
        Listed(said, parts, chosen, origin: null);
        Pointed(said, shown, parts, [], chosen, masking);
        return said.ToString();
    }

    /// <summary>What a path names, drawn: a file, or a database's schema by its file or its connection's name.</summary>
    private async Task<ShownPicture> DrawnAsync(string path, ShownAs how, CancellationToken cancel)
    {
        string full = Resolve(path);
        bool there = await BackgroundWork.Run(() => File.Exists(full), cancel) || Editors.Find(full) is not null;
        if (!there && ViewNamed(path) is { } view)
        {
            return await view(how, cancel);
        }
        if (!there || DatabaseFiles.MayBe(Relative(full)))
        {
            await Until(() => !Session.Index.IsWalking, IndexLimit, cancel);
            await window.DatabasesFoundAsync().WaitAsync(cancel);
            string named = there ? Relative(full) : path;
            if (ConnectionNames.By(window.Database.Sources, named).Count > 0)
            {
                return await SchemaDrawnAsync(Readable(window.Database, window.Database.Sources, named), how, cancel);
            }
        }
        if (!there)
        {
            throw new FileNotFoundException(Path.HasExtension(path) ? $"No file is at {Relative(full)}: {Namesakes(full) ?? "code_find_text finds where a text is"}"
                : $"No file, tool window or connection is named {path}. A tool window's page goes after its name (profiler flame graph); the tool windows: {string.Join(", ", window.ToolWindowNames)}{(window.Instead(path, Beside) is { } instead ? $". {instead}" : string.Empty)}", full);
        }
        // An agent's own file tools write to disk and ask at once: what is open takes it first.
        await Editors.TakeDiskTextsAsync(Editors.Documents.Where(d => PathNames.Same(d.Path, full) || FormFiles.ReadFor(full, d.Path)), cancel);
        if (window.DrawnFromCode(full))
        {
            await SettledServer(cancel);
        }
        return await window.DrawApartAsync(full, how, cancel);
    }

    /// <summary>The dialog in front of an agent's own Passenger, and Settings, a page of it after its name (<c>settings
    /// Editor</c>), by the names ui_show takes them by.</summary>
    private const string OpenDialog = "dialog", SettingsNamed = "settings";

    /// <summary>A file's changes side by side, by the file after it (<c>diff Shop.cs</c>).</summary>
    private const string SideBySide = "diff";

    /// <summary>What draws the part of Passenger a name says: a tool window, or in an agent's own Passenger a dialog; null for
    /// no such name.</summary>
    private Func<ShownAs, CancellationToken, Task<ShownPicture>>? ViewNamed(string name)
    {
        string asked = name.Trim();
        if (asked.Equals(OpenDialog, StringComparison.OrdinalIgnoreCase))
        {
            return (how, _) => Task.FromResult(DialogDrawn(DialogOpen() ?? throw new InvalidOperationException("No dialog is open in this Passenger"), how));
        }
        if (asked.Equals(SettingsNamed, StringComparison.OrdinalIgnoreCase) || asked.StartsWith(SettingsNamed + " ", StringComparison.OrdinalIgnoreCase))
        {
            return (how, _) => Task.FromResult(SettingsDrawn(asked[SettingsNamed.Length..].Trim(), how));
        }
        if (asked.StartsWith(SideBySide + " ", StringComparison.OrdinalIgnoreCase))
        {
            string changed = Resolve(asked[SideBySide.Length..].Trim());
            return (how, cancel) => window.DrawDiffAsync(changed, Relative(changed), how, Masking(), ReadsIn, cancel);
        }
        return window.ToolWindowNamed(asked) is { } shown ? (how, cancel) => window.DrawToolWindowAsync(shown.Window, shown.Page, Beside, how, Masking(), ReadsIn, cancel) : null;
    }

    /// <summary>A dialog as it stands. One in a person's window is their question, not the agent's.</summary>
    private ShownPicture DialogDrawn(Avalonia.Controls.Window front, ShownAs how)
    {
        string title = $"{front.Title}, a dialog";
        return how.Beyond(themed: false, sized: false, spoken: false) is { Length: > 0 } refused ? throw MainWindow.NotSo(title, refused)
            : ShownControls.Of(front, title, how.Scale, Masking(), ReadsIn);
    }

    /// <summary>Settings at a page, opened for the look and closed after it where it wasn't open, changing nothing.</summary>
    private ShownPicture SettingsDrawn(string page, ShownAs how)
    {
        if (Beside)
        {
            throw new InvalidOperationException($"Settings opens in no person's window for an agent: {McpTools.IdeFind} reads what it holds");
        }
        Avalonia.Controls.Window? front = DialogOpen();
        if (front is not (null or Settings.SettingsDialog))
        {
            throw new InvalidOperationException($"{front.Title} is open over the window: path {OpenDialog} shows it");
        }
        Settings.SettingsDialog shown = front as Settings.SettingsDialog ?? window.ShowSettings();
        try
        {
            if (page.Length > 0)
            {
                shown.Page = Settings.SettingsDialog.PageNamed(page) ?? throw new ArgumentException($"Settings has no page {page}: there are {string.Join(", ", Settings.SettingsDialog.PageNames)}");
            }
            return DialogDrawn(shown, how);
        }
        finally
        {
            if (front is null)
            {
                shown.Close();
            }
        }
    }

    /// <summary>The dialog open last over this window, or over one of its dialogs; null with none.</summary>
    private Avalonia.Controls.Window? DialogOpen()
    {
        if (Beside)
        {
            throw new InvalidOperationException("A dialog in this window is the person's: none is shown");
        }
        Avalonia.Controls.Window? front = null;
        for (Avalonia.Controls.Window at = window; at.OwnedWindows.LastOrDefault(w => w.IsVisible) is { } over; at = over)
        {
            front = over;
        }
        return front;
    }

    /// <summary>A connection's schema, the one its database opens with, read and drawn, its boxes where the person left them.</summary>
    private async Task<ShownPicture> SchemaDrawnAsync(DatabaseSource source, ShownAs how, CancellationToken cancel)
    {
        if (how.Size is not null || how.Language is not null)
        {
            throw new ArgumentException("A database's diagram is as large as its tables are and says their own names: size and language change nothing of it");
        }
        if (source.Engine is not SqlEngine { Shapes: not null })
        {
            throw new RefusedException(Refusals.NoSchemaReads(source.Engine.Title));
        }
        string schema = source.Engine.SchemaOf(source.Database) ?? source.Engine.UsualSchema;
        AgentCall.Say($"Reading {source.Named.English}");
        window.Database.Hold(source);
        SchemaShape shape = await Reading(() => BackgroundWork.Unheld(() => SchemaReads.ReadAsync(source with { Mark = DatabaseMark.ReadOnly }, schema, cancel), cancel), source);
        string named = Masked(source.Named.English);
        return ShownGraph.OfSchema(named, shape, window.Database.DiagramPlaces(source, source.Database, shape.Schema), how) with { Title = shape.Schema.Length > 0 && shape.Schema != source.Database ? $"{named}'s schema {shape.Schema}" : named };
    }

    private string Titled(ShownPicture shown) => shown.Title ?? Relative(shown.File);

    private static CallToolResult Answer(byte[]? png, string said) =>
        new() { Content = [.. png is null ? Array.Empty<ContentBlock>() : [ImageContentBlock.FromBytes(png, "image/png")], new TextContentBlock { Text = said }] };

    private static bool? ThemeAsked(string? theme) => theme?.Trim().ToLowerInvariant() switch
    {
        null or "" => null,
        "light" => false,
        "dark" => true,
        _ => throw new ArgumentException($"No theme '{theme}': there are light and dark"),
    };

    /// <summary>The sizes a page is asked at by name, as the preview's own chooser offers them.</summary>
    private static ShownSize? SizeAsked(string? size)
    {
        if (string.IsNullOrWhiteSpace(size))
        {
            return null;
        }
        string asked = size.Trim().ToLowerInvariant();
        if (Passenger.Xaml.Features.PreviewSize.Offered.FirstOrDefault(s => s.Name.Equals(asked, StringComparison.OrdinalIgnoreCase)) is { } offered)
        {
            return new ShownSize(offered.Name, offered.Width, offered.Height);
        }
        return asked.Split('x') is [{ } wide, { } high] && int.TryParse(wide, NumberStyles.None, CultureInfo.InvariantCulture, out int width)
            && int.TryParse(high, NumberStyles.None, CultureInfo.InvariantCulture, out int height) && width is > 0 and <= 4000 && height is > 0 and <= 4000
            ? new ShownSize(asked, width, height)
            : throw new ArgumentException($"No size '{size}': there are phone, tablet and a width and height up to 4000, as 800x600");
    }

    private static string? LanguageAsked(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }
        try
        {
            return CultureInfo.GetCultureInfo(language.Trim(), predefinedOnly: true).Name;
        }
        catch (CultureNotFoundException)
        {
            throw new ArgumentException($"No language '{language}': name one by its culture, as fr or pt-BR");
        }
    }

    /// <summary>The parts with their words masked, and the places of those that show a secret.</summary>
    private static (List<ShownPart> Parts, List<LookBox> Secrets) MaskedParts(IReadOnlyList<ShownPart> parts, Func<string, string> masking)
    {
        List<LookBox> secrets = [];
        return ([.. parts.Select(part =>
        {
            LookWords[] words = [.. (part.Look.Words ?? []).Select(w => w with { Text = masking(w.Text) })];
            string? text = part.Text is { } said ? masking(said) : null;
            if (!string.Equals(text, part.Text, StringComparison.Ordinal))
            {
                secrets.Add(part.Box);
            }
            return part with { Text = text, State = part.State is { } state ? masking(state) : null, Look = part.Look with { Words = words.Length == 0 ? null : words } };
        })], secrets);
    }

    /// <summary>The part a name or a query (as ui_tree's) finds, by its place in the list.</summary>
    private int PartNamed(IReadOnlyList<ShownPart> parts, string query, string file)
    {
        List<int> named = [.. Enumerable.Range(0, parts.Count).Where(i => string.Equals(parts[i].Name, query.TrimStart('#'), StringComparison.Ordinal))];
        if (named.Count == 0)
        {
            named = [.. Enumerable.Range(0, parts.Count).Where(i => string.Equals(parts[i].Text, query, StringComparison.Ordinal))];
        }
        if (named.Count == 0)
        {
            List<Element> elements = [.. parts.Select((part, i) => new Element(i, part.Type, part.Name, [], false, true, true, []) { Text = part.Text })];
            List<int> held = [.. parts.Select((_, i) => parts.Count(p => p.Holder == i))];
            named = [.. AppQuery.Find(AppQuery.Flatten(Passenger.Inspector.AppTree.Flat(elements, held)), query).Select(node => (int)node.Element.Id)];
        }
        return named switch
        {
            [int only] => only,
            [] => throw new ArgumentException($"Nothing in {file} matches {query}: without element, every part is listed"),
            _ => throw new ArgumentException($"{Numbers.Said(named.Count)} parts match {query}: {string.Join("; ", named.Take(10).Select(i => $"{parts[i].Called}{LineOf(parts[i])}"))}. Name one by its name, its \"text\" or by [n] after the query"),
        };
    }

    /// <summary>The place of a part and of all it holds, with what is beside it.</summary>
    private static LookBox Reaching(IReadOnlyList<ShownPart> parts, int chosen)
    {
        LookBox[] held = [.. Enumerable.Range(0, parts.Count).Where(i => IsIn(parts, i, chosen)).Select(i => parts[i].Look.InView ?? parts[i].Box).Where(b => b is { Width: > 0, Height: > 0 })];
        held = held.Length > 0 ? held : [parts[chosen].Box];
        (double left, double top) = (held.Min(b => b.X) - Around, held.Min(b => b.Y) - Around);
        return new LookBox(left, top, held.Max(b => b.Right) + Around - left, held.Max(b => b.Bottom) + Around - top);
    }

    /// <summary>Where a part is written: its line, before it its file where that is another than the one drawn.</summary>
    private string LineOf(ShownPart part) => part.File is { } file ? $" {Relative(file)}{LineAlone(part)}" : LineAlone(part).Length > 0 ? " " + LineAlone(part) : string.Empty;

    private static string LineAlone(ShownPart part) => part.Line is { } line ? string.Create(CultureInfo.InvariantCulture, $":{line}") : string.Empty;

    private string Headed(ShownPicture shown, double scale, double? asked, LookBox part, bool picture)
    {
        (double x, double y) = shown.Origin;
        string from = (x, y) == (0, 0) ? "from the top left" : "from the top left of the form's client area, as its code counts";
        return $"{Titled(shown)} as it stands{(shown.Unsaved ? ", unsaved changes too" : string.Empty)}, {ShownFacts.Number(shown.Width)}x{ShownFacts.Number(shown.Height)}." +
            (shown.Parts.Count == 0 ? string.Empty : $" Places are x,y widthxheight {from}{(shown.Parts.Any(p => p.Line is not null) ? "; :n is its line" : string.Empty)}.")
            + (picture ? string.Create(CultureInfo.InvariantCulture, $" The picture has {scale:0.##} pixels a unit{(asked is { } more && scale < more - 0.01 ? $", not the {ShownFacts.Number(more)} asked, as it is drawn no finer," : string.Empty)} and begins at {part.X - x:0.#},{part.Y - y:0.#}.") : string.Empty);
    }

    /// <summary>The parts, a line each, what one holds indented under it: all of them, or the one chosen and what it holds.</summary>
    private void Listed(StringBuilder said, IReadOnlyList<ShownPart> parts, int? chosen, (double X, double Y)? origin)
    {
        int first = chosen is { } root ? DepthOf(parts, root) : 0;
        int listed = 0;
        int left = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            if (chosen is { } one && !IsIn(parts, i, one))
            {
                continue;
            }
            if (listed == MostParts)
            {
                left++;
                continue;
            }
            listed++;
            ShownPart part = parts[i];
            said.Append('\n').Append(' ', 2 * (DepthOf(parts, i) - first)).Append(part.Name is { } name ? $"{name} {part.Type}" : part.Type);
            if (part.Text is { } text)
            {
                said.Append(" \"").Append(TextCuts.To(text.ReplaceLineEndings("\\n"), AppSecrets.LongestShown)).Append('"');
            }
            if (origin is var (x, y))
            {
                said.Append(' ').Append(ShownFacts.Number(part.Box.X - x)).Append(',').Append(ShownFacts.Number(part.Box.Y - y)).Append(' ')
                    .Append(ShownFacts.Number(part.Box.Width)).Append('x').Append(ShownFacts.Number(part.Box.Height));
            }
            said.Append(LineOf(part));
            if (part.State is { } state)
            {
                said.Append(" [").Append(state).Append(']');
            }
            if (part.Look.Disabled == true)
            {
                said.Append(" [disabled]");
            }
            if (part.Look is { InView: { } view, Seen: null or { Width: > 0, Height: > 0 } } && (view.Width <= 0 || view.Height <= 0))
            {
                said.Append(" [scrolled out of view]");
            }
        }
        if (left > 0)
        {
            said.Append($"\n... and {Numbers.Said(left)} more: name one with element for what it holds");
        }
    }

    /// <summary>What there is to look at: the mistakes the drawing went on without, the facts, and how it was drawn.</summary>
    private void Pointed(StringBuilder said, ShownPicture shown, IReadOnlyList<ShownPart> parts, IReadOnlyList<ShownFact> facts, int? chosen, Func<string, string> masking)
    {
        ShownFact[] told = [.. facts.Where(f => chosen is not { } one || IsIn(parts, f.Part, one) || (f.Other is { } other && IsIn(parts, other, one)))];
        if (shown.Mistakes.Count > 0)
        {
            said.Append("\nNot drawn as written:");
            foreach (string mistake in shown.Mistakes)
            {
                said.Append("\n- ").Append(masking(mistake));
            }
        }
        if (shown.Lines.Count > 0)
        {
            said.Append("\nArrows:");
            foreach (string line in shown.Lines.Take(MostParts))
            {
                said.Append("\n- ").Append(masking(line));
            }
            if (shown.Lines.Count > MostParts)
            {
                said.Append($"\n- and {Numbers.Said(shown.Lines.Count - MostParts)} more");
            }
        }
        if (told.Length == 0 && shown.Checked)
        {
            said.Append("\nNothing is cut off, overlaps, lacks room for its words or reads too faintly.");
        }
        else if (told.Length > 0)
        {
            said.Append("\nTo look at:");
            foreach (ShownFact fact in told.Take(MostFacts))
            {
                said.Append("\n- ").Append(fact.Said).Append(LineOf(parts[fact.Part]));
            }
            if (told.Length > MostFacts)
            {
                said.Append($"\n- and {Numbers.Said(told.Length - MostFacts)} more");
            }
        }
        foreach (string note in shown.Notes)
        {
            said.Append('\n').Append(masking(note)).Append('.');
        }
    }

    private static int DepthOf(IReadOnlyList<ShownPart> parts, int part)
    {
        int depth = 0;
        for (int? at = parts[part].Holder; at is { } holder; at = parts[holder].Holder)
        {
            depth++;
        }
        return depth;
    }

    private static bool IsIn(IReadOnlyList<ShownPart> parts, int part, int holder)
    {
        for (int? at = part; at is { } here; at = parts[here].Holder)
        {
            if (here == holder)
            {
                return true;
            }
        }
        return false;
    }
}
