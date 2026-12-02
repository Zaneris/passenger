using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A button that puts words on the clipboard for the person to paste elsewhere (Copy Command beside a refusal that
/// leaves the person a command to run, each agent's setup in Settings), then says Copied until what it copies changes or
/// another button of its group copies, when it says its own words again. UiRulesTests fails one built by hand.</summary>
public sealed class CopyButton : Button
{
    private readonly Words label;
    private readonly Words done;
    private readonly List<CopyButton>? group;
    private string? text;

    /// <param name="label">What the button says until it copies.</param>
    /// <param name="group">The buttons copying beside it, of which only the last to copy says Copied; it joins them.</param>
    /// <param name="done">What it says once it has copied, for Copied in the person's language.</param>
    public CopyButton(Words label, List<CopyButton>? group = null, Words? done = null)
    {
        this.label = label;
        this.done = done ?? SharedWords.CopyDone;
        this.group = group;
        ShownWords.Set(this, ContentProperty, label);
        group?.Add(this);
        Click += (_, _) => IdeErrors.Observe(CopyAsync());
    }

    /// <summary>Styled as the Button it is.</summary>
    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>What a press copies, null for nothing; set anew, the button says its own words again.</summary>
    public string? Text
    {
        get => text;
        set
        {
            text = value;
            ShownWords.Set(this, ContentProperty, label);
        }
    }

    private async Task CopyAsync()
    {
        if (text is not { } copied)
        {
            return;
        }
        await ClipboardText.CopyAsync(this, copied);
        foreach (CopyButton other in group ?? [])
        {
            ShownWords.Set(other, ContentProperty, other.label);
        }
        ShownWords.Set(this, ContentProperty, done);
    }
}
