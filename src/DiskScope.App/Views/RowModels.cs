using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using DiskScope.Scanning.Cleanup;

namespace DiskScope.App.Views;

/// <summary>Genel Bakış: kategori dağılımı satırı.</summary>
internal sealed record LegendRow(Brush Brush, string Name, string SizeText, string PercentText);

/// <summary>Genel Bakış: en çok yer kaplayan klasör satırı.</summary>
internal sealed record TopFolderRow(string Name, string SizeText, double Percent);

/// <summary>Son analizler / geçmiş satırı.</summary>
internal sealed record ScanRow(string Path, string Title, string WhenText, string SizeText, string DetailText);

/// <summary>Disk sağlığı sayfası satırı.</summary>
internal sealed record HealthRow(
    string Name,
    string MediaText,
    string StatusText,
    Brush StatusBrush,
    Brush StatusBackground,
    string Glyph,
    string TemperatureText,
    string HoursText,
    string SizeText);

/// <summary>Ayarlar: arka plan seçeneği kartı.</summary>
internal sealed record BackgroundOption(string Id, string DisplayName, ImageSource? Preview, bool IsSelected);

/// <summary>Analiz ekranındaki bir ipucu satırı.</summary>
internal sealed record InsightRow(string Text);

/// <summary>Büyük Dosyalar sayfası satırı.</summary>
internal sealed record LargeFileRow(
    string Name,
    string Directory,
    string FullPath,
    string SizeText,
    string Extension,
    Brush Brush,
    double Percent);

/// <summary>Ctrl+K komut paleti satırı. Payload: sayfa anahtarı (string), eylem anahtarı (string) veya ScanNode.</summary>
internal sealed record PaletteItem(string Title, string Subtitle, string Glyph, string Kind, object Payload);

/// <summary>Yinelenen dosya grubundaki bir dosya.</summary>
internal sealed record DuplicatePathRow(string FullPath, string FileName, string Directory);

/// <summary>Yinelenen dosya grubu kartı.</summary>
internal sealed record DuplicateGroupRow(
    string Title,
    string WastedText,
    IReadOnlyList<DuplicatePathRow> Paths,
    string MoreText);

/// <summary>Temizlik Merkezi: bir dosyanın önizleme satırı.</summary>
internal sealed record CleanupFilePreview(string FileName, string Directory, string SizeText);

/// <summary>Temizlik Merkezi: bir temizlik kategorisi (işaretlenebilir ve açılıp kapanabilir).</summary>
internal sealed class CleanupCategoryRow : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isExpanded;

    public CleanupCategoryRow(
        CleanupCategoryResult result,
        string name,
        string description,
        string countText,
        string sizeText,
        IReadOnlyList<CleanupFilePreview> preview,
        string moreText)
    {
        Result = result;
        Name = name;
        Description = description;
        CountText = countText;
        SizeText = sizeText;
        Preview = preview;
        MoreText = moreText;

        // Dosya varsa varsayılan olarak seçilidir; kullanıcı istediğini kaldırabilir.
        _isSelected = result.Files.Count > 0;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public CleanupCategoryResult Result { get; }

    public string Name { get; }

    public string Description { get; }

    public string CountText { get; }

    public string SizeText { get; }

    public IReadOnlyList<CleanupFilePreview> Preview { get; }

    public string MoreText { get; }

    public bool HasFiles => Result.Files.Count > 0;

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    private void Set(ref bool field, bool value, [CallerMemberName] string? name = null)
    {
        if (field == value)
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>Favori klasör çipi.</summary>
internal sealed record FavoriteRow(string Path, string Name);

/// <summary>Klasör karşılaştırma sonuç satırı.</summary>
internal sealed record CompareRow(string Path, string Detail, string SizeText);
