using System.Reflection.PortableExecutable;
using System.Text.Json;
using Passenger.Win32;

namespace Passenger.WindowsForms.Build;

/// <summary>The build's step for the assemblies of an app that is to run off Windows, each told of in a line:
/// <c>app ASSEMBLY HELPERS [start]</c> changes the app's own in place, its start too where asked; <c>others FOLDER HELPERS ASSEMBLY...</c>
/// writes those of the projects it references that need it to a folder; <c>tell ASSEMBLY HELPERS</c> changes nothing and says
/// what will not work so; <c>answered FILE INTO</c> lists the functions Passenger.Win32.dll answers, a line each; <c>packages ANSWERS ASSETS LIST FILE...</c> tells of packages that call what isn't there. HELPERS is Passenger.WindowsForms.dll, which says what it stands in for, and after a semicolon each such assembly that goes with it for this app; <c>answers FILE</c> before the
/// rest names Passenger.Win32.dll, whose functions of Windows' the app's own imports are given the whole names of; <c>with FILE</c> lists what the app is compiled with (<see cref="BuiltWith"/>); <c>names</c> then gives each assembly
/// changed all the helpers stand in for by name, for code edited while the app runs. Apart from them, <c>scripts PROJECT SOLUTION INTO BESIDE</c> gathers the
/// scripts the app's database is made by (<see cref="ScriptFiles"/>), and <c>published SCRIPTS PROJECT SOLUTION LEFT CARRIED FILE...</c> says which of them a
/// publish leaves out, and writes that to a file for the app (<see cref="PublishedScripts"/>); <c>dependencies DEPS FOLDER (ID/VERSION FILE...)...</c> names
/// Microsoft's Windows Forms in the app's .deps.json (<see cref="Dependencies"/>). For a publish, <c>given</c> writes what macOS or Linux wants beside the app
/// (<see cref="MacBundle"/>, <see cref="LinuxEntry"/>), and <c>clear</c> and <c>listed</c> see to one published there before (<see cref="EarlierBundle"/>); <c>beside</c> lists the app's files (<see cref="Beside"/>).</summary>
public static class Program
{
    private const string By = "Passenger.WindowsForms", Stays = "its calls stay as they are, and those only Windows takes fail elsewhere";

    public static int Main(string[] args)
    {
        string? answers = args is ["answers", { Length: > 0 } file, ..] ? file : null;
        args = answers is null ? args : args[2..];
        BuiltWith? builtWith = args is ["with", { Length: > 0 } references, ..] ? new BuiltWith(references) : null;
        args = builtWith is null ? args : args[2..];
        bool names = args is ["names", ..];
        args = names ? args[1..] : args;
        string about = args.Length > 1 ? Path.GetFileName(args[1]) : string.Empty;
        try
        {
            switch (args)
            {
                case ["app", { } assembly, { } helpers, .. string[] rest] when rest is [] or ["start"]:
                    Edit(assembly, assembly, helpers, rest.Length > 0, names, answers, builtWith);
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
                            Edit(assembly, into, helpers, starts: false, names, answers, builtWith);
                        }
                        catch (EditException e)
                        {
                            Refuse(about, e.Message, Stays);
                        }
                    }
                    return 0;
                case ["any-processor", { } folder, .. string[] assemblies]:
                    Processors.Write(folder, assemblies);
                    return 0;
                case ["tell", { } assembly, { } helpers]:
                    if (AppEdit.CallsOf(assembly, helpers) is { Count: > 0 } left)
                    {
                        Console.WriteLine($"{By}: {about} is left as it is, so off Windows these fail: {AppEdit.Told(left)}");
                    }
                    return 0;
                case ["scripts", { } project, { } solution, { } into, { } beside]:
                    (IReadOnlyList<string> added, IReadOnlyList<string> unread) = ScriptFiles.Mirror(project, solution, into, beside);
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
                case ["packages", { } answered, { } assets, { } brought, .. string[] files]:
                    TellPackages(answered, assets, brought, files);
                    return 0;
                case ["answered", { } library, { } into]:
                    File.WriteAllLines(into, new Answered(File.ReadAllBytes(library)).Names.Order(StringComparer.Ordinal));
                    return 0;
                case ["given", ("mac" or "linux") and { } system, { } assembly, { } icon, { } identifier, { } into, .. string[] rest]:
                    Give(system, assembly, icon, identifier, into, rest);
                    return 0;
                case ["beside", { } assembly, { } identifier, { } named, { } into]:
                    File.WriteAllLines(into, Beside(identifier.Length == 0 ? AppFacts.Of(assembly).Identifier : identifier, File.ReadAllLines(named)));
                    return 0;
                case ["clear", { } bundle]:
                    return Clear(bundle);
                case ["listed", { } bundle]:
                    EarlierBundle.Write(bundle);
                    return 0;
                default:
                    Console.Error.WriteLine($"{By} : error PWF0001: takes [answers FILE] [with FILE] [names] app ASSEMBLY HELPERS [start], others FOLDER HELPERS ASSEMBLY..., tell ASSEMBLY HELPERS, scripts PROJECT SOLUTION INTO BESIDE, published SCRIPTS PROJECT SOLUTION LEFT CARRIED FILE..., or packages ANSWERS ASSETS LIST FILE...");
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

    /// <summary>A publish ends where the files of the app before it can't be set aside, none of them lost.</summary>
    private static int Clear(string bundle)
    {
        const int Shown = 5;
        try
        {
            (IReadOnlyList<string> files, string folder) = EarlierBundle.Clear(bundle, DateTime.Now);
            if (files.Count > 0)
            {
                Console.WriteLine($"{By}: {string.Join(", ", files.Take(Shown))}{(files.Count > Shown ? $" and {files.Count - Shown} more" : string.Empty)}, written or changed in the earlier {Path.GetFileName(bundle)} since it was published, set aside in {folder}: neither lost nor given to others");
            }
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{By} : error PWF0012: {Path.GetFileName(bundle)} of an earlier publish is in the way, and what the app wrote in it can't be set aside: {e.Message}");
            return 1;
        }
    }

    /// <summary>The list of what lies beside an app: its id, then each file as the build names it, the app's own after a <c>=</c> with where it is taken from after a tab, which its sum
    /// stands for here. For an app that has a folder of the person's in place of its own (Passenger.WindowsForms' BesideFiles).</summary>
    private static IEnumerable<string> Beside(string identifier, IEnumerable<string> named) => named.Where(each => each.Length > 0).Select(each => each.Replace('\\', '/').Split('\t'))
        .Select(each => each is [['=', .. string name], string from] ? $"={EarlierBundle.Sum(new FileInfo(from))} {name}" : each[0]).Order(StringComparer.Ordinal).Prepend(identifier);

    /// <summary>Writes what a system wants beside a published app, and in <c>name</c> what its folder is called.</summary>
    private static void Give(string system, string assembly, string icon, string identifier, string into, string[] rest)
    {
        AppFacts app = AppFacts.Of(assembly);
        IconPictures? pictures = icon.Length == 0 ? null : IconPictures.Of(File.ReadAllBytes(icon));
        if (icon.Length > 0 && pictures is null)
        {
            Console.WriteLine($"{By} : warning PWF0010: {Path.GetFileName(icon)} holds no picture that can be read, so the app has the system's own icon for programs here");
        }
        identifier = identifier.Length == 0 ? app.Identifier : identifier;
        string files = Path.Combine(into, "files");
        Directory.CreateDirectory(files);
        if (system == "mac")
        {
            MacBundle.Write(files, app, identifier, pictures, rest[0], rest[1..]);
        }
        else
        {
            LinuxEntry.Write(files, app, identifier, pictures);
        }
        File.WriteAllText(Path.Combine(into, "name"), app.FileName);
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

    private static void Edit(string assembly, string into, string helpers, bool starts, bool names, string? answers, BuiltWith? builtWith)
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
            done = AppEdit.Make(assembly, into, helpers, starts, names, answers, builtWith);
        }
        catch (EditException) when (names)
        {
            // Too near full for every name: with those it uses alone, a call typed as it runs waits for a restart.
            done = AppEdit.Make(assembly, into, helpers, starts, names: false, answers, builtWith);
        }
        if (done is not null)
        {
            Console.WriteLine($"{By}: {name}, so that it runs off Windows too: {done}");
        }
    }

    /// <summary>Each package that calls functions of Windows' that aren't there and knows no other system, told once, at the line that brings it.</summary>
    private static void TellPackages(string answers, string assets, string brought, string[] files)
    {
        const int Shown = 3;
        HashSet<string> answered = [.. new Answered(File.ReadAllBytes(answers)).Names];
        Dictionary<string, string> purposes = Purposes.Read();
        (string Path, string Text)[] texts = [.. files.Where(File.Exists).Select(file => (file, File.ReadAllText(file)))];
        using JsonDocument restored = JsonDocument.Parse(File.ReadAllText(assets));
        foreach (IGrouping<string, string> package in File.ReadAllLines(brought).Select(line => line.Split('|', 2)).Where(parts => parts.Length == 2).GroupBy(parts => parts[0], parts => parts[1], StringComparer.OrdinalIgnoreCase))
        {
            PEReader[] libraries = [.. package.Where(File.Exists).Select(path => new PEReader(File.OpenRead(path)))];
            IReadOnlyList<(string Function, string Library)> lacking;
            try
            {
                lacking = Libraries.Lacking(libraries, answered);
            }
            catch (Exception e) when (e is BadImageFormatException or EditException)
            {
                // One no .NET made, or whose code can't be read, is left alone.
                continue;
            }
            finally
            {
                Array.ForEach(libraries, each => each.Dispose());
            }
            if (lacking.Count == 0)
            {
                continue;
            }
            (string file, int line, int column, string? by) = PackagePlaces.Of(package.Key, restored.RootElement, texts);
            string called = string.Join(", ", lacking.Take(Shown).Select(each => $"{each.Function} ({each.Library}{(purposes.TryGetValue(each.Function, out string? purpose) ? $", for {purpose}" : string.Empty)})"));
            Console.WriteLine($"{file}({line},{column}): warning PWF1401: {package.Key}{(by is null ? string.Empty : $", which {by} brings,")} calls {called}{(lacking.Count > Shown ? $" and {lacking.Count - Shown} more" : string.Empty)}, which only Windows has. On macOS and Linux the app runs until that is called, and the call fails");
        }
    }

    private static void Refuse(string assembly, string why, string so) => Console.WriteLine($"{By} : warning PWF0002: {assembly} is left as it is, as {why}: {so}");
}
