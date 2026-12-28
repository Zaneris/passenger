namespace Passenger.WindowsForms;

/// <summary>What stands off Windows for NUnit's [Apartment] in an app's tests, whose build puts it there: a test that asks for a thread of one apartment is run as any other, as an
/// app's forms are the same on every thread here, where NUnit would skip it.</summary>
[AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
public sealed class TestApartmentAttribute(ApartmentState apartmentState) : Attribute
{
    public ApartmentState State { get; } = apartmentState;
}
