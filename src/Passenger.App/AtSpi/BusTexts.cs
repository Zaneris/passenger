using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Passenger.Editor;
using Passenger.Terminal;
using Passenger.Text;

namespace Passenger.App.AtSpi;

/// <summary>Which text Orca reads of Passenger's own fields: of the editor, the terminal and whatever else draws its own, the one VoiceOver and Narrator read
/// (<see cref="AccessibleText"/>); of a text box, its words.</summary>
public static class BusTexts
{
    /// <summary>Each field's, the same for as long as the field is there.</summary>
    private static readonly ConditionalWeakTable<AutomationPeer, IBusText> Known = [];

    public static IBusText? Of(AutomationPeer peer) => peer is AccessibleTextPeer or ControlAutomationPeer { Owner: TextBox } ? Known.GetValue(peer, Made) : null;

    private static IBusText Made(AutomationPeer peer) => peer is AccessibleTextPeer drawn ? new Drawn(drawn.Owner, drawn.Text) : new Typed((TextBox)((ControlAutomationPeer)peer).Owner);

    /// <summary>A place of a control's in its window.</summary>
    private static Rect InWindow(Control control, Rect place) =>
        TopLevel.GetTopLevel(control) is { } window && control.TranslatePoint(place.TopLeft, window) is { } corner ? new Rect(corner, place.Size) : default;

    /// <summary>A text its control draws itself.</summary>
    private sealed class Drawn : IBusText
    {
        private readonly Control control;
        private readonly AccessibleText text;

        public Drawn(Control control, AccessibleText text)
        {
            (this.control, this.text) = (control, text);
            text.Changed += (_, change) => Changed?.Invoke(new BusChange(change.Start, change.Removed, text.ReadRemoved(change, BusText.MostTold) ?? string.Empty, change.Inserted));
            text.CaretMoved += (_, _) => CaretMoved?.Invoke();
        }

        public BusKind Kind => control is TerminalView ? BusKind.Terminal : BusKind.Text;

        public event Action<BusChange>? Changed;

        public event Action? CaretMoved;

        public int Length => text.Length;

        public int Caret => text.Caret;

        /// <summary>Of several, the one the caret is at an end of.</summary>
        public (int Start, int End) Chosen => text.Selected.FirstOrDefault(range => range.Length > 0 && (range.Start == text.Caret || range.End == text.Caret)) is { Length: > 0 } chosen ? (chosen.Start, chosen.End) : (text.Caret, text.Caret);

        public string Read(int start, int end) => text.Read(start, end - start);

        public (int Start, int End) UnitAt(int place, BusUnit unit)
        {
            if (unit == BusUnit.Line)
            {
                LineSpan line = text.Line(text.LineOf(place));
                return (line.Start, line.EndIncludingBreak);
            }
            TextRange found = unit == BusUnit.Character ? text.CharacterAt(place) : text.WordAt(place);
            return (found.Start, found.End);
        }

        public Rect BoundsOf(int start, int end)
        {
            IReadOnlyList<Rect> rows = text.BoundsOf(TextRange.FromBounds(start, end));
            return rows.Count == 0 ? default : InWindow(control, rows.Aggregate((all, row) => all.Union(row)));
        }

        public int PlaceAt(Point inWindow) => TopLevel.GetTopLevel(control) is { } window && window.TranslatePoint(inWindow, control) is { } at ? text.OffsetAt(at) : 0;

        public void Choose(int start, int end) => text.Select(TextRange.FromBounds(start, end));
    }

    /// <summary>An ordinary text box's words; of a password's their number alone is known, as its marks stand for them.</summary>
    private sealed class Typed : IBusText
    {
        private readonly TextBox box;

        public Typed(TextBox box)
        {
            this.box = box;
            TypedText.HearEvery(box, (before, now) => TellChange(Shown(before), Shown(now)));
            box.PropertyChanged += (_, changed) =>
            {
                if (changed.Property == TextBox.CaretIndexProperty || changed.Property == TextBox.SelectionStartProperty || changed.Property == TextBox.SelectionEndProperty)
                {
                    CaretMoved?.Invoke();
                }
            };
        }

        public event Action<BusChange>? Changed;

        public event Action? CaretMoved;

        private string Words => Shown(box.Text);

        private string Shown(string? words) => words is null ? string.Empty : box.PasswordChar != default && !box.RevealPassword ? new string(box.PasswordChar, words.Length) : words;

        private void TellChange(string before, string now)
        {
            if (BusChange.Between(before, now) is { } change)
            {
                Changed?.Invoke(change);
            }
        }

        public int Length => Words.Length;

        public int Caret => Math.Clamp(box.CaretIndex, 0, Length);

        public (int Start, int End) Chosen => (Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, Length), Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), 0, Length));

        public string Read(int start, int end) => Words[start..end];

        public (int Start, int End) UnitAt(int place, BusUnit unit) => BusText.UnitIn(Words, place, unit);

        /// <summary>The box itself: where in it a letter stands, Avalonia keeps to itself.</summary>
        public Rect BoundsOf(int start, int end) => InWindow(box, new Rect(box.Bounds.Size));

        public int PlaceAt(Point inWindow) => Caret;

        public void Choose(int start, int end)
        {
            if (start == end)
            {
                box.CaretIndex = end;
                return;
            }
            (box.SelectionStart, box.SelectionEnd) = (start, end);
        }
    }
}
