using System.Globalization;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;

namespace Passenger.UnitTests.Xaml;

/// <summary>A value written as text for a number, thickness, corner radius, grid length, point, vector, size, rectangle,
/// matrix, time span or WPF's duration, read as each framework reads it: Avalonia's rows as its 12.2.2 and 11.3.23
/// compilers took or refused each (AVLN1000, AVLN2005; a rectangle as its Parse reads it as the view loads), WPF's as its
/// type converters read them, a length's units and Auto included; a refusal's text and form as its card quotes them.</summary>
public sealed class XamlValuesTests
{
    [Fact]
    public void A_value_is_refused_where_its_framework_cant_read_it_and_read_where_it_can() => Cases.All(
        ("avalonia's compiler takes each", () => Cases.Each<(string Type, string Value)>(
        [
            ("System.Double", "12"), ("System.Double", "NaN"), ("System.Double", "nan"), ("System.Double", "Infinity"), ("System.Double", "-Infinity"),
            ("System.Double", "1e3"), ("System.Double", "1e400"), ("System.Double", "1,000"), ("System.Double", "1,5"), ("System.Double", " 12 "),
            ("System.Double", ".5"), ("System.Double", "+5"), ("System.Double", "12."), ("System.Double", "-5"), ("System.Double", "{}12"),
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
            ("Avalonia.Size", "1,2"), ("Avalonia.Size", " 1 2 "), ("Avalonia.Size", "-1,2"), ("Avalonia.Size", "NaN,1e400"),
            ("Avalonia.Rect", "0,0,-1,10"), ("Avalonia.Matrix", "1,0,0,1,0,0"), ("Avalonia.Matrix", "1 0 0 1 0 0 0 0 1"), ("Avalonia.Matrix", "1,0,0,1,0,0,x"),
            ("Avalonia.Matrix", "1,0,0,1,0,0,0,0"), ("System.TimeSpan", "0:0:1"), ("System.TimeSpan", " 0:0:0.5 "), ("System.TimeSpan", "1:2:3:4"),
            ("System.TimeSpan", "1"), ("System.TimeSpan", "1.5"), ("System.TimeSpan", "1,000"), ("System.TimeSpan", "-.5"), ("System.TimeSpan", "10675200"),
            ("System.TimeSpan", "922337203685.4775807"), ("System.TimeSpan", "-0:0:1"),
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
            ("Avalonia.Size", "1"), ("Avalonia.Size", "1,2,3"), ("Avalonia.Size", "Empty"), ("Avalonia.Size", "1,2,"), ("Avalonia.Size", "1,000 2"),
            ("Avalonia.Rect", "1,2,3"), ("Avalonia.Rect", "Empty"), ("Avalonia.Matrix", "1,0,0,1,0"), ("Avalonia.Matrix", "Identity"),
            ("Avalonia.Matrix", "1,0,0,1,0,0,x,0"), ("Avalonia.Matrix", "1,0,0,1,0,0,0,0,1,0"), ("Avalonia.Matrix", "1,0,0,1,0,0,"),
            ("System.TimeSpan", "0:60:00"), ("System.TimeSpan", "abc"), ("System.TimeSpan", "1s"), ("System.TimeSpan", "NaN"), ("System.TimeSpan", "Infinity"),
            ("System.TimeSpan", "1e20"), ("System.TimeSpan", "00:00:01.12345678"), ("System.TimeSpan", "+0:0:1"), ("System.TimeSpan", "1,5:00"),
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
            ("System.Windows.Size", "1,2"), ("System.Windows.Size", "Empty"), ("System.Windows.Size", " Empty "), ("System.Windows.Size", "NaN,-0"),
            ("System.Windows.Rect", "-1,-2,3,4"), ("System.Windows.Rect", "Empty"), ("System.Windows.Media.Matrix", "Identity"), ("System.Windows.Media.Matrix", "1,0,0,1,0,0"),
            ("System.TimeSpan", "0:0:1"), ("System.TimeSpan", "-1"), ("System.TimeSpan", "1:2:3:4"), ("System.Windows.Duration", "0:0:1"),
            ("System.Windows.Duration", " Forever "), ("System.Windows.Duration", "Automatic"), ("System.Windows.Duration", "-0:0:0"),
        ], row => Assert.Null(XamlValues.Refused(WpfDialect.Instance, row.Type, row.Value)), row => $"{row.Type} '{row.Value}'")),
        ("wpf's converters refuse each", () => Cases.Each<(string Type, string Value)>(
        [
            ("System.Double", "abc"), ("System.Double", "big"), ("System.Double", "12em"), ("System.Int32", "x"), ("System.Int32", "1.0"),
            ("System.Windows.Thickness", "1,2,3"), ("System.Windows.Thickness", "1,,2"), ("System.Windows.Thickness", "a"),
            ("System.Windows.CornerRadius", "1,2"), ("System.Windows.CornerRadius", "1,2,3"), ("System.Windows.Point", "1"), ("System.Windows.Vector", "x,y"),
            ("System.Windows.GridLength", "x"), ("System.Windows.GridLength", "*2"),
            ("System.Windows.Size", "-1,2"), ("System.Windows.Size", "empty"), ("System.Windows.Size", "Empty,1"), ("System.Windows.Size", "1"),
            ("System.Windows.Rect", "0,0,-1,1"), ("System.Windows.Rect", "1,2,3"), ("System.Windows.Media.Matrix", "1,0,0,1,0,0,0,0,1"),
            ("System.Windows.Media.Matrix", "identity"), ("System.TimeSpan", "1.5"), ("System.TimeSpan", "0:60:00"), ("System.TimeSpan", "10675200"),
            ("System.Windows.Duration", "-0:0:1"), ("System.Windows.Duration", "forever"), ("System.Windows.Duration", "1.5"),
        ], row => Assert.NotNull(XamlValues.Refused(WpfDialect.Instance, row.Type, row.Value)), row => $"{row.Type} '{row.Value}'")),
        ("a whole number past what its type holds is refused naming the least and most it holds, one no number names none", () => Cases.Each<(XamlDialect Dialect, string Type, string Value, string? Least, string? Most)>(
        [
            (AvaloniaDialect.Instance, "System.Int32", "99999999999", "-2147483648", "2147483647"),
            (AvaloniaDialect.Instance, "System.Byte", "256", "0", "255"),
            (AvaloniaDialect.Instance, "System.UInt32", "-1", "0", "4294967295"),
            (AvaloniaDialect.Instance, "System.UInt64", "18446744073709551616", "0", "18446744073709551615"),
            (AvaloniaDialect.Instance, "System.Int64", "-9223372036854775809", "-9223372036854775808", "9223372036854775807"),
            (WpfDialect.Instance, "System.Int16", " 40000 ", "-32768", "32767"),
            (WpfDialect.Instance, "System.Int32", "0x100000000", "-2147483648", "2147483647"),
            (AvaloniaDialect.Instance, "System.Int32", "1.0", null, null),
            (AvaloniaDialect.Instance, "System.Byte", "x", null, null),
            (WpfDialect.Instance, "System.Int32", "0xZZ", null, null),
        ], row =>
        {
            XamlRefusal refused = Assert.IsType<XamlRefusal>(XamlValues.Refused(row.Dialect, row.Type, row.Value));
            Assert.Equal(XamlTextKind.WholeNumber, refused.Kind);
            Assert.Equal(row.Least, refused.Range?.Least.ToString(CultureInfo.InvariantCulture));
            Assert.Equal(row.Most, refused.Range?.Most.ToString(CultureInfo.InvariantCulture));
        }, row => $"{row.Type} '{row.Value}'")),
        ("x:Phase takes a whole number from 0 in digits alone, one past an Int32 refused naming its range, quoted trimmed but where its space is what is refused", () => Cases.Each<(string Value, string? Refused, string? Most)>(
        [
            ("0", null, null), ("12", null, null), ("one", "one", null), ("-1", "-1", null), ("1.0", "1.0", null), (" x ", "x", null), (" 1", " 1", null),
            ("99999999999", "99999999999", "2147483647"),
        ], row =>
        {
            XamlRefusal? refused = XamlValues.PhaseRefused(row.Value);
            Assert.Equal(row.Refused, refused?.Text);
            Assert.Equal(row.Most is null ? null : "0", refused?.Range?.Least.ToString(CultureInfo.InvariantCulture));
            Assert.Equal(row.Most, refused?.Range?.Most.ToString(CultureInfo.InvariantCulture));
            Assert.True(refused is null or { Kind: XamlTextKind.Phase }, $"x:Phase's '{row.Value}' is refused as {refused?.Kind}, not as a phase");
        }, row => $"'{row.Value}'")),
        ("a corner radius, size, rectangle or matrix is refused as its framework's form, a time span as one and WPF's duration as its own", () => Cases.Each<(XamlDialect Dialect, string Type, string Value, XamlTextKind Kind)>(
        [
            (AvaloniaDialect.Instance, "Avalonia.CornerRadius", "1,2,3", XamlTextKind.CornerRadius),
            (WpfDialect.Instance, "System.Windows.CornerRadius", "1,2", XamlTextKind.CornerRadiusOneOrFour),
            (AvaloniaDialect.Instance, "Avalonia.Size", "1", XamlTextKind.Size), (WpfDialect.Instance, "System.Windows.Size", "1", XamlTextKind.SizeOrEmpty),
            (AvaloniaDialect.Instance, "Avalonia.Rect", "1", XamlTextKind.Rect), (WpfDialect.Instance, "System.Windows.Rect", "1", XamlTextKind.RectOrEmpty),
            (AvaloniaDialect.Instance, "Avalonia.Matrix", "1", XamlTextKind.Matrix), (WpfDialect.Instance, "System.Windows.Media.Matrix", "1", XamlTextKind.MatrixOrIdentity),
            (AvaloniaDialect.Instance, "System.TimeSpan", "x", XamlTextKind.TimeSpan), (WpfDialect.Instance, "System.TimeSpan", "x", XamlTextKind.TimeSpan),
            (WpfDialect.Instance, "System.Windows.Duration", "x", XamlTextKind.Duration),
        ], row => Assert.Equal(row.Kind, XamlValues.Refused(row.Dialect, row.Type, row.Value)?.Kind), row => $"{row.Type} '{row.Value}'")),
        ("a nullable value is read as the type it holds, and a type source names by its full name", () =>
        {
            TypeSystem types = XamlFiles.Read("Box.axaml", "<Box />", AvaloniaDialect.Instance, ("Box.cs", """
                using System;
                using Avalonia;

                namespace Avalonia
                {
                    public struct Size
                    {
                    }
                }

                namespace App
                {
                    public class Box
                    {
                        public Size Area { get; set; }
                    }
                }
                """)).Types;
            ClrType box = Assert.IsType<ClrType>(types.Find("App.Box"));
            Cases.Each<(TypeRef Type, string ReadAs)>(
            [
                (new TypeRef("System.Nullable`1", [TypeRef.Named("System.TimeSpan")]), "System.TimeSpan"),
                (TypeRef.Named("System.TimeSpan"), "System.TimeSpan"),
                (new TypeRef("System.Nullable`1", [TypeRef.Named("System.Int32")], IsArray: true), "System.Nullable`1"),
                (Assert.Single(box.Members, m => m.Name == "Area").Type, "Avalonia.Size"),
            ], row => Assert.Equal(row.ReadAs, XamlValues.ReadAs(types, row.Type)), row => row.Type.Display);
        }),
        ("a refused value is given back trimmed, but where its outer space is what is refused", () => Cases.Each<(XamlDialect Dialect, string Type, string Value, string Refused)>(
        [
            (AvaloniaDialect.Instance, "Avalonia.Thickness", " 12,8,12 ", "12,8,12"),
            (AvaloniaDialect.Instance, "Avalonia.Thickness", "{} 1,2,3 ", "1,2,3"),
            (AvaloniaDialect.Instance, "System.Int32", " 99999999999 ", "99999999999"),
            (AvaloniaDialect.Instance, "Avalonia.Controls.RowDefinitions", " Auto , x ", "x"),
            (WpfDialect.Instance, "System.Windows.Point", " 1 ", "1"),
            (AvaloniaDialect.Instance, "System.Double", " {}12", " {}12"),
            (AvaloniaDialect.Instance, "Avalonia.Controls.GridLength", " Auto", " Auto"),
        ], row => Assert.Equal(row.Refused, XamlValues.Refused(row.Dialect, row.Type, row.Value)?.Text), row => $"{row.Type} '{row.Value}'")),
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
