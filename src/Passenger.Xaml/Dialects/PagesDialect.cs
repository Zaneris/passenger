using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Dialects;

/// <summary>A web application of .NET Framework's, which holds no XAML: its project is read as XAML's are, for the types its Web
/// Forms pages name (<see cref="Pages.PageControls"/>).</summary>
public sealed class PagesDialect : XamlDialect
{
    public static readonly PagesDialect Instance = new();

    private PagesDialect()
    {
    }

    public override string Name => "Web Forms";

    public override string PresentationUri => string.Empty;

    public override IReadOnlyList<string> Extensions => [];

    /// <summary>A file of XAML in such a project is none Passenger reads.</summary>
    public override bool LeavesOut(string relative) => true;

    public override bool IsMarkupExtension(TypeSystem types, ClrType type) => false;

    protected override IReadOnlyList<XamlProperty> ReadProperties(TypeSystem types, ClrType type) => [];

    protected override IReadOnlyList<XamlProperty> ReadAttached(TypeSystem types, ClrType owner) => [];
}
