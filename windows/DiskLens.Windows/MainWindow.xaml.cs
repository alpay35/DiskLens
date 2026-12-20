using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DiskLens.Models;
using DiskLens.Scanner;
using DiskLens.Views;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace DiskLens;

public partial class MainWindow : Window
{
    private readonly DiskScanner _scanner = new();
    private readonly AppSettings _settings;
    private readonly DiskVisualizationActions _actions;
    private CancellationTokenSource? _scanCts;
    private DiskNode? _scanRoot;
    private DiskNode? _currentRoot;
    private DateTime? _lastScanDate;
    private int _lastSkippedCount;
    private readonly Dictionary<Guid, Border> _sidebarRowMap = new();
    private Guid? _highlightedRowId;
    private Storyboard? _spinnerStoryboard;

    public MainWindow()
    {
        InitializeComponent();

        _settings = AppSettings.Load();
        _actions = new DiskVisualizationActions(
            OnDrillDown: DrillInto,
            OnStepUp: StepUp,
            OnRevealInExplorer: n => RevealInExplorer(n.FullPath),
            OnCopyPath: n => Clipboard.SetText(n.FullPath),
            OnMoveItem: MoveItem,
            OnTrashItem: TrashItem
        );

        UserHomePathText.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Sunburst.Actions = _actions;
        Sunburst.HoveredNodeChanged += OnVisualizationHoveredChanged;
        Treemap.Actions = _actions;
        Treemap.HoveredNodeChanged += OnVisualizationHoveredChanged;

        PreviewKeyDown += OnWindowPreviewKeyDown;

        SetupSpinnerAnimation();
        ApplyViewModeUI();
        RefreshDrives();
        LoadCachedScanAsync();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (ResultsPanel.Visibility != Visibility.Visible) return;
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.D1 || e.Key == Key.NumPad1) { SetViewMode(VisualizationMode.Sunburst); e.Handled = true; }
            else if (e.Key == Key.D2 || e.Key == Key.NumPad2) { SetViewMode(VisualizationMode.Treemap); e.Handled = true; }
            else if (e.Key == Key.D3 || e.Key == Key.NumPad3) { SetViewMode(VisualizationMode.BarList); e.Handled = true; }
        }
        else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Alt) && e.Key == Key.S)
        {
            if (_settings.ViewMode != VisualizationMode.BarList)
            {
                _settings.IsSidebarVisible = !_settings.IsSidebarVisible;
                _settings.Save();
                ApplyViewModeUI();
                e.Handled = true;
            }
        }
    }

    private void SetViewMode(VisualizationMode mode)
    {
        if (_settings.ViewMode == mode) return;
        _settings.ViewMode = mode;
        _settings.Save();
        ApplyViewModeUI();
        if (_currentRoot != null && mode == VisualizationMode.BarList)
        {
            RebuildBarList(_currentRoot, BarListSearchBox.Text);
        }
    }

    private void ApplyViewModeUI()
    {
        var mode = _settings.ViewMode;
        var accent = (Brush)FindResource("AccentBrush");
        var transparent = Brushes.Transparent;
        var textPrimary = (Brush)FindResource("TextPrimary");
        var textSecondary = (Brush)FindResource("TextSecondary");

        ModeSunburstBtn.Background = mode == VisualizationMode.Sunburst ? accent : transparent;
        ModeSunburstBtn.Foreground = mode == VisualizationMode.Sunburst ? Brushes.White : textSecondary;

        ModeTreemapBtn.Background = mode == VisualizationMode.Treemap ? accent : transparent;
        ModeTreemapBtn.Foreground = mode == VisualizationMode.Treemap ? Brushes.White : textSecondary;

        ModeBarListBtn.Background = mode == VisualizationMode.BarList ? accent : transparent;
        ModeBarListBtn.Foreground = mode == VisualizationMode.BarList ? Brushes.White : textSecondary;

        Sunburst.Visibility = mode == VisualizationMode.Sunburst ? Visibility.Visible : Visibility.Collapsed;
        TreemapContainer.Visibility = mode == VisualizationMode.Treemap ? Visibility.Visible : Visibility.Collapsed;
        BarListContainer.Visibility = mode == VisualizationMode.BarList ? Visibility.Visible : Visibility.Collapsed;

        bool showSidebar = mode != VisualizationMode.BarList && _settings.IsSidebarVisible;
        SidebarToggleBtn.Visibility = mode != VisualizationMode.BarList ? Visibility.Visible : Visibility.Collapsed;
        SidebarToggleBtn.Background = _settings.IsSidebarVisible
            ? new SolidColorBrush(Color.FromArgb(65, 59, 158, 255))
            : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
        SidebarToggleBtn.Foreground = _settings.IsSidebarVisible ? accent : textPrimary;

        SidebarContainer.Visibility = showSidebar ? Visibility.Visible : Visibility.Collapsed;
        SidebarColumn.Width = showSidebar ? new GridLength(350) : new GridLength(0);
    }

    private async void LoadCachedScanAsync()
    {
        var loaded = await Task.Run(ScanCache.Load);
        if (loaded == null || _scanRoot != null) return;

        _scanRoot = loaded.Root;
        _currentRoot = loaded.Root;
        _lastScanDate = loaded.ScannedAt;
        _lastSkippedCount = loaded.SkippedItems;
        UpdateLastScanCard();
    }

    private void UpdateLastScanCard()
    {
        if (_scanRoot == null)
        {
            LastScanSection.Visibility = Visibility.Collapsed;
            return;
        }

        LastScanNameText.Text = _scanRoot.Name;
        LastScanSizeText.Text = DiskNode.FormatBytes(_scanRoot.Size);
        LastScanPathText.Text = _scanRoot.FullPath;
        string datePart = _lastScanDate.HasValue ? $" • {_lastScanDate.Value:g}" : string.Empty;
        LastScanMetaText.Text = $"{_scanRoot.ItemCount:N0} öğe{datePart}";
        LastScanSection.Visibility = Visibility.Visible;
    }

    private void SetupSpinnerAnimation()
    {
        var anim = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(1.1)))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTarget(anim, SpinnerRotate);
        Storyboard.SetTargetProperty(anim, new PropertyPath(RotateTransform.AngleProperty));
        _spinnerStoryboard = new Storyboard();
        _spinnerStoryboard.Children.Add(anim);
    }

    private void RefreshDrives()
    {
        DrivesContainer.Children.Clear();
        var drives = DriveInfoItem.GetReadyDrives();

        foreach (var drive in drives)
        {
            var card = new Border
            {
                Background = (Brush)FindResource("CardBg"),
                BorderBrush = (Brush)FindResource("BorderSubtle"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconBox = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(40, 59, 158, 255)),
                Margin = new Thickness(0, 0, 14, 0),
                Child = new TextBlock
                {
                    Text = "▤",
                    FontSize = 20,
                    Foreground = (Brush)FindResource("AccentBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(iconBox, 0);
            grid.Children.Add(iconBox);

            var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            topRow.Children.Add(new TextBlock
            {
                Text = drive.Name,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold
            });
            var usedText = new TextBlock
            {
                Text = drive.UsedSummary,
                FontSize = 12,
                Foreground = (Brush)FindResource("TextSecondary"),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            DockPanel.SetDock(usedText, Dock.Right);
            topRow.Children.Add(usedText);
            infoStack.Children.Add(topRow);

            // Progress bar
            var barBg = new Border
            {
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 6)
            };
            var barGrid = new Grid();
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, drive.UsedFraction), GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1.0 - drive.UsedFraction), GridUnitType.Star) });

            var fillBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0)
            };
            fillBrush.GradientStops.Add(new GradientStop(Color.FromRgb(59, 158, 255), 0));
            fillBrush.GradientStops.Add(new GradientStop(
                drive.UsedFraction > 0.85 ? Color.FromRgb(244, 63, 94) : Color.FromRgb(168, 85, 247),
                1));

            var fillBar = new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = fillBrush
            };
            Grid.SetColumn(fillBar, 0);
            barGrid.Children.Add(fillBar);
            barBg.Child = barGrid;
            infoStack.Children.Add(barBg);

            var bottomRow = new DockPanel();
            bottomRow.Children.Add(new TextBlock
            {
                Text = drive.RootPath,
                FontSize = 11,
                Foreground = (Brush)FindResource("TextMuted")
            });
            var freeText = new TextBlock
            {
                Text = drive.FreeSummary,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextSecondary"),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            DockPanel.SetDock(freeText, Dock.Right);
            bottomRow.Children.Add(freeText);
            infoStack.Children.Add(bottomRow);

            Grid.SetColumn(infoStack, 1);
            grid.Children.Add(infoStack);

            var scanBtn = new Button
            {
                Content = "Tara",
                Style = (Style)FindResource("AccentButton"),
                Padding = new Thickness(18, 7, 18, 7),
                Margin = new Thickness(16, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            string targetRoot = drive.RootPath;
            scanBtn.Click += (_, _) => StartScan(targetRoot);
            Grid.SetColumn(scanBtn, 2);
            grid.Children.Add(scanBtn);

            card.Child = grid;
            DrivesContainer.Children.Add(card);
        }
    }

    private void ShowScreen(string screen)
    {
        HomePanel.Visibility = screen == "home" ? Visibility.Visible : Visibility.Collapsed;
        ScanningPanel.Visibility = screen == "scanning" ? Visibility.Visible : Visibility.Collapsed;
        ResultsPanel.Visibility = screen == "results" ? Visibility.Visible : Visibility.Collapsed;

        if (screen == "scanning")
            _spinnerStoryboard?.Begin(this, true);
        else
            _spinnerStoryboard?.Stop(this);
    }

    private async void StartScan(string path)
    {
        CancelScan();
        ErrorBanner.Visibility = Visibility.Collapsed;
        _lastSkippedCount = 0;

        string displayName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(displayName)) displayName = path;

        ScanningTargetText.Text = $"Taranıyor: {displayName}";
        ScanningBytesText.Text = "0 B";
        ScanningFoldersText.Text = "0";
        ScanningFilesText.Text = "0";
        ScanningPathText.Text = path;
        ShowScreen("scanning");

        _scanCts = new CancellationTokenSource();
        var token = _scanCts.Token;

        var progress = new Progress<ScanProgress>(p =>
        {
            ScanningBytesText.Text = DiskNode.FormatBytes(p.TotalBytes);
            ScanningFoldersText.Text = p.ScannedFolders.ToString("N0");
            ScanningFilesText.Text = p.ScannedFiles.ToString("N0");
            ScanningPathText.Text = p.CurrentPath;
            _lastSkippedCount = p.SkippedItems;
        });

        try
        {
            bool excludeCloud = ExcludeCloudCheckBox.IsChecked == true;
            var root = await _scanner.ScanAsync(path, progress, token, excludeCloud);
            if (token.IsCancellationRequested) return;

            var now = DateTime.Now;
            _scanRoot = root;
            _lastScanDate = now;
            SetCurrentRoot(root);
            UpdateLastScanCard();
            ShowScreen("results");

            int skippedSnapshot = _lastSkippedCount;
            _ = Task.Run(() => ScanCache.Save(root, now, skippedSnapshot));
        }
        catch (OperationCanceledException)
        {
            ShowScreen("home");
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Tarama sırasında hata oluştu: {ex.Message}";
            ErrorBanner.Visibility = Visibility.Visible;
            ShowScreen("home");
        }
    }

    private void CancelScan()
    {
        if (_scanCts != null)
        {
            _scanCts.Cancel();
            _scanCts.Dispose();
            _scanCts = null;
        }
    }

    private void SetCurrentRoot(DiskNode node)
    {
        _currentRoot = node;
        SearchBox.Text = string.Empty;
        BarListSearchBox.Text = string.Empty;
        Sunburst.RootNode = node;
        Treemap.RootNode = node;
        StepUpButton.IsEnabled = node.Parent != null;

        RebuildBreadcrumbs(node);
        RebuildSidebar(node, string.Empty);
        RebuildBarList(node, string.Empty);
        UpdateTreemapHoverBar(node);
        UpdateStatusBar(node);
    }

    private void DrillInto(DiskNode node)
    {
        if (!node.IsDirectory || node.Children.Count == 0) return;
        SetCurrentRoot(node);
    }

    private void StepUp()
    {
        if (_currentRoot?.Parent != null)
        {
            SetCurrentRoot(_currentRoot.Parent);
        }
    }

    private void RebuildBreadcrumbs(DiskNode node)
    {
        BreadcrumbPanel.Children.Clear();
        var trail = node.BreadcrumbPath;

        for (int i = 0; i < trail.Count; i++)
        {
            if (i > 0)
            {
                BreadcrumbPanel.Children.Add(new TextBlock
                {
                    Text = "›",
                    Foreground = (Brush)FindResource("TextMuted"),
                    Margin = new Thickness(4, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var target = trail[i];
            bool isLast = i == trail.Count - 1;
            var btn = new Button
            {
                Content = target.Name,
                Style = (Style)FindResource("FlatButton"),
                Background = isLast ? new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)) : Brushes.Transparent,
                Foreground = isLast ? (Brush)FindResource("TextPrimary") : (Brush)FindResource("TextSecondary"),
                FontWeight = isLast ? FontWeights.SemiBold : FontWeights.Normal,
                Padding = new Thickness(8, 4, 8, 4)
            };
            btn.Click += (_, _) => SetCurrentRoot(target);
            BreadcrumbPanel.Children.Add(btn);
        }
    }

    private void RebuildSidebar(DiskNode root, string filter)
    {
        SidebarTitleText.Text = root.Name;
        SidebarSizeText.Text = DiskNode.FormatBytes(root.Size);
        SidebarListPanel.Children.Clear();
        _sidebarRowMap.Clear();
        _highlightedRowId = null;

        var trimmed = filter.Trim();
        int shown = 0;

        for (int i = 0; i < root.Children.Count; i++)
        {
            var child = root.Children[i];
            if (!string.IsNullOrEmpty(trimmed) && !child.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
                continue;

            shown++;
            Color sliceColor = SunburstPalette.TopLevelColor(i, child.IsDirectory);
            double fraction = root.Size > 0 ? (double)child.Size / root.Size : 0.0;
            string pctText = fraction * 100 >= 10
                ? $"{fraction * 100:0}%"
                : fraction * 100 >= 0.1
                    ? $"{fraction * 100:0.0}%"
                    : "<0.1%";

            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
                Cursor = (child.IsDirectory && child.Children.Count > 0) ? Cursors.Hand : Cursors.Arrow
            };

            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dot = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(sliceColor),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(dot, 0);
            rowGrid.Children.Add(dot);

            var middle = new StackPanel();
            var topLine = new DockPanel();
            var sizeLbl = new TextBlock
            {
                Text = DiskNode.FormatBytes(child.Size),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(8, 0, 0, 0)
            };
            DockPanel.SetDock(sizeLbl, Dock.Right);
            topLine.Children.Add(sizeLbl);
            topLine.Children.Add(new TextBlock
            {
                Text = (child.IsDirectory ? "📁 " : "📄 ") + child.Name,
                FontSize = 12.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            middle.Children.Add(topLine);

            var barLine = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            barLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

            var miniBarBg = new Border
            {
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
            var miniBarGrid = new Grid();
            miniBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.015, fraction), GridUnitType.Star) });
            miniBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1.0 - fraction), GridUnitType.Star) });
            var miniFill = new Border
            {
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(sliceColor)
            };
            Grid.SetColumn(miniFill, 0);
            miniBarGrid.Children.Add(miniFill);
            miniBarBg.Child = miniBarGrid;
            Grid.SetColumn(miniBarBg, 0);
            barLine.Children.Add(miniBarBg);

            var pctLbl = new TextBlock
            {
                Text = pctText,
                FontSize = 10.5,
                Foreground = (Brush)FindResource("TextSecondary"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(pctLbl, 1);
            barLine.Children.Add(pctLbl);

            middle.Children.Add(barLine);
            Grid.SetColumn(middle, 1);
            rowGrid.Children.Add(middle);

            if (child.IsDirectory && child.Children.Count > 0)
            {
                var chevron = new TextBlock
                {
                    Text = "›",
                    FontSize = 15,
                    Foreground = (Brush)FindResource("TextMuted"),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(chevron, 2);
                rowGrid.Children.Add(chevron);
            }

            row.Child = rowGrid;

            row.ContextMenu = NodeContextMenuFactory.Create(child, _actions);

            row.MouseEnter += (_, _) =>
            {
                HighlightSidebarRow(child.Id);
                Sunburst.HoveredNode = child;
                Treemap.HoveredNode = child;
                UpdateTreemapHoverBar(child);
                UpdateStatusBar(child);
            };
            row.MouseLeave += (_, _) =>
            {
                HighlightSidebarRow(null);
                Sunburst.HoveredNode = null;
                Treemap.HoveredNode = null;
                if (_currentRoot != null)
                {
                    UpdateTreemapHoverBar(_currentRoot);
                    UpdateStatusBar(_currentRoot);
                }
            };
            row.MouseLeftButtonUp += (_, _) =>
            {
                if (child.IsDirectory && child.Children.Count > 0)
                    DrillInto(child);
            };

            _sidebarRowMap[child.Id] = row;
            SidebarListPanel.Children.Add(row);

            if (shown >= 300)
                break;
        }

        if (shown == 0)
        {
            SidebarListPanel.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(trimmed) ? "Bu klasör boş" : "Eşleşen öğe bulunamadı",
                Foreground = (Brush)FindResource("TextSecondary"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 32, 0, 0)
            });
        }
    }

    private void HighlightSidebarRow(Guid? nodeId)
    {
        if (_highlightedRowId.HasValue && _sidebarRowMap.TryGetValue(_highlightedRowId.Value, out var prev))
        {
            prev.Background = Brushes.Transparent;
        }

        _highlightedRowId = nodeId;
        if (nodeId.HasValue && _sidebarRowMap.TryGetValue(nodeId.Value, out var current))
        {
            current.Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
        }
    }

    private void OnVisualizationHoveredChanged(DiskNode? node)
    {
        HighlightSidebarRow(node?.Id);
        if (node != null)
        {
            UpdateTreemapHoverBar(node);
            UpdateStatusBar(node);
        }
        else if (_currentRoot != null)
        {
            UpdateTreemapHoverBar(_currentRoot);
            UpdateStatusBar(_currentRoot);
        }
    }

    private void UpdateTreemapHoverBar(DiskNode node)
    {
        if (_currentRoot == null) return;
        string pct = _currentRoot.Size > 0
            ? $" ({(double)node.Size / _currentRoot.Size * 100.0:0.0}%)"
            : string.Empty;
        TreemapHoverText.Text = $"{(node.IsDirectory ? "📁 " : "📄 ")}{node.Name}  •  {DiskNode.FormatBytes(node.Size)}{pct}";
    }

    private void RebuildBarList(DiskNode root, string filter)
    {
        BarListPanel.Children.Clear();
        var trimmed = filter.Trim();
        int shown = 0;

        for (int i = 0; i < root.Children.Count; i++)
        {
            var child = root.Children[i];
            if (!string.IsNullOrEmpty(trimmed) && !child.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
                continue;

            shown++;
            Color sliceColor = SunburstPalette.TopLevelColor(i, child.IsDirectory);
            double fraction = root.Size > 0 ? (double)child.Size / root.Size : 0.0;
            string pctText = fraction * 100 >= 10
                ? $"{fraction * 100:0}%"
                : fraction * 100 >= 0.1
                    ? $"{fraction * 100:0.0}%"
                    : "<0.1%";

            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 2, 0, 2),
                Background = new SolidColorBrush(Color.FromArgb(10, 255, 255, 255)),
                Cursor = (child.IsDirectory && child.Children.Count > 0) ? Cursors.Hand : Cursors.Arrow,
                ContextMenu = NodeContextMenuFactory.Create(child, _actions)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dot = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(sliceColor),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(dot, 0);
            grid.Children.Add(dot);

            var nameTxt = new TextBlock
            {
                Text = (child.IsDirectory ? "📁 " : "📄 ") + child.Name,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(nameTxt, 1);
            grid.Children.Add(nameTxt);

            var barGrid = new Grid { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });

            var barBg = new Border
            {
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
            var innerBar = new Grid();
            innerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.015, fraction), GridUnitType.Star) });
            innerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1.0 - fraction), GridUnitType.Star) });
            var fill = new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(sliceColor) };
            Grid.SetColumn(fill, 0);
            innerBar.Children.Add(fill);
            barBg.Child = innerBar;
            Grid.SetColumn(barBg, 0);
            barGrid.Children.Add(barBg);

            var pctLbl = new TextBlock
            {
                Text = pctText,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextSecondary"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(pctLbl, 1);
            barGrid.Children.Add(pctLbl);
            Grid.SetColumn(barGrid, 2);
            grid.Children.Add(barGrid);

            var sizeLbl = new TextBlock
            {
                Text = DiskNode.FormatBytes(child.Size),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(sizeLbl, 3);
            grid.Children.Add(sizeLbl);

            var trashBtn = new Button
            {
                Content = "🗑",
                ToolTip = "Geri Dönüşüm Kutusuna Taşı (Sil)",
                Style = (Style)FindResource("FlatButton"),
                Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68)),
                Padding = new Thickness(7, 3, 7, 3),
                Margin = new Thickness(10, 0, 0, 0)
            };
            var captured = child;
            trashBtn.Click += (s, args) => { args.Handled = true; TrashItem(captured); };
            Grid.SetColumn(trashBtn, 4);
            grid.Children.Add(trashBtn);

            row.Child = grid;
            row.MouseEnter += (_, _) =>
            {
                row.Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
                UpdateStatusBar(captured);
            };
            row.MouseLeave += (_, _) =>
            {
                row.Background = new SolidColorBrush(Color.FromArgb(10, 255, 255, 255));
                if (_currentRoot != null) UpdateStatusBar(_currentRoot);
            };
            row.MouseLeftButtonUp += (_, _) =>
            {
                if (captured.IsDirectory && captured.Children.Count > 0)
                    DrillInto(captured);
            };

            BarListPanel.Children.Add(row);
            if (shown >= 350) break;
        }

        BarListSummaryText.Text = $"{shown} öğe  •  Toplam {DiskNode.FormatBytes(root.Size)}";
    }

    private void TrashItem(DiskNode node)
    {
        var result = MessageBox.Show(
            this,
            $"\"{node.Name}\" ({DiskNode.FormatBytes(node.Size)}) Geri Dönüşüm Kutusuna taşınacak.\n\nKonum: {node.FullPath}",
            "Geri Dönüşüm Kutusuna Taşı?",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        try
        {
            if (node.IsDirectory)
                FileSystem.DeleteDirectory(node.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            else
                FileSystem.DeleteFile(node.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);

            RemoveNodeFromTree(node);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"\"{node.Name}\" silinemedi:\n{ex.Message}", "Silme Hatası", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MoveItem(DiskNode node)
    {
        var dialog = new OpenFolderDialog
        {
            Title = $"\"{node.Name}\" için hedef klasörü seçin",
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dialog.FolderName))
            return;

        string destPath = Path.Combine(dialog.FolderName, Path.GetFileName(node.FullPath.TrimEnd(Path.DirectorySeparatorChar)));
        if (string.Equals(Path.GetFullPath(destPath), Path.GetFullPath(node.FullPath), StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            if (node.IsDirectory)
                Directory.Move(node.FullPath, destPath);
            else
                File.Move(node.FullPath, destPath);

            RemoveNodeFromTree(node);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"\"{node.Name}\" taşınamadı:\n{ex.Message}", "Taşıma Hatası", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RemoveNodeFromTree(DiskNode node)
    {
        long removedSize = node.Size;
        int removedCount = node.ItemCount;

        if (_scanRoot != null && node.Id == _scanRoot.Id)
        {
            _scanRoot = null;
            _currentRoot = null;
            _lastScanDate = null;
            Sunburst.RootNode = null;
            Treemap.RootNode = null;
            UpdateLastScanCard();
            _ = Task.Run(ScanCache.Clear);
            ShowScreen("home");
            return;
        }

        if (node.Parent != null)
        {
            node.Parent.Children.RemoveAll(c => c.Id == node.Id);
            var anc = node.Parent;
            while (anc != null)
            {
                anc.Size = Math.Max(0, anc.Size - removedSize);
                anc.ItemCount = Math.Max(1, anc.ItemCount - removedCount);
                anc.Children.Sort((a, b) => b.Size.CompareTo(a.Size));
                anc = anc.Parent;
            }
        }

        if (_currentRoot?.Id == node.Id)
            _currentRoot = node.Parent ?? _scanRoot;

        if (_currentRoot != null)
            SetCurrentRoot(_currentRoot);

        UpdateLastScanCard();

        if (_scanRoot != null)
        {
            var rootSnapshot = _scanRoot;
            var dateSnapshot = _lastScanDate ?? DateTime.Now;
            int skippedSnapshot = _lastSkippedCount;
            _ = Task.Run(() => ScanCache.Save(rootSnapshot, dateSnapshot, skippedSnapshot));
        }
    }

    private void UpdateStatusBar(DiskNode activeNode)
    {
        StatusPathText.Text = activeNode.FullPath;
        if (_currentRoot != null)
        {
            string skipped = _lastSkippedCount > 0 ? $"{_lastSkippedCount} korumalı öğe atlandı  •  " : string.Empty;
            StatusSummaryText.Text = $"{skipped}Toplam: {DiskNode.FormatBytes(_currentRoot.Size)} • {_currentRoot.ItemCount:N0} öğe";
        }
    }

    private void PickFolderAndScan()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Taranacak Klasörü Seçin",
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            StartScan(dialog.FolderName);
        }
    }

    private static void RevealInExplorer(string fullPath)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{fullPath}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore shell errors
        }
    }

    // Event handlers
    private void OnScanUserHomeClick(object sender, MouseButtonEventArgs e)
        => StartScan(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    private void OnPickFolderClick(object sender, MouseButtonEventArgs e) => PickFolderAndScan();
    private void OnPickFolderButtonClick(object sender, RoutedEventArgs e) => PickFolderAndScan();
    private void OnRefreshDrivesClick(object sender, RoutedEventArgs e) => RefreshDrives();
    private void OnCancelScanClick(object sender, RoutedEventArgs e) => CancelScan();

    private void OnGoHomeClick(object sender, RoutedEventArgs e)
    {
        CancelScan();
        RefreshDrives();
        UpdateLastScanCard();
        ShowScreen("home");
    }

    private void ResumeLastScan()
    {
        var target = _currentRoot ?? _scanRoot;
        if (target == null) return;
        SetCurrentRoot(target);
        ShowScreen("results");
    }

    private void OnResumeLastScanClick(object sender, RoutedEventArgs e) => ResumeLastScan();
    private void OnResumeLastScanCardClick(object sender, MouseButtonEventArgs e) => ResumeLastScan();

    private void OnRescanLastScanClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_scanRoot != null) StartScan(_scanRoot.FullPath);
    }

    private void OnClearLastScanClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _scanRoot = null;
        _currentRoot = null;
        _lastScanDate = null;
        Sunburst.RootNode = null;
        UpdateLastScanCard();
        _ = Task.Run(ScanCache.Clear);
    }

    private void OnStepUpClick(object sender, RoutedEventArgs e) => StepUp();

    private void OnRescanClick(object sender, RoutedEventArgs e)
    {
        if (_scanRoot != null) StartScan(_scanRoot.FullPath);
    }

    private void OnRevealCurrentClick(object sender, RoutedEventArgs e)
    {
        if (_currentRoot != null) RevealInExplorer(_currentRoot.FullPath);
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (_currentRoot != null)
        {
            RebuildSidebar(_currentRoot, SearchBox.Text);
        }
    }

    private void OnBarListSearchChanged(object sender, TextChangedEventArgs e)
    {
        BarListSearchPlaceholder.Visibility = string.IsNullOrEmpty(BarListSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (_currentRoot != null)
        {
            RebuildBarList(_currentRoot, BarListSearchBox.Text);
        }
    }

    private void OnSelectSunburstClick(object sender, RoutedEventArgs e) => SetViewMode(VisualizationMode.Sunburst);
    private void OnSelectTreemapClick(object sender, RoutedEventArgs e) => SetViewMode(VisualizationMode.Treemap);
    private void OnSelectBarListClick(object sender, RoutedEventArgs e) => SetViewMode(VisualizationMode.BarList);

    private void OnToggleSidebarClick(object sender, RoutedEventArgs e)
    {
        _settings.IsSidebarVisible = !_settings.IsSidebarVisible;
        _settings.Save();
        ApplyViewModeUI();
    }
}
