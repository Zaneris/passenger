using Passenger.Core;

namespace Passenger.App.Conversion;

/// <summary>The GitHub workflow that builds, tests and publishes a Windows Forms app for Windows, Linux and macOS, each on its own system, as docs/windows-forms.md shows it.</summary>
public static class FormsWorkflow
{
    /// <summary>Its text for an app's project.</summary>
    /// <param name="file">Where it goes, .github/workflows/NAME.yml in the repository's folder, by which the project and the solution are named.</param>
    /// <param name="dotnets">The .NETs its projects are for, in order (10.0): each is installed, as its tests run on their own.</param>
    public static string Text(string file, string project, string? solution, IReadOnlyList<string> dotnets)
    {
        const string Each = "\n            ";
        string installed = dotnets.Count == 1 ? $"{dotnets[0]}.x" : "|" + string.Concat(dotnets.Select(dotnet => $"{Each}{dotnet}.x"));
        string repository = Path.GetFullPath(Path.Combine(file, "..", "..", "..")), name = Path.GetFileNameWithoutExtension(project).Replace(' ', '-');
        return $$$"""
            name: Build
            on: [push, pull_request]
            permissions:
              contents: read
            jobs:
              build:
                strategy:
                  fail-fast: false
                  matrix:
                    include:
                      - { os: windows-latest, for: win-x64 }
                      - { os: ubuntu-latest, for: linux-x64 }
                      - { os: macos-latest, for: osx-arm64 }
                runs-on: ${{ matrix.os }}
                steps:
                  - uses: actions/checkout@v7
                  - uses: actions/setup-dotnet@v6
                    with:
                      dotnet-version: {{{installed}}}
                  - run: dotnet test{{{(solution is null ? string.Empty : " " + Named(solution))}}}
                  - run: dotnet publish {{{Named(project)}}} -c Release -r ${{ matrix.for }} --self-contained -o out
                  # A zip made by upload-artifact forgets which files are programs; a .tar.gz doesn't.
                  - run: tar -czf {{{name}}}-${{ matrix.for }}.tar.gz -C out .
                  - uses: actions/upload-artifact@v7
                    with:
                      name: {{{name}}}-${{ matrix.for }}
                      path: {{{name}}}-${{ matrix.for }}.tar.gz

            """;

        string Named(string path)
        {
            string relative = PathNames.Relative(path, repository) ?? path;
            return relative.Contains(' ', StringComparison.Ordinal) ? $"\"{relative}\"" : relative;
        }
    }
}
