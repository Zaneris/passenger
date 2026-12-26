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
using Passenger.Xaml.Features;
using Passenger.Xaml.Syntax;

namespace Passenger.App;

/// <summary>The XAML workspace (Settings | Editor): an Avalonia or WPF file shown with it on opens with its preview beside
/// it and, while an app runs, the Live Visual Tree beside both, one element chosen across the three. The element at the
/// caret, read in the XAML core's tree of the text as Go to Declaration reads it, is chosen in the tree by where the app's
/// build recorded it and outlined in the preview; a control the person chooses in the tree puts the caret on its XAML, which
/// outlines it in the preview; an element clicked in the preview puts the caret on its tag, which chooses it in the tree.
/// While no app runs, what the caret's element sets itself shows in the Properties window (<see cref="Xaml.XamlValues"/>)
/// wherever the file's preview shows, the workspace on or not, as a form's design lists its chosen component's.</summary>
public partial class MainWindow
{
    /// <summary>How long the caret rests before the element at it is chosen.</summary>
    private static readonly TimeSpan CaretRest = TimeSpan.FromMilliseconds(150);

    /// <summary>The files the workspace has opened its preview for, so a preview the person hides beside one stays hidden.</summary>
    private readonly HashSet<OpenDocument> workspaced = [];

    private Debounce? caretRested;

    /// <summary>What the element at the caret sets itself, in the Properties window, made as one is first shown.</summary>
    private Xaml.XamlValues? xamlValues;

    /// <summary>The values the Properties window shows of the XAML element at the caret, once it has shown some.</summary>
    public Xaml.XamlValues? XamlValuesShown => xamlValues;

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
        next.Xaml.ProjectChanged += (_, _) => WhileBound(next, () => OpenWorkspace());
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
    /// while an app runs; else what it sets itself shown beside the preview; nothing once neither the workspace nor a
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
        // The check's problems, where it has read the text as it stands: a value's attribute it cannot resolve says so.
        IReadOnlyList<XamlDiagnostic> found = session.Xaml.For(document) is { } xaml && xaml.DiagnosedVersion == document.Text.Version ? xaml.Diagnostics : [];
        if (PreviewPaneOf(document) is not null)
        {
            ShowXamlValues(live || element is null ? null : Named(element), live || element is null ? [] : ValuesOf(text, tree, element, found), document.Path,
                element is null ? default : (element.NameStart, text.GetLineFromOffset(element.NameStart) + 1));
        }
        if (live && element is not null)
        {
            await liveTree!.ChooseMadeAsync(document.Path, SpotOf(document, text, tree, element));
        }
    }

    /// <summary>What an element of a file sets itself shown in the Properties window, or none there (null).</summary>
    private void ShowXamlValues(string? element, IReadOnlyList<Xaml.XamlValue> values, string? path = null, (int Offset, int Line) at = default)
    {
        if (element is null)
        {
            xamlValues?.Show(null, []);
            LetGoOfProperties(xamlValues);
            return;
        }
        xamlValues ??= new Xaml.XamlValues(GoToXamlValue);
        xamlValues.Show(element, values, path, at);
        // The workspace brings the window beside the preview; a preview alone reaches it by its header.
        ShowProperties(xamlValues, offer: settings.XamlWorkspace);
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
    /// element's values read again as the caret rests, and any other lets the Properties window go of the last one's.</summary>
    private void FollowXamlValues()
    {
        if (FollowsCaretsElement && Editors.Active is { } shown && session.Xaml.For(shown) is not null)
        {
            caretMoved = Editors.CodeEditor;
            caretRested?.Restart();
            return;
        }
        caretRested?.Stop();
        ShowXamlValues(null, []);
    }

    /// <summary>An element as the Properties window's values name it: its type, then #name.</summary>
    private static string Named(XmlElement element) =>
        element.Attributes.FirstOrDefault(a => a.LocalName == "Name" && a.HasValue) is { } named ? $"{element.LocalName} #{named.Value}" : element.LocalName;

    /// <summary>What an element sets itself, each value's row as the Properties window shows it: where it comes from, a
    /// binding's path and a resource's key said, or, for an attribute naming no property of the element, the check's words for it.</summary>
    private static List<Xaml.XamlValue> ValuesOf(TextSnapshot text, XmlTree tree, XmlElement element, IReadOnlyList<XamlDiagnostic> found) =>
        [.. XamlSetValues.Of(tree, element).Select(v => new Xaml.XamlValue(v.Property, v.Value, Unresolved(element, v, found) ?? v.Kind switch
        {
            XamlValueKind.Binding => Words.Verbatim(v.Source is { Length: > 0 } path ? $"Binding · {path}" : "Binding"),
            XamlValueKind.Resource => Words.Verbatim(v.Source is { Length: > 0 } key ? $"Resource · {key}" : "Resource"),
            XamlValueKind.Extension => v.Source is { } extension ? Words.Verbatim(extension) : Xaml.XamlWords.MarkupExtension,
            XamlValueKind.Element => Xaml.XamlWords.PropertyElement,
            _ => Words.Verbatim(string.Empty),
        }) is var value && WrittenAt(element, v) is int at && at <= text.Length ? value with { Offset = at } : value)];

    /// <summary>Where an element's text writes a value it sets: its attribute's name, or its property element's tag; null where
    /// neither is found.</summary>
    private static int? WrittenAt(XmlElement element, XamlSetValue value) => value.Kind == XamlValueKind.Element
        ? element.Children.FirstOrDefault(c => c.LocalName.EndsWith("." + value.Property, StringComparison.Ordinal))?.NameStart
        : element.Attributes.FirstOrDefault(a => a.Name == value.Property)?.NameRange.Start;

    /// <summary>The check's error on the name of the attribute that sets a value ("Cannot resolve property 'Txt' on
    /// TextBlock"); null where it names a property the check found.</summary>
    private static Words? Unresolved(XmlElement element, XamlSetValue value, IReadOnlyList<XamlDiagnostic> found)
    {
        if (value.Kind == XamlValueKind.Element || element.Attributes.FirstOrDefault(a => a.Name == value.Property) is not { } attribute)
        {
            return null;
        }
        TextRange name = attribute.NameRange;
        return found.FirstOrDefault(d => d.Severity == XamlSeverity.Error && d.Range.Start < name.End && d.Range.End > name.Start)?.Message;
    }

    /// <summary>Where the app's build recorded an element: its name's line and column as the build counted them, from one,
    /// and a root's x:Class, which the app finds a root by.</summary>
    private XamlSpot SpotOf(OpenDocument document, TextSnapshot text, XmlTree tree, XmlElement element)
    {
        int line = text.GetLineFromOffset(element.NameStart);
        TextPosition built = session.Debug.BuiltPlace(document.Path, line, element.NameStart - text.GetLineStart(line));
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
