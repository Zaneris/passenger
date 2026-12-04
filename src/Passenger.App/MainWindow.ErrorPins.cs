using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Passenger.App.Editors;
using Passenger.App.Godot;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The errors the last Godot game run raised, pinned to their lines (<see cref="GodotErrorPins"/>): each open file's
/// gutter badges and line-end words, the pins following the text as it is edited, and a badge's press opening its
/// occurrences in a card under its line (<see cref="GodotPinCard"/>), gone at Escape, as its pin goes, or as another file
/// is shown.</summary>
public partial class MainWindow
{
    /// <summary>The pin card open, while one is.</summary>
    public GodotPinCard? PinCard { get; private set; }

    /// <summary>The layer the pin card was placed in, its editor's window's.</summary>
    private Canvas? pinLayer;

    /// <summary>A session's pins in the open files, while it is the window's: each game it launches starts them anew.</summary>
    private void BindErrorPins(ProjectSession next)
    {
        next.GameStarted += (_, game) => WhileBound(next, () => next.ErrorPins.Follow(game, Editors.TextOf, path => Editors.Find(path) is { HoldsText: true } open ? open.Text : null));
        // The card of a pin that went (its line edited, a game started, cleared) goes with it.
        next.ErrorPins.Changed += (_, _) => WhileBound(next, () =>
        {
            if (PinCard is { } card && !next.ErrorPins.All.Contains(card.Pin))
            {
                ClosePins();
            }
        });
        if (BindLineMarks(next, static of => of.ErrorPins, static (document, of) => document.ErrorPins = PinsOf(of, document.Path)))
        {
            WirePinPresses();
        }
    }

    /// <summary>A badge's press in any of the window's gutters opens its pin: wired once, in a method of its own, so the
    /// handlers it leaves hold no session.</summary>
    private void WirePinPresses() =>
        Editors.ForEachGutter(gutter => gutter.Pins.Pressed = click => Editors.Active is { } active && ShowPins(gutter.Editor, active, click));

    private static IReadOnlyList<ErrorPin> PinsOf(ProjectSession of, string path) =>
        [.. of.ErrorPins.In(path).Select(p => new ErrorPin(p.Line, p.Count, p.Last.Said, p.Warnings, p))];

    /// <summary>A line's pin opened in a card under its line, placed as every card is: its occurrences, their stacks, and
    /// Clear; its list of times given the keys.</summary>
    private bool ShowPins(CodeEditor editor, OpenDocument document, GutterClick click)
    {
        if (document.ErrorPins.FirstOrDefault(p => p.Line == click.Line) is not { Data: GodotPin pin })
        {
            return false;
        }
        ClosePins();
        string? game = GodotOfFile(pin.Path) ?? session.Game?.Folder;
        GodotPinCard card = new(pin, file => game is null ? null : GodotError.OwnFile(game, file, f => Passenger.Workspace.GodotResPaths.ScriptFileOf(game, f) ?? f));
        card.Done += (_, _) => ClosePins();
        card.Cleared += (_, all) =>
        {
            ClosePins();
            if (all)
            {
                session.ErrorPins.Clear();
            }
            else
            {
                session.ErrorPins.Remove(pin);
            }
        };
        card.FrameChosen += (_, frame) =>
        {
            ClosePins();
            IdeErrors.Observe(GoToFrameAsync(frame.Path, frame.Line));
        };
        PinCard = card;
        pinLayer = Editors.AssistLayer;
        pinLayer.Children.Add(card);
        int start = editor.Document.Snapshot.GetLineStart(click.Line);
        assist.RoomUnder(card, start);
        assist.PlaceAtLine(card, new Point(click.Position.X, editor.PointOf(start).Y), () => ClosePins());
        // Once laid out, as a click on its first time would.
        UiThread.Post(() =>
        {
            if (PinCard == card)
            {
                ListKeys.Hold(card.Times, chooseFirst: true);
            }
        }, DispatcherPriority.Loaded);
        return true;
    }

    /// <summary>Goes to the line of a frame the game named, its file asked of the disk off the window's thread and only where
    /// its path may be (<see cref="FoundPaths"/>); a frame of no file here goes nowhere.</summary>
    private async Task GoToFrameAsync(string named, int line)
    {
        if (await FoundPaths.FileAsync(named) is { } path)
        {
            UiThread.Check();
            NavigateTo(path, new TextPosition(Math.Max(0, line - 1), 0));
        }
    }

    /// <summary>Takes the pin card away, the keys it had going back to the editor; whether there was one.</summary>
    private bool ClosePins()
    {
        if (PinCard is not { } card)
        {
            return false;
        }
        bool hadKeys = card.IsKeyboardFocusWithin;
        pinLayer?.Children.Remove(card);
        PinCard = null;
        pinLayer = null;
        if (hadKeys)
        {
            Editors.CodeEditor.Focus();
        }
        return true;
    }
}
