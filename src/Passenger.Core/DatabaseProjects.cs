namespace Passenger.Core;

/// <summary>A database project: SQL built into a .dacpac, no assembly of a framework, by Microsoft.Build.Sql or, on Windows,
/// by SQL Server Data Tools before it.</summary>
public static class DatabaseProjects
{
    public const string Extension = ".sqlproj";

    public static bool Is(string path) => PathNames.HasExtension(path, [Extension]);
}
