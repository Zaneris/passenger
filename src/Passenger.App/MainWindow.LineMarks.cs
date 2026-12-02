using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A session's marks on files' lines (<see cref="LineMarks{T}"/>: a Godot game's error pins, a feature's step
/// outcomes) shown on the open files, each kind bound and wired one way.</summary>
public partial class MainWindow
{
    /// <summary>The kinds of line marks whose handlers are on the window's editors.</summary>
    private readonly HashSet<Type> lineMarksWired = [];

    /// <summary>A session's marks of one kind (<paramref name="of"/>) shown on the open files (<paramref name="show"/>) while it
    /// is the window's, following each file's text as it is edited; whether it is the kind's first bind, which wires the
    /// window's editors. Both delegates capture nothing, as the handlers wired hold no session.</summary>
    private bool BindLineMarks<T>(ProjectSession next, Func<ProjectSession, LineMarks<T>> of, Action<OpenDocument, ProjectSession> show)
        where T : ILineMark
    {
        LineMarks<T> marks = of(next);
        marks.Changed += (_, path) => WhileBound(next, () =>
        {
            foreach (OpenDocument document in Editors.Documents.Where(d => PathNames.Same(d.Path, path)))
            {
                show(document, next);
            }
        });
        foreach (OpenDocument document in Editors.Documents.Where(d => d.HoldsText))
        {
            marks.Attach(document.Path, document.Text);
            show(document, next);
        }
        if (!lineMarksWired.Add(typeof(T)))
        {
            return false;
        }
        WireLineMarks(of, show);
        return true;
    }

    /// <summary>The open files' marks of one kind follow whichever session is the window's: wired once, in a method of its
    /// own, so the handlers it leaves on the window's editors hold no session.</summary>
    private void WireLineMarks<T>(Func<ProjectSession, LineMarks<T>> of, Action<OpenDocument, ProjectSession> show)
        where T : ILineMark
    {
        Editors.Opened += (_, document) =>
        {
            if (!document.HoldsText)
            {
                return;
            }
            of(session).Attach(document.Path, document.Text);
            show(document, session);
            document.Text.Changed += (_, change) => of(session).Edited(document.Path, change);
        };
        Editors.Closed += (_, document) => of(session).Detach(document.Path);
    }
}
