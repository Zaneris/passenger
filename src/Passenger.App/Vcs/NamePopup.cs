using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Vcs;

/// <summary>Asks for a name: Enter tries it, and when that fails the reason shows under the box and the name stays to
/// correct; Escape gives up, wherever the keys are in it. With kinds to choose from (New Class/Interface), they are listed
/// under the box, the first chosen, and Up and Down choose another while the name is typed. With an option (a file's
/// Rename type), it is a check box under the box (<see cref="PopupFrame.Option"/>), clicked while the keys stay with the
/// name, or reached by Tab and turned by Space. A name that takes a while to try (a program making it) says what is being
/// done under the box meanwhile.</summary>
public sealed class NamePopup : UserControl, IAnswers<bool>
{
    private readonly TextBox name;
    private readonly TextBlock problem;
    private readonly ListBox? kinds;
    private readonly CheckBox? option;
    private readonly IReadOnlyList<string> kindNames;
    private readonly Func<string, Task<Words?>> attempt;
    private readonly Func<string, Words>? working;
    private bool trying;

    /// <summary>What an empty name comes to, said in the box, which is then tried as typed; none where a name is needed.</summary>
    public Words? Blank
    {
        get => ShownWords.Of(name, TextBox.PlaceholderTextProperty);
        init => name[ShownWords.PlaceholderTextProperty] = value;
    }

    /// <param name="attempt">Tries the name: null when it worked, else why not.</param>
    /// <param name="kinds">What can be made, by name, words and icon, the first chosen; none to ask for the name alone.</param>
    /// <param name="option">A check box's words and whether it starts checked; none for no option.</param>
    /// <param name="selected">How much of the initial name starts selected, from its start; all of it when null.</param>
    /// <param name="working">What is being done with a name while it is tried, in words; none to say nothing.</param>
    public NamePopup(Words title, string initial, Func<string, Task<Words?>> attempt, IReadOnlyList<(string Name, Words Shown, Control Icon)>? kinds = null,
        (Words Text, bool On)? option = null, int? selected = null, Func<string, Words>? working = null)
    {
        this.attempt = attempt;
        this.working = working;
        Width = PopupFrame.Narrow;
        name = new TextBox { Text = initial };
        problem = new WrappingWords { Classes = { StyleClasses.Muted, StyleClasses.Caption }, IsVisible = false };
        Title = title;
        StackPanel body = new() { Spacing = Gaps.Normal, Children = { new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = title }, name } };
        if (option is { } asked)
        {
            this.option = PopupFrame.Option(asked.Text, asked.On);
            this.option.IsCheckedChanged += (_, _) => OptionChanged?.Invoke(this, this.option.IsChecked == true);
            body.Children.Add(this.option);
        }
        body.Children.Add(problem);
        kindNames = [.. (kinds ?? []).Select(k => k.Name)];
        if (kinds is { Count: > 0 })
        {
            this.kinds = new ListBox
            {
                Classes = { StyleClasses.Tree },
                Focusable = false,
                ItemsSource = kinds.Select(k => new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = Gaps.Normal,
                    Height = ListRow.Height,
                    Margin = ListRow.Inset,
                    Children = { k.Icon, new TextBlock { [ShownWords.TextProperty] = k.Shown, VerticalAlignment = VerticalAlignment.Center } },
                }).ToList(),
                SelectedIndex = 0,
            };
            // A kind clicked is chosen, and the keys stay with the name.
            this.kinds.SelectionChanged += (_, _) => name.Focus();
            body.Children.Add(this.kinds);
        }
        Content = new Border
        {
            Classes = { StyleClasses.Popup },
            Padding = PopupFrame.Inset,
            Child = body,
        };
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Dispatcher.UIThread.Post(() =>
        {
            name.Focus();
            name.SelectAll();
            if (selected is { } length)
            {
                name.SelectionEnd = Math.Min(length, name.Text?.Length ?? 0);
            }
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Raised once the name worked (true) or was given up (false).</summary>
    public event EventHandler<bool>? Done;

    public string Text
    {
        get => name.Text ?? string.Empty;
        set => name.Text = value;
    }

    /// <summary>Why the last name tried did not work, or null.</summary>
    public string? Problem => problem.IsVisible && !trying ? problem.Text : null;

    /// <summary>What it is called over its field: what is named, and where that goes.</summary>
    public Words Title { get; }

    /// <summary>The kind chosen, or null when there are none to choose from.</summary>
    public string? Kind => kinds is { SelectedIndex: >= 0 and var at } ? kindNames[at] : null;

    /// <summary>What can be made, by name, in the order listed; none where the name is asked alone.</summary>
    public IReadOnlyList<string> Kinds => kindNames;

    /// <summary>The option's check box, or null when there is none.</summary>
    public CheckBox? Option => option;

    /// <summary>The option checked or cleared.</summary>
    public event EventHandler<bool>? OptionChanged;

    /// <summary>Tries the name typed, as Enter does; Enter again while it is being tried (a stash running) does nothing.</summary>
    public async Task SubmitAsync()
    {
        if (trying)
        {
            return;
        }
        string typed = Text.Trim();
        trying = true;
        Words? failed;
        try
        {
            Task<Words?> tried = typed.Length == 0 && Blank is null ? Task.FromResult<Words?>(VcsWords.NameNeeded) : attempt(typed);
            if (!tried.IsCompleted && working is not null)
            {
                problem[ShownWords.TextProperty] = working(typed);
                problem.IsVisible = true;
            }
            failed = await tried;
        }
        finally
        {
            trying = false;
        }
        if (failed is null)
        {
            problem.IsVisible = false;
            Done?.Invoke(this, true);
            return;
        }
        problem[ShownWords.TextProperty] = failed;
        problem.IsVisible = true;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Done?.Invoke(this, false);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            IdeErrors.Observe(SubmitAsync());
            e.Handled = true;
        }
        else if (kinds is not null && ListKeys.Move(kinds, e))
        {
            e.Handled = true;
        }
    }
}
