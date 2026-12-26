using Avalonia;
using Avalonia.FreeDesktop.AtSpi;
using Avalonia.FreeDesktop.AtSpi.DBusXml;
using Passenger.Text;

namespace Passenger.App.AtSpi;

/// <summary>The text of a field as Orca reads it on Linux's accessibility bus: its places counted from 0 in UTF-16 units, read by the piece, so a long file's costs what is asked of
/// it. The window's thread's alone.</summary>
public interface IBusText
{
    /// <summary>What it is to Orca where Avalonia's word for it is another.</summary>
    BusKind Kind => BusKind.Field;

    int Length { get; }

    int Caret { get; }

    /// <summary>What is chosen; empty at the caret where nothing is.</summary>
    (int Start, int End) Chosen { get; }

    string Read(int start, int end);

    /// <summary>The character, word or line that holds a place, a line with its break: what is asked for after one is the next.</summary>
    (int Start, int End) UnitAt(int place, BusUnit unit);

    /// <summary>Where a piece of it is drawn, in the window; nothing where it isn't in view.</summary>
    Rect BoundsOf(int start, int end);

    int PlaceAt(Point inWindow);

    void Choose(int start, int end);

    /// <summary>Raised for each piece that changed: where, how much went, the first of it, how much came.</summary>
    event Action<BusChange>? Changed;

    /// <summary>Raised as the caret goes elsewhere or what is chosen changes.</summary>
    event Action? CaretMoved;
}

/// <summary>What has a text, as Orca goes about in it: what Avalonia calls a document it reads as a page of the web, and one that is only read takes a person's letters for
/// commands of its own there, so that nothing typed reached the terminal.</summary>
public enum BusKind
{
    /// <summary>As Avalonia says.</summary>
    Field,
    Text,
    Terminal,
}

public enum BusUnit
{
    Character,
    Word,
    Line,
}

/// <param name="Gone">What went, as far as it is told.</param>
public readonly record struct BusChange(int Start, int Removed, string Gone, int Inserted)
{
    /// <summary>What makes one text of another, as one piece; null where they are the same.</summary>
    public static BusChange? Between(string before, string now)
    {
        int start = before.AsSpan().CommonPrefixLength(now), end = 0;
        while (end < Math.Min(before.Length, now.Length) - start && before[^(end + 1)] == now[^(end + 1)])
        {
            end++;
        }
        (int removed, int inserted) = (before.Length - start - end, now.Length - start - end);
        return removed + inserted == 0 ? null : new BusChange(start, removed, before.Substring(start, Math.Min(removed, BusText.MostTold)), inserted);
    }
}

/// <summary>Answers org.a11y.atspi.Text for one field in the place of Avalonia's, which says that the caret is at 0 always, and tells of the caret, of what is typed and of what is
/// chosen as it happens, which Avalonia doesn't.</summary>
public sealed class BusText : IOrgA11yAtspiText
{
    /// <summary>The most of a change that is told, and of a text read at once: Orca echoes a word or a line, and asks for more by the piece.</summary>
    public const int MostTold = 4096, MostRead = 1 << 16;

    private readonly IBusText text;
    private readonly Action<string, string, int, int, string?> tell;
    private (int Caret, (int Start, int End) Chosen) told;

    /// <param name="tell">Sends a signal of the bus's object events for the field: its name, its detail, two numbers and the words it is about.</param>
    public BusText(IBusText text, Action<string, string, int, int, string?> tell)
    {
        (this.text, this.tell) = (text, tell);
        told = (text.Caret, text.Chosen);
        text.Changed += TellChange;
        text.CaretMoved += TellCaret;
    }

    /// <summary>The piece of a short text that holds a place.</summary>
    public static (int Start, int End) UnitIn(string words, int place, BusUnit unit)
    {
        int start = place == 0 ? 0 : words.LastIndexOf('\n', place - 1) + 1, end = words.IndexOf('\n', place) is var found and >= 0 ? found : words.Length;
        if (unit == BusUnit.Line)
        {
            return (start, Math.Min(end + 1, words.Length));
        }
        if (place >= end)
        {
            return (place, Math.Min(place + 1, words.Length));
        }
        ReadOnlySpan<char> line = words.AsSpan(start, end - start);
        (int from, int to) = unit == BusUnit.Character ? ReadingUnits.CharacterAt(line, place - start) : ReadingUnits.WordAt(line, place - start);
        return (start + from, start + to);
    }

    /// <summary>The field is there no more: nothing of it is told from now on.</summary>
    public void End()
    {
        text.Changed -= TellChange;
        text.CaretMoved -= TellCaret;
    }

    private void TellChange(BusChange change)
    {
        string came = text.Read(change.Start, change.Start + Math.Min(change.Inserted, MostTold));
        if (change is { Removed: > 0 and <= MostTold, Inserted: > 0 and <= MostTold })
        {
            // A terminal writes its rows anew for a letter: what stayed is no change, or Orca reads all of the row again.
            if (BusChange.Between(change.Gone, came) is not { } within)
            {
                return;
            }
            (change, came) = (within with { Start = change.Start + within.Start }, came.Substring(within.Start, within.Inserted));
        }
        if (change.Removed > 0)
        {
            tell("TextChanged", "delete", change.Start, change.Removed, change.Gone);
        }
        if (change.Inserted > 0)
        {
            tell("TextChanged", "insert", change.Start, change.Inserted, came);
        }
    }

    private void TellCaret()
    {
        (int Caret, (int Start, int End) Chosen) now = (text.Caret, text.Chosen);
        (int Caret, (int Start, int End) Chosen) before = told;
        told = now;
        if (now.Caret != before.Caret)
        {
            tell("TextCaretMoved", string.Empty, now.Caret, 0, null);
        }
        if (now.Chosen != before.Chosen && (IsAny(now.Chosen) || IsAny(before.Chosen)))
        {
            tell("TextSelectionChanged", string.Empty, 0, 0, null);
        }
    }

    private static bool IsAny((int Start, int End) chosen) => chosen.End > chosen.Start;

    public uint Version => 1;

    public int CharacterCount => text.Length;

    public int CaretOffset => text.Caret;

    /// <summary>A piece by its ends, to the text's own end where the second is below 0.</summary>
    public ValueTask<string> GetTextAsync(int startOffset, int endOffset)
    {
        int start = Within(startOffset), end = endOffset < 0 ? text.Length : Within(endOffset);
        return ValueTask.FromResult(end <= start ? string.Empty : text.Read(start, Math.Min(end, start + MostRead)));
    }

    /// <summary>The unit that holds a place, by the bus's granularities: a sentence and a paragraph are a line here.</summary>
    public ValueTask<(string Text, int StartOffset, int EndOffset)> GetStringAtOffsetAsync(int offset, uint granularity) => At(offset, granularity switch { 0 => BusUnit.Character, 1 => BusUnit.Word, _ => BusUnit.Line });

    /// <summary>The bus's older way, by the bounds a unit begins or ends at.</summary>
    private static BusUnit ByBounds(uint type) => type switch { 0 => BusUnit.Character, 1 or 2 => BusUnit.Word, _ => BusUnit.Line };

    public ValueTask<(string Text, int StartOffset, int EndOffset)> GetTextAtOffsetAsync(int offset, uint type) => At(offset, ByBounds(type));

    public ValueTask<(string Text, int StartOffset, int EndOffset)> GetTextBeforeOffsetAsync(int offset, uint type)
    {
        (int start, _) = text.UnitAt(Within(offset), ByBounds(type));
        return start == 0 ? ValueTask.FromResult((string.Empty, 0, 0)) : At(start - 1, ByBounds(type));
    }

    public ValueTask<(string Text, int StartOffset, int EndOffset)> GetTextAfterOffsetAsync(int offset, uint type)
    {
        (_, int end) = text.UnitAt(Within(offset), ByBounds(type));
        return end >= text.Length ? ValueTask.FromResult((string.Empty, text.Length, text.Length)) : At(end, ByBounds(type));
    }

    private ValueTask<(string Text, int StartOffset, int EndOffset)> At(int offset, BusUnit unit)
    {
        (int start, int end) = text.UnitAt(Within(offset), unit);
        end = Math.Min(end, start + MostRead);
        return ValueTask.FromResult((text.Read(start, end), start, end));
    }

    private int Within(int offset) => Math.Clamp(offset, 0, text.Length);

    /// <summary>A character by its number, whole where it is written as two.</summary>
    public ValueTask<int> GetCharacterAtOffsetAsync(int offset)
    {
        string read = offset < 0 || offset >= text.Length ? string.Empty : text.Read(offset, Math.Min(offset + 2, text.Length));
        return ValueTask.FromResult(read.Length == 0 ? 0 : read.Length > 1 && char.IsSurrogatePair(read[0], read[1]) ? char.ConvertToUtf32(read[0], read[1]) : read[0]);
    }

    public ValueTask<bool> SetCaretOffsetAsync(int offset)
    {
        text.Choose(Within(offset), Within(offset));
        return ValueTask.FromResult(true);
    }

    public ValueTask<int> GetNSelectionsAsync() => ValueTask.FromResult(IsAny(text.Chosen) ? 1 : 0);

    public ValueTask<(int StartOffset, int EndOffset)> GetSelectionAsync(int selectionNum) => ValueTask.FromResult(selectionNum == 0 && IsAny(text.Chosen) ? text.Chosen : (0, 0));

    public ValueTask<bool> AddSelectionAsync(int startOffset, int endOffset) => SetSelectionAsync(0, startOffset, endOffset);

    public ValueTask<bool> SetSelectionAsync(int selectionNum, int startOffset, int endOffset)
    {
        if (selectionNum != 0)
        {
            return ValueTask.FromResult(false);
        }
        text.Choose(Within(startOffset), Within(endOffset));
        return ValueTask.FromResult(true);
    }

    public ValueTask<bool> RemoveSelectionAsync(int selectionNum)
    {
        bool had = selectionNum == 0 && IsAny(text.Chosen);
        if (had)
        {
            text.Choose(text.Caret, text.Caret);
        }
        return ValueTask.FromResult(had);
    }

    /// <summary>Turns a place in the window into the screen's, the window's or its holder's, as Orca asks (ATSPI_COORD_TYPE).</summary>
    public required Func<Rect, uint, Rect> Placed { get; init; }

    /// <summary>The other way round, from what Orca means to the window.</summary>
    public required Func<Point, uint, Point> InWindow { get; init; }

    public ValueTask<(int X, int Y, int Width, int Height)> GetCharacterExtentsAsync(int offset, uint coordType) => GetRangeExtentsAsync(offset, offset + 1, coordType);

    public ValueTask<(int X, int Y, int Width, int Height)> GetRangeExtentsAsync(int startOffset, int endOffset, uint coordType)
    {
        Rect place = Placed(text.BoundsOf(Within(startOffset), Within(endOffset)), coordType);
        return ValueTask.FromResult(((int)place.X, (int)place.Y, (int)place.Width, (int)place.Height));
    }

    public ValueTask<int> GetOffsetAtPointAsync(int x, int y, uint coordType) => ValueTask.FromResult(text.PlaceAt(InWindow(new Point(x, y), coordType)));

    /// <summary>One run of no attributes, the line's: the colours of code are nothing a reader says.</summary>
    public ValueTask<(AtSpiAttributeSet Attributes, int StartOffset, int EndOffset)> GetAttributeRunAsync(int offset, bool includeDefaults)
    {
        (int start, int end) = text.UnitAt(Within(offset), BusUnit.Line);
        return ValueTask.FromResult((new AtSpiAttributeSet(), start, end));
    }

    public ValueTask<(AtSpiAttributeSet Attributes, int StartOffset, int EndOffset)> GetAttributesAsync(int offset) => GetAttributeRunAsync(offset, includeDefaults: false);

    public ValueTask<string> GetAttributeValueAsync(int offset, string attributeName) => ValueTask.FromResult(string.Empty);

    public ValueTask<AtSpiAttributeSet> GetDefaultAttributesAsync() => ValueTask.FromResult(new AtSpiAttributeSet());

    public ValueTask<AtSpiAttributeSet> GetDefaultAttributeSetAsync() => ValueTask.FromResult(new AtSpiAttributeSet());

    public ValueTask<List<AtSpiTextRange>> GetBoundedRangesAsync(int x, int y, int width, int height, uint coordType, uint xClipType, uint yClipType) => ValueTask.FromResult(new List<AtSpiTextRange>());

    /// <summary>The field goes there itself as the caret does.</summary>
    public ValueTask<bool> ScrollSubstringToAsync(int startOffset, int endOffset, uint type) => ValueTask.FromResult(false);

    public ValueTask<bool> ScrollSubstringToPointAsync(int startOffset, int endOffset, uint coordType, int x, int y) => ValueTask.FromResult(false);
}
