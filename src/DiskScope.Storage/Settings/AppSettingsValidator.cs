namespace DiskScope.Storage.Settings;

public static class AppSettingsValidator
{
    private static readonly HashSet<string> SupportedLanguages =
    [
        "tr-TR",
        "en-US"
    ];

    private static readonly HashSet<string> SupportedThemes =
    [
        "System",
        "Light",
        "Dark"
    ];

    public static bool Validate(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var isValid = true;

        if (!SupportedLanguages.Contains(settings.Language))
        {
            settings.Language = "tr-TR";
            isValid = false;
        }

        if (!SupportedThemes.Contains(settings.Theme))
        {
            settings.Theme = "System";
            isValid = false;
        }

        if (settings.LastSelectedDrive is not null &&
            !IsValidDrive(settings.LastSelectedDrive))
        {
            settings.LastSelectedDrive = null;
            isValid = false;
        }

        if (settings.BackgroundMode is not ("Preset" or "Custom"))
        {
            settings.BackgroundMode = "Preset";
            isValid = false;
        }

        if (!BackgroundPresets.IsKnown(settings.BackgroundPreset))
        {
            settings.BackgroundPreset = BackgroundPresets.Default;
            isValid = false;
        }

        if (!ThemePresets.IsKnown(settings.AccentTheme))
        {
            settings.AccentTheme = ThemePresets.Default;
            isValid = false;
        }

        if (settings.ThemeMode is not ("dark" or "light" or "system"))
        {
            settings.ThemeMode = "dark";
            isValid = false;
        }

        var cleanedFavorites = FavoritesLogic.Clean(settings.FavoriteFolders);

        if (settings.FavoriteFolders is null || !cleanedFavorites.SequenceEqual(settings.FavoriteFolders))
        {
            settings.FavoriteFolders = cleanedFavorites;
            isValid = false;
        }

        if (settings.NotifyThresholdPercent is < 50 or > 99)
        {
            settings.NotifyThresholdPercent = 90;
            isValid = false;
        }

        // Özel görsel yalnızca düz bir dosya adı olabilir (klasör gezintisi/yol kabul edilmez).
        if (settings.CustomBackgroundFile is not null &&
            (settings.CustomBackgroundFile.Length == 0 ||
             settings.CustomBackgroundFile != Path.GetFileName(settings.CustomBackgroundFile)))
        {
            settings.CustomBackgroundFile = null;
            isValid = false;
        }

        if (settings.BackgroundMode == "Custom" && settings.CustomBackgroundFile is null)
        {
            settings.BackgroundMode = "Preset";
            isValid = false;
        }

        return isValid;
    }

    private static bool IsValidDrive(string drive)
    {
        return drive.Length == 3 &&
               char.IsAsciiLetter(drive[0]) &&
               drive[1] == ':' &&
               drive[2] == '\\';
    }
}
