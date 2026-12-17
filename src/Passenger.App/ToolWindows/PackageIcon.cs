using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>The chosen package's icon in the NuGet window's details. It is larger than a row icon. It draws the package
/// picture once <see cref="PackageIcons"/> has it. Otherwise it draws the icon every package row has. <see cref="RowIcon"/> draws both.</summary>
public sealed class PackageIcon : Control
{
    public static readonly StyledProperty<IImage?> PictureProperty = AvaloniaProperty.Register<PackageIcon, IImage?>(nameof(Picture));

    /// <summary>The size beside the package name. It equals the name line and the version box stacked.</summary>
    public const double Size = 32;

    static PackageIcon()
    {
        WidthProperty.OverrideDefaultValue<PackageIcon>(Size);
        HeightProperty.OverrideDefaultValue<PackageIcon>(Size);
        AffectsRender<PackageIcon>(PictureProperty);
    }

    public PackageIcon()
    {
        Tokens.Follow(this, InvalidateVisual);
    }

    /// <summary>The package's own icon. When this is null, the control draws the icon every package row has.</summary>
    public IImage? Picture
    {
        get => GetValue(PictureProperty);
        set => SetValue(PictureProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        double scale = LayoutHelper.GetLayoutScale(this);
        if (Picture is { } picture)
        {
            RowIcon.DrawPicture(context, picture, Bounds.Size, scale);
        }
        else if (this.TryFindResource(IconKeys.Package, ActualThemeVariant, out object? found) && found is Geometry package)
        {
            RowIcon.Draw(context, package, Tokens.Find(this, TokenKeys.Icon), IconLook.Of(this, ActualThemeVariant), Bounds.Size, Bounds.Size, turned: false, scale);
        }
    }
}
