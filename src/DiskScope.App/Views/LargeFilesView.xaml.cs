using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using DiskScope.App.Localization;
using DiskScope.App.Services;
using DiskScope.App.Visuals;
using DiskScope.Core.Formatting;
using DiskScope.Scanning;
using Serilog;

namespace DiskScope.App.Views;

public partial class LargeFilesView : UserControl
{
    private const int FileCount = 100;

    private List<LargeFileRow> _all = new();
    private bool _hasResult;

    public LargeFilesView()
    {
        InitializeComponent();

        AppServices.LastResultChanged += async (_, _) => await LoadAsync();
        LocalizationManager.Instance.PropertyChanged += (_, _) => Render();

        Loaded += async (_, _) => await LoadAsync();
    }

    /// <summary>Başka sayfaya geçilmesi istendiğinde tetiklenir ("Overview").</summary>
    public event EventHandler<string>? NavigateRequested;

    private async Task LoadAsync()
    {
        var result = AppServices.LastResult;

        if (result is null)
        {
            _hasResult = false;
            _all = new List<LargeFileRow>();
            Render();
            return;
        }

        try
        {
            // 100 dosyanın bulunması hızlıdır ama büyük ağaçlarda arka planda yapılır.
            var nodes = await Task.Run(() => LargeFileFinder.Find(result, FileCount));

            var largest = nodes.Count > 0 ? nodes[0].Size : 0;

            _all = nodes
                .Select(node =>
                {
                    var path = node.GetFullPath();
                    var extension = Path.GetExtension(node.Name);

                    return new LargeFileRow(
                        node.Name,
                        Path.GetDirectoryName(path) ?? string.Empty,
                        path,
                        SizeFormatter.Format(node.Size),
                        extension.Length > 1 ? extension[1..].ToUpperInvariant() : "—",
                        ExtensionPalette.GetBrush(extension, node.Category),
                        largest > 0 ? node.Size * 100.0 / largest : 0);
                })
                .ToList();

            _hasResult = true;
            Render();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Büyük dosyalar listesi oluşturulamadı.");
        }
    }

    private void Render()
    {
        var query = SearchBox.Text.Trim();

        var rows = string.IsNullOrEmpty(query)
            ? _all
            : _all.Where(row =>
                    row.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || row.Directory.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || row.Extension.Contains(query.TrimStart('.'), StringComparison.OrdinalIgnoreCase))
                .ToList();

        FileList.ItemsSource = rows;

        DescText.Text = Loc.T("LargeFilesDesc");
        SearchBox.IsEnabled = _hasResult;
        CountText.Text = _hasResult ? Loc.F("LargeFilesCount", rows.Count) : string.Empty;

        if (!_hasResult)
        {
            EmptyText.Text = Loc.T("LargeFilesEmpty");
            ChooseDiskButton.Visibility = Visibility.Visible;
            EmptyPanel.Visibility = Visibility.Visible;
        }
        else if (rows.Count == 0)
        {
            EmptyText.Text = Loc.T("LargeFilesNoMatch");
            ChooseDiskButton.Visibility = Visibility.Collapsed;
            EmptyPanel.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Metin kutusu oluşturulurken (InitializeComponent sırasında) da tetiklenebilir.
        if (FileList is not null)
        {
            Render();
        }
    }

    private void OpenLocation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: LargeFileRow row })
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

    private void ChooseDisk_Click(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke(this, "Overview");
}
