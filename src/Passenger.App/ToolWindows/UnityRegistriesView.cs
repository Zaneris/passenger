using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Containers;
using Passenger.App.Packages;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.ToolWindows;

/// <summary>The Registries tab of the Unity Packages window, the NuGet window's Sources tab over a Unity project's manifest:
/// the scoped registries it names, each with its address, the packages it is for and whether Unity keeps a login for it,
/// added, edited and removed there, one command of Undo each; and under them where every other package comes from and the
/// file the logins are read from. A login's value is never shown.</summary>
public sealed class UnityRegistriesView : Panel
{
    private readonly UnityPackagesView owner;
    private readonly StackPanel details = new() { Spacing = Gaps.Small, Margin = new Thickness(ListRow.TextStart, Gaps.Wide) };
    private readonly TextBlock problem = new WrappingWords { IsVisible = false, Classes = { StyleClasses.Error }, Margin = new Thickness(ListRow.TextStart, 0, ListRow.TextStart, Gaps.Normal) };

    public UnityRegistriesView(UnityPackagesView owner)
    {
        this.owner = owner;
        DockPanel page = new();
        DockPanel.SetDock(problem, Dock.Bottom);
        page.Children.Add(problem);
        page.Children.Add(new ScrollViewer { Content = details });
        Children.Add(page);
    }

    /// <summary>The registries listed, as the manifest names them.</summary>
    public IReadOnlyList<UnityScopedRegistry> Registries { get; private set; } = [];

    /// <summary>Why the last change was not made, or null.</summary>
    public string? Problem => problem.IsVisible ? problem.Text : null;

    /// <summary>Shows a listing's registries; none, saying why, for a project that lists none.</summary>
    internal void Show(UnityListing? listing)
    {
        details.Children.Clear();
        Registries = listing?.Manifest.Scoped ?? [];
        Button add = ToolButtons.Of(IconKeys.Add, UnityPackagesWords.AddRegistry, () => IdeErrors.Observe(AskAsync(null)));
        add.Name = "AddRegistry";
        ToolButtons.Grey(add, owner.RegistriesWhyNot);
        DockPanel.SetDock(add, Dock.Right);
        TextBlock title = new() { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = UnityPackagesWords.ScopedRegistriesTitle, VerticalAlignment = VerticalAlignment.Center };
        details.Children.Add(new DockPanel { Children = { add, title } });
        if (listing is null || listing.Problem is not null)
        {
            details.Children.Add(MutedText.Wrapped(listing?.Problem ?? Refusals.NoUnityProject));
            return;
        }
        RegistriesTable table = new();
        table.Set(Registries, listing.Logins, owner.RegistriesWhyNot, registry => IdeErrors.Observe(AskAsync(registry)), registry => IdeErrors.Observe(RemoveAsync(listing, registry)));
        details.Children.Add(table);
        details.Children.Add(MutedText.Wrapped(UnityPackagesWords.OthersFrom(listing.NameOf(listing.Manifest.Default))));
        if (listing.Logins.File.Length > 0)
        {
            details.Children.Add(MutedText.Wrapped(UnityPackagesWords.LoginsFrom(Words.Verbatim(RecentRow.Home(listing.Logins.File)))));
        }
    }

    /// <summary>A registry asked of the person, added, or changed in <paramref name="had"/>'s place.</summary>
    private async Task AskAsync(UnityScopedRegistry? had)
    {
        UnityRegistryDialog dialog = new(Registries, had);
        if (TopLevel.GetTopLevel(this) is Window window && await dialog.ShowDialog<bool>(window) && dialog.Result is { } asked)
        {
            await ChangeAsync(had, asked);
        }
    }

    /// <summary>A registry taken out once the person agrees, told which of the project's packages come from elsewhere then.</summary>
    private async Task RemoveAsync(UnityListing listing, UnityScopedRegistry registry)
    {
        if (TopLevel.GetTopLevel(this) is not Window window)
        {
            return;
        }
        UnityManifest without = listing.Manifest with { Scoped = [.. listing.Manifest.Scoped.Where(r => r.At != registry.At)] };
        AskedRow[] moved = [.. listing.Packages.Where(p => p.Source == UnityPackageSource.Registry && listing.Manifest.ScopedOf(p.Name)?.At == registry.At)
            .GroupBy(p => without.RegistryOf(p.Name), StringComparer.Ordinal)
            .Select(to => new AskedRow(ToolWindowWords.PackagesNowFrom(listing.NameOf(to.Key)), FewNames.Of([.. to.Select(p => p.Name)])))];
        ConfirmDialog confirm = new(UnityPackagesWords.RemovingRegistry, UnityPackagesWords.RemoveRegistryQuestion(Words.Verbatim(registry.Name)), UnityPackagesWords.RemoveRegistry,
            detail: moved.Length == 0 ? null : FormRows.Asked(moved)) { Lasting = false };
        if (await confirm.ShowDialog<bool>(window))
        {
            await ChangeAsync(registry, null);
        }
    }

    private async Task ChangeAsync(UnityScopedRegistry? had, UnityScopedRegistry? now)
    {
        problem.IsVisible = false;
        if (await owner.SetRegistryAsync(had, now) is { Done: false } ended)
        {
            ShownWords.Set(problem, TextBlock.TextProperty, ended.Failure(ToolWindowWords.PackageChangeFailed));
            problem.IsVisible = true;
        }
    }

    /// <summary>The manifest's scoped registries, edited in place as every such table is (<see cref="EditableTable"/>): each a
    /// row of its name, its address, the scopes of the packages it is for, a lock where Unity keeps a login for it, and Edit
    /// and Remove Registry.</summary>
    private sealed class RegistriesTable() : EditableTable("2*,3*,3*,28,32,32", [UnityPackagesWords.RegistryNameColumn, UnityPackagesWords.RegistryAddressColumn, UnityPackagesWords.RegistryScopesColumn])
    {
        public void Set(IReadOnlyList<UnityScopedRegistry> registries, UnityLogins logins, Words? refused, Action<UnityScopedRegistry> edit, Action<UnityScopedRegistry> remove) => Setting(() =>
        {
            SayInstead(registries.Count == 0 ? UnityPackagesWords.NoScopedRegistries : null);
            foreach (UnityScopedRegistry registry in registries)
            {
                TextBlock name = Cell(Words.Verbatim(registry.Name));
                name.Classes.Add(StyleClasses.Strong);
                TextBlock address = Cell(Words.Verbatim(ContainerSecrets.InValue(registry.Url)));
                TextBlock scopes = Cell(Words.Verbatim(string.Join(", ", registry.Scopes)));
                address.Classes.Add(StyleClasses.Muted);
                scopes.Classes.Add(StyleClasses.Muted);
                bool login = UnityRegistries.AddressOf(registry.Url) is { } asked && logins.Holds(asked);
                Table.Children.Add(Kept(login ? UnityPackagesWords.LoginHeld(Words.Verbatim(RecentRow.Home(logins.File))) : null, refused,
                    (UnityPackagesWords.EditRegistry, () => edit(registry)), (UnityPackagesWords.RemoveRegistry, () => remove(registry)), name, address, scopes));
            }
        });

        /// <summary>A cell of words cut at its column's end, whole in its tip.</summary>
        private static TextBlock Cell(Words words) => new()
        {
            [ShownWords.TextProperty] = words,
            [ShownWords.TipProperty] = words,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
            Margin = new Thickness(Gaps.Normal, 0),
        };
    }
}
