using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DiskLens.Models;

namespace DiskLens.Views;

public sealed class SunburstSlice
{
    public required DiskNode Node { get; init; }
    public required int Depth { get; init; }
    public required double StartAngle { get; init; }
    public required double EndAngle { get; init; }
    public required Color Color { get; init; }
    public required HashSet<Guid> AncestorIds { get; init; }
    public double AngularSpan => EndAngle - StartAngle;
}

public sealed class SunburstControl : FrameworkElement, IDiskVisualization
{
    private const int MaxDepth = 5;
    private const double MinVisibleAngle = 0.012;

    private DiskNode? _rootNode;
    private DiskNode? _hoveredNode;
    private bool _isHoveringCenter;
    private List<SunburstSlice> _slices = new();

    public DiskVisualizationActions? Actions { get; set; }
    public event Action<DiskNode?>? HoveredNodeChanged;
    public event Action<DiskNode>? DrillDownRequested;
    public event Action? StepUpRequested;

    public SunburstControl()
    {
        SnapsToDevicePixels = false;
        MouseMove += OnMouseMoveHandler;
        MouseLeave += OnMouseLeaveHandler;
        MouseLeftButtonUp += OnMouseLeftButtonUpHandler;
        MouseRightButtonUp += OnMouseRightButtonUpHandler;
    }

    public DiskNode? RootNode
    {
        get => _rootNode;
        set
        {
            _rootNode = value;
            _hoveredNode = null;
            _isHoveringCenter = false;
            _slices = value != null ? BuildSlices(value) : new List<SunburstSlice>();
            InvalidateVisual();
        }
    }

    public DiskNode? HoveredNode
    {
        get => _hoveredNode;
        set
        {
            if (_hoveredNode?.Id == value?.Id) return;
            _hoveredNode = value;
            InvalidateVisual();
        }
    }

    private (Point center, double innerRadius, double outerRadius, double ringThickness) GetLayoutMetrics()
    {
        double w = ActualWidth;
        double h = ActualHeight;
        double side = Math.Min(w, h);
        var center = new Point(w / 2.0, h / 2.0);
        double outerRadius = Math.Max(60.0, side * 0.46);
        double innerRadius = outerRadius * 0.30;
        double ringThickness = (outerRadius - innerRadius) / MaxDepth;
        return (center, innerRadius, outerRadius, ringThickness);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        // Transparent hit-test surface
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        if (_rootNode == null || ActualWidth < 20 || ActualHeight < 20)
            return;

        var (center, innerRadius, outerRadius, ringThickness) = GetLayoutMetrics();

        // Ambient radial glow
        var glowBrush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(26, 59, 158, 255), 0.35));
        glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 59, 158, 255), 1.0));
        dc.DrawEllipse(glowBrush, null, center, outerRadius * 1.12, outerRadius * 1.12);

        // Faint concentric guide rings
        var guidePen = new Pen(new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)), 1.0);
        for (int ring = 1; ring <= MaxDepth; ring++)
        {
            double r = innerRadius + ring * ringThickness;
            dc.DrawEllipse(null, guidePen, center, r, r);
        }

        Guid? hoveredId = _hoveredNode?.Id;
        SunburstSlice? hoveredSlice = hoveredId.HasValue
            ? _slices.FirstOrDefault(s => s.Node.Id == hoveredId.Value)
            : null;

        var highlightPen = new Pen(new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)), 1.8);
        var subtleBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(56, 0, 0, 0)), 0.6);

        foreach (var slice in _slices)
        {
            double rInner = innerRadius + (slice.Depth - 1) * ringThickness + 1.2;
            bool isExactHover = hoveredId.HasValue && slice.Node.Id == hoveredId.Value;
            bool isAncestorOfHover = hoveredSlice?.AncestorIds.Contains(slice.Node.Id) ?? false;
            bool isDescendantOfHover = hoveredId.HasValue && slice.AncestorIds.Contains(hoveredId.Value);

            double expand = isExactHover ? 4.0 : 0.0;
            double rOuter = innerRadius + slice.Depth * ringThickness - 1.2 + expand;

            double gap = slice.AngularSpan > 0.035 ? 0.004 : 0.0;
            double sAngle = slice.StartAngle - Math.PI / 2.0 + gap;
            double eAngle = Math.Max(sAngle + 0.002, slice.EndAngle - Math.PI / 2.0 - gap);

            var geom = CreateArcGeometry(center, rInner, rOuter, sAngle, eAngle);

            double opacity = !hoveredId.HasValue
                ? 0.92
                : isExactHover
                    ? 1.0
                    : (isAncestorOfHover || isDescendantOfHover) ? 0.85 : 0.28;

            var fillColor = Color.FromArgb((byte)Math.Round(opacity * 255), slice.Color.R, slice.Color.G, slice.Color.B);
            var fillBrush = new SolidColorBrush(fillColor);
            Pen? pen = isExactHover ? highlightPen : (slice.AngularSpan > 0.025 ? subtleBorderPen : null);

            dc.DrawGeometry(fillBrush, pen, geom);
        }

        DrawCenterHub(dc, center, innerRadius * 0.95);
    }

    private void DrawCenterHub(DrawingContext dc, Point center, double radius)
    {
        if (_rootNode == null) return;

        bool canGoUp = _rootNode.Parent != null;
        var hubBg = new SolidColorBrush(Color.FromArgb(238, 22, 25, 34));
        var hubStroke = (_isHoveringCenter && canGoUp)
            ? new Pen(new SolidColorBrush(Color.FromRgb(59, 158, 255)), 2.2)
            : new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1.0);

        double drawRadius = (_isHoveringCenter && canGoUp) ? radius * 1.03 : radius;
        dc.DrawEllipse(hubBg, hubStroke, center, drawRadius, drawRadius);

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double maxTextWidth = Math.Max(40, drawRadius * 1.65);

        if (_isHoveringCenter && canGoUp)
        {
            DrawCenteredText(dc, "↑", 20, FontWeights.Bold, Color.FromRgb(59, 158, 255), new Point(center.X, center.Y - 26), maxTextWidth, dpi);
            DrawCenteredText(dc, "Üst Klasöre Çık", 12.5, FontWeights.SemiBold, Color.FromRgb(243, 245, 250), new Point(center.X, center.Y + 2), maxTextWidth, dpi);
            if (_rootNode.Parent != null)
            {
                DrawCenteredText(dc, Truncate(_rootNode.Parent.Name, 22), 11, FontWeights.Normal, Color.FromRgb(154, 163, 184), new Point(center.X, center.Y + 22), maxTextWidth, dpi);
            }
            return;
        }

        var displayNode = _hoveredNode ?? _rootNode;
        string name = Truncate(displayNode.Name, 20);
        string sizeText = DiskNode.FormatBytes(displayNode.Size);

        string percentText = string.Empty;
        if (_hoveredNode != null && _rootNode.Size > 0)
        {
            double pct = (double)displayNode.Size / _rootNode.Size * 100.0;
            percentText = pct >= 10 ? $"{pct:0}%" : pct >= 0.1 ? $"{pct:0.0}%" : "<0.1%";
        }

        DrawCenteredText(dc, name, 13, FontWeights.SemiBold, Color.FromRgb(243, 245, 250), new Point(center.X, center.Y - 26), maxTextWidth, dpi);
        DrawCenteredText(dc, sizeText, 17, FontWeights.Bold, Colors.White, new Point(center.X, center.Y - 4), maxTextWidth, dpi);

        string subLine = !string.IsNullOrEmpty(percentText)
            ? (displayNode.IsDirectory ? $"{percentText} • {displayNode.ItemCount} öğe" : percentText)
            : (displayNode.IsDirectory ? $"{displayNode.ItemCount} öğe" : "Dosya");

        DrawCenteredText(dc, subLine, 11, FontWeights.Medium, Color.FromRgb(154, 163, 184), new Point(center.X, center.Y + 20), maxTextWidth, dpi);

        if (_hoveredNode == null && canGoUp)
        {
            DrawCenteredText(dc, "Geri dönmek için tıkla", 10, FontWeights.Normal, Color.FromRgb(101, 110, 133), new Point(center.X, center.Y + 38), maxTextWidth, dpi);
        }
        else if (_hoveredNode != null && _hoveredNode.IsDirectory && _hoveredNode.Children.Count > 0)
        {
            DrawCenteredText(dc, "İçine girmek için tıkla", 10, FontWeights.Normal, Color.FromRgb(101, 110, 133), new Point(center.X, center.Y + 38), maxTextWidth, dpi);
        }
    }

    private static void DrawCenteredText(
        DrawingContext dc,
        string text,
        double fontSize,
        FontWeight weight,
        Color color,
        Point center,
        double maxWidth,
        double dpi)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            fontSize,
            new SolidColorBrush(color),
            dpi)
        {
            MaxTextWidth = maxWidth,
            MaxLineCount = 1,
            TextAlignment = TextAlignment.Center,
            Trimming = TextTrimming.CharacterEllipsis
        };

        dc.DrawText(ft, new Point(center.X - maxWidth / 2.0, center.Y - ft.Height / 2.0));
    }

    private static string Truncate(string s, int maxLen)
    {
        if (s.Length <= maxLen) return s;
        return s[..(maxLen - 1)] + "…";
    }

    private static StreamGeometry CreateArcGeometry(Point center, double rInner, double rOuter, double startRad, double endRad)
    {
        var geom = new StreamGeometry();
        bool isLargeArc = (endRad - startRad) > Math.PI;

        Point p1 = new(center.X + rOuter * Math.Cos(startRad), center.Y + rOuter * Math.Sin(startRad));
        Point p2 = new(center.X + rOuter * Math.Cos(endRad), center.Y + rOuter * Math.Sin(endRad));
        Point p3 = new(center.X + rInner * Math.Cos(endRad), center.Y + rInner * Math.Sin(endRad));
        Point p4 = new(center.X + rInner * Math.Cos(startRad), center.Y + rInner * Math.Sin(startRad));

        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(p1, isFilled: true, isClosed: true);
            ctx.ArcTo(p2, new Size(rOuter, rOuter), 0, isLargeArc, SweepDirection.Clockwise, true, false);
            ctx.LineTo(p3, true, false);
            ctx.ArcTo(p4, new Size(rInner, rInner), 0, isLargeArc, SweepDirection.Counterclockwise, true, false);
        }

        geom.Freeze();
        return geom;
    }

    private enum HitKind { Center, Slice, Outside }

    private (HitKind kind, SunburstSlice? slice) HitTestPoint(Point pt)
    {
        var (center, innerRadius, outerRadius, ringThickness) = GetLayoutMetrics();
        double dx = pt.X - center.X;
        double dy = pt.Y - center.Y;
        double radius = Math.Sqrt(dx * dx + dy * dy);

        if (radius < innerRadius)
            return (HitKind.Center, null);

        if (radius > outerRadius + 6)
            return (HitKind.Outside, null);

        int depth = (int)((radius - innerRadius) / ringThickness) + 1;
        if (depth < 1 || depth > MaxDepth)
            return (HitKind.Outside, null);

        double angle = Math.Atan2(dy, dx) + Math.PI / 2.0;
        if (angle < 0) angle += 2.0 * Math.PI;

        foreach (var slice in _slices)
        {
            if (slice.Depth == depth && angle >= slice.StartAngle && angle <= slice.EndAngle)
                return (HitKind.Slice, slice);
        }

        return (HitKind.Outside, null);
    }

    private void OnMouseMoveHandler(object sender, MouseEventArgs e)
    {
        var (kind, slice) = HitTestPoint(e.GetPosition(this));
        bool needsRedraw = false;

        switch (kind)
        {
            case HitKind.Center:
                if (!_isHoveringCenter || _hoveredNode != null)
                {
                    _isHoveringCenter = true;
                    _hoveredNode = null;
                    HoveredNodeChanged?.Invoke(null);
                    needsRedraw = true;
                }
                Cursor = (_rootNode?.Parent != null) ? Cursors.Hand : Cursors.Arrow;
                break;

            case HitKind.Slice when slice != null:
                if (_isHoveringCenter || _hoveredNode?.Id != slice.Node.Id)
                {
                    _isHoveringCenter = false;
                    _hoveredNode = slice.Node;
                    HoveredNodeChanged?.Invoke(slice.Node);
                    needsRedraw = true;
                }
                Cursor = (slice.Node.IsDirectory && slice.Node.Children.Count > 0) ? Cursors.Hand : Cursors.Arrow;
                break;

            default:
                if (_isHoveringCenter || _hoveredNode != null)
                {
                    _isHoveringCenter = false;
                    _hoveredNode = null;
                    HoveredNodeChanged?.Invoke(null);
                    needsRedraw = true;
                }
                Cursor = Cursors.Arrow;
                break;
        }

        if (needsRedraw)
            InvalidateVisual();
    }

    private void OnMouseLeaveHandler(object sender, MouseEventArgs e)
    {
        if (_isHoveringCenter || _hoveredNode != null)
        {
            _isHoveringCenter = false;
            _hoveredNode = null;
            HoveredNodeChanged?.Invoke(null);
            InvalidateVisual();
        }
        Cursor = Cursors.Arrow;
    }

    private void OnMouseLeftButtonUpHandler(object sender, MouseButtonEventArgs e)
    {
        var (kind, slice) = HitTestPoint(e.GetPosition(this));
        if (kind == HitKind.Center)
        {
            if (_rootNode?.Parent != null)
            {
                if (Actions != null) Actions.OnStepUp();
                else StepUpRequested?.Invoke();
            }
        }
        else if (kind == HitKind.Slice && slice != null && slice.Node.IsDirectory && slice.Node.Children.Count > 0)
        {
            if (Actions != null) Actions.OnDrillDown(slice.Node);
            else DrillDownRequested?.Invoke(slice.Node);
        }
    }

    private void OnMouseRightButtonUpHandler(object sender, MouseButtonEventArgs e)
    {
        if (Actions == null) return;
        var (kind, slice) = HitTestPoint(e.GetPosition(this));
        DiskNode? target = kind switch
        {
            HitKind.Slice when slice != null => slice.Node,
            HitKind.Center => _rootNode,
            _ => null
        };
        if (target == null) return;

        _hoveredNode = target;
        HoveredNodeChanged?.Invoke(target);
        InvalidateVisual();

        var menu = NodeContextMenuFactory.Create(target, Actions);
        menu.PlacementTarget = this;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private static List<SunburstSlice> BuildSlices(DiskNode rootNode)
    {
        var result = new List<SunburstSlice>();
        if (rootNode.Size <= 0) return result;

        double total = rootNode.Size;
        double currentAngle = 0;

        for (int i = 0; i < rootNode.Children.Count; i++)
        {
            var child = rootNode.Children[i];
            if (child.Size <= 0) continue;

            double span = (child.Size / total) * (2.0 * Math.PI);
            double start = currentAngle;
            double end = currentAngle + span;
            currentAngle = end;

            if (span < MinVisibleAngle) continue;

            double hue = SunburstPalette.TopLevelHue(i);
            Color color = SunburstPalette.GetColor(hue, 1, 0, child.IsDirectory);

            result.Add(new SunburstSlice
            {
                Node = child,
                Depth = 1,
                StartAngle = start,
                EndAngle = end,
                Color = color,
                AncestorIds = new HashSet<Guid> { rootNode.Id }
            });

            if (child.IsDirectory && child.Children.Count > 0)
            {
                AppendChildren(child, 2, start, end, hue, new HashSet<Guid> { rootNode.Id, child.Id }, result);
            }
        }

        return result;
    }

    private static void AppendChildren(
        DiskNode parent,
        int depth,
        double startAngle,
        double endAngle,
        double parentHue,
        HashSet<Guid> ancestors,
        List<SunburstSlice> result)
    {
        if (depth > MaxDepth || parent.Size <= 0) return;

        double parentSpan = endAngle - startAngle;
        double total = parent.Size;
        double cursor = startAngle;

        for (int i = 0; i < parent.Children.Count; i++)
        {
            var child = parent.Children[i];
            if (child.Size <= 0) continue;

            double span = (child.Size / total) * parentSpan;
            double childStart = cursor;
            double childEnd = cursor + span;
            cursor = childEnd;

            if (span < MinVisibleAngle) continue;

            Color color = SunburstPalette.GetColor(parentHue, depth, i, child.IsDirectory);
            result.Add(new SunburstSlice
            {
                Node = child,
                Depth = depth,
                StartAngle = childStart,
                EndAngle = childEnd,
                Color = color,
                AncestorIds = new HashSet<Guid>(ancestors)
            });

            if (depth < MaxDepth && child.IsDirectory && child.Children.Count > 0)
            {
                var nextAncestors = new HashSet<Guid>(ancestors) { child.Id };
                AppendChildren(child, depth + 1, childStart, childEnd, parentHue, nextAncestors, result);
            }
        }
    }
}
