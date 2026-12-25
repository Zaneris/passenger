using System.ComponentModel;
using Avalonia;
using Avalonia.Media;
using Passenger.App.Testing;
using Passenger.App.Workspace;
using Passenger.Editor;

namespace Passenger.App.Editors;

/// <summary>A line's coverage mark's shape beside its colour, none a bar, which is Git's (<see cref="Vcs.ChangeShapes"/>): a dot
/// where it ran with every branch taken (or every test running it passed), a dot half filled where some of its branches were
/// never taken, a ring where it never ran (or no test runs it), a cross where a test running it failed, and a dash where its
/// tests are yet to run again.</summary>
public enum CoverageShape
{
    Dot,
    Half,
    Ring,
    Cross,
    Dash,
}

/// <summary>The gutter's column of the coverage measured, nearest the text: a mark beside each line a run with coverage
/// measured, in the colour of a test that passed where it ran whole, a warning's where it ran with branches never taken,
/// a failure's where it never ran, each a shape of its own too (<see cref="ShapeOf"/>). Where continuous testing maps the
/// file, its marks show in their place: how the tests running each line last ended (<see cref="ShapeOf(ReachState)"/>), a
/// press on one asking which they are (<see cref="Asked"/>). It takes no room in a file with none, and draws from the file's
/// marks for the lines on screen alone.</summary>
public sealed class CoverageColumn : IGutterColumn
{
    /// <summary>Its strip, between the change bars and the pinned errors: the mark with a gap each side, apart from a bar.</summary>
    public const double StripWidth = 11;

    /// <summary>How wide and tall a mark is.</summary>
    private const double Across = 6;

    private readonly FollowedDocument file;

    public CoverageColumn() => file = FollowedDocument.OfProperties(OnFileChanged);

    public event EventHandler? Changed;

    /// <summary>A press on a line's mark of the tests running it: the line (from zero) and the mark; true where it was taken.</summary>
    public Func<int, ReachedLine, bool>? Asked { get; set; }

    /// <summary>The marks of the file shown, none before a run with coverage or once it is cleared.</summary>
    public CoveredLines? Lines => file.Document?.Coverage;

    /// <summary>The marks of the tests running the file shown's lines, none while continuous testing maps nothing of it.</summary>
    public ReachedLines? Reached => file.Document?.Reach;

    public static CoverageShape ShapeOf(ReachState state) => state switch
    {
        ReachState.Passed => CoverageShape.Dot,
        ReachState.Failed => CoverageShape.Cross,
        ReachState.Waiting => CoverageShape.Dash,
        _ => CoverageShape.Ring,
    };

    public static string BrushOf(ReachState state) => state switch
    {
        ReachState.Passed => TokenKeys.Test_Passed,
        ReachState.Waiting => TokenKeys.Editor_Warning,
        _ => TokenKeys.Test_Failed,
    };

    public static CoverageShape ShapeOf(CoverageState state) => state switch
    {
        CoverageState.Covered => CoverageShape.Dot,
        CoverageState.Partial => CoverageShape.Half,
        _ => CoverageShape.Ring,
    };

    /// <summary>The colour a state is drawn in.</summary>
    public static string BrushOf(CoverageState state) => state switch
    {
        CoverageState.Covered => TokenKeys.Test_Passed,
        CoverageState.Partial => TokenKeys.Editor_Warning,
        _ => TokenKeys.Test_Failed,
    };

    public void Show(OpenDocument? document)
    {
        if (file.Show(document))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnFileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(OpenDocument.Coverage) or nameof(OpenDocument.Reach))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public double Width(GutterFont font) => Lines is { Count: > 0 } || Reached is { Count: > 0 } ? StripWidth : 0;

    public void Draw(GutterFrame frame)
    {
        if (Reached is { Count: > 0 } reached)
        {
            for (int at = reached.From(frame.First); at < reached.Count; at++)
            {
                int line = reached.LineOf(at);
                if (line > frame.Last)
                {
                    break;
                }
                if (reached.Stands(at) && !frame.IsHidden(line))
                {
                    DrawMark(frame, ShapeOf(reached[at].State), BrushOf(reached[at].State), frame.Left, line);
                }
            }
            return;
        }
        if (Lines is not { Count: > 0 } lines)
        {
            return;
        }
        for (int at = lines.From(frame.First); at < lines.Count; at++)
        {
            int line = lines.LineOf(at);
            if (line > frame.Last)
            {
                break;
            }
            if (lines.Stands(at) && !frame.IsHidden(line))
            {
                DrawMark(frame, lines[at].State, frame.Left, line);
            }
        }
    }

    /// <summary>A line's mark of a state, in a strip whose left edge is given, level with the line's first row.</summary>
    public static void DrawMark(GutterFrame frame, CoverageState state, double left, int line) => DrawMark(frame, ShapeOf(state), BrushOf(state), left, line);

    /// <summary>A line's mark of a shape and colour, in a strip whose left edge is given, level with the line's first row.</summary>
    public static void DrawMark(GutterFrame frame, CoverageShape shape, string brush, double left, int line)
    {
        const double Reach = Across / 2;
        Point centre = new(left + (StripWidth / 2), frame.TopOf(line) + (frame.LineHeight / 2));
        switch (shape)
        {
            case CoverageShape.Dot:
                frame.Context.DrawEllipse(frame.Brush(brush), null, centre, Reach, Reach);
                break;
            case CoverageShape.Half:
                GutterShape key = new(nameof(CoverageShape.Half), Across);
                if (!frame.TryShape(key, out StreamGeometry? half))
                {
                    half = frame.AddShape(key);
                    using StreamGeometryContext path = half.Open();
                    path.BeginFigure(new Point(0, -Reach), true);
                    path.ArcTo(new Point(0, Reach), new Size(Reach, Reach), 0, false, SweepDirection.CounterClockwise);
                    path.EndFigure(true);
                }
                frame.DrawShape(half, frame.Brush(brush), null, centre.X, centre.Y);
                frame.Context.DrawEllipse(null, frame.Pen(brush, 1), centre, Reach - 0.5, Reach - 0.5);
                break;
            case CoverageShape.Cross:
                IPen stroke = frame.Pen(brush, 1.5, PenLineCap.Round);
                frame.Context.DrawLine(stroke, centre + new Vector(-Reach + 0.5, -Reach + 0.5), centre + new Vector(Reach - 0.5, Reach - 0.5));
                frame.Context.DrawLine(stroke, centre + new Vector(-Reach + 0.5, Reach - 0.5), centre + new Vector(Reach - 0.5, -Reach + 0.5));
                break;
            case CoverageShape.Dash:
                frame.Context.FillRectangle(frame.Brush(brush), new Rect(centre.X - Reach, centre.Y - 1, Across, 2));
                break;
            default:
                frame.Context.DrawEllipse(null, frame.Pen(brush, 1.25), centre, Reach - 0.625, Reach - 0.625);
                break;
        }
    }

    public GutterAnswer Press(GutterPress press)
    {
        if (press.Click.Context || Reached?.At(press.Click.Line) is not { } line || Asked is not { } asked)
        {
            return GutterAnswer.Passed;
        }
        return asked(press.Click.Line, line) ? GutterAnswer.Taken : GutterAnswer.Passed;
    }
}
