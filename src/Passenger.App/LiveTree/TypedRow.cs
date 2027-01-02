using Avalonia.Controls;
using Avalonia.Input;
using Passenger.Core;

namespace Passenger.App.LiveTree;

/// <summary>The one value typed in its row of a property list, whichever window's: its row opened to a field, what is typed
/// written by Enter or as the row is left, to what it was typed for whichever is chosen by then, and taken back by Escape;
/// each written in turn. <typeparamref name="TFor"/> is what the list's rows are of (a form's component, a XAML element).</summary>
/// <param name="list">The list, which takes the keys back from the field.</param>
/// <param name="nameOf">The name a row is known by.</param>
/// <param name="whose">What the rows are of now; null for nothing.</param>
/// <param name="refresh">Has every row show its value again, the one typed its field.</param>
/// <param name="write">Writes what was typed, entered or left; false where it couldn't be yet, and may be.</param>
public sealed class TypedRow<TRow, TFor>(ListBox list, Func<TRow, string> nameOf, Func<TFor?> whose, Action refresh, Func<TFor, TRow, string, bool, Task<bool>> write)
    where TRow : class
    where TFor : class
{
    /// <summary>What <see cref="Name"/> is typed for and in, what the field held as it opened and what it holds now; none while nothing is typed.</summary>
    private (TFor For, TRow Row, Control Field, string? Was, Func<string?> Now)? held;

    /// <summary>What was typed and is yet to be written, in turn, and the writing of it, false where some may be written yet.</summary>
    private readonly Queue<(TFor For, TRow Row, string Text, bool Entered)> ahead = [];
    private Task<bool> writing = Task.FromResult(true);

    /// <summary>What was typed elsewhere for the row being opened, which its field begins with; null once it has.</summary>
    private string? begun;

    /// <summary>What the rows were of as the row was opened, whose field may not have taken the keys yet.</summary>
    private TFor? opened;

    /// <summary>Gives the keys back where the typing began; null for the list.</summary>
    private Action? back;

    /// <summary>The name of the row whose value is typed; null while none is.</summary>
    public string? Name { get; private set; }

    /// <summary>What the row open is of; null while none is.</summary>
    public TFor? For => Name is null ? null : held?.For ?? opened;

    /// <summary>Whether a row left with nothing typed in it is written so; every one is unless said.</summary>
    public Func<TRow, bool> TakesNothing { get; init; } = _ => true;

    /// <summary>Told as what is typed is let go of by Escape; nothing by default.</summary>
    public Action? LetGo { get; init; }

    /// <summary>Opens a row's value to be typed, the one typed before it left; where <paramref name="typed"/> was typed elsewhere,
    /// it begins with that, and the keys go <paramref name="back"/> there once it is entered or let go of.</summary>
    public void Open(TRow row, string? typed = null, Action? back = null)
    {
        if (Name != nameOf(row))
        {
            Leave();
        }
        (Name, begun, this.back, opened) = (nameOf(row), typed, back, whose());
        refresh();
    }

    /// <summary>More typed elsewhere for the row it began: where its field has yet to take the keys, what that begins with, else at
    /// its end. False where none was begun so.</summary>
    public bool More(string text)
    {
        if (Name is null || back is null)
        {
            return false;
        }
        if (held is { Field: TextBox box })
        {
            box.Text += text;
            box.CaretIndex = box.Text.Length;
        }
        else
        {
            begun += text;
        }
        return true;
    }

    /// <summary>What a row is given is typed in the field that took the keys: a container the list keeps for later may hold a row
    /// of the same name still, whose field opens too and is none a person types in.</summary>
    public void Hold(TRow row, Control field, string? was, Func<string?> now)
    {
        if (Name == nameOf(row) && whose() is { } what)
        {
            held = (what, row, field, was, now);
        }
    }

    /// <summary>What is typed in a row written, as Enter asks.</summary>
    public void Enter()
    {
        if (held is not var (what, row, _, _, now))
        {
            return;
        }
        string text = now() ?? string.Empty;
        Stop();
        Write(what, row, text, entered: true);
    }

    /// <summary>What is typed and not entered written as its row is left, to what it was typed for whichever is chosen by now:
    /// typed words are never lost by a press elsewhere, and one step of Undo takes them back.</summary>
    public void Leave()
    {
        if (held is not var (what, row, _, was, now))
        {
            return;
        }
        string? text = now();
        bool keys = list.IsKeyboardFocusWithin;
        Stop();
        if (keys)
        {
            ListKeys.Hold(list);
        }
        if (text is not null && text != was && (text.Trim().Length > 0 || TakesNothing(row)))
        {
            Write(what, row, text, entered: false);
        }
    }

    /// <summary>A field's row left where neither it nor what it opened (its list, its menu) has the keys, told once the press that
    /// took them has done what it does.</summary>
    public void LeaveOnceLeft(Control field) => UiThread.Post(() =>
    {
        bool open = field is ComboBox { IsDropDownOpen: true } or TextBox { ContextFlyout.IsOpen: true };
        bool kept = field.DataContext is TRow row && nameOf(row) == Name && (open || field.IsKeyboardFocusWithin);
        if (held?.Field == field && !kept)
        {
            Leave();
        }
    });

    /// <summary>Nothing is typed any more, what was let go of.</summary>
    public void Stop()
    {
        (Name, held) = (null, null);
        refresh();
    }

    /// <summary>The rows are of something else from now on: what is typed is written to what it was typed for, and no row is open.</summary>
    public void Lose()
    {
        Leave();
        Name = null;
    }

    /// <summary>What is typed in a row written now, as by a press elsewhere: false where some of it may be written yet, each
    /// reason said; null where nothing waits to be written.</summary>
    public Task<bool>? Take()
    {
        Leave();
        return writing.IsCompleted ? null : writing;
    }

    /// <summary>Has a row's box (<see cref="PropertyRow.Box"/>) take what is typed: Enter writes it, Escape lets it go, a press
    /// elsewhere leaves it.</summary>
    public void InBox(PropertyRow grid)
    {
        TextBox box = grid.Box;
        box.KeyDown += (_, e) =>
        {
            if (grid.DataContext is not TRow || e.Key is not (Key.Enter or Key.Escape))
            {
                return;
            }
            e.Handled = true;
            if (e.Key == Key.Enter)
            {
                Enter();
            }
            else
            {
                LetGo?.Invoke();
                Stop();
            }
            if (back is { } began)
            {
                began();
            }
            else
            {
                ListKeys.Hold(list);
            }
        };
        box.LostFocus += (_, _) => LeaveOnceLeft(box);
    }

    /// <summary>A row's box shown over its value while that is <paramref name="typed"/>, holding its text, chosen whole, as it
    /// opens; hidden else.</summary>
    public void ShowBox(PropertyRow grid, TRow row, string text, bool typed)
    {
        TextBox box = grid.Box;
        if (typed && !box.IsVisible)
        {
            box.Text = text;
            string? was = box.Text;
            UiThread.Post(() =>
            {
                if (box.Focus())
                {
                    if (begun is { } start)
                    {
                        box.Text = start;
                        box.CaretIndex = start.Length;
                        begun = null;
                    }
                    else
                    {
                        box.SelectAll();
                    }
                    Hold(row, box, was, () => box.Text);
                }
            });
        }
        box.IsVisible = typed;
    }

    private void Write(TFor what, TRow row, string text, bool entered)
    {
        ahead.Enqueue((what, row, text, entered));
        if (writing.IsCompleted)
        {
            writing = WriteAsync();
            IdeErrors.Observe(writing);
        }
    }

    private async Task<bool> WriteAsync()
    {
        bool all = true;
        while (ahead.TryDequeue(out (TFor For, TRow Row, string Text, bool Entered) next))
        {
            all &= await write(next.For, next.Row, next.Text, next.Entered);
        }
        return all;
    }
}
