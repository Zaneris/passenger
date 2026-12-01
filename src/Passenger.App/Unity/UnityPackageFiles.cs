namespace Passenger.App.Unity;

/// <summary>Passenger's package for Unity's editor as Passenger carries it (<c>Unity/Package</c>): each file by its path in the
/// package's folder, with forward slashes, and its text.</summary>
public static class UnityPackageFiles
{
    private const string Prefix = "Unity/Package/";

    private static readonly Lazy<IReadOnlyList<(string Name, string Text)>> Read = new(() => [.. typeof(UnityPackageFiles).Assembly.GetManifestResourceNames()
        .Where(name => name.Replace('\\', '/').StartsWith(Prefix, StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .Select(name =>
        {
            using Stream stream = typeof(UnityPackageFiles).Assembly.GetManifestResourceStream(name)
                ?? throw new System.Diagnostics.UnreachableException($"Passenger carries no {name}");
            using StreamReader reader = new(stream);
            return (name.Replace('\\', '/')[Prefix.Length..], reader.ReadToEnd());
        })]);

    /// <summary>The files, as written into a project's package folder.</summary>
    public static IReadOnlyList<(string Name, string Text)> Carried => Read.Value;
}
