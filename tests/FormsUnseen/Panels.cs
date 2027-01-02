using Passenger.Win32;

namespace FormsUnseen;

/// <summary>The system's panels for files as nobody sees them: each waits until the pipe says what is chosen, which is told what was
/// asked.</summary>
internal static class Panels
{
    private static FilesAsked? up;
    private static Action<FilesChosen>? answers;

    public static void Ask(FilesAsked asked, Action<FilesChosen> answered) => (up, answers) = (asked, answered);

    /// <summary>Answers the panel that is up; what it was asked with, or that there is none.</summary>
    public static string Answer(int? kind, string[] paths)
    {
        if (up is not { } asked || answers is not { } answer)
        {
            return "no panel is up";
        }
        (up, answers) = (null, null);
        string kinds = string.Join(',', asked.Kinds.Select(each => $"{each.Name}={string.Join(' ', each.Patterns)}"));
        answer(new FilesChosen(paths, kind));
        return $"{asked.For} {(asked.TakesMany ? "many" : "one")};{asked.Title};{asked.Folder};{asked.Name};{kinds};{asked.Kind};{asked.Extension};{(asked.Owner == 0 ? "over none" : "over its window")}";
    }
}
