namespace Passenger.Win32;

/// <summary>A row of the menu a program gives an icon in the notification area, for a desktop whose panel shows it itself: its number there,
/// its text with a &amp; before its letter as Windows has it, and what it holds.</summary>
public sealed record IconMenuRow(int Id, string Text)
{
    public bool IsEnabled { get; init; } = true;

    /// <summary>Whether it is checked; null for one that can't be.</summary>
    public bool? IsChecked { get; init; }

    public bool IsLine { get; init; }

    public IReadOnlyList<IconMenuRow> Rows { get; init; } = [];
}
