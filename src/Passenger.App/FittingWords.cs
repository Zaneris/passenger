using Avalonia;
using Avalonia.Controls;

namespace Passenger.App;

/// <summary>Words that end in an ellipsis only where their room is short of them. At a scale other than 1 Avalonia rounds a
/// size up only after cutting it to eight decimals, so words a hair past that, as a run of equal letters' widths may sum
/// (100 characters of the code's font at 12, 720.0000000000005), were given the width cut and laid out short of it, their
/// end an ellipsis; these ask a hundred-millionth more where the cut would take something, and so are given their own.</summary>
public class FittingWords : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override Size MeasureOverride(Size availableSize) => Fitted(base.MeasureOverride(availableSize));

    /// <summary>A size whose width layout rounding never takes below what it was.</summary>
    public static Size Fitted(Size size) =>
        Math.Round(size.Width, 8, MidpointRounding.ToZero) >= size.Width ? size : size.WithWidth(size.Width + 1e-8);
}
