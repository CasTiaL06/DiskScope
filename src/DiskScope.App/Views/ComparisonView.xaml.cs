using System.Windows;
using System.Windows.Controls;
using DiskScope.App.Localization;
using DiskScope.Core.Formatting;
using DiskScope.Scanning;
using Microsoft.Win32;
using Serilog;

namespace DiskScope.App.Views;

/// <summary>İki klasörü karşılaştırır: yalnızca birinde olanlar, farklı olanlar ve aynı olanlar. Hiçbir şeyi değiştirmez.</summary>
public partial class ComparisonView : UserControl
{
    private const int MaxRowsShown = 500;

    private enum ResultView
    {
        OnlyA,
        OnlyB,
        Different
    }

    private readonly FolderComparer _comparer = new();

    private CancellationTokenSource? _cts;
    private FolderComparisonResult? _result;
    private string? _pathA;
    private string? _pathB;
    private bool _running;
    private bool _initializing = true;
    private ResultView _view = ResultView.Different;
    private Func<string>? _message;

    public ComparisonView()
    {
        InitializeComponent();

        ViewDifferent.IsChecked = true;
        _initializing = false;

        LocalizationManager.Instance.PropertyChanged += (_, _) => Render();

        Render();
    }

    // ------------------------------------------------------------------
    // Karşılaştırma
    // ------------------------------------------------------------------

    private async Task CompareAsync()
    {
        if (_running || _pathA is null || _pathB is null)
        {
            return;
        }

        _running = true;
        _cts = new CancellationTokenSource();
        CancelButton.IsEnabled = true;
        _result = null;
        _message = () => Loc.T("CmpRunning");

        Render();

        try
        {
            _result = await _comparer.CompareAsync(_pathA, _pathB, VerifyCheck.IsChecked == true, _cts.Token);
            _message = null;
        }
        catch (OperationCanceledException)
        {
            _message = () => Loc.T("CmpCancelled");
        }
        catch (ArgumentException)
        {
            _message = () => Loc.T("CmpSameFolder");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Klasör karşılaştırması başarısız oldu.");

            var text = ex.Message;
            _message = () => Loc.F("CmpFailed", text);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _running = false;

            Render();
        }
    }

    // ------------------------------------------------------------------
    // Görünüm
    // ------------------------------------------------------------------

    private void Render()
    {
        PathAText.Text = _pathA ?? Loc.T("CmpNoFolder");
        PathBText.Text = _pathB ?? Loc.T("CmpNoFolder");

        CompareButton.IsEnabled = !_running && _pathA is not null && _pathB is not null;
        PickAButton.IsEnabled = !_running;
        PickBButton.IsEnabled = !_running;
        VerifyCheck.IsEnabled = !_running;
        CancelButton.Visibility = _running ? Visibility.Visible : Visibility.Collapsed;

        if (_result is not { } result)
        {
            StatusText.Text = _message?.Invoke() ?? Loc.T("CmpIdle");
            SummaryCard.Visibility = Visibility.Collapsed;
            ViewSwitch.Visibility = Visibility.Collapsed;
            ResultList.ItemsSource = null;
            return;
        }

        StatusText.Text = Loc.F("CmpDone", result.Elapsed.TotalSeconds);

        SummaryA.Text = Loc.F("CmpSummaryA", result.FilesA, SizeFormatter.Format(result.BytesA));
        SummaryB.Text = Loc.F("CmpSummaryB", result.FilesB, SizeFormatter.Format(result.BytesB));
        SummarySame.Text = Loc.F("CmpSummarySame", result.IdenticalCount, SizeFormatter.Format(result.IdenticalBytes));
        SummaryNote.Text = result.ContentVerified ? Loc.T("CmpNoteVerified") : Loc.T("CmpNoteUnverified");

        SummaryCard.Visibility = Visibility.Visible;
        ViewSwitch.Visibility = Visibility.Visible;

        ViewOnlyA.Content = Loc.F("CmpOnlyA", result.OnlyInA.Count);
        ViewOnlyB.Content = Loc.F("CmpOnlyB", result.OnlyInB.Count);
        ViewDifferent.Content = Loc.F("CmpDifferent", result.Different.Count);

        ShowRows(result);
    }

    private void ShowRows(FolderComparisonResult result)
    {
        var rows = _view switch
        {
            ResultView.OnlyA => result.OnlyInA
                .Take(MaxRowsShown)
                .Select(file => new CompareRow(file.RelativePath, Loc.T("CmpRowOnlyA"), SizeFormatter.Format(file.Size)))
                .ToList(),

            ResultView.OnlyB => result.OnlyInB
                .Take(MaxRowsShown)
                .Select(file => new CompareRow(file.RelativePath, Loc.T("CmpRowOnlyB"), SizeFormatter.Format(file.Size)))
                .ToList(),

            _ => result.Different
                .Take(MaxRowsShown)
                .Select(file => new CompareRow(
                    file.RelativePath,
                    DifferenceText(file),
                    $"{SizeFormatter.Format(file.SizeA)} → {SizeFormatter.Format(file.SizeB)}"))
                .ToList()
        };

        ResultList.ItemsSource = rows;
    }

    private static string DifferenceText(DifferentFile file) => file.Kind switch
    {
        DifferenceKind.SizeDiffers => Loc.T("CmpKindSize"),
        DifferenceKind.ContentDiffers => Loc.T("CmpKindContent"),
        _ => Loc.T("CmpKindDate")
    };

    // ------------------------------------------------------------------
    // Olaylar
    // ------------------------------------------------------------------

    private void View_Checked(object sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        _view = ViewOnlyA.IsChecked == true ? ResultView.OnlyA
            : ViewOnlyB.IsChecked == true ? ResultView.OnlyB
            : ResultView.Different;

        if (_result is { } result)
        {
            ShowRows(result);
        }
    }

    private string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Multiselect = false };

        return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FolderName : null;
    }

    private void PickA_Click(object sender, RoutedEventArgs e)
    {
        var path = PickFolder();

        if (path is not null)
        {
            _pathA = path;
            ResetResult();
        }
    }

    private void PickB_Click(object sender, RoutedEventArgs e)
    {
        var path = PickFolder();

        if (path is not null)
        {
            _pathB = path;
            ResetResult();
        }
    }

    private void ResetResult()
    {
        _result = null;
        _message = null;
        Render();
    }

    private async void Compare_Click(object sender, RoutedEventArgs e)
    {
        await CompareAsync();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        CancelButton.IsEnabled = false;
        _cts?.Cancel();
    }
}
