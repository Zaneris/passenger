using Avalonia.Controls;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.App.Settings;

/// <summary>What the person answered of the folders they opened, as Settings shows it and what puts a change of it in force:
/// the answers as kept (<see cref="TrustState"/>), and <see cref="Apply"/> given those Settings showed and those it has now,
/// answering those kept then.</summary>
public sealed record TrustAnswers(TrustState Kept, Func<TrustState, TrustState, TrustState> Apply);

/// <summary>The Trusted Folders page: each folder the person trusted or opened without trusting, its Trusted box trusting it or
/// taking its trust back, and Forget, so it is asked of again as it next opens; each put in force by OK or Apply, a folder
/// in a Git repository trusted with the repository, which the page then lists in its place.</summary>
public sealed partial class SettingsDialog
{
    public const string TrustPage = "Trusted Folders";

    /// <summary>The page's table of folders; empty where the window keeps no answers.</summary>
    public TrustedFoldersTable TrustedFolders { get; } = new();

    /// <summary>What the window keeps of the answers and puts a change of them in force; null where it keeps none.</summary>
    private readonly TrustAnswers? trust;

    /// <summary>The answers as the dialog opened on them or last applied them.</summary>
    private TrustState trustApplied = new();

    private void AddTrust()
    {
        if (trust is null)
        {
            return;
        }
        trustApplied = trust.Kept;
        TrustedFolders.Set(trust.Kept);
        Add(TrustPage, SettingsWords.TrustedFoldersLabel, new StackPanel { MaxWidth = OptionRow.EditorWidth, Children = { TrustedFolders } },
            SettingsWords.TrustedFoldersWords, SettingsWords.TrustedFoldersNote, personsAlone: Refusals.NotTheRepositorys(SettingsWords.TrustedFoldersLabel, Refusals.PersonsTrust));
    }

    /// <summary>The answers' change put in force, from those applied last to those the table has now.</summary>
    private void ApplyTrust()
    {
        if (trust is null)
        {
            return;
        }
        TrustState now = TrustedFolders.Answers();
        if (!Alike(now, trustApplied))
        {
            TrustState from = trustApplied;
            TrustState kept = trust.Apply(from, now);
            trustApplied = kept;
            if (!Alike(kept, now))
            {
                TrustedFolders.Set(kept);
            }
        }
    }

    /// <summary>Whether the table's answers differ from those applied last.</summary>
    private bool TrustWaiting => trust is not null && !Alike(TrustedFolders.Answers(), trustApplied);

    private static bool Alike(TrustState one, TrustState other) => Alike(one.Trusted, other.Trusted) && Alike(one.Untrusted, other.Untrusted);

    private static bool Alike(IReadOnlyList<string> one, IReadOnlyList<string> other) => new HashSet<string>(one, PathNames.Comparer).SetEquals(other);
}
