using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The hairline edge a designer draws round its picture (the XAML preview's, a form's), centred in its view, so a
/// design of the editor's own colour still shows where it ends.</summary>
public sealed class DesignEdge : Border
{
    public DesignEdge(Control picture)
    {
        Child = picture;
        BorderThickness = Hairlines.Round;
        Margin = new Thickness(Gaps.Group);
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        this.Bind(BorderBrushProperty, this.GetResourceObservable(TokenKeys.Divider));
    }

    /// <summary>Styled as the Border it is.</summary>
    protected override Type StyleKeyOverride => typeof(Border);
}
