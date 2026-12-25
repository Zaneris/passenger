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

/// <summary>A test's answer: the status, time and size, each criterion the request was given passed or failed with what the
/// response had, each place its body breaks the schema its app's OpenAPI document gives it, and the body (JSON indented, an
/// exception as every one is shown, its places links) or the headers, with a button that saves the body's bytes as they came
/// (<see cref="SaveRequested"/>). One that never came is its reason alone, or, where something mends it, that offer alone.</summary>
public sealed class ResponseView : DockPanel
{
    /// <summary>The status, its reason and its time and size: short of room its reason gives way, the others kept whole.</summary>
    private readonly ShrinkingRow figures;
    private readonly TextBlock status = Figure();
    private readonly TextBlock reason = Figure();
    private readonly TextBlock took = Figure();

    /// <summary>Why no answer came, wrapping, in place of everything of one.</summary>
    private readonly WrappingWords failure = new() { Classes = { StyleClasses.Strong }, Margin = new Thickness(Gaps.Normal), IsVisible = false };

    /// <summary>What the answer came to, or why none did, in words.</summary>
    private Words? said;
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
    /// <summary>The body where it is an exception, in place of its text.</summary>
    private readonly ScrollViewer thrown = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsVisible = false };
    private readonly ConsoleLinks links;
    private readonly EmptyState empty;
    private readonly Panel shown;
    /// <summary>Why the last answer came as it did, with what mends it (<see cref="Offer"/>).</summary>
    private readonly Banner offer = new();
    private readonly Button mend;
    private Action? mending;

    /// <param name="emptyText">What it says before any answer.</param>
    /// <param name="links">What finds the files an exception's frames name.</param>
    public ResponseView(Words emptyText, ConsoleLinks links)
    {
        this.links = links;
        ScrollViewer.SetHorizontalScrollBarVisibility(text, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(text, ScrollBarVisibility.Auto);
        parts.Add(true, EndpointWords.Body);
        parts.Add(false, EndpointWords.Headers);
        parts.Choice = true;
        parts.Chosen += (_, body) => ShowPart(body);
        Save = ToolButtons.Of(IconKeys.Export, EndpointWords.SaveBody, () => SaveRequested?.Invoke(this, EventArgs.Empty));
        Save.Name = "responseSave";
        ToolButtons.Grey(Save, WhyNotSaved);
        ShrinkingRow.SetKeepsWidth(status, true);
        ShrinkingRow.SetKeepsWidth(took, true);
        figures = new ShrinkingRow { Spacing = Gaps.Normal, VerticalAlignment = VerticalAlignment.Center, Children = { status, reason, took } };
        ToolFlow.SetFills(figures, new ToolLayout.Fills(0));
        ShrinkingRow.SetGoesWhole(reason, true);
        ShrinkingRow.SetLeast(reason, 40);
        // In a side dock's width always a row of their own, so an answer's longer time never moves them.
        ShrinkingRow tools = new() { Spacing = Gaps.Small, Children = { parts, Save } };
        ToolFlow.SetBreaksUnder(tools, 400);
        ToolFlow head = new() { Spacing = Gaps.Small, Margin = new Thickness(Gaps.Normal, Gaps.Small), Children = { figures, tools } };
        DockPanel content = new();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(criteria, Dock.Top);
        content.Children.Add(head);
        content.Children.Add(criteria);
        content.Children.Add(new Panel { Children = { text, thrown } });
        empty = new EmptyState(emptyText);
        shown = content;
        shown.IsVisible = false;
        mend = offer.Link(null, () => mending?.Invoke());
        Children.Add(offer);
        Children.Add(new Panel { Children = { shown, failure, empty } });
    }

    /// <summary>A place in an exception's trace clicked, to be opened as a console's link is.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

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

    /// <summary>What the answer came to, or why none did.</summary>
    public string Summary => said?.Shown ?? string.Empty;

    /// <summary>The body or headers as shown.</summary>
    public string Shown => text.Text ?? string.Empty;

    /// <summary>The body as the exception it is, while it shows; null for any other.</summary>
    public ThrownView? Thrown => thrown is { IsVisible: true, Content: ThrownView exception } ? exception : null;

    /// <summary>What the banner over the answer says of it, null while it says nothing.</summary>
    public string? Offered => offer.Said;

    /// <summary>Says over the answer shown why it came as it did, with a link that mends it (Run of an app that is not
    /// running), until the next request; alone where nothing was reached, which its words say.</summary>
    public void Offer(Words why, Words fix, Action run)
    {
        failure.IsVisible &= Response is not { Unreached: true };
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
        Say(what, null, what, null, TokenKeys.TextMuted);
        criteria.Children.Clear();
        text.Text = string.Empty;
        ShowThrown(null);
        ToolButtons.Grey(Save, WhyNotSaved);
    }

    /// <summary>A request that could not be sent, and why.</summary>
    public void Refused(Words why)
    {
        Sending(why);
        Fail(why);
    }

    /// <summary>Why no answer came, in place of the parts of one.</summary>
    private void Fail(Words why)
    {
        said = why;
        shown.IsVisible = false;
        ShownWords.Set(failure, TextBlock.TextProperty, why);
        Paint(failure, TokenKeys.Test_Failed);
        failure.IsVisible = true;
    }

    /// <summary>The line over an answer: its status and its time and size whole, its reason in the room they leave.</summary>
    private void Say(Words whole, Words? code, Words? why, Words? measures, string colour)
    {
        said = whole;
        failure.IsVisible = false;
        foreach ((TextBlock part, Words? words) in ((TextBlock, Words?)[])[(status, code), (reason, why), (took, measures)])
        {
            ShownWords.Set(part, TextBlock.TextProperty, words);
            part.IsVisible = words is not null;
            Paint(part, colour);
        }
        ShownWords.Set(figures, ToolTip.TipProperty, whole);
    }

    private static TextBlock Figure() => new() { Classes = { StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <summary>What another view shows, shown here too: its answer held to the same criteria, or why nothing was sent.</summary>
    public void ShowAs(ResponseView other)
    {
        if (other.Response is { } answered)
        {
            Show(answered, other.Results, other.Breaks);
        }
        else if (other.said is { } why)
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
        string code = response.Status.ToString(CultureInfo.InvariantCulture);
        Words time = Durations.Words(response.Elapsed);
        Words size = Sizes.Words(response.Size);
        Say(response.Cut ? EndpointWords.AnsweredCut(code, response.Reason, time, size) : EndpointWords.Answered(code, response.Reason, time, size),
            Words.Verbatim(code), Words.Verbatim(response.Reason), response.Cut ? EndpointWords.TookCut(time, size) : EndpointWords.Took(time, size),
            Passed ? TokenKeys.Test_Passed : TokenKeys.Test_Failed);
        criteria.Children.Clear();
        ShowPart(parts.Choice);
        ToolButtons.Grey(Save, WhyNotSaved);
        if (response.Error is { } error)
        {
            Fail(EndpointWords.FailedIn(error, time));
            return;
        }
        foreach (Words note in response.Notes)
        {
            TextBlock said = new WrappingWords { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = note, Margin = new Thickness(0, 0, 0, Gaps.Tight) };
            Paint(said, TokenKeys.TextMuted);
            criteria.Children.Add(said);
        }
        // The check every answer gets is worth a line only where it failed: nobody asked for it.
        foreach (ExpectationResult result in results.Where(r => !(r.Passed && ReferenceEquals(r.Expectation, Expectation.Answered))))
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
        failure.IsVisible = false;
        said = null;
        offer.Say(null);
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
        ShowThrown(body && response.Status >= 500 && ThrownView.Is(response.Body) ? response.Body : null);
        // What it says of a binary body is a sentence, which wraps; a body's own lines stay as they came.
        bool wraps = body && response.IsBinary;
        text.TextWrapping = wraps ? TextWrapping.Wrap : TextWrapping.NoWrap;
        ScrollViewer.SetHorizontalScrollBarVisibility(text, wraps ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
        text.Text = body
            ? response.Pretty
            : string.Join("\n", [string.Create(CultureInfo.InvariantCulture, $"{response.Version} {response.Status} {response.Reason}"), .. response.Headers.Select(h => $"{h.Key}: {h.Value}")]);
    }

    /// <summary>Shows the body as the exception it is, in place of its text; null for its text.</summary>
    private void ShowThrown(string? exception)
    {
        thrown.Content = exception is null ? null : new ThrownView(exception, links, link => LinkClicked?.Invoke(this, link), copies: true) { Margin = new Thickness(Gaps.Normal, Gaps.Tight, Gaps.Normal, Gaps.Normal) };
        thrown.IsVisible = exception is not null;
        text.IsVisible = exception is null;
    }

    private static void Paint(Control control, string token)
    {
        AvaloniaProperty property = control is PathIcon ? PathIcon.ForegroundProperty : TextBlock.ForegroundProperty;
        control.Bind(property, control.GetResourceObservable(token));
    }
}
