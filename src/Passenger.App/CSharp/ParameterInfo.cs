using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>A language's own Parameter Info, asked before its server's.</summary>
internal interface IOwnSignatures
{
    /// <summary>The signature of the call an offset of a file is in, <see cref="OwnSignature.None"/> where there is no call
    /// to show; null where the language passes it to its server.</summary>
    Task<OwnSignature?> SignAsync(OpenDocument document, int offset, CancellationToken cancel);
}

/// <summary>A call's signature as a language's own reading gives it: its code, the parameter the caret's argument fills
/// (-1 where it fills none), and the words under it.</summary>
internal sealed record OwnSignature(string Code, Languages.Language? Language, int Parameter, IReadOnlyList<Words> Below)
{
    /// <summary>No call to show.</summary>
    public static OwnSignature None { get; } = new(string.Empty, null, -1, []);
}

/// <summary>A language whose files hold code another language's server answers (a XAML page's x:Code, C#), asked before
/// the file's own server.</summary>
internal interface IServedSignatures
{
    /// <summary>The C# signatures of the call an offset of a file is in, as the server answers them; null where the file is
    /// none this answers for, a null answer where the offset is in no code it serves or no call, or unless
    /// <paramref name="asked"/> for by the person, among the statements of a lambda in the call's arguments.</summary>
    Task<SignatureHelp?>? SignaturesAsync(OpenDocument document, int offset, bool asked, CancellationToken cancel);
}

/// <summary>Parameter Info: the card over or under the caret's line, never on it (<see cref="SignatureCard"/>), of the
/// signature of the call it is in, the parameter the caret's argument fills strong in it, and that parameter's
/// documentation (else the signature's first paragraph), shown after an opening bracket or a comma, following the caret moved through the
/// call or out of a call closed inside it, and gone after the closing bracket or once the caret leaves it, or in C# is among the statements of
/// a lambda in its arguments, where only the person's own ask shows it; a language's own (<see cref="Own"/>) first where
/// it has one, and C# a server answers in another language's file (<see cref="Served"/>) before that file's own server. Where the server says which overloads the arguments so far still fit (C#'s), every overload shows, the
/// parameter strong in each that fits, the rest set back; beside the completion list the chosen one alone (<see cref="ListShown"/>). A screen reader is told the
/// signature as it shows, then the parameter the caret is at as it moves to another.</summary>
internal sealed class ParameterInfo
{
    private readonly AssistContext context;
    private readonly PopupPlacement popups;
    private readonly SignatureCard card;
    private CancellationTokenSource? signing;

    /// <summary>Whether the person asked for the card by its action, not by a bracket or a comma they typed.</summary>
    private bool asked;

    /// <summary>The place last asked about, in the text it was asked in, so a caret come to rest there asks nothing twice.</summary>
    private (TextSnapshot Text, int Caret)? asking;

    /// <summary>The signature and the parameter a screen reader was last told, until the card goes; a language's own card's
    /// words in place of the signature.</summary>
    private (string Signature, string? Parameter)? told;

    /// <summary>The card asked for again once the caret moved through the call rests a moment.</summary>
    private readonly Debounce following;

    /// <summary>The line the card was last placed at, and the parameter a language's own card last marked: an answer the
    /// same on that line leaves the card as it stands.</summary>
    private int placedAt = -1;
    private int ownParameter = -1;

    /// <summary>Every overload shown again once the completion list has been gone a moment, so a list that comes with each
    /// name of an argument moves nothing between them.</summary>
    private readonly Debounce widening;

    /// <summary>Whether the completion list shows, whether the card stands for it as one overload alone, and the caret the card
    /// was last placed at.</summary>
    private bool listShown;
    private bool alone;
    private int placedFrom;

    public ParameterInfo(AssistContext context, PopupPlacement popups)
    {
        this.context = context;
        this.popups = popups;
        card = new SignatureCard(ActionTitles.ParameterInfo, context.Browse);
        popups.Add(card, () => Hide(cancel: false));
        popups.GivesWayAtLine(card);
        following = new Debounce(TimeSpan.FromMilliseconds(100), () => card.IsVisible && asking != (context.Editor.Document.Snapshot, context.Caret) ? Show(asked) : Task.CompletedTask);
        widening = new Debounce(Editors.TypingPauses.Overloads, () =>
        {
            Redraw();
            return Task.CompletedTask;
        });
    }

    /// <summary>The completion list opened, or closed: while it shows, a call's overloads give way to the one that fits
    /// best, or the one stepped to, with which of them it is, so code is left to read round the line.</summary>
    public void ListShown(bool shown)
    {
        listShown = shown;
        if (shown)
        {
            widening.Stop();
            Redraw();
        }
        else if (alone)
        {
            widening.Restart();
        }
    }

    /// <summary>The card of several overloads drawn again where it stands, every one of them or one alone, unless it is so
    /// already.</summary>
    private void Redraw()
    {
        if (Steps && alone != listShown)
        {
            card.MinWidth = 0;
            Draw(chosen, shownIn);
            popups.Place(card, Math.Min(placedFrom, context.Editor.Document.Snapshot.Length), above: true);
        }
    }

    /// <summary>The caret moved while the card shows, alone or with the text (a named argument typed or chosen from the
    /// list, a comma taken back, a paste): once it rests the card follows it to the parameter it is at, or goes once it
    /// is out of the call. A bracket or comma typed asks at once (<see cref="AfterTyped"/>).</summary>
    public void CaretMoved()
    {
        if (card.IsVisible)
        {
            following.Restart();
        }
    }

    public bool IsVisible => card.IsVisible;

    /// <summary>The language that answers before the server, for the files it takes.</summary>
    public IOwnSignatures? Own { get; set; }

    /// <summary>The language whose files hold C# a server answers, asked after <see cref="Own"/>, before the file's server.</summary>
    public IReadOnlyList<IServedSignatures> Served { get; set; } = [];

    /// <summary>What the card says, while it shows.</summary>
    public string? Text => card.IsVisible ? card.Text : null;

    /// <summary>The card while it shows.</summary>
    public Avalonia.Controls.Border? Card => card.IsVisible ? card : null;

    /// <summary>The card shown after a call's bracket or comma just typed, and gone after the statement's end; a closing
    /// bracket typed while it shows asks again, so it follows to the call the caret is still in, or goes where it is in none.</summary>
    public void AfterTyped(char last)
    {
        if (last is '(' or ',' || (last == ')' && card.IsVisible))
        {
            IdeErrors.Observe(Show(asked: false));
        }
        else if (last is ')' or ';')
        {
            Hide();
        }
    }

    /// <summary>The card gone, and the signature still coming with it unless only the card is let go (Escape's).</summary>
    public void Hide(bool cancel = true)
    {
        if (cancel)
        {
            signing?.Cancel();
        }
        following.Stop();
        widening.Stop();
        alone = false;
        card.IsVisible = false;
        card.MinWidth = 0;
        told = null;
        answer = null;
        asking = null;
        chosen = -1;
        stepped = false;
    }

    /// <summary>The card of the call the caret is in, <paramref name="asked"/> for by the person or as they type.</summary>
    public async Task Show(bool asked)
    {
        this.asked = asked;
        using (BackgroundWork.Scope())
        {
            await ShowCore(asked);
        }
    }

    private async Task ShowCore(bool asked)
    {
        int caret = context.Caret;
        TextDocument document = context.Editor.Document;
        asking = (document.Snapshot, caret);
        if (Own is { } own && context.Editors.Active is { } shown)
        {
            signing?.Cancel();
            CancellationTokenSource waiting = new();
            signing = waiting;
            OwnSignature? signed;
            try
            {
                signed = await own.SignAsync(shown, caret, waiting.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            if (waiting.IsCancellationRequested || context.Editor.Document != document)
            {
                return;
            }
            if (signed is not null)
            {
                answer = null;
                // The same signature at the same parameter on the same line: the card stands as it is, where it is.
                if (card.IsVisible && signed.Code.Length > 0 && told?.Signature == Said(signed) && ownParameter == signed.Parameter && placedAt == LineOf(caret))
                {
                    return;
                }
                card.IsVisible = signed.Code.Length > 0;
                if (card.IsVisible)
                {
                    ownParameter = signed.Parameter;
                    placedAt = LineOf(caret);
                    card.MinWidth = 0;
                    card.Clear();
                    card.AddOverload(signed.Code, null, signed.Language, fits: true, signed.Parameter);
                    if (signed.Below.Count > 0)
                    {
                        card.Below();
                    }
                    foreach (Words words in signed.Below)
                    {
                        card.AddText(words.Shown);
                    }
                    popups.Place(card, caret, above: true);
                    Tell(Said(signed), null, null);
                }
                else
                {
                    told = null;
                }
                return;
            }
        }
        CancellationTokenSource cancel = new();
        Task<SignatureHelp?>? served = context.Editors.Active is { } active ? Served.Select(s => s.SignaturesAsync(active, caret, asked, cancel.Token)).FirstOrDefault(s => s is not null) : null;
        LspDocument? lsp = context.Current?.Lsp;
        if (served is null && lsp is null)
        {
            return;
        }
        signing?.Cancel();
        signing = cancel;
        try
        {
            SignatureHelp? help = await (served ?? lsp!.SignatureHelpAsync(caret, asked, cancel.Token));
            // A late answer is for a call the caret has left, or a file no longer shown.
            if (cancel.IsCancellationRequested || context.Editor.Document != document)
            {
                return;
            }
            if (help is null || help.Signatures.Count == 0)
            {
                card.IsVisible = false;
                told = null;
                answer = null;
                return;
            }
            // The overload stepped to stays chosen while the call's overloads are the same.
            stepped &= answer is { } before && before.Signatures.Select(s => s.Label).SequenceEqual(help.Signatures.Select(s => s.Label));
            int overload = stepped ? chosen : Math.Clamp(help.ActiveSignature ?? 0, 0, help.Signatures.Count - 1);
            // The same answer on the same line: the card stands as it is, where it is, as the argument is typed.
            if (card.IsVisible && overload == chosen && placedAt == LineOf(caret) && answer is { } standing && Same(standing, help))
            {
                answer = help;
                return;
            }
            answer = help;
            placedAt = LineOf(caret);
            if (!stepped)
            {
                card.MinWidth = 0;
            }
            Draw(overload, served is not null ? Languages.Language.CSharp : context.Editors.Active is { } file && file.Text == document ? file.Language : null);
            placedFrom = caret;
            popups.Place(card, caret, above: true);
        }
        catch (OperationCanceledException)
        {
            // The caret left the call, or asked again.
        }
        catch (LanguageServerFailed)
        {
            // No signature shown; the next bracket or comma asks again.
        }
    }

    /// <summary>The line an offset is on, of the text as it is now.</summary>
    private int LineOf(int offset)
    {
        TextSnapshot text = context.Editor.Document.Snapshot;
        return text.GetLineFromOffset(Math.Clamp(offset, 0, text.Length));
    }

    /// <summary>Whether two answers show the same card: the same overloads, each fitting or not and at the same parameter.</summary>
    private static bool Same(SignatureHelp one, SignatureHelp other) =>
        one.ActiveSignature == other.ActiveSignature && one.ActiveParameter == other.ActiveParameter && one.Signatures.Count == other.Signatures.Count
        && one.Signatures.Zip(other.Signatures).All(pair => pair.First.Label == pair.Second.Label && pair.First.Fits == pair.Second.Fits
            && pair.First.ActiveParameter == pair.Second.ActiveParameter);

    /// <summary>The server's last answer shown, and the overload chosen in it: the server's, or the one stepped to.</summary>
    private SignatureHelp? answer;
    private int chosen = -1;

    /// <summary>Whether the person stepped to the overload chosen, which then stays chosen as the server answers again.</summary>
    private bool stepped;
    private Languages.Language? shownIn;

    /// <summary>Whether the card shows a call of several overloads, which the keys step through.</summary>
    public bool Steps => card.IsVisible && answer is { Signatures.Count: > 1 } help && help.Signatures.Any(s => s.Fits is not null);

    /// <summary>Chooses the next (or, for a negative step, previous) overload, going round past either end, its documentation
    /// under the list; the server is not asked again.</summary>
    public void Step(int by)
    {
        if (!Steps || answer is not { } help)
        {
            return;
        }
        stepped = true;
        double wide = card.Bounds.Width;
        Draw((chosen + by + help.Signatures.Count) % help.Signatures.Count, shownIn);
        card.MinWidth = Math.Min(Math.Max(card.MinWidth, wide), card.MaxWidth);
        popups.Place(card, context.Caret, above: true);
    }

    /// <summary>The card of an answer, <paramref name="overload"/> chosen: of a call of several overloads, every one as a
    /// row, those the arguments so far still fit with the parameter the caret's fills, at most <see cref="InfoCard.MostOverloads"/>
    /// round the chosen one and how many there are, or beside the completion list the chosen one and how many; else the
    /// signature alone, the caret's parameter strong; then the parameter's documentation, else the chosen one's first
    /// paragraph, under the signature.</summary>
    private void Draw(int overload, Languages.Language? language)
    {
        SignatureHelp help = answer!;
        chosen = overload;
        shownIn = language;
        SignatureInformation signature = help.Signatures[overload];
        card.Clear();
        int count = help.Signatures.Count;
        int active = signature.ActiveParameter ?? help.ActiveParameter ?? -1;
        bool several = count > 1 && help.Signatures.Any(s => s.Fits is not null);
        alone = several && listShown;
        if (alone)
        {
            card.AddOverload(signature.Label, signature.Code, language, signature.Fits != false, signature.Fits != false ? active : -1);
            card.AddText(AssistWords.OverloadOf(overload + 1, count).Shown);
        }
        else if (several)
        {
            int top = Math.Clamp(overload - (InfoCard.MostOverloads / 2), 0, Math.Max(0, count - InfoCard.MostOverloads));
            card.Overloads();
            for (int i = top; i < Math.Min(count, top + InfoCard.MostOverloads); i++)
            {
                SignatureInformation each = help.Signatures[i];
                bool fits = each.Fits != false;
                card.AddOverload(each.Label, each.Code, language, fits, fits ? each.ActiveParameter ?? help.ActiveParameter ?? -1 : -1, chosen: i == overload);
            }
            card.AfterOverloads();
            card.AddText(AssistWords.OverloadOf(overload + 1, count).Shown);
        }
        else
        {
            card.AddOverload(signature.Label, signature.Code, language, fits: true, active);
        }
        List<string> names = [.. ParameterNames(signature)];
        JsonElement? own = signature.Parameters is { } parameters && active >= 0 && active < parameters.Count
            && Shapes.Text(parameters[active].Documentation).Length > 0 ? parameters[active].Documentation : null;
        JsonElement? documentation = own ?? signature.Documentation;
        // The parameter's own words, else the call's first paragraph: a glance while typing, the rest Quick Documentation's.
        if (!alone && (own is not null ? Shapes.Text(own) : HoverMarkdown.FirstParagraph(Shapes.Text(signature.Documentation))) is { Length: > 0 } about
            && documentation is { } documented)
        {
            card.Below();
            card.AddDocumentation(SentencesApart(about, names), HoverMarkdown.IsPlain(documented, bareIsPlain: true), language == Languages.Language.CSharp);
        }
        card.IsVisible = true;
        Tell(signature.Label, count > 1 ? AssistWords.OverloadOfTold(overload + 1, count) : null, ParameterLabel(signature, active));
    }

    /// <summary>Tells a screen reader the card shown: the whole signature (with which of its overloads, and the parameter
    /// the caret is at) where another shows than it was told, else the parameter alone where the caret is at another.</summary>
    private void Tell(string signature, Words? overload, string? parameter)
    {
        Words? said = told is not { } before || before.Signature != signature
            ? (overload, parameter) switch
            {
                ({ } which, { } at) => AssistWords.ParameterInfoAt(Words.Verbatim(signature), which, Words.Verbatim(at)),
                ({ } which, null) => AssistWords.ParameterInfoOf(Words.Verbatim(signature), which),
                (null, { } at) => AssistWords.ParameterInfoWith(Words.Verbatim(signature), Words.Verbatim(at)),
                _ => AssistWords.ParameterInfoSaid(Words.Verbatim(signature)),
            }
            : parameter is not null && parameter != before.Parameter ? AssistWords.ParameterNamedTold(Words.Verbatim(parameter)) : null;
        told = (signature, parameter);
        if (said is not null)
        {
            popups.Tell(said, Urgency.Polite, card);
        }
    }

    /// <summary>A signature's parameter as its label shows it ("int value"), whether the server gives its words or where
    /// they stand in the signature's label; null where none is at that place.</summary>
    private static string? ParameterLabel(SignatureInformation signature, int at)
    {
        if (signature.Parameters is not { } parameters || at < 0 || at >= parameters.Count)
        {
            return null;
        }
        JsonElement label = parameters[at].Label;
        string? text = label.ValueKind switch
        {
            JsonValueKind.String => label.GetString(),
            JsonValueKind.Array when label.GetArrayLength() == 2 && label[0].TryGetInt32(out int start) && label[1].TryGetInt32(out int end)
                && 0 <= start && start <= end && end <= signature.Label.Length => signature.Label[start..end],
            _ => null,
        };
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>What a screen reader is told of a language's own card, a line each: its signature, the parameter the
    /// caret's argument fills as the card marks it, then the words under it.</summary>
    private static string Said(OwnSignature signed) => string.Join('\n', [signed.Code,
        .. Languages.SignatureLines.Parameters(signed.Code).Where((_, at) => at == signed.Parameter).Select(p => signed.Code.Substring(p.Start, p.Length)),
        .. signed.Below.Select(words => words.Shown)]);

    /// <summary>Documentation with the space back where its XML put a reference to one of the signature's parameters
    /// straight after a sentence's full stop, which the server's plain text runs into the word before: .NET's
    /// String.Join(String, IEnumerable) says "a separator.&lt;paramref name="separator"/&gt; is included", which read
    /// "a separator.separator is included".</summary>
    private static string SentencesApart(string text, IEnumerable<string> parameters) =>
        parameters.Distinct(StringComparer.Ordinal).Aggregate(text, (said, name) => Regex.Replace(
            said, $@"(?<=\p{{Ll}}(?:\\)?\.){Regex.Escape(name)}\b", " " + name, RegexOptions.CultureInvariant));

    /// <summary>A signature's parameters' names, whether the server labels each by its name (Roslyn), as "name: type"
    /// (TypeScript) or by where it is in the signature's label.</summary>
    private static IEnumerable<string> ParameterNames(SignatureInformation signature)
    {
        for (int at = 0; at < (signature.Parameters?.Count ?? 0); at++)
        {
            string text = ParameterLabel(signature, at) ?? string.Empty;
            int colon = text.IndexOf(':', StringComparison.Ordinal);
            // TypeScript's "name?: type" names it before the colon, C#'s "type name" last.
            Match name = Regex.Match(colon >= 0 ? text[..colon] : text, @"[\p{L}_][\p{L}\p{Nd}_]*", RegexOptions.RightToLeft);
            if (name.Success)
            {
                yield return name.Value;
            }
        }
    }
}
