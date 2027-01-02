using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>Every word the extension answers for a person to read, as <see cref="Wording"/>: a member's English is what its
/// key, the member's name, says in Passenger.Lsp's ExtensionWords.resx given these arguments, which a unit test holds, so
/// the window says it in the person's language and an agent reads it as it is. Compiled into the extension and, beside
/// <see cref="RefactoringChecks"/>, into Passenger.Languages.</summary>
public static class Wordings
{
    /// <summary>Words said as written in every language: a name, a place, code.</summary>
    public static Wording Verbatim(string text) => new(text);

    /// <summary>Words listed as a sentence lists them ("'A', 'B' and 'C'").</summary>
    public static Wording Listed(IReadOnlyList<Wording> items) => new(Plural.Listed([.. items.Select(i => i.English)]), Listed: [.. items]);

    /// <summary>A name in quotes, as the words around it quote one.</summary>
    public static Wording Quoted(string name) => Of($"'{name}'", nameof(Quoted), Text("name", name));

    // RefactoringChecks: what each refactoring's dialog and the extension refuse in the words asked.

    public static Wording InNamespaceAlready(string type, string space) => Of($"'{type}' is already in namespace '{space}'", nameof(InNamespaceAlready), Text("type", type), Text("space", space));

    public static Wording SpecifyNamespace => Of("Specify namespace", nameof(SpecifyNamespace));

    public static Wording NotANamespaceName(string written) => Of($"'{written}' is not a valid namespace name", nameof(NotANamespaceName), Text("written", written));

    public static Wording FileNameEmpty => Of("file name is empty", nameof(FileNameEmpty));

    public static Wording NotASourceFileName => Of("The new file name extension is not valid for source code files", nameof(NotASourceFileName));

    public static Wording NotAFileName(string fileName) => Of($"'{fileName}' is not a file name", nameof(NotAFileName), Text("fileName", fileName));

    public static Wording InterfaceUnnamed => Of("The interface needs a name", nameof(InterfaceUnnamed));

    public static Wording NotAnInterfaceName(string name) => Of($"'{name}' is not a valid interface name", nameof(NotAnInterfaceName), Text("name", name));

    public static Wording ChooseInterfaceMembers => Of("Choose the members the interface is to have", nameof(ChooseInterfaceMembers));

    public static Wording ChooseMembersToPullUp => Of("Select the members to pull up", nameof(ChooseMembersToPullUp));

    public static Wording ChooseMembersToPushDown => Of("Select the members to push down", nameof(ChooseMembersToPushDown));

    public static Wording ChooseDerivedClasses(string type) => Of($"Choose the classes derived from '{type}' to push members down to", nameof(ChooseDerivedClasses), Text("type", type));

    public static Wording MethodUnnamed => Of("Method name cannot be empty", nameof(MethodUnnamed));

    public static Wording NotAMethodName(string name) => Of($"'{name}' is not a valid method name", nameof(NotAMethodName), Text("name", name));

    public static Wording ReturnTypeTooDeep => Of("The return type is nested too deeply to read", nameof(ReturnTypeTooDeep));

    public static Wording ReturnTypeInvalid => Of("The return type is invalid", nameof(ReturnTypeInvalid));

    public static Wording ParameterListedTwice => Of("A parameter is listed twice", nameof(ParameterListedTwice));

    public static Wording ParamsNotLast(string name) => Of($"'{name}' parameter must appear after all other parameters", nameof(ParamsNotLast), Text("name", name));

    public static Wording OptionalBeforeRegular => Of("Optional parameters must appear after all regular parameters", nameof(OptionalBeforeRegular));

    public static Wording ExtensionParameterFirst(string method) => Of($"The first parameter of the extension method '{method}' must stay first", nameof(ExtensionParameterFirst), Text("method", method));

    public static Wording ParameterTypeTooDeep => Of("A parameter's type is nested too deeply to read", nameof(ParameterTypeTooDeep));

    public static Wording ParameterTypeInvalid => Of("A parameter has an invalid type", nameof(ParameterTypeInvalid));

    public static Wording ParameterUnnamed => Of("Parameter name cannot be empty", nameof(ParameterUnnamed));

    public static Wording ParameterNameInvalid => Of("A parameter has an invalid name", nameof(ParameterNameInvalid));

    public static Wording ParameterNamesSame => Of("Parameters should have different names", nameof(ParameterNamesSame));

    public static Wording NotAModifier(string modifier) => Of($"'{modifier}' is not a parameter modifier", nameof(NotAModifier), Text("modifier", modifier));

    public static Wording ParameterValueTooDeep => Of("A parameter's value is nested too deeply to read", nameof(ParameterValueTooDeep));

    public static Wording DefaultValueInvalid => Of("Error in default value expression", nameof(DefaultValueInvalid));

    public static Wording ParameterTooDeep => Of("A parameter is nested too deeply to read", nameof(ParameterTooDeep));

    // Change Signature.

    public static Wording ConstructorNamed(string type) => Of($"constructor '{type}'", nameof(ConstructorNamed), Text("type", type));

    public static Wording MethodNamed(string type, string name) => Of($"method '{type}.{name}'", nameof(MethodNamed), Text("type", type), Text("name", name));

    public static Wording SignatureOfParameters(Wording method) =>
        Of($"Unable to change signature of {method.English}: it is declared as a record's or a type's parameters", nameof(SignatureOfParameters), Said("method", method));

    public static Wording SignatureImplementsOutside(Wording method, Wording other) =>
        Of($"Change Signature is applied to {method.English} that also implements {other.English} that will not be converted. Please resolve the conflict manually.",
            nameof(SignatureImplementsOutside), Said("method", method), Said("other", other));

    public static Wording SignatureOverridesOutside(Wording method, Wording other) =>
        Of($"Change Signature is applied to {method.English} that also overrides {other.English} that will not be changed. Please resolve the conflict manually.",
            nameof(SignatureOverridesOutside), Said("method", method), Said("other", other));

    public static Wording NoMethodHere => Of("Change Signature changes a method or a constructor: put the caret on one, or on a call of one", nameof(NoMethodHere));

    public static Wording SignatureOutsideSolution(Wording method) =>
        Of($"Unable to change signature of {method.English}: it is not declared in this solution's code", nameof(SignatureOutsideSolution), Said("method", method));

    public static Wording SameParameterTypes(string type, string other, Wording method) =>
        Of($"{type} already has {other} with the parameter types of {method.English}: Change Signature cannot tell the two apart, so change one by hand first",
            nameof(SameParameterTypes), Text("type", type), Text("other", other), Said("method", method));

    /// <summary>What a member taking a name is, as <see cref="NameTaken"/> says it.</summary>
    public enum TakenKind
    {
        Field,
        Property,
        Event,
        Type,
        Member,
    }

    public static Wording NameTaken(string type, TakenKind kind, string named, Wording method)
    {
        string what = kind.ToString().ToLowerInvariant();
        return Of($"{type} already has the {what} {named}, whose name the new signature of {method.English} would take",
            nameof(NameTaken), Text("type", type), Text("kind", what), Text("named", named), Said("method", method));
    }

    public static Wording ParameterTypesTaken(string type, string other, Wording method) =>
        Of($"{type} already has {other}, whose parameter types the new signature of {method.English} would take",
            nameof(ParameterTypesTaken), Text("type", type), Text("other", other), Said("method", method));

    public static Wording NameAndParameterTypesTaken(string type, string other, Wording method) =>
        Of($"{type} already has {other}, whose name and parameter types the new signature of {method.English} would take",
            nameof(NameAndParameterTypesTaken), Text("type", type), Text("other", other), Said("method", method));

    public static Wording ConstructorOf(string type) => Of($"{type}'s constructor", nameof(ConstructorOf), Text("type", type));

    public static Wording CalledUnnamed(Wording method) =>
        Of($"{method.English}, called here without its name, which the new signature no longer fits", nameof(CalledUnnamed), Said("method", method));

    public static Wording CallLeft(Wording method, Wording why) => Of($"a call of {method.English} {why.English}", nameof(CallLeft), Said("method", method), Said("why", why));

    public static Wording ArgumentNotPassable(string argument, Wording passing, string parameter) =>
        Of($"whose argument {argument} cannot be passed {passing.English} to '{parameter}'", nameof(ArgumentNotPassable), Text("argument", argument), Said("passing", passing), Text("parameter", parameter));

    public static Wording ArgumentUnassigned(string argument, string parameter, Wording passing) =>
        Of($"whose argument {argument} may have no value yet, which '{parameter}' passed {passing.English} would read", nameof(ArgumentUnassigned),
            Text("argument", argument), Text("parameter", parameter), Said("passing", passing));

    public static Wording PassedByValue => Of("by value", nameof(PassedByValue));

    public static Wording PassedAsOut => Of("as out", nameof(PassedAsOut));

    public static Wording PassedByRef => Of("by ref", nameof(PassedByRef));

    public static Wording PassedAsIn => Of("as in", nameof(PassedAsIn));

    public static Wording CallDynamic(Wording method) =>
        Of($"a call of {method.English} bound as the program runs, whose arguments are dynamic", nameof(CallDynamic), Said("method", method));

    public static Wording CallUnmatched(Wording method) =>
        Of($"a call of {method.English} whose arguments do not all match its parameters", nameof(CallUnmatched), Said("method", method));

    public static Wording MadeUseLeft(Wording method) =>
        Of($"a use of {method.English} in code made from this file, which Change Signature cannot change", nameof(MadeUseLeft), Said("method", method));

    public static Wording RemovedParameterRead(string parameter, Wording method) =>
        Of($"a use of the parameter '{parameter}', which the new signature of {method.English} removes", nameof(RemovedParameterRead), Text("parameter", parameter), Said("method", method));

    public static Wording GroupAs(Wording method, Wording made) => Of($"{method.English} as {made.English}", nameof(GroupAs), Said("method", method), Said("made", made));

    public static Wording GroupNoLongerFits(Wording group) => Of($"{group.English}, which the new signature no longer fits", nameof(GroupNoLongerFits), Said("group", group));

    public static Wording GroupMakesOther(Wording group, Wording made) =>
        Of($"{group.English}, which it now makes {made.English} instead", nameof(GroupMakesOther), Said("group", group), Said("made", made));

    public static Wording GroupPassesElsewhere(Wording group) =>
        Of($"{group.English}, whose calls would pass their arguments to other parameters", nameof(GroupPassesElsewhere), Said("group", group));

    public static Wording CrefUnwritten(Wording method) =>
        Of($"a documentation comment's cref of {method.English}, whose new parameter types it could not write", nameof(CrefUnwritten), Said("method", method));

    /// <summary>A delegate's type with its article, <paramref name="vowel"/> where it begins with one.</summary>
    public static Wording DelegateTyped(string type, bool vowel) =>
        Of($"{(vowel ? "an" : "a")} {type}", nameof(DelegateTyped), Text("type", type), Text("start", vowel ? "vowel" : "other"));

    public static Wording AnonymousDelegate => Of("a delegate", nameof(AnonymousDelegate));

    public static Wording MethodGroup => Of("a method group", nameof(MethodGroup));

    // Extract Interface and Move.

    public static Wording NoTypeForInterface => Of("Extract Interface extracts from a class, a struct or a record: put the caret on one", nameof(NoTypeForInterface));

    public static Wording TypeInNamespace(string type, string space) =>
        Of($"A type named '{type}' already exists in namespace '{space}'", nameof(TypeInNamespace), Text("type", type), Text("space", space));

    public static Wording TypeInGlobalNamespace(string type) =>
        Of($"A type named '{type}' already exists in the global namespace", nameof(TypeInGlobalNamespace), Text("type", type));

    public static Wording NotAnInterfaceMember(string member, string type) =>
        Of($"{member} is not a public member of '{type}' an interface can have", nameof(NotAnInterfaceMember), Text("member", member), Text("type", type));

    public static Wording FileNotOnDisk => Of("The file is not on disk", nameof(FileNotOnDisk));

    public static Wording MadeChangeUnplaced(string place) =>
        Of($"it changes the code a source generator makes at {place}, which no file holds as that code writes it", nameof(MadeChangeUnplaced), Text("place", place));

    public static Wording MovedUseLeft(string type) =>
        Of($"a use of {type} in code made from this file, which Move to Namespace cannot change", nameof(MovedUseLeft), Text("type", type));

    public static Wording ComponentMoveUnread(string type) =>
        Of($"the uses of {type}, whose namespace could not be worked out", nameof(ComponentMoveUnread), Text("type", type));

    public static Wording ImportLineLeft(string line, string fileName) =>
        Of($"{fileName} gave it {line}, which goes over several lines and was not brought along", nameof(ImportLineLeft), Text("line", line), Text("fileName", fileName));

    public static Wording PageGuardedThere(string line) =>
        Of($"{line} was not brought along, as pages are protected there: who could open it before may not now", nameof(PageGuardedThere), Text("line", line));

    public static Wording PageOpenThere(string line) =>
        Of($"anybody can open it there: {line} of its new folder undoes every [Authorize]", nameof(PageOpenThere), Text("line", line));

    public static Wording ImportGivesOther(string line, string other) =>
        Of($"{line} was not brought along, as its new folder gives it {other}", nameof(ImportGivesOther), Text("line", line), Text("other", other));

    public static Wording OwnGaveWay(string line, string other) =>
        Of($"its own {line} was taken out, as its new folder gives it {other} and a class takes only one", nameof(OwnGaveWay), Text("line", line), Text("other", other));

    public static Wording GivenTwice(string line) =>
        Of($"it does not build there: its code-behind and its new folder both give it {line}, which a class takes only once", nameof(GivenTwice), Text("line", line));

    public static Wording HelperLost(string helper) =>
        Of($"its tags that {helper} ran for go to the browser as they are written", nameof(HelperLost), Text("helper", helper));

    public static Wording HelpersPrefixed(string line) =>
        Of($"its tag helpers do not run there: {line} of its new folder asks for a prefix its tags lack", nameof(HelpersPrefixed), Text("line", line));

    public static Wording PageStartLost(string file) =>
        Of($"{file} no longer runs before it, where its layout may be set", nameof(PageStartLost), Text("file", file));

    public static Wording PageStartThere(string file) =>
        Of($"{file} runs before it there and may set another layout", nameof(PageStartThere), Text("file", file));

    public static Wording ConventionFollows(string call, string path) =>
        Of($"{call} names {path} now", nameof(ConventionFollows), Text("call", call), Text("path", path));

    public static Wording ConventionLost(string call, string file) =>
        Of($"{call} in {file} protected it where it was and no longer does", nameof(ConventionLost), Text("call", call), Text("file", file));

    public static Wording ConventionOpens(string call, string file) =>
        Of($"{call} in {file} opens it to anybody there", nameof(ConventionOpens), Text("call", call), Text("file", file));

    public static Wording ConventionClosed(string call, string file) =>
        Of($"{call} in {file} opened it to anybody where it was and no longer does", nameof(ConventionClosed), Text("call", call), Text("file", file));

    public static Wording ComponentOutOfReach(string type, string project, string user) =>
        Of($"a use of {type}, which is in {project} now, and {user} does not reference it", nameof(ComponentOutOfReach), Text("type", type), Text("project", project), Text("user", user));

    public static Wording ComponentCodeLeft(string type, string space) =>
        Of($"the code of {type}, which goes in the namespace {space} beside other types", nameof(ComponentCodeLeft), Text("type", type), Text("space", space));

    public static Wording CodeBehindWithoutPart(string type, string fileName) =>
        Of($"{fileName} is there, but declares no partial class {type}", nameof(CodeBehindWithoutPart), Text("type", type), Text("fileName", fileName));

    public static Wording CodeBehindStays(string fileName) =>
        Of($"{fileName} holds what @code can't: a constructor, a modifier, a constraint, another type or a # directive outside the class", nameof(CodeBehindStays), Text("fileName", fileName));

    public static Wording CodeNotMovedWhole(string fileName) =>
        Of($"not all of the code in {fileName} would come along", nameof(CodeNotMovedWhole), Text("fileName", fileName));

    public static Wording FileExists(string type, string fileName) =>
        Of($"Unable to move {type} because a file with the name '{fileName}' already exists", nameof(FileExists), Text("type", type), Text("fileName", fileName));

    public static Wording NoInterfaceMembers(string type) => Of($"'{type}' has no public members an interface can have", nameof(NoInterfaceMembers), Text("type", type));

    public static Wording OnlyTypeInFile(string type, string file) =>
        Of($"'{type}' is the only type in {file}: there is nothing to move it away from", nameof(OnlyTypeInFile), Text("type", type), Text("file", file));

    public static Wording NoTypeToMove => Of("Move moves a type: put the caret on one", nameof(NoTypeToMove));

    // Pull Members Up and Push Members Down.

    public static Wording NoClassForMembers => Of("Pull Members Up and Push Members Down move a class's members: put the caret on one", nameof(NoClassForMembers));

    public static Wording ChooseBaseType(string type) => Of($"Choose a base type of '{type}' in this solution to pull members up to", nameof(ChooseBaseType), Text("type", type));

    public static Wording OverridesAsGiven(string member, string overridden, string shown, string target) =>
        Of($"'{member}' overrides {overridden} as '{shown}' gives it, so it cannot take the place of that declaration in '{target}'", nameof(OverridesAsGiven),
            Text("member", member), Text("overridden", overridden), Text("shown", shown), Text("target", target));

    public static Wording NotAbstractable(string member) => Of($"'{member}' cannot be made abstract", nameof(NotAbstractable), Text("member", member));

    /// <summary>What a refusal adds to say what would do instead: push a member down to these classes too.</summary>
    public static Wording PushDownToo(Wording classes) => Of($": push it down to {classes.English} too", nameof(PushDownToo), Said("classes", classes));

    /// <summary>What a refusal adds to say what would do instead: keep the member abstract in the class it leaves.</summary>
    public static Wording KeepAbstractIn(string type) => Of($": keep it abstract in '{type}'", nameof(KeepAbstractIn), Text("type", type));

    public static Wording OverriderLoses(string holder, string member, Wording hint) =>
        Of($"'{holder}' overrides {member}, which it would no longer have{hint.English}", nameof(OverriderLoses), Text("holder", holder), Text("member", member), Said("hint", hint));

    public static Wording ImplementerLoses(string holder, string implemented, string member, Wording hint) =>
        Of($"'{holder}' implements {implemented} with {member}, which it would no longer have{hint.English}", nameof(ImplementerLoses),
            Text("holder", holder), Text("implemented", implemented), Text("member", member), Said("hint", hint));

    public static Wording WouldNotImplement(Wording classes, string member, Wording how, Wording hint) =>
        Of($"{classes.English} would not implement {member}, {how.English}{hint.English}", nameof(WouldNotImplement),
            Said("classes", classes), Text("member", member), Said("how", how), Said("hint", hint));

    public static Wording AbstractIn(string type) => Of($"abstract in '{type}'", nameof(AbstractIn), Text("type", type));

    public static Wording KeptAbstractIn(string type) => Of($"kept abstract in '{type}'", nameof(KeptAbstractIn), Text("type", type));

    public static Wording DeclaredIn(string type) => Of($"declared in '{type}'", nameof(DeclaredIn), Text("type", type));

    /// <summary>Code using a member, by what it is in and its file.</summary>
    public static Wording UseIn(Wording user, string file) => Of($"{user.English} in {file}", nameof(UseIn), Said("user", user), Text("file", file));

    public static Wording UseThrough(Wording use, string type) => Of($"{use.English}, through '{type}'", nameof(UseThrough), Said("use", use), Text("type", type));

    /// <summary>Code that is in no type or member, as a use names what it is in.</summary>
    public static Wording SomeCode => Of("code", nameof(SomeCode));

    public static Wording TopLevelStatements(string type) => Of($"{type} (top-level statements)", nameof(TopLevelStatements), Text("type", type));

    /// <summary>Uses one after the other, apart by semicolons.</summary>
    public static Wording Apart(IReadOnlyList<Wording> uses) =>
        uses.Count == 1 ? uses[0] : Of($"{uses[0].English}; {Apart(uses.Skip(1).ToList()).English}", nameof(Apart), Said("first", uses[0]), Said("rest", Apart(uses.Skip(1).ToList())));

    public static Wording AndMore(Wording uses, int count) => Of($"{uses.English}; and {Numbers.Said(count)} more", nameof(AndMore), Said("uses", uses), Number("count", count));

    public static Wording GoneFromCode(string member, Wording uses, Wording hint) =>
        Of($"'{member}' would be gone from code still using it: {uses.English}{hint.English}", nameof(GoneFromCode), Text("member", member), Said("uses", uses), Said("hint", hint));

    public static Wording MadeAbstractButMade(string type, Wording places) =>
        Of($"'{type}' would be made abstract, but code makes one: {places.English}", nameof(MadeAbstractButMade), Text("type", type), Said("places", places));

    public static Wording FieldInInterface(string member) => Of($"'{member}' is a field, which an interface cannot declare", nameof(FieldInInterface), Text("member", member));

    public static Wording NotPublicInstance(string member) =>
        Of($"'{member}' is not a public instance member, which an interface could declare", nameof(NotPublicInstance), Text("member", member));

    public static Wording BetweenDeclares(string between, string type, string target, string member) =>
        Of($"'{between}', between '{type}' and '{target}', also declares {member}", nameof(BetweenDeclares),
            Text("between", between), Text("type", type), Text("target", target), Text("member", member));

    public static Wording AlreadyDeclares(string target, string member) => Of($"'{target}' already declares {member}", nameof(AlreadyDeclares), Text("target", target), Text("member", member));

    public static Wording OwnTypeParameter(string member, string parameter, string target) =>
        Of($"'{member}' declares its own {parameter}, which '{target}' would read as another type parameter", nameof(OwnTypeParameter),
            Text("member", member), Text("parameter", parameter), Text("target", target));

    public static Wording UsesUnmoved(string member, string name, Wording whose, string target) =>
        Of($"'{member}' uses {name}, {whose.English}, which '{target}' does not have", nameof(UsesUnmoved), Text("member", member), Text("name", name), Said("whose", whose), Text("target", target));

    public static Wording TypeParameterOf(string type) => Of($"a type parameter of '{type}'", nameof(TypeParameterOf), Text("type", type));

    public static Wording PrimaryParameterOf(string type) => Of($"a parameter of the primary constructor of '{type}'", nameof(PrimaryParameterOf), Text("type", type));

    public static Wording UsesBase(string member, string name, string target) =>
        Of($"'{member}' uses base.{name}, which in '{target}' would be another member", nameof(UsesBase), Text("member", member), Text("name", name), Text("target", target));

    /// <summary>Members a moved member uses that stay where they are, <paramref name="count"/> of them, in <paramref name="where"/>.</summary>
    public static Wording UsesStaying(string member, Wording names, int count, Wording where, Wording hint) =>
        Of($"'{member}' uses {names.English}, which {Plural.Agreeing(count, "stays", "stay")} in {where.English}{hint.English}", nameof(UsesStaying),
            Text("member", member), Said("names", names), Number("count", count), Said("where", where), Said("hint", hint));

    public static Wording ClassesBelow(string type) => Of($"the classes below '{type}'", nameof(ClassesBelow), Text("type", type));

    /// <summary>What a refusal adds to say what would do instead: pull up what a member uses, <paramref name="count"/> of them, with it.</summary>
    public static Wording PullUpWith(int count, string member) =>
        Of($": pull {Plural.Agreeing(count, "it", "them")} up with '{member}'", nameof(PullUpWith), Number("count", count), Text("member", member));

    public static Wording ToolkitMakesNoProperty(string name, string member) =>
        Of($"the MVVM Toolkit would make no property of '{name}' for {member}'s uses", nameof(ToolkitMakesNoProperty), Text("name", name), Text("member", member));

    // Aspire.

    public static Wording AspireFixStale =>
        Of("The Aspire reference was not added: the source changed since the fix was offered, and the reference is no longer missing there; request the fix again", nameof(AspireFixStale));

    public static Wording AppHostNotLoaded => Of("The AppHost is not loaded in the C# language server", nameof(AppHostNotLoaded));

    public static Wording AppHostResourcesTwice => Of("The AppHost declares multiple project resources with the same name", nameof(AppHostResourcesTwice));

    public static Wording ResourceNamedAlready(string name) => Of($"The AppHost has a resource named {name} already", nameof(ResourceNamedAlready), Text("name", name));

    public static Wording ResourceNotPlainlyNamed(string name) =>
        Of($"{name} is not named by a plain string in the AppHost, so it is renamed by hand", nameof(ResourceNotPlainlyNamed), Text("name", name));

    public static Wording ResourceReadEscaped(string file, string name) =>
        Of($"{file} reads {name} in a string written with escapes, so it is renamed by hand", nameof(ResourceReadEscaped), Text("file", file), Text("name", name));

    public static Wording ResourceNameLength => Of("A resource's name has 1 to 64 characters", nameof(ResourceNameLength));

    public static Wording ResourceNameStart => Of("A resource's name begins with a letter", nameof(ResourceNameStart));

    public static Wording ResourceNameCharacters => Of("A resource's name has only letters, digits and dashes", nameof(ResourceNameCharacters));

    public static Wording ResourceNameDashes => Of("A resource's name has no dash at its end and no two together", nameof(ResourceNameDashes));

    // Godot's fixes.

    public static Wording NotInGodotProject(string file) => Of($"{file} is in no Godot project the C# language server has loaded", nameof(NotInGodotProject), Text("file", file));

    public static Wording NoScriptClass(string script) => Of($"No class of the code is the script {script}", nameof(NoScriptClass), Text("script", script));

    public static Wording NoFileDeclares(string type) => Of($"No file of the code declares {type}", nameof(NoFileDeclares), Text("type", type));

    public static Wording NotAMethodNameInCSharp(string name) => Of($"'{name}' is not a name C# takes for a method", nameof(NotAMethodNameInCSharp), Text("name", name));

    public static Wording MemberNamedAlready(string type, string name) => Of($"{type} has a member {name} already", nameof(MemberNamedAlready), Text("type", type), Text("name", name));

    public static Wording NotAPropertyNameInCSharp(string name) => Of($"'{name}' is not a name C# takes for a property", nameof(NotAPropertyNameInCSharp), Text("name", name));

    public static Wording PropertyNamedAlready(string type, string name) => Of($"{type} has a property {name} already", nameof(PropertyNamedAlready), Text("type", type), Text("name", name));

    public static Wording GetNodeNotFound => Of("The GetNode call was not found", nameof(GetNodeNotFound));

    public static Wording GetNodeUntyped => Of("The GetNode call no longer asks for a type there", nameof(GetNodeUntyped));

    public static Wording NoTypeNamed(string type) => Of($"No type of the code is {type}", nameof(NoTypeNamed), Text("type", type));

    // Test doubles.

    public static Wording FillArgumentsWhere(string library) =>
        Of($"Fill Arguments with Doubles fills the missing arguments of the call the caret is in with {library}'s doubles, where its project references it", nameof(FillArgumentsWhere),
            Text("library", library));

    public static Wording CreateFakeWhere => Of("Create Fake makes a fake of an interface, or of a class with members a fake can override: put the caret on its name", nameof(CreateFakeWhere));

    public static Wording ProjectDoesNotSee(string project, string type) => Of($"{project} does not see {type}", nameof(ProjectDoesNotSee), Text("project", project), Text("type", type));

    public static Wording FileAlreadyIn(string file, string project) => Of($"{file} is already in {project}", nameof(FileAlreadyIn), Text("file", file), Text("project", project));

    // Find Clones of Selection.

    public static Wording SelectionInNoFile => Of("The selection is in no C# file of the solution", nameof(SelectionInNoFile));

    public static Wording SelectionInNoStatement => Of("The selection is in no statement: Find Clones of Selection compares statements", nameof(SelectionInNoStatement));

    // Extract Method from clones.

    public static Wording ClonesTwoOrMore => Of("A group of clones has two or more", nameof(ClonesTwoOrMore));

    public static Wording CloneGone(string place) => Of($"{place} no longer holds the clone's statements: find the clones again", nameof(CloneGone), Text("place", place));

    public static Wording ClonesUnlike => Of("The clones are no longer alike: find the clones again", nameof(ClonesUnlike));

    public static Wording CloneInNoMember(string place) =>
        Of($"The clone at {place} is in no type's member, where no method can be added or called from", nameof(CloneInNoMember), Text("place", place));

    public static Wording ClonesInTwoProjects(string first, string other) =>
        Of($"The clones are in two projects, {first} and {other}: one method can't serve both", nameof(ClonesInTwoProjects), Text("first", first), Text("other", other));

    public static Wording ClonesReturnAndSet(string name) =>
        Of($"The clones return from their method and set {name}, which it passes out too; one method returns one", nameof(ClonesReturnAndSet), Text("name", name));

    public static Wording LambdaWrites(string name) => Of($"A lambda in the clones writes {name}, which a method would take as a copy", nameof(LambdaWrites), Text("name", name));

    public static Wording OwnMembersInStatic(string type, string place) =>
        Of($"The clones use {type}'s own members, which the clone at {place}, in a static member, can't reach", nameof(OwnMembersInStatic), Text("type", type), Text("place", place));

    public static Wording OwnMembersApart(string type, string other) =>
        Of($"The clones use {type}'s own members, which the clone in {other} can't reach through one method", nameof(OwnMembersApart), Text("type", type), Text("other", other));

    public static Wording GenericApart(string type, string other) =>
        Of($"The clones are in two types, and {type} is generic: a method of it can't be called from {other} without its type arguments", nameof(GenericApart),
            Text("type", type), Text("other", other));

    public static Wording TypeUnreached(string type, string other) => Of($"{type} can't be reached from the clone in {other}", nameof(TypeUnreached), Text("type", type), Text("other", other));

    public static Wording FlowUnknown => Of("The C# language server could not tell how the clones' code flows", nameof(FlowUnknown));

    public static Wording ReturnsPartway(string place) =>
        Of($"The clone at {place} returns from its method partway, which a method of its code can't do for it", nameof(ReturnsPartway), Text("place", place));

    public static Wording ReturnUnknown => Of("The C# language server could not tell what the clones return from", nameof(ReturnUnknown));

    public static Wording ReturnDifferently(string first, string other) =>
        Of($"The clones return from {first} and {other}, which return differently", nameof(ReturnDifferently), Text("first", first), Text("other", other));

    public static Wording JumpsOut => Of("The clones break, continue or go to a label outside them, which a method of their code can't do for them", nameof(JumpsOut));

    public static Wording YieldsValues => Of("The clones yield their method's values, which a method of their code can't do for them", nameof(YieldsValues));

    public static Wording HoldsUnsafe => Of("The clones hold unsafe code, which Passenger moves into no method", nameof(HoldsUnsafe));

    public static Wording CallsLocalFunction(string name) =>
        Of($"The clones call {name}, a local function only their method sees", nameof(CallsLocalFunction), Text("name", name));

    public static Wording UsesQueryVariable(string name) => Of($"The clones use {name}, a query's variable, which no method takes", nameof(UsesQueryVariable), Text("name", name));

    public static Wording DeclaredOnlyHere(string name, string place, string theirs, string other) =>
        Of($"{name} at {place} is a variable the clone declares, but {theirs} at {other} is not", nameof(DeclaredOnlyHere),
            Text("name", name), Text("place", place), Text("theirs", theirs), Text("other", other));

    public static Wording OutsideOnlyHere(string name, string place, string theirs, string other) =>
        Of($"{name} at {place} is a variable from outside it, but {theirs} at {other} is not", nameof(OutsideOnlyHere),
            Text("name", name), Text("place", place), Text("theirs", theirs), Text("other", other));

    public static Wording StandsForBoth(string name, string place, string was, string matched, string other) =>
        Of($"{name} at {place} stands for both {was} and {matched} at {other}", nameof(StandsForBoth),
            Text("name", name), Text("place", place), Text("was", was), Text("matched", matched), Text("other", other));

    public static Wording TypedApart(string name, string place, string type, string theirs, string other, string theirType) =>
        Of($"{name} at {place} is {type} where {theirs} at {other} is {theirType}", nameof(TypedApart),
            Text("name", name), Text("place", place), Text("type", type), Text("theirs", theirs), Text("other", other), Text("theirType", theirType));

    public static Wording RefLocal(string name, string place) =>
        Of($"{name} at {place} is a ref local, which a method takes only as a copy", nameof(RefLocal), Text("name", name), Text("place", place));

    public static Wording NamesDiffer(string name, string place, string theirs, string other) =>
        Of($"The clones name different things: {name} at {place}, {theirs} at {other}; one method can't take both", nameof(NamesDiffer),
            Text("name", name), Text("place", place), Text("theirs", theirs), Text("other", other));

    public static Wording StandsForSet(string name, string place, Wording names, string first) =>
        Of($"{name} at {place} stands for {names.English} at {first} and is set there, which one method taking them apart can't do", nameof(StandsForSet),
            Text("name", name), Text("place", place), Said("names", names), Text("first", first));

    public static Wording StandsForFlowing(string name, string place, Wording names, string first) =>
        Of($"{name} at {place} stands for {names.English} at {first}, and its value flows on", nameof(StandsForFlowing),
            Text("name", name), Text("place", place), Said("names", names), Text("first", first));

    public static Wording ClonesLeaveMany(Wording names) =>
        Of($"The clones leave {names.English} to the code after them, and one method returns one", nameof(ClonesLeaveMany), Said("names", names));

    public static Wording Unreturnable(string name) => Of($"{name}'s value, which flows on, is of a type a method can't return", nameof(Unreturnable), Text("name", name));

    public static Wording InterpolationDiffers(string place) =>
        Of($"The clones' strings differ inside an interpolated string, at {place}, which a parameter can't stand for", nameof(InterpolationDiffers), Text("place", place));

    public static Wording ConstantDiffers(string constant, string place, string other) =>
        Of($"{constant} at {place} is a constant, where another clone writes {other}; a parameter can't stand for it", nameof(ConstantDiffers),
            Text("constant", constant), Text("place", place), Text("other", other));

    public static Wording TypesDiffer(string value, string place, string theirs, string other) =>
        Of($"{value} at {place} and {theirs} at {other} are of different types, which one parameter can't take", nameof(TypesDiffer),
            Text("value", value), Text("place", place), Text("theirs", theirs), Text("other", other));

    public static Wording NoVariable(string name) => Of($"{name} is no variable a method can take", nameof(NoVariable), Text("name", name));

    public static Wording TypeUnnamed(string type) => Of($"The clones' code uses a value of {type}, a type the method could not name", nameof(TypeUnnamed), Text("type", type));

    // StaleCallers: a Hot Reload update leaving loaded code calling a changed member as it was.

    /// <summary>What a member whose signature changed is, as <see cref="SignatureNeedsRestart"/> says it.</summary>
    public enum ChangedKind
    {
        Constructor,
        Operator,
        Indexer,
        Property,
        Event,
        Method,
    }

    public static Wording SignatureNeedsRestart(ChangedKind kind, string member, string file, string line)
    {
        string what = kind.ToString().ToLowerInvariant();
        return Of($"Changing the signature of {what} '{member}' requires restarting the application: {file}:{line} still calls it as it was",
            nameof(SignatureNeedsRestart), Text("kind", what), Text("member", member), Text("file", file), Text("line", line));
    }

    public static Wording OffWindowsNeedsRestart(string assembly) =>
        Of($"Applying this edit requires restarting the application: its calls in {assembly} could not be made to work off Windows",
            nameof(OffWindowsNeedsRestart), Text("assembly", assembly));

    public static Wording RoslynFailedAtEdit =>
        Of($"Applying this edit requires restarting the application: Roslyn failed as it compared it with the running code", nameof(RoslynFailedAtEdit));

    // JsonFixes, EndpointJson and AotFixes: what a change offered in code that is to run trimmed or as native AOT is called.

    public static Wording SourceGeneratedJson(string context) => Of($"Use source-generated JSON through {context}", nameof(SourceGeneratedJson), Text("context", context));

    public static Wording EndpointJson(string context) => Of($"Give the endpoints' JSON types to {context}", nameof(EndpointJson), Text("context", context));

    public static Wording AppBaseDirectory => Of("Use AppContext.BaseDirectory", nameof(AppBaseDirectory));

    public static Wording ArrayByNew => Of("Make the array with new", nameof(ArrayByNew));

    private static Wording Of(string english, string key, params WordingArgument[] arguments) => new(english, key, arguments.Length == 0 ? null : arguments);

    private static WordingArgument Text(string name, string text) => new(name, Text: text);

    private static WordingArgument Said(string name, Wording words) => new(name, Words: words);

    private static WordingArgument Number(string name, int number) => new(name, Number: number);
}
