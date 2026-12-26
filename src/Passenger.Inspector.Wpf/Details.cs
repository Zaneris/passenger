using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Passenger.Inspector.Wpf;

/// <summary>One element looked at closely: its XAML, its layout, each dependency property with its value and where the value
/// came from, as WPF's own DependencyPropertyHelper.GetValueSource says (local, a style, its default style, a template, a
/// trigger, inheritance, the default), with the style's or template's XAML where WPF recorded it, and the styles and triggers
/// that could set its properties (<see cref="Styling"/>).</summary>
internal sealed class Details(Inspector inspector)
{
    public ElementDetails Of(DependencyObject element)
    {
        Type type = element.GetType();
        (SourcePlace? source, InspectorSaid? noSource) = SourceOf(inspector, element);
        Styling styling = new(element);
        FrameworkElement? framed = element as FrameworkElement;
        return new ElementDetails(
            inspector.IdOf(element),
            Words.TypeName(type),
            type.FullName ?? type.Name,
            framed?.Name is { Length: > 0 } name ? name : null,
            [],
            States(element),
            source,
            noSource,
            framed?.TemplatedParent is { } parent ? Describe(parent) : null,
            Layout(element),
            Properties(element, styling),
            styling.Reports());
    }

    /// <summary>Where an element's XAML is: its own element, or for a root made by its class (a Window, a UserControl) whose
    /// own place WPF did not record, the file its content came from, at its root (line 0); else why there is none.</summary>
    private static (SourcePlace?, InspectorSaid?) SourceOf(Inspector inspector, DependencyObject element)
    {
        if (Sources.Place(element) is { } own)
        {
            return (own, null);
        }
        if (element is FrameworkElement { TemplatedParent: { } parent })
        {
            return (null, InspectorSays.TemplateWithoutLines(Words.TypeName(parent.GetType())));
        }
        Queue<DependencyObject> next = new(inspector.Children(element));
        for (int seen = 0; next.Count > 0 && seen < 64; seen++)
        {
            DependencyObject child = next.Dequeue();
            if (child is FrameworkElement { TemplatedParent: null } && Sources.Place(child) is { } inside)
            {
                return (inside with { Line = 0, Column = 0 }, null);
            }
            foreach (DependencyObject below in inspector.Children(child))
            {
                next.Enqueue(below);
            }
        }
        return (null, InspectorSays.CodeOrWithoutLines);
    }

    /// <summary>What WPF's states say of an element as Avalonia's pseudo-classes would: :pointerover, :pressed, :focus, :disabled, ...</summary>
    private static List<string> States(DependencyObject element)
    {
        List<string> states = [];
        if (element is UIElement ui)
        {
            Add(ui.IsMouseOver, ":pointerover");
            Add(ui.IsKeyboardFocused, ":focus");
            Add(ui.IsKeyboardFocusWithin && !ui.IsKeyboardFocused, ":focus-within");
            Add(!ui.IsEnabled, ":disabled");
        }
        Add(element is System.Windows.Controls.Primitives.ButtonBase { IsPressed: true }, ":pressed");
        Add(element is System.Windows.Controls.Primitives.ToggleButton { IsChecked: true }, ":checked");
        Add(element is ListBoxItem { IsSelected: true } or TabItem { IsSelected: true } or TreeViewItem { IsSelected: true }, ":selected");
        return states;

        void Add(bool on, string state)
        {
            if (on)
            {
                states.Add(state);
            }
        }
    }

    /// <summary>Where WPF recorded an object was made in XAML, or null.</summary>
    public static SourcePlace? Place(object made) => Sources.Place(made);

    /// <summary>An element as a sentence names it: its type, then #name.</summary>
    public static string Describe(DependencyObject element) => Words.Describe(element.GetType(), (element as FrameworkElement)?.Name);

    private static LayoutInfo Layout(DependencyObject element)
    {
        Visual? visual = element as Visual;
        Size size = visual is null ? default : Shown.SizeOf(visual);
        Vector offset = visual is null ? default : VisualTreeHelper.GetOffset(visual);
        Box? inWindow = Inspector.TopOf(element) is { } top && Shown.RectIn(element, top) is { } at ? new Box(at.X, at.Y, at.Width, at.Height) : null;
        FrameworkElement? framed = element as FrameworkElement;
        Size desired = (element as UIElement)?.DesiredSize ?? default;
        return new LayoutInfo(
            new Box(offset.X, offset.Y, size.Width, size.Height),
            inWindow,
            desired.Width,
            desired.Height,
            Edges(framed?.Margin ?? default),
            element switch
            {
                Border border => Edges(border.BorderThickness),
                Control control => Edges(control.BorderThickness),
                _ => null,
            },
            element switch
            {
                Border border => Edges(border.Padding),
                Control control => Edges(control.Padding),
                TextBlock text => Edges(text.Padding),
                _ => null,
            },
            framed?.HorizontalAlignment.ToString() ?? nameof(HorizontalAlignment.Stretch),
            framed?.VerticalAlignment.ToString() ?? nameof(VerticalAlignment.Stretch));
    }

    private static Edges Edges(Thickness t) => new(t.Left, t.Top, t.Right, t.Bottom);

    /// <summary>Each property of an element a preview drew, as <see cref="Of"/> reads a running app's, but with none of the app's
    /// code run for its words: a value of a type of the app's own says its type, and a trigger's conditions, compared by the
    /// values' own code, go unread. One that can't be read is left out, and those not come to <paramref name="within"/> a time.</summary>
    internal static List<PropertyValue> Previewed(DependencyObject element, TimeSpan within)
    {
        List<PropertyValue> rows = [];
        Styling styling = new(element);
        long began = Stopwatch.GetTimestamp();
        foreach ((DependencyProperty property, bool attached) in Wpf.Properties.Of(element))
        {
            if (Stopwatch.GetElapsedTime(began) > within)
            {
                break;
            }
            try
            {
                rows.Add(Read(element, property, attached, styling, preview: true));
            }
            catch (Exception error)
            {
                InspectorTrace.Step($"{property.OwnerType}.{property.Name} could not be read: {error}");
            }
        }
        return rows;
    }

    private static IReadOnlyList<PropertyValue> Properties(DependencyObject element, Styling styling)
    {
        List<PropertyValue> rows = [];
        foreach ((DependencyProperty property, bool attached) in Wpf.Properties.Of(element))
        {
            rows.Add(Row(element, property, attached, styling));
        }
        rows.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return rows;
    }

    /// <summary>A property's row, or, where it can't be read (some read their element's state), why in its value's place.</summary>
    private static PropertyValue Row(DependencyObject element, DependencyProperty property, bool attached, Styling styling)
    {
        try
        {
            return Read(element, property, attached, styling, preview: false);
        }
        catch (Exception error)
        {
            string name = Wpf.Properties.NameOf(property, attached);
            string owner = Words.TypeName(property.OwnerType);
            InspectorTrace.Step($"{owner}.{name} could not be read: {error}");
            return new PropertyValue(name, owner, attached, Words.TypeName(property.PropertyType), $"({error.GetType().Name}: {error.Message})", InspectorSays.Source(ValueSources.Default), null, null);
        }
    }

    /// <summary>A property's value, and its source in the window's words with what WPF said ("Style trigger", "ParentTemplate")
    /// and the XAML that set it, when WPF recorded where; for a <paramref name="preview"/> as <see cref="Previewed"/> says.</summary>
    private static PropertyValue Read(DependencyObject element, DependencyProperty property, bool attached, Styling styling, bool preview)
    {
        string name = Wpf.Properties.NameOf(property, attached);
        string owner = Words.TypeName(property.OwnerType);
        string type = Words.TypeName(property.PropertyType);
        object? held = element.GetValue(property);
        string value = preview && !Speaks(held) ? Words.TypeName(held!.GetType()) : Format(held);
        ValueSource source = DependencyPropertyHelper.GetValueSource(element, property);
        if (source.IsAnimated)
        {
            return new PropertyValue(name, owner, attached, type, value, InspectorSays.Source(ValueSources.Animation), null, null);
        }
        if (source.IsCurrent)
        {
            return new PropertyValue(name, owner, attached, type, value, InspectorSays.Source(ValueSources.Current), InspectorSays.SetItself, null);
        }
        InspectorSaid? coerced = source.IsCoerced ? InspectorSays.Coerced : null;
        InspectorSaid? bound = source.IsExpression && Bound(element, property) is { } binding ? InspectorSays.AsWritten(binding) : null;
        switch (source.BaseValueSource)
        {
            case BaseValueSource.Local:
                return new PropertyValue(name, owner, attached, type, value, InspectorSays.Source(ValueSources.Local), Join(bound, coerced), null);
            case BaseValueSource.Inherited:
                (InspectorSaid? from, SourcePlace? at) = InheritedFrom(element, property);
                return new PropertyValue(name, owner, attached, type, value, InspectorSays.Source(ValueSources.Inherited), from, at);
            case BaseValueSource.Style or BaseValueSource.StyleTrigger or BaseValueSource.ImplicitStyleReference
                or BaseValueSource.DefaultStyle or BaseValueSource.DefaultStyleTrigger
                or BaseValueSource.TemplateTrigger or BaseValueSource.ParentTemplate or BaseValueSource.ParentTemplateTrigger:
                bool triggered = source.BaseValueSource is BaseValueSource.StyleTrigger or BaseValueSource.DefaultStyleTrigger or BaseValueSource.TemplateTrigger or BaseValueSource.ParentTemplateTrigger;
                Styling.Won? won = preview && triggered ? null : styling.Winner(property, source.BaseValueSource);
                return new PropertyValue(name, owner, attached, type, value, InspectorSays.Source(SourceOf(source.BaseValueSource)),
                    Join(won?.Detail ?? Said(element, source.BaseValueSource), bound, coerced), won?.Place);
            case BaseValueSource.Default:
                return new PropertyValue(name, owner, attached, type, value, InspectorSays.Source(ValueSources.Default), coerced, null);
            default:
                return new PropertyValue(name, owner, attached, type, value, InspectorSays.Source(ValueSources.Default), InspectorSays.AsWritten(source.BaseValueSource.ToString()), null);
        }
    }

    /// <summary>Whether a value says what it is with no code of the app's run: the framework's own (<see cref="FrameworkTypes"/>),
    /// but an element or a template, whose words are what it holds.</summary>
    private static bool Speaks(object? value) => value is null || (value is not DependencyObject || value is Freezable) && FrameworkTypes.Speaks(value.GetType());

    /// <summary>The source (<see cref="ValueSources"/>) WPF says a value has, as the inspector's shared words name it
    /// (<see cref="InspectorSays.Giver"/>): an animation's or SetCurrentValue's over whatever gave its base value.</summary>
    public static string SourceOf(ValueSource source) => source switch
    {
        { IsAnimated: true } => ValueSources.Animation,
        { IsCurrent: true } => ValueSources.Current,
        _ => SourceOf(source.BaseValueSource),
    };

    /// <summary>The source (<see cref="ValueSources"/>) a WPF base value source gives a value.</summary>
    public static string SourceOf(BaseValueSource source) => source switch
    {
        BaseValueSource.Local => ValueSources.Local,
        BaseValueSource.Style or BaseValueSource.StyleTrigger or BaseValueSource.ImplicitStyleReference => ValueSources.Style,
        BaseValueSource.DefaultStyle or BaseValueSource.DefaultStyleTrigger => ValueSources.Theme,
        BaseValueSource.TemplateTrigger or BaseValueSource.ParentTemplate or BaseValueSource.ParentTemplateTrigger => ValueSources.Template,
        BaseValueSource.Inherited => ValueSources.Inherited,
        _ => ValueSources.Default,
    };

    /// <summary>A source WPF names with no setter to point at, in the window's words.</summary>
    public static InspectorSaid Said(DependencyObject element, BaseValueSource source)
    {
        string? parent = element is FrameworkElement { TemplatedParent: { } templated } ? Describe(templated) : null;
        return source switch
        {
            BaseValueSource.Style => InspectorSays.ItsStyle,
            BaseValueSource.StyleTrigger => InspectorSays.TriggerOfItsStyle,
            BaseValueSource.ImplicitStyleReference => InspectorSays.ImplicitStyleFor(Words.TypeName(element.GetType())),
            BaseValueSource.DefaultStyle => InspectorSays.DefaultStyleOf(Words.TypeName(element.GetType())),
            BaseValueSource.DefaultStyleTrigger => InspectorSays.TriggerOfDefaultStyleOf(Words.TypeName(element.GetType())),
            BaseValueSource.TemplateTrigger => InspectorSays.TriggerOfItsTemplate,
            BaseValueSource.ParentTemplate => parent is null ? InspectorSays.ItsParentsTemplate : InspectorSays.TemplateOf(parent),
            BaseValueSource.ParentTemplateTrigger => parent is null ? InspectorSays.TriggerOfItsParentsTemplate : InspectorSays.TriggerOfTemplateOf(parent),
            _ => InspectorSays.AsWritten(source.ToString()),
        };
    }

    private static InspectorSaid? Join(params InspectorSaid?[] parts) => parts.OfType<InspectorSaid>().ToList() is { Count: > 0 } said ? said.Aggregate(InspectorSays.Beside) : null;

    /// <summary>The binding that gives a property its value, as its XAML would write it, if one does.</summary>
    public static string? Bound(DependencyObject element, DependencyProperty property)
    {
        BindingExpressionBase? expression = BindingOperations.GetBindingExpressionBase(element, property);
        return expression?.ParentBindingBase switch
        {
            Binding binding => Written(binding),
            MultiBinding multi => $"{{MultiBinding {string.Join(", ", multi.Bindings.OfType<Binding>().Select(Written))}}}",
            PriorityBinding => "{PriorityBinding}",
            _ => null,
        };
    }

    /// <summary>A binding as its XAML writes it: {Binding Path, ElementName=..., RelativeSource=..., Mode=...}.</summary>
    public static string Written(Binding binding)
    {
        List<string> parts = [];
        if (binding.Path?.Path is { Length: > 0 } path)
        {
            parts.Add(path);
        }
        if (binding.XPath is { Length: > 0 } xpath)
        {
            parts.Add($"XPath={xpath}");
        }
        if (binding.ElementName is { Length: > 0 } named)
        {
            parts.Add($"ElementName={named}");
        }
        if (binding.RelativeSource is { } relative)
        {
            parts.Add(relative.Mode switch
            {
                RelativeSourceMode.TemplatedParent => "RelativeSource={RelativeSource TemplatedParent}",
                RelativeSourceMode.Self => "RelativeSource={RelativeSource Self}",
                RelativeSourceMode.FindAncestor => $"RelativeSource={{RelativeSource AncestorType={Words.TypeName(relative.AncestorType ?? typeof(object))}}}",
                _ => $"RelativeSource={{RelativeSource {relative.Mode}}}",
            });
        }
        if (binding.Source is { } source)
        {
            parts.Add($"Source={Words.TypeName(source.GetType())}");
        }
        if (binding.Mode is not BindingMode.Default)
        {
            parts.Add($"Mode={binding.Mode}");
        }
        return parts.Count == 0 ? "{Binding}" : $"{{Binding {string.Join(", ", parts)}}}";
    }

    /// <summary>The ancestor an inherited value comes from (the nearest that has it other than by inheritance), and its XAML.</summary>
    private static (InspectorSaid?, SourcePlace?) InheritedFrom(DependencyObject element, DependencyProperty property)
    {
        for (DependencyObject? at = InheritanceParent(element); at is not null; at = InheritanceParent(at))
        {
            BaseValueSource there;
            try
            {
                there = DependencyPropertyHelper.GetValueSource(at, property).BaseValueSource;
            }
            catch (ArgumentException)
            {
                continue;
            }
            if (there is not (BaseValueSource.Inherited or BaseValueSource.Default or BaseValueSource.Unknown))
            {
                return (InspectorSays.InheritedFrom(Describe(at), SourceOf(there)), Sources.Place(at));
            }
        }
        return (null, null);
    }

    /// <summary>Where WPF inherits from: the logical parent, else the visual one.</summary>
    private static DependencyObject? InheritanceParent(DependencyObject element) =>
        LogicalTreeHelper.GetParent(element) ?? (element is Visual ? VisualTreeHelper.GetParent(element) : null);

    /// <summary>A value as the window shows it: text quoted, a brush by its colour, a binding as XAML writes it.</summary>
    public static string Format(object? value) => Words.Value(value, Framed);

    /// <summary>WPF's own words for a value, or null for those it has none of.</summary>
    private static string? Framed(object value) => value switch
    {
        SolidColorBrush brush => brush.Opacity < 1 ? $"{brush.Color} ({brush.Opacity.ToString("0.##", CultureInfo.InvariantCulture)})" : brush.Color.ToString(CultureInfo.InvariantCulture),
        Thickness t => Words.Thickness(t.Left, t.Top, t.Right, t.Bottom),
        _ when value == DependencyProperty.UnsetValue => Words.Unset,
        BindingExpressionBase { ParentBindingBase: Binding binding } => Written(binding),
        Binding binding => Written(binding),
        DynamicResourceExtension dynamic => $"{{DynamicResource {dynamic.ResourceKey}}}",
        StaticResourceExtension resource => $"{{StaticResource {resource.ResourceKey}}}",
        // A setter's {DynamicResource} is WPF's own expression by the time the style is sealed.
        _ when value.GetType().Name == "ResourceReferenceExpression"
            && value.GetType().GetProperty("ResourceKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(value) is { } key
            => $"{{DynamicResource {key}}}",
        _ => null,
    };
}
