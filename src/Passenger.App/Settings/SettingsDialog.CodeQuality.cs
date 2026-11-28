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

    private void AddCodeQualityTools()
    {
        TextBox eslintPackage = Text(Working.EslintPackage ?? string.Empty, "…/node_modules/eslint", Working.Eslint == ToolConfiguration.Manual,
            text => Change(s => s with { EslintPackage = text.Length == 0 ? null : text }));
        Add(EslintPage, SettingsWords.ToolConfigurationLabel, Configuration("ESLint", Working.Eslint, v =>
        {
            Change(s => s with { Eslint = v });
            eslintPackage.IsEnabled = v == ToolConfiguration.Manual;
        }), SettingsWords.ToolConfigurationWords(SettingsWords.EslintWords), SettingsWords.EslintConfigurationNote);
        Add(EslintPage, SettingsWords.EslintPackageLabel, eslintPackage, SettingsWords.ToolPackageWords(SettingsWords.EslintWords));
        Add(EslintPage, SettingsWords.ToolFilesLabel, Text(Working.EslintFiles, AppSettings.DefaultEslintFiles, true,
            text => Change(s => s with { EslintFiles = text.Length == 0 ? AppSettings.DefaultEslintFiles : text })),
            SettingsWords.ToolFilesWords(SettingsWords.EslintWords), SettingsWords.ToolFilesNote);
        Add(Declared.EslintFixOnSave);

        TextBox prettierPackage = Text(Working.PrettierPackage ?? string.Empty, "…/node_modules/prettier", Working.Prettier == ToolConfiguration.Manual,
            text => Change(s => s with { PrettierPackage = text.Length == 0 ? null : text }));
        Add(PrettierPage, SettingsWords.ToolConfigurationLabel, Configuration("Prettier", Working.Prettier, v =>
        {
            Change(s => s with { Prettier = v });
            prettierPackage.IsEnabled = v == ToolConfiguration.Manual;
        }), SettingsWords.ToolConfigurationWords(SettingsWords.PrettierWords), SettingsWords.PrettierConfigurationNote);
        Add(PrettierPage, SettingsWords.PrettierPackageLabel, prettierPackage, SettingsWords.ToolPackageWords(SettingsWords.PrettierWords));
        Add(PrettierPage, SettingsWords.ToolFilesLabel, Text(Working.PrettierFiles, AppSettings.DefaultPrettierFiles, true,
            text => Change(s => s with { PrettierFiles = text.Length == 0 ? AppSettings.DefaultPrettierFiles : text })),
            SettingsWords.ToolFilesWords(SettingsWords.PrettierWords), SettingsWords.ToolFilesNote);
        Add(Declared.PrettierOnReformat);
        Add(Declared.PrettierOnSave);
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
