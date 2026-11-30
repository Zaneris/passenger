using Avalonia.Controls;
using Passenger.Core;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>The Move to Another File and Move to Namespace dialogs for a type: the new file's name, or the namespace it
/// is to be in.</summary>
public sealed class MoveTypeDialog : RefactoringDialog
{
    private readonly bool toFile;
    private readonly TypeSource type;

    /// <summary>The folder of the type's file, which the new file goes beside; empty for Move to Namespace.</summary>
    private readonly string folder;
    private readonly Func<string, Task<Words?>> make;

    private MoveTypeDialog(TypeSource type, bool toFile, string folder, Func<string, Task<Words?>> make)
        : base(toFile ? AssistWords.MoveToAnotherFile : AssistWords.MoveToNamespace, toFile ? AssistWords.MoveToFilePage : AssistWords.MoveToNamespacePage,
            toFile ? AssistWords.MoveToFileAbout(Words.Verbatim(type.FileName), Words.Verbatim(type.Kind), Words.Verbatim(type.Name))
                : type.Namespace.Length > 0 ? AssistWords.MoveToNamespaceFromAbout(Words.Verbatim(type.Kind), Words.Verbatim(type.Name), Words.Verbatim(type.Namespace))
                : AssistWords.MoveToNamespaceAbout(Words.Verbatim(type.Kind), Words.Verbatim(type.Name)),
            DialogWidths.Form)
    {
        this.type = type;
        this.toFile = toFile;
        this.folder = folder;
        this.make = make;
        TargetBox = Field(toFile ? type.TargetFileName : type.Namespace);
        TypedText.Hear(TargetBox, Changed);
        Options = Row(toFile ? AssistWords.TargetFileName : AssistWords.TargetNamespace, TargetBox);
        Changed();
        FocusOnOpen(TargetBox);
    }

    public static MoveTypeDialog ToFile(TypeSource type, string folder, Func<string, Task<Words?>> make) => new(type, toFile: true, folder, make);

    public static MoveTypeDialog ToNamespace(TypeSource type, Func<string, Task<Words?>> make) => new(type, toFile: false, string.Empty, make);

    public TextBox TargetBox { get; }

    protected override Words? Check()
    {
        string target = TargetBox.Text?.Trim() ?? string.Empty;
        if (!toFile)
        {
            return Checked(RefactoringChecks.WhyNotNamespace(target, type.Name, type.Namespace));
        }
        return Checked(RefactoringChecks.WhyNotFileName(target))
            ?? (PathNames.NamesIn(folder).Equals(target, type.FileName) ? AssistWords.InFileAlready(Words.Verbatim(type.Name), Words.Verbatim(type.FileName)) : null);
    }

    protected override Task<Words?> MakeAsync() => make(TargetBox.Text?.Trim() ?? string.Empty);
}
