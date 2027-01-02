using Passenger.App.Editors;
using Passenger.App.LiveTree;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Syntax;

namespace Passenger.App;

/// <summary>The XAML workspace (Settings | Editor): an Avalonia or WPF file shown with it on opens with its preview beside
/// it and, while an app runs, the Live Visual Tree beside both, one element chosen across the three. The element at the
/// caret, read in the XAML core's tree of the text as Go to Declaration reads it, is chosen in the tree by where the app's
/// build recorded it and outlined in the preview; a control the person chooses in the tree puts the caret on its XAML, which
/// outlines it in the preview; an element clicked in the preview puts the caret on its tag, which chooses it in the tree.
/// While no app runs, the properties of the caret's element show in the Properties window (<see cref="Xaml.XamlValues"/>),
/// where they are edited, wherever the file's preview shows, the workspace on or not, as a form's design lists its chosen
/// component's.</summary>
public partial class MainWindow
{
    /// <summary>How long the caret rests before the element at it is chosen.</summary>
    private static readonly TimeSpan CaretRest = TimeSpan.FromMilliseconds(150);

    /// <summary>The files the workspace has opened its preview for, so a preview the person hides beside one stays hidden.</summary>
    private readonly HashSet<OpenDocument> workspaced = [];

    private Debounce? caretRested;

    /// <summary>The properties of the element at the caret, in the Properties window, made as one is first shown.</summary>
    private Xaml.XamlValues? xamlValues;

    /// <summary>The values the Properties window shows of the XAML element at the caret, once it has shown some.</summary>
    public Xaml.XamlValues? XamlValuesShown => xamlValues;

    /// <summary>The file whose element's properties show, whose changes show them again; null while none does.</summary>
    private OpenDocument? xamlListed;

    /// <summary>That file's preview.</summary>
    private Xaml.XamlPreview? xamlPlaced;

    /// <summary>Counts the elements asked for, so one read late never shows over a later one's or after it was let go of.</summary>
    private int xamlAsked;

    /// <summary>What the preview last told of the element listed, by property: shown until it tells again, so nothing goes blank
    /// while a change is drawn; none where it tells none.</summary>
    private (Xaml.ListedElement Of, Dictionary<string, PropertyValue> Values)? xamlDrawn;

    /// <summary>The editor whose caret moved last, whose element is chosen once it rests.</summary>
    private CodeEditor? caretMoved;

    /// <summary>The XAML files whose checks the workspace follows, each once, however often it opens them.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Xaml.XamlDocument, OpenDocument> checksFollowed = new();

    /// <summary>Whether the caret is being put on a control's XAML for the tree, which the tree need not hear of.</summary>
    private bool placingCaret;

    private void AddXamlWorkspace()
    {
        caretRested = new Debounce(CaretRest, CaretRestedAsync);
        Editors.ActiveChanged += (_, _) =>
        {
            OpenWorkspace();
            FollowXamlValues();
        };
        Editors.Closed += (_, document) => workspaced.Remove(document);
        Editors.ForEachEditor(editor => editor.SelectionChanged += (_, _) => CaretMoved(editor));
        liveTree!.ElementShown += (_, details) => PlaceCaret(details);
    }

    /// <summary>The workspace follows a session: a file shown before its project's XAML was read opens it once it is.</summary>
    private void BindXamlWorkspace(ProjectSession next)
    {
        workspaced.Clear();
        next.Xaml.ProjectChanged += (_, _) => WhileBound(next, () =>
        {
            OpenWorkspace();
            if (xamlListed is not null)
            {
                caretRested?.Restart();
            }
        });
        OpenWorkspace();
    }

    /// <summary>The workspace turned on or off in Settings: on, the file shown opens it; off, the caret's element's values
    /// show only beside a preview still on.</summary>
    private void FollowXamlWorkspace(AppSettings before)
    {
        if (settings.XamlWorkspace && !before.XamlWorkspace)
        {
            workspaced.Clear();
            OpenWorkspace();
        }
        else if (!settings.XamlWorkspace && before.XamlWorkspace)
        {
            FollowXamlValues();
        }
    }

    /// <summary>The file shown opens the workspace the first time it is shown with it on: its preview beside it, and the Live
    /// Visual Tree beside both while an app runs, shown behind, so the keys stay where they are.</summary>
    private void OpenWorkspace()
    {
        if (!settings.XamlWorkspace || Editors.Active is not { } shown || session.Xaml.For(shown) is not { } xaml || !workspaced.Add(shown))
        {
            return;
        }
        if (!checksFollowed.TryGetValue(xaml, out _))
        {
            checksFollowed.Add(xaml, shown);
            // A check that lands after the caret rested shows the element's values again, its unknown attributes said.
            xaml.Checked += (_, _) =>
            {
                if (settings.XamlWorkspace && Editors.Active == shown)
                {
                    caretRested?.Restart();
                }
            };
        }
        if (!Previewing)
        {
            // The workspace's own turn, never the person's choice: the next window opens on the layout they left.
            Editors.SetLayout(PaneKind.Xaml, Editors.LayoutOf(PaneKind.Xaml) with { View = PaneView.Split }, keep: false);
        }
        caretMoved = Editors.CodeEditor;
        caretRested?.Restart();
        if (LiveApp is { State: LiveAppState.Connected } && !liveTree!.Undebugged)
        {
            Dock.Come(ToolWindowIds.LiveTree);
        }
    }

    /// <summary>Whether the caret's element is followed: in the workspace, or beside a preview.</summary>
    private bool FollowsCaretsElement => settings.XamlWorkspace || Previewing;

    private void CaretMoved(CodeEditor editor)
    {
        if (placingCaret || !FollowsCaretsElement)
        {
            return;
        }
        caretMoved = editor;
        caretRested!.Restart();
    }

    /// <summary>The element at the caret that rested: in the workspace, chosen in the Live Visual Tree where the app made it
    /// while an app runs; else its properties shown beside the preview; nothing once neither the workspace nor a
    /// preview is on.</summary>
    private async Task CaretRestedAsync()
    {
        if (!FollowsCaretsElement || caretMoved is not { } editor || Editors.Groups.FirstOrDefault(g => g.Editor == editor)?.Active is not { } document || session.Xaml.For(document) is null)
        {
            return;
        }
        TextSnapshot text = document.Text.Snapshot;
        XmlTree tree = XmlTree.Parse(text.ToString());
        XmlElement? element = XamlFile.ObjectAt(tree, editor.Selections.Primary.Caret);
        bool live = settings.XamlWorkspace && LiveApp is { State: LiveAppState.Connected } && (!liveTree!.Undebugged || liveTree.IsShown);
        if (PreviewPaneOf(document) is not null)
        {
            await ShowXamlValuesAsync(document, tree, live ? null : element);
        }
        if (live && element is not null)
        {
            await liveTree!.ChooseMadeAsync(document.Path, SpotOf(document, text, tree, element));
        }
    }

    /// <summary>The properties of an element of a file shown in the Properties window, or none there (null): what it sets at
    /// once, and what else it can be given once its project's types are read.</summary>
    private async Task ShowXamlValuesAsync(OpenDocument document, XmlTree tree, XmlElement? element)
    {
        if (element is null || session.Xaml.For(document) is not { } xaml)
        {
            LetGoOfXamlValues();
            return;
        }
        TextSnapshot text = document.Text.Snapshot;
        int asked = ++xamlAsked;
        // The check's problems, where it has read the text as it stands: a value it cannot resolve says so.
        IReadOnlyList<XamlDiagnostic> found = xaml.DiagnosedVersion == document.Text.Version ? xaml.Diagnostics : [];
        IReadOnlyList<XamlElementProperty>? known = null;
        bool untold = false;
        if (xaml.IsLoaded)
        {
            XamlFile? file = await xaml.FileAsync();
            // WinUI has no previewer to tell what an element doesn't set.
            untold = file?.Dialect is WinUIDialect;
            known = file?.Tree.Elements.FirstOrDefault(e => e.Start == element.Start) is { } same
                ? await BackgroundWork.Run(() => XamlProperties.Of(file, same)) : null;
            if (xamlAsked != asked || document.Text.Snapshot != text || PreviewPaneOf(document) is null)
            {
                // What moved on meanwhile has the caret's element read again.
                return;
            }
        }
        if (xamlValues is null)
        {
            xamlValues = new Xaml.XamlValues(GoToXamlValue, popups.ShowUnder, () => popups.Close()) { Write = WriteXamlValueAsync };
        }
        FollowListed(document);
        known ??= [.. XamlSetValues.Of(tree, element).Select(v => new XamlElementProperty(v.Property, v))];
        List();
        // The workspace brings the window beside the preview; a preview alone reaches it by its header.
        ShowProperties(xamlValues, offer: settings.XamlWorkspace);
        if (Dock[ToolWindowIds.Properties].IsSeen && PreviewOf(document) is { } preview && await preview.PropertiesOfAsync(text, element) is { } told && xamlAsked == asked && xamlValues.Target is { } target)
        {
            // The first of two of one name is the type's own, which a page's attribute means.
            xamlDrawn = (target, told.DistinctBy(v => v.Name).ToDictionary(v => v.Name, StringComparer.Ordinal));
            List();
        }

        void List()
        {
            IReadOnlyDictionary<string, PropertyValue>? drawn = xamlDrawn is var (of, told) && of == xamlValues!.Target && of.Is(document, element.Name, element.NameStart) ? told : null;
            xamlValues!.Show(Named(element), [.. known.Select(p => ValueOf(element, p, found, drawn))], (document, element.Name),
                (element.NameStart, text.GetLineFromOffset(element.NameStart) + 1), document.ReadOnlyWhy ?? xaml.Reading, untold ? Xaml.XamlWords.FromElsewhere : null);
        }
    }

    /// <summary>The file whose element is listed has it listed again as its text changes and as its preview has drawn it; null
    /// for none.</summary>
    private void FollowListed(OpenDocument? document)
    {
        Xaml.XamlPreview? preview = document is null ? null : PreviewOf(document);
        if (xamlListed == document && xamlPlaced == preview)
        {
            return;
        }
        xamlListed?.Text.Changed -= XamlListedChanged;
        xamlPlaced?.Placed -= XamlListedChanged;
        (xamlListed, xamlPlaced) = (document, preview);
        document?.Text.Changed += XamlListedChanged;
        xamlPlaced?.Placed += XamlListedChanged;
    }

    private void XamlListedChanged(object? sender, EventArgs e) => caretRested?.Restart();

    /// <summary>The Properties window came in sight: a preview, asked nothing for a window nobody looks at, is asked now.</summary>
    private void PropertiesSeen()
    {
        if (xamlListed is not null)
        {
            caretRested?.Restart();
        }
    }

    /// <summary>The Properties window lists no XAML element's properties any more.</summary>
    private void LetGoOfXamlValues()
    {
        xamlAsked++;
        xamlDrawn = null;
        FollowListed(null);
        xamlValues?.Show(null, []);
        LetGoOfProperties(xamlValues);
    }

    /// <summary>A property of an element of an open page written into its XAML as it stands now, one step of Undo, or taken out
    /// (null): why it was refused, null once written. The element is found where its place has gone, the page read again for
    /// each change that came meanwhile; the keys stay where they are.</summary>
    private async Task<Words?> WriteXamlValueAsync(Xaml.ListedElement target, string property, string? value)
    {
        OpenDocument document = target.Document;
        while (Editors.Documents.Contains(document) && session.Xaml.For(document) is { } xaml)
        {
            if (document.ReadOnlyWhy is { } readOnly)
            {
                return readOnly;
            }
            TextSnapshot text = document.Text.Snapshot;
            XamlFile? file = await xaml.FileAsync();
            if (document.Text.Snapshot != text)
            {
                continue;
            }
            if (file?.Tree.Elements.FirstOrDefault(e => e.NameStart == target.Place.Offset && e.Name == target.Name) is not { } element)
            {
                break;
            }
            XamlValueEdit made = await BackgroundWork.Run(() => value is null
                ? new XamlValueEdit(XamlValueEdits.Reset(file, element, property)) : XamlValueEdits.Set(file, element, property, value));
            if (document.Text.Snapshot != text)
            {
                continue;
            }
            if (made.Edit is { } edit)
            {
                // What it was drawn with is not what it has now.
                xamlDrawn?.Values.Remove(property);
                CSharp.WorkspaceEdits.ApplyTo(Editors, document, LineEndings.Fit(text, [edit], document.LineEnding));
                await CaretRestedAsync();
            }
            return made.Refused;
        }
        return Xaml.XamlWords.ElementGone;
    }

    /// <summary>A value's row of the caret's element gone to: the caret put where its file writes it, in the editor it rested in.</summary>
    private void GoToXamlValue(int offset)
    {
        if (caretMoved is not { } editor || offset > editor.Document.Snapshot.Length)
        {
            return;
        }
        TextSnapshot text = editor.Document.Snapshot;
        int line = text.GetLineFromOffset(offset);
        editor.GoTo(new TextPosition(line, offset - text.GetLineStart(line)));
        editor.Focus();
    }

    /// <summary>Another file shown, or the workspace or the previews turned on or off: a XAML file followed has its caret's
    /// element's properties read again as the caret rests, and any other lets the Properties window go of the last one's.</summary>
    private void FollowXamlValues()
    {
        if (FollowsCaretsElement && Editors.Active is { } shown && session.Xaml.For(shown) is not null)
        {
            caretMoved = Editors.CodeEditor;
            caretRested?.Restart();
            return;
        }
        caretRested?.Stop();
        LetGoOfXamlValues();
    }

    /// <summary>An element as the Properties window's values name it: its type, then #name.</summary>
    private static string Named(XmlElement element) =>
        element.Attributes.FirstOrDefault(a => a.LocalName == "Name" && a.HasValue) is { } named ? $"{element.LocalName} #{named.Value}" : element.LocalName;

    /// <summary>An element's property as the Properties window's row shows it: where a value it sets comes from, a binding's path
    /// and a resource's key said, or, for one the check finds wrong, the check's words for it; one it doesn't set has the value the
    /// preview draws it with, where one was told.</summary>
    private static Xaml.XamlValue ValueOf(XmlElement element, XamlElementProperty property, IReadOnlyList<XamlDiagnostic> found,
        IReadOnlyDictionary<string, PropertyValue>? drawn) => property.Set is not { } set
        ? drawn?.GetValueOrDefault(property.Name[(property.Name.IndexOf(':') + 1)..]) is { } value
            ? new Xaml.XamlValue(property.Name, ShownValues.Written(value.Value), value.Source.Key == ValueSources.Default ? Words.Verbatim(string.Empty)
                : value.Detail is { } detail ? LiveTreeWords.PartsApart(value.Source.Said, detail.Said) : value.Source.Said) { IsSet = false, Known = property }
            : new Xaml.XamlValue(property.Name, string.Empty, Words.Verbatim(string.Empty)) { IsSet = false, Known = property }
        : new Xaml.XamlValue(property.Name, set.Value, Unresolved(element, set, found) ?? set.Kind switch
        {
            XamlValueKind.Binding => Words.Verbatim(set.Source is { Length: > 0 } path ? $"Binding · {path}" : "Binding"),
            XamlValueKind.Resource => Words.Verbatim(set.Source is { Length: > 0 } key ? $"Resource · {key}" : "Resource"),
            XamlValueKind.Extension => set.Source is { } extension ? Words.Verbatim(extension) : Xaml.XamlWords.MarkupExtension,
            XamlValueKind.Element => XamlDiagnosticWords.WrittenAsElement,
            _ => Words.Verbatim(string.Empty),
        })
        { Known = property, Offset = WrittenAt(element, set) ?? -1 };

    /// <summary>Where an element's text writes a value it sets: its attribute's name, or its property element's tag; null where
    /// neither is found.</summary>
    private static int? WrittenAt(XmlElement element, XamlSetValue value) => value.Kind == XamlValueKind.Element
        ? (element.Children.FirstOrDefault(c => c.IsPropertyElement && c.LocalName.EndsWith("." + value.Property, StringComparison.Ordinal))?.NameStart ?? element.StartTagEnd)
        : element.Attributes.FirstOrDefault(a => a.Name == value.Property)?.NameRange.Start;

    /// <summary>The check's error on the attribute that sets a value ("Cannot resolve property 'Txt' on TextBlock", a resource no
    /// scope defines); null where it finds none.</summary>
    private static Words? Unresolved(XmlElement element, XamlSetValue value, IReadOnlyList<XamlDiagnostic> found)
    {
        if (value.Kind == XamlValueKind.Element || element.Attributes.FirstOrDefault(a => a.Name == value.Property) is not { } attribute)
        {
            return null;
        }
        return found.FirstOrDefault(d => d.Severity == XamlSeverity.Error && d.Range.Start < attribute.End && d.Range.End > attribute.NameStart)?.Message;
    }

    /// <summary>Where the app recorded an element: its name's line and column as its compiler counted them in the text it holds, from one,
    /// and a root's x:Class, which the app finds a root by.</summary>
    private XamlSpot SpotOf(OpenDocument document, TextSnapshot text, XmlTree tree, XmlElement element)
    {
        int line = text.GetLineFromOffset(element.NameStart);
        int column = element.NameStart - text.GetLineStart(line);
        TextPosition built = LiveApp?.Xaml?.InApp(document.Path, line, column) ?? session.Debug.BuiltPlace(document.Path, line, column);
        string? root = element == tree.Root ? XamlFile.ClassAttribute(tree)?.Value : null;
        return new XamlSpot(built.Line + 1, built.Column + 1, root, []);
    }

    /// <summary>A control the person chose in the Live Visual Tree has the caret put on its XAML, the file shown behind the
    /// tree, which keeps the keys; the preview beside it outlines it as the caret does.</summary>
    private void PlaceCaret(ElementDetails details)
    {
        if (!settings.XamlWorkspace || details.Source is not { Line: > 0 } source || !File.Exists(source.File))
        {
            return;
        }
        string path = PathNames.Canonical(source.File);
        if (Editors.Open(path, focus: false) is not null || Editors.Active is not { } shown || shown.Path != path)
        {
            return;
        }
        placingCaret = true;
        try
        {
            Editors.CodeEditor.GoTo(new TextPosition(source.Line - 1, Math.Max(0, source.Column - 1)));
        }
        finally
        {
            placingCaret = false;
        }
    }
}
