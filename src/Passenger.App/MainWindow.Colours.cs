using Avalonia;
using Avalonia.Controls;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Xaml.Features;

namespace Passenger.App;

/// <summary>The colours' swatches, one before each colour a file writes or names: a click on one, or Choose Color… at the
/// caret, opens the colour picker beside it, and the colour chosen is written back as that colour was written (a hex
/// value, a name, a C# call's arguments, a web server's own form), where it is written: its own text, or for a resource a
/// brush names, its definition in another file. One undo step. Where that is a file shown read-only, the picker shows the
/// colour with Choose greyed, saying why.</summary>
public partial class MainWindow
{
    private ColourPicker? picker;

    /// <summary>The colour the open picker has, as hex; null while none is open.</summary>
    public string? PickingColour => picker?.Colour.Hex;

    /// <summary>The picker opened for a swatch clicked, by its chip's box in the editor: for the colour the file's own
    /// swatch there stands for now, as the text before it has moved it since it was found.</summary>
    private void PickColour(CodeEditor editor, OpenDocument document, InlayHint clicked, Rect box)
    {
        if (document.Swatches.FirstOrDefault(s => s.Offset == clicked.Offset) is { Data: ColourAt found } swatch)
        {
            PickColour(editor, document, found.Moved(swatch.Offset - found.Range.Start), new Point(box.X, box.Y));
        }
    }

    private void PickColour(CodeEditor editor, OpenDocument document, ColourAt colour, Point at)
    {
        if (colour.Use is { WriteRange: null })
        {
            status.Text = WindowWords.BrushColourFixed;
            return;
        }
        ClosePicker();
        string path = colour.Use?.WritePath ?? document.Path;
        Swatch swatch = Swatch.Of(Editors, path, colour.Use?.WriteRange ?? colour.Range);
        ColourPicker opened = new(colour.Colour, Unwritable(document, path));
        picker = opened;
        opened.DetachedFromVisualTree += (_, _) => swatch.Held?.Remove();
        Editors.AssistLayer.Children.Add(opened);
        assist.PlaceAtLine(opened, at, ClosePicker);
        opened.Chosen += (_, chosen) =>
        {
            // Read before the picker goes, which lets go of the swatch's text.
            TextRange? now = swatch.Now(Editors);
            ClosePicker();
            editor.Focus();
            if (chosen is { } made)
            {
                Swatch written = swatch with { Range = now ?? swatch.Range };
                IdeErrors.Observe(colour.Use is { } use ? WriteColourAsync(document, use, written, made) : WriteServedColourAsync(document, colour, written, made));
            }
        };
    }

    /// <summary>Choose Color… at a place of a file where a colour is written: Passenger's own fix there, which opens the
    /// picker for it by its swatch; none where no colour is.</summary>
    private IReadOnlyList<EditorFix> ColourFixes(OpenDocument file, int offset)
    {
        if (ColourSwatches.At(file.Swatches, offset) is not ({ } swatch, { } colour))
        {
            return [];
        }
        return [new EditorFix(WindowWords.ChooseColour, Words.Code(colour.Colour.Hex), colour.Range, string.Empty)
        {
            Opens = () =>
            {
                CodeEditor editor = Editors.CodeEditor;
                Rect? box = editor.SwatchBox(swatch.Offset);
                PickColour(editor, file, colour, box is { } chip ? new Point(chip.X, chip.Y) : editor.PointOf(swatch.Offset));
            },
        }];
    }

    private void ClosePicker()
    {
        if (picker is not null)
        {
            PopupPlacement.TakeAway(picker);
            picker = null;
        }
    }

    /// <summary>Why a swatch's colour cannot be written where it is: that file is shown read-only; null when it can.</summary>
    private Words? Unwritable(OpenDocument document, string path) => (Editors.Find(path) ?? document).ReadOnlyWhy;

    /// <summary>Where a swatch's colour is written as its picker opens: the file, the open file holding it then, the stretch
    /// it is written in, held there through what changes that file meanwhile, and the text it holds (null where the stretch
    /// is past the text's end).</summary>
    private sealed record Swatch(string Path, OpenDocument? Open, AnchoredRange? Held, TextRange Range, string? Was)
    {
        public static Swatch Of(EditorArea editors, string path, TextRange range)
        {
            OpenDocument? open = editors.Find(path) is { HoldsText: true } holding ? holding : null;
            TextSnapshot? text = editors.TextOf(path);
            // What is typed at either end stays out of it.
            return new Swatch(path, open, open?.Text.RangeAt(range, AnchorGravity.After, AnchorGravity.Before), range,
                text is not null && range.End <= text.Length ? text.GetText(range) : null);
        }

        /// <summary>The stretch now, carried through what changed its open file; null where that file is no longer the one
        /// open.</summary>
        public TextRange? Now(EditorArea editors) => Held is { IsLive: true } held && Open is not null && editors.Find(Path) == Open ? held.Range : null;
    }

    /// <summary>The framework whose Color a project's code calls, by what it references.</summary>
    private static ColourFramework FrameworkOf(ProjectModel? project) => project switch
    {
        null => ColourFramework.Usual,
        _ when string.Equals(project.Property(MSBuildNames.UseMaui), "true", StringComparison.OrdinalIgnoreCase)
            || project.Packages.Any(p => ProjectModel.InFamily(p.Name, "Microsoft.Maui")) => ColourFramework.Maui,
        _ when project.Packages.Any(p => ProjectModel.InFamily(p.Name, "Microsoft.WindowsAppSDK")) => ColourFramework.WinUI,
        _ => ColourFramework.Usual,
    };

    /// <summary>A colour written where a swatch's colour is, in its form, unless the text there is no longer what it was as
    /// the picker opened; in a file not open, said once the write has landed.</summary>
    private async Task WriteColourAsync(OpenDocument document, ColourUse use, Swatch swatch, Argb colour)
    {
        string path = swatch.Path;
        OpenDocument? open = Editors.Find(path);
        if (Unwritable(document, path) is { } why)
        {
            status.Text = WindowWords.ColourLeftAsItWas(why);
            return;
        }
        if (Editors.TextOf(path)?.ToString() is not { } text)
        {
            status.Text = WindowWords.ColourFileUnread(Path.GetFileName(path));
            return;
        }
        TextRange range = swatch.Range;
        string? written = range.End <= text.Length ? text[range.Start..range.End] : null;
        if (written is null || written != swatch.Was || (use.Form == ColourForm.Text && KnownColours.Parse(written) != use.Colour))
        {
            status.Text = WindowWords.ColourEditedMeanwhile;
            return;
        }
        string replacement = Colours.Written(use, colour, written, FrameworkOf(session.ProjectOf(path)));
        if (open is not null)
        {
            WorkspaceEdits.ApplyTo(Editors, open, [new TextEdit(range.Start, range.Length, replacement)]);
        }
        else
        {
            List<Lsp.LspTextEdit> edits = ServerPlaces.EditsOf(TextSnapshot.From(text), [new TextEdit(range.Start, range.Length, replacement)]);
            System.Text.Json.JsonElement change = System.Text.Json.JsonSerializer.SerializeToElement(
                new { changes = new Dictionary<string, List<Lsp.LspTextEdit>> { [Lsp.DocumentUris.FromPath(path)] = edits } }, Lsp.Json.Options);
            using CommandHistory.Recording recording = Editors.Commands.Record(WindowWords.SetColourCommand(colour.Hex));
            try
            {
                TypeRename.Apply(Editors, change, [], null, [], recording);
            }
            catch (WorkspaceEditFailed failed)
            {
                status.Text = WindowWords.ColourNotSet(failed.Why);
                return;
            }
            if (await recording.LandedAsync(waiting => status.Text = waiting) is [(string unwritten, Exception refused), ..])
            {
                status.Text = WindowWords.ColourNotSet(WorkspaceEdits.Unwritten(unwritten, refused));
                return;
            }
        }
        status.Text = path != document.Path ? WindowWords.ColourSetIn(colour.Hex, Path.GetFileName(path)) : WindowWords.ColourSet(colour.Hex);
    }

    /// <summary>A colour written where a web server found one, in that colour's own form as the server writes it (#hex,
    /// rgb(), hsl()), a name as hex unless the colour chosen is still the name's; nothing where the text there is no longer
    /// what it was as the picker opened.</summary>
    private async Task WriteServedColourAsync(OpenDocument document, ColourAt colour, Swatch swatch, Argb chosen)
    {
        if (Unwritable(document, document.Path) is { } why)
        {
            status.Text = WindowWords.ColourLeftAsItWas(why);
            return;
        }
        TextSnapshot text = document.Text.Snapshot;
        TextRange range = swatch.Range;
        string? written = range.End <= text.Length ? text.GetText(range) : null;
        if (written is null || written != swatch.Was || session.Web?.For(document)?.Lsp is not { } lsp)
        {
            status.Text = WindowWords.ColourEditedMeanwhile;
            return;
        }
        if (KnownColours.Parse(written) == chosen)
        {
            return;
        }
        Lsp.LspColor asked = new(chosen.R / 255d, chosen.G / 255d, chosen.B / 255d, chosen.A / 255d);
        IReadOnlyList<Lsp.ColorPresentation> forms;
        using (BackgroundWork.Scope())
        {
            forms = await lsp.ColourPresentationsAsync(asked, range);
        }
        if (document.Text.Snapshot != text)
        {
            status.Text = WindowWords.ColourEditedMeanwhile;
            return;
        }
        string replacement = ColourSwatches.InFormOf(written, forms) ?? chosen.Hex.ToLowerInvariant();
        WorkspaceEdits.ApplyTo(Editors, document, [new TextEdit(range.Start, range.Length, replacement)]);
        status.Text = WindowWords.ColourSet(chosen.Hex);
    }
}
