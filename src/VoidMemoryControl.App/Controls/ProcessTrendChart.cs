using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.App.Controls;

/// <summary>
/// Read-only plot of pre-projected, normalized vertices (for example <see cref="ProcessTrend"/>).
/// It draws only what it is given: no scaling, interpolation or timer of its own.
/// </summary>
public sealed class ProcessTrendChart : FrameworkElement
{
    private static readonly Pen GridPen = CreatePen(Color.FromRgb(42, 42, 58), 1);
    private static readonly Pen TracePen = CreatePen(Color.FromRgb(219, 69, 104), 2);

    public static readonly DependencyProperty VerticesProperty = DependencyProperty.Register(
        nameof(Vertices), typeof(IReadOnlyList<TimelineVertex>), typeof(ProcessTrendChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<TimelineVertex>? Vertices
    {
        get => (IReadOnlyList<TimelineVertex>?)GetValue(VerticesProperty);
        set => SetValue(VerticesProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (ActualWidth <= 4 || ActualHeight <= 4) return;

        const double padding = 2;
        var width = ActualWidth - 2 * padding;
        var height = ActualHeight - 2 * padding;
        foreach (var fraction in new[] { 0.05, 0.95 })
        {
            var y = padding + fraction * height;
            drawingContext.DrawLine(GridPen, new Point(padding, y), new Point(padding + width, y));
        }

        if (Vertices is not { } vertices) return;
        Point? previous = null;
        foreach (var vertex in vertices)
        {
            var current = new Point(padding + vertex.X * width, padding + vertex.Y * height);
            if (!vertex.StartsSegment && previous is { } last) drawingContext.DrawLine(TracePen, last, current);
            else drawingContext.DrawEllipse(TracePen.Brush, null, current, 2, 2);
            previous = current;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TrendAutomationPeer(this);

    private sealed class TrendAutomationPeer(ProcessTrendChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => nameof(ProcessTrendChart);
    }

    private static Pen CreatePen(Color color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(color), thickness);
        pen.Freeze();
        return pen;
    }
}
