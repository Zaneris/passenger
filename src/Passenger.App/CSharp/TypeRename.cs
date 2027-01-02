using System.Globalization;
using Passenger.Languages.CSharp;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Editors;
using Passenger.App.Navigation;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Syntax;

namespace Passenger.App.CSharp;

/// <summary>A type's rename and the files named after it: a C# file is named after a type it declares when its name up
/// to the first dot is the type's (Foo.cs, Foo.Designer.cs), and the rename gives it the new name before that dot; a
/// file declaring the type under another name (Shapes.cs) keeps its own. The markup a code-behind's class is made with
/// follows it (<see cref="MarkupAsync"/>), as does a Razor component's own file, which declares its class where no
/// code-behind does (<see cref="Component"/>). The code's rename and the files' moves are one command, which Undo takes
/// back whole (<see cref="CommandHistory"/>).</summary>
public static class TypeRename
{
    /// <summary>A type a rename names: its name, the name an <c>x:Class</c> gives it where a namespace declares it (null
    /// for one nested in another type), a file declaring it inside the folder (a Razor component's own, for the class Razor
    /// makes of it), and those of its declarations' C# files that are named after it. <see cref="Apart"/> where it is
    /// declared whole more than once (a file copied beside its original, CS0101), whose declarations are no type's parts.</summary>
    public sealed record Named(string Type, string? FullName, string Declaring, IReadOnlyList<string> Files)
    {
        public bool Apart { get; init; }
    }

    /// <summary>Where a name an edit changes is declared: the file, and its place there in the server's lines and as an offset,
    /// in the text the edit was made for.</summary>
    public sealed record Declaration(string Path, LspPosition At, int Offset);

    /// <summary>A type's member an edit gives another name: the type holding it, with its namespaces and no type parameters,
    /// its two names, and whether an attribute marks it, as one the MVVM Toolkit makes a property or a command of is.</summary>
    public sealed record Member(Declaration Declared, string Holder, string Old, string Name, bool Marked);

    /// <summary>The types an edit renames, each with its new name and a declaration of it, and the members.</summary>
    public sealed record Renames(IReadOnlyList<(Named Type, string Name, Declaration Declared)> Types, IReadOnlyList<Member> Members);

    /// <summary>What a type's rename takes along of the markup its class is made with: the files moved with it, and the
    /// XAML file whose <c>x:Class</c> names it.</summary>
    public sealed record Markup(IReadOnlyList<(string From, string To)> Moves, string? ClassFile);

    /// <summary>The type whose name is at an offset of a file the server has open, and its declarations' files inside
    /// the folder that are named after it: every part's of a partial type, but of a type declared whole more than once
    /// only the asked file's, as no other is its part; null when the name is not a type's declared in the folder. A
    /// definition at the start of a Razor component's file, of the name asked about, is the class Razor makes of it, where
    /// none of C#'s declares it.</summary>
    public static async Task<Named?> NamedAsync(EditorArea editors, string folder, LspDocument server, int offset, CancellationToken cancel = default)
    {
        // The open files as the question went: what is typed meanwhile moves the places the answer names in them.
        using Asked asked = WorkspaceEdits.Track(editors);
        TextSnapshot text = server.Text.Snapshot;
        string asking = text.GetText(TextNavigation.WordAt(text, offset));
        IReadOnlyList<LspLocation> definitions = await server.DefinitionAsync(offset, cancel);
        string? type = null;
        string? fullName = null;
        string? declaring = null;
        string? component = null;
        string here = DocumentUris.ToPath(server.Uri);
        List<(string Path, bool Partial)> declarations = [];
        foreach (LspLocation place in definitions)
        {
            if (Local(folder, place) is not { } path)
            {
                continue;
            }
            if (Declared(editors, asked, path, place) is not { } declared)
            {
                // Razor's code maps its class to no line of the file: the server gives the file's start.
                component ??= place.Range.Start is { Line: 0, Character: 0 } && IsComponentFile(path) && Stem(path) == asking ? path : null;
                continue;
            }
            if (type is null)
            {
                (type, fullName, _) = declared;
                declaring = path;
            }
            if (declared.Name == type)
            {
                declarations.Add((path, declared.Partial));
                declaring = PathNames.Same(path, here) ? path : declaring;
            }
        }
        if (type is null && component is not null)
        {
            return new Named(Stem(component), null, component, []);
        }
        if (type is null || declaring is null)
        {
            return null;
        }
        bool apart = declarations.Count > 1 && declarations.Any(d => !d.Partial);
        List<string> files = [];
        foreach ((string path, _) in declarations.Where(d => IsNamedAfter(d.Path, type) && (!apart || PathNames.Same(d.Path, here))))
        {
            if (!files.Any(f => PathNames.Same(f, path)))
            {
                files.Add(path);
            }
        }
        return new Named(type, fullName, declaring, files) { Apart = apart };
    }

    /// <summary>The class a Razor component's file makes, as the server holds it: the type a rename names, declared by the
    /// file, its symbol, and its name's span in the C# Razor generates of the file, where the server takes the class.</summary>
    public sealed record Component(Named Type, Roslyn.Extension.NamedSymbol Symbol, Roslyn.Extension.UriSpan Name);

    /// <summary>The class a Razor component's file makes (<see cref="Component"/>); null for a file that is not one, of no
    /// project's, or with no extension in the server to ask.</summary>
    public static async Task<Component?> ComponentAsync(RoslynSession server, string path) =>
        IsComponentFile(path) && await server.ComponentAsync(path) is { Symbol: { } symbol, Name: { } name }
            ? new Component(new Named(symbol.Name, null, path, []), symbol, name)
            : null;

    /// <summary>The class a Razor component's file makes, for a place at the file's start where no name begins (its markup,
    /// a directive): its definition lands there, and the file has no other place for it; null anywhere else.</summary>
    public static async Task<Component?> ComponentAtAsync(RoslynSession? server, string path, TextSnapshot text, int offset) =>
        server is not null && offset == 0 && (text.Length == 0 || !WordCharacters.IsWord(text[0])) ? await ComponentAsync(server, path) : null;

    /// <summary>Whether a file is a Razor component's whose class Razor names as the file: a .razor file, not the folder's
    /// imports, whose name is a C# name.</summary>
    public static bool IsComponentFile(string path) =>
        path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase) && Path.GetFileNameWithoutExtension(path) is var name
        && !name.Equals("_Imports", StringComparison.OrdinalIgnoreCase) && SyntaxFacts.IsValidIdentifier(name);

    /// <summary>What a type's rename to <paramref name="name"/> takes along of its markup. A Razor component's class is
    /// named after its file, so the X.razor beside a code-behind X.razor.cs, or the one declaring the type, moves with the
    /// type, and the files named after it beside it (X.razor.css, X.razor.js) with it, whether or not the type's own files
    /// are renamed. The XAML file whose <c>x:Class</c> names the type (<see cref="ClassEdit"/>), moved with its files when
    /// named after it.</summary>
    public static async Task<Markup> MarkupAsync(XamlService? xaml, Named type, string name, bool renameFiles)
    {
        List<(string From, string To)> moves = [];
        IEnumerable<string> components = type.Files.Where(f => f.EndsWith(RazorCodeBehind, StringComparison.OrdinalIgnoreCase)).Select(f => f[..^".cs".Length]);
        foreach (string component in IsComponentFile(type.Declaring) ? components.Append(type.Declaring) : components)
        {
            if (!File.Exists(component))
            {
                continue;
            }
            moves.Add((component, Renamed(component, name)));
            string prefix = Path.GetFileName(component) + ".";
            try
            {
                moves.AddRange(Directory.EnumerateFiles(Path.GetDirectoryName(component)!)
                    .Where(f => Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !IsCSharp(f))
                    .Order(StringComparer.Ordinal)
                    .Select(f => (f, Renamed(f, name))));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The folder gone or unreadable: the component alone moves, as the rename's moves then say.
            }
        }
        string? classFile = type.FullName is { } full && xaml is not null ? await xaml.ClassFileAsync(full, type.Declaring) : null;
        if (renameFiles && classFile is not null && Stem(classFile) == type.Type)
        {
            moves.Add((classFile, Renamed(classFile, name)));
        }
        return new Markup(moves, classFile);
    }

    /// <summary>The edit a XAML file's <c>x:Class</c> takes as the type it names is renamed, in its text as given (the
    /// one a request was made for): its last part; null when the root names another class.</summary>
    public static (string Path, LspTextEdit Edit)? ClassEdit(string path, TextSnapshot? text, string fullName, string name)
    {
        if (text is null || Passenger.Xaml.XamlFile.ClassAttribute(XmlTree.Parse(text.ToString())) is not { IsValueClosed: true } declared
            || declared.Value != fullName || declared.RawValue != declared.Value)
        {
            return null;
        }
        int start = declared.ValueStart + declared.RawValue.LastIndexOf('.') + 1;
        return (path, new LspTextEdit(ServerLines.Of(text).RangeOf(TextRange.FromBounds(start, declared.ValueEnd)), name));
    }

    /// <summary>A workspace edit's text edits of one file alone, in the shape it came in: a file renamed after its copy
    /// changes nothing of its original or of what uses the original's type.</summary>
    public static JsonElement Only(JsonElement edit, string path)
    {
        JsonObject whole = JsonNode.Parse(edit.GetRawText()) as JsonObject ?? [];
        if (whole["documentChanges"] is JsonArray documents)
        {
            whole["documentChanges"] = new JsonArray([.. documents.OfType<JsonObject>().Where(d => d["edits"] is JsonArray
                && d["textDocument"]?["uri"]?.GetValue<string>() is { } named && PathNames.Same(DocumentUris.ToPath(named), path)).Select(d => d.DeepClone())]);
        }
        if (whole["changes"] is JsonObject byUri)
        {
            whole["changes"] = new JsonObject(byUri.Where(f => PathNames.Same(DocumentUris.ToPath(f.Key), path))
                .Select(f => KeyValuePair.Create(f.Key, f.Value?.DeepClone())));
        }
        return JsonSerializer.SerializeToElement(whole, Json.Options);
    }

    /// <summary>A workspace edit with one more file's edit after its own, in the shape it came in.</summary>
    public static JsonElement With(JsonElement edit, string path, LspTextEdit change) => With(edit, [(path, [change])]);

    /// <summary>A workspace edit with more edits in the files they name (<see cref="With(JsonElement, IReadOnlyList{ValueTuple{string, IReadOnlyList{LspTextEdit}}})"/>).</summary>
    public static JsonElement With(JsonElement edit, IReadOnlyList<PlacedEdits> files) => With(edit, [.. files.Select(f => (f.Path, f.Edits))]);

    /// <summary>A workspace edit without the edits of the documents of these URIs, in the shape it came in.</summary>
    public static JsonElement Without(JsonElement edit, IReadOnlyCollection<string> uris)
    {
        JsonObject whole = JsonNode.Parse(edit.GetRawText()) as JsonObject ?? [];
        if (whole["documentChanges"] is JsonArray documents)
        {
            foreach (JsonNode? document in documents.ToList())
            {
                if (document?["edits"] is JsonArray && document["textDocument"]?["uri"]?.GetValue<string>() is { } uri && uris.Contains(uri))
                {
                    documents.Remove(document);
                }
            }
        }
        if (whole["changes"] is JsonObject byUri)
        {
            foreach (string uri in uris)
            {
                byUri.Remove(uri);
            }
        }
        return JsonSerializer.SerializeToElement(whole, Json.Options);
    }

    /// <summary>A workspace edit with more files' edits after its own, in the shape it came in: a file it edits already
    /// takes them among its own, placed in the same text. Two that change one place are one edit there, the first: what
    /// two renames both reach is renamed once.</summary>
    public static JsonElement With(JsonElement edit, IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> files)
    {
        JsonObject whole = JsonNode.Parse(edit.GetRawText()) as JsonObject ?? [];
        foreach ((string path, IReadOnlyList<LspTextEdit> changes) in files)
        {
            string uri = DocumentUris.FromPath(path);
            if (whole["documentChanges"] is JsonArray documents)
            {
                JsonObject[] held = [.. documents.OfType<JsonObject>().Where(d => d["edits"] is JsonArray && d["textDocument"]?["uri"]?.GetValue<string>() is { } named
                    && PathNames.Same(DocumentUris.ToPath(named), path))];
                JsonNode[] added = Apart(changes, held.SelectMany(d => (JsonArray)d["edits"]!));
                if (held is [{ } own, ..])
                {
                    // One array's edits are all placed in the text before any of them, sorted as a server sends them.
                    List<JsonNode> sorted = [.. ((JsonArray)own["edits"]!).Select(e => e!.DeepClone()), .. added];
                    sorted.Sort((a, b) => Start(a).CompareTo(Start(b)));
                    own["edits"] = new JsonArray([.. sorted]);
                    continue;
                }
                documents.Add(new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri, ["version"] = null }, ["edits"] = new JsonArray(added) });
                continue;
            }
            if (whole["changes"] is not JsonObject byUri)
            {
                whole["changes"] = byUri = [];
            }
            if (byUri.FirstOrDefault(f => PathNames.Same(DocumentUris.ToPath(f.Key), path)).Value is JsonArray already)
            {
                foreach (JsonNode one in Apart(changes, already))
                {
                    already.Add(one);
                }
            }
            else
            {
                byUri[uri] = new JsonArray(Apart(changes, []));
            }
        }
        return JsonSerializer.SerializeToElement(whole, Json.Options);

        // Those that change no place an edit held, or one before it, changes; text put between two places is none.
        static JsonNode[] Apart(IReadOnlyList<LspTextEdit> changes, IEnumerable<JsonNode?> held)
        {
            List<((int, int) Start, (int, int) End)> taken = [.. held.Select(edit => (Start(edit), End(edit))).Order()];
            List<JsonNode> apart = [];
            foreach (LspTextEdit change in changes)
            {
                JsonNode node = JsonSerializer.SerializeToNode(change, Json.Options)!;
                ((int, int) Start, (int, int) End) place = (Start(node), End(node));
                int after = Sorted.FirstAtOrAfter(taken, static t => t.Start, place.End);
                if (after > 0 && taken[after - 1].End.CompareTo(place.Start) > 0)
                {
                    continue;
                }
                taken.Insert(Sorted.FirstAfter(taken, static t => t, place), place);
                apart.Add(node);
            }
            return [.. apart];
        }

        static (int, int) Start(JsonNode? edit) => Place(edit, "start");

        static (int, int) End(JsonNode? edit) => Place(edit, "end");

        static (int, int) Place(JsonNode? edit, string side) =>
            edit?["range"]?[side] is { } at ? (at["line"]?.GetValue<int>() ?? 0, at["character"]?.GetValue<int>() ?? 0) : (0, 0);
    }

    /// <summary>The type declared at a place the server gave in a file, with its <c>x:Class</c> name; null when none is. A
    /// place in an open file is in its text as the question was <paramref name="asked"/>, read where what was typed since
    /// has taken it.</summary>
    private static (string Name, string? FullName, bool Partial)? Declared(EditorArea editors, Asked asked, string path, LspLocation place)
    {
        if (Syntax(editors, path) is not { } parsed)
        {
            return null;
        }
        int offset = editors.Find(path) is { } open && asked.Trackers.GetValueOrDefault(open) is { } since
            ? since.MapOffset(ServerLines.Of(since.Snapshot).OffsetOf(place.Range.Start))
            : ServerLines.Of(parsed.Text).OffsetOf(place.Range.Start);
        return DeclarationAt(parsed.Root, offset) is { } declaration && Identifier(declaration) is { } name
            ? (name.ValueText, FullName(declaration, name.ValueText), declaration is TypeDeclarationSyntax { Modifiers: var modifiers } && modifiers.Any(SyntaxKind.PartialKeyword))
            : null;
    }

    /// <summary>A place's file when it is one inside the folder, never a server's own (metadata, generated source).</summary>
    internal static string? Local(string folder, LspLocation place) =>
        place.Uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && DocumentUris.ToPath(place.Uri) is { } path && PathNames.IsUnder(path, folder)
            ? path
            : null;

    /// <summary>The type a file is named after, the file declaring it and where its name is in that file's text as it is
    /// now: a C# file's own type of its name, or the class a XAML or Razor file's code-behind beside it declares of the
    /// markup's name (a XAML file's only where its <c>x:Class</c> names that class), else the class a Razor component's
    /// file makes, declared by the file from its start; null for none.</summary>
    public static FileType? NamedAfterFile(EditorArea editors, string path)
    {
        string? declaring = IsCSharp(path) ? path : CodeBehind.PartnerOf(path);
        FileType? component = IsComponentFile(path) ? new FileType(Stem(path), path, 0) : null;
        if (declaring is null || Syntax(editors, declaring) is not { } parsed)
        {
            return component;
        }
        string stem = Stem(path);
        string? className = XamlService.IsXaml(path) ? ClassOf(editors, path) ?? string.Empty : null;
        foreach (SyntaxNode node in parsed.Root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax))
        {
            if (Identifier(node) is { } name && name.ValueText == stem && (className is null || FullName(node, stem) == className))
            {
                return new FileType(stem, declaring, name.SpanStart);
            }
        }
        return component;
    }

    /// <summary>The type a file is named after (<see cref="NamedAfterFile"/>): its name, the file declaring it (a C# file,
    /// or a Razor component's own), and the offset of its name there.</summary>
    public sealed record FileType(string Name, string Declaring, int Offset);

    /// <summary>The class a XAML file's <c>x:Class</c> names, in its text as it is now; null for none.</summary>
    private static string? ClassOf(EditorArea editors, string path) =>
        editors.TextOf(path) is { } text && Passenger.Xaml.XamlFile.ClassAttribute(XmlTree.Parse(text.ToString())) is { IsValueClosed: true } declared ? declared.Value : null;

    /// <summary>Whether a file is named after a type: a C# file whose name up to its first dot is the type's.</summary>
    public static bool IsNamedAfter(string path, string type) => IsCSharp(path) && Stem(path) == type;

    /// <summary>A file's name up to its first dot, the part a type's name stands in.</summary>
    public static string Stem(string path)
    {
        string name = Path.GetFileName(path);
        int dot = name.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? name : name[..dot];
    }

    /// <summary>Where a file named after a type goes once the type is renamed: what follows its first dot kept.</summary>
    public static string Renamed(string path, string type)
    {
        string name = Path.GetFileName(path);
        return Path.Combine(Path.GetDirectoryName(path)!, type + name[Stem(path).Length..]);
    }

    /// <summary>What a rename's <see cref="Apply"/> made: the number of files it changed, the files it moved, and why the
    /// next could not be moved, the moves after it left unmade (null once each was made).</summary>
    public sealed record Applied(int Files, IReadOnlyList<(string From, string To)> Moved, Words? Unmoved);

    /// <summary>Applies a rename's edit and then moves the files it renames, within the caller's command, which writes the
    /// files not open and waits for them before it ends, a move refused or not (<see cref="WorkspaceEdits.LandedAsync(CommandHistory.Recording, Action{Words}?)"/>),
    /// with what else the command does once they have moved (the projects following the moves made). A move to where another
    /// file is, or of a file the disk will not let go (<see cref="Unmovable"/>), stops the whole before anything changes, with
    /// why (<see cref="WorkspaceEditFailed"/>), as does the edit's own refusal; a move refused all the same is said.</summary>
    public static Applied Apply(EditorArea editors, JsonElement edit, IReadOnlyList<(string From, string To)> moves, Asked? asked, List<string> dropped,
        CommandHistory.Recording recording, Action<CommandHistory.Recording, IReadOnlyList<(string From, string To)>>? moved = null)
    {
        foreach ((string from, string to) in moves)
        {
            if ((File.Exists(to) || Directory.Exists(to)) && !PathNames.Same(from, to))
            {
                throw new WorkspaceEditFailed(AssistWords.AlreadyThere(Words.Verbatim(Path.GetFileName(to))));
            }
            if (from != to && File.Exists(from) && Unmovable.Why(from) is { } held)
            {
                throw new WorkspaceEditFailed(AssistWords.NothingChanged(held));
            }
        }
        int files = WorkspaceEdits.ApplyAsCommand(editors, edit, recording, asked, dropped);
        List<(string From, string To)> made = [];
        Words? unmoved = null;
        foreach ((string from, string to) in moves.Where(m => m.From != m.To && File.Exists(m.From)))
        {
            if (recording.Move(from, to) is { } failed)
            {
                unmoved = AssistWords.NotRenamedTo(Words.Verbatim(Path.GetFileName(from)), Words.Verbatim(Path.GetFileName(to)), failed);
                break;
            }
            made.Add((from, to));
        }
        if (made.Count > 0)
        {
            moved?.Invoke(recording, made);
        }
        return new Applied(files, made, unmoved);
    }

    /// <summary>The types and members an edit renames, each type as <see cref="NamedAsync"/> names one, its files those whose
    /// declarations the edit renames: a C# file's type declarations before and after the edit, in order, one whose name
    /// alone changed renamed, none in a file whose declarations it adds, takes or changes the kind of, nor one taking a
    /// name the file declared before (two moved past each other); and a type's members told the same way
    /// (<see cref="MembersRenamed"/>). A file it changes in more than one step is passed over.</summary>
    public static async Task<Renames> RenamedByAsync(EditorArea editors, JsonElement edit, Asked? asked)
    {
        Func<string, TextSnapshot?> answered = WorkspaceEdits.Answered(editors, asked);
        List<(string Path, TextSnapshot? Open, IReadOnlyList<LspTextEdit> Edits, CSharpParseOptions Options)> files = [];
        foreach (IGrouping<string, FileEdits> file in Shapes.WorkspaceEdit(edit).Where(c => c.Operation is null && c.Edits.Count > 0)
            .GroupBy(c => DocumentUris.ToPath(c.Uri), PathNames.Comparer).Where(f => IsCSharp(f.Key) && f.Count() == 1))
        {
            bool open = editors.Find(file.Key) is not null || asked?.Trackers.Keys.Any(d => d.Path == file.Key) == true;
            files.Add((file.Key, open ? answered(file.Key) : null, file.First().Edits, editors.ParseOptions(file.Key)));
        }
        return files.Count == 0 ? new Renames([], []) : await BackgroundWork.Run(() => RenamedIn(files));
    }

    /// <summary>The types and members renamed in files read before an edit (an open one's text given) and after it, a type
    /// whose parts take two new names renaming none, and one declared whole more than once taking no file along.</summary>
    private static Renames RenamedIn(IReadOnlyList<(string Path, TextSnapshot? Open, IReadOnlyList<LspTextEdit> Edits, CSharpParseOptions Options)> files)
    {
        Dictionary<string, (Named Type, string? Name, Declaration Declared)> renamed = new(StringComparer.Ordinal);
        Dictionary<string, int> declarations = new(StringComparer.Ordinal);
        HashSet<string> whole = new(StringComparer.Ordinal);
        List<Member> members = [];
        foreach ((string path, TextSnapshot? open, IReadOnlyList<LspTextEdit> edits, CSharpParseOptions options) in files)
        {
            if ((open ?? EditorArea.Read(path)) is not { } snapshot)
            {
                continue;
            }
            string text = snapshot.ToString();
            List<SyntaxNode> before = TypeDeclarations(CSharpParsing.Parse(text, options).GetRoot());
            // Only an edit reaching a type's or a member's name renames it: a file whose edits reach none is not parsed again.
            ServerLines lines = ServerLines.Of(snapshot);
            List<TextRange> reached = [.. edits.Select(e => TextRange.FromBounds(lines.OffsetOf(e.Range.Start), lines.OffsetOf(e.Range.End)))];
            if (!before.SelectMany(d => MembersOf(d).Select(m => m.Name).Prepend(Identifier(d)!.Value)).Any(name => reached.Any(r => r.Start <= name.Span.End && r.End >= name.SpanStart)))
            {
                continue;
            }
            List<SyntaxNode> after = TypeDeclarations(CSharpParsing.Parse(WorkspaceEdits.Edited(path, text, edits), options).GetRoot());
            if (before.Count != after.Count || before.Zip(after).Any(d => d.First.RawKind != d.Second.RawKind))
            {
                continue;
            }
            HashSet<string> had = [.. before.Select(Qualified)];
            foreach ((SyntaxNode was, SyntaxNode now) in before.Zip(after))
            {
                members.AddRange(MembersRenamed(path, lines, was, now));
                string old = Identifier(was)!.Value.ValueText;
                string name = Identifier(now)!.Value.ValueText;
                if (old == name || had.Contains(Qualified(now)))
                {
                    continue;
                }
                string key = Qualified(was);
                declarations[key] = declarations.GetValueOrDefault(key) + 1;
                if (was is not TypeDeclarationSyntax { Modifiers: var modifiers } || !modifiers.Any(SyntaxKind.PartialKeyword))
                {
                    whole.Add(key);
                }
                (Named type, string? taking, Declaration declared) = renamed.TryGetValue(key, out (Named, string?, Declaration) known) ? known
                    : (new Named(old, FullName(was, old), path, []), name, DeclaredAt(path, lines, Identifier(was)!.Value));
                List<string> named = [.. type.Files];
                if (IsNamedAfter(path, old) && !named.Contains(path))
                {
                    named.Add(path);
                }
                renamed[key] = (type with { Files = named }, taking == name ? name : null, declared);
            }
        }
        // A type declared whole more than once has no parts: no file is another's, so none is moved.
        return new Renames([.. renamed.Where(r => r.Value.Name is not null).Select(r => declarations[r.Key] > 1 && whole.Contains(r.Key)
            ? (r.Value.Type with { Files = [], Apart = true }, r.Value.Name!, r.Value.Declared) : (r.Value.Type, r.Value.Name!, r.Value.Declared))], members);
    }

    private static Declaration DeclaredAt(string path, ServerLines lines, SyntaxToken name) => new(path, lines.PositionOf(name.SpanStart), name.SpanStart);

    /// <summary>The members of a type's declaration whose names alone an edit changed, its members before and after it in
    /// their order, but one taking a name another had (two trading places); none where it adds, takes or changes the kind
    /// of any.</summary>
    private static IEnumerable<Member> MembersRenamed(string path, ServerLines lines, SyntaxNode was, SyntaxNode now)
    {
        List<(SyntaxToken Name, SyntaxNode Declaration)> before = [.. MembersOf(was)];
        List<(SyntaxToken Name, SyntaxNode Declaration)> after = [.. MembersOf(now)];
        if (before.Count != after.Count || before.Zip(after).Any(m => m.First.Declaration.RawKind != m.Second.Declaration.RawKind))
        {
            return [];
        }
        string holder = string.Join('.', Qualified(was).Split('.').Select(part => part.Split('`')[0]));
        return before.Zip(after).Where(m => !before.Any(b => b.Name.ValueText == m.Second.Name.ValueText)).Select(m => new Member(DeclaredAt(path, lines, m.First.Name),
            holder, m.First.Name.ValueText, m.Second.Name.ValueText, m.First.Declaration is MemberDeclarationSyntax { AttributeLists.Count: > 0 }));
    }

    /// <summary>The names a type's declaration gives its properties, methods, fields and events, an enum its members, each
    /// with what declares it; one implementing an interface's member by the interface's name is not among them.</summary>
    private static IEnumerable<(SyntaxToken Name, SyntaxNode Declaration)> MembersOf(SyntaxNode type) => type switch
    {
        EnumDeclarationSyntax values => values.Members.Select(m => (m.Identifier, (SyntaxNode)m)),
        TypeDeclarationSyntax { Members: var members } => members.SelectMany(member => member switch
        {
            PropertyDeclarationSyntax { ExplicitInterfaceSpecifier: null } property => [(property.Identifier, property)],
            MethodDeclarationSyntax { ExplicitInterfaceSpecifier: null } method => [(method.Identifier, method)],
            EventDeclarationSyntax { ExplicitInterfaceSpecifier: null } raised => [(raised.Identifier, raised)],
            BaseFieldDeclarationSyntax fields => fields.Declaration.Variables.Select(v => (v.Identifier, (SyntaxNode)fields)),
            _ => Enumerable.Empty<(SyntaxToken, SyntaxNode)>(),
        }),
        _ => [],
    };

    /// <summary>A C# file's type and delegate declarations, nested ones too, in their order.</summary>
    private static List<SyntaxNode> TypeDeclarations(SyntaxNode root) =>
        [.. root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax).Where(n => Identifier(n) is not null)];

    /// <summary>A type declaration's name with its namespaces and the types it is nested in, and its type parameters' count:
    /// the same for each part of a partial type.</summary>
    private static string Qualified(SyntaxNode declaration)
    {
        List<string> names = [];
        for (SyntaxNode? at = declaration; at is not null; at = at.Parent)
        {
            switch (at)
            {
                case TypeDeclarationSyntax { TypeParameterList: { } parameters } type:
                    names.Insert(0, string.Create(CultureInfo.InvariantCulture, $"{type.Identifier.ValueText}`{parameters.Parameters.Count}"));
                    break;
                case DelegateDeclarationSyntax { TypeParameterList: { } parameters } type:
                    names.Insert(0, string.Create(CultureInfo.InvariantCulture, $"{type.Identifier.ValueText}`{parameters.Parameters.Count}"));
                    break;
                case BaseNamespaceDeclarationSyntax space:
                    names.Insert(0, space.Name.ToString());
                    break;
                default:
                    if (Identifier(at) is { } name)
                    {
                        names.Insert(0, name.ValueText);
                    }
                    break;
            }
        }
        return string.Join('.', names);
    }

    /// <summary>The type whose name is at an offset of a file's syntax: a class, struct, interface, record, enum or
    /// delegate declared there, or the type a constructor or finalizer named there makes.</summary>
    private static SyntaxNode? DeclarationAt(SyntaxNode root, int offset)
    {
        SyntaxToken token = root.FindToken(offset);
        return token.Parent switch
        {
            ConstructorDeclarationSyntax constructor when constructor.Identifier == token => constructor.Parent,
            DestructorDeclarationSyntax finalizer when finalizer.Identifier == token => finalizer.Parent,
            { } declaration when Identifier(declaration) == token => declaration,
            _ => null,
        };
    }

    /// <summary>The type around an offset of an open C# file, the outermost there, named with its namespaces as an
    /// <c>x:Class</c> names it, in the file as it stands; null outside every type.</summary>
    public static string? ClassAround(OpenDocument document, int offset)
    {
        if (document.Syntax?.Current is not { } current || offset > current.Text.Length)
        {
            return null;
        }
        BaseTypeDeclarationSyntax? outermost = current.Root.FindToken(offset).Parent?.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().LastOrDefault();
        return outermost is null ? null : FullName(outermost, outermost.Identifier.ValueText);
    }

    /// <summary>A type's name with the namespaces it is declared in, as an <c>x:Class</c> names it; null for a type nested
    /// in another.</summary>
    private static string? FullName(SyntaxNode declaration, string name)
    {
        List<string> names = [name];
        for (SyntaxNode? at = declaration.Parent; at is not null; at = at.Parent)
        {
            if (at is BaseTypeDeclarationSyntax)
            {
                return null;
            }
            if (at is BaseNamespaceDeclarationSyntax space)
            {
                names.Insert(0, space.Name.ToString());
            }
        }
        return string.Join('.', names);
    }

    private static SyntaxToken? Identifier(SyntaxNode node) => node switch
    {
        BaseTypeDeclarationSyntax type => type.Identifier,
        DelegateDeclarationSyntax type => type.Identifier,
        _ => null,
    };

    /// <summary>A C# file's syntax and the text it read: an open file's as it stands, else the disk's, parsed.</summary>
    private static (SyntaxNode Root, TextSnapshot Text)? Syntax(EditorArea editors, string path)
    {
        if (editors.Find(path) is { } open)
        {
            return open.Syntax?.Current is { } current ? (current.Root, current.Text) : null;
        }
        if (!IsCSharp(path) || !File.Exists(path) || FileText.Load(path) is not { } file)
        {
            return null;
        }
        return (CSharpParsing.Parse(file.Text, editors.ParseOptions(path)).GetRoot(), TextSnapshot.From(file.Text));
    }

    private static bool IsCSharp(string path) => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

    /// <summary>A Razor component's code-behind's ending, after the component's own file name.</summary>
    private const string RazorCodeBehind = RazorFiles.Component + ".cs";
}
