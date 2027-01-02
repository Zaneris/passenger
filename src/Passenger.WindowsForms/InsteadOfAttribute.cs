namespace Passenger.WindowsForms;

/// <summary>The call an app's build has come to this method instead: a static method's of the same arguments, an instance method's
/// with what it is called on as the first of them, or a constructor's (.ctor), which it answers with what that makes.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class InsteadOfAttribute(Type type, string member) : Attribute
{
    public Type Type { get; } = type;

    public string Member { get; } = member;

    /// <summary>Whether the member is virtual. An override that calls the one it overrides then keeps calling it, as this would come
    /// back to the override.</summary>
    public bool IsVirtual { get; init; }
}
