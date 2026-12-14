using System.CodeDom;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Globalization;

namespace Passenger.WinFormsDesigner;

/// <summary>What each component but the form is as a member of the form's class, as Windows Forms' own loader gives every
/// component: its field's access (Modifiers) and whether it has a field at all or is a local of InitializeComponent
/// (GenerateMember), each as the code read says it; Windows Forms' serializers write the code by them.</summary>
[ProvideProperty("Modifiers", typeof(IComponent))]
[ProvideProperty("GenerateMember", typeof(IComponent))]
internal sealed class Members(IDesignerHost host) : IExtenderProvider
{
    private readonly Dictionary<IComponent, MemberAttributes> access = [];
    private readonly HashSet<IComponent> locals = [];

    public bool CanExtend(object extendee) => extendee is IComponent component && component != host.RootComponent && component.Site?.Container == host.Container;

    [DesignOnly(true)]
    [Category("Design")]
    [DefaultValue(MemberAttributes.Private)]
    [TypeConverter(typeof(Access))]
    public MemberAttributes GetModifiers(IComponent component) => access.GetValueOrDefault(component, MemberAttributes.Private);

    public void SetModifiers(IComponent component, MemberAttributes modifiers) => access[component] = modifiers;

    [DesignOnly(true)]
    [Category("Design")]
    [DefaultValue(true)]
    public bool GetGenerateMember(IComponent component) => !locals.Contains(component);

    public void SetGenerateMember(IComponent component, bool member)
    {
        if (member)
        {
            locals.Remove(component);
        }
        else
        {
            locals.Add(component);
        }
    }

    /// <summary>A field's access as C# writes it, as a member's access.</summary>
    public static MemberAttributes Of(string modifiers) => modifiers switch
    {
        "public" => MemberAttributes.Public,
        "protected" => MemberAttributes.Family,
        "protected internal" => MemberAttributes.FamilyOrAssembly,
        "internal" => MemberAttributes.Assembly,
        _ => MemberAttributes.Private,
    };

    /// <summary>A member's access by the words C# writes it in, capitalized as the grid lists them.</summary>
    private sealed class Access : TypeConverter
    {
        private static readonly (string Text, MemberAttributes Value)[] Listed =
        [
            ("Public", MemberAttributes.Public), ("Protected", MemberAttributes.Family), ("Protected Internal", MemberAttributes.FamilyOrAssembly),
            ("Internal", MemberAttributes.Assembly), ("Private", MemberAttributes.Private),
        ];

        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
            value is string text && Listed.FirstOrDefault(l => string.Equals(l.Text, text.Trim(), StringComparison.OrdinalIgnoreCase)) is { Text: not null } found ? found.Value
                : base.ConvertFrom(context, culture, value);

        public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType) =>
            destinationType == typeof(string) && value is MemberAttributes given ? Listed.FirstOrDefault(l => l.Value == (given & MemberAttributes.AccessMask)).Text ?? "Private"
            : base.ConvertTo(context, culture, value, destinationType);

        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context) => new(Listed.Select(l => l.Value).ToArray());
    }
}
