// What the compiler and the shared sources' attributes ask for by name, which .NET has and .NET Framework lacks.

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit;

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class RequiredMemberAttribute : Attribute;

    [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
    internal sealed class CompilerFeatureRequiredAttribute(string featureName) : Attribute
    {
        public string FeatureName { get; } = featureName;
    }
}

namespace System.Diagnostics.CodeAnalysis
{
    [AttributeUsage(AttributeTargets.All)]
    internal sealed class SetsRequiredMembersAttribute : Attribute;

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class NotNullWhenAttribute(bool returnValue) : Attribute
    {
        public bool ReturnValue { get; } = returnValue;
    }

    [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
    internal sealed class NotNullIfNotNullAttribute(string parameterName) : Attribute
    {
        public string ParameterName { get; } = parameterName;
    }
}

namespace System.Text.RegularExpressions
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class GeneratedRegexAttribute(string pattern) : Attribute
    {
        public string Pattern { get; } = pattern;
    }
}

namespace System.Text.Json
{
    internal enum JsonKnownNamingPolicy
    {
        CamelCase,
    }
}

namespace System.Text.Json.Serialization
{
    internal enum JsonIgnoreCondition
    {
        WhenWritingNull,
    }

    internal sealed class JsonStringEnumConverter<T>;

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class JsonIgnoreAttribute : Attribute;

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class JsonConverterAttribute(Type converterType) : Attribute
    {
        public Type ConverterType { get; } = converterType;
    }

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class JsonSourceGenerationOptionsAttribute : Attribute
    {
        public JsonIgnoreCondition DefaultIgnoreCondition { get; set; }

        public JsonKnownNamingPolicy PropertyNamingPolicy { get; set; }
    }

    [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
    internal sealed class JsonSerializableAttribute(Type type) : Attribute
    {
        public Type Type { get; } = type;
    }
}

namespace System.Runtime.Versioning
{
    [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
    internal sealed class SupportedOSPlatformAttribute(string platformName) : Attribute
    {
        public string PlatformName { get; } = platformName;
    }
}

namespace System.Runtime.InteropServices
{
    internal enum StringMarshalling
    {
        Utf16,
    }

    /// <summary>A C call .NET's compiler generates; here each has its other half beside it, an old import of the same function.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class LibraryImportAttribute(string libraryName) : Attribute
    {
        public string LibraryName { get; } = libraryName;

        public string? EntryPoint { get; set; }

        public bool SetLastError { get; set; }

        public StringMarshalling StringMarshalling { get; set; }
    }
}
