using Avalonia;
using Avalonia.Media;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>A theme's icon by its key, drawn in a hint's chip as every icon is (<see cref="RowIcon.Draw"/>), read as it draws,
/// so a theme put in force since shows at once. A shape takes the hints' own colour as it is, never the look a theme gives
/// its icons, so it reads as one of the hints; a theme's own picture for it keeps that look, as its pictures do everywhere.</summary>
internal sealed record ThemeHintIcon(string Key) : IHintIcon
{
    public void Draw(DrawingContext context, Rect box, IBrush brush, double scale)
    {
        if (Application.Current is not { } app || !app.TryGetResource(Key, app.ActualThemeVariant, out object? found) || found is not Geometry data)
        {
            return;
        }
        IconLook look = data is IconPicture ? IconLook.Of(app, app.ActualThemeVariant) : IconLook.AsDrawn;
        using (context.PushTransform(Matrix.CreateTranslation(box.X, box.Y)))
        {
            RowIcon.Draw(context, data, brush, look, box.Size, box.Size, turned: false, scale);
        }
    }
}

public sealed partial class CSharpDocument
{
    /// <summary>What an intercepted call's mark holds (<see cref="InlayHint.Data"/>): the one mark of every such call, as its
    /// card and its click ask the server of the call at the mark's place; drawn as its icon, Go to Declaration's gesture on
    /// it going to the interceptor.</summary>
    public sealed class InterceptedCall : IHintMark
    {
        public static readonly InterceptedCall Mark = new();

        private InterceptedCall()
        {
        }

        public IHintIcon Icon => InterceptedIcon;

        public string? ClickAction => AppActions.GoToDeclaration;
    }

    /// <summary>The icon of an intercepted call's hint, a key of its own, so a theme may draw it otherwise.</summary>
    private static readonly ThemeHintIcon InterceptedIcon = new(IconKeys.Intercepted);

    /// <summary>Where the file's calls an interceptor takes the place of end their names, by Passenger's extension's binding
    /// of the code; none in a Razor file or a library's code, and null where the server can't say, so the marks standing
    /// stay until it can.</summary>
    private static async Task<IReadOnlyList<Place>?> InterceptedCallsAsync(LspDocument lsp, CancellationToken cancel)
    {
        if (lsp.IsRazor || lsp.IsLibraryCode)
        {
            return [];
        }
        try
        {
            return await lsp.InterceptedCallsAsync(cancel);
        }
        catch (LanguageServerFailed)
        {
            // Asked again at the file's next pull.
            return null;
        }
    }

    /// <summary>The marks of intercepted calls standing, carried through the edits since they were found.</summary>
    private static IEnumerable<InlayHint> InterceptedStanding(IReadOnlyList<InlayHint> standing) => standing.Where(hint => hint.Data is InterceptedCall);

    /// <summary>The intercepted calls' marks taken off at once, as the setting that shows them is turned off, with no pull.</summary>
    internal void DropInterceptedHints()
    {
        if (document.InlayHints.Any(hint => hint.Data is InterceptedCall))
        {
            document.InlayHints = HintList.Of([.. document.InlayHints.Where(hint => hint.Data is not InterceptedCall)]);
        }
    }

    /// <summary>A mark after each intercepted call's name, which ends the name as a value does: an icon, no words, which Go to
    /// Declaration's click follows to the interceptor and whose card names it, each asked again of the server for the call as it stands.</summary>
    private static IEnumerable<InlayHint> InterceptedHints(ServerLines lines, IReadOnlyList<Place> calls) =>
        calls.Select(call => new InlayHint(lines.OffsetOf(new LspPosition(call.Line, call.Character)), string.Empty,
            PadLeft: true, PadRight: true, Editor.InlayHintKind.Value, InterceptedCall.Mark));
}
