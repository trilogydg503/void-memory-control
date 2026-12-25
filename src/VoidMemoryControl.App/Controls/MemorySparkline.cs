using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.App.Controls;

/// <summary>Small read-only plot. Rendering is bounded by the history capacity and uses no timer.</summary>
public sealed class MemorySparkline : FrameworkElement
{
    private static readonly Pen GridPen = CreatePen(Color.FromRgb(42, 42, 58), 1);
    private static readonly Pen TracePen = CreatePen(Color.FromRgb(219, 69, 104), 2);

    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<MemoryHistoryPoint>), typeof(MemorySparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<MemoryHistoryPoint>? Points
    {
        get => (IReadOnlyList<MemoryHistoryPoint>?)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public static readonly DependencyProperty ShowCommitUtilizationProperty = DependencyProperty.Register(
        nameof(ShowCommitUtilization), typeof(bool), typeof(MemorySparkline),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool ShowCommitUtilization
    {
        get => (bool)GetValue(ShowCommitUtilizationProperty);
        set => SetValue(ShowCommitUtilizationProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (ActualWidth <= 4 || ActualHeight <= 4)
        {
            return;
        }

        const double padding = 2;
        var width = ActualWidth - 2 * padding;
        var height = ActualHeight - 2 * padding;
        foreach (var fraction in new[] { 0.0, 0.5, 1.0 })
        {
            var y = padding + fraction * height;
            drawingContext.DrawLine(GridPen, new Point(padding, y), new Point(padding + width, y));
        }

        if (Points is not { } points)
        {
            return;
        }

        Point? previous = null;
        var vertices = ShowCommitUtilization ? MemoryTimeline.ProjectCommit(points) : MemoryTimeline.Project(points);
        foreach (var vertex in vertices)
        {
            var current = new Point(padding + vertex.X * width, padding + vertex.Y * height);
            if (!vertex.StartsSegment && previous is { } last)
            {
                drawingContext.DrawLine(TracePen, last, current);
            }
            else
            {
                // Make even the first sample, or a single sample between gaps, visible.
                drawingContext.DrawEllipse(TracePen.Brush, null, current, 2, 2);
            }

            previous = current;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SparklineAutomationPeer(this);

    private sealed class SparklineAutomationPeer(MemorySparkline owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetClassNameCore() => nameof(MemorySparkline);
    }

    private static Pen CreatePen(Color color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(color), thickness);
        pen.Freeze();
        return pen;
    }
}
