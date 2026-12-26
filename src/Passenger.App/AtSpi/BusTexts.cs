using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Passenger.Editor;
using Passenger.Terminal;
using Passenger.Text;

namespace Passenger.App.AtSpi;

/// <summary>Which text Orca reads of Passenger's own fields: of the editor, the terminal and whatever else draws its own, the one VoiceOver and Narrator read
/// (<see cref="AccessibleText"/>).</summary>
public static class BusTexts
{
    /// <summary>Each field's, the same for as long as the field is there.</summary>
    private static readonly ConditionalWeakTable<AutomationPeer, IBusText> Known = [];

    public static IBusText? Of(AutomationPeer peer) => peer is AccessibleTextPeer drawn ? Known.GetValue(peer, _ => new Drawn(drawn.Owner, drawn.Text)) : null;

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
}
