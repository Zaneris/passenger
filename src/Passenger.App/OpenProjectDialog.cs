using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The question asked as a solution, C# project or folder is opened from a window that has one, naming what it
/// opens ("Where would you like to open the folder 'Name'?", under Open Folder): This Window (the default), New Window and
/// Cancel, in that order, and Don't ask again, which makes the answer Settings' Open project in. Escape cancels.</summary>
public sealed class OpenProjectDialog : IdeWindow
{
    public const string ThisWindow = "This Window";
    public const string NewWindow = "New Window";

    private readonly CheckBox remember = DialogFooter.DontAskAgain();

    /// <param name="full">The solution, project or folder opened, its path canonical.</param>
    public OpenProjectDialog(string full)
    {
        (Words title, Words asked) = WorkspaceModel.IsSolution(full) ? (WindowWords.OpenSolutionAsked, WindowWords.WhereToOpen(Path.GetFileNameWithoutExtension(full)))
            : WorkspaceModel.IsProject(full) ? (WindowWords.OpenProjectAsked, WindowWords.WhereToOpenProject(Path.GetFileNameWithoutExtension(full)))
            : (WindowWords.OpenFolderAsked, WindowWords.WhereToOpenFolder(Path.GetFileName(full)));
        Question = asked.Shown;
        Button here = DialogFooter.Default(WindowWords.ThisWindow);
        Button apart = new() { [ShownWords.ContentProperty] = WindowWords.NewWindow };
        Button cancel = DialogFooter.Cancel(Close);
        here.Click += (_, _) => Choose(OpenTarget.ThisWindow);
        apart.Click += (_, _) => Choose(OpenTarget.NewWindow);
        DialogFooter.Question(this, title, [DialogFooter.Paragraph(asked)], DialogFooter.Answers(here, apart, cancel), remember);
    }

    /// <summary>What it asks.</summary>
    public string Question { get; }

    /// <summary>Where the person chose to open it, or null once cancelled (or while it is still asking).</summary>
    public OpenTarget? Chosen { get; private set; }

    /// <summary>Whether Don't ask again is ticked, which keeps the answer, never a Cancel.</summary>
    public bool Remember => remember.IsChecked == true;

    private void Choose(OpenTarget target)
    {
        Chosen = target;
        Close();
    }
}
