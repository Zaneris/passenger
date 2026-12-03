using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Welcome;

/// <summary>The first start's question, laid over the window before anything else: the theme, chosen from large pictures of
/// Passenger in each (its own and every theme it carries); dark or light, chosen from pictures of the theme just chosen in
/// each, or the system's by a small choice under them; then the keymap, from a tile of each Settings offers showing its own
/// keys for a few actions, Vim mode over it a small choice under them. A click or Enter chooses, put in force at once through
/// <c>change</c>, so the page is drawn in it; the arrow keys move between the choices, Back returns to the question before,
/// and Escape or Keep the Defaults ends it keeping what is in force. Every key is the page's while it shows.</summary>
public sealed class FirstStartView : UserControl, IOwnKeys
{
    /// <summary>The gap between two tiles.</summary>
    private const double Gap = Gaps.Page;


    private readonly Func<AppSettings> now;
    private readonly Action<Func<AppSettings, AppSettings>> change;
    private readonly Func<string, Words> titleOf;
    private readonly Dictionary<string, Bitmap> pictures = [];
    private readonly TextBlock title = new() { Classes = { StyleClasses.WelcomeTitle } };
    private readonly TextBlock about = new WrappingWords { Classes = { StyleClasses.WelcomeSubtitle } };
    private readonly Grid tiles = new();
    private readonly Button system;
    private readonly PathIcon systemChosen = new() { Classes = { StyleClasses.FirstStartCheck } };
    private readonly TextBlock systemWords = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button vim;
    private readonly PathIcon vimChosen = new() { Classes = { StyleClasses.FirstStartCheck } };
    private readonly Button back = new() { Classes = { StyleClasses.Link, StyleClasses.FirstStartQuiet }, [ShownWords.ContentProperty] = WelcomeWords.Back };
    private readonly Button keep = new() { Classes = { StyleClasses.Link, StyleClasses.FirstStartQuiet }, [ShownWords.ContentProperty] = WelcomeWords.KeepDefaults };

    /// <param name="titleOf">An action's title, as the window's actions name it.</param>
    public FirstStartView(Func<AppSettings> now, Action<Func<AppSettings, AppSettings>> change, Func<string, Words> titleOf)
    {
        this.now = now;
        this.change = change;
        this.titleOf = titleOf;
        Classes.Add(StyleClasses.FirstStart);
        Focusable = true;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        Looks = [.. Carried()];

        Image mark = new() { Classes = { StyleClasses.WelcomeMark }, Source = new Bitmap(AssetLoader.Open(new Uri("avares://Passenger/Assets/passenger.png"))) };
        RenderOptions.SetBitmapInterpolationMode(mark, BitmapInterpolationMode.HighQuality);
        Grid hero = new() { Classes = { StyleClasses.WelcomeHero }, ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        // Both at the hero's top, so the heading stands still whether a question's words take one line or two.
        mark.VerticalAlignment = VerticalAlignment.Top;
        hero.Children.Add(mark);
        hero.Children.Add(new StackPanel { [Grid.ColumnProperty] = 1, VerticalAlignment = VerticalAlignment.Top, Children = { title, about } });

        systemChosen.Bind(PathIcon.DataProperty, systemChosen.GetResourceObservable(IconKeys.Check));
        system = new Button
        {
            Classes = { StyleClasses.FirstStartSystem },
            Content = new StackPanel { Classes = { StyleClasses.FirstStartCaption }, Children = { systemChosen, systemWords } },
        };
        system.Click += (_, _) => ChooseVariant(ThemeChoice.System);
        vimChosen.Bind(PathIcon.DataProperty, vimChosen.GetResourceObservable(IconKeys.Check));
        vim = new Button
        {
            Classes = { StyleClasses.FirstStartSystem },
            Content = new StackPanel { Classes = { StyleClasses.FirstStartCaption }, Children = { vimChosen, new TextBlock { [ShownWords.TextProperty] = WelcomeWords.VimOverKeys, VerticalAlignment = VerticalAlignment.Center } } },
        };
        vim.Click += (_, _) => ToggleVim();
        back.Click += (_, _) => Show(Shown == Screen.Keymap ? Screen.DarkOrLight : Screen.Theme);
        keep.Click += (_, _) => End();
        DockPanel foot = new() { Classes = { StyleClasses.FirstStartFoot } };
        DockPanel.SetDock(keep, Dock.Right);
        foot.Children.Add(keep);
        foot.Children.Add(back);

        StackPanel page = new() { Classes = { StyleClasses.FirstStartPage }, Children = { hero, tiles, system, vim, foot } };
        HeldTop middle = new() { Child = page };
        ScrollViewer scroller = new() { Content = middle };
        scroller.SizeChanged += (_, e) => middle.Resize(e.NewSize.Height);
        Content = scroller;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        ActualThemeVariantChanged += (_, _) =>
        {
            // The system's dark or light moved under the themes' pictures: the tiles come again, the keys where they were.
            bool held = IsKeyboardFocusWithin;
            Fill();
            if (held)
            {
                FocusChoice();
            }
        };
        Loaded += (_, _) =>
        {
            // Let go of as the page left the window, so read again.
            if (pictures.Count == 0)
            {
                Fill();
            }
            FocusChoice();
        };
        Unloaded += (_, _) =>
        {
            foreach (Bitmap picture in pictures.Values)
            {
                picture.Dispose();
            }
            pictures.Clear();
        };
        Show(Screen.Theme);
    }

    /// <summary>The page in the middle of the view, as tall as the view at least, its top held where the first question
    /// shown at the view's height put it, so the heading stands still from one question to the next; a page taller than the
    /// view starts at its top and scrolls.</summary>
    private sealed class HeldTop : Decorator
    {
        private double view;
        private double? top;

        /// <summary>The view's height changed: the page's top is found again from the question shown.</summary>
        public void Resize(double height)
        {
            view = height;
            top = null;
            InvalidateMeasure();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (Child is not { } page)
            {
                return default;
            }
            page.Measure(availableSize.WithHeight(double.PositiveInfinity));
            double held = top ??= Math.Max(0, (view - page.DesiredSize.Height) / 2);
            return new Size(page.DesiredSize.Width, Math.Max(view, held + page.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Child?.Arrange(new Rect(0, top ?? 0, finalSize.Width, Child.DesiredSize.Height));
            return finalSize;
        }
    }

    /// <summary>The page's three questions.</summary>
    public enum Screen
    {
        Theme,
        DarkOrLight,
        Keymap,
    }

    /// <summary>The actions whose keys a keymap's tile shows.</summary>
    private static readonly string[] KeysShown = [AppActions.FindAction, AppActions.GoToFile, AppActions.SaveAll];

    /// <summary>A theme offered: Passenger's own (<see cref="Theme"/> null) or one it carries, its name and what it is like
    /// in a few words.</summary>
    public sealed record Look(SourcedTheme? Theme, string Name, Words Words)
    {
        /// <summary>Its picture in dark or light, among the app's resources.</summary>
        public Uri Picture(bool dark) => new($"avares://Passenger/Assets/FirstStart/{FirstStartPictures.FileOf(Name, dark)}");
    }

    /// <summary>The themes offered, in the order shown: Passenger's own, then each it carries that has its pictures.</summary>
    public IReadOnlyList<Look> Looks { get; }

    /// <summary>The question shown.</summary>
    public Screen Shown { get; private set; }

    /// <summary>The tiles shown, in their order: the themes', Dark and Light, or the keymaps'.</summary>
    public IReadOnlyList<Button> Tiles => [.. tiles.Children.OfType<Button>()];

    /// <summary>The small choice under Dark and Light to follow the system's dark or light.</summary>
    public Button SystemChoice => system;

    /// <summary>The small choice under the keymaps to turn Vim mode on or off over the one chosen.</summary>
    public Button VimChoice => vim;

    /// <summary>The way back to the question before.</summary>
    public Button Back => back;

    /// <summary>The page ended, by a choice of keymap, Escape or Keep the Defaults.</summary>
    public event EventHandler? Ended;

    public bool TakesKey(KeyEventArgs e) => true;

    /// <summary>Passenger's own theme and every theme it carries whose pictures it carries too, each described in the
    /// language in force where its file describes it so, by the words before its description's first colon.</summary>
    private static IEnumerable<Look> Carried()
    {
        yield return new Look(null, "Passenger", WelcomeWords.PassengerLook);
        foreach (ListedTheme listed in BuiltInThemes.Listed(ThemeResources.Kinds).Listed)
        {
            if (!listed.Code && listed.Read.Read is { } theme && listed.Named is { } named)
            {
                Look look = new(named, theme.Name, Words.Verbatim(theme.DescribedIn(UiLanguage.InForce).Split(':', '：')[0].Trim()));
                if (AssetLoader.Exists(look.Picture(dark: true)) && AssetLoader.Exists(look.Picture(dark: false)))
                {
                    yield return look;
                }
            }
        }
    }

    /// <summary>Shows a question, its tiles marking what is in force, the keys at that choice.</summary>
    public void Show(Screen screen)
    {
        Shown = screen;
        Fill();
        if (IsLoaded)
        {
            FocusChoice();
        }
    }

    /// <summary>The theme chosen: put in force and kept, then dark or light asked in it.</summary>
    public void ChooseLook(Look look)
    {
        change(settings => settings with { Look = look.Theme });
        Show(Screen.DarkOrLight);
    }

    /// <summary>Dark, light or the system's chosen: put in force and kept, then the keymap asked.</summary>
    public void ChooseVariant(ThemeChoice choice)
    {
        change(settings => settings with { Theme = choice });
        Show(Screen.Keymap);
    }

    /// <summary>A keymap chosen: put in force and kept, Vim mode as the small choice left it, which ends the page.</summary>
    public void ChooseKeymap(Passenger.Editor.KeymapPreset keymap)
    {
        change(settings => settings with { Keymap = keymap });
        End();
    }

    /// <summary>Vim mode turned on or off over the keymaps, in force at once, the keys staying on the choice.</summary>
    public void ToggleVim()
    {
        change(settings => settings with { VimMode = !settings.VimMode });
        Fill();
    }

    /// <summary>The page ends, keeping what is in force.</summary>
    public void End() => Ended?.Invoke(this, EventArgs.Empty);

    /// <summary>The tiles, words and marks of the question shown, in the theme and dark or light in force.</summary>
    private void Fill()
    {
        AppSettings settings = now();
        bool dark = ActualThemeVariant == ThemeVariant.Dark;
        tiles.Children.Clear();
        tiles.ColumnDefinitions.Clear();
        if (Shown == Screen.Theme)
        {
            ShownWords.Set(title, TextBlock.TextProperty, WelcomeWords.WelcomeTitle);
            Words place = SettingsDialog.PlaceOf(SettingsDialog.Appearance);
            ShownWords.Set(about, TextBlock.TextProperty, Themes.InHighContrast ? WelcomeWords.ChooseThemeContrast(Words.Verbatim(ThemeSource.HighContrast), place) : WelcomeWords.ChooseTheme(place));
            foreach (Look look in Looks)
            {
                Add(Tile(Words.Verbatim(look.Name), look.Words, look.Picture(dark), look.Theme == settings.Look, () => ChooseLook(look)));
            }
        }
        else if (Shown == Screen.DarkOrLight)
        {
            Look look = Looks.FirstOrDefault(l => l.Theme == settings.Look) ?? Looks[0];
            ShownWords.Set(title, TextBlock.TextProperty, WelcomeWords.DarkOrLight);
            ShownWords.Set(about, TextBlock.TextProperty, WelcomeWords.ComesInBoth(Words.Verbatim(look.Name), SettingsDialog.PlaceOf(SettingsDialog.Appearance)));
            Add(Tile(WelcomeWords.Dark, null, look.Picture(dark: true), settings.Theme == ThemeChoice.Dark, () => ChooseVariant(ThemeChoice.Dark)));
            Add(Tile(WelcomeWords.Light, null, look.Picture(dark: false), settings.Theme == ThemeChoice.Light, () => ChooseVariant(ThemeChoice.Light)));
        }
        else
        {
            ShownWords.Set(title, TextBlock.TextProperty, WelcomeWords.YourKeys);
            ShownWords.Set(about, TextBlock.TextProperty, WelcomeWords.ChooseKeys(SettingsDialog.PlaceOf(SettingsDialog.KeymapPage),
                SettingsDialog.PlaceOf(SettingsDialog.TypingPage)));
            foreach (Passenger.Editor.KeymapPreset keymap in SettingsDialog.KeymapChoices)
            {
                Add(Tile(KnownAs(keymap), PresetWords(keymap), null, settings.Keymap == keymap, () => ChooseKeymap(keymap), KeysOf(settings with { Keymap = keymap })));
            }
        }
        system.IsVisible = Shown == Screen.DarkOrLight;
        ShownWords.Set(systemWords, TextBlock.TextProperty, SystemWords());
        systemChosen.IsVisible = settings.Theme == ThemeChoice.System;
        system.Classes.Set(StyleClasses.Chosen, systemChosen.IsVisible);
        vim.IsVisible = Shown == Screen.Keymap;
        vimChosen.IsVisible = settings.VimMode;
        vim.Classes.Set(StyleClasses.Chosen, settings.VimMode);
        back.IsVisible = Shown != Screen.Theme;
    }

    /// <summary>A keymap's name as people know it, whatever the system.</summary>
    private static Words KnownAs(Passenger.Editor.KeymapPreset keymap) => Words.Verbatim(keymap switch
    {
        Passenger.Editor.KeymapPreset.VSCode => "VS Code",
        Passenger.Editor.KeymapPreset.IntelliJ => "IntelliJ IDEA",
        Passenger.Editor.KeymapPreset.Emacs => "Emacs",
        _ => "Visual Studio",
    });

    /// <summary>Which of a keymap's own it is on this system, where they differ: Visual Studio for Mac's on the Mac.</summary>
    private static Words PresetWords(Passenger.Editor.KeymapPreset keymap) => (keymap, OperatingSystem.IsMacOS()) switch
    {
        (Passenger.Editor.KeymapPreset.VisualStudio, true) => WelcomeWords.VisualStudioMacKeys,
        (Passenger.Editor.KeymapPreset.VisualStudio, false) => WelcomeWords.VisualStudioKeys,
        (Passenger.Editor.KeymapPreset.VSCode, true) => WelcomeWords.VsCodeMacKeys,
        (Passenger.Editor.KeymapPreset.VSCode, false) => WelcomeWords.VsCodeKeys,
        (Passenger.Editor.KeymapPreset.IntelliJ, true) => WelcomeWords.IntelliJMacKeys,
        (Passenger.Editor.KeymapPreset.IntelliJ, false) => WelcomeWords.IntelliJKeys,
        _ => WelcomeWords.EmacsKeys,
    };

    /// <summary>A keymap's own keys for <see cref="KeysShown"/>, each action's name over its first shortcut in a box as the
    /// Keymap page shows it.</summary>
    private StackPanel KeysOf(AppSettings with)
    {
        Passenger.Editor.Keymap keymap = AppActions.Keymap(with);
        StackPanel keys = new() { Margin = new Thickness(Gaps.Normal), Spacing = Gaps.Small };
        foreach (string action in KeysShown)
        {
            StackPanel one = new() { Children = { new WrappingWords { Classes = { StyleClasses.FirstStartWords }, [ShownWords.TextProperty] = titleOf(action) } } };
            if (KeyWords.Of(keymap, action) is { } first)
            {
                Border box = SettingsDialog.KeyBox(first);
                box.HorizontalAlignment = HorizontalAlignment.Left;
                one.Children.Add(box);
            }
            keys.Children.Add(one);
        }
        return keys;
    }

    private void Add(Button tile)
    {
        if (tiles.ColumnDefinitions.Count > 0)
        {
            tiles.ColumnDefinitions.Add(new ColumnDefinition(Gap, GridUnitType.Pixel));
        }
        tiles.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        Grid.SetColumn(tile, tiles.ColumnDefinitions.Count - 1);
        tiles.Children.Add(tile);
    }

    /// <summary>A choice's tile: its picture (or what stands in it, a keymap's keys), its name and a few words, marked when
    /// it is the one in force.</summary>
    private Button Tile(Words name, Words? words, Uri? picture, bool chosen, Action choose, Control? drawn = null)
    {
        Border frame = new() { Classes = { StyleClasses.FirstStartPicture }, Child = drawn };
        if (picture is not null)
        {
            // Never wider than its pixels keep sharp.
            Image image = new() { Source = Picture(picture), Stretch = Stretch.Uniform, MaxWidth = FirstStartPictures.Widest };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            frame.Child = image;
        }
        PathIcon check = new() { Classes = { StyleClasses.FirstStartCheck }, IsVisible = chosen };
        check.Bind(PathIcon.DataProperty, check.GetResourceObservable(IconKeys.Check));
        // The name wraps beside the tick where a narrow tile has no room for it on one line.
        TextBlock named = new WrappingWords { Classes = { StyleClasses.FirstStartName }, [ShownWords.TextProperty] = name, [Grid.ColumnProperty] = 1 };
        TextBlock said = new WrappingWords { Classes = { StyleClasses.FirstStartWords }, [ShownWords.TextProperty] = words, IsVisible = words is not null };
        Button tile = new()
        {
            Classes = { StyleClasses.FirstStartTile },
            Content = new StackPanel
            {
                Children = { frame, new Grid { Classes = { StyleClasses.FirstStartCaption }, ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { check, named } }, said },
            },
        };
        tile.Classes.Set(StyleClasses.Chosen, chosen);
        ShownWords.Set(tile, AutomationProperties.NameProperty, name);
        tile.Click += (_, _) => choose();
        return tile;
    }

    /// <summary>The small choice's words: to follow the system, saying which it is now where the system says.</summary>
    private static Words SystemWords()
    {
        string? shown = Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant switch
        {
            Avalonia.Platform.PlatformThemeVariant.Dark => "dark",
            Avalonia.Platform.PlatformThemeVariant.Light => "light",
            _ => null,
        };
        return shown is null ? WelcomeWords.FollowSystem : WelcomeWords.FollowSystemNow(shown);
    }

    /// <summary>A picture the app carries, read once while the page shows.</summary>
    private Bitmap Picture(Uri place)
    {
        string key = place.ToString();
        if (!pictures.TryGetValue(key, out Bitmap? picture))
        {
            using Stream stream = AssetLoader.Open(place);
            picture = new Bitmap(stream);
            pictures[key] = picture;
        }
        return picture;
    }

    /// <summary>The keys at the choice in force, unringed until a key moves them: its tile, or the system's choice.</summary>
    private void FocusChoice()
    {
        Control? chosen = Tiles.FirstOrDefault(t => t.Classes.Contains(StyleClasses.Chosen));
        if (system.IsVisible && system.Classes.Contains(StyleClasses.Chosen))
        {
            chosen = system;
        }
        (chosen ?? Tiles.FirstOrDefault() ?? (Control)this).Focus();
    }

    /// <summary>The small choice under the tiles of the question shown: the system's, Vim mode's, or none.</summary>
    private Button? Small => system.IsVisible ? system : vim.IsVisible ? vim : null;

    /// <summary>Left and Right move between the tiles, Down to the small choice under them and Up back; Escape ends the
    /// page keeping what is in force. Enter and Space are the focused button's own.</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        IReadOnlyList<Button> shown = Tiles;
        Control? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
        int at = focused is null ? -1 : shown.ToList().FindIndex(t => t == focused || t.IsVisualAncestorOf(focused));
        switch (e.Key)
        {
            case Key.Escape:
                End();
                break;
            case Key.Left or Key.Right when at >= 0:
                shown[Math.Clamp(at + (e.Key == Key.Right ? 1 : -1), 0, shown.Count - 1)].Focus(NavigationMethod.Directional);
                break;
            case Key.Left or Key.Right or Key.Up when at < 0:
                (shown.FirstOrDefault(t => t.Classes.Contains(StyleClasses.Chosen)) ?? shown[0]).Focus(NavigationMethod.Directional);
                break;
            case Key.Down when at >= 0 && Small is { } small:
                small.Focus(NavigationMethod.Directional);
                break;
            case Key.Down when at < 0 && focused != Small:
                shown[0].Focus(NavigationMethod.Directional);
                break;
            default:
                return;
        }
        e.Handled = true;
    }
}
