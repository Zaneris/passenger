using System.Globalization;
using Passenger.App.CSharp;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Features;
using Passenger.Xaml.Syntax;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>The code tools for a file of any language Passenger serves, each through that language's own service as the
/// window's commands go: C# and Razor through Roslyn's server, XAML (Avalonia's and WPF's) through Passenger's own, the web
/// languages through their servers with ESLint and Prettier, MSBuild files through their project's evaluation, an
/// .editorconfig, .gitattributes or .gitignore through Passenger's own reading of it. What a language lacks is said
/// plainly, naming the language.</summary>
public sealed partial class PassengerTools
{
    /// <summary>A file and the service that answers for it.</summary>
    private abstract record Served(OpenDocument Document, string Language);

    /// <summary>A file a language server answers for: C# or Razor's, or a web language's (<paramref name="Web"/>).</summary>
    private sealed record ServerServed(OpenDocument Document, string Language, LspDocument Lsp, WebDocument? Web = null) : Served(Document, Language)
    {
        /// <summary>Whether the file's server answers a request; C#'s answers every one the tools ask.</summary>
        public bool Provides(string capability) => Web?.Provides(capability) ?? true;
    }

    /// <summary>A XAML file of an Avalonia or WPF project, read as it stands.</summary>
    private sealed record XamlServed(OpenDocument Document, XamlDocument Xaml, XamlFile File) : Served(Document, "XAML");

    /// <summary>A project, .props or .targets file, read through its project's evaluation.</summary>
    private sealed record MSBuildServed(OpenDocument Document, MSBuild.MSBuildDocument MSBuild) : Served(Document, "MSBuild");

    /// <summary>A Godot project's text scene or resource, which Passenger reads itself.</summary>
    private sealed record GodotServed(OpenDocument Document) : Served(Document, "Godot scene");

    /// <summary>A Godot shader or shader include, read against Godot's shading language and checked by Godot's compiler.</summary>
    private sealed record ShaderServed(OpenDocument Document) : Served(Document, "Godot shader");

    /// <summary>A Unity shader, which Passenger's own reading of ShaderLab answers for (<see cref="Passenger.Workspace.ShaderLabFile"/>).</summary>
    private sealed record ShaderLabServed(OpenDocument Document) : Served(Document, "ShaderLab");

    /// <summary>A .feature file, which Passenger's own reading of Gherkin answers for (<see cref="Bdd.FeatureChecks"/>).</summary>
    private sealed record FeatureServed(OpenDocument Document) : Served(Document, "Gherkin");

    /// <summary>A GDScript no Godot server serves, which Passenger's own reading answers for (<see cref="WebDocument.AskServer"/>).</summary>
    private sealed record ScriptServed(OpenDocument Document, WebDocument Web) : Served(Document, "GDScript");

    /// <summary>An .editorconfig, .gitattributes or .gitignore, which Passenger's own reading answers for (<see
    /// cref="CodeAssist.IsConfigFile"/>): the hover and Go to Declaration the window has in it.</summary>
    private sealed record ConfigServed(OpenDocument Document, string Language) : Served(Document, Language);

    /// <summary>What a tool says of a language that has no such command: plainly, naming the language and what it has instead.</summary>
    private static InvalidOperationException Lacks(Served served, string command, string instead) =>
        new($"{served.Language} files have no {command} in Passenger, so {Path.GetFileName(served.Document.Path)} has none: {instead}");

    private const string MSBuildHas = "code_definition goes to where a property, item, target, import or SDK is defined, code_symbol says a property's "
        + "value and where it was set, code_outline gives its elements, and code_problems its evaluation's problems";

    private const string ShaderHas = "code_definition goes to a uniform, varying, function, struct or constant, an include's too, and from an #include to "
        + "its file; code_symbol says what a built-in, mode, hint or declaration is; code_usages lists a uniform's uses, the scenes and C# naming it; "
        + "code_outline gives its declarations; code_problems Godot's compiler's errors";

    private const string ShaderLabHas = "code_definition goes from a property's use to its Properties line; code_usages lists its uses in the shader and the "
        + "files it includes; code_symbol says how a command is written; code_outline gives its blocks; code_problems its marks";

    private const string FeatureHas = "code_definition goes from a step to its step definition and from a header to its hooks; code_usages lists a step's "
        + "definition's steps; code_rename renames a step; code_fixes defines a missing step; code_refactor reformat lays the file out; code_outline gives its scenarios";

    private const string ConfigHas = "code_symbol says what an .editorconfig's key, value or section, a .gitattributes' attribute or value, or a "
        + ".gitignore's line does; code_definition goes from an .editorconfig section to the files its glob matches and from a diagnostic's key to its "
        + "page; code_problems gives its marks";

    private const string GodotHas = "code_definition goes from a res:// path or ExtResource to its file, from a node path to its node, and from a "
        + "connection's method or signal to its code; code_rename renames a node's name in its scenes and the code's GetNode paths; code_outline gives its nodes";

    /// <summary>The file opened as the editor would, with the service that answers for it once that can: a XAML file's
    /// project read, the C# server's workspace loaded. A file no service reads is refused at once, saying which do.</summary>
    private async Task<Served> Serve(string path, CancellationToken cancel)
    {
        NotGenerated(path);
        // A C# file come under a project is opened in the server once it is in that project.
        bool takenIn = Languages.Language.ForPath(path).Service == Languages.LanguageService.CSharp && await TakenInAsync(path, cancel);
        OpenDocument document = await DocumentAsync(path, cancel);
        string name = Path.GetFileName(document.Path);
        if (XamlService.IsXaml(document.Path))
        {
            if (Session.Xaml.For(document) is not { } xaml)
            {
                throw new InvalidOperationException($"{name} is in no C# project, so Passenger's XAML does not read it");
            }
            XamlFile? file = await xaml.FileAsync().WaitAsync(ServerLimit, cancel);
            return file is null
                ? throw new InvalidOperationException($"{name} is not XAML of an Avalonia or WPF project: Passenger reads the XAML of a project that references Avalonia or WPF")
                : new XamlServed(document, xaml, file);
        }
        if (Session.MSBuild.For(document) is { } msbuild)
        {
            return new MSBuildServed(document, msbuild);
        }
        if (CodeAssist.IsConfigFile(document))
        {
            // Read against the repository, and an .editorconfig against the folder's files and what Roslyn's server reads too.
            await Session.Vcs.Opened;
            if (document.Language == Languages.Language.EditorConfig)
            {
                await Until(() => !Session.Index.IsWalking, IndexLimit, cancel);
                await CSharpLoaded(cancel);
            }
            return new ConfigServed(document, Languages.Language.ForPath(document.Path) == Languages.Language.Ignore ? "Git Ignore" : LanguageOf(document));
        }
        // A GDScript is Passenger's own reading's where no Godot server serves it: one is asked for only by what that can't answer.
        if (Session.Web?.For(document) is { Kind: WebServerKind.GDScript, Lsp: null } script)
        {
            return new ScriptServed(document, script);
        }
        if (Session.Web is { } languages && languages.For(document) is { } web)
        {
            await WebStarted(languages, document, web, cancel);
            return web.Lsp is { } server ? new ServerServed(document, LanguageOf(document), server, web)
                : languages.CannotStart(document) ? throw new InvalidOperationException(languages.Unready("Its code help", document).English)
                : throw new TimeoutException(Refusals.StillStarting(WebLanguages.Name(web.Kind), ServerLimit).English);
        }
        if (Passenger.Workspace.GodotFileKinds.IsText(document.Path) && Session.GodotOf(document.Path) is not null)
        {
            return new GodotServed(document);
        }
        if (Passenger.Workspace.GodotFileKinds.IsShader(document.Path))
        {
            return new ShaderServed(document);
        }
        if (document.Language == Languages.Language.ShaderLab)
        {
            return new ShaderLabServed(document);
        }
        if (Bdd.FeatureChecks.IsFeature(document.Path))
        {
            await FeatureProjectsAsync(document.Path, cancel, bindings: ServerDown() is null);
            return new FeatureServed(document);
        }
        if (document.Language.Service == Languages.LanguageService.CSharp)
        {
            (_, LspDocument lsp) = await Code(path, cancel, takenIn);
            return new ServerServed(document, document.Language.Name, lsp);
        }
        throw new InvalidOperationException($"Passenger has no code help for {LanguageOf(document)} files such as {name}: the code tools answer C#, Razor, "
            + "XAML, JavaScript, TypeScript, HTML, CSS, SCSS, Less, JSON, YAML, Dockerfiles, MSBuild files, Gherkin's .feature files, Godot's scenes and shaders, Unity's shaders, and .editorconfig, .gitattributes and .gitignore files");
    }

    /// <summary>An MSBuild file's elements, indented, each with its line: a property or metadata with its value as written,
    /// an item with what it includes, a target, an import or an SDK with what names it.</summary>
    private static string MSBuildOutline(MSBuildServed msbuild)
    {
        XmlTree tree = msbuild.MSBuild.Tree;
        TextSnapshot snapshot = TextSnapshot.From(tree.Text);
        System.Text.StringBuilder text = new();
        // Walked with a stack of its own, so a tree as deep as it is read costs no thread its stack.
        Stack<(XmlElement Element, int Depth)> left = new(tree.Roots.Reverse().Select(r => (r, 0)));
        while (left.TryPop(out (XmlElement Element, int Depth) at))
        {
            Write(at.Element, at.Depth);
            for (int i = at.Element.Children.Count - 1; i >= 0; i--)
            {
                left.Push((at.Element.Children[i], at.Depth + 1));
            }
        }
        return text.Length == 0 ? "The file has no elements" : text.ToString().TrimEnd();

        void Write(XmlElement element, int depth)
        {
            MSBuild.MSBuildRole role = MSBuild.MSBuildSyntax.RoleOf(element);
            text.Append(' ', depth * 2).Append(element.Name);
            if (role is MSBuild.MSBuildRole.Property or MSBuild.MSBuildRole.Metadata && element.Children.Count == 0)
            {
                text.Append(" = ").Append(MSBuild.MSBuildNavigation.Shown(tree.Text[element.Content.Start..element.Content.End]));
            }
            foreach (XmlAttribute attribute in element.Attributes.Where(a => a.Name is "Sdk" or "Name" or "Project" or "Include" or "Update" or "Remove" or "Version" or "Label"))
            {
                text.Append(' ').Append(attribute.Name).Append("=\"").Append(attribute.Value).Append('"');
            }
            string kind = role switch
            {
                MSBuild.MSBuildRole.Property => "property, ",
                MSBuild.MSBuildRole.Item => "item, ",
                MSBuild.MSBuildRole.Metadata => "metadata, ",
                MSBuild.MSBuildRole.Task => "task, ",
                _ when element.LocalName == "Target" => "target, ",
                _ when element.LocalName == "Import" => "import, ",
                _ => string.Empty,
            };
            text.Append(" (").Append(kind).Append("line ").Append((snapshot.GetLineFromOffset(Math.Min(element.Start, snapshot.Length)) + 1).ToString(CultureInfo.InvariantCulture)).Append(")\n");
        }
    }

    /// <summary>A file's language as the tools name it: XAML, MSBuild and the web languages by what reads them, the rest as
    /// the editor names them.</summary>
    private static string LanguageOf(OpenDocument document) =>
        Languages.Language.ForPath(document.Path) is { Service: not (Languages.LanguageService.None or Languages.LanguageService.CSharp) } served
            ? served.Name : document.Language.Name;

    /// <summary>An AppHost's or a service's C# file's diagnostics pulled and marked now, a file reading what an open compose
    /// file's service lacks, one that may read configuration or localized strings, or one of a Godot project too, so the
    /// fixes Passenger offers on Aspire's, Compose's, a configuration key's, a translation's and Godot's marks stand on the
    /// text as the agent wrote it, not on a pull still to come.</summary>
    private async Task AspireMarked(Served served, CancellationToken cancel)
    {
        if (served is ServerServed { Web: null } && Session.CSharp?.For(served.Document) is { } csharp
            && (csharp.AspireRole != Aspire.AspireRole.None || csharp.ReadsForCompose || csharp.MayReadConfiguration || csharp.MayLocalize || csharp.OfGodot))
        {
            await csharp.PullNowAsync(cancel);
        }
    }

    /// <summary>Rename in JSON, whose server has none: the property's name, and in a package.json's scripts every run of a
    /// script renamed with it, one undoable edit, saved.</summary>
    private async Task<string> JsonRename(ServerServed json, int offset, string newName)
    {
        OpenDocument document = json.Document;
        using ChangeTracker asked = new(document.Text);
        IReadOnlyList<DocumentSymbol> outline = await json.Lsp.OutlineAsync();
        ServerLines lines = ServerLines.Of(asked.Snapshot);
        if (WebAssist.JsonPropertyAt(outline, lines, offset) is not { } at)
        {
            throw new InvalidOperationException("Nothing to rename here: JSON's Rename renames a property, so put the place on its name");
        }
        string old = at.Path[^1].Name;
        if (old == newName)
        {
            return $"{newName} is its name already";
        }
        if (asked.Map(WebAssist.JsonRenameEdits(at.Path, at.Key, lines, newName, WebAssist.IsPackageJson(document))) is not { } placed)
        {
            throw new RefusedException(Refusals.PropertyEditedMeanwhile);
        }
        WorkspaceEdits.ApplyTo(Editors, document, placed);
        await SaveLandedAsync(document, CancellationToken.None);
        int runs = placed.Count - 1;
        return $"Renamed {old} to {newName} in {Relative(document.Path)}{(runs == 0 ? string.Empty : $", and in {Plural.Of(runs, "script")} that {Plural.Agreeing(runs, "runs", "run")} it")}";
    }

    /// <summary>The linters' fixes for the problems on a web file's line (ESLint's, Oxlint's, Biome's), which Show Fixes
    /// and Refactorings lists first, once the file's checks have answered its text (its server's fixes are asked by them too); none
    /// where no linter checks the file.</summary>
    private async Task<IReadOnlyList<LintFix>> LintFixes(Served served, int offset, CancellationToken cancel)
    {
        if (served is not ServerServed { Web: not null })
        {
            return [];
        }
        await Checked(served.Document, cancel);
        return await window.Assist.Languages.Web.LintFixes(served.Document, offset);
    }

    /// <summary>One of a linter's fixes made, as choosing it makes it: its edit, then its server's command, which hands the
    /// window its edit before it answers (<see cref="ServerCommands"/>); the file saved.</summary>
    private async Task<string> ApplyLintFix(ServerServed web, LintFix fix)
    {
        if (fix.OpensDocumentation)
        {
            return $"'{fix.Title.English}' opens the rule's page in a browser, and changes nothing";
        }
        int version = web.Document.Text.Version;
        RefactorOutcome made = await WebAssist.MakeLintFixAsync(Editors, web.Document, fix, $"'{fix.Title.English}'", null);
        if (made.Problem is not null)
        {
            throw new RefusedException(made.Problem);
        }
        if (made.Left.Count > 0)
        {
            throw new RefusedException(Refusals.NotAppliedEditedMeanwhile($"'{fix.Title.English}'", made.Left));
        }
        if (web.Document.Text.Version == version)
        {
            return $"'{fix.Title.English}' changed nothing";
        }
        await SaveLandedAsync(CancellationToken.None);
        return $"Applied '{fix.Title.English}' to {Relative(web.Document.Path)}";
    }

    /// <summary>A file opened whose fixes are Passenger's own alone, listed as Show Fixes and Refactorings lists them, its server running or
    /// not: a GDScript, a Web Forms page, an MVC view, the open solution; null for any other.</summary>
    private async Task<OpenDocument?> FixedAloneAsync(string path, CancellationToken cancel) =>
        Godot.GodotScriptTypes.IsScript(Resolve(path)) || window.Solution is { } solution && PathNames.Same(solution.Path, Resolve(path)) ? await DocumentAsync(path, cancel) : await PageAsync(path, cancel);

    /// <summary>A Web Forms page or an MVC view opened, once the C# it is read with stands as it does on the disk; null for any other file.</summary>
    private async Task<OpenDocument?> PageAsync(string path, CancellationToken cancel)
    {
        if (Languages.Language.ForPath(Resolve(path)) is var language && language != Languages.Language.WebForms && language != Languages.Language.WebHandler && language != Languages.Language.RazorView)
        {
            return null;
        }
        OpenDocument page = await DocumentAsync(path, cancel);
        await CSharpLoaded(cancel);
        long? before = Session.CSharp?.Session?.Server.Changes;
        await ServerSettledAsync(page.Path, _ => true, cancel);
        // Its code written a moment ago too, without which nothing of the page's own C# is known to be wrong.
        await TakenInAsync(page.Path, cancel);
        if (Session.CSharp?.Session?.Server.Changes != before)
        {
            Session.Pages.Changed();
            Session.Views.Changed();
        }
        return page;
    }

    /// <summary>A XAML name at an offset, with the places it leads; null where there is none.</summary>
    private static async Task<XamlSymbol?> XamlSymbolAt(XamlServed xaml, int offset) =>
        await BackgroundWork.Run(() => XamlNavigation.At(xaml.File, offset)) is { Targets.Count: > 0 } symbol ? symbol : null;

    /// <summary>Find Usages in XAML: an element's name in its file, its code-behind and a MAUI page's expressions, a resource
    /// key in the project's XAML, and from a name in an expression or x:Code what the C# it reads is, as Find Usages finds them.</summary>
    private async Task<IReadOnlyList<Place>> XamlUsages(XamlServed xaml, int offset, CancellationToken cancel)
    {
        if (XamlExpressions.At(xaml.File, offset) is ({ } expression, _) && XamlExpressions.Is(xaml.File, expression.Attribute))
        {
            await ExpressionSettledAsync(xaml, offset, cancel);
            if (await window.Assist.Languages.Xaml.ExpressionUsesAsync(xaml.Xaml, offset) is { } read)
            {
                return read.Uses.Count > 0 ? await Places(read.Uses, cancel, kinds: true) : read.None is { } none ? throw new InvalidOperationException(none.English) : [];
            }
        }
        if (XamlCodeBlocks.At(xaml.File, offset) is not null)
        {
            await CSharpLoaded(cancel);
            await ServerSettledAsync(xaml.Document.Path, _ => true, cancel);
            if (await window.Assist.Languages.Xaml.CodeUsesAsync(xaml.Xaml, offset) is { } coded)
            {
                return coded.Uses.Count > 0 ? await Places(coded.Uses, cancel, kinds: true) : coded.None is { } none ? throw new InvalidOperationException(none.English) : [];
            }
        }
        if (await XamlSymbolAt(xaml, offset) is not { } symbol)
        {
            return [];
        }
        if (symbol.Targets is not [{ Kind: XamlTargetKind.Resource }, ..])
        {
            await CSharpLoaded(cancel);
        }
        return await window.Assist.Languages.Xaml.XamlUsesAsync(xaml.File, symbol) is { } uses
            ? await Places(uses, cancel, kinds: true)
            : throw new InvalidOperationException($"{XamlAssist.XamlUsesWhat.English}; {symbol.Name} is none of them");
    }

    /// <summary>Waits, up to <see cref="ServerLimit"/>, for a web language's server to start, which on a machine's first use of one
    /// unpacks them all, or to be found unable to.</summary>
    private static async Task WebStarted(WebLanguages languages, OpenDocument document, WebDocument web, CancellationToken cancel)
    {
        if (web.Lsp is not null || languages.CannotStart(document))
        {
            return;
        }
        AgentCall.Say($"Waiting for the {WebLanguages.Name(web.Kind)} language server to start");
        // Looked at every 50 ms: a web server's document comes as the server starts, raising nothing.
        await Until(() => web.Lsp is not null || languages.CannotStart(document), ServerLimit, cancel);
        AgentCall.Say(null);
    }

    /// <summary>Waits for the C# server to load the workspace, when one runs: until then it finds no element's field in the
    /// code-behind, no C# symbol's usages, and no library's type or member a XAML name leads to.</summary>
    private Task CSharpLoaded(CancellationToken cancel) => When(() => Session.CSharp is not { IsReady: false } || ServerDown() is not null, ServerLimit, cancel, ServerState());

    /// <summary>Waits, for a place in a MAUI page's C# expression, as a question of the page's C# waits (<see
    /// cref="CodeSettledAsync"/>); at once anywhere else.</summary>
    private async Task ExpressionSettledAsync(Served served, int offset, CancellationToken cancel)
    {
        if (served is XamlServed xaml && XamlExpressions.At(xaml.File, offset) is ({ } expression, _) && XamlExpressions.Is(xaml.File, expression.Attribute))
        {
            await CodeSettledAsync(xaml.Document.Path, cancel);
        }
    }

    /// <summary>Waits, for a XAML page whose C# the language server answers for (a MAUI page's expressions, an x:Code block's)
    /// or a project whose step definitions it reads, as a question of a C# file waits (<see cref="Code"/>): until the server
    /// holds the C# files come under the projects it sees, and those projects asked to load again (<see cref="TakenInAsync"/>),
    /// and answers for the code as they stand (<see cref="ServerSettledAsync"/>): restored, loaded and generated.</summary>
    private async Task CodeSettledAsync(string path, CancellationToken cancel)
    {
        bool takenIn = await TakenInAsync(path, cancel);
        await ServerSettledAsync(path, _ => true, cancel);
        if (!takenIn)
        {
            await TakenInAsync(path, cancel);
        }
    }

    /// <summary>Rename in XAML: an element's name, from it or a MAUI expression reading it, in its file and where its
    /// code-behind uses its field; a type or member of the folder's C# a name or an expression leads to, from its
    /// declaration (<see cref="CodeActions.RenameDeclaredAsync"/>); saved. Asked once the server holds the C# files come
    /// under the projects the page sees (<see cref="TakenInAsync"/>), as a rename in C# is.</summary>
    private async Task<string> XamlRename(XamlServed xaml, int offset, string newName, bool renameFiles, Patience patience, CancellationToken cancel)
    {
        await CSharpLoaded(cancel);
        await TakenInAsync(xaml.Document.Path, cancel);
        await ExpressionSettledAsync(xaml, offset, cancel);
        // Read against the C# as it stands: the agent's own rename a moment before may have written it.
        await Session.Xaml.CurrentAsync();
        if (await window.Assist.Languages.Xaml.ExpressionRenamedAsync(xaml.Xaml, offset) is ({ } read, var declared))
        {
            return declared is null ? await ElementRenamed(xaml, read, newName, patience, cancel)
                : read == newName ? $"{newName} is its name already"
                : await SymbolRenamed(await window.Assist.Actions.RenameDeclaredAsync(declared, read, newName, renameFiles, patience), cancel);
        }
        if (XamlCodeBlocks.At(xaml.File, offset) is not null && await window.Assist.Languages.Xaml.CodeRenamedAsync(xaml.Xaml, offset) is ({ } coded, var declaring))
        {
            return coded == newName ? $"{newName} is its name already"
                : await SymbolRenamed(declaring is not null ? await window.Assist.Actions.RenameDeclaredAsync(declaring, coded, newName, renameFiles, patience)
                    : await window.Assist.Languages.Xaml.CodeRenameAsync(xaml.Xaml, offset, coded, newName), cancel);
        }
        XamlFile file = await xaml.Xaml.FileAsync() ?? xaml.File;
        XamlSymbol? symbol = await BackgroundWork.Run(() => XamlNavigation.At(file, offset));
        if (symbol is { Named: null } && XamlAssist.DeclarationOf(symbol) is not null)
        {
            if (symbol.Name == newName)
            {
                return $"{newName} is its name already";
            }
            return await SymbolRenamed(await window.Assist.Languages.Xaml.DeclaredRenameAsync(symbol, newName, renameFiles, patience)
                ?? throw new InvalidOperationException(XamlAssist.XamlRenamesWhat.English), cancel);
        }
        return symbol is { Named: { } named } ? await ElementRenamed(xaml, named.Value, newName, patience, cancel)
            : throw new InvalidOperationException($"{XamlAssist.XamlRenamesWhat.English}: put the place on one, or a use of it");
    }

    /// <summary>An element of a XAML file renamed (<see cref="XamlAssist.XamlRenameAsync"/>); saved.</summary>
    private async Task<string> ElementRenamed(XamlServed xaml, string old, string newName, Patience patience, CancellationToken cancel)
    {
        if (old == newName)
        {
            return $"{newName} is its name already";
        }
        if (await window.Assist.Languages.Xaml.XamlRenameAsync(xaml.Document.Path, old, newName, patience) is not { } renamed)
        {
            throw new InvalidOperationException($"{Path.GetFileName(xaml.Document.Path)} is no longer XAML Passenger reads");
        }
        if (renamed.Problem is { } refused)
        {
            throw new RefusedException(refused);
        }
        await SaveLandedAsync(cancel);
        return $"Renamed {old} to {newName} in {Plural.Of(renamed.Files.Count, "file")}: {AgentAnswers.Named([.. renamed.Files.Select(f => Relative(f.Path))], "file", FilesOfTheChange)}";
    }

    /// <summary>A XAML file's elements, indented, each as File Structure shows it (<see cref="Xaml.XamlOutline"/>: by what names
    /// it, x:Class, x:Name, x:Key, a style's selector or target type, its type and x:DataType after) with its line.</summary>
    private static string XamlOutline(XamlServed xaml)
    {
        Outline<Navigation.SymbolRow> outline = Xaml.XamlOutline.Of(xaml.File.Tree, TextSnapshot.From(xaml.File.Text), xaml.Document.Path);
        return outline.Rows.Count == 0 ? "The file has no elements"
            : string.Join('\n', outline.Rows.Select(row => string.Create(CultureInfo.InvariantCulture, $"{new string(' ', row.Depth * 2)}{row.Name}{row.Detail?.English} (line {row.Position.Line + 1})")));
    }

    /// <summary>What a scene with no fix at a place says: its fixes are its marks', a line at a time.</summary>
    private const string SceneFixesHere = "No fix here: a Godot scene's fixes are those of its marks (a connection's missing method, a property its script lacks), and none is on this line";

    /// <summary>The fixes of a scene's marks at a place, once its own checks of its text as it stands are done.</summary>
    private async Task<IReadOnlyList<EditorFix>> SceneFixes(Served served, int line, int column, CancellationToken cancel)
    {
        await Checked(served.Document, cancel);
        return window.Assist.OwnFixes(served.Document, Offset(served.Document, line, column));
    }

    /// <summary>One of Passenger's own fixes made as choosing it makes it: worked out again on the file's text as it stands,
    /// one undoable edit, the file saved; refused when the text no longer has what it fixes. One made in another file (an
    /// AppHost's WithReference) is that file's command, told the call's <paramref name="patience"/>.</summary>
    private async Task<string> ApplyOwnFix(OpenDocument document, EditorFix fix, Patience? patience = null, string? value = null)
    {
        if (fix.On(document.Text.Snapshot) is not { } now)
        {
            throw new InvalidOperationException($"'{fix.Title.English}' was not applied: the file changed, so it no longer fits");
        }
        if (now.Asks is { } asks)
        {
            RefactorOutcome set = await asks.MadeFrom(value ?? throw new InvalidOperationException($"'{fix.Title.English}' sets a value: give it as name"), patience);
            if (set.Problem is { } refused)
            {
                throw new RefusedException(refused);
            }
            await SaveLandedAsync(CancellationToken.None);
            return set.Said.English;
        }
        if (now.Confirms is { } confirms)
        {
            // The agent's call is its agreeing; what it wrote is said back.
            string question = (await confirms.Question())?.English ?? throw new InvalidOperationException($"'{fix.Title.English}' was not applied: the file changed, so it no longer fits");
            RefactorOutcome agreed = await confirms.Make(patience);
            if (agreed.Problem is { } declined)
            {
                throw new RefusedException(declined);
            }
            await SaveLandedAsync(CancellationToken.None);
            return $"{agreed.Said.English}: {question.Replace("\n\n", " ", StringComparison.Ordinal)}";
        }
        if (now.Elsewhere is { } elsewhere)
        {
            RefactorOutcome made = await elsewhere(now.Range, patience);
            if (made.Problem is { } problem)
            {
                throw new RefusedException(problem);
            }
            await SaveLandedAsync(CancellationToken.None);
            return $"Applied '{fix.Title.English}' to {AgentAnswers.Named([.. made.Files.Select(f => Relative(f.Path)).Distinct()], "file", FilesOfTheChange)}";
        }
        WorkspaceEdits.ApplyTo(Editors, document, now.Edits ?? [new TextEdit(now.Range.Start, now.Range.Length, now.Text)]);
        await SaveLandedAsync(CancellationToken.None);
        return $"Applied '{fix.Title.English}' to {Relative(document.Path)}";
    }

    /// <summary>One of XAML's fixes or refactorings at a place, as code_fixes lists it and code_apply_fix makes it.</summary>
    private sealed record XamlAction(string Title, string Kind, IReadOnlyList<string> Choices, object Made);

    /// <summary>What Show Fixes and Refactorings offers at a place of a XAML file: a running app's binding fixes, the fixes of the
    /// problems on its line (create from usage among them), then Extract Resource and Extract Style where they apply, each
    /// with the places the new resource or style may go.</summary>
    private async Task<IReadOnlyList<XamlAction>> XamlActions(XamlServed xaml, int offset)
    {
        // Passenger's own fixes (a translation a language lacks) stand on the file's check of the text as the agent wrote it.
        await xaml.Xaml.CheckedAsync();
        List<XamlAction> offered = [.. window.Assist.OwnFixes(xaml.Document, offset).Select(f => new XamlAction(f.Title.English, "quickfix", [], f))];
        XamlFile file = xaml.File;
        IReadOnlyList<XamlDiagnostic> found = await BackgroundWork.Run(() => XamlDiagnostics.Of(file));
        TextSnapshot text = TextSnapshot.From(file.Text);
        int line = text.GetLineFromOffset(Math.Min(offset, text.Length));
        offered.AddRange(found.Where(d => text.GetLineFromOffset(Math.Min(d.Range.Start, text.Length)) == line)
            .SelectMany(d => d.Fixes).Select(f => new XamlAction(f.Title, "quickfix", [], f)));
        Func<string, string?> texts = Editors.Texts().Text;
        if (await BackgroundWork.Run(() => XamlRefactorings.ValueAt(file, offset).Value) is { } value)
        {
            IReadOnlyList<ResourcePlace> places = await BackgroundWork.Run(() => XamlRefactorings.Places(file, styles: false, texts));
            offered.Add(new XamlAction(ExtractResource, "refactor.extract", [.. places.Select(p => p.Title)], value));
        }
        if (await BackgroundWork.Run(() => XamlRefactorings.StyleAt(file, offset).Source) is { } source)
        {
            IReadOnlyList<ResourcePlace> places = await BackgroundWork.Run(() => XamlRefactorings.Places(file, styles: source.ByClass, texts));
            offered.Add(new XamlAction(ExtractStyle, "refactor.extract", [.. places.Select(p => p.Title)], source));
        }
        return offered;
    }

    private const string ExtractResource = "Extract Resource…";

    private const string ExtractStyle = "Extract Style…";

    /// <summary>A XAML fix or refactoring made as choosing it in the window makes it, as one command, and the files saved:
    /// Extract Resource and Extract Style take the dialog's defaults (every use replaced; the element's properties that are
    /// not bindings) with the place chosen and the name given, else the one the dialog suggests.</summary>
    private async Task<string> ApplyXamlAction(XamlServed xaml, int offset, string title, string? choice, string? name)
    {
        IReadOnlyList<XamlAction> actions = await XamlActions(xaml, offset);
        XamlAction chosen = actions.FirstOrDefault(a => a.Title == title)
            ?? throw new InvalidOperationException($"No action '{title}' here; there are: {(actions.Count == 0 ? "none" : string.Join("; ", actions.Select(a => a.Title)))}");
        string? refused;
        string what = $"'{title}'";
        switch (chosen.Made)
        {
            case EditorFix fix:
                return await ApplyOwnFix(xaml.Document, fix, value: name);
            case XamlFix fix:
                IReadOnlyList<XamlFileChange> changes = [new XamlFileChange(fix.Path, fix.Edits), .. fix.Others];
                refused = (await window.Assist.Actions.ApplyFileChangesAsync(fix.Worded, changes))?.English;
                if (refused is not null)
                {
                    throw new InvalidOperationException($"{what} was not applied: {refused}");
                }
                await SaveLandedAsync(CancellationToken.None);
                return $"Applied {what} to {AgentAnswers.Named([.. changes.Select(c => Relative(c.Path)).Distinct()], "file", FilesOfTheChange)}";
        }
        Func<string, string?> texts = Editors.Texts().Text;
        if (chosen.Made is ExtractableValue value)
        {
            ResourcePlace place = PlaceChosen(await BackgroundWork.Run(() => XamlRefactorings.Places(xaml.File, styles: false, texts)));
            string key = name ?? value.Suggested;
            if (XamlRefactorings.KeyProblem(xaml.File, key) is { } problem)
            {
                throw new InvalidOperationException($"{what} cannot name the resource '{key}': {problem.English}");
            }
            refused = (await window.Assist.Actions.ApplyFileChangesAsync("Extract Resource", XamlRefactorings.ExtractResource(xaml.File, value, key, place, everywhere: true)))?.English;
            if (refused is not null)
            {
                throw new InvalidOperationException($"{what} was not applied: {refused}");
            }
            await SaveLandedAsync(CancellationToken.None);
            return $"Extracted resource '{key}' to {place.Title}{(value.Uses.Count > 1 ? $", used in {Numbers.Said(value.Uses.Count)} places" : string.Empty)}";
        }
        StyleSource source = (StyleSource)chosen.Made;
        ResourcePlace into = PlaceChosen(await BackgroundWork.Run(() => XamlRefactorings.Places(xaml.File, styles: source.ByClass, texts)));
        string style = name ?? source.Suggested;
        List<string> properties = [.. source.Properties.Where(p => !p.IsBinding).Select(p => p.Name)];
        if (properties.Count == 0)
        {
            throw new InvalidOperationException($"{what} has no property to extract: {source.ElementName}'s are all bindings");
        }
        if (XamlRefactorings.StyleNameProblem(xaml.File, source, style) is { } named)
        {
            throw new InvalidOperationException($"{what} cannot name the style '{style}': {named.English}");
        }
        refused = (await window.Assist.Actions.ApplyFileChangesAsync("Extract Style", XamlRefactorings.ExtractStyle(xaml.File, source, style, properties, into)))?.English;
        if (refused is not null)
        {
            throw new InvalidOperationException($"{what} was not applied: {refused}");
        }
        await SaveLandedAsync(CancellationToken.None);
        return $"Extracted {Plural.Of(properties.Count, "property", "properties")} of {source.ElementName} ({string.Join(", ", properties)}) to style '{style}' in {into.Title}";

        ResourcePlace PlaceChosen(IReadOnlyList<ResourcePlace> places) => choice is null
            ? places.Count == 1 ? places[0] : throw new InvalidOperationException($"{what} needs a choice of where it goes: {string.Join("; ", places.Select(p => p.Title))}")
            : places.FirstOrDefault(p => p.Title == choice) ?? throw new InvalidOperationException($"{what} cannot go in '{choice}'; it can go in: {string.Join("; ", places.Select(p => p.Title))}");
    }
}
