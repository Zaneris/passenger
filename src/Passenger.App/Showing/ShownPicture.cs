using Passenger.Core;

namespace Passenger.App.Showing;

/// <summary>What a view is drawn as: dark or light (its own theme for none), at another size than its own, at so many pixels a
/// unit, and in a language by its culture's name.</summary>
public sealed record ShownAs(bool? Dark, ShownSize? Size, double Scale, string? Language)
{
    /// <summary>What is asked that a view can't be drawn as, by the names ui_show has for it.</summary>
    public string[] Beyond(bool themed, bool sized, bool spoken) =>
        [.. ((string?[])[Dark is not null && !themed ? "theme" : null, Size is not null && !sized ? "size" : null, Language is not null && !spoken ? "language" : null]).OfType<string>()];
}

/// <summary>A size to draw a page at, by the name it was asked by.</summary>
public sealed record ShownSize(string Name, double Width, double Height);

/// <summary>A view drawn for whoever reads it in place of looking at it, as its text stands: its frame, none where it has a
/// mistake that keeps it from being drawn, its parts with their places from <see cref="Origin"/>, and what its drawing said.</summary>
internal sealed record ShownPicture(string File)
{
    /// <summary>What it is called where no file is drawn, a connection's schema; masked.</summary>
    public string? Title { get; init; }

    /// <summary>What was drawn, whoever reads it letting it go; none where nothing was.</summary>
    public ShownPixels? Pixels { get; init; }

    /// <summary>Its size in units.</summary>
    public double Width { get; init; }

    public double Height { get; init; }

    /// <summary>Where in the frame the parts' places count from: a form's client area, as its code counts.</summary>
    public (double X, double Y) Origin { get; init; }

    public IReadOnlyList<ShownPart> Parts { get; init; } = [];

    /// <summary>The places that show a secret beside those of <see cref="Parts"/>, found as it was drawn: painted over.</summary>
    public IReadOnlyList<LookBox> Covered { get; init; } = [];

    /// <summary>What goes from one part to another, said: a diagram's lines, a schema's foreign keys.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];

    /// <summary>The part of it shown where no element is asked for, as a page too long to read whole opens at its top; all of
    /// it for none.</summary>
    public LookBox? Opens { get; init; }

    /// <summary>Whether its parts tell how they are drawn, so that nothing found cut off, covered or faint says there is none.</summary>
    public bool Checked { get; init; }

    /// <summary>The mistakes in it, each with its line where it has one: why it isn't drawn, or what is drawn without.</summary>
    public IReadOnlyList<string> Mistakes { get; init; } = [];

    /// <summary>What else to know of how it was drawn: a theme it doesn't take, another framework's build.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Whether its text has changes not saved.</summary>
    public bool Unsaved { get; init; }
}

/// <summary>A view drawn with nobody looking at it: a page's preview or a form's design of its own, apart from any the window
/// shows. A UI-thread object.</summary>
internal interface IShownView : IDisposable
{
    /// <summary>The view drawn as its text and its project's build stand now; a <see cref="RefusedException"/> where nothing
    /// draws it here.</summary>
    Task<ShownPicture> DrawAsync(CancellationToken cancel);
}
