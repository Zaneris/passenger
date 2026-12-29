using System.CodeDom.Compiler;
using System.Globalization;
using System.Text;
using Microsoft.VisualStudio.TextTemplating;

namespace Passenger.TextTemplates;

/// <summary>What a template's class derives from where it names no other. Its errors and its text are open, as they are in Visual Studio's:
/// Entity Framework's helpers read both by their names.</summary>
public abstract class Transformation : TextTransformation
{
    public new CompilerErrorCollection Errors => base.Errors;

    public new StringBuilder GenerationEnvironment
    {
        get => base.GenerationEnvironment;
        set => base.GenerationEnvironment = value;
    }

    /// <summary>Whether what was last written ended its line, so what comes next begins with the indent.</summary>
    private bool lineEnded;

    /// <summary>Writes a text with the indent in force before each of its lines, an empty one's too, as Visual Studio's does.</summary>
    public new void Write(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }
        if (GenerationEnvironment.Length == 0 || lineEnded)
        {
            GenerationEnvironment.Append(CurrentIndent);
        }
        lineEnded = text.EndsWith('\n');
        string indented = text.Replace("\n", "\n" + CurrentIndent, StringComparison.Ordinal);
        GenerationEnvironment.Append(indented, 0, indented.Length - (lineEnded ? CurrentIndent.Length : 0));
    }

    public new void Write(string format, params object[] args) => Write(string.Format(CultureInfo.CurrentCulture, format, args));

    public new void WriteLine(string text)
    {
        Write(text);
        GenerationEnvironment.AppendLine();
        lineEnded = true;
    }

    public new void WriteLine(string format, params object[] args) => WriteLine(string.Format(CultureInfo.CurrentCulture, format, args));
}

/// <summary>What answers a directive that names Visual Studio as its processor (<c>CleanupBehavior</c>): each tells Visual Studio's own
/// process how to go on, so there is nothing to do here.</summary>
internal sealed class VisualStudioDirectives : DirectiveProcessor
{
    public const string Name = "T4VSHost";

    public override bool IsDirectiveSupported(string directiveName) => true;

    public override void ProcessDirective(string directiveName, IDictionary<string, string> arguments)
    {
    }

    public override void FinishProcessingRun()
    {
    }

    public override string GetClassCodeForProcessingRun() => string.Empty;

    public override string[] GetImportsForProcessingRun() => [];

    public override string GetPostInitializationCodeForProcessingRun() => string.Empty;

    public override string GetPreInitializationCodeForProcessingRun() => string.Empty;

    public override string[] GetReferencesForProcessingRun() => [];
}
