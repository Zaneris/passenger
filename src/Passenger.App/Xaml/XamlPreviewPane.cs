using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Xaml;

/// <summary>The design view beside a XAML file: a header naming it and what it is doing, and the frame at its own size on the
/// editor's background, the last one faded where the XAML does not load, why laid over its foot once the typing rests. One larger
/// than the pane is drawn smaller to fit it, until it is zoomed (<see cref="IZoomed"/>), by the previewer itself, never as a
/// picture, so its text stays as sharp as the IDE's own at any scale; the frame lands pixel for pixel on the screen. Where the
/// previewer says which element is where, a click on the frame chooses the element under it and the element at the editor's
/// caret is outlined.</summary>
public sealed class XamlPreviewPane : DockPanel, IZoomed, IOwnKeys
{
    private readonly XamlPreview preview;
    private readonly DesignHeader header;
    private readonly Banner errorBar = Banner.Wrapping(error: true);

    /// <summary>The place the error speaks of, by its file and line.</summary>
    private readonly Button errorPlace;

    /// <summary>Says why the XAML does not load once the typing has rested and the completion list has closed
    /// (<see cref="ShowFault"/>): till then the picture stands as it did, so it keeps still as a word is typed.</summary>
    private readonly Debounce faultLater;

    /// <summary>The fault said over the frame; null while none is.</summary>
    private PreviewFault? faultShown;

    /// <summary>How strongly the last good frame stands while the XAML as it is does not load.</summary>
    private const double Faded = 0.8;
    private readonly Banner noticeBar = Banner.Wrapping();
    private readonly Image image;
    private readonly Canvas marks;
    private readonly ElementOutline outline;
    private readonly Border edge;
    private readonly ToolWindows.EmptyState waiting;
    private readonly Panel view;

    /// <summary>The size the root is drawn at: its design's, a phone's or a tablet's, shown while the previewer takes one.</summary>
    private readonly ComboBox sizes;

    /// <summary>What a MAUI page is drawn as: its screen and platform, shown while its previewer is MAUI's.</summary>
    private readonly ComboBox screens;
    private readonly ComboBox platforms;

    /// <summary>The theme it is drawn in: the app's own, light or dark, shown while the previewer takes one.</summary>
    private readonly ComboBox themes;

    /// <summary>The zoom's bar, whole in one row, shown while there is a frame.</summary>
    private readonly StackPanel zoomBar;

    /// <summary>Add Design-Time Data, shown where the page's bound texts are blank for want of it.</summary>
    private readonly Button addData;

    /// <summary>Why the page is drawn without data where that can't be added, whole under the bar's choosers.</summary>
    private readonly TextBlock dataSaid = MutedText.Summary();

    /// <summary>The bar of those choosers and the zoom, under the header.</summary>
    private readonly Border looks;

    /// <summary>Whether the choosers are being set to what the preview draws, which chooses nothing.</summary>
    private bool showingLook;

    /// <summary>The frame in its design's units, scaled to the size it is shown at.</summary>
    private readonly LayoutTransformControl scaled;

    /// <summary>Asks the previewer for the scale the pane's size calls for once a resize pauses, so a splitter's drag
    /// draws no frame per step.</summary>
    private readonly Debounce redraw;
    private TopLevel? shownOn;

    /// <summary>The scale the pane's window draws at.</summary>
    private double windowScale = 1;

    /// <summary>How much of its design's size the frame is shown at: as zoomed, else 1 where the pane holds it, less where it
    /// does not.</summary>
    private double fit = 1;

    /// <summary>The zoom chosen; null while the frame follows the pane's room.</summary>
    private double? zoomed;

    /// <summary>Whether a frame following the room fills it (Fit Zoom to Window) rather than only shrinks to it.</summary>
    private bool filling;

    /// <summary>The most pixels a unit and in all a previewer is asked to draw: past them the frame is enlarged as a picture,
    /// as each edit's frame crosses from the previewer whole.</summary>
    private const double MostScale = 4;
    private const double MostPixels = 16_000_000;
    private Rect? outlined;

    /// <summary>The title of an action the pane's words offer (<see cref="XamlPreview.Offers"/>), by its id.</summary>
    private readonly Func<string, Words> titleOf;

    public XamlPreviewPane(XamlPreview preview, Func<string, Words> titleOf)
    {
        this.preview = preview;
        this.titleOf = titleOf;
        // Alone in its editor's place it holds the keys, so the keymap's run from it.
        Focusable = true;
        sizes = new ToolDropDown
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Gaps.Wide, 0, 0, 0),
            IsVisible = false,
            ItemsSource = DropDown.Choices([DesignSize, .. Passenger.Xaml.Features.PreviewSize.Offered.Select(Named)]),
            SelectedIndex = 0,
        };
        ShownWords.Set(sizes, ToolTip.TipProperty, XamlWords.SizeTip);
        sizes.SelectionChanged += (_, _) => preview.Size = sizes.SelectedIndex > 0 ? Passenger.Xaml.Features.PreviewSize.Offered[sizes.SelectedIndex - 1] : null;
        screens = Chooser([.. MauiLook.Screens.Select(s => s.Shown)], XamlWords.ScreenTip);
        platforms = Chooser([.. MauiLook.Platforms.Select(p => Words.Verbatim(p.Shown))], XamlWords.PlatformTip);
        themes = Chooser([XamlWords.OwnTheme, XamlWords.Light, XamlWords.Dark], XamlWords.ThemeTip);
        screens.SelectionChanged += (_, _) => Choose(preview.Look with { Screen = screens.SelectedIndex >= 0 ? MauiLook.Screens[screens.SelectedIndex] : null });
        platforms.SelectionChanged += (_, _) => Choose(preview.Look with { Platform = platforms.SelectedIndex >= 0 ? MauiLook.Platforms[platforms.SelectedIndex].Platform : null });
        themes.SelectionChanged += (_, _) =>
        {
            if (!showingLook)
            {
                preview.Dark = themes.SelectedIndex switch { 1 => false, 2 => true, _ => null };
                LookChosen?.Invoke(this, EventArgs.Empty);
            }
        };
        header = new DesignHeader(XamlWords.Preview, [AppActions.ShowProperties], action => ActionRequested?.Invoke(this, action), sizes);
        // A bar of their own under the header, so in a narrow pane they wrap to rows rather than crowd the header out.
        zoomBar = ZoomBar.Of(this);
        ToolWindows.ToolFlow choosers = new() { Margin = new Thickness(ListRow.TextStart, Gaps.Hair), Spacing = Gaps.Small };
        addData = ToolButtons.Of(AppActions.AddDesignData, IconKeys.Add, ActionTitles.AddDesignData, action => ActionRequested?.Invoke(this, action));
        ToolButtons.Word(addData, ActionTitles.AddDesignData);
        choosers.Children.AddRange([screens, platforms, themes, zoomBar, addData]);
        dataSaid.Margin = new Thickness(ListRow.TextStart, Gaps.Hair, ListRow.TextStart, Gaps.Small);
        looks = ToolWindows.ToolBars.OverEditor(new StackPanel { Children = { choosers, dataSaid } });
        looks.IsVisible = false;
        image = new Image { Stretch = Stretch.Fill };
        // The element at the caret, drawn over the frame in the frame's own units, so it shrinks with it.
        outline = new ElementOutline();
        marks = new Canvas { IsHitTestVisible = false, Children = { outline } };
        Panel framed = new() { Children = { image, marks } };
        framed.PointerPressed += OnFramePressed;
        scaled = new LayoutTransformControl { Child = framed };
        edge = new DesignEdge(scaled);
        waiting = new ToolWindows.EmptyState { MaxWidth = 320, HorizontalAlignment = HorizontalAlignment.Center };
        waiting.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        errorBar.VerticalAlignment = VerticalAlignment.Bottom;
        errorPlace = errorBar.Link(null, () =>
        {
            if (faultAt is { } at)
            {
                PlaceChosen?.Invoke(this, at);
            }
        });
        faultLater = new Debounce(Editors.TypingPauses.PreviewFault, () =>
        {
            ShowFault();
            return Task.CompletedTask;
        });
        scroller = new ScrollViewer { Content = edge };
        view = new Panel { ClipToBounds = true, Background = Brushes.Transparent, Children = { scroller, waiting, errorBar } };
        view.SizeChanged += (_, _) => Resize();
        // A press beside the frame gives the pane the keys, its zoom's among them.
        view.PointerPressed += (_, _) => Focus();
        WheelZoom.Over(view, () => preview.Frame is not null, points =>
        {
            for (int step = Math.Abs(points); step > 0; step--)
            {
                (points > 0 ? (Action)ZoomIn : ZoomOut)();
            }
        });
        KeyDown += (_, e) =>
        {
            if (ZoomBar.CommandFor(this, e) is { } command)
            {
                command();
                e.Handled = true;
            }
        };
        redraw = new Debounce(TimeSpan.FromMilliseconds(150), () =>
        {
            preview.Scaling = Asked;
            return Task.CompletedTask;
        });
        Children.Add(header.Bar);
        Children.Add(looks);
        Children.Add(noticeBar);
        Children.Add(view);
        this.Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Editor_Background));
        preview.Changed += (_, _) => Show();
        AttachedToVisualTree += (_, _) =>
        {
            shownOn = TopLevel.GetTopLevel(this);
            if (shownOn is not null)
            {
                windowScale = shownOn.RenderScaling;
                preview.Scaling = Asked;
                shownOn.ScalingChanged += Rescaled;
            }
            if (Application.Current?.PlatformSettings is { } system)
            {
                system.ColorValuesChanged += SystemChanged;
            }
            preview.FollowSystem();
            preview.Document.Document.Decorations.Changed += Marked;
            Typed();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            shownOn?.ScalingChanged -= Rescaled;
            shownOn = null;
            if (Application.Current?.PlatformSettings is { } system)
            {
                system.ColorValuesChanged -= SystemChanged;
            }
            preview.Document.Document.Decorations.Changed -= Marked;
            redraw.Stop();
            faultLater.Stop();
        };
        Show();
    }

    /// <summary>The theme, or a MAUI page's screen or platform, was chosen, the preview now drawn so; raised on the UI thread.</summary>
    public event EventHandler? LookChosen;

    /// <summary>An action the pane offers was asked for, by its id: one its words offer (Build for XAML Preview, Rebuild
    /// Solution), or its header's Properties.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>An element of the file was clicked in the frame; raised on the UI thread.</summary>
    public event EventHandler<PreviewElement>? ElementChosen;

    /// <summary>The place the error speaks of was clicked: where it is in the file's text; raised on the UI thread.</summary>
    public event EventHandler<int>? PlaceChosen;

    /// <summary>Whether the completion list is open over the file's editor, as a word half typed; given by the window.</summary>
    public Func<bool> Completing { get; init; } = () => false;

    /// <summary>The frame shown.</summary>
    public Image Frame => image;

    /// <summary>The outline of the element at the caret.</summary>
    public Control Outline => outline;

    /// <summary>The element's box outlined, in the frame's units; null while none is.</summary>
    public Rect? Outlined => outline.IsVisible ? outlined : null;

    /// <summary>The chooser of the size the root is drawn at.</summary>
    public ComboBox Sizes => sizes;

    /// <summary>Why the page is drawn without data, as the bar says it; null where it says nothing.</summary>
    public string? DataSaid => dataSaid.IsVisible ? dataSaid.Text : null;

    /// <summary>The button that adds the page design-time data, shown where it is offered.</summary>
    public Button AddData => addData;

    /// <summary>The choosers of a MAUI page's screen and platform, and of any preview's theme.</summary>
    public ComboBox Screens => screens;

    public ComboBox Platforms => platforms;

    public ComboBox ThemeChooser => themes;

    private void SystemChanged(object? sender, Avalonia.Platform.PlatformColorValues e) => preview.FollowSystem();

    /// <summary>What scrolls the frame where it is zoomed past the pane's room.</summary>
    private readonly ScrollViewer scroller;

    /// <summary>The zoom the frame is shown at: 1 is a unit of the design a unit.</summary>
    public double Zoom => fit;

    public event EventHandler? Zoomed;

    public void ZoomIn() => ZoomTo(ZoomedPicture.StepIn(fit));

    public void ZoomOut() => ZoomTo(ZoomedPicture.StepOut(fit));

    public void ActualSize() => ZoomTo(1);

    /// <summary>The whole frame filling the pane's room, kept as that changes until it is zoomed.</summary>
    public void Fit()
    {
        (zoomed, filling) = (null, true);
        Resize();
    }

    private void ZoomTo(double zoom)
    {
        zoomed = zoom;
        Resize();
    }

    /// <summary>The zoom's keys are the pane's own while it has the keys, ahead of the IDE's keymap.</summary>
    public bool TakesKey(KeyEventArgs e) => ZoomBar.CommandFor(this, e) is not null;

    /// <summary>The scale the previewer is asked to draw at: the frame's on the screen, within what one is asked for.</summary>
    private double Asked
    {
        get
        {
            Size design = preview.FrameSize;
            double most = design.Width > 0 && design.Height > 0
                ? Math.Min(PreviewWire.Largest / Math.Max(design.Width, design.Height), Math.Sqrt(MostPixels / (design.Width * design.Height)))
                : MostScale;
            return Math.Min(windowScale * fit, Math.Min(MostScale, most));
        }
    }

    /// <summary>The chooser's first item: the root at the size its XAML designs it at.</summary>
    public static Words DesignSize => XamlWords.DesignSize;

    /// <summary>A size as the chooser names it: a phone's or a tablet's screen, upright or turned, and its size in units.</summary>
    private static Words Named(Passenger.Xaml.Features.PreviewSize size) => XamlWords.Screen(size.Name switch
    {
        "Phone" => XamlWords.Phone,
        "Phone, turned" => XamlWords.PhoneTurned,
        "Tablet" => XamlWords.Tablet,
        "Tablet, turned" => XamlWords.TabletTurned,
        _ => Words.Verbatim(size.Name),
    }, Words.Verbatim(size.Width.ToString("0", CultureInfo.InvariantCulture)), Words.Verbatim(size.Height.ToString("0", CultureInfo.InvariantCulture)));

    /// <summary>How far the outline stands outside the box it outlines.</summary>
    public const double OutlineWidth = ElementOutline.Breadth;

    /// <summary>What the header says the previewer is doing; null while it says nothing.</summary>
    public string? HeaderSaid => header.Said;

    /// <summary>What is said over the frame of the framework it is drawn for; null while it is the one chosen.</summary>
    public string? NoticeShown => noticeBar.Said;

    /// <summary>The error shown over the frame's foot; null while there is none.</summary>
    public string? ErrorShown => errorBar.Said;

    /// <summary>The link to the place the error speaks of, shown with it where it names one.</summary>
    public Button ErrorPlace => errorPlace;

    /// <summary>Where in the file's text the error shown is.</summary>
    private int? faultAt;

    /// <summary>The file was typed in, or its completion list closed: what does not load yet is said once that rests.</summary>
    public void Typed()
    {
        if (preview.Fault is not null && !ReferenceEquals(preview.Fault, faultShown))
        {
            faultLater.Restart();
        }
    }

    /// <summary>The code's marks came after what the preview says of the same fault: said in their words then.</summary>
    private void Marked(object? sender, DecorationKind kind)
    {
        if (kind == DecorationKind.Markers && faultShown is not null && ReferenceEquals(faultShown, preview.Fault))
        {
            ShowFault();
        }
    }

    /// <summary>Says why the XAML does not load, over the last frame faded: in the words the code's own mark on that line says
    /// it, where it has one, else the previewer's, its place a link. One waiting for the completion list is said as that
    /// closes (<see cref="Typed"/>); none, the frame stands as it is.</summary>
    private void ShowFault()
    {
        PreviewFault? fault = preview.Fault;
        if (fault is not null && Completing())
        {
            return;
        }
        faultShown = fault;
        edge.Opacity = fault is null ? 1 : Faded;
        header.Say(fault is null ? preview.Status : null, drawn: preview.Frame is not null);
        if (fault is null)
        {
            errorBar.Say(null);
            return;
        }
        Workspace.OpenDocument file = preview.Document.Document;
        TextSnapshot text = file.Text.Snapshot;
        Words said = fault.Message;
        faultAt = fault.At is { } sent ? Math.Min(sent, text.Length) : null;
        if (faultAt is { } at)
        {
            int line = text.GetLineFromOffset(at);
            Marker[] marks = [.. file.Markers.Where(m => m.Kind == MarkerKind.Error && text.GetLineFromOffset(Math.Min(m.Range.Start, text.Length)) == line)
                .OrderBy(m => Math.Abs(m.Range.Start - at))];
            if (marks is [{ } mark, ..])
            {
                (said, faultAt) = (mark.Told, mark.Range.Start);
            }
        }
        ShownWords.Set(errorPlace, ContentControl.ContentProperty, faultAt is { } place ? Words.Verbatim(LinePlaces.WithLine(file.Name, text, place)) : null);
        errorPlace.IsVisible = faultAt is not null;
        errorBar.Say(said);
    }

    /// <summary>Outlines an element's box in the frame, or none.</summary>
    public void ShowOutline(PreviewElement? element)
    {
        if (element is null || preview.Frame is null)
        {
            outline.IsVisible = false;
            return;
        }
        outlined = element.Box;
        outline.Around(element.Box);
    }

    /// <summary>A chooser of what a MAUI page is drawn as.</summary>
    private static ComboBox Chooser(Words[] items, Words tip)
    {
        ComboBox chooser = new ToolDropDown
        {
            VerticalAlignment = VerticalAlignment.Center,
            ItemsSource = DropDown.Choices(items),
        };
        return ToolButtons.Tip(chooser, tip);
    }

    /// <summary>A chooser's choice, made the preview's unless the chooser is only being shown what it draws.</summary>
    private void Choose(MauiLook look)
    {
        if (showingLook || look == preview.Look)
        {
            return;
        }
        preview.Look = look;
        LookChosen?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The bar's choosers that the previewer takes a choice of, shown what the file is drawn as: a MAUI page's own
    /// choice, else its build's platform and that platform's kind of screen.</summary>
    private void ShowLook()
    {
        sizes.IsVisible = preview.TakesSizes;
        screens.IsVisible = platforms.IsVisible = preview.TakesLooks;
        themes.IsVisible = preview.TakesThemes;
        ToolButtons.Grey(themes, preview.WhyOneTheme, XamlWords.ThemeTip);
        addData.IsVisible = preview.Missing is { Add: not null };
        if (preview.Missing is { } missing && addData.IsVisible)
        {
            ToolButtons.Tip(addData, XamlWords.AddDataTip(Words.Verbatim(missing.Type)));
        }
        MutedText.Say(dataSaid, preview.Frame is null ? null : preview.WithoutDataFor);
        zoomBar.IsVisible = preview.Frame is not null;
        looks.IsVisible = screens.IsVisible || themes.IsVisible || preview.Frame is not null;
        MauiLook look = preview.Look;
        string platform = look.Platform ?? preview.BuiltPlatform;
        showingLook = true;
        screens.SelectedIndex = MauiLook.Screens.ToList().IndexOf(look.Screen ?? MauiLook.ScreenFor(platform));
        platforms.SelectedIndex = MauiLook.Platforms.Select(p => p.Platform).ToList().IndexOf(platform);
        themes.SelectedIndex = preview.WhyOneTheme is not null ? 0 : preview.Dark switch { null => 0, false => 1, true => 2 };
        showingLook = false;
    }

    private void OnFramePressed(object? sender, PointerPressedEventArgs e)
    {
        Point at = e.GetPosition(image);
        if (!e.GetCurrentPoint(image).Properties.IsLeftButtonPressed)
        {
            return;
        }
        if (preview.ElementAt(at) is { } chosen)
        {
            e.Handled = true;
            ElementChosen?.Invoke(this, chosen);
        }
        // A tab under the press shows, one the text doesn't write too.
        preview.Press(at);
    }

    /// <summary>The window moved to a screen of another scale: the previewer draws at that one.</summary>
    private void Rescaled(object? sender, EventArgs e)
    {
        windowScale = ((TopLevel)sender!).RenderScaling;
        Resize();
    }

    /// <summary>Works out how much of its design's size the frame is shown at, as zoomed or fitting the pane, asks the previewer
    /// to draw it so once that settles, and shows the frame it has meanwhile.</summary>
    private void Resize()
    {
        double was = fit;
        Size design = preview.FrameSize;
        // The edge's margin and border stand outside the frame at every scale.
        double room = 2 * (edge.Margin.Left + edge.BorderThickness.Left);
        fit = zoomed ?? (design.Width > 0 && design.Height > 0 && view.Bounds.Width > room && view.Bounds.Height > room
            ? Math.Min(filling ? ZoomedPicture.Most : 1, Math.Min((view.Bounds.Width - room) / design.Width, (view.Bounds.Height - room) / design.Height))
            : 1);
        // One following the room is laid out in it, never scrolled for a rounded pixel.
        scroller.HorizontalScrollBarVisibility = scroller.VerticalScrollBarVisibility = zoomed is null ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        double asked = Asked;
        if (Math.Abs(preview.Scaling - asked) >= 0.01)
        {
            redraw.Restart();
        }
        double shown = fit;
        if (preview.Frame is { } frame && design.Width > 0)
        {
            // Its pixels land one for one where it can: a smaller one following the room stands as it is until the next.
            double drawn = frame.PixelSize.Width / design.Width / windowScale;
            shown = Math.Abs(drawn - fit) <= 0.01 || (drawn < fit && zoomed is null && asked >= windowScale * fit) ? drawn : fit;
        }
        if (scaled.LayoutTransform is not ScaleTransform { ScaleX: double standing } || Math.Abs(standing - shown) > 1e-9)
        {
            scaled.LayoutTransform = new ScaleTransform(shown, shown);
        }
        if (Math.Abs(fit - was) > 1e-9)
        {
            Zoomed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Show()
    {
        if (preview.Fault is null)
        {
            faultLater.Stop();
            ShowFault();
        }
        else
        {
            Typed();
        }
        ShowLook();
        image.Source = preview.Frame;
        image.Width = preview.FrameSize.Width;
        image.Height = preview.FrameSize.Height;
        marks.Width = preview.FrameSize.Width;
        marks.Height = preview.FrameSize.Height;
        edge.IsVisible = preview.Frame is not null;
        waiting.Say(preview.Status);
        waiting.Offer(preview.Offers, preview.Offers is { } offered ? titleOf(offered) : null);
        waiting.IsVisible = preview.Frame is null;
        noticeBar.Say(preview.Notice);
        if (preview.Frame is null)
        {
            outline.IsVisible = false;
        }
        Resize();
    }
}
