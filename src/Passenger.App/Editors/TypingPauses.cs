using Passenger.Core;

namespace Passenger.App.Editors;

/// <summary>How long the text and its caret must rest after a key or a move before the window asks again what follows from
/// them (a server's diagnostics, an outline, the uses under the caret, the icons and marks a file's text gives, what a
/// project or scene reads from it, a preview): each its own pause, or all the one <see cref="Variable"/> gives in
/// milliseconds (a test run's, whose every settle after a key waits them out); a value there that is no whole number of
/// milliseconds above 0 is fatal.</summary>
public static class TypingPauses
{
    [IdentifierHome]
    public const string Variable = "PASSENGER_TYPING_PAUSE_MS";

    /// <summary>Before a C# file's diagnostics are pulled again, and the other C# files shown.</summary>
    public static TimeSpan Diagnostics => Of(TimeSpan.FromMilliseconds(600));

    /// <summary>Before the path in the status bar asks for the file's outline again, and the navigation bar over an editor
    /// reads again the outline of a file it has from no parse of its own.</summary>
    public static TimeSpan Outline => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before the navigation bar over an editor follows its caret into another part of the file's outline.</summary>
    public static TimeSpan NavigationBar => Of(TimeSpan.FromMilliseconds(100));

    /// <summary>Before the uses of what the caret rests on are asked for, or a word chosen is looked for.</summary>
    public static TimeSpan Uses => Of(TimeSpan.FromMilliseconds(300));

    /// <summary>Before Parameter Info shows every overload again, the completion list gone.</summary>
    public static TimeSpan Overloads => Of(TimeSpan.FromMilliseconds(300));

    /// <summary>Before what Show Fixes and Refactorings has at the caret is asked for, for the mark beside its line.</summary>
    public static TimeSpan Fixes => Of(TimeSpan.FromMilliseconds(500));

    /// <summary>Before that mark shows unlit, from the answer that the line has refactorings alone: most lines have, so the
    /// gutter keeps still through the pauses of typing and of reading line by line.</summary>
    public static TimeSpan Refactorings => Of(TimeSpan.FromMilliseconds(1000));

    /// <summary>Before the run icons of a file with an entry point, a run file's or an AppHost's are read again.</summary>
    public static TimeSpan RunMarks => Of(TimeSpan.FromMilliseconds(300));

    /// <summary>Before the send icons of an .http or .rest file's requests are read again from its text.</summary>
    public static TimeSpan RequestMarks => Of(TimeSpan.FromMilliseconds(300));

    /// <summary>Before the folder a ClickOnce app is published to is asked whether it has the version typed.</summary>
    public static TimeSpan PublishedVersion => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before a web project's routes are read again from its code.</summary>
    public static TimeSpan Routes => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before the Reqnroll and SpecFlow projects' bindings are read again from their code.</summary>
    public static TimeSpan Steps => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before a web language server's file has its diagnostics and colours asked for again, or ESLint checks it.</summary>
    public static TimeSpan WebChecks => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before the defaults a project's Properties shows are evaluated again, as a field they follow is typed in.</summary>
    public static TimeSpan ProjectDefaults => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before a project file is evaluated again with its text as typed.</summary>
    public static TimeSpan ProjectFile => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before a XAML file is checked again.</summary>
    public static TimeSpan Xaml => Of(TimeSpan.FromMilliseconds(300));

    /// <summary>Before the Structure window asks for the shown file's outline again.</summary>
    public static TimeSpan Structure => Of(TimeSpan.FromMilliseconds(600));

    /// <summary>Before the Syntax Tree window reveals the syntax under the latest selection.</summary>
    public static TimeSpan SyntaxTree => Of(TimeSpan.FromMilliseconds(80));

    /// <summary>Before what a Godot project reads against an open scene, resource or script is read again.</summary>
    public static TimeSpan GodotScenes => Of(TimeSpan.FromMilliseconds(600));

    /// <summary>Before a Markdown, HTML or SVG preview takes the text again.</summary>
    public static TimeSpan Previews => Of(TimeSpan.FromMilliseconds(300));

    /// <summary>Before a XAML preview says why the text does not load: long enough that a word being typed passes unsaid.</summary>
    public static TimeSpan PreviewFault => Of(TimeSpan.FromMilliseconds(1000));

    /// <summary>Before a name or a revision typed in a Git dialog (New Tag's) is looked up in the repository.</summary>
    public static TimeSpan GitNames => Of(TimeSpan.FromMilliseconds(250));

    /// <summary>Before the signposts of the declarations on screen are counted again, after typing or scrolling.</summary>
    public static TimeSpan Signposts => Of(TimeSpan.FromMilliseconds(600));

    /// <summary>Before the dependency map asks its open levels again after the code changed.</summary>
    public static TimeSpan DependencyMap => Of(TimeSpan.FromMilliseconds(600));

    /// <summary>Before a Unity shader's ShaderLab is checked again.</summary>
    public static TimeSpan ShaderLab => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before a Unity scene's or prefab's references into an actions asset are checked again.</summary>
    public static TimeSpan UnityAsset => Of(TimeSpan.FromMilliseconds(600));

    /// <summary>Before a SQL console is checked against its connection's schema again.</summary>
    public static TimeSpan SqlChecks => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before New Item asks dotnet new again what its template makes of the name and options typed.</summary>
    public static TimeSpan ItemFiles => Of(TimeSpan.FromMilliseconds(400));

    /// <summary>Before a file's change bars are worked out again.</summary>
    public static TimeSpan ChangeBars => Of(TimeSpan.FromMilliseconds(120));

    /// <summary>Before Find in Files, or Search Everywhere's Text group, searches the folder's files for what was typed.</summary>
    public static TimeSpan TextSearch => Of(TimeSpan.FromMilliseconds(250));

    /// <summary>Before a query result's rows are searched for what was typed over them.</summary>
    public static TimeSpan RowFilter => Of(TimeSpan.FromMilliseconds(200));

    private static TimeSpan Of(TimeSpan own) => EnvironmentValues.Milliseconds(Variable, own);
}
