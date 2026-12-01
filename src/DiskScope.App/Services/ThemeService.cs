using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace DiskScope.App.Services;

/// <summary>
/// Vurgu rengi temalarını (Neon, Turkuaz, Gün Batımı) ve arayüz modunu (Koyu, Açık, Sistem) çalışma anında uygular.
/// Uygulama kaynaklarındaki fırçaların renkleri yerinde değiştirilir; böylece her yer anında güncellenir.
/// </summary>
internal static class ThemeService
{
    private sealed record AccentPalette(Color Primary, Color Secondary, Color Tertiary);

    private sealed record SurfacePalette(
        Color Surface0, Color Surface1, Color Surface2, Color Surface3, Color Surface4,
        Color Border, Color TextPrimary, Color TextSecondary, Color TextDisabled,
        Color Hover, Color Pressed, Color ScrollThumb,
        Color Success, Color Warning, Color Danger,
        Color CardStart, Color CardEnd,
        Color SidebarTop, Color SidebarMiddle, Color SidebarBottom);

    private static readonly Dictionary<string, AccentPalette> Accents = new()
    {
        ["neon"] = new AccentPalette(
            Color.FromRgb(0x4C, 0x8D, 0xFF),
            Color.FromRgb(0x8B, 0x5C, 0xF6),
            Color.FromRgb(0x38, 0xBD, 0xF8)),

        ["aqua"] = new AccentPalette(
            Color.FromRgb(0x14, 0xB8, 0xA6),
            Color.FromRgb(0x3B, 0x82, 0xF6),
            Color.FromRgb(0x22, 0xD3, 0xEE)),

        ["sunset"] = new AccentPalette(
            Color.FromRgb(0xF9, 0x73, 0x16),
            Color.FromRgb(0xEC, 0x48, 0x99),
            Color.FromRgb(0xFB, 0xBF, 0x24))
    };

    private static readonly SurfacePalette Dark = new(
        Rgb(0x0A0D17), Rgb(0x0F1322), Rgb(0x151A2E), Rgb(0x1C2340), Rgb(0x272F52),
        Rgb(0x222A4A), Rgb(0xF2F5FF), Rgb(0xA3ADCB), Rgb(0x626C8E),
        Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF),
        Rgb(0x34D399), Rgb(0xFBBF24), Rgb(0xF87171),
        Rgb(0x141A31), Rgb(0x0E1224),
        Rgb(0x0F1325), Rgb(0x0B0E1B), Rgb(0x120F2B));

    private static readonly SurfacePalette Light = new(
        Rgb(0xF2F4FA), Rgb(0xFFFFFF), Rgb(0xF5F7FC), Rgb(0xE8ECF6), Rgb(0xDCE2F1),
        Rgb(0xD3DAEA), Rgb(0x121829), Rgb(0x4A5575), Rgb(0x8993AE),
        Color.FromArgb(0x14, 0x00, 0x00, 0x00), Color.FromArgb(0x26, 0x00, 0x00, 0x00), Color.FromArgb(0x66, 0x00, 0x00, 0x00),
        Rgb(0x16A34A), Rgb(0xD97706), Rgb(0xDC2626),
        Rgb(0xFFFFFF), Rgb(0xF6F8FD),
        Rgb(0xFFFFFF), Rgb(0xF7F8FC), Rgb(0xEEF0FA));

    /// <summary>Şu an koyu mod mu uygulanıyor?</summary>
    public static bool IsDark { get; private set; } = true;

    /// <summary>Tema veya mod değiştiğinde tetiklenir (elle çizilen kontroller ve başlık çubuğu kendini yeniler).</summary>
    public static event EventHandler? Changed;

    /// <param name="accentId">"neon", "aqua" veya "sunset".</param>
    /// <param name="mode">"dark", "light" veya "system" (Windows'un uygulama modunu izler).</param>
    public static void Apply(string? accentId, string? mode)
    {
        IsDark = ResolveDark(mode);

        var accent = accentId is not null && Accents.TryGetValue(accentId, out var found) ? found : Accents["neon"];
        var surface = IsDark ? Dark : Light;
        var resources = Application.Current.Resources;

        // Vurgu renkleri. Açık modda üçüncül renk (bağlantılar, "Disk" yazısı) okunabilirlik için koyulaştırılır.
        var tertiary = IsDark ? accent.Tertiary : Darken(accent.Tertiary, 0.3);

        SetSolid(resources, "AccentBrush", accent.Primary);
        SetSolid(resources, "AccentPurpleBrush", accent.Secondary);
        SetSolid(resources, "AccentCyanBrush", tertiary);
        SetSolid(resources, "AccentSoftBrush", WithAlpha(accent.Primary, 0x26));

        SetStops(resources, "AccentGradientBrush", accent.Primary, accent.Secondary);
        SetStops(resources, "AccentGradientVerticalBrush", accent.Primary, accent.Secondary);
        SetStops(resources, "NavActiveBrush", WithAlpha(accent.Primary, 0x40), WithAlpha(accent.Secondary, 0x12));

        resources["AccentColor"] = accent.Primary;
        resources["AccentPurpleColor"] = accent.Secondary;
        resources["AccentCyanColor"] = tertiary;

        // Yüzeyler, metin ve kenarlıklar
        SetSolid(resources, "Surface0Brush", surface.Surface0);
        SetSolid(resources, "Surface1Brush", surface.Surface1);
        SetSolid(resources, "Surface2Brush", surface.Surface2);
        SetSolid(resources, "Surface3Brush", surface.Surface3);
        SetSolid(resources, "Surface4Brush", surface.Surface4);
        SetSolid(resources, "BorderBrush", surface.Border);
        SetSolid(resources, "TextPrimaryBrush", surface.TextPrimary);
        SetSolid(resources, "TextSecondaryBrush", surface.TextSecondary);
        SetSolid(resources, "TextDisabledBrush", surface.TextDisabled);
        SetSolid(resources, "HoverBrush", surface.Hover);
        SetSolid(resources, "PressedBrush", surface.Pressed);
        SetSolid(resources, "ScrollThumbBrush", surface.ScrollThumb);
        SetSolid(resources, "SuccessBrush", surface.Success);
        SetSolid(resources, "WarningBrush", surface.Warning);
        SetSolid(resources, "DangerBrush", surface.Danger);

        SetStops(resources, "CardGradientBrush", surface.CardStart, surface.CardEnd);
        SetStops(resources, "SidebarGradientBrush", surface.SidebarTop, surface.SidebarMiddle, surface.SidebarBottom);

        Changed?.Invoke(null, EventArgs.Empty);
    }

    private static bool ResolveDark(string? mode) => mode switch
    {
        "light" => false,
        "system" => !SystemUsesLightTheme(),
        _ => true
    };

    private static bool SystemUsesLightTheme()
    {
        try
        {
            return Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",
                0) is int value && value == 1;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private static Color Darken(Color color, double amount) => Color.FromRgb(
        (byte)(color.R * (1 - amount)),
        (byte)(color.G * (1 - amount)),
        (byte)(color.B * (1 - amount)));

    private static void SetSolid(ResourceDictionary resources, string key, Color color)
    {
        if (resources[key] is SolidColorBrush { IsFrozen: false } brush)
        {
            brush.Color = color;
        }
        else
        {
            resources[key] = new SolidColorBrush(color);
        }
    }

    private static void SetStops(ResourceDictionary resources, string key, params Color[] colors)
    {
        if (resources[key] is LinearGradientBrush { IsFrozen: false } brush && brush.GradientStops.Count >= colors.Length)
        {
            for (var i = 0; i < colors.Length; i++)
            {
                brush.GradientStops[i].Color = colors[i];
            }
        }
    }
}
