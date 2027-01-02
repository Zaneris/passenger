using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Xaml.Features;

namespace Passenger.App.Xaml;

/// <summary>A colour picker over a swatch: a square of saturation and brightness for the hue chosen on the bar under
/// it, an alpha bar, each dragged across or stepped by the arrows, the colour before and after, and its hex to read or type.
/// Choose (or Enter) gives the colour, Cancel or Escape leaves it; over a colour that cannot be written, Choose is greyed,
/// saying why, and Enter gives nothing. Each colour it moves to is told as it moves (<see cref="Changing"/>). Its gradients
/// are the colours being chosen; its chrome is the theme's. Over a narrow editor it is held to the editor's width (<see cref="Within"/>), and in one too
/// short for it under or over its line, to the room there (<see cref="WithinHeight"/>).</summary>
public sealed class ColourPicker : Border, CSharp.IGivesWayInHeight, CSharp.IHeardPopup
{
    /// <summary>How tall the square of shades is of itself.</summary>
    private const double ShadesHeight = 160;

    /// <summary>The least the square of shades gives way to, still a square to drag across.</summary>
    private const double LeastShades = 64;

    private readonly ShadeSquare square;
    private readonly HueBar hue;
    private readonly AlphaBar alpha;
    private readonly Border after;
    private readonly TextBox hex;
    private readonly bool chooses;
    private double h;
    private double s;
    private double v;
    private byte a;
    private bool typing;
    private bool shown;

    /// <param name="alpha">Whether the colour's alpha is chosen too: without, it stays as it was, whatever is typed, and its bar is hidden.</param>
    public ColourPicker(Argb start, Words? unchangeable = null, bool alpha = true)
    {
        chooses = unchangeable is null;
        Classes.Add(StyleClasses.Popup);
        Width = PopupFrame.Narrow;
        Padding = PopupFrame.Inset;
        (h, s, v) = ToHsv(start);
        a = start.A;
        square = new ShadeSquare(this) { Height = ShadesHeight, [ShownWords.NameProperty] = XamlWords.Shade };
        hue = new HueBar(this) { Height = 14, [ShownWords.NameProperty] = XamlWords.Hue };
        this.alpha = new AlphaBar(this) { Height = 14, IsVisible = alpha, [ShownWords.NameProperty] = XamlWords.Opacity };
        // The swatches as tall as the field and buttons beside them, rounded as they are.
        Border before = new() { Width = 28, Height = 28, Background = new SolidColorBrush(ToColor(start)) };
        after = new Border { Width = 28, Height = 28 };
        before.Bind(Border.CornerRadiusProperty, before.GetResourceObservable(TokenKeys.ControlRadius, r => r is CornerRadius c ? new CornerRadius(c.TopLeft, 0, 0, c.BottomLeft) : default(CornerRadius)));
        after.Bind(Border.CornerRadiusProperty, after.GetResourceObservable(TokenKeys.ControlRadius, r => r is CornerRadius c ? new CornerRadius(0, c.TopRight, c.BottomRight, 0) : default(CornerRadius)));
        hex = new TextBox { Classes = { StyleClasses.Code }, [ShownWords.NameProperty] = XamlWords.Hex };
        Button choose = new() { [ShownWords.ContentProperty] = XamlWords.Choose, Classes = { StyleClasses.Primary }, IsDefault = chooses, IsEnabled = chooses };
        choose[ShownWords.TipProperty] = unchangeable;
        choose.Click += (_, _) => Chosen?.Invoke(this, Colour);
        StackPanel answers = DialogFooter.Popup(choose, () => Chosen?.Invoke(this, null));
        TypedText.Hear(hex, FromHex);
        Child = new StackPanel
        {
            Spacing = Gaps.Normal,
            Children =
            {
                square,
                hue,
                this.alpha,
                new Footing(new StackPanel { Orientation = Orientation.Horizontal, Children = { before, after } }, hex, answers),
            },
        };
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Show();
        shown = true;
        Dispatcher.UIThread.Post(() =>
        {
            hex.Focus();
            hex.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    AutomationControlType CSharp.IHeardPopup.Role => AutomationControlType.Group;

    Passenger.Core.Words CSharp.IHeardPopup.Called => XamlWords.Colour;

    /// <summary>The colour chosen, or null when the picker was left.</summary>
    public event EventHandler<Argb?>? Chosen;

    /// <summary>Held to a room narrower than its own width, its square and bars narrowing with it and its answers going under
    /// its hex where the row leaves the hex too little (<see cref="Footing"/>); its own width in a wider one.</summary>
    public void Within(double room) => Width = Math.Min(PopupFrame.Narrow, Math.Max(0, room));

    /// <summary>Held to a room lower than it is of itself, its square of shades giving way, down to <see cref="LeastShades"/>;
    /// its own height in a taller one.</summary>
    public void WithinHeight(double room)
    {
        square.Height = ShadesHeight;
        if (double.IsPositiveInfinity(room))
        {
            return;
        }
        Measure(Size.Infinity);
        square.Height = Math.Clamp(ShadesHeight - (DesiredSize.Height - room), LeastShades, ShadesHeight);
    }

    /// <summary>The square of saturation and brightness, which the pointer drags across and the arrows step over.</summary>
    public Control Shades => square;

    /// <summary>The colour the picker moved to, as the pointer drags or the hex is typed.</summary>
    public event EventHandler<Argb>? Changing;

    /// <summary>The colour as the picker has it now.</summary>
    public Argb Colour
    {
        get
        {
            (byte r, byte g, byte b) = FromHsv(h, s, v);
            return new Argb(a, r, g, b);
        }
    }

    /// <summary>The hue's full colour, the square's corner.</summary>
    private Color HueColour
    {
        get
        {
            (byte r, byte g, byte b) = FromHsv(h, 1, 1);
            return Color.FromRgb(r, g, b);
        }
    }

    /// <summary>Takes a colour as typed in the hex field, once it reads as one.</summary>
    private void FromHex()
    {
        if (typing || KnownColours.Parse(hex.Text) is not { } typed)
        {
            return;
        }
        (h, s, v) = ToHsv(typed);
        a = alpha.IsVisible ? typed.A : a;
        typing = true;
        Show();
        typing = false;
    }

    /// <summary>Sets what the pointer chose on the square, the hue or the alpha bar.</summary>
    private void Pick(double? hueAt = null, (double S, double V)? shade = null, double? alphaAt = null)
    {
        h = hueAt ?? h;
        (s, v) = shade ?? (s, v);
        a = alphaAt is { } chosen ? (byte)Math.Round(chosen * 255) : a;
        Show();
    }

    private void Show()
    {
        Argb colour = Colour;
        after.Background = new SolidColorBrush(ToColor(colour));
        if (!typing)
        {
            TypedText.Set(hex, colour.Hex);
        }
        foreach (Area area in (Area[])[square, hue, alpha])
        {
            area.InvalidateVisual();
            area.TellMoved();
        }
        if (shown)
        {
            Changing?.Invoke(this, colour);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Chosen?.Invoke(this, null);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && e.Source is not Button { IsDefault: false })
        {
            if (chooses)
            {
                Chosen?.Invoke(this, Colour);
            }
            e.Handled = true;
        }
    }

    private static Color ToColor(Argb colour) => Color.FromArgb(colour.A, colour.R, colour.G, colour.B);

    private static (double H, double S, double V) ToHsv(Argb colour)
    {
        double r = colour.R / 255.0;
        double g = colour.G / 255.0;
        double b = colour.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        double hue = delta == 0 ? 0 : max == r ? 60 * ((g - b) / delta % 6) : max == g ? 60 * (((b - r) / delta) + 2) : 60 * (((r - g) / delta) + 4);
        return ((hue + 360) % 360, max == 0 ? 0 : delta / max, max);
    }

    private static (byte R, byte G, byte B) FromHsv(double hue, double saturation, double value)
    {
        double c = value * saturation;
        double x = c * (1 - Math.Abs((hue / 60 % 2) - 1));
        double m = value - c;
        (double r, double g, double b) = hue switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return ((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    /// <summary>The swatches before and after, the hex and the answers in a row, the hex taking what the others leave; where
    /// that is less than <see cref="LeastHex"/>, the answers go to a row of their own under it, at the right.</summary>
    private sealed class Footing : Panel
    {
        /// <summary>The least the hex is wide beside the answers: a colour's with its alpha, #RRGGBBAA, in the code's font.</summary>
        private const double LeastHex = 90;

        private const double Gap = Gaps.Normal;

        private readonly Control swatches;
        private readonly Control field;
        private readonly Control answers;

        /// <summary>Whether the answers stand in a row of their own, as last measured.</summary>
        private bool apart;

        public Footing(Control swatches, Control field, Control answers)
        {
            this.swatches = swatches;
            this.field = field;
            this.answers = answers;
            Children.AddRange([swatches, field, answers]);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            swatches.Measure(Size.Infinity);
            answers.Measure(Size.Infinity);
            double beside = availableSize.Width - swatches.DesiredSize.Width - answers.DesiredSize.Width - (2 * Gap);
            apart = beside < LeastHex;
            field.Measure(new Size(Math.Max(0, apart ? availableSize.Width - swatches.DesiredSize.Width - Gap : beside), availableSize.Height));
            double width = double.IsFinite(availableSize.Width) ? availableSize.Width
                : swatches.DesiredSize.Width + field.DesiredSize.Width + answers.DesiredSize.Width + (2 * Gap);
            return new Size(width, apart ? Row() + Gap + answers.DesiredSize.Height : Row());
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double row = Row();
            Size answered = answers.DesiredSize;
            swatches.Arrange(new Rect(0, (row - swatches.DesiredSize.Height) / 2, swatches.DesiredSize.Width, swatches.DesiredSize.Height));
            double left = swatches.DesiredSize.Width + Gap;
            double right = apart ? finalSize.Width : finalSize.Width - answered.Width - Gap;
            field.Arrange(new Rect(left, (row - field.DesiredSize.Height) / 2, Math.Max(0, right - left), field.DesiredSize.Height));
            answers.Arrange(new Rect(finalSize.Width - answered.Width, apart ? row + Gap : (row - answered.Height) / 2, answered.Width, answered.Height));
            return finalSize;
        }

        /// <summary>The height of the swatches' row, the answers' too where they stand in it.</summary>
        private double Row() => Math.Max(Math.Max(swatches.DesiredSize.Height, field.DesiredSize.Height), apart ? 0 : answers.DesiredSize.Height);
    }

    /// <summary>A control the pointer drags across, which takes the place it is pressed or dragged to as a fraction of
    /// its width and height, and the arrows step along, a hundredth of it at a time (a tenth with Shift), Home and End to its
    /// ends; a screen reader meets it as a slider (<see cref="AreaPeer"/>).</summary>
    private abstract class Area : Control
    {
        private AreaPeer? peer;
        private bool dragging;

        protected Area(ColourPicker picker)
        {
            Picker = picker;
            Focusable = true;
            Cursor = new Cursor(StandardCursorType.Cross);
            Tokens.Follow(this, InvalidateVisual);
        }

        protected ColourPicker Picker { get; }

        /// <summary>Where the colour stands on it now, as fractions of its width and height.</summary>
        public abstract Point Place { get; }

        /// <summary>The number a screen reader hears at its right edge (360 degrees of hue, 100 % of opacity).</summary>
        public virtual double Most => 100;

        /// <summary>The number a screen reader hears where it stands now.</summary>
        public double Number => Math.Round(Place.X * Most);

        /// <summary>What a screen reader hears in its number's place, where it chooses more than one; null for a bar.</summary>
        public virtual Passenger.Core.Words? Said => null;

        /// <summary>Tells a reader where it stands now, where one reads it.</summary>
        public void TellMoved() => peer?.Moved();

        /// <summary>Takes the place along its width a reader sets.</summary>
        public void Along(double x) => At(Math.Clamp(x, 0, 1), Place.Y);

        protected override AutomationPeer OnCreateAutomationPeer() => peer = new AreaPeer(this);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || (e.KeyModifiers & ~KeyModifiers.Shift) != KeyModifiers.None)
            {
                return;
            }
            double step = e.KeyModifiers == KeyModifiers.Shift ? 0.1 : 0.01;
            Point? to = e.Key switch
            {
                Key.Left => Place.WithX(Place.X - step),
                Key.Right => Place.WithX(Place.X + step),
                Key.Up => Raised(step),
                Key.Down => Raised(-step),
                Key.Home => Place.WithX(0),
                Key.End => Place.WithX(1),
                _ => null,
            };
            if (to is { } place)
            {
                At(Math.Clamp(place.X, 0, 1), Math.Clamp(place.Y, 0, 1));
                e.Handled = true;
            }
        }

        /// <summary>Where Up or Down takes it: on along a bar, as Right and Left do.</summary>
        protected virtual Point Raised(double by) => Place.WithX(Place.X + by);

        /// <summary>A token's brush as the area draws, in the theme in force.</summary>
        protected IBrush Token(string key) => Tokens.Brush(this, key);

        /// <summary>A bar's marker at a place along it (0 to 1).</summary>
        protected void Marker(DrawingContext context, Rect area, double at)
        {
            // A bar hidden (a colour without alpha) is drawn at no width.
            double x = Math.Clamp(at * area.Width, 2, Math.Max(2, area.Width - 2));
            context.DrawRectangle(null, new Pen(Token(TokenKeys.Picker_RingInner), 2), new Rect(x - 3, -1, 6, area.Height + 2), 2, 2);
            context.DrawRectangle(null, new Pen(Token(TokenKeys.Picker_RingOuter), 1), new Rect(x - 4.5, -2.5, 9, area.Height + 5), 3, 3);
        }

        protected abstract void At(double x, double y);

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            Focus(NavigationMethod.Pointer);
            e.Pointer.Capture(this);
            Point before = Place;
            dragging = true;
            HeldDrag.Begin(this, () =>
            {
                dragging = false;
                At(before.X, before.Y);
            });
            Take(e.GetPosition(this));
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            if (dragging && e.Pointer.Captured == this)
            {
                Take(e.GetPosition(this));
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            dragging = false;
            e.Pointer.Capture(null);
        }

        private void Take(Point point) =>
            At(Math.Clamp(point.X / Math.Max(1, Bounds.Width), 0, 1), Math.Clamp(point.Y / Math.Max(1, Bounds.Height), 0, 1));
    }

    /// <summary>An area as a screen reader meets it: a slider, a bar's of its number (<see cref="Area.Most"/>), the square's
    /// saying both of what it chooses (<see cref="Area.Said"/>).</summary>
    private sealed class AreaPeer(Area area) : ControlAutomationPeer(area), IRangeValueProvider, IValueProvider
    {
        private (double Number, string? Words) told = (area.Number, area.Said?.Shown);

        double IRangeValueProvider.Value => area.Number;

        public double Minimum => 0;

        public double Maximum => area.Most;

        public double SmallChange => area.Most / 100;

        public double LargeChange => area.Most / 10;

        public bool IsReadOnly => area.Said is not null;

        string? IValueProvider.Value => area.Said?.Shown;

        public void SetValue(double value) => area.Along(value / area.Most);

        /// <summary>Refused: two numbers are no one text to set, and the hex beside it takes a colour whole.</summary>
        [VerbatimWords("a screen reader's call refused, which UI Automation or AppKit carries to the reader as an error code, never as words")]
        public void SetValue(string? value) => throw new InvalidOperationException("A shade is set by its keys or its hex");

        /// <summary>Tells a reader where the area stands now, where that changed.</summary>
        public void Moved()
        {
            (double number, string? words) = told;
            told = (area.Number, area.Said?.Shown);
            if (told != (number, words))
            {
                PeerChanges.Tell(this, RangeValuePatternIdentifiers.ValueProperty, number, told.Number);
                PeerChanges.Tell(this, ValuePatternIdentifiers.ValueProperty, words, told.Words);
            }
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

        protected override object? GetProviderCore(Type providerType) =>
            providerType == (area.Said is null ? typeof(IValueProvider) : typeof(IRangeValueProvider)) ? null : base.GetProviderCore(providerType);
    }

    /// <summary>Saturation left to right, brightness bottom to top, over the hue chosen.</summary>
    private sealed class ShadeSquare(ColourPicker picker) : Area(picker)
    {
        public override Point Place => new(Picker.s, 1 - Picker.v);

        public override Passenger.Core.Words? Said => XamlWords.ShadeSaid(saturation: Numbers.Percent(Picker.s * 100, 0), brightness: Numbers.Percent(Picker.v * 100, 0));

        protected override Point Raised(double by) => Place.WithY(Place.Y - by);

        protected override void At(double x, double y) => Picker.Pick(shade: (x, 1 - y));

        public override void Render(DrawingContext context)
        {
            Rect area = new(Bounds.Size);
            // White to clear and clear to black are the colour model's own saturation and brightness, not the window's.
            context.FillRectangle(new SolidColorBrush(Picker.HueColour), area, 3);
            context.FillRectangle(new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) },
            }, area, 3);
            context.FillRectangle(new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Colors.Black, 1) },
            }, area, 3);
            Point at = new(Picker.s * area.Width, (1 - Picker.v) * area.Height);
            context.DrawEllipse(null, new Pen(Token(TokenKeys.Picker_RingInner), 2), at, 5, 5);
            context.DrawEllipse(null, new Pen(Token(TokenKeys.Picker_RingOuter), 1), at, 6.5, 6.5);
        }
    }

    /// <summary>The hues, red through the spectrum back to red.</summary>
    private sealed class HueBar(ColourPicker picker) : Area(picker)
    {
        public override Point Place => new(Picker.h / 360, 0);

        public override double Most => 360;

        protected override void At(double x, double y) => Picker.Pick(hueAt: Math.Min(359.9, x * 360));

        public override void Render(DrawingContext context)
        {
            Rect area = new(Bounds.Size);
            LinearGradientBrush spectrum = new()
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            };
            for (int i = 0; i <= 6; i++)
            {
                (byte r, byte g, byte b) = FromHsv(i * 60 % 360, 1, 1);
                spectrum.GradientStops.Add(new GradientStop(Color.FromRgb(r, g, b), i / 6.0));
            }
            context.FillRectangle(spectrum, area, 3);
            Marker(context, area, Picker.h / 360);
        }
    }

    /// <summary>The colour from clear to opaque.</summary>
    private sealed class AlphaBar(ColourPicker picker) : Area(picker)
    {
        public override Point Place => new(Picker.a / 255.0, 0);

        protected override void At(double x, double y) => Picker.Pick(alphaAt: x);

        public override void Render(DrawingContext context)
        {
            Rect area = new(Bounds.Size);
            Argb colour = Picker.Colour;
            for (double x = 0; x < area.Width; x += 7)
            {
                for (double y = 0; y < area.Height; y += 7)
                {
                    if (((int)(x / 7) + (int)(y / 7)) % 2 == 0)
                    {
                        context.FillRectangle(Token(TokenKeys.Picker_Checker), new Rect(x, y, Math.Min(7, area.Width - x), Math.Min(7, area.Height - y)));
                    }
                }
            }
            context.FillRectangle(new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, colour.R, colour.G, colour.B), 0), new GradientStop(Color.FromRgb(colour.R, colour.G, colour.B), 1) },
            }, area, 3);
            Marker(context, area, Picker.a / 255.0);
        }
    }
}
