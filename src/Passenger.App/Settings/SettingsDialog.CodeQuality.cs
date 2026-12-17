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
        (s => s.EslintPackage, (s, v) => s with { EslintPackage = v }), (s => s.EslintFiles, (s, v) => s with { EslintFiles = v }),
        (nameof(AppSettings.Eslint), nameof(AppSettings.EslintPackage), nameof(AppSettings.EslintFiles)));

    private void AddPrettier() => AddTool(PrettierPage, "Prettier", SettingsWords.PrettierWords, SettingsWords.PrettierConfigurationNote, SettingsWords.PrettierPackageLabel,
        "…/node_modules/prettier", AppSettings.DefaultPrettierFiles, (s => s.Prettier, (s, v) => s with { Prettier = v }),
        (s => s.PrettierPackage, (s, v) => s with { PrettierPackage = v }), (s => s.PrettierFiles, (s, v) => s with { PrettierFiles = v }),
        (nameof(AppSettings.Prettier), nameof(AppSettings.PrettierPackage), nameof(AppSettings.PrettierFiles)));

    /// <summary>A tool's first rows on its page: how it is configured, the package a Manual one names (greyed otherwise, saying
    /// why), and the files it works on, its default where none are written; each read and set through its pair, each the
    /// setting <paramref name="properties"/> names.</summary>
    private void AddTool(string page, string tool, Words named, Words note, Words packageLabel, string packagePlaceholder, string defaultFiles,
        (Func<AppSettings, ToolConfiguration> Get, Func<AppSettings, ToolConfiguration, AppSettings> Set) configuration,
        (Func<AppSettings, string?> Get, Func<AppSettings, string?, AppSettings> Set) package,
        (Func<AppSettings, string> Get, Func<AppSettings, string, AppSettings> Set) files, (string Configuration, string Package, string Files) properties)
    {
        Add(page, SettingsWords.ToolConfigurationLabel, () => Configuration(tool, configuration.Get(Working), v => Change(s => configuration.Set(s, v))),
            SettingsWords.ToolConfigurationWords(named), note, property: properties.Configuration);
        Add(page, packageLabel, () => Following(packageLabel,
                Text(package.Get(Working) ?? string.Empty, packagePlaceholder, text => Change(s => package.Set(s, text.Length == 0 ? null : text))),
                new SettingWhen(s => configuration.Get(s) == ToolConfiguration.Manual, SettingsWords.ToolPackageNotManual(tool))),
            SettingsWords.ToolPackageWords(named), property: properties.Package);
        Add(page, SettingsWords.ToolFilesLabel, () => Text(files.Get(Working), defaultFiles, text => Change(s => files.Set(s, text.Length == 0 ? defaultFiles : text))),
            SettingsWords.ToolFilesWords(named), SettingsWords.ToolFilesNote, property: properties.Files);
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

    private static TextBox Text(string text, string placeholder, Action<string> changed)
    {
        TextBox box = new() { Text = text, PlaceholderText = placeholder, MaxWidth = OptionRow.EditorWidth, VerticalAlignment = VerticalAlignment.Center };
        TypedText.Hear(box, () => changed((box.Text ?? string.Empty).Trim()));
        return box;
    }
}
