using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A command's program found as a terminal finds it, by one rule for every program Passenger runs: on Windows a
/// bare name is tried with each extension PATHEXT lists of what Windows starts, in its order, in each folder of the PATH in
/// turn, and never alone. A folder put first on a PATH keeps the rest as it was.</summary>
public sealed class ProgramsTests
{
    private const string Default = ".COM;.EXE;.BAT;.CMD;.VBS;.VBE;.JS;.JSE;.WSF;.WSH;.MSC";

    [Fact]
    public void A_commands_program_is_found_as_a_terminal_finds_it() => Cases.All(
        ("A bare name on Windows is tried with each extension of what Windows starts in PATHEXTs order", A_bare_name_on_Windows_is_tried_with_each_extension_of_what_Windows_starts_in_PATHEXTs_order),
        ("A name given with an extension of what Windows starts is looked for as it is", A_name_given_with_an_extension_of_what_Windows_starts_is_looked_for_as_it_is),
        ("Each folder on the PATH is searched whole before the next and a file with no extension is never taken", Each_folder_on_the_PATH_is_searched_whole_before_the_next_and_a_file_with_no_extension_is_never_taken),
        ("A dead link a folder and a file not to be run are passed over for the program after them", A_dead_link_a_folder_and_a_file_not_to_be_run_are_passed_over_for_the_program_after_them),
        ("A folder put first on the PATH is there once and every other entry kept an empty one too", A_folder_put_first_on_the_PATH_is_there_once_and_every_other_entry_kept_an_empty_one_too));

    private void A_bare_name_on_Windows_is_tried_with_each_extension_of_what_Windows_starts_in_PATHEXTs_order()
    {
        Assert.Equal(["func.com", "func.exe", "func.bat", "func.cmd"], Programs.WindowsNames("func", Default));
        Assert.Equal(["func.cmd", "func.exe"], Programs.WindowsNames("func", ".CMD;.PY;.EXE"));
        Assert.Equal(["func.com", "func.exe", "func.bat", "func.cmd"], Programs.WindowsNames("func", null));
        Assert.Equal(["python3.11.com", "python3.11.exe", "python3.11.bat", "python3.11.cmd"], Programs.WindowsNames("python3.11", ".js;.vbs"));
    }

    private void A_name_given_with_an_extension_of_what_Windows_starts_is_looked_for_as_it_is()
    {
        Assert.Equal(["pwsh.exe"], Programs.WindowsNames("pwsh.exe", Default));
        Assert.Equal(["pnpm.CMD"], Programs.WindowsNames("pnpm.CMD", Default));
    }

    private void Each_folder_on_the_PATH_is_searched_whole_before_the_next_and_a_file_with_no_extension_is_never_taken()
    {
        string npm = Path.Combine("C:", "npm");
        string tools = Path.Combine("C:", "tools");
        string[] folders = [npm, tools];
        IReadOnlyList<string> names = Programs.WindowsNames("func", Default);

        // npm's folder holds the shell's script of no extension beside its .cmd; Core Tools' folder its program.
        HashSet<string> files = [Path.Combine(npm, "func"), Path.Combine(npm, "func.cmd"), Path.Combine(tools, "func.exe")];
        Assert.True(Programs.First(folders, names, files.Contains) == Path.Combine(npm, "func.cmd"),
            "The first folder's func.cmd was not what a terminal runs as func: a later folder's, or a script Windows cannot start, came first");

        files = [Path.Combine(npm, "func"), Path.Combine(tools, "func.exe")];
        Assert.True(Programs.First(folders, names, files.Contains) == Path.Combine(tools, "func.exe"),
            "A file of no extension, which Windows cannot start, was taken for func");

        files = [Path.Combine(tools, "npm.exe")];
        Assert.True(Programs.First(folders, Programs.WindowsNames("npm", Default), files.Contains) == Path.Combine(tools, "npm.exe"),
            "An npm.exe shim was missed, where a terminal runs it as npm");
    }

    /// <summary>What a shell passes over on its way along the PATH: the link an uninstaller left to a program gone, a folder
    /// of the command's name and, off Windows, a file the person may not run.</summary>
    private void A_dead_link_a_folder_and_a_file_not_to_be_run_are_passed_over_for_the_program_after_them()
    {
        string top = Directory.CreateTempSubdirectory("programs-").FullName;
        try
        {
            string name = OperatingSystem.IsWindows() ? "docker.cmd" : "docker";
            string[] folders = [.. ((string[])["dead", "linked", "folder", "unrunnable", "linkedOn", "real"]).Select(f => Directory.CreateDirectory(Path.Combine(top, f)).FullName)];
            string real = StandInProgram.Write(Path.Combine(folders[5], name));
            Directory.CreateDirectory(Path.Combine(folders[2], name));
            if (!OperatingSystem.IsWindows())
            {
                File.WriteAllText(Path.Combine(folders[3], name), "notes\n");
                File.SetUnixFileMode(Path.Combine(folders[3], name), UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            if (Linked(Path.Combine(folders[0], name), Path.Combine(top, "Docker.app", name)) && Linked(Path.Combine(folders[1], name), Path.Combine(folders[0], name)))
            {
                Linked(Path.Combine(folders[4], name), real);
            }
            else
            {
                folders = [.. folders.Where(f => f != folders[4])];
            }
            string found = Path.Combine(folders[4], name);
            Assert.True(Programs.CommandIn(folders, "docker") == found,
                $"docker was taken to be {Programs.CommandIn(folders, "docker") ?? "nothing"}, where a terminal passes over a dead link, a folder and a file not to be run and starts {found}");
            Assert.Null(Programs.CommandIn(folders[..4], "docker"));
        }
        finally
        {
            Directory.Delete(top, recursive: true);
        }
    }

    /// <summary>A symlink made at a path; false where Windows lets this user make none.</summary>
    private static bool Linked(string path, string target)
    {
        try
        {
            File.CreateSymbolicLink(path, target);
            return true;
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A POSIX shell reads an empty entry of the PATH as the folder it works in.</summary>
    private void A_folder_put_first_on_the_PATH_is_there_once_and_every_other_entry_kept_an_empty_one_too()
    {
        char separator = Path.PathSeparator;
        string dotnet = Path.Combine(Path.GetTempPath(), "dotnet");
        string bin = Path.Combine(Path.GetTempPath(), "bin");
        string path = string.Join(separator, bin, string.Empty, dotnet, "/usr/bin");
        Assert.True(Programs.FirstOnPath(path, dotnet) == string.Join(separator, dotnet, bin, string.Empty, "/usr/bin"),
            $"The PATH with {dotnet} first is {Programs.FirstOnPath(path, dotnet)}, so a program run by name from the folder a shell works in is no longer found");
        Assert.True(Programs.FirstOnPath(string.Empty, dotnet) == dotnet, "An empty PATH gained an empty entry, so a shell would search the folder it works in");
    }
}
