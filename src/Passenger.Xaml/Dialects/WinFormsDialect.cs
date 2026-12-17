using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Dialects;

/// <summary>Windows Forms', in which no XAML is written: a project of it is read for its types alone, its own C#'s and its
/// assemblies', from which a form's design takes the project's own controls and its packages' (a base form, a user
/// control) where Windows Forms does not run to load them.</summary>
public sealed class WinFormsDialect : XamlDialect
{
    public static readonly WinFormsDialect Instance = new();

    private WinFormsDialect()
    {
    }

    public override string Name => "Windows Forms";

    /// <summary>None: no XAML names its types.</summary>
    public override string PresentationUri => string.Empty;

    public override IReadOnlyList<string> Extensions => [];

    public override bool IsMarkupExtension(TypeSystem types, ClrType type) => false;

    protected override IReadOnlyList<XamlProperty> ReadProperties(TypeSystem types, ClrType type) => [];

    protected override IReadOnlyList<XamlProperty> ReadAttached(TypeSystem types, ClrType owner) => [];
}
