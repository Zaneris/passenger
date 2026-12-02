namespace Passenger;

/// <summary>The attribute <see cref="Analyzers.WordsAttributes"/> gives every other compilation, here for Core's English
/// helpers compiled in (Plural, Numbers), whose marks the rules read in the compilations that call them.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class EnglishOnlyAttribute(string instead) : Attribute
{
    /// <summary>What says the same in each reader's language.</summary>
    public string Instead { get; } = instead;
}
