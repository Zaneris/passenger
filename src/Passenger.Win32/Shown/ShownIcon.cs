using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Which of a program's icons in the notification area: the window that hears of it, and its number there.</summary>
internal readonly record struct IconKey(nint Window, uint Id);

/// <summary>An icon in the notification area: its picture, kept as it is, and what it says under the mouse.</summary>
internal sealed record ShownIcon(IconKey Key, SKBitmap? Picture, string Tip);

internal enum NoteKind
{
    Plain,
    Information,
    Warning,
    Error,
}

/// <summary>What an icon tells the person (a balloon tip), shown as one of the system's notifications.</summary>
internal sealed record ShownNote(IconKey From, string Title, string Text, NoteKind Kind);

/// <summary>What became of a notification, as Windows says it to the icon's window (NIN_BALLOON…).</summary>
internal enum NoteEvent : uint
{
    Shown = 0x402,
    Hidden = 0x403,
    TimedOut = 0x404,
    Clicked = 0x405,
}
