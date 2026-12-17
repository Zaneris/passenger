using Passenger.App.EditorLinks;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A plugin of Passenger's installed into an engine's project one way for every engine (Godot's addon, Unity's
/// package, <see cref="PluginFiles"/>): the person asked first, each file it writes listed new or updated under the
/// question, then the files written as one command of Undo, a new one made and an earlier copy's written over, with what
/// else the install changes (Godot's project.godot).</summary>
public partial class MainWindow
{
    /// <summary>Whether the person lets a plugin's files in, each listed, then the lines of what else it changes.</summary>
    private Task<bool> AskPluginAsync(Words title, Words question, Words yes, IReadOnlyList<PluginFile> files, IReadOnlyList<Words> also) =>
        ConfirmAsync(title, question, yes, Copyable(string.Join(Environment.NewLine, [
            .. files.Select(f => (f.Made ? PluginWording.NewFile(PathNames.Shown(f.Path, Folder)) : PluginWording.UpdatedFile(PathNames.Shown(f.Path, Folder))).Shown),
            .. also.Select(w => w.Shown)])), lasting: false);

    /// <summary>Writes a plugin's files and the other files it changes (<paramref name="also"/>) as one command of Undo:
    /// <paramref name="before"/> first, which may refuse, then the files, then <paramref name="after"/>. Null once written,
    /// else why not.</summary>
    private Task<Words?> WritePluginAsync(Words command, IReadOnlyList<PluginFile> files, IReadOnlyList<string> also, Func<Words?>? before = null, Action? after = null) =>
        ChangeFileAsync(command, [.. files.Select(f => f.Path), .. also], () =>
        {
            if (before?.Invoke() is { } refused)
            {
                return refused;
            }
            foreach (PluginFile written in files)
            {
                if (written.Made || FileText.Load(written.Path) is not { } now)
                {
                    _ = FileText.SaveNew(written.Path, written.Text);
                }
                else
                {
                    _ = FileText.SaveOver(written.Path, now, written.Text);
                }
            }
            after?.Invoke();
            return null;
        });
}
