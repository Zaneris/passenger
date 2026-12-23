using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Aspire;

/// <summary>The Aspire lines Passenger supports, as tools/supported-versions.json writes them (<see
/// cref="SupportedVersions.Aspire.Least"/>): each line by the least release of it taken, or its number alone where every
/// release is. Whether an Aspire release is one, the least it falls short of, and the lines in words.</summary>
public static class AspireVersions
{
    /// <summary>Each supported line by its number, and the least release of it taken, null where every release is.</summary>
    public static IReadOnlyList<(int Line, Version? From)> Lines { get; } = [.. SupportedVersions.Aspire.Least.Select(least => least.Contains('.', StringComparison.Ordinal)
        ? (Version.Parse(least).Major, Version.Parse(least)) : (int.Parse(least, NumberStyles.None, CultureInfo.InvariantCulture), (Version?)null))];

    /// <summary>Whether an Aspire release is of a supported line, at or past the least release of it taken.</summary>
    public static bool Supports(Version release) => Lines.Any(line => line.Line == release.Major && (line.From is null || release >= line.From));

    /// <summary>The least release an unsupported one falls short of: its own line's, else the first line's where it is older
    /// than every line; null where it is of a line newer than one supported, which no least names.</summary>
    public static Version? ShortOf(Version release)
    {
        (int Line, Version? From) oldest = Lines.MinBy(line => line.Line);
        return Lines.FirstOrDefault(line => line.Line == release.Major && line.From is { } from && release < from).From
            ?? (release.Major < oldest.Line ? oldest.From ?? new Version(oldest.Line, 0) : null);
    }

    /// <summary>The supported lines as a person reads them, a choice of each line, with the least release of it taken where
    /// that is not every release.</summary>
    public static Words Supported => Plural.Either([.. Lines.Select(line => line.From is { } from
        ? AspireWords.SupportedLineFrom(Line(line.Line), Words.Verbatim(from.ToString()))
        : AspireWords.SupportedLine(Line(line.Line)))]);

    private static Words Line(int line) => Words.Verbatim(line.ToString(CultureInfo.InvariantCulture));
}
