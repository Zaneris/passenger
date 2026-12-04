using System.Globalization;

namespace Passenger.Inspector;

/// <summary>Every word an app's inspector answers for a person to read in the Live Visual Tree, as <see cref="InspectorSaid"/>:
/// a member's English is what its key, the member's name, says in the App's LiveTree/InspectorWords.resx given these
/// arguments, which a unit test holds, so the window says it in the person's language and an agent reads it as it is. A
/// value's source and a style's kind are keyed by their own names (<see cref="ValueSources"/>, <see cref="StyleKinds"/>).
/// Compiled into every inspector (Avalonia's, WPF's, WinUI's, MAUI's and Windows Forms') and the App, the inspectors
/// carrying none of Passenger's words.</summary>
public static class InspectorSays
{
    /// <summary>Words said as written in every language: a name, a selector, a binding, a path, the framework's own.</summary>
    public static InspectorSaid AsWritten(string text) => new(text);

    /// <summary>A value's source, one of <see cref="ValueSources"/>, as the window names it, its key the source itself.</summary>
    public static InspectorSaid Source(string source) => Of(source, source);

    /// <summary>A style's kind, one of <see cref="StyleKinds"/>, as the window names it, its key the kind itself.</summary>
    public static InspectorSaid Kind(string kind) => Of(kind switch
    {
        StyleKinds.ThemeStyle => "Theme style",
        StyleKinds.TemplatedParentTheme => "Templated parent's theme",
        StyleKinds.TemplateTrigger => "Template trigger",
        _ => kind,
    }, kind);

    /// <summary>What gave a property its value (one of <see cref="ValueSources"/>) where the details name it apart from its
    /// row: what an inherited value's ancestor had, what overrides a setter.</summary>
    public static InspectorSaid Giver(string source) => source switch
    {
        ValueSources.Current => TheControlItself,
        ValueSources.Local => ItsLocalValue,
        ValueSources.Animation => AnAnimation,
        ValueSources.Style => AStyle,
        ValueSources.Theme => ItsDefaultStyle,
        ValueSources.Template => ItsTemplate,
        ValueSources.Inherited => AValueItInherits,
        _ => AValue,
    };

    public static InspectorSaid TheControlItself => Of("the control itself (SetCurrentValue)", nameof(TheControlItself));

    public static InspectorSaid ItsLocalValue => Of("its local value", nameof(ItsLocalValue));

    public static InspectorSaid AnAnimation => Of("an animation", nameof(AnAnimation));

    public static InspectorSaid AStyle => Of("a style", nameof(AStyle));

    public static InspectorSaid ItsDefaultStyle => Of("its default style", nameof(ItsDefaultStyle));

    public static InspectorSaid ItsTemplate => Of("its template", nameof(ItsTemplate));

    public static InspectorSaid AValueItInherits => Of("a value it inherits", nameof(AValueItInherits));

    public static InspectorSaid AValue => Of("a value", nameof(AValue));

    // What a property's row says of where its value came from.

    public static InspectorSaid SetItself => Of("Set by the control itself (SetCurrentValue)", nameof(SetItself));

    public static InspectorSaid InheritedFrom(string ancestor, string source)
    {
        InspectorSaid giver = Giver(source);
        return Of($"From {ancestor} ({giver.English})", nameof(InheritedFrom), Text("ancestor", ancestor), Said("giver", giver));
    }

    public static InspectorSaid TemplateOf(string element) => Of($"{element}'s template", nameof(TemplateOf), Text("element", element));

    public static InspectorSaid BindingIn(string binding, InspectorSaid made) => Of($"{binding} in {made.English}", nameof(BindingIn), Text("binding", binding), Said("made", made));

    public static InspectorSaid StyleFrom(string selector, InspectorSaid origin) =>
        Of($"{selector} ({origin.English})", nameof(StyleFrom), Text("selector", selector), Said("origin", origin));

    public static InspectorSaid Coerced => Of("coerced", nameof(Coerced));

    public static InspectorSaid Beside(InspectorSaid first, InspectorSaid then) => Of($"{first.English}, {then.English}", nameof(Beside), Said("first", first), Said("then", then));

    // WPF's sources with no setter to point at, and the setters it took a value from.

    public static InspectorSaid ItsStyle => Of("its Style", nameof(ItsStyle));

    public static InspectorSaid TriggerOfItsStyle => Of("a trigger of its Style", nameof(TriggerOfItsStyle));

    public static InspectorSaid ImplicitStyleFor(string type) => Of($"the implicit Style for {type}", nameof(ImplicitStyleFor), Text("type", type));

    public static InspectorSaid DefaultStyleOf(string type) => Of($"{type}'s default style (the theme)", nameof(DefaultStyleOf), Text("type", type));

    public static InspectorSaid TriggerOfDefaultStyleOf(string type) => Of($"a trigger of {type}'s default style (the theme)", nameof(TriggerOfDefaultStyleOf), Text("type", type));

    public static InspectorSaid TriggerOfItsTemplate => Of("a trigger of its template", nameof(TriggerOfItsTemplate));

    public static InspectorSaid ItsParentsTemplate => Of("its parent's template", nameof(ItsParentsTemplate));

    public static InspectorSaid TriggerOfItsParentsTemplate => Of("a trigger of its parent's template", nameof(TriggerOfItsParentsTemplate));

    public static InspectorSaid TriggerOfTemplateOf(string element) => Of($"a trigger of {element}'s template", nameof(TriggerOfTemplateOf), Text("element", element));

    public static InspectorSaid ConditionOfItsStyle(string condition) => Of($"{condition} of its Style", nameof(ConditionOfItsStyle), Text("condition", condition));

    public static InspectorSaid ConditionOfDefaultStyleOf(string condition, string type) =>
        Of($"{condition} of {type}'s default style (the theme)", nameof(ConditionOfDefaultStyleOf), Text("condition", condition), Text("type", type));

    public static InspectorSaid ConditionOfItsTemplate(string condition) => Of($"{condition} of its template", nameof(ConditionOfItsTemplate), Text("condition", condition));

    public static InspectorSaid ConditionOfTemplateOf(string condition, string element) =>
        Of($"{condition} of {element}'s template", nameof(ConditionOfTemplateOf), Text("condition", condition), Text("element", element));

    // WinUI's givers of a value.

    public static InspectorSaid VisualStateFor(string key, string type) => Of($"Visual state {key} for {type}", nameof(VisualStateFor), Text("key", key), Text("type", type));

    public static InspectorSaid StyleKeyFor(string key, string type) => Of($"Style {key} for {type}", nameof(StyleKeyFor), Text("key", key), Text("type", type));

    public static InspectorSaid StyleFor(string type) => Of($"Style for {type}", nameof(StyleFor), Text("type", type));

    // Why an element has no place in the app's XAML.

    public static InspectorSaid TemplateUnrecorded(string type) =>
        Of($"Made by {type}'s template, which was compiled without source information (a theme's, or a Release build's)", nameof(TemplateUnrecorded), Text("type", type));

    public static InspectorSaid CodeOrUnrecorded =>
        Of("Made in code, or by XAML compiled without source information (a Release build, or AvaloniaXamlCreateSourceInfo off)", nameof(CodeOrUnrecorded));

    public static InspectorSaid TemplateWithoutLines(string type) =>
        Of($"Made by {type}'s template, which was compiled without line information (a theme's, or a Release build's)", nameof(TemplateWithoutLines), Text("type", type));

    public static InspectorSaid CodeOrWithoutLines =>
        Of("Made in code, or by XAML compiled without line information (a Release build, or XamlDebuggingInformation off)", nameof(CodeOrWithoutLines));

    public static InspectorSaid MauiRecordedNone =>
        Of("MAUI recorded no place in the app's XAML for it: its Debug build records one for each element its XAML makes", nameof(MauiRecordedNone));

    public static InspectorSaid MadeByWinUIsTheme => Of("WinUI's theme made it, in a control's template", nameof(MadeByWinUIsTheme));

    public static InspectorSaid NoXamlRecorded => Of("The app's build recorded no XAML for it", nameof(NoXamlRecorded));

    public static InspectorSaid NoDesignerCodeNames => Of("Made in code: no designer code names it", nameof(NoDesignerCodeNames));

    // Where a style comes from.

    public static InspectorSaid ItsThemeIn(string file) => Of($"its Theme, {file}", nameof(ItsThemeIn), Text("file", file));

    public static InspectorSaid ItsTheme => Of("its Theme", nameof(ItsTheme));

    public static InspectorSaid FromResources => Of("resources", nameof(FromResources));

    public static InspectorSaid BasedOnBy(string selector) => Of($"BasedOn by {selector}", nameof(BasedOnBy), Text("selector", selector));

    public static InspectorSaid SetOnIt => Of("Set on it", nameof(SetOnIt));

    public static InspectorSaid ImplicitFor(string type) => Of($"Implicit, for {type}", nameof(ImplicitFor), Text("type", type));

    public static InspectorSaid OfItsStyle(string selector) => Of($"Of its Style {selector}", nameof(OfItsStyle), Text("selector", selector));

    public static InspectorSaid OfItsTemplate => Of("Of its template", nameof(OfItsTemplate));

    public static InspectorSaid OfTemplateSetting(string element, string name) =>
        Of($"Of {element}'s template, setting #{name}", nameof(OfTemplateSetting), Text("element", element), Text("name", name));

    public static InspectorSaid ThemesDefaultStyle => Of("The theme's default style", nameof(ThemesDefaultStyle));

    public static InspectorSaid OfThemesDefaultStyle => Of("Of the theme's default style", nameof(OfThemesDefaultStyle));

    // Why a style does not apply.

    public static InspectorSaid NotAppliedWhenStyled =>
        Of("Avalonia did not apply it when it styled this control (the style, its name or its place came after)", nameof(NotAppliedWhenStyled));

    public static InspectorSaid SelectorNoMatchNow => Of("its selector does not match now", nameof(SelectorNoMatchNow));

    public static InspectorSaid StylesItsHostAlone => Of("it styles its host alone", nameof(StylesItsHostAlone));

    /// <summary>The control a selector's part is matched on, as the words about it name it, and whose it is.</summary>
    public static InspectorSaid It => Of("it", nameof(It));

    public static InspectorSaid Its => Of("its", nameof(Its));

    public static InspectorSaid ItsTemplatedParent(string element) => Of($"its templated parent {element}", nameof(ItsTemplatedParent), Text("element", element));

    public static InspectorSaid ItsTemplatedParents(string element) => Of($"its templated parent {element}'s", nameof(ItsTemplatedParents), Text("element", element));

    public static InspectorSaid ItsLogicalParent(string element) => Of($"its logical parent {element}", nameof(ItsLogicalParent), Text("element", element));

    public static InspectorSaid ItsLogicalParents(string element) => Of($"its logical parent {element}'s", nameof(ItsLogicalParents), Text("element", element));

    public static InspectorSaid NotInATemplate(InspectorSaid who) => Of($"{who.English} is not part of a control's template (`/template/`)", nameof(NotInATemplate), Said("who", who));

    public static InspectorSaid NoLogicalParent(InspectorSaid who, string selector) =>
        Of($"{who.English} has no logical parent to match `{selector}`", nameof(NoLogicalParent), Said("who", who), Text("selector", selector));

    public static InspectorSaid NoAncestorMatches(InspectorSaid who, string selector) =>
        Of($"no logical ancestor of {who.English} matches `{selector}`", nameof(NoAncestorMatches), Said("who", who), Text("selector", selector));

    public static InspectorSaid NotThemesType(InspectorSaid who, string type, string target) =>
        Of($"{who.English} is a {type}, not the {target} its theme styles", nameof(NotThemesType), Said("who", who), Text("type", type), Text("target", target));

    public static InspectorSaid MatchesNoneOf(InspectorSaid who, string selector, InspectorSaid why) =>
        Of($"{who.English} matches none of `{selector}`: {why.English}", nameof(MatchesNoneOf), Said("who", who), Text("selector", selector), Said("why", why));

    public static InspectorSaid NotA(InspectorSaid who, string type, string wanted) =>
        Of($"{who.English} is a {type}, not a {wanted}", nameof(NotA), Said("who", who), Text("type", type), Text("wanted", wanted));

    public static InspectorSaid NotDerivedFrom(InspectorSaid who, string type, string wanted) =>
        Of($"{who.English} is a {type}, not derived from {wanted}", nameof(NotDerivedFrom), Said("who", who), Text("type", type), Text("wanted", wanted));

    public static InspectorSaid NameIsNot(InspectorSaid its, string named, string name) =>
        Of($"{its.English} Name is {named}, not {name}", nameof(NameIsNot), Said("its", its), Text("named", named), Text("name", name));

    public static InspectorSaid HasNoName(InspectorSaid who, string name) => Of($"{who.English} has no Name, not {name}", nameof(HasNoName), Said("who", who), Text("name", name));

    public static InspectorSaid NotActiveOn(string test, InspectorSaid who) => Of($"`{test}` is not active on {who.English}", nameof(NotActiveOn), Text("test", test), Said("who", who));

    public static InspectorSaid NotInClasses(string test, InspectorSaid its) => Of($"`{test}` is not in {its.English} Classes", nameof(NotInClasses), Text("test", test), Said("its", its));

    public static InspectorSaid RuledOut(InspectorSaid who, string test) => Of($"{who.English} matches what `{test}` rules out", nameof(RuledOut), Said("who", who), Text("test", test));

    public static InspectorSaid NoPropertyFor(InspectorSaid who, string property, string test) =>
        Of($"{who.English} has no property {property} for `{test}`", nameof(NoPropertyFor), Said("who", who), Text("property", property), Text("test", test));

    public static InspectorSaid PropertyIsNot(InspectorSaid its, string property, string value, string wanted) =>
        Of($"{its.English} {property} is {value}, not {wanted}", nameof(PropertyIsNot), Said("its", its), Text("property", property), Text("value", value), Text("wanted", wanted));

    public static InspectorSaid PropertyIsEmpty(InspectorSaid its, string property, string wanted) =>
        Of($"{its.English} {property} is empty, not {wanted}", nameof(PropertyIsEmpty), Said("its", its), Text("property", property), Text("wanted", wanted));

    public static InspectorSaid NotNumbered(InspectorSaid who, string test) => Of($"{who.English} is not among numbered children for `{test}`", nameof(NotNumbered), Said("who", who), Text("test", test));

    public static InspectorSaid ChildNotTaken(InspectorSaid who, int position, string test) =>
        Of(string.Create(CultureInfo.InvariantCulture, $"{who.English} is child {position}, which `{test}` does not take"), nameof(ChildNotTaken),
            Said("who", who), Number("position", position), Text("test", test));

    public static InspectorSaid EitherFails(InspectorSaid first, InspectorSaid then) => Of($"{first.English}; and {then.English}", nameof(EitherFails), Said("first", first), Said("then", then));

    public static InspectorSaid AlsoFails(InspectorSaid first, InspectorSaid then) => Of($"{first.English}, and {then.English}", nameof(AlsoFails), Said("first", first), Said("then", then));

    public static InspectorSaid BindingNotAwaited => Of("Its binding's value is not the one it waits for", nameof(BindingNotAwaited));

    public static InspectorSaid WhenItsEventComes => Of("It applies when its event comes", nameof(WhenItsEventComes));

    public static InspectorSaid NamesNoProperty => Of("It names no property", nameof(NamesNoProperty));

    public static InspectorSaid NotInItsTemplate(string name) => Of($"{name} is not in its template", nameof(NotInItsTemplate), Text("name", name));

    public static InspectorSaid IsNotValue(string property, string value, string wanted) =>
        Of($"{property} is {value}, not {wanted}", nameof(IsNotValue), Text("property", property), Text("value", value), Text("wanted", wanted));

    // What overrides a style's setter.

    public static InspectorSaid AnotherFrame => Of("another frame", nameof(AnotherFrame));

    public static InspectorSaid AnotherSetterOfItsStyle => Of("another setter of its Style", nameof(AnotherSetterOfItsStyle));

    public static InspectorSaid TemplateThatMadeIt => Of("the template that made it", nameof(TemplateThatMadeIt));

    public static InspectorSaid TriggerOfTemplateThatMadeIt => Of("a trigger of the template that made it", nameof(TriggerOfTemplateThatMadeIt));

    public static InspectorSaid AnotherSetterOfDefaultStyle => Of("another setter of its default style", nameof(AnotherSetterOfDefaultStyle));

    public static InspectorSaid TriggerOfItsDefaultStyle => Of("a trigger of its default style", nameof(TriggerOfItsDefaultStyle));

    public static InspectorSaid ALaterSetter => Of("a later setter", nameof(ALaterSetter));

    // What a property breakpoint's stop says of the change it stopped at.

    public static InspectorSaid ValueChanged(string before, string after) =>
        Of($"Previous Value: {before}, New Value: {after}", nameof(ValueChanged), Text("before", before), Text("after", after));

    public static InspectorSaid ChangedBy(InspectorSaid change, InspectorSaid by) => Of($"{change.English}, by {by.English}", nameof(ChangedBy), Said("change", change), Said("by", by));

    public static InspectorSaid ChangedAs(InspectorSaid change, InspectorSaid how) => Of($"{change.English}, {how.English}", nameof(ChangedAs), Said("change", change), Said("how", how));

    public static InspectorSaid ByInheritance => Of("inherited", nameof(ByInheritance));

    public static InspectorSaid ItsBinding(string binding) => Of($"its binding {binding}", nameof(ItsBinding), Text("binding", binding));

    public static InspectorSaid ThemeStyleCalled(InspectorSaid style) => Of($"theme {style.English}", nameof(ThemeStyleCalled), Said("style", style));

    public static InspectorSaid StyleCalled(InspectorSaid style) => Of($"style {style.English}", nameof(StyleCalled), Said("style", style));

    private static InspectorSaid Of(string english, string key, params InspectorSaidArgument[] arguments) => new(english, key, arguments.Length == 0 ? null : arguments);

    private static InspectorSaidArgument Text(string name, string text) => new(name, Text: text);

    private static InspectorSaidArgument Said(string name, InspectorSaid words) => new(name, Words: words);

    private static InspectorSaidArgument Number(string name, int number) => new(name, Number: number);
}
