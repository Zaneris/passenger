using System.Text.Json;
using System.Text.Json.Serialization;

namespace Passenger.Roslyn.Extension;

// Messages to Passenger's extension in Roslyn's server, compiled into both; names given for System.Text.Json's defaults.

/// <summary>The handlers' names, as the server knows them: their types' full names.</summary>
public static class Handlers
{
    public const string DescribeSignature = "Passenger.Roslyn.Extension.DescribeSignature";
    public const string ChangeSignature = "Passenger.Roslyn.Extension.ChangeSignature";
    public const string DescribeInterface = "Passenger.Roslyn.Extension.DescribeInterface";
    public const string ExtractInterface = "Passenger.Roslyn.Extension.ExtractInterface";
    public const string DescribeType = "Passenger.Roslyn.Extension.DescribeType";
    public const string MoveTypeToFile = "Passenger.Roslyn.Extension.MoveTypeToFile";
    public const string MoveTypeToNamespace = "Passenger.Roslyn.Extension.MoveTypeToNamespace";
    public const string DescribeHierarchy = "Passenger.Roslyn.Extension.DescribeHierarchy";
    public const string PullMembersUp = "Passenger.Roslyn.Extension.PullMembersUp";
    public const string PushMembersDown = "Passenger.Roslyn.Extension.PushMembersDown";
    public const string InterfacesLacking = "Passenger.Roslyn.Extension.InterfacesLacking";
    public const string DocumentTexts = "Passenger.Roslyn.Extension.DocumentTexts";
    public const string DocumentsWritten = "Passenger.Roslyn.Extension.DocumentsWritten";
    public const string MadeEdits = "Passenger.Roslyn.Extension.MadeEdits";
    public const string MadePlaces = "Passenger.Roslyn.Extension.MadePlaces";
    public const string ServerWordings = "Passenger.Roslyn.Extension.ServerWordings";
    public const string EnglishWords = "Passenger.Roslyn.Extension.EnglishWords";
    public const string ReferencesRead = "Passenger.Roslyn.Extension.ReferencesRead";
    public const string ReferencedFiles = "Passenger.Roslyn.Extension.ReferencedFiles";
    public const string GeneratorsRun = "Passenger.Roslyn.Extension.GeneratorsRun";
    public const string AspireProjectDeclaration = "Passenger.Roslyn.Extension.AspireProjectDeclaration";
    public const string AspireCodeHelp = "Passenger.Roslyn.Extension.AspireCodeHelp";
    public const string AspireReferenceFix = "Passenger.Roslyn.Extension.AspireReferenceFix";
    public const string AspireRunResources = "Passenger.Roslyn.Extension.AspireRunResources";
    public const string AspireRename = "Passenger.Roslyn.Extension.AspireRename";
    public const string AspireParameters = "Passenger.Roslyn.Extension.AspireParameters";
    public const string AspireNames = "Passenger.Roslyn.Extension.AspireNames";
    public const string AspireRenameReads = "Passenger.Roslyn.Extension.AspireRenameReads";
    public const string ConnectionReads = "Passenger.Roslyn.Extension.ConnectionReads";
    public const string WebRoutes = "Passenger.Roslyn.Extension.WebRoutes";
    public const string JsonEndpoints = "Passenger.Roslyn.Extension.JsonEndpoints";
    public const string RouteBody = "Passenger.Roslyn.Extension.RouteBody";
    public const string LocalizedReads = "Passenger.Roslyn.Extension.LocalizedReads";
    public const string SymbolsNamed = "Passenger.Roslyn.Extension.SymbolsNamed";
    public const string SymbolAt = "Passenger.Roslyn.Extension.SymbolAt";
    public const string LibrarySymbolAt = "Passenger.Roslyn.Extension.LibrarySymbolAt";
    public const string LibraryDeclaredHere = "Passenger.Roslyn.Extension.LibraryDeclaredHere";
    public const string LibraryUsages = "Passenger.Roslyn.Extension.LibraryUsages";
    public const string LibraryHold = "Passenger.Roslyn.Extension.LibraryHold";
    public const string LibrarySourceHold = "Passenger.Roslyn.Extension.LibrarySourceHold";
    public const string LibraryDeclaration = "Passenger.Roslyn.Extension.LibraryDeclaration";
    public const string ParameterAliases = "Passenger.Roslyn.Extension.ParameterAliases";
    public const string TidyUsings = "Passenger.Roslyn.Extension.TidyUsings";
    public const string SymbolContainers = "Passenger.Roslyn.Extension.SymbolContainers";
    public const string WrittenPlaces = "Passenger.Roslyn.Extension.WrittenPlaces";
    public const string ComponentClass = "Passenger.Roslyn.Extension.ComponentClass";
    public const string GeneratedTexts = "Passenger.Roslyn.Extension.GeneratedTexts";
    public const string GeneratedNamed = "Passenger.Roslyn.Extension.GeneratedNamed";
    public const string GeneratedListed = "Passenger.Roslyn.Extension.GeneratedListed";
    public const string ComponentsCode = "Passenger.Roslyn.Extension.ComponentsCode";
    public const string PartialHalf = "Passenger.Roslyn.Extension.PartialHalf";
    public const string GeneratedParts = "Passenger.Roslyn.Extension.GeneratedParts";
    public const string GeneratedDocuments = "Passenger.Roslyn.Extension.GeneratedDocuments";
    public const string JsInteropCalls = "Passenger.Roslyn.Extension.JsInteropCalls";
    public const string BlazorComponent = "Passenger.Roslyn.Extension.BlazorComponent";
    public const string ComponentTakes = "Passenger.Roslyn.Extension.ComponentTakes";
    public const string RazorOutlines = "Passenger.Roslyn.Extension.RazorOutlines";
    public const string ComponentsMoved = "Passenger.Roslyn.Extension.ComponentsMoved";
    public const string CodeToBehind = "Passenger.Roslyn.Extension.CodeToBehind";
    public const string BehindToCode = "Passenger.Roslyn.Extension.BehindToCode";
    public const string GodotCode = "Passenger.Roslyn.Extension.GodotCode";
    public const string GodotNames = "Passenger.Roslyn.Extension.GodotNames";
    public const string GodotPaths = "Passenger.Roslyn.Extension.GodotPaths";
    public const string GodotKindStrings = "Passenger.Roslyn.Extension.GodotKindStrings";
    public const string GodotNameStrings = "Passenger.Roslyn.Extension.GodotNameStrings";
    public const string GodotFix = "Passenger.Roslyn.Extension.GodotFix";
    public const string ToolkitRenames = "Passenger.Roslyn.Extension.ToolkitRenames";
    public const string RenameSuggestions = "Passenger.Roslyn.Extension.RenameSuggestions";
    public const string GeneratedMembers = "Passenger.Roslyn.Extension.GeneratedMembers";
    public const string MauiExpressionCompletion = "Passenger.Roslyn.Extension.MauiExpressionCompletion";
    public const string MauiExpressionSymbol = "Passenger.Roslyn.Extension.MauiExpressionSymbol";
    public const string MauiXamlChecks = "Passenger.Roslyn.Extension.MauiXamlChecks";
    public const string MauiExpressionUses = "Passenger.Roslyn.Extension.MauiExpressionUses";
    public const string MauiExpressionHover = "Passenger.Roslyn.Extension.MauiExpressionHover";
    public const string XamlCodeCompletion = "Passenger.Roslyn.Extension.XamlCodeCompletion";
    public const string XamlCodeSymbol = "Passenger.Roslyn.Extension.XamlCodeSymbol";
    public const string XamlCodeChecks = "Passenger.Roslyn.Extension.XamlCodeChecks";
    public const string XamlCodeHover = "Passenger.Roslyn.Extension.XamlCodeHover";
    public const string XamlCodeFixes = "Passenger.Roslyn.Extension.XamlCodeFixes";
    public const string RazorViewCode = "Passenger.Roslyn.Extension.RazorViewCode";
    public const string RazorViewNames = "Passenger.Roslyn.Extension.RazorViewNames";
    public const string RazorFindings = "Passenger.Roslyn.Extension.RazorFindings";
    public const string ActionNames = "Passenger.Roslyn.Extension.ActionNames";
    public const string BoundNames = "Passenger.Roslyn.Extension.BoundNames";
    public const string BoundChecks = "Passenger.Roslyn.Extension.BoundChecks";
    public const string TwinModel = "Passenger.Roslyn.Extension.TwinModel";
    public const string XamlCodeUses = "Passenger.Roslyn.Extension.XamlCodeUses";
    public const string XamlCodeRename = "Passenger.Roslyn.Extension.XamlCodeRename";
    public const string XamlCodeSignatures = "Passenger.Roslyn.Extension.XamlCodeSignatures";
    public const string CompletionCall = "Passenger.Roslyn.Extension.CompletionCall";
    public const string StepBindings = "Passenger.Roslyn.Extension.StepBindings";
    public const string EditorConfigKeys = "Passenger.Roslyn.Extension.EditorConfigKeys";
    public const string EditorConfigValues = "Passenger.Roslyn.Extension.EditorConfigValues";
    public const string Signposts = "Passenger.Roslyn.Extension.Signposts";
    public const string RazorSignposts = "Passenger.Roslyn.Extension.RazorSignposts";
    public const string CodeClones = "Passenger.Roslyn.Extension.CodeClones";
    public const string ExtractClones = "Passenger.Roslyn.Extension.ExtractClones";
    public const string Dependencies = "Passenger.Roslyn.Extension.Dependencies";
    public const string CodeMetrics = "Passenger.Roslyn.Extension.CodeMetrics";
    public const string OffWindowsPlaces = "Passenger.Roslyn.Extension.OffWindowsPlaces";
    public const string DependencyAt = "Passenger.Roslyn.Extension.DependencyAt";
    public const string ClassDiagram = "Passenger.Roslyn.Extension.ClassDiagram";
    public const string LayerChecks = "Passenger.Roslyn.Extension.LayerChecks";
    public const string TestDoublesOffered = "Passenger.Roslyn.Extension.TestDoublesOffered";
    public const string CreateFake = "Passenger.Roslyn.Extension.CreateFake";
    public const string FillArguments = "Passenger.Roslyn.Extension.FillArguments";
    public const string ExpressionType = "Passenger.Roslyn.Extension.ExpressionType";
    public const string SymbolReference = "Passenger.Roslyn.Extension.SymbolReference";
    public const string TypeFits = "Passenger.Roslyn.Extension.TypeFits";
    public const string InspectAt = "Passenger.Roslyn.Extension.InspectAt";
    public const string ValueFlow = "Passenger.Roslyn.Extension.ValueFlow";
    public const string Inspections = "Passenger.Roslyn.Extension.Inspections";
    public const string Interceptions = "Passenger.Roslyn.Extension.Interceptions";
    public const string RunInspection = "Passenger.Roslyn.Extension.RunInspection";
    public const string UnityNames = "Passenger.Roslyn.Extension.UnityNames";
    public const string UnityStored = "Passenger.Roslyn.Extension.UnityStored";
    public const string UnityMember = "Passenger.Roslyn.Extension.UnityMember";
    public const string ImportableTypes = "Passenger.Roslyn.Extension.ImportableTypes";
    public const string TelemetrySites = "Passenger.Roslyn.Extension.TelemetrySites";
    public const string CodeReach = "Passenger.Roslyn.Extension.CodeReach";

    public static readonly IReadOnlyList<string> All =
    [
        DescribeSignature, ChangeSignature, DescribeInterface, ExtractInterface, DescribeType, MoveTypeToFile, MoveTypeToNamespace,
        DescribeHierarchy, PullMembersUp, PushMembersDown, InterfacesLacking, DocumentTexts, DocumentsWritten, MadeEdits, MadePlaces, ServerWordings, EnglishWords, ReferencesRead, ReferencedFiles, GeneratorsRun, AspireProjectDeclaration, AspireCodeHelp, AspireReferenceFix, AspireRunResources,
        AspireRename, AspireParameters, AspireNames, AspireRenameReads, ConnectionReads, WebRoutes, JsonEndpoints, RouteBody, LocalizedReads, SymbolsNamed, SymbolAt, LibrarySymbolAt, LibraryDeclaredHere, LibraryUsages, LibraryHold, LibrarySourceHold, LibraryDeclaration, ParameterAliases, TidyUsings, SymbolContainers, WrittenPlaces,
        ComponentClass, ComponentsCode, GeneratedTexts, GeneratedNamed, GeneratedListed, PartialHalf, GeneratedParts, GeneratedDocuments, JsInteropCalls, BlazorComponent, ComponentTakes, ComponentsMoved, CodeToBehind, BehindToCode, GodotCode, GodotNames, GodotPaths, GodotKindStrings, GodotNameStrings, GodotFix, ToolkitRenames, GeneratedMembers,
        RazorOutlines, RazorSignposts, RazorFindings,
        XamlCodeFixes, RazorViewCode, RazorViewNames, ActionNames, BoundNames, BoundChecks, TwinModel, MauiExpressionCompletion, MauiExpressionSymbol, MauiXamlChecks, MauiExpressionUses, MauiExpressionHover, XamlCodeCompletion, XamlCodeSymbol, XamlCodeChecks, XamlCodeHover, XamlCodeUses,
        XamlCodeRename, XamlCodeSignatures,
        CompletionCall, RenameSuggestions, StepBindings, EditorConfigKeys, EditorConfigValues, Signposts, CodeClones, ExtractClones, Dependencies, DependencyAt, ClassDiagram, LayerChecks,
        TestDoublesOffered, CreateFake, FillArguments, ExpressionType, SymbolReference, TypeFits, InspectAt, ValueFlow, Inspections, RunInspection, Interceptions, UnityNames,
        UnityStored, UnityMember, ImportableTypes, TelemetrySites, CodeReach,
    ];
}

/// <summary>Requests of the server that the extension answers itself, as an LSP method of its own.</summary>
public static class ExtensionMethods
{
    /// <summary>textDocument/semanticTokens/full, in the legend the server gave, a name the server could not bind left out;
    /// a file in no project is coloured from the references it has.</summary>
    public const string Colours = "passenger/semanticTokens/full";

    /// <summary>textDocument/semanticTokens/range, its <c>textDocument</c> and <c>range</c>, answered as <see cref="Colours"/>.</summary>
    public const string RangeColours = "passenger/semanticTokens/range";

    /// <summary>workspace/diagnostic with a <c>frameworks</c> map from a multi-targeted project's file to the framework
    /// solution-wide analysis takes it in, its reports and previous results each naming their project (<c>_vs_projectContext</c>).</summary>
    public const string WorkspaceDiagnostic = "passenger/workspaceDiagnostic";

    /// <summary>textDocument/completion, its list saying beside its items how well each fits where it is asked for
    /// (<see cref="CompletionPriorities"/>); asked in parts (<see cref="CompletionParts"/>), what is in scope first.</summary>
    public const string Completion = "passenger/completion";

    /// <summary>The later part of a completion list asked in parts, by the id its first part gave (<see cref="LaterAsked"/>):
    /// a list of the types and extension members of namespaces not imported, or null where none comes.</summary>
    public const string LaterCompletion = "passenger/laterCompletion";

    /// <summary>textDocument/codeAction for one part of a list asked in parts (<see cref="CodeActionParts"/>), each action
    /// answered as the server's own handler answers it.</summary>
    public const string CodeAction = "passenger/codeAction";

    /// <summary>textDocument/codeAction for the part of a list that binds nothing (<see cref="CodeActionParts.Unbound"/>),
    /// answered with whether the project's compilation stands (<see cref="CodeActionParts.Compiled"/>), and the part's
    /// actions only where it does not (<see cref="CodeActionParts.Actions"/>).</summary>
    public const string UnboundCodeAction = "passenger/unboundCodeAction";

    /// <summary>codeAction/resolve for an action <see cref="CodeAction"/> listed, found again in the part it names.</summary>
    public const string CodeActionResolve = "passenger/codeActionResolve";

    /// <summary>codeAction/resolveFixAll for a fix-all <see cref="CodeAction"/> listed, found again in the part it names.</summary>
    public const string CodeActionResolveFixAll = "passenger/codeActionResolveFixAll";

    /// <summary>textDocument/prepareCallHierarchy, its item made where the symbol is declared, so a use of it in another
    /// document has one, and at a record's positional parameter the property it declares.</summary>
    public const string CallHierarchy = "passenger/prepareCallHierarchy";

    /// <summary>typeHierarchy/subtypes, found in every project compiling the type's file, as the server's own finds them in
    /// the one project its item names.</summary>
    public const string Subtypes = "passenger/typeHierarchy/subtypes";

    /// <summary>textDocument/hover, answered as the server answers it, with its code's parts (<see cref="CodeParts"/>); asked
    /// for the whole (<see cref="CodeParts.Whole"/>), with the documentation it leaves out (<see cref="WholeDocumentation"/>).</summary>
    public const string Hover = "passenger/hover";

    /// <summary>Where a symbol named by one of the hover signature's parts is declared.</summary>
    public const string HoverDeclaration = "passenger/hoverDeclaration";

    /// <summary>completionItem/resolve, answered as the server answers it, with its documentation's code's parts
    /// (<see cref="CodeParts"/>).</summary>
    public const string CompletionResolve = "passenger/completionResolve";

    /// <summary>textDocument/signatureHelp, answered as the server answers it, with each signature's label in parts
    /// (<see cref="CodeParts"/>).</summary>
    public const string SignatureHelp = "passenger/signatureHelp";

    /// <summary>The source of a document's diagnostics the extension adds to the server's, in place of its NonLocal one: what
    /// analysing the document's whole project reports in it, by the analyzers that can report outside the document they
    /// analyse alone, at every severity.</summary>
    [IdentifierHome]
    public const string ProjectWideSource = "PassengerProjectWide";
}

/// <summary>The code a C# card shows (a symbol's description, a signature) in the parts Roslyn tags it in, each with the
/// semantic token type the server's legend gives its classification (none for a name it could not bind, a space or
/// punctuation), so the client colours it as the editor colours a file's code: an answer's member beside the words it
/// shows, its texts together the code as shown.</summary>
public static class CodeParts
{
    /// <summary>The answer's member holding the parts: a hover's and a completion item's each block of code, a signature's
    /// its label.</summary>
    public const string Member = "passengerCode";

    /// <summary>A signature's member saying whether it still fits the arguments its call has so far; missing where that
    /// can't be read.</summary>
    public const string Fits = "passengerFits";

    /// <summary>A resolved completion item's member giving each of the overloads it names as its signature's parts; missing
    /// for an item of one.</summary>
    public const string Overloads = "passengerOverloads";

    /// <summary>A resolved completion item's member saying of each overload whether it fits the arguments of a call its name
    /// already makes, each true where it makes none.</summary>
    public const string OverloadFits = "passengerOverloadFits";

    /// <summary>A hover request's member asking for the symbol's whole documentation, true for Quick Documentation's.</summary>
    public const string Whole = "passengerWhole";

    /// <summary>A signature request's member saying that the person asked for Parameter Info, true for its action's: a call
    /// is then answered from inside a body of statements in its arguments too.</summary>
    public const string Asked = "passengerAsked";

    /// <summary>A hover's member giving the symbol's whole documentation where it was asked for and the symbol has some.</summary>
    public const string Documentation = "passengerDocumentation";

    /// <summary>Whether the compact hover can show additional documentation for its symbol.</summary>
    public const string CanExpandDocumentation = "passengerCanExpandDocumentation";

    /// <summary>A hover's member giving what its symbol says a trimmed, ahead-of-time compiled or single-file app may lack
    /// (<see cref="HoverRequirement"/>); missing where it says nothing of it.</summary>
    public const string Requires = "passengerRequires";
}

/// <summary>A symbol's documentation as Quick Documentation shows it whole, past what a hover says of it: each type
/// parameter and parameter with its words, what it returns and its value, each exception with its words, its remarks, its
/// examples and what it says to see also; each as Markdown as the server writes a hover's, its names links to their symbols.
/// The hover then leaves out its own sections of these.</summary>
public sealed record WholeDocumentation(
    [property: JsonPropertyName("typeParameters")] IReadOnlyList<string> TypeParameters,
    [property: JsonPropertyName("parameters")] IReadOnlyList<string> Parameters,
    [property: JsonPropertyName("returns")] string? Returns,
    [property: JsonPropertyName("value")] string? Value,
    [property: JsonPropertyName("exceptions")] IReadOnlyList<string> Exceptions,
    [property: JsonPropertyName("remarks")] string? Remarks,
    [property: JsonPropertyName("examples")] IReadOnlyList<string> Examples,
    [property: JsonPropertyName("seeAlso")] IReadOnlyList<string> SeeAlso);

/// <summary>What a hover's symbol says it may need that a trimmed app (<see cref="RequirementKind.UnreferencedCode"/>), one
/// compiled ahead of time (<see cref="RequirementKind.DynamicCode"/>) or a single-file one
/// (<see cref="RequirementKind.AssemblyFiles"/>) lacks, in its attribute's own words as Markdown, which a card shows after
/// its documentation rather than as an attribute over its signature.</summary>
public sealed record HoverRequirement(
    [property: JsonPropertyName("kind")] RequirementKind Kind,
    [property: JsonPropertyName("message")] string Message);

/// <summary>The attribute a <see cref="HoverRequirement"/> is read from: RequiresUnreferencedCode, RequiresDynamicCode or
/// RequiresAssemblyFiles.</summary>
public enum RequirementKind
{
    UnreferencedCode,
    DynamicCode,
    AssemblyFiles,
}

/// <summary>A link in a C# hover's words to a symbol they name, which the client follows to its declaration: the scheme, then
/// the symbol's key and the words, each escaped, the words after a <c>#</c>.</summary>
public static class SymbolLinks
{
    public const string Scheme = "passenger-symbol";

    public static string Of(string key, string words) => $"{Scheme}:{Uri.EscapeDataString(key)}#{Uri.EscapeDataString(words)}";

    /// <summary>The symbol's key and the words a link names it by; null for a link of another scheme.</summary>
    public static (string Key, string Words)? Read(string link)
    {
        if (!link.StartsWith(Scheme + ":", StringComparison.Ordinal))
        {
            return null;
        }
        string rest = link[(Scheme.Length + 1)..];
        int words = rest.IndexOf('#', StringComparison.Ordinal);
        return words < 0
            ? (Uri.UnescapeDataString(rest), string.Empty)
            : (Uri.UnescapeDataString(rest[..words]), Uri.UnescapeDataString(rest[(words + 1)..]));
    }
}

/// <summary>A stretch of code, its semantic token type, and the symbol key of a navigable hover signature part.</summary>
public sealed record CodePart(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("type")][property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Type,
    [property: JsonPropertyName("declaration")][property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Declaration = null);

/// <summary>A C# completion list asked in two parts: what is in scope first, then the types and extension members of
/// namespaces not imported, which the server lists after every other item and is slowest to find, worked out at once but
/// answered when they come. The parts are one list in one order, the later's sort texts after any of the first's.</summary>
public static class CompletionParts
{
    /// <summary>The request's member asking for the list in parts.</summary>
    public const string Asked = "passengerParts";

    /// <summary>The first part's member giving the id its later part is asked by; missing where none comes.</summary>
    public const string Later = "later";
}

/// <summary>A document's fixes and refactorings asked for in parts, each once the one before has come, so their list shows
/// what comes quickly at once: first what the compiler's own errors offer (a missing using), which needs the compilation
/// alone; next what answers from the code asked about, once the project's analyzers have started; last what must read
/// whole types before it answers (the fixes of analyzers that begin at a symbol or read a file's whole semantic model),
/// and the suppressions.</summary>
public static class CodeActionParts
{
    /// <summary>The member of a request, and of an action to resolve, naming the part.</summary>
    public const string Member = "passengerPart";

    /// <summary>The member of a request, and of an action to resolve, saying how many actions the parts before listed: the
    /// server lists a nested action's choices in place of it while the list holds three actions or fewer, so a part does
    /// as the list would have, so far as it has come.</summary>
    public const string Before = "passengerBefore";

    /// <summary>The member of <see cref="ExtensionMethods.UnboundCodeAction"/>'s answer saying whether the project's
    /// compilation stands, or has stood in the server, so the parts that need it answer soon.</summary>
    public const string Compiled = "compiled";

    /// <summary>The member of <see cref="ExtensionMethods.UnboundCodeAction"/>'s answer holding its actions.</summary>
    public const string Actions = "actions";

    /// <summary>The member of <see cref="ExtensionMethods.UnboundCodeAction"/>'s answer naming the document's project file.</summary>
    public const string Project = "project";

    /// <summary>The member of an <see cref="ExtensionMethods.UnboundCodeAction"/> request asking it as though the project
    /// had yet to compile: a test's way to the list a load's end opens.</summary>
    public const string Uncompiled = "passengerUncompiled";

    /// <summary>The member of an <see cref="ExtensionMethods.UnboundCodeAction"/> request, and of its answer, naming the
    /// refactoring providers found binding at some place, by their types' full names, which that part runs no more.</summary>
    public const string Binding = "passengerBinding";

    /// <summary>The refactorings that read the code as written and bind none of it, answered before the project has
    /// compiled; each is listed again by a later part, which the list leaves out.</summary>
    public const int Unbound = 0;

    public const int First = 1;

    public const int Next = 2;

    public const int Last = 3;
}

/// <summary>The later part of a completion list asked for, by the id its first part gave.</summary>
public sealed record LaterAsked([property: JsonPropertyName(CompletionParts.Later)] long Later);

/// <summary>Files the solution has, by their paths, whose texts as the server holds them are asked for: an edit to a file
/// not open is placed by the server's lines and columns, so it lands where meant only on the text the server read.</summary>
public sealed record TextsAsked([property: JsonPropertyName("paths")] IReadOnlyList<string> Paths);

/// <summary>Each file asked for, with its text's <see cref="TextHash"/> as the server holds it, or null when the server
/// has no document of that path.</summary>
public sealed record TextsHeld([property: JsonPropertyName("texts")] IReadOnlyList<TextHeld> Texts);

public sealed record TextHeld(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("hash")] string? Hash);

/// <summary>Titles the server words, asked by their English: each resource's wording whose English is the title
/// (<paramref name="Whole"/>) or begins with it.</summary>
public sealed record WordingAsked([property: JsonPropertyName("english")] string English, [property: JsonPropertyName("whole")] bool Whole);

public sealed record WordingsAsked([property: JsonPropertyName("asked")] IReadOnlyList<WordingAsked> Asked);

/// <summary>The culture the server speaks, and for each title asked its wordings there, as format strings with holes.</summary>
public sealed record WordingsFound(
    [property: JsonPropertyName("culture")] string Culture,
    [property: JsonPropertyName("formats")] IReadOnlyList<IReadOnlyList<string>> Formats);

/// <summary>Texts the server gave in the language it speaks, asked in English.</summary>
public sealed record EnglishAsked([property: JsonPropertyName("texts")] IReadOnlyList<string> Texts);

/// <summary>Each text asked in English, in the order asked; one the server's resources do not hold as it was given.</summary>
public sealed record EnglishFound([property: JsonPropertyName("texts")] IReadOnlyList<string> Texts);

/// <summary>A server's edits of documents a file of no disk's names (<paramref name="Documents"/>, by the URIs the edit names
/// them by), asked to be taken to the files of the projects' own that source generators made those documents from.</summary>
public sealed record MadeEditsAsked([property: JsonPropertyName("documents")] IReadOnlyList<MadeDocumentEdits> Documents);

/// <summary>One document's edits, in its text as the server holds it.</summary>
public sealed record MadeDocumentEdits(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("edits")] IReadOnlyList<Edit> Edits);

/// <summary>The edits taken to the files the generators' code is made from (<paramref name="Files"/>, by their paths), the
/// URIs of the documents asked of that are generators' (<paramref name="Taken"/>), and why the edits cannot be made where one
/// cannot be placed in such a file (<paramref name="Problem"/>, then no files).</summary>
public sealed record MadeEditsPlaced(
    [property: JsonPropertyName("files")] IReadOnlyList<FileChange> Files,
    [property: JsonPropertyName("taken")] IReadOnlyList<string> Taken,
    [property: JsonPropertyName("problem")] Wording? Problem);

/// <summary>Spans of source generators' documents (<paramref name="Places"/>, by the URIs the server names them by) whose places
/// in the files of the projects' own that the generators' code is written from are asked for.</summary>
public sealed record MadePlacesAsked([property: JsonPropertyName("places")] IReadOnlyList<UriSpan> Places);

/// <summary>Each span asked's place in the file of the project's own its code is written from, in order; null for one written
/// from none.</summary>
public sealed record MadePlacesFound([property: JsonPropertyName("places")] IReadOnlyList<MadePlace?> Places);

/// <summary>A place in a file of a project's own (<paramref name="Path"/>) that a generator's code is written from.</summary>
public sealed record MadePlace([property: JsonPropertyName("path")] string Path, [property: JsonPropertyName("at")] Place At);

/// <summary>The solution's documents written on disk at or after a time, or gone from it since, asked for, and of the files
/// whose change on disk the server is told of (<paramref name="Changed"/>), those that are documents: what the server worked
/// out a moment after may be from those files as they were, until it reads them again or loads their projects again
/// without them.</summary>
public sealed record WrittenAsked(
    [property: JsonPropertyName("since")] DateTime Since,
    [property: JsonPropertyName("changed")] IReadOnlyList<string> Changed);

/// <summary>The documents written since the time asked, and each changed file asked of that is a document, with its text's
/// <see cref="TextHash"/> as the server holds it.</summary>
public sealed record WrittenFound(
    [property: JsonPropertyName("documents")] IReadOnlyList<DocumentWritten> Documents,
    [property: JsonPropertyName("changed")] IReadOnlyList<TextHeld> Changed);

/// <summary>A document of the solution written on disk since the time asked, or gone from it (<paramref name="Gone"/>).</summary>
public sealed record DocumentWritten(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("gone")] bool Gone);

/// <summary>A build ended: the assemblies the solution's projects reference that it wrote are wanted now.</summary>
public sealed record ReferencesAsked;

/// <summary>How many assemblies were read again.</summary>
public sealed record ReferencesTaken([property: JsonPropertyName("read")] int Read);

/// <summary>Files changed on disk, by their paths, of which those the solution's projects reference are asked for.</summary>
public sealed record ReferencedAsked([property: JsonPropertyName("paths")] IReadOnlyList<string> Paths);

/// <summary>The paths asked of that a project references, as an assembly or an analyzer.</summary>
public sealed record ReferencedFound([property: JsonPropertyName("paths")] IReadOnlyList<string> Paths);

/// <summary>A load of projects ended: the source generators' runs it queued are waited for, and nothing read under the
/// folders about to go or move (<paramref name="Passing"/>).</summary>
public sealed record GeneratorsAsked([property: JsonPropertyName("passing")] IReadOnlyList<string> Passing);

/// <summary>The source generators' runs queued when asked have run; the files a project's builds write that the server
/// holds otherwise than the disk, which they read as the server holds them.</summary>
public sealed record GeneratorsRan([property: JsonPropertyName("unread")] IReadOnlyList<string> Unread);

/// <summary>A text's fingerprint as both sides make it: SHA-256 of its characters with every line break as '\n', since a
/// server's line and column are the same whichever break a line ends in (and Passenger holds a CR file's as '\n').</summary>
public static class TextHash
{
    public static string Of(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.Unicode.GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'))));
}

/// <summary>A name as an agent writes it: <c>Name</c>, the names it is in before it (<c>Type.Member</c>,
/// <c>Namespace.Type</c>), an overload by its parameters' types (<c>Member(string, int)</c>, <c>Member()</c>), or a
/// documentation id (<c>M:Namespace.Type.Member(System.String)</c>). A type's generic parameters may be written or left out.
/// Only symbols declared in the solution's own files count, never only in generated ones.</summary>
public sealed record SymbolsAsked([property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("limit")] int Limit);

/// <summary>The symbols found, at most the limit asked, and how many more there were.</summary>
public sealed record SymbolsFound([property: JsonPropertyName("symbols")] IReadOnlyList<NamedSymbol> Symbols, [property: JsonPropertyName("more")] int More);

/// <summary>A place in a library's code the server wrote for Go to Declaration (<see cref="Handlers.LibrarySymbolAt"/>, <see
/// cref="Handlers.LibraryDeclaredHere"/>, <see cref="Handlers.LibraryUsages"/>), by the server's URI of its file.</summary>
public sealed record LibraryCaret([property: JsonPropertyName("uri")] string Uri, [property: JsonPropertyName("at")] Place At);

/// <summary>A file of Passenger's own copy of a library's code for the server to hold (<see cref="Handlers.LibraryHold"/>): its
/// URI as it is opened, the folder its library's version's files are kept in, and the assembly they are of, where known.</summary>
public sealed record LibraryFileGiven(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("entry")] string Entry,
    [property: JsonPropertyName("assembly")] string? Assembly);

/// <summary>A library's source the server reads where it lies for it to hold before the file is opened in it (<see
/// cref="Handlers.LibrarySourceHold"/>), by its URI as it is opened.</summary>
public sealed record LibrarySourceGiven([property: JsonPropertyName("uri")] string Uri);

/// <summary>Whether the server holds a file of a library's code given it (<see cref="Handlers.LibraryHold"/>, <see
/// cref="Handlers.LibrarySourceHold"/>).</summary>
public sealed record LibraryFileHeld([property: JsonPropertyName("held")] bool Held);

/// <summary>A library's type, or a member of it, that a file names (a XAML file, or the compiled code of a C# file), whose
/// declaration is asked for in the compilation of the project holding the file (<see cref="Handlers.LibraryDeclaration"/>):
/// the type by its metadata name (a nested type's after a <c>+</c>), a member by its name and kind, as a documentation id's
/// letter (P, F, M or E), and by its documentation id where the file names one overload of several.</summary>
public sealed record LibraryAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("member")] string? Member,
    [property: JsonPropertyName("kind")] string? Kind,
    [property: JsonPropertyName("id")] string? Id = null);

/// <summary>Where a library's symbol is declared, as Go to Declaration finds it in C# (<see cref="Handlers.LibraryDeclaration"/>)
/// or in the library's code asked from (<see cref="Handlers.LibraryDeclaredHere"/>), or where the solution uses it
/// (<see cref="Handlers.LibraryUsages"/>); none where there is no such symbol, or nothing to show of it.</summary>
public sealed record LibraryDeclared([property: JsonPropertyName("places")] IReadOnlyList<UriSpan> Places);

/// <summary>A symbol as C# shows it (<paramref name="Shown"/>, with its parameters), its kind as LSP names it, its
/// documentation id, the symbol it is in, and its first declaration's place in the solution's own files (null for one
/// declared outside them, a package's or the framework's).</summary>
public sealed record NamedSymbol(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("shown")] string Shown,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("container")] string? Container,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("at")] Place? At)
{
    /// <summary>The server's URI of the source generator's document that declares it, where none of its declarations is in the
    /// solution's own files (<see cref="At"/> its place there); null otherwise.</summary>
    [JsonPropertyName("generated")]
    public string? Generated { get; init; }

    /// <summary>The field or method the MVVM Toolkit makes it of, where it is a property the toolkit's generators make (an
    /// <c>[ObservableProperty]</c> field's, a <c>[RelayCommand]</c> method's command); null otherwise.</summary>
    [JsonPropertyName("madeOf")]
    public NamedSymbol? MadeOf { get; init; }

    /// <summary>The type whose name a constructor or a finalizer is declared and called by; null for any other symbol.</summary>
    [JsonPropertyName("typeNamed")]
    public NamedSymbol? TypeNamed { get; init; }

    /// <summary>The symbol a rename begun at this one's name renames: a constructor's or a finalizer's type, else itself.</summary>
    [JsonIgnore]
    public NamedSymbol Renamed => TypeNamed ?? this;
}

/// <summary>Declarations whose symbols' containers are asked for, each by its name's span as the server names it (a
/// workspace symbol's place).</summary>
public sealed record ContainersAsked([property: JsonPropertyName("declarations")] IReadOnlyList<UriSpan> Declarations);

/// <summary>Each declaration's container, in order, as <see cref="NamedSymbol.Container"/> names it: a member's or a nested
/// type's type, a type's namespace; null for a type in the global namespace, or a place that declares nothing now.</summary>
public sealed record ContainersFound([property: JsonPropertyName("containers")] IReadOnlyList<string?> Containers);

/// <summary>A place in a document as the server counts it: a line and a UTF-16 column, from zero.</summary>
public sealed record Place([property: JsonPropertyName("line")] int Line, [property: JsonPropertyName("character")] int Character);

/// <summary>A span of a document as the server names it: its URI (a source generator's document's own) and its two ends.</summary>
public sealed record UriSpan(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("start")] Place Start,
    [property: JsonPropertyName("end")] Place End);

/// <summary>Spans whose places in the files their code was written in are asked for, and the answer: each in order, a
/// generated document's in the file its generator wrote it from, any other as it was.</summary>
public sealed record WrittenSpans([property: JsonPropertyName("spans")] IReadOnlyList<UriSpan> Spans);

/// <summary>A place naming a partial member, and which of its halves is asked for: the one with its body, or the one that
/// declares it.</summary>
public sealed record HalfAsked([property: JsonPropertyName("at")] UriSpan At, [property: JsonPropertyName("body")] bool Body);

/// <summary>Where the half asked for is named, or null where the place names no other half.</summary>
public sealed record HalfFound([property: JsonPropertyName("half")] UriSpan? Half);

/// <summary>A place in a document naming a type, whose parts source generators made are asked for.</summary>
public sealed record PartsAsked([property: JsonPropertyName("uri")] string Uri, [property: JsonPropertyName("at")] Place At);

/// <summary>Where source generators' parts of a type declare it; none for anything else.</summary>
public sealed record PartsFound([property: JsonPropertyName("parts")] IReadOnlyList<UriSpan> Parts);

/// <summary>Documents source generators made, whose texts are asked for.</summary>
public sealed record GeneratedAsked([property: JsonPropertyName("documents")] IReadOnlyList<GeneratedSource> Documents);

/// <summary>A source generator's document by its URI, and its project's file and name as an earlier answer gave them (or
/// nulls), by which a server started since, whose projects the URI no longer names, finds it by its generator and hint name.</summary>
public sealed record GeneratedSource(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("projectPath")] string? ProjectPath,
    [property: JsonPropertyName("projectName")] string? ProjectName);

/// <summary>Documents source generators make under a file name, for the projects of a name (a project's file without its
/// extension, or its name where it has no file).</summary>
public sealed record GeneratedNameAsked([property: JsonPropertyName("project")] string Project, [property: JsonPropertyName("file")] string File);

/// <summary>Projects by their files, whose source generators' documents are listed.</summary>
public sealed record GeneratedListAsked([property: JsonPropertyName("projects")] IReadOnlyList<string> Projects);

/// <summary>The documents the projects' source generators make now, every target framework's, in no order.</summary>
public sealed record GeneratedListFound([property: JsonPropertyName("files")] IReadOnlyList<GeneratedFile> Files);

/// <summary>A document a source generator makes: its project's file, the target framework of the project's build that
/// makes it (null for a project of one), its generator's type and assembly, its hint name and the URI the server names it by.</summary>
public sealed record GeneratedFile(
    [property: JsonPropertyName("projectPath")] string ProjectPath,
    [property: JsonPropertyName("framework")] string? Framework,
    [property: JsonPropertyName("generator")] string Generator,
    [property: JsonPropertyName("assembly")] string Assembly,
    [property: JsonPropertyName("hint")] string Hint,
    [property: JsonPropertyName("uri")] string Uri);

/// <summary>Each document asked for, in order, or null for one no generator makes now.</summary>
public sealed record GeneratedFound([property: JsonPropertyName("texts")] IReadOnlyList<GeneratedText?> Texts);

/// <summary>A source generator's document as the server holds it now: its URI, its text, its project's file and name, and
/// its generator's type.</summary>
public sealed record GeneratedText(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("projectPath")] string ProjectPath,
    [property: JsonPropertyName("projectName")] string ProjectName,
    [property: JsonPropertyName("generator")] string Generator);

/// <summary>Documents by the URIs the server names them by (a source generator's its own), asked whether each is generated
/// code.</summary>
public sealed record GeneratedDocumentsAsked([property: JsonPropertyName("uris")] IReadOnlyList<string> Uris);

/// <summary>Whether each document asked about is generated code, in order: false for a URI of no C# document.</summary>
public sealed record GeneratedDocumentsFound([property: JsonPropertyName("generated")] IReadOnlyList<bool> Generated);

/// <summary>A C# expression of a MAUI XAML file: its attribute's value as the file writes it, the class the file makes,
/// the <c>x:DataType</c> in scope, for an event's handler the element's type and the event, types by their full metadata
/// names; and each type its code names by a XAML prefix, by its C# name.</summary>
public sealed record MauiExpression(
    [property: JsonPropertyName("value")] string Value,
    [property: JsonPropertyName("root")] string? Root,
    [property: JsonPropertyName("dataType")] string? DataType,
    [property: JsonPropertyName("eventOwner")] string? EventOwner,
    [property: JsonPropertyName("event")] string? Event,
    [property: JsonPropertyName("types")] IReadOnlyDictionary<string, string>? Types = null);

/// <summary>A place in an expression of a MAUI XAML file, by its place in the attribute's value as written.</summary>
public sealed record MauiExpressionAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("expression")] MauiExpression Expression,
    [property: JsonPropertyName("at")] int At);

/// <summary>What completion offers at a place in an expression, and where in the value the text it replaces starts.</summary>
public sealed record MauiCompletions(
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("items")] IReadOnlyList<MauiCompletion> Items);

/// <summary>One thing completion offers: what it shows, what goes in, its kind as Roslyn tags it, what it says beside, and
/// what it sorts by.</summary>
public sealed record MauiCompletion(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("insert")] string Insert,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("detail")] string? Detail,
    [property: JsonPropertyName("sort")] string Sort);

/// <summary>The hover card of a place in an expression, in Markdown, as C#'s hover gives it; null where there is none.</summary>
public sealed record MauiHover([property: JsonPropertyName("markdown")] string? Markdown);

/// <summary>A MAUI XAML file as the editor has it, and its expressions, to be checked as MAUI's source generator and C#'s
/// compiler would.</summary>
public sealed record MauiChecksAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("expressions")] IReadOnlyList<MauiExpression> Expressions);

/// <summary>A MAUI XAML file's expressions, in which the uses of a C# symbol, by its documentation id, are asked for.</summary>
public sealed record MauiUsesAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("expressions")] IReadOnlyList<MauiExpression> Expressions,
    [property: JsonPropertyName("id")] string Id);

/// <summary>Where the expressions asked of name the symbol: each use's expression, by its place in those asked of, and its
/// span in that expression's value.</summary>
public sealed record MauiUsesFound([property: JsonPropertyName("uses")] IReadOnlyList<MauiUse> Uses);

public sealed record MauiUse(
    [property: JsonPropertyName("expression")] int Expression,
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("end")] int End);

/// <summary>What the checks found.</summary>
public sealed record MauiChecksFound([property: JsonPropertyName("checks")] IReadOnlyList<MauiCheck> Checks);

/// <summary>A problem found: the generator's at a place of the file (<paramref name="At"/>, <paramref name="Expression"/>
/// -1), or C#'s in an expression asked of, from <paramref name="Start"/> to <paramref name="End"/> of its value.</summary>
public sealed record MauiCheck(
    [property: JsonPropertyName("expression")] int Expression,
    [property: JsonPropertyName("at")] Place? At,
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("end")] int End,
    [property: JsonPropertyName("error")] bool Error,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);

/// <summary>A XAML page's x:Code blocks, whose C# its compiler puts in the page's class (<paramref name="Class"/>, its x:Class); or a Web
/// Forms page's code, which ASP.NET puts in a class deriving from the page's own.</summary>
public sealed record XamlCode(
    [property: JsonPropertyName("class")] string Class,
    [property: JsonPropertyName("blocks")] IReadOnlyList<XamlCodeBlock> Blocks)
{
    /// <summary>For a Web Forms page, the namespaces it is compiled with, its class deriving from <see cref="Class"/>; null for XAML, whose
    /// blocks are a part of theirs.</summary>
    [JsonPropertyName("derivesWith")]
    public IReadOnlyList<string>? DerivesWith { get; init; }

    /// <summary>Whether the blocks, with what is written around them, are a file of their own, as a .NET Framework view's are
    /// (<see cref="RazorViewAsked"/>); <see cref="Class"/> is then what its class derives from, by which its project is found.</summary>
    [JsonPropertyName("isWhole")]
    public bool IsWhole { get; init; }
}

/// <summary>A Razor file, and the ids of hints its C# was given (<see cref="Handlers.RazorFindings"/>).</summary>
public sealed record RazorFindingsAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("codes")] IReadOnlyList<string> Codes);

/// <summary>The hints of those ids that are about what is written in the file, each where that begins; null for a file of no
/// project's, of which that can't be said.</summary>
public sealed record RazorFindingsFound([property: JsonPropertyName("written")] IReadOnlyList<RazorFinding>? Written);

public sealed record RazorFinding(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("at")] Place At);

/// <summary>A .NET Framework view's text, whose C# is asked for: what its class derives from (<paramref name="Base"/>, a full name), of the
/// model where that <paramref name="TakesModel"/>, the namespaces its configuration gives it, and where the caret is, for completion.</summary>
public sealed record RazorViewAsked(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("base")] string Base,
    [property: JsonPropertyName("takesModel")] bool TakesModel,
    [property: JsonPropertyName("usings")] IReadOnlyList<string> Usings,
    [property: JsonPropertyName("caret")] int? Caret);

/// <summary>A view's C# (<see cref="RazorViewAsked"/>), whose names of actions, controllers and views are asked for: the area it is in and the
/// controller its folder names, null for none, and a place in a name, for what may stand there.</summary>
public sealed record RazorViewNamesAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("code")] XamlCode Code,
    [property: JsonPropertyName("area")] string? Area,
    [property: JsonPropertyName("controller")] string? Controller,
    [property: JsonPropertyName("at")] int? At = null);

/// <summary>The names found, and what may stand at the place asked of.</summary>
public sealed record RazorViewNamesFound(
    [property: JsonPropertyName("names")] IReadOnlyList<RazorViewName> Names,
    [property: JsonPropertyName("offered")] IReadOnlyList<string> Offered);

/// <summary>What a string in a view names.</summary>
public enum RazorNameKind
{
    Action,
    Controller,
    View,

    /// <summary>A view given as another's layout, by its address.</summary>
    Layout,
}

/// <summary>A name between its quotes, by offsets of the view: for an action the controller it is of where that is known, where an action or
/// a controller is declared, and whether there surely is none of the name.</summary>
public sealed record RazorViewName(
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("end")] int End,
    [property: JsonPropertyName("kind")] RazorNameKind Kind,
    [property: JsonPropertyName("value")] string Value,
    [property: JsonPropertyName("controller")] string? Controller,
    [property: JsonPropertyName("declared")] NamedSymbol? Declared,
    [property: JsonPropertyName("missing")] bool Missing)
{
    /// <summary>The documentation ids of all it names, each method of an action's name.</summary>
    [JsonPropertyName("ids")]
    public IReadOnlyList<string> Ids { get; init; } = [];
}

/// <summary>An action of ASP.NET MVC 5, whose names in the folder's C# are asked for: the one a method answers by its own name, the method given by
/// its documentation id and the file that declares it; <paramref name="Action"/>, one that method answers by; or the one a string at a
/// place of the file names. <paramref name="Name"/> is the name it is to have.</summary>
public sealed record ActionNamesAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("id")] string? Id = null,
    [property: JsonPropertyName("action")] string? Action = null,
    [property: JsonPropertyName("at")] Place? At = null,
    [property: JsonPropertyName("name")] string? Name = null);

/// <summary>The action's controller and area, null for none found, and its name; the method that has that name itself, null where each is
/// given it by an attribute; the documentation ids of all that answer by it; where the other methods of the name are declared and called; and where C# names the action by a string, or a
/// view that holds its name.</summary>
public sealed record ActionNamesFound(
    [property: JsonPropertyName("controller")] string? Controller,
    [property: JsonPropertyName("area")] string? Area,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("method")] NamedSymbol? Method,
    [property: JsonPropertyName("ids")] IReadOnlyList<string> Ids,
    [property: JsonPropertyName("others")] IReadOnlyList<CodePlace> Others,
    [property: JsonPropertyName("uses")] IReadOnlyList<ActionNameUse> Uses)
{
    /// <summary>Whether it answers with the view of its own name.</summary>
    [JsonPropertyName("showsOwnView")]
    public bool ShowsOwnView { get; init; }

    /// <summary>Whether another action of the controller has the name it is to have, and answers the same requests.</summary>
    [JsonPropertyName("isTaken")]
    public bool IsTaken { get; init; }
}

/// <summary>A string of the folder's C# that names an action or a view, between its quotes, and the controller and the area it stands in.</summary>
public sealed record ActionNameUse(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("start")] Place Start,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("kind")] RazorNameKind Kind,
    [property: JsonPropertyName("value")] string Value)
{
    [JsonPropertyName("controller")]
    public string? Controller { get; init; }

    [JsonPropertyName("area")]
    public string Area { get; init; } = string.Empty;
}

/// <summary>An x:Code block's code, and for each of its characters and its end the offset in the XAML file it is written at.</summary>
public sealed record XamlCodeBlock(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("writtenOf")] IReadOnlyList<int> WrittenOf)
{
    /// <summary>What is written before the code to make it part of the class, no text of the file's.</summary>
    [JsonPropertyName("before")]
    public string? Before { get; init; }

    /// <summary>As <see cref="Before"/>, after it.</summary>
    [JsonPropertyName("after")]
    public string? After { get; init; }
}

/// <summary>A place in a XAML file's x:Code (an offset of the file, whose text is given), at which completion or the
/// symbol named is asked for.</summary>
public sealed record XamlCodeAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("code")] XamlCode Code,
    [property: JsonPropertyName("at")] int At)
{
    /// <summary>For the signatures at the place: whether the person asked for them (<see cref="CodeParts.Asked"/>).</summary>
    [JsonPropertyName("asked")]
    public bool Asked { get; init; }
}

/// <summary>A XAML file's x:Code, in which the uses of a C# symbol, by its documentation id, are asked for, and with
/// <paramref name="Elsewhere"/> those in the solution's own files too; or those of what is named at a place in it, one of its own variables
/// among them, <paramref name="At"/>.</summary>
public sealed record XamlCodeUsesAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("code")] XamlCode Code,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("elsewhere")] bool Elsewhere = false,
    [property: JsonPropertyName("at")] int? At = null);

/// <summary>Where a XAML file's x:Code names the symbol asked of, its declarations there among them: each name's span,
/// offsets of the file; and, where asked, where the solution's own files name it (<paramref name="Elsewhere"/>).</summary>
public sealed record XamlCodeUsesFound(
    [property: JsonPropertyName("uses")] IReadOnlyList<XamlCodeEdit> Uses,
    [property: JsonPropertyName("elsewhere")] IReadOnlyList<CodePlace>? Elsewhere = null);

/// <summary>A span of a file of the solution's own, in the server's lines.</summary>
public sealed record CodePlace(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("start")] Place Start,
    [property: JsonPropertyName("end")] Place End);

/// <summary>The symbol at a place in a XAML file's x:Code (<paramref name="Asked"/>), to be renamed to <paramref name="Name"/>.</summary>
public sealed record XamlCodeRenameAsked(
    [property: JsonPropertyName("asked")] XamlCodeAsked Asked,
    [property: JsonPropertyName("name")] string Name);

/// <summary>A rename at a place in a XAML file's x:Code: its edits in the file's x:Code (<paramref name="Written"/>) and in
/// the solution's own files (<paramref name="Files"/>); none where no symbol of the solution's own is named there.</summary>
public sealed record XamlCodeRenamed(
    [property: JsonPropertyName("written")] IReadOnlyList<XamlCodeEdit> Written,
    [property: JsonPropertyName("files")] IReadOnlyList<FileChange> Files);

/// <summary>The signatures of the call a place in a XAML file's x:Code is in, as the protocol's signature help writes them;
/// none where it is in no call.</summary>
public sealed record XamlCodeSignaturesFound(
    [property: JsonPropertyName("help")] JsonElement? Help);

/// <summary>A stretch of a XAML file's x:Code from <paramref name="Start"/> to <paramref name="End"/> (offsets of the file),
/// and what it is to be written as (empty for a use found).</summary>
public sealed record XamlCodeEdit(
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("end")] int End,
    [property: JsonPropertyName("text")] string Text);

/// <summary>A XAML file's x:Code, whose C#'s problems are asked for.</summary>
public sealed record XamlCodeChecked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("code")] XamlCode Code);

/// <summary>The problems C# finds in a XAML file's x:Code, each from <paramref name="Start"/> to <paramref name="End"/>, offsets
/// of the file, and its colours as C# gives them.</summary>
public sealed record XamlCodeChecksFound(
    [property: JsonPropertyName("checks")] IReadOnlyList<XamlCodeCheck> Checks,
    [property: JsonPropertyName("colours")] IReadOnlyList<XamlCodeColour> Colours);

/// <summary>What C# colours a stretch of a XAML file's x:Code as, from <paramref name="Start"/> to <paramref name="End"/>
/// (offsets of the file), by the semantic token type the server's own colours name it by.</summary>
public sealed record XamlCodeColour(
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("end")] int End,
    [property: JsonPropertyName("type")] string Type);

/// <summary>The fixes offered of code that stands within markup.</summary>
public sealed record XamlCodeFixesFound(
    [property: JsonPropertyName("fixes")] IReadOnlyList<XamlCodeFix> Fixes);

/// <summary>A fix by its title, in the server's language, and what it changes: the markup's code, by its offsets, the solution's own files,
/// and the namespaces the markup is to import.</summary>
public sealed record XamlCodeFix(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("written")] IReadOnlyList<XamlCodeEdit> Written,
    [property: JsonPropertyName("files")] IReadOnlyList<FileChange> Files,
    [property: JsonPropertyName("namespaces")] IReadOnlyList<string> Namespaces);

public sealed record XamlCodeCheck(
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("end")] int End,
    [property: JsonPropertyName("error")] bool Error,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);

/// <summary>A Razor component's file, whose class is asked for.</summary>
public sealed record ComponentAsked([property: JsonPropertyName("path")] string Path);

/// <summary>The class a Razor component's file makes, and its name's span in the C# Razor generates of the file, where the
/// server takes the class; both null for a file of no project's.</summary>
public sealed record ComponentFound([property: JsonPropertyName("symbol")] NamedSymbol? Symbol, [property: JsonPropertyName("name")] UriSpan? Name);

/// <summary>Projects by their files, whose Razor components' code is asked for.</summary>
public sealed record ComponentsCodeAsked([property: JsonPropertyName("projects")] IReadOnlyList<string> Projects);

/// <summary>The projects asked for that the server has loaded, and the C# Razor's generator makes of each of their Razor
/// components, in no order.</summary>
public sealed record ComponentsCodeFound([property: JsonPropertyName("loaded")] IReadOnlyList<string> Loaded,
    [property: JsonPropertyName("code")] IReadOnlyList<ComponentCode> Code);

/// <summary>A document Razor's generator makes of a component: its project's file, the component's file, and its text, whose
/// line directives map what the component's file writes as C# (its <c>@code</c>) to the file.</summary>
public sealed record ComponentCode(
    [property: JsonPropertyName("projectPath")] string ProjectPath,
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("text")] string Text);

/// <summary>The declarations of a document whose signposts are asked for, each by where its name stands, whether their
/// usages and what inherits from them are counted, and whether the places their usages count are given too.</summary>
public sealed record SignpostsAsked([property: JsonPropertyName("at")] IReadOnlyList<Place> At, [property: JsonPropertyName("usages")] bool Usages,
    [property: JsonPropertyName("inheriting")] bool Inheriting, [property: JsonPropertyName("places")] bool Places = false);

/// <summary>The declarations of a Razor file's <c>@code</c> whose signposts are asked for, their places the file's own.</summary>
public sealed record RazorSignpostsAsked([property: JsonPropertyName("path")] string Path, [property: JsonPropertyName("of")] SignpostsAsked Of);

/// <summary>Each declaration's counts, in the order asked.</summary>
public sealed record SignpostsFound([property: JsonPropertyName("counts")] IReadOnlyList<SignpostCount> Counts);

/// <summary>A declaration's usages in the person's own code, and apart from them in generated code, and how many implement, override
/// or derive from it; null where it was not asked, or nothing may. Asked for, the places of both, in no order.
/// Where none of the person's code uses it, whether something outside the code calls it (<see cref="OutsideCalls"/>).</summary>
public sealed record SignpostCount([property: JsonPropertyName("usages")] int? Usages, [property: JsonPropertyName("inheriting")] int? Inheriting,
    [property: JsonPropertyName("places")] IReadOnlyList<UriSpan>? Places = null, [property: JsonPropertyName("outside")] bool Outside = false,
    [property: JsonPropertyName("generated")] int Generated = 0);

/// <summary>The calls of a document an interceptor takes the place of, asked for: where each ends its name, or with
/// <paramref name="At"/> the interceptor of the one whose name holds that place.</summary>
public sealed record InterceptionsAsked([property: JsonPropertyName("at")] Place? At = null);

/// <summary>A document's intercepted calls, each at the end of the name it is called by, in the order written; asked at a
/// place, that call's alone, with its <paramref name="Interceptor"/>.</summary>
public sealed record InterceptionsFound([property: JsonPropertyName("calls")] IReadOnlyList<Place> Calls,
    [property: JsonPropertyName("interceptor")] Interceptor? Interceptor = null);

/// <summary>The method that takes a call's place: its symbol key, which Go to Interceptor follows to its declaration, and
/// its type and name as code, each part leading to its declaration.</summary>
public sealed record Interceptor([property: JsonPropertyName("key")] string Key, [property: JsonPropertyName("parts")] IReadOnlyList<CodePart> Parts);

/// <summary>Code clones asked for, among the documents under <paramref name="Within"/>'s paths (files, folders or project
/// files; every C# document where it is empty): runs of whole statements of at least <paramref name="Tokens"/> tokens that
/// are the same, or the same but for names and literals, the groups listed from <paramref name="From"/> on, counted from 0
/// the largest first. With a <paramref name="Selection"/>, the runs alike to the statements it covers, of any size.</summary>
public sealed record ClonesAsked(
    [property: JsonPropertyName("within")] IReadOnlyList<string> Within,
    [property: JsonPropertyName("tokens")] int Tokens,
    [property: JsonPropertyName("selection")] CloneRun? Selection = null,
    [property: JsonPropertyName("from")] int From = 0);

/// <summary>The groups of clones listed, the largest first, at most so many from the group asked for on; how many documents
/// were read; how many groups were found in all (<paramref name="Total"/>), those before and after the ones listed too; and
/// why none could be looked for (a selection covering no statement), null where they were.</summary>
public sealed record ClonesFound(
    [property: JsonPropertyName("groups")] IReadOnlyList<CloneGroup> Groups,
    [property: JsonPropertyName("documents")] int Documents,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("problem")] Wording? Problem = null);

/// <summary>Runs of statements alike: the same text (<paramref name="Exact"/>, trivia aside) or the same but for names and
/// literals, the share of their tokens written alike in every one of them (<paramref name="Alike"/>, a percent), and how many
/// statements and tokens each holds. A selection's group has the selection first.</summary>
public sealed record CloneGroup(
    [property: JsonPropertyName("exact")] bool Exact,
    [property: JsonPropertyName("alike")] int Alike,
    [property: JsonPropertyName("statements")] int Statements,
    [property: JsonPropertyName("tokens")] int Tokens,
    [property: JsonPropertyName("clones")] IReadOnlyList<CloneRun> Clones);

/// <summary>A run of statements in a file, from its first statement's start to its last's end, and the member it is in
/// ("Order.Add"); a selection to check has none.</summary>
public sealed record CloneRun(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("start")] Place Start,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("member")] string? Member = null);

/// <summary>A group's clones to share one method: one Extract Method over the first, every other replaced by a call of it,
/// named <paramref name="Name"/>; with <paramref name="Apply"/> false only whether it can be, its problem said where not.</summary>
public sealed record ClonesExtraction(
    [property: JsonPropertyName("clones")] IReadOnlyList<CloneRun> Clones,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("apply")] bool Apply);

/// <summary>The endpoints of minimal APIs whose JSON types the app's options know nothing of, asked for of some projects by their
/// files, or of one source file of theirs.</summary>
public sealed record JsonEndpointsAsked([property: JsonPropertyName("projects")] IReadOnlyList<string> Projects, [property: JsonPropertyName("path")] string? Path = null);

public sealed record JsonEndpointsFound([property: JsonPropertyName("endpoints")] IReadOnlyList<JsonEndpoint> Endpoints);

/// <summary>An endpoint that native AOT answers with an error: its project's file, where the name of what maps it is written, and
/// the types no source-generated context names, as C# shows them.</summary>
public sealed record JsonEndpoint(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("start")] Place Start,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("types")] IReadOnlyList<string> Types);

/// <summary>Where the caret is: what a describing message asks about.</summary>
public sealed record Caret([property: JsonPropertyName("at")] Place At);

/// <summary>The types a document's project can name asked for (<see cref="Handlers.ImportableTypes"/>).</summary>
public sealed record ImportablesAsked;

/// <summary>The types a document's project can name, by namespace, each by its metadata name (<c>List`1</c>): the
/// namespaces every file of it imports, the names its global usings alias, whether any of them imports a type's members,
/// and every name a type nested in another bears; and the project's file. Where the server gave them already this
/// session as the project's declarations stand, the project's file alone comes.</summary>
public sealed record Importables(
    [property: JsonPropertyName("project")] string? Project,
    [property: JsonPropertyName("imported")] IReadOnlyList<string>? Imported,
    [property: JsonPropertyName("aliased")] IReadOnlyList<string>? Aliased,
    [property: JsonPropertyName("statics")] bool Statics,
    [property: JsonPropertyName("nested")] IReadOnlyList<string>? Nested,
    [property: JsonPropertyName("namespaces")] IReadOnlyList<ImportableNamespace>? Namespaces);

/// <summary>A namespace's types a project can name, by their metadata names; the global namespace's under the empty name.</summary>
public sealed record ImportableNamespace(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("types")] IReadOnlyList<string> Types);

/// <summary>A document's usings asked to be tidied (<see cref="Handlers.TidyUsings"/>).</summary>
public sealed record UsingsAsked;

/// <summary>A document's usings tidied (<see cref="Handlers.TidyUsings"/>): whether any nothing needs went, whether those
/// left were put in order, and the edits that make both.</summary>
public sealed record UsingsTidied(
    [property: JsonPropertyName("removed")] bool Removed,
    [property: JsonPropertyName("sorted")] bool Sorted,
    [property: JsonPropertyName("made")] Refactored Made);

/// <summary>The aliases a parameter list names (<see cref="ParameterAliases"/>).</summary>
public sealed record AliasesFound([property: JsonPropertyName("aliases")] IReadOnlyList<AliasFound> Aliases);

/// <summary>An alias by its name, and the type it stands for written whole (<c>global::System.Guid</c>).</summary>
public sealed record AliasFound([property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("target")] string Target);

/// <summary>The type of the expression at a caret as C# writes it there (<see cref="Handlers.ExpressionType"/>); null for none.</summary>
public sealed record ExpressionTyped([property: JsonPropertyName("type")] string? Type);

/// <summary>What Inspect This offers of the symbol at a caret (<see cref="Handlers.InspectAt"/>): its name, its value's place
/// to follow where it comes from and goes to (a variable, a parameter, a field, a property or what a method returns), and
/// whether it has callers and callees, or supertypes and subtypes; no name where no symbol is there.</summary>
public sealed record Inspected(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("value")] ValueFlowItem? Value,
    [property: JsonPropertyName("calls")] bool Calls,
    [property: JsonPropertyName("types")] bool Types);

/// <summary>A place a value comes from or goes to: the code there (its line), what holds the value there, its kind as the
/// language server protocol numbers a symbol's, its file and place, its span in the file and its symbol's key to follow it
/// on, the place it was found from (<see cref="Parent"/>, its own parent left out) and whether it is the caret's own.</summary>
public sealed record ValueFlowItem(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("detail")] string Detail,
    [property: JsonPropertyName("kind")] int Kind,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("from")] Place From,
    [property: JsonPropertyName("to")] Place To,
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("length")] int Length,
    [property: JsonPropertyName("symbol")] string Symbol,
    [property: JsonPropertyName("root")] bool Root,
    [property: JsonPropertyName("parent")] ValueFlowItem? Parent);

/// <summary>Where a place's value comes from (<paramref name="Origins"/>), or where it goes (<see cref="Handlers.ValueFlow"/>).</summary>
public sealed record ValueFlowAsked([property: JsonPropertyName("item")] ValueFlowItem Item, [property: JsonPropertyName("origins")] bool Origins);

/// <summary>The places a value comes from or goes to, one level of them.</summary>
public sealed record ValueFlowFound([property: JsonPropertyName("items")] IReadOnlyList<ValueFlowItem> Items);

/// <summary>Every rule the solution's and its projects' analyzers report, to run one by name (<see cref="Handlers.Inspections"/>).</summary>
public sealed record InspectionsAsked;

/// <summary>The rules, each once, by id.</summary>
public sealed record InspectionsFound([property: JsonPropertyName("rules")] IReadOnlyList<EditorConfigDiagnostic> Rules);

/// <summary>One rule run over every C# project, whatever its severity (<see cref="Handlers.RunInspection"/>).</summary>
public sealed record InspectionAsked([property: JsonPropertyName("id")] string Id);

/// <summary>A place a rule reports: its file and place in the server's lines, what it says there, its severity there as
/// .editorconfig writes it (none or silent where it is turned off), and its project.</summary>
public sealed record InspectionPlace(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("project")] string Project);

/// <summary>Where a rule reports, each place once, how many projects run an analyzer of it, and the projects in which one threw,
/// so what it reports there isn't known.</summary>
public sealed record InspectionFound(
    [property: JsonPropertyName("places")] IReadOnlyList<InspectionPlace> Places,
    [property: JsonPropertyName("projects")] int Projects,
    [property: JsonPropertyName("threw")] IReadOnlyList<InspectionThrew> Threw);

/// <summary>A project in which a rule's analyzer threw, and what it threw first, as it says it.</summary>
public sealed record InspectionThrew(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("why")] string Why);

/// <summary>The symbol at a caret named whole, its namespace and the types it is in before it (<see cref="Handlers.SymbolReference"/>):
/// <c>Shop.Pet.Describe</c>; null where the caret stands on no symbol named apart from its method (a local, a parameter).</summary>
public sealed record SymbolReferenced([property: JsonPropertyName("reference")] string? Reference);

/// <summary>The type C# expects at a caret, as written there, and the names in reach there whose type fits it (<see
/// cref="Handlers.TypeFits"/>): locals, parameters, fields, properties, methods by what they return, an enum's type for its
/// members; no type where none is expected.</summary>
public sealed record FittingNames(
    [property: JsonPropertyName("expected")] string? Expected,
    [property: JsonPropertyName("names")] IReadOnlyList<string> Names);

/// <summary>Where Go to Declaration goes in Aspire's code: an AddProject call's project file, or the AppHost's file and the
/// place (<paramref name="At"/>) its Add call names a resource a service reads; a null path when neither can be proven.</summary>
public sealed record AspireProjectTarget([property: JsonPropertyName("path")] string? Path, [property: JsonPropertyName("at")] Place? At = null);

/// <summary>Semantic Aspire help; a caret requests resource-name completion as well as diagnostics. A service of an AppHost
/// of another language than C# is given that AppHost's graph as Passenger read it (<paramref name="Given"/>), in place of one
/// the solution's C# AppHosts prove.</summary>
public sealed record AspireHelpRequest([property: JsonPropertyName("at")] Place? At, bool Explain = false, AspireGivenGraph? Given = null);

/// <summary>An AppHost of another language than C# as Passenger read it, given a service's help: its file, its resources,
/// the references it gives and the resources whose environment it sets by hand.</summary>
public sealed record AspireGivenGraph(string AppHost, IReadOnlyList<AspireGivenResource> Resources, IReadOnlyList<AspireGivenEdge> Edges, IReadOnlyList<string> Environed);

/// <summary>A resource of a given graph: its name, the project it runs (a .NET service's, by its full path), whether it
/// gives a connection string or is found by service discovery, and whether its AppHost keeps it in a name, by which a
/// reference to it or from it can be written.</summary>
public sealed record AspireGivenResource(string Name, string? Project, bool Connection, bool Discovery, bool Kept);

/// <summary>A reference a given graph's AppHost gives: <paramref name="Service"/> is given <paramref name="Target"/>.</summary>
public sealed record AspireGivenEdge(string Service, string Target);

/// <summary>The selected missing edge; its identity is checked again against the current semantic graph.</summary>
public sealed record AspireFixRequest(Place At, string Service, string Resource);

/// <summary>A proven absent AppHost reference, with its source range and proposed workspace change; none for a given graph's,
/// whose AppHost Passenger writes in its own language.</summary>
public sealed record AspireMissingReference(Place Start, Place End, string Service, string Resource, Refactored? Fix);

/// <summary>A connection string a service reads by a name no resource of its AppHost has: where the name is (its characters
/// within the string when it is written plainly, <paramref name="Exact"/>, else the whole expression), the name, the
/// service's project, whose settings may give it, and the names of the AppHost's resources that give connection strings.</summary>
public sealed record AspireUnknownConnection(Place Start, Place End, string Name, bool Exact, string Project, IReadOnlyList<string> Declared);

/// <summary>Names valid at the caret's string argument, references missing from this service's AppHost, and the connection
/// strings it reads that no resource of the AppHost is named.</summary>
public sealed record AspireHelp(Place? Start, Place? End, IReadOnlyList<string> Names, IReadOnlyList<AspireMissingReference> Missing, string? Evidence = null,
    IReadOnlyList<AspireUnknownConnection>? Unknown = null);

/// <summary>Rename of the resource whose name is at a place: described (no new name), or made with the new name; in a
/// service of an AppHost of another language, by that AppHost's graph (<paramref name="Given"/>), the AppHost's own names
/// left to Passenger.</summary>
public sealed record AspireRenameRequest([property: JsonPropertyName("at")] Place At, [property: JsonPropertyName("newName")] string? NewName = null,
    AspireGivenGraph? Given = null);

/// <summary>A resource of an AppHost of another language renamed where its services read it: the AppHost's graph, the
/// resource's name and the new one.</summary>
public sealed record AspireRenameReadsRequest(AspireGivenGraph Given, string Name, string NewName);

/// <summary>The resource a rename would rename, by its name and the stretch of it at the place asked (none where no resource's
/// name is), and once a new name is given, what renaming it changes or why it does not.</summary>
public sealed record AspireRenaming(string? Name, Place? Start, Place? End, Refactored? Made);

/// <summary>An AppHost file's parameters that take their value from its configuration alone are asked for.</summary>
public sealed record AspireParametersRequest;

/// <summary>A parameter an AppHost declares with no value of its own: its name, whether it is a secret, and where its name is.</summary>
public sealed record AspireParameter(string Name, bool Secret, Place Start, Place End);

/// <summary>The parameters an AppHost's file declares that take their value from its configuration alone.</summary>
public sealed record AspireParametersFound(IReadOnlyList<AspireParameter> Parameters);

/// <summary>An AppHost file's names Aspire refuses are asked for.</summary>
public sealed record AspireNamesRequest;

/// <summary>A name an AppHost's file adds a resource by that Aspire refuses: where it is written and why.</summary>
public sealed record AspireNameProblem(Place Start, Place End, Wording Problem);

/// <summary>The names an AppHost's file adds resources by that Aspire refuses (<see cref="AspireServices.AddedNameProblems"/>).</summary>
public sealed record AspireNamesFound(IReadOnlyList<AspireNameProblem> Problems);

/// <summary>The projects whose code's connection-string reads are asked for, by their project files' paths, and with
/// <paramref name="Keys"/> every configuration key their code reads or binds too (<see cref="ConfigurationKey"/>); with
/// <paramref name="File"/>, only what that file's code in them reads.</summary>
public sealed record ConnectionReadsRequest(
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects,
    [property: JsonPropertyName("keys")] bool Keys = false,
    [property: JsonPropertyName("file")] string? File = null);

/// <summary>A configuration key a project's code reads or binds, as .NET's configuration names it (sections joined by ':',
/// <c>*</c> for any item of a collection or key of a dictionary): what reads it (<see cref="ConfigurationKinds"/>), the type
/// it is read as (<see cref="ConfigurationTypes"/>, with that type's name in C# and an enum's names), whether the read has
/// a default or its result is checked for null (or, for an options property, whether it has a value of its own), and where
/// it is written: the string naming it in a read or a binding, the property's name in an options class (none for one of a
/// library's), the stretch the name's characters in a plainly written string. For an options property with an initializer,
/// <paramref name="Initial"/> is its value as JSON, empty where the code works it out.</summary>
public sealed record ConfigurationKey(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("typeName")] string TypeName,
    [property: JsonPropertyName("guarded")] bool Guarded,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("at")] Place? At,
    [property: JsonPropertyName("end")] Place? End,
    [property: JsonPropertyName("values")] IReadOnlyList<string>? Values = null,
    [property: JsonPropertyName("owner")] string? Owner = null,
    [property: JsonPropertyName("initial")] string? Initial = null);

/// <summary>What reads a configuration key: a value read by its key (an indexer, GetValue, GetConnectionString, a section's
/// Value), a section (GetSection, and GetRequiredSection, which throws without one), an options class bound to a section
/// (Configure, Bind, BindConfiguration, Get), or one of that class's properties.</summary>
public static class ConfigurationKinds
{
    public const string Read = "read";
    public const string Section = "section";
    public const string Binding = "binding";
    public const string Option = "option";
}

/// <summary>What a configuration key's value is read as.</summary>
public static class ConfigurationTypes
{
    public const string String = "string";
    public const string Boolean = "boolean";
    public const string Number = "number";
    public const string Enum = "enum";
    public const string Object = "object";
    public const string Array = "array";
    public const string Dictionary = "dictionary";
}

/// <summary>A connection string a project's code reads: the project's file, the name it reads, and the file and the stretch
/// where the name is written (the string or constant naming it).</summary>
public sealed record ConnectionRead(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End);

/// <summary>The connection strings the projects asked for read, each where it is read, and when asked the configuration
/// keys they read or bind, the JSON files their code adds to its configuration by name, and the projects whose code gives
/// configuration in a way its files do not show (<see cref="ConfigurationSource.Unseen"/>); none of a project the server has
/// not loaded.</summary>
public sealed record ConnectionReadsFound(
    [property: JsonPropertyName("reads")] IReadOnlyList<ConnectionRead> Reads,
    [property: JsonPropertyName("keys")] IReadOnlyList<ConfigurationKey>? Keys = null,
    [property: JsonPropertyName("files")] IReadOnlyList<ConfigurationFile>? Files = null,
    [property: JsonPropertyName("unseen")] IReadOnlyList<string>? Unseen = null);

/// <summary>A JSON file a project's code adds to its configuration (AddJsonFile): the project's file, and the file's path
/// as the code writes it, <c>*</c> standing for each part the code fills in as it runs (an interpolated environment's name).</summary>
public sealed record ConfigurationFile(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("path")] string Path);

/// <summary>A C# or Razor file whose localized strings are asked for, by its path.</summary>
public sealed record LocalizedReadsRequest([property: JsonPropertyName("path")] string Path);

/// <summary>A resource whose strings code reads, as its files are found: the name ResourceManager looks it up by
/// (<c>Shop.Pages.Home</c>), what reads it (<see cref="LocalizedKinds"/>), the type as the code names it, the project whose
/// .resx files it is and that project's root namespace (which MSBuild names them under), and the files' base paths beside the
/// code (<c>Folder/Name</c>, no culture or extension) that name it whatever their folder: a .cs file's of its type's name, by
/// MSBuild's DependentUpon convention, and a generated class's .resx beside its Designer file.</summary>
public sealed record LocalizedResource(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("rootNamespace")] string RootNamespace,
    [property: JsonPropertyName("beside")] IReadOnlyList<string> Beside);

/// <summary>What reads a resource's strings: a localizer of a type (<c>IStringLocalizer&lt;T&gt;</c>, <c>IHtmlLocalizer&lt;T&gt;</c>),
/// which shows the key itself where no file gives it, or a class a .resx generates, whose neutral file gives every key.</summary>
public static class LocalizedKinds
{
    public const string Localizer = "localizer";
    public const string Class = "class";
}

/// <summary>A key a file reads, of the resource at <paramref name="Resource"/> in the answer's list, and where it is written: a
/// string's characters, a generated property's name (<paramref name="Exact"/>), else the whole expression giving it.</summary>
public sealed record LocalizedKey(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("resource")] int Resource,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("exact")] bool Exact);

/// <summary>The keys a file reads, each where it is read, and the resources they are of.</summary>
public sealed record LocalizedReadsFound(
    [property: JsonPropertyName("keys")] IReadOnlyList<LocalizedKey> Keys,
    [property: JsonPropertyName("resources")] IReadOnlyList<LocalizedResource> Resources);

/// <summary>The identifier JS interop imports a module by, whose argument is the module's path.</summary>
public static class JsInteropNames
{
    public const string Import = "import";
}

/// <summary>A C# or Razor file whose calls of JavaScript are asked for, by its path.</summary>
public sealed record JsInteropRequest([property: JsonPropertyName("path")] string Path);

/// <summary>A call of JavaScript a file makes through JS interop: the identifier it calls ("app.greet", or "import" for a
/// module's import), where its string is written, and the module's path ("./Components/Pages/Map.razor.js") that an
/// object reference it is called on was imported from, or that an import gives; null where none is known.</summary>
public sealed record JsInteropCall(
    [property: JsonPropertyName("identifier")] string Identifier,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("module")] string? Module);

/// <summary>The calls of JavaScript a file makes, and the project files of its projects and those near them (referenced, or
/// referencing them), its own first, whose scripts they may call.</summary>
public sealed record JsInteropFound(
    [property: JsonPropertyName("calls")] IReadOnlyList<JsInteropCall> Calls,
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects);

/// <summary>A C# file of a Godot project asked about, by its path, with what of the project's scenes its answer is read
/// against: engine classes by Godot's names, scripts by res:// path, and the signals and methods of nodes the scenes
/// connect, each named on an engine class or a script.</summary>
public sealed record GodotCodeRequest(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("engine")] IReadOnlyList<string> Engine,
    [property: JsonPropertyName("scripts")] IReadOnlyList<string> Scripts,
    [property: JsonPropertyName("signals")] IReadOnlyList<GodotMemberAsked> Signals,
    [property: JsonPropertyName("methods")] IReadOnlyList<GodotMemberAsked> Methods)
{
    /// <summary>The properties the scenes set on nodes of C# scripts, by the names they write, each on its node's script.</summary>
    [JsonPropertyName("properties")]
    public IReadOnlyList<GodotMemberAsked> Properties { get; init; } = [];
}

/// <summary>A signal or method of a node, by its name as a scene writes it, on the node's script (res://) where it has one,
/// else on its engine class.</summary>
public sealed record GodotMemberAsked(
    [property: JsonPropertyName("engine")] string? Engine,
    [property: JsonPropertyName("script")] string? Script,
    [property: JsonPropertyName("name")] string Name);

/// <summary>What a Godot project's C# file holds that its scenes speak of: its classes Godot can run, its calls of
/// GetNode, its res:// paths, the strings Godot's calls take naming signals, methods and properties; and what was asked of
/// the project's types, each list in the order asked.</summary>
public sealed record GodotCodeFound(
    [property: JsonPropertyName("classes")] IReadOnlyList<GodotClassFound> Classes,
    [property: JsonPropertyName("calls")] IReadOnlyList<GodotNodeCall> Calls,
    [property: JsonPropertyName("resources")] IReadOnlyList<GodotPathRead> Resources,
    [property: JsonPropertyName("engine")] IReadOnlyList<GodotChain> Engine,
    [property: JsonPropertyName("scripts")] IReadOnlyList<GodotChain?> Scripts,
    [property: JsonPropertyName("signals")] IReadOnlyList<GodotSignature?> Signals,
    [property: JsonPropertyName("methods")] IReadOnlyList<GodotSignature?> Methods)
{
    public static readonly GodotCodeFound None = new([], [], [], [], [], [], []);

    [JsonPropertyName("strings")]
    public IReadOnlyList<GodotStringRead> Strings { get; init; } = [];

    [JsonPropertyName("kinds")]
    public IReadOnlyList<GodotKindRead> Kinds { get; init; } = [];

    /// <summary>The names of the file's <see cref="Kinds"/> that a call elsewhere in the project's code adds, so they
    /// are defined though no file of Godot's says them.</summary>
    [JsonPropertyName("added")]
    public IReadOnlyList<GodotKindAdded> Added { get; init; } = [];

    /// <summary>Each property asked for (<see cref="GodotCodeRequest.Properties"/>) as its node's script or engine class has
    /// it, in the order asked; null for one neither has.</summary>
    [JsonPropertyName("properties")]
    public IReadOnlyList<GodotSignature?> Properties { get; init; } = [];
}

/// <summary>What a string Godot's calls take names that a Godot project defines outside its code: an input action
/// (project.godot's [input]), a group (its scenes' nodes'), an animation (an animation library of its scenes, or an animated
/// sprite's SpriteFrames), an autoload (project.godot's [autoload], a GetNode path's /root/Name), a shader parameter (a
/// shader's uniform), a translation's key (the CSV and PO files project.godot lists), an AnimationTree's parameter (its tree's
/// <c>parameters/…</c> path) or a global shader uniform (project.godot's [shader_globals]); or a layer, by its number
/// (project.godot's [layer_names] names it); or a theme item of each kind a control or window looks up by its class (Godot's
/// default theme, the project's themes).</summary>
public enum GodotStringKind
{
    Action,
    Group,
    Animation,
    Autoload,
    ShaderParameter,
    Translation,
    Layer,
    TreeParameter,
    ShaderGlobal,
    ThemeColor,
    ThemeConstant,
    ThemeFont,
    ThemeFontSize,
    ThemeIcon,
    ThemeStyle,
}

/// <summary>A string of a kind as the file gives it to Godot's call (<c>Input.IsActionPressed("jump")</c>): what it names
/// and where its characters are written (when <paramref name="Exact"/>), whether the call adds it (<c>AddToGroup</c>,
/// <c>InputMap.AddAction</c>), the class it is written in (by its index in the answer's), and the object the call is made
/// on where the code tells it: a node by its path from the node the class runs on, or by the <c>[Export]</c> member a scene
/// sets to it, and for a material the node's property holding it (<c>material</c>); none where it is not told. A layer's
/// name is its number as written in decimal, and its member the layers Godot numbers it among (<c>2d_physics</c>). A theme
/// item's member is the theme type it is looked up in (the receiver's engine class, or the type the call names), and its
/// node "." where the call is made on the class's own node with no type named.</summary>
public sealed record GodotKindRead(
    [property: JsonPropertyName("kind")] GodotStringKind Kind,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("exact")] bool Exact,
    [property: JsonPropertyName("adds")] bool Adds,
    [property: JsonPropertyName("class")] int Class,
    [property: JsonPropertyName("node")] string? Node,
    [property: JsonPropertyName("export")] string? Export,
    [property: JsonPropertyName("member")] string? Member);

/// <summary>The strings a C# file of a Unity project names its project's names by (<see cref="Handlers.UnityNames"/>), by its path.</summary>
public sealed record UnityNamesAsked([property: JsonPropertyName("path")] string Path);

/// <summary>What a Unity project defines outside its code that a script's string may name: a tag or layer (TagManager.asset),
/// a scene (EditorBuildSettings.asset), an Input Manager axis or button (InputManager.asset), or an Input System action (an
/// .inputactions asset).</summary>
public enum UnityNameKind
{
    Tag,
    Layer,
    Scene,
    Input,
    Action,
}

/// <summary>A string naming one of a Unity project's names: its kind, its value, where its characters are and whether they
/// are its value as written (no escape, not verbatim), so a fix or completion may write over them.</summary>
public sealed record UnityNameRead(
    [property: JsonPropertyName("kind")] UnityNameKind Kind,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("exact")] bool Exact);

public sealed record UnityNamesFound([property: JsonPropertyName("names")] IReadOnlyList<UnityNameRead> Names);

/// <summary>A field or method of the solution's code, by its documentation id and a file declaring it, whose places in a Unity
/// project's assets are asked for (<see cref="Handlers.UnityStored"/>).</summary>
public sealed record UnityStoredAsked([property: JsonPropertyName("path")] string Path, [property: JsonPropertyName("id")] string Id);

/// <summary>A type whose objects may store a field or call a method: its whole name (namespace and name), its own name, the
/// files declaring it, and the property path the field takes from it (<c>speed</c>, <c>stats.hp</c>,
/// <c>waves.Array.data[].count</c>), or the method's name.</summary>
public sealed record UnityStore(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("files")] IReadOnlyList<string> Files,
    [property: JsonPropertyName("path")] string Path);

public sealed record UnityStoredFound([property: JsonPropertyName("stores")] IReadOnlyList<UnityStore> Stores);

/// <summary>A member an asset names on the objects of a script (its file, and its class's name there): a field by its
/// property path (<c>stats.hp</c>), or a <paramref name="Method"/> by its name (<see cref="Handlers.UnityMember"/>).</summary>
public sealed record UnityMemberAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("member")] string Member,
    [property: JsonPropertyName("method")] bool Method);

public sealed record GodotKindAdded([property: JsonPropertyName("kind")] GodotStringKind Kind, [property: JsonPropertyName("name")] string Name);

/// <summary>Each string of a kind naming the name asked for: its file, where the name's characters lie, and as
/// <see cref="GodotKindRead"/> tells it, the scripts its class runs as (res://) and the object its call is made on.</summary>
public sealed record GodotKindUses([property: JsonPropertyName("uses")] IReadOnlyList<GodotKindUse> Uses);

public sealed record GodotKindUse(
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("scripts")] IReadOnlyList<string> Scripts,
    [property: JsonPropertyName("node")] string? Node,
    [property: JsonPropertyName("export")] string? Export,
    [property: JsonPropertyName("member")] string? Member)
{
    /// <summary>For a string a call passes the member's arguments after (<c>Call("f", 1)</c>, <c>CallDeferred</c>,
    /// <c>Rpc</c>, <c>EmitSignal</c>), those arguments as written; null for any other use.</summary>
    [JsonPropertyName("rest")]
    public GodotCallRest? Rest { get; init; }
}

/// <summary>The arguments a call passes after the string naming a method or signal: which call it is, where the text from
/// the end of the string's argument to the call's closing parenthesis lies, and each argument as written.</summary>
public sealed record GodotCallRest(
    [property: JsonPropertyName("call")] string Call,
    [property: JsonPropertyName("from")] Place From,
    [property: JsonPropertyName("to")] Place To,
    [property: JsonPropertyName("arguments")] IReadOnlyList<string> Arguments);

/// <summary>The strings of a kind naming one name, asked for in the C# of a Godot project: the projects in its folder and those
/// building its game wherever they lie (<paramref name="Projects"/>, by project file).</summary>
public sealed record GodotKindAsked(
    [property: JsonPropertyName("folder")] string Folder,
    [property: JsonPropertyName("kind")] GodotStringKind Kind,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects);

/// <summary>The strings Godot's calls take naming a member of a kind by a name on an engine class's object, asked for in the
/// C# of a Godot project, as <see cref="GodotKindAsked"/> reads it.</summary>
public sealed record GodotNameStringsAsked(
    [property: JsonPropertyName("folder")] string Folder,
    [property: JsonPropertyName("kind")] GodotNameKind Kind,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects);

/// <summary>A string Godot's calls take naming a signal, a method or a property (<c>EmitSignal("Scored")</c>,
/// <c>new Callable(this, "OnScored")</c>, <c>Set("Speed", 2)</c>), as the file gives it: what it names, where it is written
/// (its characters, when <paramref name="Exact"/>), the class of the object it names it on as shown, whether that is a
/// script's class (whose members the code declares, so one it lacks is known missing), the member found, how many
/// arguments an EmitSignal gives the signal or a Call the method (null for another call, or one given as an array), and, for a Callable's method
/// given to a Connect of a signal named by a string, that string's read by its index among these.</summary>
public sealed record GodotStringRead(
    [property: JsonPropertyName("kind")] GodotNameKind Kind,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("exact")] bool Exact,
    [property: JsonPropertyName("on")] string On,
    [property: JsonPropertyName("script")] bool Script,
    [property: JsonPropertyName("found")] GodotSignature? Found,
    [property: JsonPropertyName("given")] int? Given,
    [property: JsonPropertyName("signal")] int? Signal)
{
    /// <summary>The class it is written in, by its index in the answer's; -1 outside them.</summary>
    [JsonPropertyName("class")]
    public int Class { get; init; } = -1;

    /// <summary>For a member named on an engine class's object, the node the object is as the code tells it: by its path from
    /// the node the class runs on, or by the <c>[Export]</c> member a scene sets to it; null where it does not tell.</summary>
    [JsonPropertyName("node")]
    public string? Node { get; init; }

    [JsonPropertyName("export")]
    public string? Export { get; init; }

    /// <summary>For a signal a Connect is given, the C# method its Callable calls (by a string, MethodName, nameof, or a method
    /// group given to Callable.From); null where it is none of those.</summary>
    [JsonPropertyName("handler")]
    public GodotSignature? Handler { get; init; }

    /// <summary>For a method a Callable names that a Connect is given, the C# signal it is connected to where the Connect
    /// names it otherwise than by a string (SignalName, a constant); null otherwise.</summary>
    [JsonPropertyName("connected")]
    public GodotSignature? Connected { get; init; }

    /// <summary>For a member an engine class's object lacks, the engine classes asked of (<see cref="GodotCodeRequest.Engine"/>)
    /// deriving from its class that have it, by Godot's names.</summary>
    [JsonPropertyName("engines")]
    public IReadOnlyList<string> Engines { get; init; } = [];
}

/// <summary>A class of the file that derives from GodotObject: its name, full name and where its name is written, its first
/// engine class by Godot's name, the scripts its code runs as (res://: its own, and those of the classes deriving from it),
/// and its <c>[Export]</c> members and <c>[Signal]</c> delegates (by the signal's name, the delegate's less EventHandler).</summary>
public sealed record GodotClassFound(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("fullName")] string FullName,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("engine")] string? Engine,
    [property: JsonPropertyName("scripts")] IReadOnlyList<string> Scripts,
    [property: JsonPropertyName("exports")] IReadOnlyList<GodotMember> Exports,
    [property: JsonPropertyName("signals")] IReadOnlyList<GodotMember> Signals);

/// <summary>A member a class declares, by the name a scene writes it by: its type or parameters as shown, and where its name
/// is written, in the file asked of or another.</summary>
public sealed record GodotMember(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("shown")] string Shown,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End)
{
    /// <summary>For an exported member a scene sets to a node by its path, the type that node must be: a NodePath's any
    /// node, a node type's that type; null for any other member.</summary>
    [JsonPropertyName("node")]
    public GodotTypeRef? Node { get; init; }

    /// <summary>For an exported member, what Godot's inspector takes it as: its Variant type (by its number), its hint and
    /// hint string (an enum's names and values, an <c>[Export]</c>'s own), and its default where the code writes it as a
    /// constant, in Godot's variant text; null for any other member.</summary>
    [JsonPropertyName("inspected")]
    public GodotExported? Inspected { get; init; }
}

/// <summary>An exported member as Godot's inspector takes it (<see cref="GodotMember.Inspected"/>).</summary>
public sealed record GodotExported(
    [property: JsonPropertyName("type")] int Type,
    [property: JsonPropertyName("hint")] long Hint,
    [property: JsonPropertyName("hintString")] string HintString,
    [property: JsonPropertyName("default")] string? Default);

/// <summary>A call of GetNode or GetNodeOrNull on the node the code runs on: the path it is given and where its string is
/// written (its characters, when <paramref name="Exact"/>: a string written as it says, no escape in it), the class it is
/// called in (by its index in the answer's), and the type it asks for; none for the call that takes no type.
/// <paramref name="Literal"/> says one not exact is a string literal all the same, plain or verbatim, whole from At to End.</summary>
public sealed record GodotNodeCall(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("exact")] bool Exact,
    [property: JsonPropertyName("class")] int Class,
    [property: JsonPropertyName("type")] GodotTypeRef? Type,
    [property: JsonPropertyName("orNull")] bool OrNull,
    [property: JsonPropertyName("literal")] bool Literal = false);

/// <summary>A type as a node's is matched against it: an engine class by Godot's name, else a class or interface of the
/// code by its full name; with its name as shown.</summary>
public sealed record GodotTypeRef(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("engine")] bool Engine,
    [property: JsonPropertyName("shown")] string Shown);

/// <summary>A res:// path or uid:// name a string of the file gives, and where its characters are written.</summary>
public sealed record GodotPathRead(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End);

/// <summary>An engine class or a script asked for: the types a node of it is, itself first (Godot's names for an engine
/// class's; full names, its interfaces too, for a script's class), and a script's first engine class by Godot's name.</summary>
public sealed record GodotChain(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("chain")] IReadOnlyList<string> Chain,
    [property: JsonPropertyName("engine")] string? Engine,
    [property: JsonPropertyName("shown")] string Shown);

/// <summary>A signal or method found: its parameters' types as shown, how many a call must give, and, in the code, where its
/// name is written (its declaring file's path and place); none for an engine class's.</summary>
public sealed record GodotSignature(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("parameters")] IReadOnlyList<string> Parameters,
    [property: JsonPropertyName("required")] int Required,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("at")] Place? At,
    [property: JsonPropertyName("end")] Place? End)
{
    /// <summary>The parameters' names, as C# writes them.</summary>
    [JsonPropertyName("names")]
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>For a script's property a scene sets to a node by its path, the type that node must be (as
    /// <see cref="GodotMember.Node"/> says); null for any other.</summary>
    [JsonPropertyName("node")]
    public GodotTypeRef? Node { get; init; }
}

/// <summary>What a fix of a Godot check makes in a script's class (the class whose <c>[ScriptPath]</c> is
/// <paramref name="Script"/>, declared in the file of <paramref name="Path"/>): a handler named <paramref name="Name"/>
/// taking what <see cref="GodotFixRequest.Signal"/> gives, less its last <see cref="GodotFixRequest.Unbinds"/> and with
/// each bound value of <see cref="GodotFixRequest.Binds"/>' types, beside the class's other handlers
/// (<see cref="GodotFixRequest.Beside"/>); an exported property of that name of a Godot type
/// (<see cref="GodotFixRequest.Type"/>: a variant's, an engine class's, or a script's res://); or the type a GetNode call whose
/// path's string is at <see cref="GodotFixRequest.At"/> asks for.</summary>
public sealed record GodotFixRequest(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("script")] string Script,
    [property: JsonPropertyName("kind")] GodotFixKind Kind,
    [property: JsonPropertyName("name")] string Name)
{
    [JsonPropertyName("signal")]
    public GodotMemberAsked? Signal { get; init; }

    [JsonPropertyName("binds")]
    public IReadOnlyList<string> Binds { get; init; } = [];

    [JsonPropertyName("unbinds")]
    public int Unbinds { get; init; }

    [JsonPropertyName("beside")]
    public IReadOnlyList<string> Beside { get; init; } = [];

    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("at")]
    public Place? At { get; init; }
}

/// <summary>What a <see cref="GodotFixRequest"/> makes: a signal's handler, an exported property, or a GetNode call's type.</summary>
public enum GodotFixKind
{
    Handler,
    Export,
    NodeType,
}

/// <summary>The member of a Godot script's code at a caret asked for, with its uses by Godot's other names for it when
/// <paramref name="Uses"/>.</summary>
public sealed record GodotNamesAsked([property: JsonPropertyName("at")] Place At, [property: JsonPropertyName("uses")] bool Uses);

/// <summary>What Godot's names for a script's member name: a signal (a <c>[Signal]</c> delegate's), a method, or a
/// property or field.</summary>
public enum GodotNameKind
{
    Signal,
    Method,
    Property,
}

/// <summary>Which of Godot's names for a member a caret was on: the code's own, the event a signal's delegate makes, a
/// <c>SignalName</c>, <c>MethodName</c> or <c>PropertyName</c> field, a signal's <c>EmitSignalX</c>, or a string Godot's
/// calls take.</summary>
public enum GodotNameVia
{
    Own,
    Event,
    Name,
    Emit,
    String,
}

/// <summary>A Godot script's member at a caret: the code's own symbol, what it is, the name Godot knows it by (a signal's,
/// its delegate's less EventHandler), which of its names the caret was on, and, when asked, every use of it by Godot's
/// other names; none where the caret is on no such member.</summary>
public sealed record GodotNamesFound(
    [property: JsonPropertyName("symbol")] NamedSymbol? Symbol,
    [property: JsonPropertyName("kind")] GodotNameKind Kind,
    [property: JsonPropertyName("written")] string Written,
    [property: JsonPropertyName("via")] GodotNameVia Via,
    [property: JsonPropertyName("uses")] IReadOnlyList<GodotNameUse> Uses)
{
    public static readonly GodotNamesFound None = new(null, GodotNameKind.Signal, string.Empty, GodotNameVia.Own, []);

    /// <summary>What of Godot's engine the caret is on, by Godot's own names; null for anything else.</summary>
    [JsonPropertyName("engine")]
    public GodotEngineMember? Engine { get; init; }
}

/// <summary>A class of Godot's engine, or one of its members, by Godot's own names: the class (<c>Node2D</c>), and the
/// member's kind and name (<c>position</c>); none for the class itself, or a member GodotSharp gives no name of Godot's.</summary>
public sealed record GodotEngineMember(
    [property: JsonPropertyName("class")] string Class,
    [property: JsonPropertyName("kind")] GodotNameKind? Kind,
    [property: JsonPropertyName("member")] string? Member);

/// <summary>The field or method at a caret, to be renamed <paramref name="Name"/>, whose members the MVVM Toolkit makes are
/// asked for.</summary>
public sealed record ToolkitAsked([property: JsonPropertyName("at")] Place At, [property: JsonPropertyName("name")] string Name);

/// <summary>Each use in the solution's own files of what the MVVM Toolkit makes of the field or method asked of, with the
/// name it takes once that is renamed; and why not, where the new name makes no such member (<paramref name="Problem"/>).</summary>
public sealed record ToolkitFound(
    [property: JsonPropertyName("uses")] IReadOnlyList<ToolkitUse> Uses,
    [property: JsonPropertyName("problem")] Wording? Problem)
{
    public static readonly ToolkitFound None = new([], null);
}

/// <summary>The members source generators add to the types the solution's own files declare: every such type of the
/// projects named by their files (<paramref name="Projects"/>), with the types generated code alone declares there, and each
/// a C# file named declares (<paramref name="Files"/>); as the code of the project <paramref name="Asking"/> reaches them,
/// another's internal ones only where its assembly gives that project's access.</summary>
public sealed record GeneratedMembersAsked(
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects,
    [property: JsonPropertyName("files")] IReadOnlyList<string> Files,
    [property: JsonPropertyName("asking")] string? Asking = null);

/// <summary>Each type asked of that generators add members to; the files the projects asked whole give their source
/// generators (<paramref name="Inputs"/>: additional and analyzer config files), whose change changes what they make; and the
/// assembly attributes their generated code declares (<paramref name="Attributes"/>: an XmlnsDefinition), each of the
/// assembly <paramref name="AttributeAssemblies"/> names at its place.</summary>
public sealed record GeneratedMembersFound(
    [property: JsonPropertyName("types")] IReadOnlyList<GeneratedType> Types,
    [property: JsonPropertyName("inputs")] IReadOnlyList<string>? Inputs = null,
    [property: JsonPropertyName("attributes")] IReadOnlyList<MemberAttribute>? Attributes = null,
    [property: JsonPropertyName("attributeAssemblies")] IReadOnlyList<string>? AttributeAssemblies = null);

/// <summary>A type of the solution's own files by its metadata name (a nested one's after its declaring type's and a '+'),
/// the files of its own that declare it, and the members only generators declare; of a type generated code alone declares,
/// no file, every member the project's own code reaches, and its <paramref name="Shape"/>; and the assembly its project
/// compiles it into.</summary>
public sealed record GeneratedType(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("files")] IReadOnlyList<string> Files,
    [property: JsonPropertyName("members")] IReadOnlyList<GeneratedMember> Members,
    [property: JsonPropertyName("shape")] GeneratedShape? Shape = null,
    [property: JsonPropertyName("assembly")] string? Assembly = null);

/// <summary>A type generated code alone declares: its namespace, its metadata name and the type it is nested in; its kind
/// (<c>class</c>, <c>struct</c>, <c>interface</c>, <c>enum</c> or <c>delegate</c>), base and interfaces, its attributes,
/// whether it is abstract or static, whether the project's own code can make one with no arguments, and its generic
/// parameters.</summary>
public sealed record GeneratedShape(
    [property: JsonPropertyName("namespace")] string Namespace,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("declaring")] string? DeclaringType,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("base")] MemberType? Base,
    [property: JsonPropertyName("interfaces")] IReadOnlyList<MemberType> Interfaces,
    [property: JsonPropertyName("attributes")] IReadOnlyList<MemberAttribute> Attributes,
    [property: JsonPropertyName("abstract")] bool IsAbstract,
    [property: JsonPropertyName("static")] bool IsStatic,
    [property: JsonPropertyName("made")] bool HasDefaultConstructor,
    [property: JsonPropertyName("generics")] IReadOnlyList<string> GenericParameters);

/// <summary>A member a generator declares, its kind as a documentation id names it (P, F, M or E), reachable from the
/// project's own code; and where a person goes to it in the type's own files (<paramref name="Path"/>, <paramref name="At"/>):
/// the field or method of the type marked for the generator that the member's code uses, else the type's own declaration;
/// nowhere for a member of a type generated code alone declares. A property of an extension block of the type names the
/// type the block extends (<paramref name="Receiver"/>).</summary>
public sealed record GeneratedMember(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("type")] MemberType Type,
    [property: JsonPropertyName("static")] bool IsStatic,
    [property: JsonPropertyName("writable")] bool CanWrite,
    [property: JsonPropertyName("parameters")] IReadOnlyList<MemberType> Parameters,
    [property: JsonPropertyName("parameterNames")] IReadOnlyList<string> ParameterNames,
    [property: JsonPropertyName("attributes")] IReadOnlyList<MemberAttribute> Attributes,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("at")] Place? At,
    [property: JsonPropertyName("receiver")] MemberType? Receiver = null);

/// <summary>A type as metadata names it (<c>System.Collections.Generic.List`1</c>), with its generic arguments; an array of
/// it; or a generic parameter by its name.</summary>
public sealed record MemberType(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("arguments")] IReadOnlyList<MemberType> Arguments,
    [property: JsonPropertyName("array")] bool IsArray,
    [property: JsonPropertyName("parameter")] bool IsParameter);

/// <summary>An attribute of generated code (a member's, a type's, the assembly's) by its class's full name, with its
/// constructor's arguments and its named ones written as text (a <c>typeof</c> as the type's full name), null for one that is
/// not a constant.</summary>
public sealed record MemberAttribute(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("arguments")] IReadOnlyList<string?> Arguments,
    [property: JsonPropertyName("named")] IReadOnlyList<NamedArgument>? Named = null);

/// <summary>An attribute's argument given by the name of its property or field (<c>AssemblyName = "…"</c>), its value as text.</summary>
public sealed record NamedArgument(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("value")] string? Value);

/// <summary>Where a use of a member the MVVM Toolkit makes is written, and the name it takes.</summary>
public sealed record ToolkitUse(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("name")] string Name);

/// <summary>A use of a member by one of Godot's other names for it, in a file of the solution's own: where the name is
/// written, and what it holds before the member's name (<c>EmitSignal</c> for an EmitSignalX).</summary>
public sealed record GodotNameUse(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("before")] string Before);

/// <summary>The res:// strings asked for in the C# of a Godot project, as <see cref="GodotKindAsked"/> reads it: those naming one
/// of the paths, a folder's (ending in '/') any path inside it.</summary>
public sealed record GodotPathsAsked(
    [property: JsonPropertyName("folder")] string Folder,
    [property: JsonPropertyName("paths")] IReadOnlyList<string> Paths,
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects);

/// <summary>Each res:// string found, in its file, with what it says and where its characters are written.</summary>
public sealed record GodotPathsFound([property: JsonPropertyName("uses")] IReadOnlyList<GodotPathUse> Uses);

public sealed record GodotPathUse(
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End);

/// <summary>The projects whose web routes are asked for, by their project files' paths; none asks for every project's.</summary>
public sealed record RoutesRequest(
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects,
    [property: JsonPropertyName("testProjects")] IReadOnlyList<string>? TestProjects = null);

public enum TelemetryKind
{
    Log,
    Span,
    Metric,
}

/// <summary>One run's signal. Only the log template and level, never the logged values, go to the language server.</summary>
public sealed record TelemetryRequest(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("kind")] TelemetryKind Kind,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("scope")] string? Scope,
    [property: JsonPropertyName("level")] string? Level);

/// <summary>A call that can emit the signal, in the text from which Roslyn read it.</summary>
public sealed record TelemetrySite(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("sourceHash")] string SourceHash,
    [property: JsonPropertyName("preview")] string Preview = "");

public sealed record TelemetrySitesFound([property: JsonPropertyName("sites")] IReadOnlyList<TelemetrySite> Sites);

/// <summary>A value a route takes: its name, where it comes from (route, query, body, header, form or services), its type
/// as written (none for a route parameter no handler parameter takes), its template constraints ("int:min(1)") and
/// whether it may be left out.</summary>
public sealed record RouteParameter(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("type")] string? Type = null,
    [property: JsonPropertyName("constraints")] string? Constraints = null,
    [property: JsonPropertyName("optional")] bool Optional = false);

/// <summary>A route an ASP.NET Core project's code declares, read with no build: what declares it (<see cref="RouteKinds"/>),
/// its HTTP methods (none for any), its whole template from the app's root ("/api/todos/{id:int}"), the query a Razor
/// Page's named handler takes ("handler=Delete"), its parameters, its handler ("TodosController.Get"), where the route is
/// written (the file, the stretch from <paramref name="At"/> to <paramref name="End"/>, and that file's text's
/// <see cref="TextHash"/>, which places it only in the text it was read from), where its handler is, the body parameter's
/// type, and a hub's methods. The JSON body shaped from that type is asked for apart (<see cref="RouteBodyAsked"/>).</summary>
/// <remarks><paramref name="Project"/> hosts the route. <paramref name="SourceProject"/> identifies the declaring
/// project when following a mapping into a library, for refreshing the source and reading the request body.</remarks>
public sealed record WebRoute(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("methods")] IReadOnlyList<string> Methods,
    [property: JsonPropertyName("template")] string Template,
    [property: JsonPropertyName("query")] string? Query,
    [property: JsonPropertyName("parameters")] IReadOnlyList<RouteParameter> Parameters,
    [property: JsonPropertyName("handler")] string Handler,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("sourceHash")] string SourceHash,
    [property: JsonPropertyName("handlerPath")] string? HandlerPath = null,
    [property: JsonPropertyName("handlerAt")] Place? HandlerAt = null,
    [property: JsonPropertyName("bodyType")] string? BodyType = null,
    [property: JsonPropertyName("operations")] IReadOnlyList<string>? Operations = null,
    [property: JsonPropertyName("sourceProject")] string? SourceProject = null)
{
    /// <summary>The project that owns the source and its request types, even when several apps serve it.</summary>
    [JsonIgnore]
    public string DeclaringProject => SourceProject ?? Project;
}

/// <summary>The route whose JSON body is asked for, as its <see cref="WebRoute"/> names it: its project, the file it is
/// written in, where, and its whole template.</summary>
public sealed record RouteBodyAsked(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("template")] string Template,
    [property: JsonPropertyName("testProjects")] IReadOnlyList<string>? TestProjects = null);

/// <summary>A route's JSON body shaped from its body parameter's type; null where it takes none or is no longer there.</summary>
public sealed record RouteBodyShaped([property: JsonPropertyName("body")] string? Body);

/// <summary>What declares a route.</summary>
public static class RouteKinds
{
    public const string Minimal = "Minimal API";
    public const string Controller = "Controller";
    public const string RazorPage = "Razor Page";
    public const string Blazor = "Blazor";
    public const string SignalR = "SignalR";
    public const string Grpc = "gRPC";
}

/// <summary>The routes of the projects asked for, and those of them that are web projects, read even when they declare none.</summary>
public sealed record RoutesFound(
    [property: JsonPropertyName("routes")] IReadOnlyList<WebRoute> Routes,
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects);

/// <summary>The projects whose Reqnroll or SpecFlow bindings are asked for, by their project files' paths (none asks for every
/// project's), with the assemblies beside a project's own its configuration names (<c>bindingAssemblies</c>), by project; or,
/// with a <c>file</c>, the bindings written in that file alone, of the projects holding it.</summary>
public sealed record StepsRequest(
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects,
    [property: JsonPropertyName("bindingAssemblies")] IReadOnlyDictionary<string, IReadOnlyList<string>>? BindingAssemblies = null,
    [property: JsonPropertyName("file")] string? File = null);

/// <summary>A place in a file and the length written there.</summary>
public sealed record StepPlace(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("length")] int Length);

/// <summary>A step definition's or hook's parameter: its name, its type's full metadata name (a nullable value type's
/// underlying type's, with <c>nullable</c> set), an enum's members and the integer type under them, and whether Reqnroll's
/// converter makes none of its type from text (a class or struct of the solution's code with no type converter, which only a
/// transformation makes).</summary>
public sealed record StepParameterFound(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("members")] IReadOnlyList<string>? Members = null,
    [property: JsonPropertyName("nullable")] bool Nullable = false,
    [property: JsonPropertyName("underlying")] string? Underlying = null,
    [property: JsonPropertyName("unconverted")] bool Unconverted = false);

/// <summary>A member a table helper may set from a table's column: its name, whether it is a property (else a field), and
/// the regular expressions of its <c>[TableAliases]</c>.</summary>
public sealed record StepMemberFound(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("property")] bool Property,
    [property: JsonPropertyName("aliases")] IReadOnlyList<string> Aliases);

/// <summary>A table a binding's code reads into a type through Reqnroll's table helpers (<c>CreateSet</c>,
/// <c>CreateInstance</c>): the parameter it reads, the helper, the type and the members it may set.</summary>
public sealed record StepTableReadFound(
    [property: JsonPropertyName("parameter")] int Parameter,
    [property: JsonPropertyName("helper")] string Helper,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("members")] IReadOnlyList<StepMemberFound> Members);

/// <summary>A <c>[Scope]</c>'s tag, feature title and scenario title, those given.</summary>
public sealed record StepScopeFound(
    [property: JsonPropertyName("tag")] string? Tag,
    [property: JsonPropertyName("feature")] string? Feature,
    [property: JsonPropertyName("scenario")] string? Scenario);

/// <summary>A step definition as its code declares it: its kind (Given, When, Then or StepDefinition), expression (none
/// where the method's name is its step) and its expression type when the attribute names one (CucumberExpression,
/// RegularExpression), its method, type and parameters, its scopes, why Reqnroll would refuse it, where its method's name
/// and its expression's string literal are written, and its documentation comment's summary as words.</summary>
public sealed record StepDefinitionFound(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("expression")] string? Expression,
    [property: JsonPropertyName("expressionType")] string? ExpressionType,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("parameters")] IReadOnlyList<StepParameterFound> Parameters,
    [property: JsonPropertyName("scopes")] IReadOnlyList<StepScopeFound> Scopes,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("methodAt")] StepPlace? MethodAt,
    [property: JsonPropertyName("expressionAt")] StepPlace? ExpressionAt,
    [property: JsonPropertyName("summary")] string? Summary = null,
    [property: JsonPropertyName("tables")] IReadOnlyList<StepTableReadFound>? Tables = null);

/// <summary>A hook: its kind (its attribute's name: BeforeScenario), method, type, scopes (its tags among them) and order.</summary>
public sealed record StepHookFound(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("scopes")] IReadOnlyList<StepScopeFound> Scopes,
    [property: JsonPropertyName("order")] int Order,
    [property: JsonPropertyName("methodAt")] StepPlace? MethodAt);

/// <summary>A <c>[StepArgumentTransformation]</c>: its regular expression, name and return type's full metadata name (a
/// task's result's, a nullable value type's underlying type's with a <c>?</c>), its parameters' types, the tables its code
/// reads, and its method as shown (<c>Transforms.ToMoney</c>).</summary>
public sealed record StepTransformationFound(
    [property: JsonPropertyName("regex")] string? Regex,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("returnType")] string ReturnType,
    [property: JsonPropertyName("methodAt")] StepPlace? MethodAt,
    [property: JsonPropertyName("parameters")] IReadOnlyList<string>? Parameters = null,
    [property: JsonPropertyName("tables")] IReadOnlyList<StepTableReadFound>? Tables = null,
    [property: JsonPropertyName("method")] string? Method = null);

/// <summary>A Reqnroll or SpecFlow project's bindings: those its own code and the projects and binding assemblies it
/// references declare, each with the project file it is written in.</summary>
public sealed record ProjectStepsFound(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("specFlow")] bool SpecFlow,
    [property: JsonPropertyName("steps")] IReadOnlyList<ProjectStep> Steps,
    [property: JsonPropertyName("hooks")] IReadOnlyList<StepHookFound> Hooks,
    [property: JsonPropertyName("transformations")] IReadOnlyList<StepTransformationFound> Transformations);

/// <summary>A step definition and the project whose code declares it (none for a binding assembly's).</summary>
public sealed record ProjectStep(
    [property: JsonPropertyName("definition")] StepDefinitionFound Definition,
    [property: JsonPropertyName("declaredIn")] string? DeclaredIn);

/// <summary>The Reqnroll and SpecFlow projects of those asked for, each read even when it declares no binding.</summary>
public sealed record StepsFound([property: JsonPropertyName("projects")] IReadOnlyList<ProjectStepsFound> Projects);

/// <summary>The AppHost whose proven project resources and source locations are read.</summary>
public sealed record AspireResourcesRequest(string AppHost);

/// <summary>A project resource, where it is declared, and the fingerprint of the text that place is in.</summary>
public sealed record AspireRunResource(string Name, string Project, string Source, Place At, string SourceHash);

/// <summary>Proven resources, or why the AppHost cannot be read yet.</summary>
public sealed record AspireRunResourcesResult(IReadOnlyList<AspireRunResource> Resources, Wording? Problem = null);

/// <summary>Words the extension answers for a person to read, made by its Wordings: their English, which any
/// reader takes as it is (an agent, a log), and what they say as the window's resources keep them (Passenger.Lsp's
/// ExtensionWords): their key there with its arguments, or words listed as a sentence lists them; neither for words said as
/// written (a name). The window says them in the person's language (<c>Said</c>), the English where its resources lack
/// the key or take other arguments.</summary>
public sealed partial record Wording(
    [property: JsonPropertyName("english")] string English,
    [property: JsonPropertyName("key")] string? Key = null,
    [property: JsonPropertyName("arguments")] IReadOnlyList<WordingArgument>? Arguments = null,
    [property: JsonPropertyName("listed")] IReadOnlyList<Wording>? Listed = null);

/// <summary>An argument of <see cref="Wording"/> by its name in the words' pattern: words in turn, a number, or text as
/// written.</summary>
public sealed record WordingArgument(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("text")] string? Text = null,
    [property: JsonPropertyName("number")] double? Number = null,
    [property: JsonPropertyName("words")] Wording? Words = null);

/// <summary>One edit to a file's text, between two places of it as it was.</summary>
public sealed record Edit(
    [property: JsonPropertyName("start")] Place Start,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("text")] string Text);

/// <summary>What a refactoring does to one file: its edits, or, for a file it makes, its whole text as the one edit.</summary>
public sealed record FileChange(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("created")] bool Created,
    [property: JsonPropertyName("edits")] IReadOnlyList<Edit> Edits);

/// <summary>A refactoring's answer: the files it changes, or why it changes none; and the uses it leaves as they were,
/// which the change leaves wrong.</summary>
public sealed record Refactored(
    [property: JsonPropertyName("problem")] Wording? Problem,
    [property: JsonPropertyName("changes")] IReadOnlyList<FileChange> Changes,
    [property: JsonPropertyName("left")] IReadOnlyList<UseLeft>? Left = null)
{
    /// <summary>The type Move to Namespace moved, which files the server doesn't read name too; null for any other refactoring.</summary>
    [JsonPropertyName("moved")]
    public MovedType? Moved { get; init; }
}

/// <summary>A type moved to another namespace: its documentation id and name as it was, the two namespaces (an empty one for none), and
/// whether the solution has nothing of the one it left any more.</summary>
public sealed record MovedType(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("from")] string From,
    [property: JsonPropertyName("to")] string To,
    [property: JsonPropertyName("gone")] bool Gone);

/// <summary>A use a refactoring could not change: its file, its place in the file as it was, and why, as words that
/// name it ("Circle.Make as a Func&lt;double, Circle&gt;, which the new signature no longer fits").</summary>
public sealed record UseLeft(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("why")] Wording Why);

/// <summary>A parameter as a signature has it: its modifier (ref, out, in, params, this, or none), type, name and the
/// default value its declaration gives (none when empty).</summary>
public sealed record Parameter(
    [property: JsonPropertyName("modifier")] string Modifier,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("defaultValue")] string DefaultValue);

/// <summary>The method or constructor at the caret, for Change Signature: what it is ("method", "constructor"),
/// its type's name, its modifiers ("public static"), its name, its return type (empty for a constructor), its parameters,
/// and whether it extends a type, whose first parameter stays first. A problem instead when there is none to change.</summary>
public sealed record Signature(
    [property: JsonPropertyName("problem")] Wording? Problem,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("container")] string Container,
    [property: JsonPropertyName("modifiers")] string Modifiers,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("returnType")] string ReturnType,
    [property: JsonPropertyName("parameters")] IReadOnlyList<Parameter> Parameters,
    [property: JsonPropertyName("isExtension")] bool IsExtension);

/// <summary>A parameter of the signature asked for: the one it was (its place in the old signature), or -1 for a new one
/// with the value every call passes for it.</summary>
public sealed record ParameterChange(
    [property: JsonPropertyName("from")] int From,
    [property: JsonPropertyName("modifier")] string Modifier,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("defaultValue")] string DefaultValue,
    [property: JsonPropertyName("callValue")] string CallValue);

/// <summary>Change Signature's request: the method at the caret given this name, return type and parameters.</summary>
public sealed record SignatureChange(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("returnType")] string ReturnType,
    [property: JsonPropertyName("parameters")] IReadOnlyList<ParameterChange> Parameters);

/// <summary>A member a type could give an interface or a base type: its id (its documentation comment id), how it reads
/// ("Add(int, int): int"), and what it is (method, property, indexer, event, field).</summary>
public sealed record Member(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("kind")] string Kind);

/// <summary>The type at the caret, for Extract Interface: its name, the interface's suggested name and file, its
/// namespace, and the members it could give the interface. A problem instead when there is none.</summary>
public sealed record InterfaceSource(
    [property: JsonPropertyName("problem")] Wording? Problem,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("namespace")] string Namespace,
    [property: JsonPropertyName("members")] IReadOnlyList<Member> Members);

/// <summary>Extract Interface's request: an interface of this name in a new file of this name beside the type's, holding
/// the members chosen, which the type then implements.</summary>
public sealed record InterfaceExtraction(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("members")] IReadOnlyList<string> Members);

/// <summary>The type at the caret, for Move: its name and kind, its namespace (empty for the global one), the
/// file it is in, the file it would move to, and how many types that file declares. A problem instead when there is none.</summary>
public sealed record TypeSource(
    [property: JsonPropertyName("problem")] Wording? Problem,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("namespace")] string Namespace,
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("targetFileName")] string TargetFileName,
    [property: JsonPropertyName("typesInFile")] int TypesInFile);

/// <summary>Move to Another File's request: the type at the caret into a new file of this name beside its own.</summary>
public sealed record TypeToFile(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("fileName")] string FileName);

/// <summary>Move to Namespace's request: the type at the caret into this namespace, its users following.</summary>
public sealed record TypeToNamespace(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("namespace")] string Namespace);

/// <summary>A type's place in its hierarchy, for Pull Members Up and Push Members Down: its name, its members that
/// could move, the base types in the solution they could go up to, and its derived types they could go down to.</summary>
public sealed record Hierarchy(
    [property: JsonPropertyName("problem")] Wording? Problem,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("members")] IReadOnlyList<Member> Members,
    [property: JsonPropertyName("bases")] IReadOnlyList<Member> Bases,
    [property: JsonPropertyName("derived")] IReadOnlyList<Member> Derived);

/// <summary>The member of a class whose name the caret is on, by its name, and the interfaces in the solution the class
/// implements that could declare it but do not, which Pull Members Up could declare it in; no member where the caret is on
/// none.</summary>
public sealed record MemberPull(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("member")] Member? Member,
    [property: JsonPropertyName("interfaces")] IReadOnlyList<Member> Interfaces)
{
    public static readonly MemberPull None = new(string.Empty, string.Empty, null, []);
}

/// <summary>Pull Members Up's or Push Members Down's request: these members of the class at the caret moved into the base
/// type named by its id (up), or into each derived class whose id is a line of the target (down); those listed as abstract
/// made abstract where they stay.</summary>
public sealed record MembersMove(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("target")] string Target,
    [property: JsonPropertyName("members")] IReadOnlyList<string> Members,
    [property: JsonPropertyName("abstract")] IReadOnlyList<string> Abstract);

/// <summary>The end of the name of a method a completion just wrote: whether it is called where it stands is asked.</summary>
public sealed record CallAsked([property: JsonPropertyName("end")] Place End);

/// <summary>Whether the name a completion writes is a method called where it goes, so its call's parentheses follow it,
/// and whether any of its overloads takes arguments, so the caret goes between them.</summary>
public sealed record CallFound([property: JsonPropertyName("call")] bool Call, [property: JsonPropertyName("arguments")] bool Arguments)
{
    public static readonly CallFound None = new(false, false);
}

/// <summary>The .editorconfig at a path whose keys are asked for: those of the projects that read it, else of every project.</summary>
public sealed record EditorConfigKeysAsked([property: JsonPropertyName("path")] string Path);

/// <summary>An option Roslyn's server reads from .editorconfig for C#: its key, the feature and groups it stands in (the
/// outermost group first, each in the server's words), what its value is (<see cref="EditorConfigValueKinds"/>), the values it takes where they are few (or the words a list of
/// them is made of), its default as written, and whether a severity may follow its value (<c>true:warning</c>).</summary>
public sealed record EditorConfigOption(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("feature")] string Feature,
    [property: JsonPropertyName("groups")] IReadOnlyList<string> Groups,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("values")] IReadOnlyList<string> Values,
    [property: JsonPropertyName("default")] string? Default,
    [property: JsonPropertyName("severity")] bool Severity);

/// <summary>What an .editorconfig option's value is.</summary>
public static class EditorConfigValueKinds
{
    public const string Choice = "choice";
    public const string List = "list";
    public const string Number = "number";
    public const string Text = "text";
}

/// <summary>A diagnostic an analyzer the projects run reports (the compiler's warnings among them), whose severity
/// <c>dotnet_diagnostic.ID.severity</c> sets: its id, title, category, default severity as .editorconfig writes it,
/// whether it is on by default, the assembly reporting it and its help page.</summary>
public sealed record EditorConfigDiagnostic(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("from")] string From,
    [property: JsonPropertyName("help")] string? Help);

/// <summary>What the server reads of an .editorconfig: its C# options, the diagnostics the projects' analyzers report, the
/// severities a code style option or a diagnostic takes, and the projects read; none while no project is loaded.</summary>
public sealed record EditorConfigKeysFound(
    [property: JsonPropertyName("options")] IReadOnlyList<EditorConfigOption> Options,
    [property: JsonPropertyName("diagnostics")] IReadOnlyList<EditorConfigDiagnostic> Diagnostics,
    [property: JsonPropertyName("severities")] IReadOnlyList<string> Severities,
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects);

/// <summary>Values an .editorconfig gives the server's C# options, each a key in lower case and its value as written.</summary>
public sealed record EditorConfigValuesAsked([property: JsonPropertyName("pairs")] IReadOnlyList<EditorConfigPair> Pairs);

public sealed record EditorConfigPair([property: JsonPropertyName("key")] string Key, [property: JsonPropertyName("value")] string Value);

/// <summary>Which of the values asked about, by their place in the request, their option's own reading refuses.</summary>
public sealed record EditorConfigValuesRefused([property: JsonPropertyName("refused")] IReadOnlyList<int> Refused);
