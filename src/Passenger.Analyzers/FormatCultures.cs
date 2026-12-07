using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>The culture a value is formatted or read in, as the rules of numbers and moments ask it: the provider an
/// interpolated string is written with, and whether a provider given (or none) is the machine's.</summary>
internal sealed class FormatCultures(Compilation compilation, INamedTypeSymbol provider)
{
    private readonly INamedTypeSymbol? culture = compilation.GetTypeByMetadataName("System.Globalization.CultureInfo");
    private readonly INamedTypeSymbol? numberFormat = compilation.GetTypeByMetadataName("System.Globalization.NumberFormatInfo");
    private readonly INamedTypeSymbol? dateFormat = compilation.GetTypeByMetadataName("System.Globalization.DateTimeFormatInfo");
    private readonly INamedTypeSymbol? thread = compilation.GetTypeByMetadataName("System.Threading.Thread");
    private readonly INamedTypeSymbol? formattable = compilation.GetTypeByMetadataName("System.FormattableString");
    private readonly INamedTypeSymbol? iformattable = compilation.GetTypeByMetadataName("System.IFormattable");

    /// <summary>The type of a format provider.</summary>
    public INamedTypeSymbol Provider { get; } = provider;

    /// <summary>The culture the interpolated string <paramref name="text"/> is formatted in, null where it is chosen
    /// where the string is written out.</summary>
    public Given? Of(IOperation? text)
    {
        IOperation? at = text;
        while (at?.Parent is IInterpolatedStringAdditionOperation)
        {
            at = at.Parent;
        }
        switch (at?.Parent)
        {
            case IInterpolatedStringHandlerCreationOperation { HandlerCreation: IObjectCreationOperation creation } handler:
                IOperation? argument = creation.Arguments.FirstOrDefault(a => Symbols.Same(a.Parameter?.Type, Provider))?.Value;
                if (argument is null)
                {
                    return new Given(null);
                }
                if (argument is IInterpolatedStringHandlerArgumentPlaceholderOperation
                    {
                        PlaceholderKind: InterpolatedStringArgumentPlaceholderKind.CallsiteArgument, ArgumentIndex: int index,
                    }
                    && handler.Parent is IArgumentOperation { Parent: { } passed })
                {
                    IEnumerable<IArgumentOperation> arguments = passed switch
                    {
                        IInvocationOperation call => call.Arguments,
                        IObjectCreationOperation made => made.Arguments,
                        _ => [],
                    };
                    return new Given(arguments.FirstOrDefault(a => a.Parameter?.Ordinal == index)?.Value ?? argument);
                }
                return new Given(argument);
            case IConversionOperation conversion when Symbols.Same(conversion.Type, formattable) || Symbols.Same(conversion.Type, iformattable):
                return null;
            default:
                return new Given(null);
        }
    }

    /// <summary>Whether <paramref name="given"/>, a provider or none, formats in the machine's culture.</summary>
    public bool Machines(IOperation? given) => Unwrapped(given) switch
    {
        null => true,
        { ConstantValue: { HasValue: true, Value: null } } => true,
        IDefaultValueOperation => true,
        IPropertyReferenceOperation { Property: { } property } => property.Name is "CurrentCulture" or "CurrentUICulture"
            && (Symbols.Same(property.ContainingType, culture) || Symbols.Same(property.ContainingType, thread))
            || property.Name == "CurrentInfo" && (Symbols.Same(property.ContainingType, numberFormat) || Symbols.Same(property.ContainingType, dateFormat)),
        _ => false,
    };

    /// <summary>The operation under its implicit conversions (a boxing, a widening).</summary>
    public static IOperation? Unwrapped(IOperation? value)
    {
        IOperation? at = value;
        while (at is IConversionOperation { IsImplicit: true } conversion)
        {
            at = conversion.Operand;
        }
        return at;
    }

    /// <summary>The provider a value is formatted with, none where none was given.</summary>
    public sealed class Given(IOperation? provider)
    {
        public IOperation? Provider { get; } = provider;
    }
}
