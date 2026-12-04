using System.Globalization;
using System.Text.RegularExpressions;
using Passenger.App.CSharp;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Inspector;
using Passenger.Text;

namespace Passenger.App.LiveTree;

/// <summary>A failed binding as Problems' Bindings lists it: what the app said of it, and the problem it goes to (the
/// misspelt member in its XAML when that is where the app's build said, else its control's element).</summary>
public sealed record BindingProblem(BindingFailure Failure, Problem Problem)
{
    /// <summary>What it binds and how often it failed, beside its message: "TextBlock#Caption.Text · Nmae · MainWindow.axaml:9:20 · ×3".</summary>
    public string Detail => string.Join(" · ", new[] { $"{Failure.Control}.{Failure.Property}", Failure.Path, Problem.Path is null ? null : Problem.Where, $"×{Numbers.Said(Failure.Count)}" }
        .Where(part => !string.IsNullOrEmpty(part)));
}

/// <summary>An Avalonia or WPF app's failed bindings, as the Run and Debug consoles and Problems show them: a console's line names
/// the control's XAML element first, as a compiler's message names its place, so the console links it; a path that names a
/// member its source's type does not have is offered the type's nearest members as fixes, at the member in the XAML.</summary>
public static partial class BindingErrors
{
    /// <summary>A failure as a console says it, its problem's place first (relative to the open folder when inside it), and
    /// how many times it has failed when it comes again: "MainWindow.axaml(10,26): binding error: TextBlock#Caption.Text to
    /// Nmae: Could not find ... Did you mean Name? (×3)".</summary>
    public static Words Line(BindingProblem problem, string? folder)
    {
        (BindingFailure failure, Problem at) = (problem.Failure, problem.Problem);
        return LiveTreeWords.BindingErrorLine(Place(at, folder), $"{failure.Control}.{failure.Property}", failure.Path, Message(failure), failure.Count);
    }

    /// <summary>A problem's place as a console line begins with it, as a compiler's message does: "MainWindow.axaml(10,26): ",
    /// nothing where it has none.</summary>
    private static string Place(Problem at, string? folder) =>
        at.Path is { } file ? string.Create(CultureInfo.InvariantCulture, $"{PathNames.Shown(file, folder)}({at.Position.Line + 1},{at.Position.Column + 1}): ") : string.Empty;

    /// <summary>What an app could not tell of its failed bindings, as Problems' Bindings says it under them: the failures it
    /// counted past the bindings it lists, and the messages its inspector left out; nothing when it told all.</summary>
    public static IEnumerable<(Words Said, Words Why)> Untold(LiveApp app)
    {
        if (app.Untold.Bindings > 0)
        {
            yield return (LiveTreeWords.MoreBindingFailures(app.Untold.Bindings), LiveTreeWords.ListsFirstFailed(app.Name, app.Bindings.Count));
        }
        if (app.Untold.Messages > 0)
        {
            yield return (LiveTreeWords.MessagesLeftOut(app.Name, app.Untold.Messages), LiveTreeWords.TooManyWaited);
        }
    }

    /// <summary>A console's line as an app first counts failures past the bindings it lists, which it no longer writes there.</summary>
    public static Words UntoldLine(LiveApp app) => LiveTreeWords.BindingErrorsUntold(app.Bindings.Count,
        PlacePath.Of(ToolWindowTitles.Problems, ToolWindows.ProblemsModel.TitleOf(ToolWindows.ProblemsTab.Bindings)));

    /// <summary>The framework's message, and the nearest members when the path named one its source's type does not have.</summary>
    public static Words Message(BindingFailure failure) => failure.Nearest.Count == 0
        ? Words.Verbatim(failure.Message)
        : Debugging.DebuggingWords.DidYouMean(failure.Message.TrimEnd(), Plural.Either(Words.Names(failure.Nearest)));

    /// <summary>A failure the debugger stopped at (Avalonia Binding Errors), as the Debug console says it, its place first so
    /// the console links it: "MainWindow.axaml(10,26): paused on a binding error: TextBlock#Caption.Text to Nmae (DataContext
    /// MainViewModel): Could not find ... Did you mean Name?".</summary>
    public static Words StopLine(BindingProblem problem, string? folder) => LiveTreeWords.BindingStopLine(Place(problem.Problem, folder), Stopped(problem.Failure));

    /// <summary>What a failure the debugger stopped at binds, the part of its path that failed when not the whole, its
    /// control's DataContext and why: "TextBlock#Caption.Text to Person.Nmae at Nmae (DataContext MainViewModel): Could not
    /// find ... Did you mean Name?".</summary>
    public static Words Stopped(BindingFailure failure) => failure.ErrorPoint is { Length: > 0 } point && point != failure.Path
        ? Debugging.DebuggingWords.BindingStoppedAt($"{failure.Control}.{failure.Property}", failure.Path, point, failure.DataContext ?? Words.Verbatim("null"), Message(failure))
        : Debugging.DebuggingWords.BindingStopped($"{failure.Control}.{failure.Property}", failure.Path, failure.DataContext ?? Words.Verbatim("null"), Message(failure));

    /// <summary>Where a problem is, as the status bar names it: "MainWindow.axaml:10".</summary>
    public static string? Where(BindingProblem problem) =>
        problem.Problem.Path is { } file ? string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(file)}:{problem.Problem.Position.Line + 1}") : null;

    /// <summary>A failure's XAML file as it was found: its path as the disk names it, else as the app named it where it may
    /// not be asked or is not there, and its text as the editor has it, else as it is on disk, none where it is not there.</summary>
    public sealed record FailureFile(string Path, TextSnapshot? Text);

    /// <summary>Finds the XAML file a failure names, asking the disk only where it may be and off the window's thread
    /// (<see cref="FoundPaths.FileAsync"/>), its text the open editor's where it is open, else read off that thread too.</summary>
    public static async Task<FailureFile> FileAsync(string file, IEnumerable<OpenDocument> documents)
    {
        if (await FoundPaths.FileAsync(file) is not { } path)
        {
            return new FailureFile(file, null);
        }
        if (documents.FirstOrDefault(d => PathNames.Same(d.Path, path)) is { } open)
        {
            return new FailureFile(path, open.Text.Snapshot);
        }
        return new FailureFile(path, await BackgroundWork.Run(() => Read(path)));
    }

    private static TextSnapshot? Read(string path)
    {
        try
        {
            return FileText.Load(path) is { } read ? TextSnapshot.From(read.Text) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The problem a failure is in Problems, in the file it names as found (<see cref="FileAsync"/>): at its misspelt
    /// member in the file's text, when there is one to read, else at its control's element, in the editor's lines
    /// (<see cref="AppPlaces"/>).</summary>
    public static BindingProblem Problem(BindingFailure failure, FailureFile? file)
    {
        TextSnapshot? text = file?.Text;
        string? path = failure.Place is { } at ? file?.Path ?? at.File : null;
        TextPosition position = failure.Place is { } place ? AppPlaces.PositionOf(place.File, place.Line, place.Column, text) : default;
        if (text is not null && MemberIn(text, failure) is { } member)
        {
            position = text.GetPosition(member.Start);
        }
        ProblemSeverity severity = failure.Level is "Error" or "Fatal" ? ProblemSeverity.Error : ProblemSeverity.Warning;
        return new BindingProblem(failure, new Problem(severity, Message(failure).English, null, path, position, null));
    }

    /// <summary>Where the member a failed path names is in its XAML: in its control's start tag, in the attribute that sets
    /// its property (a markup extension's path), else inside that property's own element; null when it is not there (a
    /// binding a style's setter gives, the file changed since the app was built).</summary>
    public static TextRange? MemberIn(TextSnapshot text, BindingFailure failure)
    {
        // The control's place is its XAML compiler's, whose lines a lone '\r' ends too.
        if (failure is not { Place: { } place, Member: { Length: > 0 } member } || place.Line < 1
            || place.Line > (ServerPlaces.Compiled(place.File, text)?.LineCount ?? text.LineCount))
        {
            return null;
        }
        int start = text.GetOffset(AppPlaces.PositionOf(place.File, place.Line, place.Column, text));
        string rest = text.GetText(start, Math.Min(text.Length - start, 64 * 1024));
        int end = -1;
        char quote = '\0';
        for (int i = 0; i < rest.Length && end < 0; i++)
        {
            char c = rest[i];
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                end = i;
            }
        }
        if (end < 0)
        {
            return null;
        }
        string property = failure.Property[(failure.Property.LastIndexOf('.') + 1)..];
        Regex word = new($@"(?<![\w$#]){Regex.Escape(member)}(?!\w)");
        foreach (Match attribute in Attribute().Matches(rest[..end]))
        {
            string name = attribute.Groups["name"].Value;
            if ((name == property || name.EndsWith("." + property, StringComparison.Ordinal) || name == failure.Property)
                && word.Match(attribute.Groups["value"].Value) is { Success: true } found)
            {
                return new TextRange(start + attribute.Groups["value"].Index + found.Index, member.Length);
            }
        }
        // <TextBlock.Text><Binding Path="Nmae" /></TextBlock.Text>, its element named as the start tag names the control.
        if (Name().Match(rest) is { Success: true } element
            && rest.IndexOf($"<{element.Value}.{property}", end, StringComparison.Ordinal) is int opened and >= 0
            && rest.IndexOf($"</{element.Value}.{property}", opened, StringComparison.Ordinal) is int closed and >= 0
            && word.Match(rest, opened, closed - opened) is { Success: true } inside)
        {
            return new TextRange(start + inside.Index, member.Length);
        }
        return null;
    }

    /// <summary>The fixes for the failed bindings at an offset of an open XAML file, each placed in the file it names as found
    /// (<see cref="Problem"/>): each nearest member in place of the misspelt one, for a failure whose member the offset is on.</summary>
    public static IReadOnlyList<EditorFix> Fixes(OpenDocument document, int offset, IEnumerable<BindingProblem> placed)
    {
        List<EditorFix> fixes = [];
        TextSnapshot? text = null;
        foreach ((BindingFailure failure, Problem problem) in placed)
        {
            if (failure is not { Place: not null, Member: { } member, Nearest.Count: > 0 } || problem.Path is not { } file || !PathNames.Same(file, document.Path))
            {
                continue;
            }
            text ??= document.Text.Snapshot;
            if (MemberIn(text, failure) is not { } range || offset < range.Start || offset > range.End)
            {
                continue;
            }
            foreach (string nearest in failure.Nearest)
            {
                EditorFix fix = new(LiveTreeWords.ChangeMemberTo(member, nearest), failure.Type is null ? LiveTreeWords.MemberOf(LiveTreeWords.ItsSource) : LiveTreeWords.MemberOf(TypeNames.Short(failure.Type)), range, nearest);
                if (!fixes.Contains(fix))
                {
                    fixes.Add(fix);
                }
            }
        }
        return fixes;
    }

    /// <summary>An attribute of a start tag and its value, in either quotes.</summary>
    [GeneratedRegex(@"(?<name>[\w:.]+)\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)')")]
    private static partial Regex Attribute();

    /// <summary>The element's name at the start of its start tag.</summary>
    [GeneratedRegex(@"^[\w:.]+")]
    private static partial Regex Name();
}
