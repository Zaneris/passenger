namespace Passenger.Workspace.CustomTools;

/// <summary>A text template to run, or, given the name of a class (<paramref name="Class"/>), to write as one that runs in the
/// program: its path and text, the namespace code it writes is asked to be in, the variables a directive names a file by ($(ProjectDir)),
/// the project's libraries by their names, the folders an include is looked for in after the template's own, and the folder of the
/// compiler.</summary>
public sealed record TemplateAsk(string Path, string Text, string? Class, string Namespace, IReadOnlyDictionary<string, string> Variables, IReadOnlyDictionary<string, string> Libraries,
    IReadOnlyList<string> Includes, string Compiler);

/// <summary>What a template made: its text, null where it made none, the ending its output directive gives the file and the encoding,
/// what was said on the way, and the files Entity Framework's helpers made beside its own, null where it makes none that way.</summary>
public sealed record TemplateAnswer(string? Text, string? Extension, string? Encoding, IReadOnlyList<ToolSaid> Said, IReadOnlyList<MadeFile>? Beside = null);

/// <summary>A file a template made beside its own.</summary>
public sealed record MadeFile(string Path, string Text);

/// <summary>An error or a warning of what makes a file's code, at a line and column of the file or of one it includes, from 1; 0 for
/// none. <paramref name="Library"/> is the name of a library that is nowhere, where that is what is wrong.</summary>
public sealed partial record ToolSaid(string Path, int Line, int Column, bool IsError, string? Code, string Text, string? Library = null);
