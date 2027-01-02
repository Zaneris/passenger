using System.Reflection;
using Avalonia;
using Avalonia.Platform;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>What stands in for the system's dark or light where <c>PASSENGER_SYSTEM_THEME</c> names one, as the platform's
/// settings say it, the rest of them the platform's own: so whatever follows the system (the theme set to, a window's
/// frame, a XAML preview) hears it as the system's word, which nothing here changes. Without the variable nothing stands
/// there, and the system is heard itself.</summary>
public static class SystemTheme
{
    /// <summary>Names the system's theme in its place, <c>dark</c> or <c>light</c>; a malformed value is fatal as the IDE
    /// starts.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_SYSTEM_THEME";

    private static Answered? answered;

    /// <summary>Whether the variable names dark in the system's place; null where it names nothing.</summary>
    public static bool? NamedDark => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } value ? ParseDark(value) : null;

    /// <summary>Reads the variable's word, <c>dark</c> or <c>light</c>; throws <see cref="FormatException"/> on any other.</summary>
    [VerbatimWords("a stand-in variable's value refused as Passenger starts, read in English by the developer or test run that set it")]
    public static bool ParseDark(string value) => value.Trim() switch
    {
        "dark" => true,
        "light" => false,
        _ => throw new FormatException($"{Variable} takes dark or light, not '{value}'"),
    };

    /// <summary>The builder, its platform's settings answered for as the variable names, before its application first asks them.</summary>
    public static AppBuilder WithSystemTheme(this AppBuilder builder) => builder.AfterPlatformServicesSetup(_ =>
    {
        if (NamedDark is not { } dark)
        {
            return;
        }
        bool stands = PlatformServices.Stand(typeof(IPlatformSettings), found =>
        {
            IPlatformSettings over = DispatchProxy.Create<IPlatformSettings, Answered>();
            answered = (Answered)over;
            answered.Answer((IPlatformSettings)found, dark);
            return over;
        });
        if (!stands)
        {
            IdeErrors.Write($"{Variable} stands in for nothing: Avalonia keeps its platform's settings another way now");
        }
    });

    /// <summary>Has the system turn dark or light until the scope ends, everything that follows it told at once: for a test,
    /// whose run names the variable.</summary>
    [VerbatimWords("a test's own mistake, read in English by its developer")]
    public static IDisposable StandIn(bool dark)
    {
        UiThread.Check();
        Answered system = answered ?? throw new InvalidOperationException($"Nothing stands in for the system's theme here: {Variable} named none as the platform started");
        bool before = system.Dark;
        system.Turn(dark);
        return new Ending(() => system.Turn(before));
    }

    /// <summary>The platform's settings with another word for dark or light, told to whoever follows them as it turns.</summary>
    internal class Answered : DispatchProxy
    {
        private IPlatformSettings? system;
        private EventHandler<PlatformColorValues>? changed;

        public bool Dark { get; private set; }

        private PlatformColorValues Colours => system!.GetColorValues() with { ThemeVariant = Dark ? PlatformThemeVariant.Dark : PlatformThemeVariant.Light };

        public void Answer(IPlatformSettings found, bool dark)
        {
            system = found;
            Dark = dark;
            // An accent changed in the system is told as before, beside this word.
            found.ColorValuesChanged += (_, _) => Tell();
        }

        public void Turn(bool dark)
        {
            if (dark != Dark)
            {
                Dark = dark;
                Tell();
            }
        }

        private void Tell() => changed?.Invoke(this, Colours);

        protected override object? Invoke(MethodInfo? asked, object?[]? with)
        {
            switch (asked!.Name)
            {
                case nameof(IPlatformSettings.GetColorValues):
                    return Colours;
                case $"add_{nameof(IPlatformSettings.ColorValuesChanged)}":
                    changed += (EventHandler<PlatformColorValues>?)with![0];
                    return null;
                case $"remove_{nameof(IPlatformSettings.ColorValuesChanged)}":
                    changed -= (EventHandler<PlatformColorValues>?)with![0];
                    return null;
                default:
                    return asked.Invoke(system, BindingFlags.DoNotWrapExceptions, null, with, null);
            }
        }
    }
}
