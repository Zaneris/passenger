namespace Passenger.WindowsForms.Build;

/// <summary>The build's step for the assemblies of an app that is to run off Windows, each told of in a line:
/// <c>app ASSEMBLY HELPERS [start]</c> changes the app's own in place, its start too where asked; <c>others FOLDER HELPERS ASSEMBLY...</c>
/// writes those of the projects it references that need it to a folder; <c>tell ASSEMBLY HELPERS</c> changes nothing and says
/// what will not work so; <c>answered FILE INTO</c> lists the functions Passenger.Win32.dll answers, a line each. HELPERS is Passenger.WindowsForms.dll, which says what it stands in for, and after a semicolon each such assembly that goes with it for this app; <c>answers FILE</c> before the
/// rest names Passenger.Win32.dll, whose functions of Windows' the app's own imports are given the whole names of; <c>names</c> then gives each assembly
/// changed all the helpers stand in for by name, for code edited while the app runs. Apart from them, <c>scripts PROJECT SOLUTION INTO</c> gathers the
/// scripts the app's database is made by (<see cref="ScriptFiles"/>), and <c>published SCRIPTS PROJECT SOLUTION LEFT CARRIED FILE...</c> says which of them a
/// publish leaves out, and writes that to a file for the app (<see cref="PublishedScripts"/>); <c>dependencies DEPS FOLDER (ID/VERSION FILE...)...</c> names
/// Microsoft's Windows Forms in the app's .deps.json (<see cref="Dependencies"/>).</summary>
public static class Program
{
    private const string By = "Passenger.WindowsForms", Stays = "its calls stay as they are, and those only Windows takes fail elsewhere";

    public static int Main(string[] args)
    {
        string? answers = args is ["answers", { Length: > 0 } file, ..] ? file : null;
        args = answers is null ? args : args[2..];
        bool names = args is ["names", ..];
        args = names ? args[1..] : args;
        string about = args.Length > 1 ? Path.GetFileName(args[1]) : string.Empty;
        try
        {
            switch (args)
            {
                case ["app", { } assembly, { } helpers, .. string[] rest] when rest is [] or ["start"]:
                    Edit(assembly, assembly, helpers, rest.Length > 0, names, answers);
                    return 0;
                case ["dependencies", { } deps, { } folder, .. string[] packages]:
                    return Depend(deps, folder, packages);
                case ["others", { } folder, { } helpers, .. string[] assemblies]:
                    Directory.CreateDirectory(folder);
                    foreach (string assembly in assemblies)
                    {
                        about = Path.GetFileName(assembly);
                        string into = Path.Combine(folder, about);
                        File.Delete(into);
                        try
                        {
                            Edit(assembly, into, helpers, starts: false, names, answers);
                        }
                        catch (EditException e)
                        {
                            Refuse(about, e.Message, Stays);
                        }
                    }
                    return 0;
                case ["tell", { } assembly, { } helpers]:
                    if (AppEdit.CallsOf(assembly, helpers) is { Count: > 0 } left)
                    {
                        Console.WriteLine($"{By}: {about} is left as it is, so off Windows these fail: {AppEdit.Told(left)}");
                    }
                    return 0;
                case ["scripts", { } project, { } solution, { } into]:
                    (IReadOnlyList<string> added, IReadOnlyList<string> unread) = ScriptFiles.Mirror(project, solution, into);
                    foreach (string script in unread)
                    {
                        Console.WriteLine($"{By}: {script} is over {ScriptText.Longest / 1_000_000} MB or can't be read, so it isn't looked into: where it makes the app's database, that isn't made off Windows");
                    }
                    foreach (string script in added)
                    {
                        Console.WriteLine($"{By}: {script} goes beside the app as it is built, whose database it can make off Windows");
                    }
                    return 0;
                case ["published", { } scripts, { } folder, { } solution, { } lacking, { } carried, .. string[] files]:
                    return Published(scripts, (folder, solution), lacking, carried, files);
                case ["answered", { } library, { } into]:
                    File.WriteAllLines(into, Imports.AnsweredBy(library).Order(StringComparer.Ordinal));
                    return 0;
                default:
                    Console.Error.WriteLine($"{By} : error PWF0001: takes [answers FILE] [names] app ASSEMBLY HELPERS [start], others FOLDER HELPERS ASSEMBLY..., tell ASSEMBLY HELPERS, scripts PROJECT SOLUTION INTO, or published SCRIPTS PROJECT SOLUTION LEFT CARRIED FILE...");
                    return 1;
            }
        }
        catch (EditException e)
        {
            Refuse(about, e.Message, Stays);
            return 0;
        }
    }

    /// <summary>An app whose .deps.json names no Windows Forms does not start, so its build ends where that can't be written.</summary>
    private static int Depend(string deps, string folder, string[] packages)
    {
        try
        {
            Dependencies.Write(deps, folder, packages);
            return 0;
        }
        catch (EditException e)
        {
            Console.Error.WriteLine($"{By} : error PWF0009: {e.Message}");
            return 1;
        }
    }

    private static int Published(string scripts, (string Folder, string Solution) project, string left, string carried, string[] files)
    {
        try
        {
            (IReadOnlyList<(bool IsWarning, string Text)> said, IReadOnlyList<(string Database, string Script)> lacks) = PublishedScripts.Of(scripts, project, carried.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), files);
            foreach ((bool isWarning, string text) in said)
            {
                Console.WriteLine($"{By}{(isWarning ? " : warning PWF0003: " : ": ")}{text}");
            }
            File.Delete(left);
            if (lacks.Count > 0)
            {
                File.WriteAllLines(left, lacks.Select(each => $"{each.Database}\t{each.Script}"));
            }
            return 0;
        }
        catch (EditException e)
        {
            Console.WriteLine($"{By} : error PWF0004: {e.Message}");
            return 1;
        }
    }

    private static void Edit(string assembly, string into, string helpers, bool starts, bool names, string? answers)
    {
        string name = Path.GetFileName(assembly);
        if (AppEdit.IsEdited(assembly))
        {
            return;
        }
        IReadOnlyDictionary<string, int> calls = AppEdit.CallsOf(assembly, helpers);
        if (calls.Count == 0 && !starts && AppEdit.ImportsOf(assembly, answers).Count == 0 && (!names || AppEdit.WhyNot(assembly) is not null))
        {
            return;
        }
        if (AppEdit.WhyNot(assembly) is { } why)
        {
            Refuse(name, why, calls.Count == 0 ? "it starts as it was written, which shows no window on macOS" : $"off Windows these fail: {AppEdit.Told(calls)}");
            return;
        }
        string? done;
        try
        {
            done = AppEdit.Make(assembly, into, helpers, starts, names, answers);
        }
        catch (EditException) when (names)
        {
            // Too near full for every name: with those it uses alone, a call typed as it runs waits for a restart.
            done = AppEdit.Make(assembly, into, helpers, starts, names: false, answers);
        }
        if (done is not null)
        {
            Console.WriteLine($"{By}: {name}, so that it runs off Windows too: {done}");
        }
    }

    private static void Refuse(string assembly, string why, string so) => Console.WriteLine($"{By} : warning PWF0002: {assembly} is left as it is, as {why}: {so}");
}
