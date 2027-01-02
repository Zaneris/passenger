using System.Globalization;

namespace Passenger.Core;

/// <summary>Every word Windows Forms' designer (src/Passenger.WinFormsDesigner) says for a person to read, as
/// <see cref="DesignerSaid"/>: a member's English is what its key, the member's name, says in Core's FormDesignerWords.resx
/// given these arguments, which a unit test holds, so the window says it in the person's language and an agent reads it as
/// it is. Compiled into Core and, as a linked file, into the designer, which carries none of Passenger's words.</summary>
public static class DesignerSays
{
    /// <summary>Words said as written in every language: Windows Forms' own, a program's, a name.</summary>
    public static DesignerSaid AsWritten(string text) => new(text);

    // The Toolbox's groups, as Windows Forms' designers have always headed them.

    public static DesignerSaid CommonControls => Of("Common Controls", nameof(CommonControls));

    public static DesignerSaid Containers => Of("Containers", nameof(Containers));

    public static DesignerSaid MenusAndToolbars => Of("Menus & Toolbars", nameof(MenusAndToolbars));

    public static DesignerSaid Data => Of("Data", nameof(Data));

    public static DesignerSaid Components => Of("Components", nameof(Components));

    public static DesignerSaid Printing => Of("Printing", nameof(Printing));

    public static DesignerSaid Dialogs => Of("Dialogs", nameof(Dialogs));

    public static DesignerSaid MoreControls => Of("More Controls", nameof(MoreControls));

    public static DesignerSaid AssemblyComponents(string assembly) => Of($"{assembly} Components", nameof(AssemblyComponents), Text("assembly", assembly));

    // What the designer could not draw, or why it drew nothing.

    public static DesignerSaid NoSurface(string name, string type) =>
        Of($"{name} derives from {type}, no control: it has no surface to draw", nameof(NoSurface), Text("name", name), Text("type", type));

    public static DesignerSaid DidNotLoad(string type, string why) => Of($"{type} did not load on the design surface: {why}", nameof(DidNotLoad), Text("type", type), Text("why", why));

    public static DesignerSaid DrawnAsForm(string type) => Of($"{type} is not found until the project is built: drawn as a Form", nameof(DrawnAsForm), Text("type", type));

    public static DesignerSaid NotFoundUntilBuilt(string type) => Of($"{type} is not found until the project is built", nameof(NotFoundUntilBuilt), Text("type", type));

    // Why a control its own code stops is not drawn, said in its place.

    public static DesignerSaid CallsAbsent(string type, string function, string library) =>
        Of($"{type} calls {function} of {library}, which isn't on this system", nameof(CallsAbsent), Text("type", type), Text("function", function), Text("library", library));

    public static DesignerSaid NeedsLibrary(string type, string library) => Of($"{type} needs {library}, which isn't on this system", nameof(NeedsLibrary), Text("type", type), Text("library", library));

    public static DesignerSaid NeedsComponent(string type) => Of($"{type} needs a COM component that isn't on this system", nameof(NeedsComponent), Text("type", type));

    /// <summary>The same of an ActiveX control, off Windows: none is there for anyone to add.</summary>
    public static DesignerSaid ActiveX(string type) => Of($"{type} is an ActiveX control, and those run on Windows alone", nameof(ActiveX), Text("type", type));

    public static DesignerSaid Gone(string type, string instead) => Of($"Windows Forms no longer has {type}, on Windows either: {instead} takes its place", nameof(Gone), Text("type", type), Text("instead", instead));

    public static DesignerSaid BuiltOnGone(string type, string on, string instead) =>
        Of($"{type} is built on {on}, which Windows Forms no longer has, on Windows either: {instead} takes its place", nameof(BuiltOnGone), Text("type", type), Text("on", on), Text("instead", instead));

    public static DesignerSaid FrameworkOnly(string type, string missing) =>
        Of($"{type} uses {missing}, which only .NET Framework has", nameof(FrameworkOnly), Text("type", type), Text("missing", missing));

    public static DesignerSaid Failed(string type, string why) => Of($"{type} failed: {why}", nameof(Failed), Text("type", type), Text("why", why));

    public static DesignerSaid MadeNull(string field) => Of($"{field} was made null", nameof(MadeNull), Text("field", field));

    public static DesignerSaid FileUnread(string file, string why) => Of($"{file} could not be read: {why}", nameof(FileUnread), Text("file", file), Text("why", why));

    // A statement of the designer code it could not run.

    public static DesignerSaid HooksOnlyOwnMethod(string name) => Of($"The designer hooks only a method of the class to {name}", nameof(HooksOnlyOwnMethod), Text("name", name));

    public static DesignerSaid StatementUnread => Of("The designer does not read this statement", nameof(StatementUnread));

    public static DesignerSaid UsedBeforeMade(string name) => Of($"{name} is used before it is made", nameof(UsedBeforeMade), Text("name", name));

    public static DesignerSaid NullOf(string name, string type) => Of($"{name} of {type} is null", nameof(NullOf), Text("name", name), Text("type", type));

    public static DesignerSaid CodeUnread(string code) => Of($"The designer does not read {code}", nameof(CodeUnread), Text("code", code));

    public static DesignerSaid LiteralUnread(string code) => Of($"The designer does not read the literal {code}", nameof(LiteralUnread), Text("code", code));

    public static DesignerSaid UntypedNew => Of("The designer does not read new() of no type here", nameof(UntypedNew));

    public static DesignerSaid UntypedArray => Of("The designer does not read an array of no type here", nameof(UntypedArray));

    public static DesignerSaid NamesNothing(string name) => Of($"{name} names no component of the form, nor anything a type has", nameof(NamesNothing), Text("name", name));

    public static DesignerSaid NoPropertyOf(string member, string type) => Of($"{member} is no property of {type}", nameof(NoPropertyOf), Text("member", member), Text("type", type));

    public static DesignerSaid NoConstructor(string type, int count) =>
        Of($"{type} has no constructor taking {Arguments(count)}", nameof(NoConstructor), Text("type", type), Number("count", count));

    public static DesignerSaid NoOverload(string method, int count) =>
        Of($"{method} has no overload taking {Arguments(count)}", nameof(NoOverload), Text("method", method), Number("count", count));

    public static DesignerSaid CallsOwnMethod(string name) => Of($"{name}() calls a method of the class, which the designer does not run", nameof(CallsOwnMethod), Text("name", name));

    public static DesignerSaid NoNumber(string value) => Of($"{value} is no number to negate", nameof(NoNumber), Text("value", value));

    // What the designer could not make of a component or its items.

    public static DesignerSaid HasNo(string type, string member) => Of($"{type} has no {member}", nameof(HasNo), Text("type", type), Text("member", member));

    public static DesignerSaid TakesNoItems(string member) => Of($"{member} takes no items", nameof(TakesNoItems), Text("member", member));

    public static DesignerSaid NoToolboxItemsHere => Of("Windows Forms' container designer makes no Toolbox items here", nameof(NoToolboxItemsHere));

    public static DesignerSaid NoEvent(string type, string name) => Of($"{type} has no event {name}", nameof(NoEvent), Text("type", type), Text("name", name));

    // Windows Forms writing the form's code.

    public static DesignerSaid NoSerializer(string type) => Of($"Windows Forms has no serializer for {type}", nameof(NoSerializer), Text("type", type));

    public static DesignerSaid CodeUnwritten(string why) => Of($"Windows Forms could not write the form's code: {why}", nameof(CodeUnwritten), Text("why", why));

    public static DesignerSaid NoInitializeWritten => Of("Windows Forms wrote no InitializeComponent", nameof(NoInitializeWritten));

    private static DesignerSaid Of(string english, string key, params DesignerSaidArgument[] arguments) => new(english, key, arguments.Length == 0 ? null : arguments);

    private static DesignerSaidArgument Text(string name, string text) => new(name, Text: text);

    private static DesignerSaidArgument Number(string name, int number) => new(name, Number: number);

    /// <summary>A count of arguments in English, as the key's plural writes it.</summary>
    private static string Arguments(int count) => count == 1 ? "1 such argument" : $"{count.ToString(CultureInfo.InvariantCulture)} such arguments";
}
