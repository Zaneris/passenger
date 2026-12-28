using System.Text.RegularExpressions;

namespace Passenger.Inspector.Wpf;

/// <summary>The patterns .NET's compiler generates (Bindings.cs), made as they are first asked for.</summary>
internal static partial class Bindings
{
    private static readonly Regex noProperty = new(NoPropertyWords);
    private static readonly Regex targetElement = new(TargetElementWords);
    private static readonly Regex targetProperty = new(TargetPropertyWords);
    private static readonly Regex pathWritten = new(PathWords);
    private static readonly Regex hashCode = new(HashCodeWords);

    private static partial Regex NoProperty() => noProperty;

    private static partial Regex TargetElement() => targetElement;

    private static partial Regex TargetProperty() => targetProperty;

    private static partial Regex PathWritten() => pathWritten;

    private static partial Regex HashCode() => hashCode;
}
