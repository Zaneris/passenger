using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>The Syntax Tree window: the shown C# file's syntax as Roslyn's parser reads it, nodes, tokens and trivia, the
/// row at the editor's selection chosen and its properties beneath; a row chosen selects its code. A new parse of the same
/// file (an edit) keeps the rows the person had open where the tree still has them, by their kind and place under their
/// parent.</summary>
internal sealed class SyntaxTreeView : Panel
{
    internal static Words NoSource => ToolWindowWords.NoSyntaxSource;

    private readonly TreeList list = new() { Classes = { StyleClasses.Tree } };
    private readonly TreeRows<Row> rows = [];
    private readonly EmptyState message = new(NoSource);
    private readonly DetailsTables details = new();
    private readonly PaneSplit split;
    private readonly Action<ParsedText, TextSpan> selectSource;
    private readonly Debounce reveal;
    private ParsedText? shown;
    private TextSpan? editorSpan;
    private CancellationTokenSource? activeReveal;

    /// <summary>Whether the editor's selection is choosing the row, which leaves the editor's selection as it is.</summary>
    private bool revealing;

    internal SyntaxTreeView(Action<ParsedText, TextSpan> selectSource)
    {
        this.selectSource = selectSource;
        reveal = new Debounce(TypingPauses.SyntaxTree, RevealAsync);
        list.ItemsSource = rows;
        // A syntax tree goes deeper than the window is wide: a lambda's token in a query is twenty levels down.
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        ReusedRows.Use(list, MakeRow);
        TreeKeys.Attach<Row>(list, Toggle, acts: new ListActs { Source = SelectChosenSource });
        list.SelectionChanged += (_, _) =>
        {
            ShowChoice();
            // A row the keys move to selects its code; one the editor's selection chose leaves the editor as it is.
            if (!revealing && list.IsKeyboardFocusWithin)
            {
                SelectChosenSource();
            }
        };
        split = new PaneSplit(list, details, "4*,1,*") { IsVisible = false };
        split.SetPresentation(stack: true, onlySecond: false);
        split.RowDefinitions[0].MinHeight = ListRow.Height * 2;
        split.RowDefinitions[2].MinHeight = ListRow.Height * 2;
        Children.Add(split);
        Children.Add(message);
    }

    internal void Follow(ParsedText parsed, TextRange selection)
    {
        if (parsed.DeepAt is not null)
        {
            Say(CSharpParsing.TooDeep);
            return;
        }
        if (shown?.Tree != parsed.Tree)
        {
            // A parse after another of the same file (another file's is told by Say first) keeps what was open.
            List<List<(int Index, SyntaxKind Kind)>> open = shown is null ? [] : [.. rows.Where(row => row.IsExpanded).Select(row => row.Place)];
            ClearChoice();
            shown = parsed;
            Row root = new(parsed.Root, 0);
            foreach (List<(int Index, SyntaxKind Kind)> place in open)
            {
                Reopen(root, place);
            }
            rows.Show([.. TreeRows<Row>.Shown([root], row => row.Children)]);
            message.IsVisible = false;
            split.IsVisible = true;
        }
        TextSpan span = new(selection.Start, selection.Length);
        if (editorSpan != span)
        {
            CancelReveal();
            editorSpan = span;
            reveal.Restart();
        }
    }

    internal void Say(Words text)
    {
        ClearChoice();
        shown = null;
        if (rows.Count > 0)
        {
            rows.Clear();
        }
        split.IsVisible = false;
        message.Say(text);
        message.IsVisible = true;
    }

    internal void ClearChoice()
    {
        CancelReveal();
        editorSpan = null;
        list.SelectedItem = null;
    }

    private void CancelReveal()
    {
        reveal.Stop();
        activeReveal?.Cancel();
    }

    private async Task RevealAsync()
    {
        if (rows.Count == 0 || editorSpan is not { } span)
        {
            return;
        }
        Row root = rows[0];
        using CancellationTokenSource request = new();
        activeReveal = request;
        try
        {
            List<Row>? path = await BackgroundWork.Run(() => PathTo(root, span, request.Token));
            if (request.IsCancellationRequested || path is null)
            {
                return;
            }
            revealing = true;
            try
            {
                foreach (Row parent in path.Take(path.Count - 1))
                {
                    if (!parent.IsExpanded)
                    {
                        Toggle(parent);
                    }
                }
                list.SelectedItem = path[^1];
            }
            finally
            {
                revealing = false;
            }
        }
        finally
        {
            if (activeReveal == request)
            {
                activeReveal = null;
            }
        }
    }

    private void ShowChoice()
    {
        if (list.SelectedItem is not Row row || shown is not { } parsed)
        {
            details.Say(ToolWindowWords.SelectSyntaxItem);
            return;
        }
        List<(Words Name, Control Value)> properties = [];
        Add(ToolWindowWords.SyntaxKindRow, row.Kind.ToString(), code: true);
        Add(ToolWindowWords.SyntaxDescription, row.Description);
        Add(ToolWindowWords.SyntaxRoslynType, row.RoslynType, code: true);
        Add(ToolWindowWords.SyntaxSpan, row.Span.ToString(), code: true);
        Add(ToolWindowWords.SyntaxFullSpan, row.FullSpan.ToString(), code: true);
        Add(ToolWindowWords.SyntaxSource, Preview(parsed.Text, row.Span), code: true);
        Add(ToolWindowWords.SyntaxProblem, row.IsMissing ? ToolWindowWords.SyntaxMissing : row.Diagnostic);
        details.Show(() => details.Section(ToolWindowWords.DetailsProperties, properties));

        void Add(Words name, Words? value, bool code = false)
        {
            if (value is not null)
            {
                properties.Add((name, DetailsTables.Words(value, code)));
            }
        }
    }

    private void SelectChosenSource()
    {
        if (list.SelectedItem is Row row)
        {
            SelectSource(row);
        }
    }

    private void SelectSource(Row row)
    {
        if (shown is not { } parsed)
        {
            return;
        }
        CancelReveal();
        // The tree's choice can share its span with a child. Keep the chosen row when the editor echoes that span.
        editorSpan = row.Span;
        selectSource(parsed, row.Span);
    }

    private static string Preview(TextSnapshot text, TextSpan span)
    {
        const int limit = 80;
        string code = text.GetText(span.Start, Math.Min(span.Length, limit));
        return code.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal) + (span.Length > limit ? "…" : "");
    }

    /// <summary>Opens the row at a place under the root, and those on the way, while each step finds a row of its kind.</summary>
    private static void Reopen(Row root, List<(int Index, SyntaxKind Kind)> place)
    {
        Row at = root;
        foreach ((int index, SyntaxKind kind) in place)
        {
            if (!at.Expands || index >= at.Children.Count || at.Children[index].Kind != kind)
            {
                return;
            }
            at.IsExpanded = true;
            at = at.Children[index];
        }
        at.IsExpanded = at.Expands;
    }

    private static List<Row>? PathTo(Row root, TextSpan selection, CancellationToken cancel)
    {
        List<Row> path = [root];
        while (!cancel.IsCancellationRequested)
        {
            Row? match = path[^1].Children.FirstOrDefault(row => Covers(row, selection));
            if (match is null)
            {
                return path;
            }
            path.Add(match);
        }
        return null;
    }

    private static bool Covers(Row row, TextSpan selection) => selection.IsEmpty
        ? row.FullSpan.Contains(selection.Start) || (row.Kind == SyntaxKind.EndOfFileToken && row.FullSpan.End == selection.Start)
        : row.FullSpan.Contains(selection);

    private void Toggle(Row row)
    {
        row.IsExpanded = !row.IsExpanded;
        if (row.IsExpanded)
        {
            rows.Open(row, TreeRows<Row>.Shown(row.Children, child => child.Children));
        }
        else
        {
            rows.Close(row);
        }
    }

    private Control MakeRow()
    {
        RowGlyphs glyphs = new();
        TextBlock kind = new() { VerticalAlignment = VerticalAlignment.Center };
        DockPanel line = new() { Height = ListRow.Height, Background = Brushes.Transparent, Children = { glyphs, kind } };
        DockPanel.SetDock(glyphs, Dock.Left);
        glyphs.ChevronPressed += (_, e) =>
        {
            if (line.DataContext is Row row)
            {
                Toggle(row);
                e.Handled = true;
            }
        };
        line.PointerPressed += (_, e) =>
        {
            if (line.DataContext is Row row && e.GetCurrentPoint(line).Properties.IsLeftButtonPressed)
            {
                SelectSource(row);
            }
        };
        return line.Showing<Row>(row =>
        {
            line.Margin = new Thickness(row.Depth * Gaps.Indent, 0, Gaps.Normal, 0);
            glyphs.HasChevron = row.Expands;
            glyphs.Turned = row.IsExpanded;
            glyphs.IconKey = row.Icon;
            kind.Text = row.Kind.ToString();
            string span = row.Span.ToString();
            ShownWords.Set(line, ToolTip.TipProperty, row.Description is { } description ? Clauses.Below(description, span) : span);
        });
    }

    private sealed class Row(SyntaxNodeOrToken syntax, int depth, Row? parent = null, int index = 0, SyntaxTrivia trivia = default) : Observable, ITreeRow
    {
        private IReadOnlyList<Row>? children;
        private bool expanded;
        private bool IsTrivia => trivia.RawKind != 0;

        public int Depth { get; } = depth;

        /// <summary>Where it stands under the root: each row's place among its parent's rows and its kind, from the root's
        /// child down to it.</summary>
        public List<(int Index, SyntaxKind Kind)> Place
        {
            get
            {
                List<(int Index, SyntaxKind Kind)> place = [];
                for (Row? at = this; at?.Parent is not null; at = at.Parent)
                {
                    place.Insert(0, (at.Index, at.Kind));
                }
                return place;
            }
        }

        public Row? Parent { get; } = parent;
        public int Index { get; } = index;
        public bool IsExpanded { get => expanded; set => Set(ref expanded, value); }
        public bool Expands => IsTrivia ? trivia.HasStructure : syntax.IsNode
            ? syntax.ChildNodesAndTokens().Count > 0 : syntax.HasLeadingTrivia || syntax.HasTrailingTrivia;
        public SyntaxKind Kind => IsTrivia ? trivia.Kind() : syntax.Kind();
        public Words? Description => Kind switch
        {
            SyntaxKind.CompilationUnit => ToolWindowWords.SyntaxCompilationUnit,
            SyntaxKind.NamespaceDeclaration or SyntaxKind.FileScopedNamespaceDeclaration => ToolWindowWords.SyntaxNamespaceDeclaration,
            SyntaxKind.ClassDeclaration => ToolWindowWords.SyntaxClassDeclaration,
            SyntaxKind.MethodDeclaration => ToolWindowWords.SyntaxMethodDeclaration,
            SyntaxKind.LocalDeclarationStatement => ToolWindowWords.SyntaxLocalDeclarationStatement,
            SyntaxKind.Block => ToolWindowWords.SyntaxBlock,
            SyntaxKind.IfStatement => ToolWindowWords.SyntaxIfStatement,
            SyntaxKind.ReturnStatement => ToolWindowWords.SyntaxReturnStatement,
            SyntaxKind.IdentifierName => ToolWindowWords.SyntaxIdentifierName,
            SyntaxKind.InvocationExpression => ToolWindowWords.SyntaxInvocationExpression,
            SyntaxKind.SimpleMemberAccessExpression => ToolWindowWords.SyntaxSimpleMemberAccessExpression,
            SyntaxKind.ObjectCreationExpression or SyntaxKind.ImplicitObjectCreationExpression => ToolWindowWords.SyntaxObjectCreationExpression,
            SyntaxKind.ParenthesizedExpression => ToolWindowWords.SyntaxParenthesizedExpression,
            SyntaxKind.ConditionalExpression => ToolWindowWords.SyntaxConditionalExpression,
            SyntaxKind.SimpleAssignmentExpression => ToolWindowWords.SyntaxSimpleAssignmentExpression,
            SyntaxKind.AddExpression => ToolWindowWords.SyntaxAddExpression,
            SyntaxKind.SubtractExpression => ToolWindowWords.SyntaxSubtractExpression,
            SyntaxKind.MultiplyExpression => ToolWindowWords.SyntaxMultiplyExpression,
            SyntaxKind.DivideExpression => ToolWindowWords.SyntaxDivideExpression,
            SyntaxKind.EqualsExpression => ToolWindowWords.SyntaxEqualsExpression,
            SyntaxKind.NotEqualsExpression => ToolWindowWords.SyntaxNotEqualsExpression,
            SyntaxKind.LogicalAndExpression => ToolWindowWords.SyntaxLogicalAndExpression,
            SyntaxKind.LogicalOrExpression => ToolWindowWords.SyntaxLogicalOrExpression,
            SyntaxKind.CoalesceExpression => ToolWindowWords.SyntaxCoalesceExpression,
            SyntaxKind.SimpleLambdaExpression or SyntaxKind.ParenthesizedLambdaExpression => ToolWindowWords.SyntaxLambdaExpression,
            _ => null,
        };
        public TextSpan Span => IsTrivia ? trivia.Span : syntax.Span;
        public TextSpan FullSpan => IsTrivia ? trivia.FullSpan : syntax.FullSpan;
        public string Icon => IsTrivia ? IconKeys.Edit : syntax.IsNode ? IconKeys.Structure : IconKeys.Reference;
        public string RoslynType => IsTrivia ? nameof(SyntaxTrivia) : syntax.AsNode()?.GetType().Name ?? nameof(SyntaxToken);
        public bool IsMissing => !IsTrivia && syntax.IsMissing;
        public string? Diagnostic => (IsTrivia ? trivia.GetDiagnostics() : syntax.GetDiagnostics()).FirstOrDefault() is { } error
            ? $"{error.Id} {error.GetMessage()}" : null;

        public IReadOnlyList<Row> Children => LazyInitializer.EnsureInitialized(ref children, ReadChildren);

        private IReadOnlyList<Row> ReadChildren()
        {
            if (IsTrivia)
            {
                return trivia.GetStructure() is { } structure ? [new Row(structure, Depth + 1, this)] : [];
            }
            if (syntax.IsNode)
            {
                return [.. syntax.ChildNodesAndTokens().Select((child, at) => new Row(child, Depth + 1, this, at))];
            }
            SyntaxToken token = syntax.AsToken();
            return [.. token.LeadingTrivia.Concat(token.TrailingTrivia).Select((detail, at) => new Row(default, Depth + 1, this, at, detail))];
        }
    }
}
