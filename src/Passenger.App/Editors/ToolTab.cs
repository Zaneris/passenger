using Avalonia.Controls;
using Passenger.App.Docking;
using Passenger.App.Workspace;

namespace Passenger.App.Editors;

/// <summary>A tool window docked among the editors as a tab (<see cref="ToolMode.Editor"/>): its document holds no text
/// (<see cref="OpenDocument.Tool"/>), so it is never one of the open files, and the group showing it shows the window in
/// the editor's place under its header (<paramref name="framed"/>), which stands in one place at a time. Its tab closed for
/// good, <paramref name="closed"/> hears it.</summary>
public sealed class ToolTab
{
    private readonly Func<ToolWindow, Control> framed;
    private readonly Action<ToolTab> closed;

    public ToolTab(ToolWindow window, Func<ToolWindow, Control> framed, Action<ToolTab> closed)
    {
        Window = window;
        this.framed = framed;
        this.closed = closed;
        Document = OpenDocument.OfTool(this);
        window.PropertyChanged += OnWindowChanged;
    }

    public ToolWindow Window { get; }

    /// <summary>The tab's document, which every group showing the window has a tab of.</summary>
    public OpenDocument Document { get; }

    /// <summary>The window under its header for a group that shows the tab, its view taken from where it stood.</summary>
    public Control Make() => new ToolTabView(Window, framed(Window));

    /// <summary>The tab closed: the window is no longer shown.</summary>
    internal void LetGo()
    {
        Window.PropertyChanged -= OnWindowChanged;
        closed(this);
    }

    /// <summary>The window's title changed (a count with it), which its tab says.</summary>
    private void OnWindowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ToolWindow.Title))
        {
            Document.TitleChanged();
        }
    }
}

/// <summary>A tool window in an editor group's place, under its header as in its place, on the window's own ground, which
/// takes the keys as the window's action gives them.</summary>
internal sealed class ToolTabView : ContentControl
{
    public ToolTabView(ToolWindow window, Control framed)
    {
        Window = window;
        Content = framed;
        Classes.Add(StyleClasses.ToolTabView);
    }

    public ToolWindow Window { get; }

    /// <summary>Styled as a ContentControl of its own class (Shell.axaml's toolTabView), its ground the theme's.</summary>
    protected override Type StyleKeyOverride => typeof(ContentControl);
}
