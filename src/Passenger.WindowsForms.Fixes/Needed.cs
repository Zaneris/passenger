using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.WindowsForms.Fixes;

/// <summary>What of an expression can go without a value: a call whose result is awaited, gone through or asked for a member can't be nothing by itself, as the code
/// around it throws then, and what asks that of it is taken with it.</summary>
internal static class Needed
{
    /// <summary>The least of the code around a value that can be the default of its type where the value isn't asked for, which may be the value itself; null where there is none.</summary>
    public static IOperation? With(IOperation value)
    {
        IOperation? each = value;
        while (each is not null && (IsBound(each) ? Access(each) : User(each)) is { } user)
        {
            each = user is IAwaitOperation or IInvocationOperation or IPropertyReferenceOperation or IFieldReferenceOperation or IArrayElementReferenceOperation or IConversionOperation
                or IConditionalAccessOperation ? user : null;
        }
        return each;
    }

    /// <summary>What throws where a value is nothing; null where nothing does that is written there.</summary>
    private static IOperation? User(IOperation value)
    {
        bool isNullable = value.Type?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        IOperation from = value;
        IOperation? user = value.Parent;
        // Nothing goes on through these as nothing.
        while (user is IParenthesizedOperation || (user is IConversionOperation cast && (cast.IsImplicit || !IsUnpacked(cast))) || (user is IConditionalOperation either && either.Condition != from && either.Type is not null)
            || (user is ICoalesceOperation other && other.WhenNull == from))
        {
            (from, user) = (user, user.Parent);
        }
        if (user is IAwaitOperation)
        {
            return value.Type is { Name: "ValueTask", ContainingNamespace: { Name: "Tasks", ContainingNamespace.Name: "Threading" } } ? null : user;
        }
        if (user is IForEachLoopOperation loop && loop.Collection == from)
        {
            return user;
        }
        if (isNullable)
        {
            return user is IConversionOperation || user is IPropertyReferenceOperation { Property.Name: "Value" } read && read.Instance == from ? user : null;
        }
        if (value.Type is null or { IsValueType: true })
        {
            return null;
        }
        return user switch
        {
            IConversionOperation or ILockOperation or IThrowOperation or IDeconstructionAssignmentOperation => user,
            IInvocationOperation call when call.Instance == from => user,
            IMemberReferenceOperation member when member.Instance == from => user,
            IArrayElementReferenceOperation element when element.ArrayReference == from => user,
            IArgumentOperation { Parent: IInvocationOperation { TargetMethod: { IsExtensionMethod: true } or { ReducedFrom: not null }, Arguments: var given } call } when given[0] == user => call,
            _ => null,
        };
    }

    /// <summary>Whether a cast asks for a value that nothing has none of.</summary>
    private static bool IsUnpacked(IConversionOperation cast) => cast is { Type: { IsValueType: true } to } && to.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T;

    /// <summary>Whether what is written begins at the question mark of <c>form?.Call()</c>, and is no expression by itself.</summary>
    public static bool IsBound(IOperation value)
    {
        IOperation? each = value;
        while (each is not (null or IConditionalAccessInstanceOperation))
        {
            each = each switch { IInvocationOperation call => call.Instance, IMemberReferenceOperation member => member.Instance, IArrayElementReferenceOperation element => element.ArrayReference,
                IConditionalAccessOperation access => access.Operation, _ => null };
        }
        return each is not null;
    }

    private static IOperation? Access(IOperation value)
    {
        IOperation? each = value.Parent;
        while (each is not (null or IConditionalAccessOperation))
        {
            each = each.Parent;
        }
        return each;
    }
}
