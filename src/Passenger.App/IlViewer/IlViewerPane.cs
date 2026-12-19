using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Text;

namespace Passenger.App.IlViewer;

/// <summary>The last build's IL and low-level C# of the file shown, saying over them where the file changed since that
/// build and offering Build where there is none; an opcode's help shows in the documentation card every editor's
/// documentation shows in, under the pointer's line, and the caret's on Quick Documentation, told a screen reader too.</summary>
internal sealed class IlViewerPane : UserControl
{
    private readonly CodeEditor output = new()
    {
        Name = "IlViewerOutput",
        IsReadOnly = true,
        ReadOnlyWhy = Refusals.OnlyToRead(KeyWords.Of(Avalonia.Input.Key.Escape)),
        ShowErrorStripe = false,
        LineNumbers = LineNumbering.Off,
        FontSize = TypeRamp.Code,
    };
    private readonly Segments<CompiledView> modes = new();
    private readonly EmptyState empty = new();
    private readonly TextBlock source = new()
    {
        Classes = { StyleClasses.Caption },
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Banner stale = Banner.Wrapping();

    /// <summary>The layer the documentation card is placed on over the code, as a diff window's is.</summary>
    private readonly Canvas cards = new() { ClipToBounds = false };
    private readonly CSharp.CodeAssist assist;
    private CompiledSource? compiled;
    private TextRange? highlighted;

    public IlViewerPane(CSharp.CodeAssist assist, Action changeMode, Action<string> request, Action<CompiledSymbol> navigate)
    {
        this.assist = assist;
        ShownWords.Set(output, AutomationProperties.NameProperty, IlWords.CompiledCode);
        assist.CardsIn(output, cards, Opcode);
        output.HoverEnded += (_, _) => output.SetUsageHighlights([]);
        output.ScrollChanged += (_, _) => output.SetUsageHighlights([]);
        output.LinkClicked += (_, link) =>
        {
            if (link.Target is CompiledSymbol symbol)
            {
                navigate(symbol);
            }
        };
        modes.Add(CompiledView.Il, IlWords.Il, "IlViewerIl");
        modes.Add(CompiledView.LowLevelCSharp, IlWords.LowLevelCSharp, "IlViewerCSharp");
        modes.Choice = CompiledView.Il;
        modes.Chosen += (_, _) => changeMode();
        Button reload = ToolButtons.Of(AppActions.IlViewerRefresh, IconKeys.Rerun, ActionTitles.IlViewerRefresh, request);
        stale.Link(ActionTitles.Build, () => request(AppActions.Build));
        stale.Say(null);
        empty.ActionRequested += (_, action) => request(action);
        ToolFlow bar = new()
        {
            Margin = new Thickness(Gaps.Small, Gaps.Hair),
            Spacing = Gaps.Small,
            Children = { modes, reload, source },
        };
        ToolFlow.SetFills(source, new ToolLayout.Fills(60));
        Content = new DockPanel
        {
            Children = { ToolBars.OverEditor(bar), stale, new Grid { Children = { output, empty, cards } } },
        };
    }

    public CompiledView Mode => modes.Choice;

    /// <summary>Whether it takes an action its keys ran while it has them: Quick Documentation, the caret's opcode's help.</summary>
    public bool Takes(string action)
    {
        if (action != AppActions.QuickDocumentation || !output.IsKeyboardFocusWithin)
        {
            return false;
        }
        assist.CardAtCaret(output, cards, Opcode);
        return true;
    }

    /// <summary>Says over the code that it is of a build before the file's last change, as the build's file differs from the
    /// one on disk or <paramref name="edited"/> since.</summary>
    public void ShowStale(bool edited) => stale.Say(compiled is { } shown && (shown.Stale || edited) ? IlWords.Stale : null);

    private IReadOnlyList<TextLink> LinksOn(TextSnapshot text, int line)
    {
        if (compiled?.Links is not { Length: > 0 } links)
        {
            return [];
        }
        LineSpan row = text.GetLine(line);
        ReadOnlySpan<TextLink> all = links;
        int start = Sorted.FirstAtOrAfter(all, static link => link.Range.Start, row.Start);
        int end = Sorted.FirstAtOrAfter(all, static link => link.Range.Start, row.End);
        return new ArraySegment<TextLink>(links, start, end - start);
    }

    public void Say(Words message, string? file = null) => Render(file, message);

    public void Show(CompiledRequest request, CompiledSource result) =>
        Render(Path.GetFileName(request.Source), result.Message, result, $"{request.Source}\n{request.Assembly}");

    private void Render(string? caption, Words? message, CompiledSource? result = null, string? captionTip = null)
    {
        output.SetUsageHighlights([]);
        highlighted = null;
        compiled = message is null ? result : null;
        bool hasCode = compiled is not null;
        source.Text = caption;
        source.IsVisible = caption is not null;
        ShownWords.Set(source, ToolTip.TipProperty, hasCode && (captionTip ?? caption) is { } tip ? Words.Verbatim(tip) : null);
        empty.Say(message);
        empty.Offer(result?.Unbuilt == true ? AppActions.Build : null, ActionTitles.Build);
        empty.IsVisible = !hasCode;
        stale.Say(null);
        output.IsVisible = hasCode;

        (output.Highlighter as IDisposable)?.Dispose();
        TextDocument document = new(compiled?.Text ?? string.Empty);
        output.Document = document;
        output.Links = compiled?.Links is { Length: > 0 } ? LinksOn : null;
        Language language = hasCode && Mode == CompiledView.LowLevelCSharp ? Language.CSharp : Language.PlainText;
        output.Highlighter = compiled?.Colours ?? Highlighters.For(language, document);
    }

    public void FollowCaret(TextPosition? caret) => Highlight(caret is { } at ? compiled?.RangeAt(at) : null);

    private void Highlight(TextRange? found)
    {
        if (found == highlighted)
        {
            return;
        }
        highlighted = found;
        if (found is { } range)
        {
            output.SetHighlights([range], 0);
            output.GoTo(output.Document.Snapshot.GetPosition(range.Start));
        }
        else
        {
            output.SetHighlights([], -1);
        }
    }

    /// <summary>An instruction's opcode's help on the documentation card: its name as code, what it does and what it takes from
    /// the stack and gives it, the instruction marked in the code; nothing for an offset in no instruction.</summary>
    private void Opcode(int offset, CSharp.IHoverCard card)
    {
        if (output.Highlighter is not InstructionColours colours || colours.At(offset) is not { } instruction)
        {
            return;
        }
        OpcodeHelp opcode = instruction.Opcode;
        output.SetUsageHighlights([new UsageHighlight(instruction.Range, IsWrite: false)]);
        card.AddCode(Words.Code(opcode.Name));
        if (!opcode.Description.IsEmpty)
        {
            card.AddText(opcode.Description);
        }
        card.AddText(opcode.Detail);
    }
}
