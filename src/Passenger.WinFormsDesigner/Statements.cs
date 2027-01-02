using System.ComponentModel;
using System.Reflection;
using System.Windows.Forms;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>What running designer code asks of where it runs: the designer's surface, which sites each component and keeps
/// each handler's name, or a running app, where a component is made as the code makes it and a handler is the form's method.</summary>
internal interface IStatementPlace
{
    /// <summary>A component the code makes of a type for a field, from what it writes to make it.</summary>
    object Made(Type type, string field, DesignerValue made);

    /// <summary>A handler, a method of the form's by its name, hooked to an object's event.</summary>
    void Hook(object on, EventDescriptor raised, string handler);

    /// <summary>The form's resource manager as its code makes one.</summary>
    object Resources();

    /// <summary>Whether the code's locals are made as it makes them (a list's items, a tree's nodes, a grid's cell styles); in a
    /// running app those its own InitializeComponent made stand, and one its code changes is said not to be read.</summary>
    bool MakesLocals => false;

    /// <summary>A method the code calls on an object ended; nothing to do where the code runs as its app runs it.</summary>
    void Called(object on, string method)
    {
    }

    /// <summary>What stands for a component known not to be made as its field's type; null for one to make.</summary>
    object? Standing(string field) => null;

    /// <summary>Whether an object stands for one that could not be made, which has not all that its type has.</summary>
    bool StandsFor(object made) => false;
}

/// <summary>Designer code's statements run against a form's objects as its compiled InitializeComponent runs them: components
/// and the code's locals made, properties set along their dotted paths, methods called, handlers hooked. Each name the code
/// writes is the form's, a component's or a local's, as <paramref name="named"/> finds it. A form is laid out as its app lays
/// it out at 100% (96 DPI), scaled as it loads where its code was written at another font or screen, and what an edit
/// changes is written back in the code's units, so opening it anywhere changes no line of it.</summary>
internal sealed class Statements(Control root, Dictionary<string, object> made, Values values, Func<string, object?> named, IStatementPlace place)
{
    /// <summary>The locals the code declared with no value yet (<c>Label label1;</c>), which a later assignment makes.</summary>
    private readonly HashSet<string> declared = new(StringComparer.Ordinal);

    /// <summary>One statement run.</summary>
    public void Run(DesignerStatement statement)
    {
        switch (statement.Act)
        {
            case DesignerAct.Other when statement.Target.Length > 0 && statement.Value is { Kind: DesignerValueKinds.Declared }:
                declared.Add(statement.Target);
                return;
            case DesignerAct.Assign when statement.Target.Length == 0 && statement.Member is { } local && declared.Contains(local)
                && statement.Value is { Kind: DesignerValueKinds.New, Type: { } making } component && typeof(IComponent).IsAssignableFrom(values.Type(making)):
                // A component made as a local of InitializeComponent, of no field.
                made[local] = place.Made(values.Type(making), local, component);
                return;
            case DesignerAct.Other when statement.Target.Length > 0 && statement.Value is { Kind: DesignerValueKinds.New, Type: { } manager }
                && typeof(System.Resources.ResourceManager).IsAssignableFrom(values.Type(manager)):
                made[statement.Target] = place.Resources();
                return;
            case DesignerAct.Other when place.MakesLocals && statement is { Target.Length: > 0, Value: { } held }:
                made[statement.Target] = held is { Kind: DesignerValueKinds.New, Type: { } kind } && typeof(IComponent).IsAssignableFrom(values.Type(kind))
                    ? place.Made(values.Type(kind), statement.Target, held) : values.Of(held) ?? throw new DesignerException(DesignerSays.MadeNull(statement.Target));
                return;
            case DesignerAct.Create when statement.Target == "components":
                // The class's container is made once, by the form itself: the surface's own, or the app's.
                return;
            case DesignerAct.Create when place.Standing(statement.Target) is { } standing:
                made[statement.Target] = standing;
                return;
            case DesignerAct.Create when statement.Value is { Kind: DesignerValueKinds.New, Type: { } written } created:
                made[statement.Target] = place.Made(values.Type(written), statement.Target, created);
                return;
            case DesignerAct.Assign or DesignerAct.Call or DesignerAct.Hook when Lacks(statement):
                return;
            case DesignerAct.Assign:
                (object at, string last) = Reached(statement);
                if (TypeDescriptor.GetProperties(at)[last] is { } property)
                {
                    property.SetValue(at, values.Of(statement.Value!, property.PropertyType));
                    return;
                }
                PropertyInfo clr = at.GetType().GetProperty(last, BindingFlags.Public | BindingFlags.Instance) ?? throw new DesignerException(DesignerSays.HasNo(at.GetType().Name, last));
                clr.SetValue(at, values.Of(statement.Value!, clr.PropertyType));
                return;
            case DesignerAct.Call:
                (object on, string method) = Reached(statement);
                values.Call(on, method, statement.Arguments ?? []);
                place.Called(on, method);
                return;
            case DesignerAct.Hook:
                (object hooked, string name) = Walked(Owner(statement), statement.Member!);
                EventDescriptor raised = TypeDescriptor.GetEvents(hooked)[name] ?? throw new DesignerException(DesignerSays.NoEvent(hooked.GetType().Name, name));
                string handler = statement.Value switch
                {
                    { Kind: DesignerValueKinds.Name, Name: { } group } => group[(group.LastIndexOf('.') + 1)..],
                    { Kind: DesignerValueKinds.New, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } group }] } => group[(group.LastIndexOf('.') + 1)..],
                    _ => throw new DesignerException(DesignerSays.HooksOnlyOwnMethod(name)),
                };
                place.Hook(hooked, raised, handler);
                return;
            default:
                throw new DesignerException(DesignerSays.StatementUnread);
        }
    }

    /// <summary>Whether a statement is of a member that what stands for its component has not.</summary>
    private bool Lacks(DesignerStatement statement) =>
        statement.Target.Length > 0 && named(statement.Target) is { } owner && place.StandsFor(owner) && owner.GetType().GetMember(statement.Member!.Split('.')[0]).Length == 0;

    private object Owner(DesignerStatement statement) =>
        statement.Target.Length == 0 ? root : named(statement.Target) ?? throw new DesignerException(DesignerSays.UsedBeforeMade(statement.Target));

    /// <summary>What a statement acts on and the member it names there: a component's, or the root's, or, for a path that
    /// starts at a local the code made (its resource manager), that local's.</summary>
    private (object At, string Last) Reached(DesignerStatement statement) =>
        statement.Target.Length == 0 && statement.Member!.IndexOf('.') is var dot and > 0 && made.TryGetValue(statement.Member[..dot], out object? local)
            ? Walked(local, statement.Member[(dot + 1)..])
            : Walked(Owner(statement), statement.Member!);

    /// <summary>An object's properties read along a dotted path but its last name, and that name.</summary>
    private static (object At, string Last) Walked(object owner, string path)
    {
        string[] names = path.Split('.');
        object at = owner;
        foreach (string name in names[..^1])
        {
            at = (TypeDescriptor.GetProperties(at)[name] is { } property ? property.GetValue(at) : at.GetType().GetProperty(name)?.GetValue(at))
                ?? throw new DesignerException(DesignerSays.NullOf(name, at.GetType().Name));
        }
        return (at, names[^1]);
    }
}
