using Avalonia;
using Passenger.Core;

namespace Passenger.App.Editors;

/// <summary>The sizes rendered Markdown's words take (What's New, a Markdown file's preview), each a resource Shell.axaml's
/// Markdown styles take: its own type's steps as Shell.axaml writes them, scaled in the application's resources so its
/// words stand at the size in force (<see cref="Settings.AppSettings.MarkdownSize"/>) and its headings and code keep their
/// proportions to them.</summary>
public static class MarkdownSizes
{
    /// <summary>A paragraph's words, a list's and a table's, and a heading of the third or fourth level.</summary>
    [IdentifierHome]
    public const string WordsKey = "Passenger.Markdown.Words";

    /// <summary>The height of a line of the words.</summary>
    [IdentifierHome]
    public const string LineKey = "Passenger.Markdown.Line";

    [IdentifierHome]
    public const string Heading1Key = "Passenger.Markdown.Heading1";

    [IdentifierHome]
    public const string Heading2Key = "Passenger.Markdown.Heading2";

    /// <summary>A heading of the fifth or sixth level.</summary>
    [IdentifierHome]
    public const string MinorHeadingKey = "Passenger.Markdown.MinorHeading";

    /// <summary>A fenced block of code.</summary>
    [IdentifierHome]
    public const string CodeKey = "Passenger.Markdown.Code";

    private static readonly string[] Steps = [WordsKey, LineKey, Heading1Key, Heading2Key, MinorHeadingKey, CodeKey];

    /// <summary>Puts rendered Markdown's words at a size in points, its other steps in proportion, in every window.</summary>
    public static void UseSize(Application app, double size)
    {
        if (Written(app, WordsKey) is not { } words)
        {
            return;
        }
        foreach (string key in Steps)
        {
            if (Written(app, key) is { } step)
            {
                app.Resources[key] = step * size / words;
            }
        }
    }

    /// <summary>A step as Shell.axaml writes it, beneath the application's own resources that scale it.</summary>
    private static double? Written(Application app, string key) => app.Styles.TryGetResource(key, null, out object? step) && step is double size ? size : null;
}
