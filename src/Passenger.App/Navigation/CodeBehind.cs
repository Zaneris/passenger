using Passenger.Languages;

namespace Passenger.App.Navigation;

/// <summary>A XAML, Razor or Web Forms file and its code-behind beside it, named after it (MainWindow.axaml.cs, Counter.razor.cs,
/// Orders.aspx.cs, Orders.aspx.vb): Go to Related File goes from either to the other.</summary>
public static class CodeBehind
{
    /// <summary>C#'s and, for a Web Forms page alone, Visual Basic's.</summary>
    private static readonly string[] Extensions = [".cs", ".vb"];

    /// <summary>The other file of the pair a file is in, while it is on disk; null for a file in none.</summary>
    public static string? PartnerOf(string path)
    {
        if (Extensions.FirstOrDefault(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase)) is { } code)
        {
            string markup = path[..^code.Length];
            return IsMarkup(markup, code) && File.Exists(markup) ? markup : null;
        }
        return Extensions.Where(e => IsMarkup(path, e)).Select(e => path + e).FirstOrDefault(File.Exists);
    }

    private static bool IsMarkup(string path, string code) => Language.ForPath(path) is var language
        && (language == Language.WebForms || code == Extensions[0] && (language == Language.Xaml || language == Language.Razor));
}
