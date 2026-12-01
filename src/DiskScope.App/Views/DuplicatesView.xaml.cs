using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using DiskScope.App.Helpers;
using DiskScope.App.Localization;
using DiskScope.App.Services;
using DiskScope.Core.Formatting;
using DiskScope.Scanning;
using Microsoft.Win32;
using Serilog;

namespace DiskScope.App.Views;

public partial class DuplicatesView : UserControl
{
    private const int MaxGroupsShown = 300;
    private const int MaxPathsPerGroup = 8;

    private readonly DuplicateFinder _finder = new();

    private CancellationTokenSource? _cts;
    private DuplicateResult? _result;
    private DuplicateProgress? _lastProgress;
    private string? _path;
    private long _minSize = 1L << 20;
    private bool _isRunning;
    private bool _initializing = true;
    private Func<string>? _message;

    public DuplicatesView()
    {
        InitializeComponent();

        Min1M.IsChecked = true;
        _initializing = false;

        _path = AppServices.LastResult?.RootPath;

        AppServices.LastResultChanged += (_, _) =>
        {
            // Yeni bir analiz yapıldıysa ve henüz klasör seçilmediyse, o klasör önerilir.
            if (!_isRunning && _result is null)
            {
                _path = AppServices.LastResult?.RootPath;
                UpdateUi();
            }
        };

        LocalizationManager.Instance.PropertyChanged += (_, _) =>
        {
            ShowResults();
            UpdateUi();
        };

        UpdateUi();
    }

    // ------------------------------------------------------------------
    // Arama
    // ------------------------------------------------------------------

    private async Task StartAsync()
    {
        if (_isRunning || _path is null)
        {
            return;
        }

        _isRunning = true;
        _cts = new CancellationTokenSource();
        _result = null;
        _lastProgress = null;
        _message = null;

        ShowResults();
        UpdateUi();

        var progress = new Progress<DuplicateProgress>(p =>
        {
            if (_isRunning)
            {
                _lastProgress = p;
                UpdateUi();
            }
        });

        try
        {
            var result = await _finder.FindAsync(
                _path,
                new DuplicateOptions { MinFileSize = _minSize },
                progress,
                _cts.Token);

            _isRunning = false;
            _result = result;
        }
        catch (OperationCanceledException)
        {
            _isRunning = false;
            _message = () => Loc.T("DupCancelled");
        }
        catch (Exception ex)
        {
            _isRunning = false;
            Log.Error(ex, "Yinelenen dosya araması başarısız oldu: {Path}", _path);

            var text = ex.Message;
            _message = () => Loc.F("DupFailed", text);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _isRunning = false;

            ShowResults();
            UpdateUi();
        }
    }

    // ------------------------------------------------------------------
    // Görünüm
    // ------------------------------------------------------------------

    private void UpdateUi()
    {
        PathText.Text = _path ?? Loc.T("DupNoFolder");

        StartButton.IsEnabled = !_isRunning && _path is not null;
        PickButton.IsEnabled = !_isRunning;
        CancelButton.Visibility = _isRunning ? Visibility.Visible : Visibility.Collapsed;
        ExportButton.IsEnabled = !_isRunning && _result is { Groups.Count: > 0 };

        Min256K.IsEnabled = !_isRunning;
        Min1M.IsEnabled = !_isRunning;
        Min10M.IsEnabled = !_isRunning;
        Min100M.IsEnabled = !_isRunning;

        if (_isRunning)
        {
            var progress = _lastProgress;

            if (progress is null)
            {
                StatusText.Text = Loc.T("DupPhaseEnumerating0");
                PhaseBar.Visibility = Visibility.Collapsed;
                return;
            }

            switch (progress.Phase)
            {
                case DuplicatePhase.Enumerating:
                    StatusText.Text = Loc.F("DupPhaseEnumerating", progress.Processed);
                    PhaseBar.Visibility = Visibility.Collapsed;
                    break;

                case DuplicatePhase.PartialHashing:
                    StatusText.Text = Loc.F("DupPhasePartial", progress.Processed, progress.Total);
                    PhaseBar.Value = progress.Total > 0 ? progress.Processed * 100.0 / progress.Total : 0;
                    PhaseBar.Visibility = Visibility.Visible;
                    break;

                default:
                    StatusText.Text = Loc.F(
                        "DupPhaseFull",
                        SizeFormatter.Format(progress.Processed),
                        SizeFormatter.Format(progress.Total));
                    PhaseBar.Value = progress.Total > 0 ? progress.Processed * 100.0 / progress.Total : 0;
                    PhaseBar.Visibility = Visibility.Visible;
                    break;
            }

            return;
        }

        PhaseBar.Visibility = Visibility.Collapsed;

        if (_message is not null)
        {
            StatusText.Text = _message();
        }
        else if (_result is { } result)
        {
            StatusText.Text = result.Groups.Count == 0
                ? Loc.F("DupNone", result.FilesConsidered)
                : Loc.F(
                    "DupSummary",
                    result.Groups.Count,
                    SizeFormatter.Format(result.TotalWastedBytes),
                    result.FilesConsidered)
                  + (result.Groups.Count > MaxGroupsShown ? "  " + Loc.F("DupShowingFirst", MaxGroupsShown) : string.Empty)
                  + (result.SkippedFiles > 0 ? "  " + Loc.F("DupSkipped", result.SkippedFiles) : string.Empty);
        }
        else
        {
            StatusText.Text = Loc.T("DupIdle");
        }
    }

    private void ShowResults()
    {
        if (_result is null)
        {
            GroupList.ItemsSource = null;
            return;
        }

        GroupList.ItemsSource = _result.Groups
            .Take(MaxGroupsShown)
            .Select(group => new DuplicateGroupRow(
                Loc.F("DupGroupTitle", SizeFormatter.Format(group.FileSize), group.Paths.Count),
                Loc.F("DupWasted", SizeFormatter.Format(group.WastedBytes)),
                group.Paths
                    .Take(MaxPathsPerGroup)
                    .Select(path => new DuplicatePathRow(
                        path,
                        Path.GetFileName(path),
                        Path.GetDirectoryName(path) ?? string.Empty))
                    .ToList(),
                group.Paths.Count > MaxPathsPerGroup
                    ? Loc.F("DupMorePaths", group.Paths.Count - MaxPathsPerGroup)
                    : string.Empty))
            .ToList();
    }

    // ------------------------------------------------------------------
    // Olaylar
    // ------------------------------------------------------------------

    private void MinSize_Checked(object sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        _minSize = Min256K.IsChecked == true ? 256L * 1024
            : Min10M.IsChecked == true ? 10L * 1024 * 1024
            : Min100M.IsChecked == true ? 100L * 1024 * 1024
            : 1024L * 1024;
    }

    private void PickButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Multiselect = false };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            _path = dialog.FolderName;
            _result = null;
            _message = null;

            ShowResults();
            UpdateUi();
        }
    }

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        await StartAsync();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        CancelButton.IsEnabled = false;
        _cts?.Cancel();
    }

    private void OpenLocation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DuplicatePathRow row })
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{row.FullPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Explorer açılamadı.");
        }
    }

    private async void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        if (_result is not { } result)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            FileName = $"NexDisk-duplicates-{DateTime.Now:yyyyMMdd}.csv",
            Filter = "CSV (*.csv)|*.csv",
            DefaultExt = "csv",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        try
        {
            var csv = await Task.Run(() => ScanReport.DuplicatesToCsv(result));

            await File.WriteAllTextAsync(dialog.FileName, csv, new UTF8Encoding(true));

            MessageBox.Show(
                Loc.F("ExportDone", dialog.FileName),
                Loc.T("DupExport"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Yinelenen dosya raporu kaydedilemedi.");

            MessageBox.Show(
                Loc.F("ExportFailed", ex.Message),
                Loc.T("DupExport"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}
