using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>A scoped registry of a Unity project's manifest asked of the person: its name, its address and the scopes of the
/// packages it is for, a name or a namespace each. A login is Unity's to keep, so none is asked here.</summary>
public sealed class UnityRegistryDialog : IdeWindow
{
    private readonly IReadOnlyList<UnityScopedRegistry> others;
    private readonly TextBox name;
    private readonly TextBox address;
    private readonly TextBox scopes;
    private readonly TextBlock problem = new WrappingWords { IsVisible = false, Classes = { StyleClasses.Error } };

    /// <param name="registries">The manifest's registries.</param>
    /// <param name="registry">The one of them to change; null to add one.</param>
    public UnityRegistryDialog(IReadOnlyList<UnityScopedRegistry> registries, UnityScopedRegistry? registry)
    {
        FormRows.Scope(this);
        others = [.. registries.Where(r => r.At != registry?.At)];
        ShownWords.Set(this, TitleProperty, registry is null ? UnityPackagesWords.NewRegistry : UnityPackagesWords.EditingRegistry(Words.Verbatim(registry.Name)));
        DialogWidths.Fix(this, DialogWidths.Form);
        name = new TextBox { Name = "RegistryName", Text = registry?.Name ?? string.Empty };
        address = new TextBox { Name = "RegistryAddress", Text = registry?.Url ?? string.Empty, [ShownWords.PlaceholderTextProperty] = Words.Verbatim("https://registry.example.com") };
        scopes = new TextBox { Name = "RegistryScopes", Text = string.Join(", ", registry?.Scopes ?? []), [ShownWords.PlaceholderTextProperty] = Words.Verbatim("com.example, com.example.tools") };
        StackPanel fields = new()
        {
            Spacing = Gaps.Normal,
            Children =
            {
                FormRows.Of(UnityPackagesWords.RegistryNameColumn, name),
                FormRows.Of(UnityPackagesWords.RegistryAddressColumn, address),
                FormRows.Of(UnityPackagesWords.RegistryScopesColumn, scopes),
            },
        };
        Button ok = DialogFooter.Default();
        ok.Click += (_, _) => Accept();
        Content = DialogFooter.Page(new StackPanel
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = FormRows.Between,
            Children = { fields, MutedText.Wrapped(UnityPackagesWords.ScopesNote), problem },
        }, DialogFooter.OkCancel(ok, () => Close(false)));
        FirstKeys = name;
    }

    /// <summary>The registry as the dialog left it, once OK took it.</summary>
    public UnityScopedRegistry? Result { get; private set; }

    /// <summary>Why OK did not close it, or null.</summary>
    public string? Problem => problem.IsVisible ? problem.Text : null;

    /// <summary>OK: the registry, unless its name, its address or its scopes will not do.</summary>
    private void Accept()
    {
        string named = (name.Text ?? string.Empty).Trim();
        string at = (address.Text ?? string.Empty).Trim();
        string[] asked = [.. (scopes.Text ?? string.Empty).Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal)];
        Words? why = named.Length == 0 ? UnityPackagesWords.RegistryNeedsName
            : others.Any(r => r.Name.Equals(named, StringComparison.OrdinalIgnoreCase)) ? UnityPackagesWords.RegistryNamedAlready(Words.Verbatim(named))
            : UnityRegistries.AddressOf(at) is not { } web ? UnityPackagesWords.RegistryNeedsAddress
            : web.UserInfo.Length > 0 ? UnityPackagesWords.RegistryAddressLogin
            : asked.Length == 0 ? UnityPackagesWords.RegistryNeedsScopes
            : asked.FirstOrDefault(scope => !IsScope(scope)) is { } wrong ? UnityPackagesWords.NoScope(Words.Verbatim(wrong))
            : null;
        if (why is not null)
        {
            ShownWords.Set(problem, TextBlock.TextProperty, why);
            problem.IsVisible = true;
            return;
        }
        Result = new UnityScopedRegistry(named, at, asked);
        Close(true);
    }

    /// <summary>Whether a text is a package's name or a namespace, which a scope is: Unity takes no pattern and no npm @scope.</summary>
    private static bool IsScope(string scope) => scope.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') && scope[0] != '.' && scope[^1] != '.';
}
