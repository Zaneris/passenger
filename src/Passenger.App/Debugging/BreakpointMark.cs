using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Editor;

namespace Passenger.App.Debugging;

/// <summary>A breakpoint's mark in a row, as large as a row's icon, drawn by what draws it beside the code
/// (<see cref="DebugMarks.DrawBreakpoint"/>), so it reads the same in both.</summary>
public sealed class BreakpointMark : Control, IMarkFrame
{
    /// <summary>The line's height the gutter draws a dot of a row icon's size for.</summary>
    private const double Line = RowIcon.Size + 6;

    private readonly Dictionary<GutterShape, StreamGeometry> shapes = [];
    private DrawingContext? context;

    public BreakpointMark()
    {
        Width = Height = RowIcon.Size + 2;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        Tokens.Follow(this, InvalidateVisual);
    }

    /// <summary>The mark drawn.</summary>
    public LineMark Mark
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                InvalidateVisual();
            }
        }
    }

    double IMarkFrame.LineHeight => Line;

    DrawingContext IMarkFrame.Context => context!;

    IBrush IMarkFrame.Brush(string key) => Tokens.Brush(this, key);

    IPen IMarkFrame.Pen(string key, double thickness, PenLineCap cap, PenLineJoin join) => new Pen(Tokens.Brush(this, key), thickness, lineCap: cap, lineJoin: join);

    TextLine IMarkFrame.Label(string text, string brushKey, double scale, bool bold)
    {
        TextLayout laid = new(text, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), Line * scale * 0.7, Tokens.Brush(this, brushKey));
        return laid.TextLines[0];
    }

    bool IMarkFrame.TryShape(GutterShape key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out StreamGeometry? shape) => shapes.TryGetValue(key, out shape);

    StreamGeometry IMarkFrame.AddShape(GutterShape key) => shapes[key] = new StreamGeometry();

    void IMarkFrame.DrawShape(StreamGeometry shape, IBrush? brush, IPen? pen, double x, double y)
    {
        using (context!.PushTransform(Matrix.CreateTranslation(x, y)))
        {
            context.DrawGeometry(brush, pen, shape);
        }
    }

    public override void Render(DrawingContext drawing)
    {
        context = drawing;
        DebugMarks.DrawBreakpoint(this, Mark, Bounds.Width / 2, Bounds.Height / 2);
        context = null;
    }
}
