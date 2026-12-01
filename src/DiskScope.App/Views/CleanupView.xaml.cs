using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using DiskScope.App.Localization;
using DiskScope.Core.Formatting;
using DiskScope.Scanning.Cleanup;
using Serilog;

namespace DiskScope.App.Views;

/// <summary>
/// Temizlik Merkezi: yalnızca geçici dosyalar ve önbellekler. Hiçbir şey kalıcı silinmez;
/// dosyalar yalnızca kullanıcı onayıyla Geri Dönüşüm Kutusu'na gönderilir.
/// </summary>
public partial class CleanupView : UserControl
{
    private const int MaxPreviewFiles = 30;

    private readonly CleanupScanner _scanner = new();
    private readonly CleanupExecutor _executor = new();
    private readonly IFileRecycler _recycler = new ShellFileRecycler();
    private readonly CleanupSafetyPolicy _policy = CleanupSafetyPolicy.FromEnvironment();

    private List<CleanupCategoryRow> _rows = new();
    private CancellationTokenSource? _cts;
    private bool _busy;
    private Func<string>? _statusProvider;

    public CleanupView()
    {
        InitializeComponent();

        LocalizationManager.Instance.PropertyChanged += (_, _) =>
        {
            RebuildRows();
            UpdateSelection();
            StatusText.Text = _statusProvider?.Invoke() ?? string.Empty;
        };
    }

    // ------------------------------------------------------------------
    // Tarama
    // ------------------------------------------------------------------

    private CleanupScanResult? _scan;

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        ResultCard.Visibility = Visibility.Collapsed;

        await ScanAsync();
    }

    private async Task ScanAsync()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        ScanButton.IsEnabled = false;

        _statusProvider = () => Loc.T("CleanScanning");
        StatusText.Text = _statusProvider();

        try
        {
            var locations = CleanupLocations.FromEnvironment();

            _scan = await _scanner.ScanAsync(locations, _policy);

            RebuildRows();

            _statusProvider = () => _scan is null
                ? string.Empty
                : Loc.F("CleanFound", _scan.Categories.Sum(c => c.Files.Count), SizeFormatter.Format(_scan.TotalBytes));
            StatusText.Text = _statusProvider();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Temizlik taraması başarısız oldu.");

            var message = ex.Message;
            _statusProvider = () => Loc.F("CleanScanFailed", message);
            StatusText.Text = _statusProvider();
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = true;
            UpdateSelection();
        }
    }

    private void RebuildRows()
    {
        if (_scan is null)
        {
            CategoryList.ItemsSource = null;
            ActionCard.Visibility = Visibility.Collapsed;
            return;
        }

        // Seçim durumu dil değişiminde korunur.
        var previous = _rows.ToDictionary(row => row.Result.Category, row => (row.IsSelected, row.IsExpanded));

        _rows = _scan.Categories
            .Select(category =>
            {
                var preview = category.Files
                    .Take(MaxPreviewFiles)
                    .Select(file => new CleanupFilePreview(
                        Path.GetFileName(file.Path),
                        Path.GetDirectoryName(file.Path) ?? string.Empty,
                        SizeFormatter.Format(file.Size)))
                    .ToList();

                var row = new CleanupCategoryRow(
                    category,
                    Loc.T("CleanupCat" + category.Category),
                    Loc.T("CleanupCatDesc" + category.Category),
                    Loc.F("CleanCount", category.Files.Count),
                    SizeFormatter.Format(category.TotalBytes),
                    preview,
                    category.Files.Count > MaxPreviewFiles
                        ? Loc.F("CleanMoreFiles", category.Files.Count - MaxPreviewFiles)
                        : string.Empty);

                if (previous.TryGetValue(category.Category, out var state) && category.Files.Count > 0)
                {
                    row.IsSelected = state.IsSelected;
                    row.IsExpanded = state.IsExpanded;
                }

                return row;
            })
            .ToList();

        CategoryList.ItemsSource = _rows;
        ActionCard.Visibility = Visibility.Visible;
    }

    // ------------------------------------------------------------------
    // Seçim
    // ------------------------------------------------------------------

    private IEnumerable<CleanupFile> SelectedFiles() =>
        _rows.Where(row => row.IsSelected && row.HasFiles).SelectMany(row => row.Result.Files);

    private void UpdateSelection()
    {
        var files = SelectedFiles().ToList();
        var bytes = files.Sum(file => file.Size);

        SelectionText.Text = Loc.F("CleanSelected", files.Count, SizeFormatter.Format(bytes));
        CleanButton.IsEnabled = !_busy && files.Count > 0;
    }

    private void Selection_Changed(object sender, RoutedEventArgs e) => UpdateSelection();

    private void ToggleFiles_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CleanupCategoryRow row })
        {
            row.IsExpanded = !row.IsExpanded;
        }
    }

    // ------------------------------------------------------------------
    // Temizleme (yalnızca onayla, yalnızca Geri Dönüşüm Kutusu'na)
    // ------------------------------------------------------------------

    private async void CleanButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var files = SelectedFiles().ToList();

        if (files.Count == 0)
        {
            return;
        }

        if (!Confirm(files))
        {
            return;
        }

        _busy = true;
        _cts = new CancellationTokenSource();

        ScanButton.IsEnabled = false;
        CleanButton.IsEnabled = false;
        StopButton.IsEnabled = true;
        StopButton.Visibility = Visibility.Visible;
        CleanBar.Visibility = Visibility.Visible;
        CleanBar.Value = 0;
        ResultCard.Visibility = Visibility.Collapsed;

        var progress = new Progress<CleanupProgress>(p =>
        {
            CleanBar.Value = p.Total > 0 ? p.Processed * 100.0 / p.Total : 0;
            StatusText.Text = Loc.F("CleanProgress", p.Processed, p.Total);
        });

        CleanupResult? result = null;

        try
        {
            result = await _executor.RunAsync(files, _policy, _recycler, progress, _cts.Token);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Temizleme sırasında beklenmeyen hata.");

            MessageBox.Show(
                Loc.F("CleanFailed", ex.Message),
                Loc.T("NavigationCleanup"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _busy = false;

            StopButton.Visibility = Visibility.Collapsed;
            CleanBar.Visibility = Visibility.Collapsed;
            ScanButton.IsEnabled = true;
        }

        if (result is not null)
        {
            ShowResult(result);
        }

        // Liste güncel kalsın: kutuya gönderilen dosyalar artık listede görünmemeli.
        await ScanAsync();
    }

    /// <summary>Silmeden önce ne yapılacağını açıkça gösterir ve onay ister. Varsayılan cevap "Hayır"dır.</summary>
    private bool Confirm(IReadOnlyList<CleanupFile> files)
    {
        var text = new StringBuilder();

        text.AppendLine(Loc.F("CleanConfirmBody", files.Count, SizeFormatter.Format(files.Sum(file => file.Size))));
        text.AppendLine();

        foreach (var row in _rows.Where(row => row.IsSelected && row.HasFiles))
        {
            text.AppendLine($"• {row.Name}: {row.CountText} · {row.SizeText}");
        }

        text.AppendLine();
        text.AppendLine(Loc.T("CleanConfirmNote"));

        return MessageBox.Show(
            text.ToString(),
            Loc.T("CleanRun"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private void ShowResult(CleanupResult result)
    {
        var text = new StringBuilder();

        text.Append(Loc.F("CleanResult", result.RecycledFiles, SizeFormatter.Format(result.RecycledBytes)));

        if (result.FailedFiles > 0)
        {
            text.Append("  ").Append(Loc.F("CleanResultFailed", result.FailedFiles));
        }

        if (result.ProtectedSkipped > 0)
        {
            text.Append("  ").Append(Loc.F("CleanResultProtected", result.ProtectedSkipped));
        }

        if (result.Declined)
        {
            text.Append("  ").Append(Loc.T("CleanResultDeclined"));
        }

        if (result.Cancelled)
        {
            text.Append("  ").Append(Loc.T("CleanResultCancelled"));
        }

        text.AppendLine().AppendLine().Append(Loc.T("CleanEmptyBinHint"));

        ResultText.Text = text.ToString();
        ResultCard.Visibility = Visibility.Visible;
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        StopButton.IsEnabled = false;
        _cts?.Cancel();
    }

    private void OpenRecycleBin_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Geri Dönüşüm Kutusu açılamadı.");
        }
    }
}
