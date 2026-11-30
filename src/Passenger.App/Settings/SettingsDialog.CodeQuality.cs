using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>The ESLint and Prettier pages: each tool Disabled, Automatic (the project's own package, found from each
/// file's folder up) or Manual (a package named here), the files it works on as a glob, and what it does on save and on
/// Reformat Code.</summary>
public sealed partial class SettingsDialog
{
    /// <summary>The names of <see cref="ToolConfiguration"/>'s choices, in its order, for a tool.</summary>
    public static Words[] ConfigurationChoices(string tool) =>
        [SettingsWords.ToolDisabledChoice(tool), SettingsWords.ToolAutomaticChoice(tool), SettingsWords.ToolManualChoice(tool)];

    private void AddEslint() => AddTool(EslintPage, "ESLint", SettingsWords.EslintWords, SettingsWords.EslintConfigurationNote, SettingsWords.EslintPackageLabel,
        "…/node_modules/eslint", AppSettings.DefaultEslintFiles, (s => s.Eslint, (s, v) => s with { Eslint = v }),
        (s => s.EslintPackage, (s, v) => s with { EslintPackage = v }), (s => s.EslintFiles, (s, v) => s with { EslintFiles = v }));

    private void AddPrettier() => AddTool(PrettierPage, "Prettier", SettingsWords.PrettierWords, SettingsWords.PrettierConfigurationNote, SettingsWords.PrettierPackageLabel,
        "…/node_modules/prettier", AppSettings.DefaultPrettierFiles, (s => s.Prettier, (s, v) => s with { Prettier = v }),
        (s => s.PrettierPackage, (s, v) => s with { PrettierPackage = v }), (s => s.PrettierFiles, (s, v) => s with { PrettierFiles = v }));

    /// <summary>A tool's first rows on its page: how it is configured, the package a Manual one names (greyed otherwise), and
    /// the files it works on, its default where none are written; each read and set through its pair.</summary>
    private void AddTool(string page, string tool, Words named, Words note, Words packageLabel, string packagePlaceholder, string defaultFiles,
        (Func<AppSettings, ToolConfiguration> Get, Func<AppSettings, ToolConfiguration, AppSettings> Set) configuration,
        (Func<AppSettings, string?> Get, Func<AppSettings, string?, AppSettings> Set) package,
        (Func<AppSettings, string> Get, Func<AppSettings, string, AppSettings> Set) files)
    {
        TextBox packageBox = Text(package.Get(Working) ?? string.Empty, packagePlaceholder, configuration.Get(Working) == ToolConfiguration.Manual,
            text => Change(s => package.Set(s, text.Length == 0 ? null : text)));
        Add(page, SettingsWords.ToolConfigurationLabel, Configuration(tool, configuration.Get(Working), v =>
        {
            Change(s => configuration.Set(s, v));
            packageBox.IsEnabled = v == ToolConfiguration.Manual;
        }), SettingsWords.ToolConfigurationWords(named), note);
        Add(page, packageLabel, packageBox, SettingsWords.ToolPackageWords(named));
        Add(page, SettingsWords.ToolFilesLabel, Text(files.Get(Working), defaultFiles, true, text => Change(s => files.Set(s, text.Length == 0 ? defaultFiles : text))),
            SettingsWords.ToolFilesWords(named), SettingsWords.ToolFilesNote);
    }

    /// <summary>The three radio buttons for how a tool is configured.</summary>
    private static StackPanel Configuration(string tool, ToolConfiguration now, Action<ToolConfiguration> changed)
    {
        StackPanel choices = new() { Spacing = Gaps.Tight };
        Words[] names = ConfigurationChoices(tool);
        foreach (ToolConfiguration choice in Enum.GetValues<ToolConfiguration>())
        {
            RadioButton radio = new() { [ShownWords.ContentProperty] = names[(int)choice], GroupName = $"{tool}Configuration", IsChecked = now == choice };
            radio.IsCheckedChanged += (_, _) =>
            {
                if (radio.IsChecked == true)
                {
                    changed(choice);
                }
            };
            choices.Children.Add(radio);
        }
        return choices;
    }

    private static TextBox Text(string text, string placeholder, bool enabled, Action<string> changed)
    {
        TextBox box = new() { Text = text, PlaceholderText = placeholder, MaxWidth = OptionRow.EditorWidth, IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Center };
        TypedText.Hear(box, () => changed((box.Text ?? string.Empty).Trim()));
        return box;
    }
}
