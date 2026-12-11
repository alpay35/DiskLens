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
using Microsoft.Win32;

namespace DiskLens;

public partial class MainWindow : Window
{
    private readonly DiskScanner _scanner = new();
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

        UserHomePathText.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Sunburst.HoveredNodeChanged += OnSunburstHoveredChanged;
        Sunburst.DrillDownRequested += DrillInto;
        Sunburst.StepUpRequested += StepUp;

        SetupSpinnerAnimation();
        RefreshDrives();
        LoadCachedScanAsync();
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
        Sunburst.RootNode = node;
        StepUpButton.IsEnabled = node.Parent != null;

        RebuildBreadcrumbs(node);
        RebuildSidebar(node, string.Empty);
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

            // Context menu
            var ctx = new ContextMenu();
            if (child.IsDirectory && child.Children.Count > 0)
            {
                var enterItem = new MenuItem { Header = "Klasörün İçine Gir" };
                enterItem.Click += (_, _) => DrillInto(child);
                ctx.Items.Add(enterItem);
            }
            var revealItem = new MenuItem { Header = "Explorer'da Göster" };
            revealItem.Click += (_, _) => RevealInExplorer(child.FullPath);
            ctx.Items.Add(revealItem);

            var copyItem = new MenuItem { Header = "Yolu Kopyala" };
            copyItem.Click += (_, _) => Clipboard.SetText(child.FullPath);
            ctx.Items.Add(copyItem);
            row.ContextMenu = ctx;

            row.MouseEnter += (_, _) =>
            {
                HighlightSidebarRow(child.Id);
                Sunburst.HoveredNode = child;
                UpdateStatusBar(child);
            };
            row.MouseLeave += (_, _) =>
            {
                HighlightSidebarRow(null);
                Sunburst.HoveredNode = null;
                if (_currentRoot != null) UpdateStatusBar(_currentRoot);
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

    private void OnSunburstHoveredChanged(DiskNode? node)
    {
        HighlightSidebarRow(node?.Id);
        if (node != null)
            UpdateStatusBar(node);
        else if (_currentRoot != null)
            UpdateStatusBar(_currentRoot);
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
}
