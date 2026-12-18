using Microsoft.CodeAnalysis.CSharp;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;

namespace Passenger.UnitTests.Xaml;

/// <summary>A value written as text for a number, thickness, corner radius, grid length, point or vector, read as each
/// framework reads it: Avalonia's rows as its 12.2.2 compiler took or refused each (AVLN1000, AVLN2005), WPF's as its
/// type converters read them, a length's units and Auto included.</summary>
public sealed class XamlValuesTests
{
    [Fact]
    public void A_value_is_refused_where_its_framework_cant_read_it_and_read_where_it_can() => Cases.All(
        ("avalonia's compiler takes each", () => Cases.Each<(string Type, string Value)>(
        [
            ("System.Double", "12"), ("System.Double", "NaN"), ("System.Double", "nan"), ("System.Double", "Infinity"), ("System.Double", "-Infinity"),
            ("System.Double", "1e3"), ("System.Double", "1e400"), ("System.Double", "1,000"), ("System.Double", "1,5"), ("System.Double", " 12 "),
            ("System.Double", ".5"), ("System.Double", "+5"), ("System.Double", "12."), ("System.Double", "-5"),
            ("System.Int32", "1"), ("System.Int32", "-1"), ("System.Int32", " 1 "), ("System.Int32", "+1"),
            ("Avalonia.Thickness", "1"), ("Avalonia.Thickness", "1,2,3,4"), ("Avalonia.Thickness", "1 2"), ("Avalonia.Thickness", "1, 2"),
            ("Avalonia.Thickness", "1 ,2"), ("Avalonia.Thickness", " 1,2 "), ("Avalonia.Thickness", "1  2"), ("Avalonia.Thickness", "1,2 3,4"),
            ("Avalonia.Thickness", "-1,-2"), ("Avalonia.Thickness", "1e2"), ("Avalonia.Thickness", "NaN"), ("Avalonia.Thickness", "1,2,3,4 "),
            ("Avalonia.CornerRadius", "4"), ("Avalonia.CornerRadius", "1,2"), ("Avalonia.CornerRadius", "1,2,3,4"), ("Avalonia.CornerRadius", "1 2 3 4"),
            ("Avalonia.CornerRadius", " 4 "),
            ("Avalonia.Point", "1,2"), ("Avalonia.Point", "1 2"), ("Avalonia.Point", " 1,2 "), ("Avalonia.Vector", "1,2"),
            ("Avalonia.RelativePoint", "0.5,0.5"), ("Avalonia.RelativePoint", "50%,50%"), ("Avalonia.RelativePoint", "0.5 0.5"),
            ("Avalonia.RelativePoint", " 0.5,0.5 "),
            ("Avalonia.Controls.GridLength", "1,000"), ("Avalonia.Controls.GridLength", "Auto"), ("Avalonia.Controls.GridLength", "auto"),
            ("Avalonia.Controls.GridLength", "2*"), ("Avalonia.Controls.GridLength", "*"), ("Avalonia.Controls.GridLength", "2 *"),
            ("Avalonia.Controls.GridLength", " 2*"), ("Avalonia.Controls.GridLength", "0"), ("Avalonia.Controls.GridLength", "1,5*"),
            ("Avalonia.Controls.RowDefinitions", "Auto,*,2*,100"), ("Avalonia.Controls.RowDefinitions", "Auto * 2*"), ("Avalonia.Controls.RowDefinitions", "1.5*,*"),
            ("Avalonia.Controls.RowDefinitions", "Auto,,*"), ("Avalonia.Controls.RowDefinitions", ""), ("Avalonia.Controls.RowDefinitions", " Auto , * "),
            ("Avalonia.Controls.RowDefinitions", "AUTO"), ("Avalonia.Controls.RowDefinitions", "1e2"), ("Avalonia.Controls.RowDefinitions", "1,000"),
            ("Avalonia.Controls.RowDefinitions", ".5*"), ("Avalonia.Controls.ColumnDefinitions", "*,Auto"),
        ], row => Assert.Null(XamlValues.Refused(AvaloniaDialect.Instance, row.Type, row.Value)), row => $"{row.Type} '{row.Value}'")),
        ("avalonia's compiler refuses each", () => Cases.Each<(string Type, string Value)>(
        [
            ("System.Double", "abc"), ("System.Double", "Auto"), ("System.Double", "12px"), ("System.Double", "12pt"), ("System.Double", "0x10"),
            ("System.Double", "1_000"), ("System.Double", "∞"), ("System.Double", "(12)"), ("System.Double", "1 2"), ("System.Double", "$12"),
            ("System.Double", "1.000,5"), ("System.Double", ",5"), ("System.Double", "1e"), ("System.Double", "-"), ("System.Double", "12d"),
            ("System.Double", "12f"), ("System.Double", "50%"),
            ("System.Int32", "x"), ("System.Int32", "1.0"), ("System.Int32", "0x1"), ("System.Int32", "2147483648"), ("System.Int32", "99999999999"),
            ("Avalonia.Thickness", "1,2,3"), ("Avalonia.Thickness", "1,,2"), ("Avalonia.Thickness", "1,2,3,4,5"), ("Avalonia.Thickness", "a"),
            ("Avalonia.Thickness", "Auto"), ("Avalonia.Thickness", "1;2"), ("Avalonia.Thickness", "1,2,3,4,"), ("Avalonia.Thickness", ",1"),
            ("Avalonia.CornerRadius", "1,2,3"), ("Avalonia.CornerRadius", "1,2,3,4,5"), ("Avalonia.CornerRadius", "a"), ("Avalonia.CornerRadius", "1,,2"),
            ("Avalonia.Point", "1"), ("Avalonia.Point", "x,y"), ("Avalonia.Point", "1,2,3"), ("Avalonia.Vector", "1"), ("Avalonia.Vector", "x"),
            ("Avalonia.RelativePoint", "x"), ("Avalonia.RelativePoint", "0.5"), ("Avalonia.RelativePoint", "50%,0.5"), ("Avalonia.RelativePoint", "0.5,0.5,1"),
            ("Avalonia.RelativePoint", "50 %,50%"), ("Avalonia.RelativePoint", "1e1%,2"), ("Avalonia.RelativePoint", ",0.5"),
            ("Avalonia.Controls.GridLength", "x"), ("Avalonia.Controls.GridLength", "1e400"), ("Avalonia.Controls.GridLength", " * "),
            ("Avalonia.Controls.GridLength", "Infinity"), ("Avalonia.Controls.GridLength", " Auto"), ("Avalonia.Controls.GridLength", "Auto "),
            ("Avalonia.Controls.GridLength", "-1"), ("Avalonia.Controls.GridLength", "NaN"), ("Avalonia.Controls.GridLength", "2**"),
            ("Avalonia.Controls.RowDefinitions", "Auto,*,x"), ("Avalonia.Controls.RowDefinitions", "auto,STAR"), ("Avalonia.Controls.RowDefinitions", "-1*"),
            ("Avalonia.Controls.RowDefinitions", "-5"), ("Avalonia.Controls.RowDefinitions", "*2"), ("Avalonia.Controls.RowDefinitions", "Auto;*"),
            ("Avalonia.Controls.RowDefinitions", "NaN"), ("Avalonia.Controls.ColumnDefinitions", "*,Autox"), ("Avalonia.Controls.ColumnDefinitions", "100px"),
        ], row => Assert.NotNull(XamlValues.Refused(AvaloniaDialect.Instance, row.Type, row.Value)), row => $"{row.Type} '{row.Value}'")),
        ("wpf's converters read each", () => Cases.Each<(string Type, string Value)>(
        [
            ("System.Double", "12"), ("System.Double", "Auto"), ("System.Double", "auto"), ("System.Double", "12px"), ("System.Double", "1in"),
            ("System.Double", "2.5cm"), ("System.Double", "12pt"), ("System.Double", " 12 "), ("System.Double", "NaN"), ("System.Double", "Infinity"),
            ("System.Int32", "1"), ("System.Int32", " 1 "), ("System.Int32", "0x10"), ("System.Int32", "#10"), ("System.Int32", "&h10"), ("System.Int32", "#0x10"),
            ("System.Windows.Thickness", "1"), ("System.Windows.Thickness", "1,2"), ("System.Windows.Thickness", "1,2,3,4"), ("System.Windows.Thickness", "1 2 3 4"),
            ("System.Windows.Thickness", "1px,2in"), ("System.Windows.Thickness", " 12 px"),
            ("System.Windows.CornerRadius", "4"), ("System.Windows.CornerRadius", "1,2,3,4"),
            ("System.Windows.Point", "1,2"), ("System.Windows.Vector", "1 2"),
            ("System.Windows.GridLength", "Auto"), ("System.Windows.GridLength", "*"), ("System.Windows.GridLength", "2*"), ("System.Windows.GridLength", "100"),
            ("System.Windows.GridLength", "100px"), ("System.Windows.GridLength", " 2* "), ("System.Windows.GridLength", "-1"), ("System.Windows.GridLength", "-1*"),
        ], row => Assert.Null(XamlValues.Refused(WpfDialect.Instance, row.Type, row.Value)), row => $"{row.Type} '{row.Value}'")),
        ("wpf's converters refuse each", () => Cases.Each<(string Type, string Value)>(
        [
            ("System.Double", "abc"), ("System.Double", "big"), ("System.Double", "12em"), ("System.Int32", "x"), ("System.Int32", "1.0"),
            ("System.Windows.Thickness", "1,2,3"), ("System.Windows.Thickness", "1,,2"), ("System.Windows.Thickness", "a"),
            ("System.Windows.CornerRadius", "1,2"), ("System.Windows.CornerRadius", "1,2,3"), ("System.Windows.Point", "1"), ("System.Windows.Vector", "x,y"),
            ("System.Windows.GridLength", "x"), ("System.Windows.GridLength", "*2"),
        ], row => Assert.NotNull(XamlValues.Refused(WpfDialect.Instance, row.Type, row.Value)), row => $"{row.Type} '{row.Value}'")),
        ("a list of grid lengths gives back the entry refused, any other value the whole of it", () => Cases.Each<(string Type, string Value, string Refused)>(
        [
            ("Avalonia.Controls.RowDefinitions", "Auto,Auto,*,Atuo,Auto", "Atuo"), ("Avalonia.Controls.ColumnDefinitions", "* Autox 2*", "Autox"),
            ("Avalonia.Thickness", "1,2,3", "1,2,3"),
        ], row => Assert.Equal(row.Refused, XamlValues.Refused(AvaloniaDialect.Instance, row.Type, row.Value)?.Text), row => $"{row.Type} '{row.Value}'")),
        ("another dialect's or another type's value is not read", () => Cases.Each<(XamlDialect Dialect, string Type, string Value)>(
        [
            (MauiDialect.Instance, "System.Double", "abc"),
            (AvaloniaDialect.Instance, "System.String", "abc"),
            (AvaloniaDialect.Instance, "Avalonia.Media.Geometry", "x"),
            (WpfDialect.Instance, "Avalonia.Thickness", "1,2,3"),
        ], row => Assert.Null(XamlValues.Refused(row.Dialect, row.Type, row.Value)), row => $"{row.Dialect.GetType().Name} {row.Type} '{row.Value}'")),
        ("an attached property's value is left to the converter its getter names", () =>
        {
            ClrType gaps = Assert.Single(SourceTypes.Read(XamlFiles.PathOf("Gaps.cs"), """
                namespace App;

                public static class Gaps
                {
                    [System.ComponentModel.TypeConverter(typeof(SpaceConverter))]
                    public static double GetSpace(object element) => 0;

                    public static void SetSpace(object element, double value)
                    {
                    }
                }
                """, "App", CSharpParseOptions.Default).Types);
            ClrMember setter = Assert.Single(gaps.Members, m => m.Name == "SetSpace");
            XamlProperty space = new("Space", gaps, setter.Parameters[1], XamlPropertyKind.Attached, Setter: setter);
            Assert.Null(XamlValues.Refused(WpfDialect.Instance, "System.Double", "Large", XamlValues.ConverterOf(space)));
        }));
}
