using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DiskLens.Models;

namespace DiskLens.Views;

public sealed class TreemapTile
{
    public required DiskNode Node { get; init; }
    public required Rect Rect { get; init; }
    public required Color Color { get; init; }
    public required double Fraction { get; init; }
}

public sealed class TreemapControl : FrameworkElement, IDiskVisualization
{
    private DiskNode? _rootNode;
    private DiskNode? _hoveredNode;
    private List<TreemapTile> _tiles = new();
    private Size _lastRenderSize = Size.Empty;

    public DiskVisualizationActions? Actions { get; set; }
    public event Action<DiskNode?>? HoveredNodeChanged;

    public TreemapControl()
    {
        SnapsToDevicePixels = true;
        MouseMove += OnMouseMoveHandler;
        MouseLeave += OnMouseLeaveHandler;
        MouseLeftButtonUp += OnMouseLeftButtonUpHandler;
        MouseRightButtonUp += OnMouseRightButtonUpHandler;
        SizeChanged += (_, _) =>
        {
            RebuildTiles();
            InvalidateVisual();
        };
    }

    public DiskNode? RootNode
    {
        get => _rootNode;
        set
        {
            _rootNode = value;
            _hoveredNode = null;
            RebuildTiles();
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

    private void RebuildTiles()
    {
        _tiles.Clear();
        _lastRenderSize = new Size(ActualWidth, ActualHeight);
        if (_rootNode == null || ActualWidth < 10 || ActualHeight < 10 || _rootNode.Size <= 0)
            return;

        var items = new List<(int index, DiskNode node)>();
        for (int i = 0; i < _rootNode.Children.Count; i++)
        {
            var c = _rootNode.Children[i];
            if (c.Size > 0) items.Add((i, c));
        }
        if (items.Count == 0) return;

        double totalBytes = 0;
        foreach (var item in items) totalBytes += item.node.Size;
        if (totalBytes <= 0) return;

        double totalArea = ActualWidth * ActualHeight;
        var weighted = new List<(int index, DiskNode node, double area)>(Math.Min(items.Count, 250));
        for (int i = 0; i < Math.Min(items.Count, 250); i++)
        {
            var item = items[i];
            weighted.Add((item.index, item.node, (item.node.Size / totalBytes) * totalArea));
        }

        Rect remaining = new(0, 0, ActualWidth, ActualHeight);
        int cursor = 0;

        while (cursor < weighted.Count && remaining.Width > 1 && remaining.Height > 1)
        {
            double shortSide = Math.Min(remaining.Width, remaining.Height);
            var row = new List<(int index, DiskNode node, double area)> { weighted[cursor] };
            double rowSum = weighted[cursor].area;
            cursor++;

            while (cursor < weighted.Count)
            {
                var candidate = weighted[cursor];
                double currentWorst = WorstAspectRatio(row, rowSum, shortSide);
                var nextRow = new List<(int index, DiskNode node, double area)>(row) { candidate };
                double nextSum = rowSum + candidate.area;
                double nextWorst = WorstAspectRatio(nextRow, nextSum, shortSide);

                if (nextWorst <= currentWorst)
                {
                    row = nextRow;
                    rowSum = nextSum;
                    cursor++;
                }
                else
                {
                    break;
                }
            }

            bool horizontalStrip = remaining.Width >= remaining.Height;
            double stripThickness = rowSum / Math.Max(1.0, shortSide);

            if (horizontalStrip)
            {
                double y = remaining.Top;
                double w = Math.Min(stripThickness, remaining.Width);
                foreach (var entry in row)
                {
                    double h = entry.area / Math.Max(1.0, w);
                    double clampedH = Math.Max(0, Math.Min(h, remaining.Bottom - y));
                    var r = new Rect(remaining.Left, y, w, clampedH);
                    y += h;
                    _tiles.Add(MakeTile(entry, r, totalBytes));
                }
                remaining = new Rect(
                    remaining.Left + w,
                    remaining.Top,
                    Math.Max(0, remaining.Width - w),
                    remaining.Height);
            }
            else
            {
                double x = remaining.Left;
                double h = Math.Min(stripThickness, remaining.Height);
                foreach (var entry in row)
                {
                    double w = entry.area / Math.Max(1.0, h);
                    double clampedW = Math.Max(0, Math.Min(w, remaining.Right - x));
                    var r = new Rect(x, remaining.Top, clampedW, h);
                    x += w;
                    _tiles.Add(MakeTile(entry, r, totalBytes));
                }
                remaining = new Rect(
                    remaining.Left,
                    remaining.Top + h,
                    remaining.Width,
                    Math.Max(0, remaining.Height - h));
            }
        }
    }

    private static double WorstAspectRatio(List<(int index, DiskNode node, double area)> row, double sum, double side)
    {
        if (row.Count == 0 || sum <= 0 || side <= 0) return double.PositiveInfinity;
        double s2 = side * side;
        double sum2 = sum * sum;
        double worst = 0;
        foreach (var item in row)
        {
            double a = Math.Max(0.0001, item.area);
            double r1 = (s2 * a) / sum2;
            double r2 = sum2 / (s2 * a);
            worst = Math.Max(worst, Math.Max(r1, r2));
        }
        return worst;
    }

    private static TreemapTile MakeTile((int index, DiskNode node, double area) entry, Rect rect, double totalBytes)
    {
        return new TreemapTile
        {
            Node = entry.node,
            Rect = rect,
            Color = SunburstPalette.TopLevelColor(entry.index, entry.node.IsDirectory),
            Fraction = entry.node.Size / totalBytes
        };
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        if (_lastRenderSize.Width != ActualWidth || _lastRenderSize.Height != ActualHeight)
            RebuildTiles();

        if (_tiles.Count == 0) return;

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Guid? hoveredId = _hoveredNode?.Id;
        var whitePen = new Pen(new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)), 2.0);
        var darkPen = new Pen(new SolidColorBrush(Color.FromArgb(72, 0, 0, 0)), 0.8);

        foreach (var tile in _tiles)
        {
            if (tile.Rect.Width <= 3 || tile.Rect.Height <= 3) continue;
            var inset = new Rect(tile.Rect.X + 1.5, tile.Rect.Y + 1.5, tile.Rect.Width - 3, tile.Rect.Height - 3);
            bool isHovered = hoveredId.HasValue && tile.Node.Id == hoveredId.Value;

            double opacity = !hoveredId.HasValue ? 0.88 : (isHovered ? 1.0 : 0.42);
            var fill = new SolidColorBrush(Color.FromArgb((byte)Math.Round(opacity * 255), tile.Color.R, tile.Color.G, tile.Color.B));
            double corner = Math.Min(8.0, Math.Min(inset.Width, inset.Height) * 0.18);

            dc.DrawRoundedRectangle(fill, isHovered ? whitePen : darkPen, inset, corner, corner);

            if (inset.Width >= 56 && inset.Height >= 34)
            {
                double pad = 7;
                double maxW = Math.Max(10, inset.Width - pad * 2);
                string prefix = tile.Node.IsDirectory ? "📁 " : string.Empty;
                double fontSize = Math.Min(13, Math.Max(10, inset.Height * 0.16));

                var nameFt = new FormattedText(
                    prefix + tile.Node.Name,
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                    fontSize,
                    Brushes.White,
                    dpi)
                {
                    MaxTextWidth = maxW,
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis
                };
                dc.DrawText(nameFt, new Point(inset.Left + pad, inset.Top + pad));

                if (inset.Height >= 50)
                {
                    string sizeText = DiskNode.FormatBytes(tile.Node.Size);
                    if (tile.Fraction * 100 >= 1) sizeText += $" ({tile.Fraction * 100:0}%)";

                    var subFt = new FormattedText(
                        sizeText,
                        CultureInfo.CurrentUICulture,
                        FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal),
                        10.5,
                        new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
                        dpi)
                    {
                        MaxTextWidth = maxW,
                        MaxLineCount = 1,
                        Trimming = TextTrimming.CharacterEllipsis
                    };
                    dc.DrawText(subFt, new Point(inset.Left + pad, inset.Top + pad + 18));
                }
            }
        }
    }

    private TreemapTile? HitTestTile(Point pt)
    {
        foreach (var tile in _tiles)
        {
            if (tile.Rect.Contains(pt)) return tile;
        }
        return null;
    }

    private void OnMouseMoveHandler(object sender, MouseEventArgs e)
    {
        var hit = HitTestTile(e.GetPosition(this));
        var node = hit?.Node;
        if (_hoveredNode?.Id != node?.Id)
        {
            _hoveredNode = node;
            HoveredNodeChanged?.Invoke(node);
            InvalidateVisual();
        }
        Cursor = (node != null && node.IsDirectory && node.Children.Count > 0) ? Cursors.Hand : Cursors.Arrow;
    }

    private void OnMouseLeaveHandler(object sender, MouseEventArgs e)
    {
        if (_hoveredNode != null)
        {
            _hoveredNode = null;
            HoveredNodeChanged?.Invoke(null);
            InvalidateVisual();
        }
        Cursor = Cursors.Arrow;
    }

    private void OnMouseLeftButtonUpHandler(object sender, MouseButtonEventArgs e)
    {
        var hit = HitTestTile(e.GetPosition(this));
        if (hit != null && hit.Node.IsDirectory && hit.Node.Children.Count > 0)
        {
            Actions?.OnDrillDown(hit.Node);
        }
    }

    private void OnMouseRightButtonUpHandler(object sender, MouseButtonEventArgs e)
    {
        if (Actions == null) return;
        var hit = HitTestTile(e.GetPosition(this));
        var target = hit?.Node ?? _rootNode;
        if (target == null) return;

        _hoveredNode = target;
        HoveredNodeChanged?.Invoke(target);
        InvalidateVisual();

        var menu = NodeContextMenuFactory.Create(target, Actions);
        menu.PlacementTarget = this;
        menu.IsOpen = true;
        e.Handled = true;
    }
}
