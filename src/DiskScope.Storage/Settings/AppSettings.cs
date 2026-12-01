namespace DiskScope.Storage.Settings;

public sealed class AppSettings
{
    public string Language { get; set; } = "tr-TR";

    public string Theme { get; set; } = "System";

    public string? LastSelectedDrive { get; set; }

    /// <summary>"Preset" (hazır görsel) veya "Custom" (kullanıcının kendi görseli).</summary>
    public string BackgroundMode { get; set; } = "Preset";

    public string BackgroundPreset { get; set; } = "neon-platter";

    /// <summary>Vurgu rengi teması: "neon", "aqua" veya "sunset".</summary>
    public string AccentTheme { get; set; } = "neon";

    /// <summary>Arayüz modu: "dark" (koyu), "light" (açık) veya "system" (Windows ayarını izler).</summary>
    public string ThemeMode { get; set; } = "dark";

    /// <summary>Sık kullanılan klasörler (en fazla 20).</summary>
    public List<string> FavoriteFolders { get; set; } = new();

    /// <summary>Disk doluluk uyarısı açık mı?</summary>
    public bool NotificationsEnabled { get; set; } = true;

    /// <summary>Bu yüzdeye ulaşan (veya aşan) disk için uyarı gösterilir (50-99).</summary>
    public int NotifyThresholdPercent { get; set; } = 90;

    /// <summary>Kullanıcının yüklediği görselin Data\Backgrounds klasöründeki dosya adı (yol değil).</summary>
    public string? CustomBackgroundFile { get; set; }
}
