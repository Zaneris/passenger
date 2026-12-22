using Avalonia;
using Avalonia.Controls;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Every list's and tree's chosen row stays in sight as the list's room shrinks, once for all of them
/// (<see cref="HeldInSight"/>); a <see cref="Tables.CellGrid"/> and an editor hold their own rows by the same rule.</summary>
internal static class ChosenInSight
{
    public static void Install() => ScrollViewer.ViewportProperty.Changed.AddClassHandler<ScrollViewer>((view, e) =>
    {
        // As the list is laid out in its new room, the rows it showed in the old one still made and in their places.
        if (view is { TemplatedParent: ListBox { SelectedIndex: >= 0 } list, Presenter: { } rows } && e is { OldValue: Size was, NewValue: Size now } && now.Height > 0
            && now.Height < was.Height && list.ContainerFromIndex(list.SelectedIndex) is { } row && row.TranslatePoint(default, rows) is { } place)
        {
            double at = view.Offset.Y;
            if (HeldInSight.Sees(at, at + place.Y, row.Bounds.Height, was.Height))
            {
                view.Offset = view.Offset.WithY(HeldInSight.Follow(at, at + place.Y, row.Bounds.Height, now.Height));
            }
        }
    });
}
