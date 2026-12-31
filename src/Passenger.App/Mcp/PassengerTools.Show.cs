using System.ComponentModel;
using System.Globalization;
using System.Text;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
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

    [McpServerTool(Name = McpTools.UiShow, Title = "How a page or form looks", ReadOnly = true), Description(
        "Shows how a XAML page (Avalonia, WPF, MAUI) or a Windows Forms form (any of its files) looks as its file stands, without running " +
        "the app: a picture, and in words each element's name, type, text, place and line, and what is cut off, overlaps, lacks room for " +
        "its words or reads too faintly; or the mistake that keeps it from being drawn, with its line. element: one part, by name or as " +
        "control's query. theme: light, dark. size: phone, tablet, 800x600. language: fr. picture false: words alone.")]
    public Task<CallToolResult> UiShow(string path, string? element = null, string? theme = null, string? size = null, double? scale = null, string? language = null,
        bool picture = true, CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        string full = Resolve(path);
        ShownAs how = new(ThemeAsked(theme), SizeAsked(size), scale is null or (>= 0.25 and <= 4) ? scale ?? 2 : throw new ArgumentException("scale is pixels a unit, from 0.25 to 4"), LanguageAsked(language));
        if (!File.Exists(full) && Editors.Find(full) is null)
        {
            throw new FileNotFoundException($"No file is at {Relative(full)}: find_in_files finds where a text is", full);
        }
        // An agent's own file tools write to disk and ask at once: what is open takes it first.
        foreach (OpenDocument open in Editors.Documents.Where(d => PathNames.Same(d.Path, full) || FormFiles.ReadFor(full, d.Path)).ToList())
        {
            await open.TakeDiskTextAsync(cancel);
        }
        ShownPicture shown = await window.DrawApartAsync(full, how, cancel);
        Func<string, string> masking = Masking();
        if (shown.Frame is not { } frame)
        {
            return Answer(null, $"{Relative(shown.File)} can't be drawn as it stands:\n{string.Join('\n', shown.Mistakes.Select(m => $"- {masking(m)}"))}");
        }
        (List<ShownPart> parts, List<LookBox> secrets) = MaskedParts(shown.Parts, masking);
        byte[] png = ShownPixels.Png(frame);
        int? chosen = element is { Length: > 0 } query ? PartNamed(parts, query, Relative(shown.File)) : null;
        LookBox? part = chosen is { } at ? Reaching(parts[at].Look.InView is { Width: > 0, Height: > 0 } seen ? seen : parts[at].Box) : null;
        (IReadOnlyList<ShownFact> facts, (byte[] Png, double Scale, LookBox Part) cut) = await BackgroundWork.Run(() =>
        {
            byte[] covered = secrets.Count == 0 ? png : AppSecrets.Cover(png, 0, 0, shown.Scale, [.. secrets.Select(s => new Box(s.X, s.Y, s.Width, s.Height))]);
            using ShownPixels pixels = new(covered, shown.Scale);
            // Painted over, a secret's words have no color of their own left to judge.
            return (ShownFacts.Of(parts, (at, size) => secrets.Any(s => s.Shared(at) is { Width: > 0, Height: > 0 }) ? null : pixels.Inks(at, size)), pixels.Cut(part, scale is null ? LongestSide : int.MaxValue));
        }, cancel);
        StringBuilder said = new(Headed(shown, cut.Scale, cut.Part, picture));
        Listed(said, parts, chosen, shown.Origin);
        Pointed(said, shown, parts, facts, chosen, masking);
        if (secrets.Count > 0 && picture)
        {
            said.Append("\nWhat is painted over in gray shows a secret");
        }
        return Answer(picture ? cut.Png : null, said.ToString());
    });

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
            return part with { Text = text, Look = part.Look with { Words = words.Length == 0 ? null : words } };
        })], secrets);
    }

    /// <summary>The part a name or a query (as app_tree's) finds, by its place in the list.</summary>
    private static int PartNamed(IReadOnlyList<ShownPart> parts, string query, string file)
    {
        List<int> named = [.. Enumerable.Range(0, parts.Count).Where(i => string.Equals(parts[i].Name, query.TrimStart('#'), StringComparison.Ordinal))];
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

    private static LookBox Reaching(LookBox box) => new(box.X - Around, box.Y - Around, box.Width + (2 * Around), box.Height + (2 * Around));

    private static string LineOf(ShownPart part) => part.Line is { } line ? string.Create(CultureInfo.InvariantCulture, $" :{line}") : string.Empty;

    private string Headed(ShownPicture shown, double scale, LookBox part, bool picture)
    {
        (double x, double y) = shown.Origin;
        string from = (x, y) == (0, 0) ? "from the top left" : "from the top left of the form's client area, as its code counts";
        return $"{Relative(shown.File)} as it stands{(shown.Unsaved ? ", unsaved changes too" : string.Empty)}, {ShownFacts.Number(shown.Width)}x{ShownFacts.Number(shown.Height)}. " +
            $"Places are x,y widthxheight {from}; :n is its line."
            + (picture ? string.Create(CultureInfo.InvariantCulture, $" The picture has {scale:0.##} pixels a unit and begins at {part.X - x:0.#},{part.Y - y:0.#}.") : string.Empty);
    }

    /// <summary>The parts, a line each, what one holds indented under it: all of them, or the one chosen and what it holds.</summary>
    private static void Listed(StringBuilder said, IReadOnlyList<ShownPart> parts, int? chosen, (double X, double Y) origin)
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
            said.Append(' ').Append(ShownFacts.Number(part.Box.X - origin.X)).Append(',').Append(ShownFacts.Number(part.Box.Y - origin.Y)).Append(' ')
                .Append(ShownFacts.Number(part.Box.Width)).Append('x').Append(ShownFacts.Number(part.Box.Height)).Append(LineOf(part));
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
    private static void Pointed(StringBuilder said, ShownPicture shown, IReadOnlyList<ShownPart> parts, IReadOnlyList<ShownFact> facts, int? chosen, Func<string, string> masking)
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
        if (told.Length == 0)
        {
            said.Append("\nNothing is cut off, overlaps, lacks room for its words or reads too faintly.");
        }
        else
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
