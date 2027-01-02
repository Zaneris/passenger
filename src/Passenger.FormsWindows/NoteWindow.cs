using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Passenger.Win32;
using Window = Avalonia.Controls.Window;

namespace Passenger.FormsWindows;

/// <summary>What an icon in a Mac's menu bar tells the person (NotifyIcon.ShowBalloonTip), in a small window below it: over every other one and in whatever space the person is, given neither
/// the keys nor the front, and gone after a while the mouse isn't on it, or once it is pressed. macOS' own notifications are for an app that is a bundle, and only where the person allows them.</summary>
internal sealed class NoteWindow : Window
{
    /// <summary>As long as Windows shows one, where the person asked for no other time.</summary>
    private static readonly TimeSpan Stays = TimeSpan.FromSeconds(5);

    private const double Widest = 320, Narrowest = 220, Round = 12, Shadow = 14, Gap = 10;

    private readonly ShownNote note;
    private readonly DispatcherTimer leaves;
    private PixelPoint? stands;
    private bool isOver;

    public NoteWindow(ShownNote note)
    {
        this.note = note;
        leaves = new DispatcherTimer(Stays, DispatcherPriority.Normal, (_, _) => Leave(NoteEvent.TimedOut));
        leaves.Stop();
        bool isDark = ActualThemeVariant == ThemeVariant.Dark;
        IBrush ink = new SolidColorBrush(isDark ? Colors.White : Colors.Black);
        TextBlock said = new() { Text = note.Text, TextWrapping = TextWrapping.Wrap, Foreground = ink, FontSize = 12, IsVisible = note.Text.Length > 0 };
        StackPanel words = new() { Spacing = 2, Children = { new TextBlock { Text = note.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = ink, FontSize = 13, IsVisible = note.Title.Length > 0 }, said } };
        DockPanel all = new() { Children = { words } };
        if (Picture(note.Kind) is { } picture)
        {
            DockPanel.SetDock(picture, Dock.Left);
            all.Children.Insert(0, picture);
        }
        Border box = new()
        {
            Child = all, Padding = new Thickness(14, 12), Margin = new Thickness(Shadow), CornerRadius = new CornerRadius(Round), MinWidth = Narrowest, MaxWidth = Widest, BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(isDark ? Color.FromRgb(0x2B, 0x2B, 0x2D) : Color.FromRgb(0xF6, 0xF6, 0xF6)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)),
            BoxShadow = new BoxShadows(new BoxShadow { Blur = Shadow, OffsetY = 3, Color = Color.FromArgb(0x50, 0, 0, 0) }),
        };
        (Template, Title, WindowDecorations, CanResize) = (new FuncControlTemplate<NoteWindow>((_, _) => box), note.Title, WindowDecorations.None, false);
        (ShowActivated, ShowInTaskbar, Topmost, Focusable, WindowStartupLocation) = (false, false, true, false, WindowStartupLocation.Manual);
        (Background, TransparencyLevelHint) = (Brushes.Transparent, [WindowTransparencyLevel.Transparent]);
        box.Measure(new Avalonia.Size(Widest + (2 * Shadow), double.PositiveInfinity));
        (Width, Height) = (box.DesiredSize.Width, box.DesiredSize.Height);
        box.PointerEntered += (_, _) => leaves.Stop();
        box.PointerExited += (_, _) => Wait();
        box.PointerReleased += (_, released) =>
        {
            if (released.InitialPressMouseButton == MouseButton.Left)
            {
                Leave(NoteEvent.Clicked);
            }
        };
    }

    public IconKey From => note.From;

    /// <summary>Puts it below its icon and off the screen's sides, but not away from under the mouse.</summary>
    /// <param name="foot">The middle of the icon's foot, in the screen's units.</param>
    /// <param name="free">What of the screen is free there.</param>
    public void StandBelow(Avalonia.Point foot, Win32.Rect free)
    {
        // The window is wider than what is seen of it by its shadow's room.
        double least = free.Left + Gap - Shadow, most = free.Right - Gap + Shadow - Width;
        PixelPoint place = new((int)Math.Clamp(foot.X - (Width / 2), least, Math.Max(least, most)), (int)(Math.Max(foot.Y, free.Top) - (Shadow / 2)));
        if (place != stands && !IsPointerOver)
        {
            Position = place;
            stands = place;
        }
    }

    /// <summary>Shows it, tells the program so, and has a reader say it.</summary>
    public void Tell()
    {
        Show();
        MacFront.Overlie(TryGetPlatformHandle());
        Heard.OfNote(note.From, NoteEvent.Shown);
        // By the form the person is in: VoiceOver passes over what a window without the keys says, and what a program says that isn't in front.
        (WindowSystem.It as AvaloniaWindows)?.Forms.FirstOrDefault(form => form.IsActive)?.Face.Peer.Announce(string.Join(". ", new[] { note.Title, note.Text }.Where(each => each.Length > 0)), isUrgent: false);
        Wait();
    }

    private void Wait()
    {
        leaves.Stop();
        if (!isOver)
        {
            leaves.Start();
        }
    }

    /// <summary>It goes, and the program is told by what.</summary>
    public void Leave(NoteEvent why)
    {
        if (isOver)
        {
            return;
        }
        isOver = true;
        leaves.Stop();
        Close();
        Heard.OfNote(note.From, why);
    }

    /// <summary>A round sign of its kind, as Windows puts before the words; none for a plain one.</summary>
    private static Control? Picture(NoteKind kind)
    {
        const double Across = 24;
        (Color Ground, string Sign)? drawn = kind switch
        {
            NoteKind.Information => (Color.FromRgb(0x00, 0x67, 0xC0), "i"), NoteKind.Warning => (Color.FromRgb(0xB3, 0x5C, 0x00), "!"), NoteKind.Error => (Color.FromRgb(0xC4, 0x2B, 0x1C), "×"), _ => null,
        };
        return drawn is not var (ground, sign) ? null : new Panel
        {
            Width = Across, Height = Across, Margin = new Thickness(0, 1, 12, 0), VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                new Ellipse { Fill = new SolidColorBrush(ground) },
                new TextBlock { Text = sign, Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            },
        };
    }
}
