using Passenger.Core;

namespace Passenger.App;

/// <summary>A language whose script no installed font draws (<see cref="ScriptFonts"/>): the banner over the editors says so
/// in English, which draws whatever the language, with the command that installs a font for it to copy, for as long as
/// the language is in force.</summary>
public partial class MainWindow
{
    private CopyButton? fontCommand;

    [VerbatimWords("the banner's links where a language's own script draws as boxes, in English as the banner is")]
    private void AddScriptFont()
    {
        fontCommand = FontBanner.Copy(Words.Verbatim("Copy Command"), Words.Verbatim("Copied"));
        EventHandler changed = (_, _) => ShowScriptFont();
        UiLanguage.Changed += changed;
        Closed += (_, _) => UiLanguage.Changed -= changed;
        ShowScriptFont();
    }

    /// <summary>The banner saying why the language in force draws as boxes, with its command to copy; hidden where it draws.</summary>
    private void ShowScriptFont()
    {
        LinuxFonts.Lack? lack = ScriptFonts.Lacking(UiLanguage.InForce);
        fontCommand!.Text = lack?.Command;
        fontCommand.IsVisible = lack?.Command is not null;
        FontBanner.Say(lack is null ? null : Words.Verbatim(lack.Said));
    }
}
