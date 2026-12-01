using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DiskScope.App.Helpers;
using DiskScope.App.Localization;
using DiskScope.App.Services;
using DiskScope.App.Views;
using DiskScope.Core.Formatting;
using DiskScope.Scanning;
using Serilog;

namespace DiskScope.App;

public partial class MainWindow : Window
{
    private readonly Dictionary<RadioButton, FrameworkElement> _pages;

    // Disk doluluk uyarıları
    private readonly DiskScanner _alertScanner = new();
    private readonly DispatcherTimer _alertTimer = new() { Interval = TimeSpan.FromMinutes(10) };
    private readonly HashSet<string> _dismissedAlerts = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<DiskUsageAlert> _alerts = Array.Empty<DiskUsageAlert>();

    public MainWindow()
    {
        InitializeComponent();

        _pages = new Dictionary<RadioButton, FrameworkElement>
        {
            [NavOverview] = Overview,
            [NavAnalyzer] = Analyzer,
            [NavHealth] = Health,
            [NavLargeFiles] = LargeFiles,
            [NavDuplicates] = Duplicates,
            [NavCleanup] = Cleanup,
            [NavCompare] = Compare,
            [NavHistory] = History,
            [NavSettings] = Settings,
            [NavAbout] = About
        };

        SourceInitialized += (_, _) => DarkTitleBar.Apply(this, ThemeService.IsDark);
        ThemeService.Changed += (_, _) => DarkTitleBar.Apply(this, ThemeService.IsDark);

        Overview.AnalyzeRequested += async (_, e) => await AnalyzeAsync(e.Path, e.ExpectedBytes);
        History.AnalyzeRequested += async (_, e) => await AnalyzeAsync(e.Path, e.ExpectedBytes);
        Overview.NavigateRequested += (_, page) => Navigate(page);
        Analyzer.ChooseDiskRequested += (_, _) => Navigate("Overview");
        LargeFiles.NavigateRequested += (_, page) => Navigate(page);

        Palette.PageRequested += (_, page) => Navigate(page);
        Palette.PickFolderRequested += async (_, _) => await PickFolderAsync();
        Palette.FavoriteRequested += async (_, path) => await AnalyzeAsync(path, DriveHelper.GetUsedBytesIfRoot(path));
        Palette.NodeRequested += (_, node) =>
        {
            Navigate("Analyzer");
            Analyzer.Reveal(node);
        };

        // Disk doluluk uyarıları: açılışta, ayar değişince ve 10 dakikada bir kontrol edilir.
        _alertTimer.Tick += async (_, _) => await CheckAlertsAsync();
        _alertTimer.Start();

        AppServices.NotificationSettingsChanged += async (_, _) =>
        {
            _dismissedAlerts.Clear();
            await CheckAlertsAsync();
        };

        LocalizationManager.Instance.PropertyChanged += (_, _) => ShowAlerts(_alerts);

        Loaded += async (_, _) =>
        {
            await Task.Delay(2500);
            await CheckAlertsAsync();
        };

        // Olay bağlantıları hazır olduktan sonra ilk sayfayı seç.
        NavOverview.IsChecked = true;
    }

    private void Navigate(string page)
    {
        var target = page switch
        {
            "Analyzer" => NavAnalyzer,
            "Health" => NavHealth,
            "LargeFiles" => NavLargeFiles,
            "Duplicates" => NavDuplicates,
            "Cleanup" => NavCleanup,
            "Compare" => NavCompare,
            "History" => NavHistory,
            "Settings" => NavSettings,
            "About" => NavAbout,
            _ => NavOverview
        };

        target.IsChecked = true;
    }

    // ------------------------------------------------------------------
    // Disk doluluk uyarısı (uygulama açıkken)
    // ------------------------------------------------------------------

    private async Task CheckAlertsAsync()
    {
        try
        {
            if (!AppServices.Settings.NotificationsEnabled)
            {
                ShowAlerts(Array.Empty<DiskUsageAlert>());
                return;
            }

            var disks = await Task.Run(() => _alertScanner.GetDisks());

            var alerts = DiskUsageAlerts
                .Find(disks, AppServices.Settings.NotifyThresholdPercent)
                .Where(alert => !_dismissedAlerts.Contains(alert.DriveLetter))
                .ToList();

            ShowAlerts(alerts);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Disk doluluk kontrolü başarısız oldu.");
        }
    }

    private void ShowAlerts(IReadOnlyList<DiskUsageAlert> alerts)
    {
        _alerts = alerts;

        if (alerts.Count == 0)
        {
            AlertBanner.Visibility = Visibility.Collapsed;
            return;
        }

        AlertText.Text = alerts.Count == 1
            ? Loc.F("AlertOne", alerts[0].DriveLetter, alerts[0].UsedPercent, SizeFormatter.Format(alerts[0].FreeBytes))
            : Loc.F(
                "AlertMany",
                string.Join(", ", alerts.Select(alert => Loc.F("AlertItem", alert.DriveLetter, alert.UsedPercent))));

        AlertBanner.Visibility = Visibility.Visible;
    }

    private async void AlertAnalyze_Click(object sender, RoutedEventArgs e)
    {
        if (_alerts.Count > 0)
        {
            var drive = _alerts[0].DriveLetter;

            await AnalyzeAsync(drive, DriveHelper.GetUsedBytesIfRoot(drive));
        }
    }

    private void AlertDismiss_Click(object sender, RoutedEventArgs e)
    {
        foreach (var alert in _alerts)
        {
            _dismissedAlerts.Add(alert.DriveLetter);
        }

        AlertBanner.Visibility = Visibility.Collapsed;
    }

    private void SearchPill_Click(object sender, RoutedEventArgs e) => Palette.Open();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (Palette.IsOpen)
            {
                Palette.Close();
            }
            else
            {
                Palette.Open();
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape && Palette.IsOpen)
        {
            Palette.Close();
            e.Handled = true;
        }
    }

    private async Task PickFolderAsync()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Multiselect = false };

        if (dialog.ShowDialog(this) == true)
        {
            await AnalyzeAsync(dialog.FolderName, DriveHelper.GetUsedBytesIfRoot(dialog.FolderName));
        }
    }

    private async Task AnalyzeAsync(string path, long? expectedBytes)
    {
        try
        {
            Navigate("Analyzer");

            await Analyzer.StartScanAsync(path, expectedBytes);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Analiz başlatılamadı: {Path}", path);
        }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        foreach (var (button, page) in _pages)
        {
            Show(page, button.IsChecked == true);
        }
    }

    /// <summary>Sayfayı gösterir/gizler; yeni açılan sayfa yumuşakça belirir.</summary>
    private static void Show(FrameworkElement page, bool visible)
    {
        if (!visible)
        {
            page.Visibility = Visibility.Collapsed;
            return;
        }

        if (page.Visibility == Visibility.Visible)
        {
            return;
        }

        page.Visibility = Visibility.Visible;

        var slide = new TranslateTransform(0, 14);
        page.RenderTransform = slide;

        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));

        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(340))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }
}
