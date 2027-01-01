using Passenger.App.Editors;
using Passenger.App.WinForms;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What a C# symbol's rename carries where no rename of its own name reaches: its uses in XAML, a Godot project's
/// scenes, a Unity project's assets, what a generator makes of it and a Windows Forms designer's own words for it. Every
/// way of renaming asks <c>CarriedAsync</c>, so that each carries the same: Rename, a file's with its type, and a
/// code action whose edit renames something (<see cref="CarriedByAsync"/>).</summary>
internal sealed partial class CodeActions
{
    /// <summary>The edits a rename carries, each file's placed in the text it names, else in the server's; or why it cannot.</summary>
    internal sealed record Carried(IReadOnlyList<PlacedEdits> Edits, Words? Problem)
    {
        public static readonly Carried None = new([], null);

        /// <summary>What goes by the old name still, as others go by it too, said once the rename is made; null for nothing.</summary>
        public Words? Left { get; init; }

        /// <summary>Those the server placed in C# files, which it may have read before they were last written.</summary>
        public IReadOnlyList<PlacedEdits> InCode => [.. Edits.Where(e => e.Read is null && Languages.Language.ForPath(e.Path) == Languages.Language.CSharp)];
    }

    /// <summary>What the rename to <paramref name="name"/> of the C# symbol at an offset of a file carries, asked while it is
    /// declared under its old name still: <paramref name="offset"/> is read anew at each question, as what is typed meanwhile
    /// moves it. <paramref name="godot"/> is given where the caller has asked for Godot's names for it already.</summary>
    internal async Task<Carried> CarriedAsync(string path, LspDocument lsp, Func<int> offset, string name, Asked? asked, Patience? patience, GodotNamesFound? godot = null)
    {
        godot ??= await context.Languages.CSharp.GodotNamesAsync(path, lsp, offset(), uses: true);
        (string own, string written, string? misnamed) = godot is null ? (name, name, null) : CSharpAssist.GodotRenamed(godot, name);
        if (misnamed is not null)
        {
            return new Carried([], Words.Verbatim(misnamed));
        }
        if ((godot?.Symbol ?? (await lsp.SymbolAtAsync(offset()))?.Renamed) is not { } symbol)
        {
            return Carried.None;
        }
        // A binding's path, x:DataType, x:Static, a handler, a tag.
        (IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> inXaml, Words? unfollowed) = await context.Languages.Xaml.CodeRenameAsync(symbol, own, asked, patience);
        if (unfollowed is not null)
        {
            return new Carried([], unfollowed);
        }
        // A connection's method or signal, an exported member's key.
        (IReadOnlyList<PlacedEdits> inScenes, Words? unscened) = await context.Languages.CSharp.GodotRenameAsync(symbol, own);
        if (unscened is not null)
        {
            return new Carried([], unscened);
        }
        // A UnityEvent call's method, a stored field's key, or the field's old name kept.
        IReadOnlyList<PlacedEdits> inAssets = await context.Languages.CSharp.UnityRenameAsync(symbol, own, RenameSettings.KeepStoredValues);
        // What the MVVM Toolkit makes of a field or method: its property or command, its change methods.
        ToolkitFound toolkit = await lsp.ToolkitRenamesAsync(offset(), own);
        if (toolkit.Problem is { } unmade)
        {
            return new Carried([], unmade.Said);
        }
        (IReadOnlyList<PlacedEdits> inStrings, Words? taken) = await context.Languages.Views.ActionRenameAsync(symbol, own);
        if (taken is not null)
        {
            return new Carried([], taken);
        }
        (IReadOnlyList<PlacedEdits> bound, Words? left) = await context.Languages.CSharp.BoundRenameAsync(symbol, own);
        return new Carried(
        [
            .. inXaml.Select(f => new PlacedEdits(f.Path, f.Edits)), .. inScenes, .. inAssets,
            // An event's method, a control's ID, a page's class.
            .. (await context.Languages.Pages.CodeRenameAsync(symbol, own, asked)).Select(f => new PlacedEdits(f.Path, f.Edits)),
            // An MVC action's name in strings, and its other methods.
            .. inStrings,
            // A model's property in the strings of [Bind].
            .. bound,
            // Godot's other names for it in the code.
            .. godot is { Uses.Count: > 0 } ? CSharpAssist.GodotNameEdits(godot, written).Select(f => new PlacedEdits(f.Path, f.Edits)) : [],
            .. toolkit.Uses.GroupBy(u => u.Path, PathNames.Comparer).Select(file => new PlacedEdits(file.Key, [.. file.Select(u =>
                new LspTextEdit(new LspRange(new LspPosition(u.At.Line, u.At.Character), new LspPosition(u.End.Line, u.End.Character)), u.Name))])),
            .. symbol.Path is { } declaring ? DesignedRenames(PathNames.Canonical(declaring), symbol.Name, own) : [],
        ], null) { Left = left };
    }

    /// <summary>What the rename to <paramref name="name"/> of the class Razor makes of a component's file carries, a class C# has no
    /// declaration of to ask at: its uses in XAML, a BlazorWebView's root component's <c>ComponentType</c>.</summary>
    internal async Task<Carried> CarriedAsync(TypeRename.Component component, string name, Asked? asked, Patience? patience)
    {
        (IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> inXaml, Words? unfollowed) =
            await context.Languages.Xaml.CodeRenameAsync(component.Symbol, name, asked, patience);
        return new Carried([.. inXaml.Select(f => new PlacedEdits(f.Path, f.Edits))], unfollowed);
    }

    /// <summary>What the rename to <paramref name="name"/> of the symbol a Razor file names at an offset (a component's tag, a type or
    /// member its code uses) carries, asked where the folder's C# declares it, else of the component's file that makes it; none
    /// for one a Razor file's own code declares.</summary>
    private async Task<Carried> CarriedFromRazorAsync(LspDocument razor, int offset, string name, Asked asked, Patience? patience)
    {
        if (context.CSharp is not { Session: { IsLoaded: true } session } csharp)
        {
            return Carried.None;
        }
        List<(string Path, LspPosition At)> places = [.. (await razor.DefinitionAsync(offset)).Select(d => (Path: TypeRename.Local(session.Folder, d), d.Range.Start))
            .Where(d => d.Path is not null).Select(d => (d.Path!, d.Start))];
        if (places.FirstOrDefault(d => Languages.Language.ForPath(d.Path) == Languages.Language.CSharp) is ({ } path, { } at))
        {
            TextSnapshot? text = WorkspaceEdits.Answered(context.Editors, asked)(path);
            return await CarriedAtAsync(session, csharp, new TypeRename.Declaration(path, at, text is null ? 0 : ServerLines.Of(text).OffsetOf(at)), name, asked, patience);
        }
        return places.FirstOrDefault(d => d.At is { Line: 0, Character: 0 }) is ({ } file, _) && await TypeRename.ComponentAsync(session, file) is { } component
            ? await CarriedAsync(component, name, asked, patience) : Carried.None;
    }

    /// <summary>What a rename in Visual Basic carries, where the server's <paramref name="edit"/> of it changes the designer file making
    /// a component of that name.</summary>
    private Carried CarriedInBasic(System.Text.Json.JsonElement edit, string old, string name) =>
        new([.. WorkspaceEdits.Paths(edit).Where(p => DesignerLanguage.Of(p) == DesignerLanguage.VisualBasic).SelectMany(p => DesignedRenames(PathNames.Canonical(p), old, name))], null);

    /// <summary>A component of a Windows Forms class's designer code renamed from <paramref name="old"/> to <paramref name="name"/>,
    /// in the file declaring its field: the string its Name is set to, its section's comment and what reads its .resx's values
    /// (<see cref="DesignerWriter.Renamed"/>), and what every language's .resx of the form keeps of it, each placed in the text
    /// it was read from; none for any other field.</summary>
    private List<PlacedEdits> DesignedRenames(string path, string old, string name)
    {
        List<PlacedEdits> placed = [];
        string text = context.ReadOpenOrDisk(path);
        // Most files are no designer's, told without parsing one for each name renamed in it.
        foreach (string designed in DesignerLanguage.Of(path) is { } language && text.Contains("InitializeComponent", StringComparison.Ordinal) ? language.Designed(text) : [])
        {
            if (DesignerLanguage.Of(path)?.Read(text, designed) is { } source && source.MadeAt(old) is not null && source.Fields.Any(f => f.Name == old)
                && DesignerWriter.Renamed(text, source, old, name) is { Count: > 0 } edits)
            {
                placed.Add(new PlacedEdits(path, ServerPlaces.EditsOf(TextSnapshot.From(text), edits), text));
                string? key = DesignerWriter.KeyOf(source, old);
                placed.AddRange((FormFiles.Of(path, Text) ?? new FormFiles(path, path, designed)).Rekeyed([(key ?? old, name)], values: key is not null, Text)
                    .Select(file => new PlacedEdits(file.Path, ServerPlaces.EditsOf(TextSnapshot.From(file.Text), file.Edits), file.Text)));
            }
        }
        return placed;

        string? Text(string file) => context.Editors.TextOf(file)?.ToString();
    }

    /// <summary>What the types and members a code action's edit renames carry (<c>CarriedAsync</c>), asked before the
    /// edit is made. Passed over is a member's name that is no one member's: where its type, in any of its parts, goes on
    /// declaring the old one (an overload left as it was) or declared the new one before.</summary>
    private async Task<Carried> CarriedByAsync(TypeRename.Renames renames, Asked? asked)
    {
        if (context.CSharp is not { Session: { IsLoaded: true } session } csharp)
        {
            return Carried.None;
        }
        List<(TypeRename.Declaration Declared, string Name)> renamed = [];
        foreach ((TypeRename.Named type, string name, TypeRename.Declaration declared) in renames.Types)
        {
            if (await MayCarryAsync(csharp, declared.Path, type.Type, name))
            {
                renamed.Add((declared, name));
            }
        }
        foreach (IGrouping<(string Holder, string Old), TypeRename.Member> members in renames.Members.GroupBy(m => (m.Holder, m.Old)))
        {
            TypeRename.Member member = members.First();
            if (members.All(m => m.Name == member.Name) && (member.Marked || await MayCarryAsync(csharp, member.Declared.Path, member.Old, member.Name))
                && await IsOneMembersAsync(session, csharp, [.. members], asked))
            {
                renamed.Add((member.Declared, member.Name));
            }
        }
        List<PlacedEdits> carried = [];
        List<Words> left = [];
        foreach ((TypeRename.Declaration declared, string name) in renamed)
        {
            Carried one = await CarriedAtAsync(session, csharp, declared, name, asked, patience: null);
            if (one.Problem is not null)
            {
                return one;
            }
            carried.AddRange(one.Edits);
            left.AddRange(one.Left is { } stays ? [stays] : []);
        }
        // A use two of the names reach, or a using two of them need, is written once.
        return new Carried([.. carried.GroupBy(f => f.Path, PathNames.Comparer).Select(f => new PlacedEdits(f.Key,
            [.. f.SelectMany(e => e.Edits).DistinctBy(e => (e.Range, e.NewText))], f.FirstOrDefault(e => e.Read is not null)?.Read))], null)
        {
            Left = left.Count == 0 ? null : left.Aggregate(AssistWords.ThenAlso),
        };
    }

    /// <summary>What the rename to <paramref name="name"/> of what a C# file declares at a place carries, the file shown to the server
    /// for the question where it is not open; or why it cannot, a C# file the server has yet to read among them.</summary>
    private async Task<Carried> CarriedAtAsync(RoslynSession session, CSharpService csharp, TypeRename.Declaration declared, string name, Asked? asked, Patience? patience)
    {
        LspDocument? attached = context.Editors.Find(declared.Path) is { } open ? csharp.For(open)?.Lsp : null;
        using LspDocument? shown = attached is null ? session.Open(declared.Path, new TextDocument(context.ReadOpenOrDisk(declared.Path))) : null;
        LspDocument lsp = attached ?? shown!;
        Carried one = await CarriedAsync(declared.Path, lsp, () => lsp.OffsetOf(NowAt(declared, asked)), name, asked, patience);
        return one is { Problem: null, InCode: { Count: > 0 } code } && await WorkspaceEdits.StaleAsync(context.Editors, lsp, TypeRename.With(NoEdit, code), asked?.Since) is { } stale
            ? new Carried([], stale) : one;
    }

    /// <summary>Whether a rename of what a C# file declares may carry anything, told without the server: the file is a Godot
    /// or Unity project's, a designer's own words name it, or a project that can use it is a web one or holds XAML.</summary>
    private async Task<bool> MayCarryAsync(CSharpService csharp, string path, string old, string name) =>
        csharp.GodotOf?.Invoke(path) is not null || context.UnityOf(path) is not null || DesignedRenames(path, old, name).Count > 0
            || csharp.ProjectsNow?.Invoke() is { } now && csharp.ProjectsUsing(path).Any(user => now.Any(p => (p.IsWeb || p.IsWebApplication) && PathNames.Same(p.Path, user)))
            || (context.Xaml?.Invoke() is { } xaml && await xaml.HoldsXamlAsync(csharp.ProjectsUsing(path)));

    /// <summary>Whether a name is these members' alone in the type holding them, whose other parts and overloads the edit's
    /// files need not show, and their new one no member's yet, among the project's own types.</summary>
    private async Task<bool> IsOneMembersAsync(RoslynSession session, CSharpService csharp, IReadOnlyList<TypeRename.Member> members, Asked? asked)
    {
        TypeRename.Member member = members[0];
        if (csharp.ProjectsUsing(member.Declared.Path) is not [{ } project, ..])
        {
            return false;
        }
        HashSet<(string, int, int)> places = [.. members.Select(m => (m.Declared.Path, At: NowAt(m.Declared, asked))).Select(m => (PathNames.Canonical(m.Path), m.At.Line, m.At.Character))];
        IReadOnlyList<NamedSymbol> old = await NamedAsync(member.Old);
        return old.FirstOrDefault(IsRenamed) is { } symbol && !old.Any(s => s.Container == symbol.Container && !IsRenamed(s))
            && !(await NamedAsync(member.Name)).Any(s => s.Container == symbol.Container);

        bool IsRenamed(NamedSymbol named) => named is { Path: { } path, At: { } at } && places.Contains((PathNames.Canonical(path), at.Line, at.Character));

        async Task<IReadOnlyList<NamedSymbol>> NamedAsync(string name) => [.. (await session.SymbolsNamedAsync($"{member.Holder}.{name}", 1000)).Symbols
            .Where(s => s.Path is { } path && csharp.ProjectsUsing(path) is [{ } holder, ..] && holder == project)];
    }

    /// <summary>Where a name is declared now: in an open file, where what was typed since the edit was asked for has taken it.</summary>
    private LspPosition NowAt(TypeRename.Declaration declared, Asked? asked) =>
        context.Editors.Find(declared.Path) is { } open && asked?.Trackers.GetValueOrDefault(open) is { } since
            ? ServerLines.Of(open.Text.Snapshot).PositionOf(since.MapOffset(declared.Offset)) : declared.At;
}
