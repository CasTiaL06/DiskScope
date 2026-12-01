using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DiskScope.App.Localization;
using DiskScope.App.Services;
using DiskScope.Core.Formatting;
using DiskScope.Scanning;
using Serilog;

namespace DiskScope.App.Views;

/// <summary>
/// Ctrl+K komut paleti: sayfalara geçiş, klasör analizi başlatma ve (son analizde) klasör/dosya arama.
/// </summary>
public partial class CommandPalette : UserControl
{
    private CancellationTokenSource? _searchCts;

    public CommandPalette()
    {
        InitializeComponent();

        LocalizationManager.Instance.PropertyChanged += (_, _) =>
        {
            if (Visibility == Visibility.Visible)
            {
                Refresh();
            }
        };
    }

    /// <summary>Bir sayfaya geçilmesi istendi ("Overview", "Analyzer", ...).</summary>
    public event EventHandler<string>? PageRequested;

    /// <summary>Son analizde bulunan bir klasör/dosya seçildi.</summary>
    public event EventHandler<ScanNode>? NodeRequested;

    /// <summary>Bir favori klasör seçildi (analiz başlatılır).</summary>
    public event EventHandler<string>? FavoriteRequested;

    /// <summary>"Klasör analiz et" eylemi seçildi.</summary>
    public event EventHandler? PickFolderRequested;

    public bool IsOpen => Visibility == Visibility.Visible;

    public void Open()
    {
        Visibility = Visibility.Visible;
        Input.Text = string.Empty;

        Refresh();

        // Açılış animasyonu: hafifçe aşağı kayarak belirir.
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-10, 0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });

        Input.Focus();
    }

    public void Close()
    {
        _searchCts?.Cancel();
        Visibility = Visibility.Collapsed;
    }

    // ------------------------------------------------------------------
    // Sonuçlar
    // ------------------------------------------------------------------

    private void Refresh()
    {
        var query = Input.Text.Trim();

        Show(BuildStaticItems(query), Array.Empty<ScanNode>());

        _searchCts?.Cancel();

        var result = AppServices.LastResult;

        if (result is not null && query.Length >= 2)
        {
            _ = SearchAsync(result, query);
        }
    }

    private IEnumerable<PaletteItem> BuildStaticItems(string query)
    {
        var items = new List<PaletteItem>
        {
            Page("NavigationOverview", "Overview", "\uE80F"),
            Page("NavigationAnalyzer", "Analyzer", "\uE721"),
            Page("NavigationHealth", "Health", "\u271A"),
            Page("NavigationHistory", "History", "\uE81C"),
            Page("NavigationLargeFiles", "LargeFiles", "\uE8A5"),
            Page("NavigationDuplicates", "Duplicates", "\uE8C8"),
            Page("NavigationCleanup", "Cleanup", "\uE74D"),
            Page("NavigationCompare", "Compare", "\u21C4"),
            Page("NavigationSettings", "Settings", "\uE713"),
            Page("NavigationAbout", "About", "\uE946"),
            new(Loc.T("PaletteActionPickFolder"), Loc.T("PaletteAction"), "\uE8B7", "action", "PickFolder")
        };

        foreach (var favorite in AppServices.Settings.FavoriteFolders)
        {
            var name = Path.GetFileName(favorite.TrimEnd('\\', '/'));

            items.Add(new PaletteItem(
                string.IsNullOrEmpty(name) ? favorite : name,
                $"{Loc.T("PaletteFavorite")} · {favorite}",
                "\u2605",
                "favorite",
                favorite));
        }

        return string.IsNullOrEmpty(query)
            ? items
            : items.Where(item =>
                item.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (item.Kind == "favorite" && item.Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase)));
    }

    private static PaletteItem Page(string titleKey, string page, string glyph) =>
        new(Loc.T(titleKey), Loc.T("PalettePage"), glyph, "page", page);

    private async Task SearchAsync(ScanResult result, string query)
    {
        var cts = new CancellationTokenSource();
        _searchCts = cts;

        try
        {
            var nodes = await Task.Run(() => ScanSearch.Find(result, query, 25, cts.Token), cts.Token);

            if (cts.IsCancellationRequested || !IsOpen)
            {
                return;
            }

            Show(BuildStaticItems(query), nodes);
        }
        catch (OperationCanceledException)
        {
            // Yeni bir tuşa basıldı; eski arama bırakıldı.
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Palet araması başarısız oldu.");
        }
    }

    private void Show(IEnumerable<PaletteItem> staticItems, IReadOnlyList<ScanNode> nodes)
    {
        var items = staticItems.ToList();

        foreach (var node in nodes)
        {
            var path = node.GetFullPath();

            items.Add(new PaletteItem(
                node.Name,
                $"{(node.IsDirectory ? Loc.T("PaletteFolder") : Loc.T("PaletteFile"))} · {SizeFormatter.Format(node.Size)} · {path}",
                node.IsDirectory ? "\uE8B7" : "\uE8A5",
                "node",
                node));
        }

        Results.ItemsSource = items;
        Results.SelectedIndex = items.Count > 0 ? 0 : -1;

        EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Results.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    // ------------------------------------------------------------------
    // Klavye ve fare
    // ------------------------------------------------------------------

    private void Input_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (IsOpen)
        {
            Refresh();
        }
    }

    private void Input_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;

            case Key.Down:
                MoveSelection(1);
                e.Handled = true;
                break;

            case Key.Up:
                MoveSelection(-1);
                e.Handled = true;
                break;

            case Key.Enter:
                if (Results.SelectedItem is PaletteItem item)
                {
                    Execute(item);
                }

                e.Handled = true;
                break;
        }
    }

    private void MoveSelection(int delta)
    {
        if (Results.Items.Count == 0)
        {
            return;
        }

        var next = Math.Clamp(Results.SelectedIndex + delta, 0, Results.Items.Count - 1);

        Results.SelectedIndex = next;
        Results.ScrollIntoView(Results.SelectedItem);
    }

    private void Results_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(Results, source) is ListBoxItem { DataContext: PaletteItem item })
        {
            Execute(item);
        }
    }

    private void Backdrop_MouseDown(object sender, MouseButtonEventArgs e) => Close();

    private void Execute(PaletteItem item)
    {
        Close();

        switch (item.Kind)
        {
            case "page":
                PageRequested?.Invoke(this, (string)item.Payload);
                break;

            case "action":
                PickFolderRequested?.Invoke(this, EventArgs.Empty);
                break;

            case "favorite":
                FavoriteRequested?.Invoke(this, (string)item.Payload);
                break;

            case "node":
                NodeRequested?.Invoke(this, (ScanNode)item.Payload);
                break;
        }
    }
}
