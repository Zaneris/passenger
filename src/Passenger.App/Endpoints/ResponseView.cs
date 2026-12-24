using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Endpoints;

/// <summary>A test's answer: the status, time and size, each criterion passed or failed with what the response had, each
/// place its body breaks the schema its app's OpenAPI document gives it, and the body (JSON indented) or the headers, with
/// a button that saves the body's bytes as they came (<see cref="SaveRequested"/>).</summary>
public sealed class ResponseView : DockPanel
{
    private readonly TextBlock summary = new() { Classes = { StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel criteria = new() { Margin = new Thickness(Gaps.Normal, 0, Gaps.Normal, Gaps.Tight) };
    /// <summary>The body or the headers, the body's key true.</summary>
    private readonly Segments<bool> parts = new();
    private readonly TextBox text = new TextBox
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        Classes = { StyleClasses.Code },
        Margin = new Thickness(Gaps.Normal, Gaps.Tight, Gaps.Normal, Gaps.Normal),
    };
    private readonly EmptyState empty;
    private readonly Panel shown;
    /// <summary>Why the last answer came as it did, with what mends it (<see cref="Offer"/>).</summary>
    private readonly Banner offer = new();
    private readonly Button mend;
    private Action? mending;

    public ResponseView(Words emptyText)
    {
        ScrollViewer.SetHorizontalScrollBarVisibility(text, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(text, ScrollBarVisibility.Auto);
        parts.Add(true, EndpointWords.Body);
        parts.Add(false, EndpointWords.Headers);
        parts.Choice = true;
        parts.Chosen += (_, body) => ShowPart(body);
        DockPanel head = new() { Margin = new Thickness(Gaps.Normal, Gaps.Small), LastChildFill = true };
        Save = ToolButtons.Of(IconKeys.Export, EndpointWords.SaveBody, () => SaveRequested?.Invoke(this, EventArgs.Empty));
        Save.Name = "responseSave";
        Save.Margin = new Thickness(Gaps.Tight, 0, 0, 0);
        ToolButtons.Grey(Save, WhyNotSaved);
        DockPanel.SetDock(Save, Dock.Right);
        DockPanel.SetDock(parts, Dock.Right);
        head.Children.Add(Save);
        head.Children.Add(parts);
        head.Children.Add(summary);
        DockPanel content = new();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(criteria, Dock.Top);
        content.Children.Add(head);
        content.Children.Add(criteria);
        content.Children.Add(text);
        empty = new EmptyState(emptyText);
        shown = content;
        shown.IsVisible = false;
        mend = offer.Link(null, () => mending?.Invoke());
        Children.Add(offer);
        Children.Add(new Panel { Children = { shown, empty } });
    }

    /// <summary>Asks for the answer's body to be saved, by its button while it has one whole.</summary>
    public event EventHandler? SaveRequested;

    /// <summary>Why the body cannot be saved, null while it can.</summary>
    public Words? WhyNotSaved => Response is not { } response ? EndpointWords.NoAnswerYet
        : response.Error is not null || response.Bytes.Length == 0 ? EndpointWords.NoBodyToSave
        : response.Cut ? EndpointWords.BodyReadInPart(Sizes.Words(response.Size))
        : null;

    /// <summary>The save button, greyed while <see cref="WhyNotSaved"/> says why.</summary>
    public Button Save { get; }

    /// <summary>The answer shown, null before any.</summary>
    public EndpointResponse? Response { get; private set; }

    /// <summary>The criteria checked against it.</summary>
    public IReadOnlyList<ExpectationResult> Results { get; private set; } = [];

    /// <summary>Where its body breaks the schema its app's OpenAPI document gives it.</summary>
    public IReadOnlyList<SchemaBreak> Breaks { get; private set; } = [];

    /// <summary>Whether every criterion passed, and the body keeps to its schema.</summary>
    public bool Passed => Response is not null && Results.All(r => r.Passed) && Breaks.All(b => b.Unjudged);

    /// <summary>What the summary line says.</summary>
    public string Summary => summary.Text ?? string.Empty;

    /// <summary>The body or headers as shown.</summary>
    public string Shown => text.Text ?? string.Empty;

    /// <summary>What the banner over the answer says of it, null while it says nothing.</summary>
    public string? Offered => offer.Said;

    /// <summary>Says over the answer shown why it came as it did, with a link that mends it (Run of an app that is not
    /// running), until the next request.</summary>
    public void Offer(Words why, Words fix, Action run)
    {
        ShownWords.Set(mend, ContentControl.ContentProperty, fix);
        mending = run;
        offer.Say(why);
    }

    /// <summary>A request under way: its line said, the last answer's parts cleared.</summary>
    public void Sending(Words what)
    {
        offer.Say(null);
        mending = null;
        Response = null;
        Results = [];
        Breaks = [];
        shown.IsVisible = true;
        empty.IsVisible = false;
        ShownWords.Set(summary, TextBlock.TextProperty, what);
        Paint(summary, TokenKeys.TextMuted);
        criteria.Children.Clear();
        text.Text = string.Empty;
        ToolButtons.Grey(Save, WhyNotSaved);
    }

    /// <summary>A request that could not be sent, and why.</summary>
    public void Refused(Words why)
    {
        Sending(why);
        Paint(summary, TokenKeys.Test_Failed);
    }

    /// <summary>What another view shows, shown here too: its answer held to the same criteria, or why nothing was sent.</summary>
    public void ShowAs(ResponseView other)
    {
        if (other.Response is { } answered)
        {
            Show(answered, other.Results, other.Breaks);
        }
        else if (ShownWords.Of(other.summary, TextBlock.TextProperty) is { } why)
        {
            Refused(why);
        }
    }

    public void Show(EndpointResponse response, IReadOnlyList<ExpectationResult> results, IReadOnlyList<SchemaBreak>? breaks = null)
    {
        offer.Say(null);
        mending = null;
        Response = response;
        Results = results;
        Breaks = breaks ?? [];
        shown.IsVisible = true;
        empty.IsVisible = false;
        bool passed = Passed;
        string status = response.Status.ToString(CultureInfo.InvariantCulture);
        ShownWords.Set(summary, TextBlock.TextProperty, response.Error is { } error ? EndpointWords.FailedIn(error, Durations.Words(response.Elapsed))
            : response.Cut ? EndpointWords.AnsweredCut(status, response.Reason, Durations.Words(response.Elapsed), Sizes.Words(response.Size))
            : EndpointWords.Answered(status, response.Reason, Durations.Words(response.Elapsed), Sizes.Words(response.Size)));
        Paint(summary, passed ? TokenKeys.Test_Passed : TokenKeys.Test_Failed);
        criteria.Children.Clear();
        foreach (Words note in response.Notes)
        {
            TextBlock said = new WrappingWords { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = note, Margin = new Thickness(0, 0, 0, Gaps.Tight) };
            Paint(said, TokenKeys.TextMuted);
            criteria.Children.Add(said);
        }
        foreach (ExpectationResult result in results)
        {
            PathIcon mark = Mark(result.Passed ? IconKeys.TestPassed : IconKeys.TestFailed, result.Passed ? TokenKeys.Test_Passed : TokenKeys.Test_Failed);
            TextBlock what = new TextBlock { Classes = { StyleClasses.Code }, Text = result.Expectation.ToString(), VerticalAlignment = VerticalAlignment.Center };
            TextBlock had = new() { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = EndpointWords.Got(result.Actual), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Paint(had, TokenKeys.TextMuted);
            // What the answer had takes what the row leaves, so a narrow pane ends it in an ellipsis rather than cutting it.
            DockPanel.SetDock(mark, Dock.Left);
            DockPanel.SetDock(what, Dock.Left);
            criteria.Children.Add(new DockPanel { Height = ListRow.Height, Children = { mark, what, had } });
        }
        foreach (SchemaBreak broken in Breaks)
        {
            criteria.Children.Add(BreakRow(broken));
        }
        ShowPart(parts.Choice);
        ToolButtons.Grey(Save, WhyNotSaved);
    }

    /// <summary>An outcome's mark at a criterion's row's start: its icon in its colour.</summary>
    private static PathIcon Mark(string icon, string colour)
    {
        PathIcon mark = new() { Width = 12, Height = 12, Margin = new Thickness(0, 0, Gaps.Small, 0) };
        mark.Bind(PathIcon.DataProperty, mark.GetResourceObservable(icon));
        Paint(mark, colour);
        return mark;
    }

    /// <summary>A place the body breaks its schema, or one its check could not tell of: the member in the code font, then
    /// what is wrong there or why it was not told.</summary>
    private static Control BreakRow(SchemaBreak broken)
    {
        PathIcon mark = Mark(broken.Unjudged ? IconKeys.TestSkipped : IconKeys.TestFailed, broken.Unjudged ? TokenKeys.Test_Skipped : TokenKeys.Test_Failed);
        TextBlock lead = new() { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = broken.Unjudged ? EndpointWords.NotCheckedAt : EndpointWords.BreaksAt, VerticalAlignment = VerticalAlignment.Center };
        TextBlock at = new TextBlock { Classes = { StyleClasses.Code }, Text = broken.At, VerticalAlignment = VerticalAlignment.Center };
        TextBlock said = new() { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = EndpointWords.BreakSaid(broken.Said), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Paint(said, TokenKeys.TextMuted);
        said[ShownWords.TipProperty] = broken.Said;
        DockPanel.SetDock(mark, Dock.Left);
        DockPanel.SetDock(lead, Dock.Left);
        DockPanel.SetDock(at, Dock.Left);
        return new DockPanel { Height = ListRow.Height, Children = { mark, lead, at, said } };
    }

    public void Clear()
    {
        Response = null;
        Results = [];
        Breaks = [];
        shown.IsVisible = false;
        empty.IsVisible = true;
        ToolButtons.Grey(Save, WhyNotSaved);
    }

    private void ShowPart(bool body)
    {
        parts.Choice = body;
        if (Response is not { } response)
        {
            return;
        }
        // What it says of a binary body is a sentence, which wraps; a body's own lines stay as they came.
        bool wraps = body && response.IsBinary;
        text.TextWrapping = wraps ? TextWrapping.Wrap : TextWrapping.NoWrap;
        ScrollViewer.SetHorizontalScrollBarVisibility(text, wraps ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
        text.Text = body
            ? response.Pretty
            : string.Join("\n", [string.Create(CultureInfo.InvariantCulture, $"{response.Version} {response.Status} {response.Reason}"), .. response.Headers.Select(h => $"{h.Key}: {h.Value}")]);
    }

    private static void Paint(Control control, string token)
    {
        AvaloniaProperty property = control is PathIcon ? PathIcon.ForegroundProperty : TextBlock.ForegroundProperty;
        control.Bind(property, control.GetResourceObservable(token));
    }
}
