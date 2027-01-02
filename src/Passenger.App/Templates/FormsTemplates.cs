using Passenger.Core;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App.Templates;

/// <summary>What New Project asks of a Windows Forms template beside the template's own options: whether its project is for macOS
/// and Linux too, as it is unless the person says no. An app then references the package it runs with there
/// (<see cref="FormsPackage"/>), and any of them says that it is built on every system. Written into the project dotnet new made.</summary>
public static class FormsTemplates
{
    /// <summary>The option's name; no template has one of it.</summary>
    public const string Elsewhere = "passenger-elsewhere";

    public static bool Is(IReadOnlyList<string> classifications) => classifications.Contains("WinForms", StringComparer.OrdinalIgnoreCase);

    /// <summary>A Windows Forms template with the question after its own.</summary>
    public static TemplateVariant Asking(TemplateVariant variant) => variant with
    {
        Options =
        [
            .. variant.Options,
            new TemplateOption(Elsewhere, Elsewhere, Elsewhere, null, TemplateOptionKind.Bool, "true", [], Inverted: false, Required: false, EnabledWhen: null)
            {
                Picked = true, Passengers = true, Worded = TemplateWords.FormsElsewhere,
            },
        ],
    };

    /// <summary>Why the question can't be answered yes: an app for a .NET the package doesn't serve; null where it can.</summary>
    public static Words? WhyNot(TemplateOption option, TemplateVariant variant, string? framework) =>
        option.Name == Elsewhere && IsApp(variant) && framework is not null && !FormsPackage.Serves(framework) ? TemplateWords.FormsElsewhereServes(package: FormsPackage.Id, oldest: FormsPackage.Oldest, newest: FormsPackage.Newest) : null;

    /// <summary>Has a project be for macOS and Linux too: null once written, else why not.</summary>
    public static Words? Write(string project, TemplateVariant variant) =>
        (IsApp(variant) ? ProjectEdits.AddPackage(project, FormsPackage.Id, FormsPackage.Version) : null) ?? ProjectEdits.SetProperty(project, MSBuildNames.EnableWindowsTargeting, "true");

    /// <summary>Whether it makes a program rather than a library of controls.</summary>
    public static bool IsApp(TemplateVariant variant) => variant.OutputType is { } type && type.EndsWith("Exe", StringComparison.OrdinalIgnoreCase);
}
