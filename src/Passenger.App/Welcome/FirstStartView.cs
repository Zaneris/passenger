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
/// <c>change</c>, so the page is drawn in it; the arrow keys move between the choices, Back returns to the question before, and
/// Escape or the button at the foot's right ends it keeping what is in force. Every key is the page's while it shows. Both
/// questions of pictures lay their cards out one way and at one size, as large as the window holds them (<see cref="CardFit"/>).</summary>
public sealed class FirstStartView : UserControl, IOwnKeys
{
    /// <summary>The gap between two tiles.</summary>
    private const double Gap = Gaps.Page;

    /// <summary>Dark and Light, the second question's cards.</summary>
    private const int Variants = 2;


    private readonly Func<AppSettings> now;
    private readonly Action<Func<AppSettings, AppSettings>> change;
    private readonly Func<string, Words> titleOf;
    private readonly Dictionary<string, Bitmap> pictures = [];
    private readonly TextBlock title = new() { Classes = { StyleClasses.WelcomeTitle } };
    private readonly TextBlock about = new WrappingWords { Classes = { StyleClasses.WelcomeSubtitle } };
    private readonly CardRows tiles = new();
    private readonly StackPanel page;
    private readonly Button system;
    private readonly PathIcon systemChosen = new() { Classes = { StyleClasses.FirstStartCheck } };
    private readonly TextBlock systemWords = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button vim;
    private readonly PathIcon vimChosen = new() { Classes = { StyleClasses.FirstStartCheck } };
    private readonly Button back = new() { Classes = { StyleClasses.Link, StyleClasses.FirstStartQuiet }, [ShownWords.ContentProperty] = WelcomeWords.Back };
    private readonly TextBlock counted = new() { Classes = { StyleClasses.FirstStartWords }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button onward = new();

    /// <summary>A theme's card's shape, from the theme's question's cards, kept for the questions after it.</summary>
    private CardShape? shape;

    /// <summary>The picture cards' fit to the view, every picture question's.</summary>
    private CardRowsFit fit;

    /// <summary>The width the view has for a row of cards.</summary>
    private double room;

    /// <summary>Whether a question was answered, so what is in force is the person's choice, no default.</summary>
    private bool answered;

    /// <summary>Whether the person last used the keys here, not the pointer, so what takes the keys next is ringed.</summary>
    private bool byKeys;

    /// <param name="titleOf">An action's title, as the window's actions name it.</param>
    public FirstStartView(Func<AppSettings> now, Action<Func<AppSettings, AppSettings>> change, Func<string, Words> titleOf)
    {
        this.now = now;
        this.change = change;
        this.titleOf = titleOf;
        Classes.Add(StyleClasses.FirstStart);
        Focusable = true;
        // Over the whole window, it keeps the keys as a popup does.
        PopupFrame.HoldKeys(this);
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
        onward.Click += (_, _) => End();
        DockPanel foot = new() { Classes = { StyleClasses.FirstStartFoot } };
        // A dialog's footer button, at the foot's right as a dialog's answers stand.
        StackPanel answers = DialogFooter.Listed(onward);
        DockPanel.SetDock(answers, Dock.Right);
        foot.Children.Add(answers);
        // Before Back, which comes and goes, so it stands still.
        foot.Children.Add(counted);
        back.VerticalAlignment = VerticalAlignment.Center;
        back.HorizontalAlignment = HorizontalAlignment.Left;
        back.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        foot.Children.Add(back);

        page = new StackPanel { Classes = { StyleClasses.FirstStartPage }, Children = { hero, tiles, system, vim, foot } };
        HeldTop middle = new(FitTo) { Child = page };
        ScrollViewer scroller = new() { Content = middle };
        scroller.SizeChanged += (_, e) => middle.Resize(e.NewSize);
        Content = scroller;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, _) => byKeys = false, RoutingStrategies.Tunnel);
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

    /// <summary>The page in the middle of the view, as tall as the view at least, its cards fitted to the view and its top
    /// held where the first question shown at the view's size put it, so the heading stands still from one question to the
    /// next; a page taller than the view starts at its top and scrolls.</summary>
    private sealed class HeldTop(Action<Size> fit) : Decorator
    {
        private Size view;
        private double? top;
        private bool fitted;

        /// <summary>The view's size changed: the cards are fitted again and the page's top found again from the question
        /// shown.</summary>
        public void Resize(Size size)
        {
            view = size;
            top = null;
            fitted = false;
            InvalidateMeasure();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (Child is not { } page)
            {
                return default;
            }
            if (!fitted && view.Width > 0)
            {
                fitted = true;
                fit(view);
            }
            page.Measure(availableSize.WithHeight(double.PositiveInfinity));
            double held = top ??= Math.Max(0, (view.Height - page.DesiredSize.Height) / 2);
            return new Size(page.DesiredSize.Width, Math.Max(view.Height, held + page.DesiredSize.Height));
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

    /// <summary>The button at the foot's right, a dialog's, which ends the page keeping what is in force: Keep the Defaults
    /// until something is chosen, then Skip the Rest, and on the last question Start.</summary>
    public Button Onward => onward;

    /// <summary>Which question it is, of how many.</summary>
    public TextBlock Counted => counted;

    /// <summary>The page ended, by its button or Escape.</summary>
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
        answered = true;
        change(settings => settings with { Look = look.Theme });
        Show(Screen.DarkOrLight);
    }

    /// <summary>Dark, light or the system's chosen: put in force and kept, then the keymap asked.</summary>
    public void ChooseVariant(ThemeChoice choice)
    {
        change(settings => settings with { Theme = choice });
        Show(Screen.Keymap);
    }

    /// <summary>A keymap chosen: put in force and kept, Vim mode as the small choice left it, the keys going to Start, so
    /// Enter once more ends the page.</summary>
    public void ChooseKeymap(Passenger.Editor.KeymapPreset keymap)
    {
        change(settings => settings with { Keymap = keymap });
        Fill();
        onward.Focus(byKeys ? NavigationMethod.Directional : NavigationMethod.Unspecified);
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
        Apply();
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
            Apply();
        }
        system.IsVisible = Shown == Screen.DarkOrLight;
        ShownWords.Set(systemWords, TextBlock.TextProperty, SystemWords());
        systemChosen.IsVisible = settings.Theme == ThemeChoice.System;
        system.Classes.Set(StyleClasses.Chosen, systemChosen.IsVisible);
        vim.IsVisible = Shown == Screen.Keymap;
        vimChosen.IsVisible = settings.VimMode;
        vim.Classes.Set(StyleClasses.Chosen, settings.VimMode);
        back.IsVisible = Shown != Screen.Theme;
        ShownWords.Set(counted, TextBlock.TextProperty, WelcomeWords.QuestionOf(at: (int)Shown + 1, count: Enum.GetValues<Screen>().Length));
        onward[ShownWords.ContentProperty] = Shown switch
        {
            Screen.Keymap => WelcomeWords.StartPassenger,
            Screen.Theme when !answered => WelcomeWords.KeepDefaults,
            _ => WelcomeWords.SkipRest,
        };
        onward.Classes.Set(StyleClasses.Primary, Shown == Screen.Keymap);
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

    private void Add(Button tile) => tiles.Children.Add(tile);

    /// <summary>The cards fitted to the view: the most across and the widest card that keep the theme's question and dark
    /// or light's whole in it, the page a full row of them wide on every question, so its heading stands still. Measured
    /// twice, the words above taking the page's width the first fit gave.</summary>
    private void FitTo(Size view)
    {
        Thickness margin = page.Margin;
        room = Math.Max(0, view.Width - margin.Left - margin.Right);
        double roomHeight = Math.Max(0, view.Height - margin.Top - margin.Bottom);
        // The small choice under dark or light's cards takes its place on that question alone.
        double small = system.MinHeight + system.Margin.Top + system.Margin.Bottom;
        double width = room;
        for (int round = 0; round < 2; round++)
        {
            if (Shown == Screen.Theme)
            {
                shape = ShapeOf(Math.Min(fit.Across > 0 ? fit.Width : room / Math.Max(1, Looks.Count), FirstStartPictures.Widest));
            }
            if (shape is not { } known)
            {
                return;
            }
            page.Width = width;
            page.Measure(new Size(view.Width, double.PositiveInfinity));
            double others = page.DesiredSize.Height - margin.Top - margin.Bottom - tiles.DesiredSize.Height - (Small?.DesiredSize.Height ?? 0);
            fit = CardFit.Of([(Looks.Count, others), (Variants, others + small)], room, roomHeight, Gap, known,
                FirstStartPictures.Widest + known.Inset, FirstStartPictures.Least + known.Inset);
            width = fit.RowWidth(Gap);
        }
        page.Width = width;
        Apply();
        // The page measured itself with the cards as they were; their new fit reaches it only through its own measure.
        page.InvalidateMeasure();
    }

    /// <summary>A theme's card's shape, the tallest of the theme's question's cards measured at a width.</summary>
    private CardShape? ShapeOf(double width)
    {
        CardShape? found = null;
        foreach (Button tile in Tiles)
        {
            tile.Measure(new Size(width, double.PositiveInfinity));
            if (tile.GetVisualDescendants().OfType<Image>().FirstOrDefault() is { DesiredSize: { Width: > 0 } drawn })
            {
                CardShape one = new(drawn.Height / drawn.Width, width - drawn.Width, tile.DesiredSize.Height - drawn.Height);
                found = found is { } tallest && tallest.Chrome >= one.Chrome ? tallest : one;
            }
        }
        return found;
    }

    /// <summary>The question's tiles laid as the view's fit says: a picture question's cards at the fit, a keymap's tiles as
    /// wide as their words need, their row past the page's sides alike where it is the wider, so the heading stands still.</summary>
    private void Apply()
    {
        bool keys = Shown == Screen.Keymap;
        bool fitted = room > 0 && Tiles.Count > 0;
        tiles.Fit = !keys ? fit : fitted ? KeysFit() : default;
        tiles.Margin = keys && fitted ? new Thickness(-Math.Max(0, tiles.Fit.RowWidth(Gap) - page.Width) / 2, 0) : default;
    }

    /// <summary>The keymaps' tiles in the fewest even rows that show every word whole, sharing the page's width where that
    /// is more than their words need.</summary>
    private CardRowsFit KeysFit()
    {
        double least = Tiles.Max(LeastWidth);
        int across = Tiles.Count;
        for (int rows = 2; across > 1 && Across(room, across) < least; rows++)
        {
            across = (Tiles.Count + rows - 1) / rows;
        }
        return new CardRowsFit(across, Math.Min(Across(room, across), Math.Max(least, Across(page.Width, across))));

        static double Across(double width, int across) => Math.Max(0, (width - ((across - 1) * Gap)) / across);
    }

    /// <summary>The least width a tile shows its words whole in, measured with each held to its own least. Every part is
    /// asked again both times, as one whose measure is valid gives its last size whatever changed inside it.</summary>
    private static double LeastWidth(Button tile)
    {
        tile.Measure(Size.Infinity);
        Layoutable[] parts = [tile, .. tile.GetVisualDescendants().OfType<Layoutable>()];
        WrappingWords[] words = [.. parts.OfType<WrappingWords>().Where(w => w.IsVisible)];
        foreach (WrappingWords one in words)
        {
            one.MaxWidth = one.LeastWidth;
        }
        Array.ForEach(parts, part => part.InvalidateMeasure());
        tile.Measure(Size.Infinity);
        double least = Math.Ceiling(tile.DesiredSize.Width);
        foreach (WrappingWords one in words)
        {
            one.ClearValue(MaxWidthProperty);
        }
        Array.ForEach(parts, part => part.InvalidateMeasure());
        return least;
    }

    /// <summary>A question's tiles in rows of <see cref="Fit"/>'s across, each as wide as it says, every row centered in a
    /// full row's width and as tall as its tallest tile, rows a gap apart; with none fitted, every tile in one row across
    /// the width given.</summary>
    private sealed class CardRows : Panel
    {
        private CardRowsFit fit;

        public CardRowsFit Fit
        {
            get => fit;
            set
            {
                fit = value;
                InvalidateMeasure();
            }
        }

        /// <summary>The tile in the row a number of rows from a tile's, nearest it across, or null where there is none.</summary>
        public Control? Beside(Control tile, int rows)
        {
            Control[] shown = [.. Children];
            int across = In(Bounds.Width).Across;
            int at = Array.IndexOf(shown, tile);
            int row = (at / across) + rows;
            if (at < 0 || row < 0 || row * across >= shown.Length)
            {
                return null;
            }
            double middle = tile.Bounds.Center.X;
            return shown.Skip(row * across).Take(across).MinBy(t => Math.Abs(t.Bounds.Center.X - middle));
        }

        private CardRowsFit In(double width)
        {
            int count = Math.Max(1, Children.Count);
            return fit.Across > 0 ? fit : new CardRowsFit(count, Math.Max(0, (width - ((count - 1) * Gap)) / count));
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            CardRowsFit laid = In(availableSize.Width);
            double height = -Gap;
            foreach (Control[] row in Children.Chunk(laid.Across))
            {
                double tallest = 0;
                foreach (Control tile in row)
                {
                    tile.Measure(new Size(laid.Width, double.PositiveInfinity));
                    tallest = Math.Max(tallest, tile.DesiredSize.Height);
                }
                height += Gap + tallest;
            }
            return new Size(laid.RowWidth(Gap), Math.Max(0, height));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            CardRowsFit laid = In(finalSize.Width);
            double y = 0;
            foreach (Control[] row in Children.Chunk(laid.Across))
            {
                double tallest = row.Max(t => t.DesiredSize.Height);
                double x = (finalSize.Width - new CardRowsFit(row.Length, laid.Width).RowWidth(Gap)) / 2;
                foreach (Control tile in row)
                {
                    tile.Arrange(new Rect(x, y, laid.Width, tallest));
                    x += laid.Width + Gap;
                }
                y += tallest + Gap;
            }
            return finalSize;
        }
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

    /// <summary>Left and Right move between the tiles, Up and Down between their rows, Down from the last row to the small
    /// choice under them, then to the foot's button, and Up back; Escape ends the page keeping what is in force. Enter and
    /// Space are the focused button's own.</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        byKeys = true;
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
            case Key.Up when focused == onward && Small is { } above:
                above.Focus(NavigationMethod.Directional);
                break;
            case Key.Left or Key.Right or Key.Up when at < 0:
                (shown.FirstOrDefault(t => t.Classes.Contains(StyleClasses.Chosen)) ?? shown[0]).Focus(NavigationMethod.Directional);
                break;
            case Key.Up or Key.Down when at >= 0 && tiles.Beside(shown[at], e.Key == Key.Down ? 1 : -1) is { } beside:
                beside.Focus(NavigationMethod.Directional);
                break;
            case Key.Down when at >= 0 && Small is { } small:
                small.Focus(NavigationMethod.Directional);
                break;
            case Key.Down when at >= 0 || focused == Small:
                onward.Focus(NavigationMethod.Directional);
                break;
            case Key.Down when focused != onward:
                shown[0].Focus(NavigationMethod.Directional);
                break;
            default:
                return;
        }
        e.Handled = true;
    }
}
