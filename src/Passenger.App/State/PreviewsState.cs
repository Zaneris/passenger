using System.Text.Json.Nodes;

namespace Passenger.App.State;

/// <summary>What a group shows of a file with a pane of its own (a Markdown file's preview, a form's design): its editor and
/// the pane, its editor alone, or the pane alone.</summary>
public enum PaneView { Split, Editor, Preview }

/// <summary>A kind of file's layout in every group: what it shows and, showing both, whether the pane stands under the
/// editor (true) or beside it (false) whatever the group's shape, null as the shape stands them.</summary>
public readonly record struct PaneLayout(PaneView View, bool? Stacked = null);

/// <summary>A kind of file with a pane of its own beside its editor: a Markdown file's preview, a Windows Forms form's
/// design, an SVG's picture, an HTML file's page, and the preview of a XAML file a previewer draws.</summary>
public enum PaneKind { Markdown, Form, Svg, Html, Xaml }

/// <summary>What each kind of file with a pane of its own shows, in the store's previews.json, as the person left it, every
/// folder alike: a Markdown file's and an SVG's editor and preview together until another layout is chosen, a Windows Forms
/// form's design alone on Windows (its code alone elsewhere, where nothing draws it), a XAML file's and an HTML file's (whose
/// page runs its scripts) editor alone until its preview is turned on.</summary>
public sealed record PreviewsState : IStateDocument<PreviewsState>
{
    /// <summary>The previews kept on or off before they had layouts, each by the layout it is now.</summary>
    private static readonly (string Toggle, string Layout)[] Toggles = [("svg", nameof(SvgLayout)), ("html", nameof(HtmlLayout)), ("xaml", nameof(XamlLayout))];

    public PaneLayout MarkdownLayout { get; init; }

    /// <summary>A form's layout, null for none chosen yet (<see cref="FormLayoutOrDefault"/>).</summary>
    public PaneLayout? FormLayout { get; init; }

    /// <summary>The form's layout chosen, else its design alone where Windows Forms draws and its code alone elsewhere.</summary>
    public PaneLayout FormLayoutOrDefault => FormLayout ?? new PaneLayout(OperatingSystem.IsWindows() ? PaneView.Preview : PaneView.Editor);

    public PaneLayout SvgLayout { get; init; }

    public PaneLayout HtmlLayout { get; init; } = new(PaneView.Editor);

    public PaneLayout XamlLayout { get; init; } = new(PaneView.Editor);

    /// <summary>A kind's layout: the one chosen, else the one its files open in.</summary>
    public PaneLayout Of(PaneKind kind) => kind switch
    {
        PaneKind.Markdown => MarkdownLayout,
        PaneKind.Form => FormLayoutOrDefault,
        PaneKind.Svg => SvgLayout,
        PaneKind.Html => HtmlLayout,
        _ => XamlLayout,
    };

    /// <summary>These layouts with a kind's chosen.</summary>
    public PreviewsState With(PaneKind kind, PaneLayout layout) => kind switch
    {
        PaneKind.Markdown => this with { MarkdownLayout = layout },
        PaneKind.Form => this with { FormLayout = layout },
        PaneKind.Svg => this with { SvgLayout = layout },
        PaneKind.Html => this with { HtmlLayout = layout },
        _ => this with { XamlLayout = layout },
    };

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned, previews => LayoutFromItsToggle(previews, "markdown", nameof(MarkdownLayout))];

    /// <summary>A layout this build does not have is the one its kind's files open in.</summary>
    public PreviewsState Clamped()
    {
        PreviewsState clamped = this with { FormLayout = FormLayout is { } form && !Enum.IsDefined(form.View) ? null : FormLayout };
        PreviewsState opened = new();
        foreach (PaneKind kind in Enum.GetValues<PaneKind>().Where(kind => !Enum.IsDefined(clamped.Of(kind).View)))
        {
            clamped = clamped.With(kind, opened.Of(kind));
        }
        return clamped;
    }

    /// <summary>An SVG's, an HTML file's or a XAML file's preview kept on or off, before each had layouts, is its layout,
    /// unless one is kept already.</summary>
    public static void Renamed(JsonObject previews)
    {
        foreach ((string toggle, string layout) in Toggles)
        {
            LayoutFromItsToggle(previews, toggle, layout);
        }
    }

    /// <summary>A preview kept on or off under <paramref name="toggle"/> is its kind's layout from then on, where none is
    /// kept: off, the editor alone; on, the editor and preview together.</summary>
    private static void LayoutFromItsToggle(JsonObject previews, string toggle, string layout)
    {
        string name = StateFile.Options.PropertyNamingPolicy!.ConvertName(layout);
        if (previews.Remove(toggle, out JsonNode? kept) && kept is JsonValue value && value.TryGetValue(out bool shown) && !previews.ContainsKey(name))
        {
            previews[name] = new JsonObject
            {
                [StateFile.Options.PropertyNamingPolicy.ConvertName(nameof(PaneLayout.View))] = shown ? nameof(PaneView.Split) : nameof(PaneView.Editor),
            };
        }
    }
}
