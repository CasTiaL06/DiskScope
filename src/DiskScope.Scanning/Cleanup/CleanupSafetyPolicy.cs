namespace DiskScope.Scanning.Cleanup;

/// <summary>
/// Temizleme güvenlik kuralları. Bir klasör yalnızca şu koşulların HEPSİ sağlanırsa temizlenebilir:
/// kullanıcı profilinin içinde olmalı, disk kökü olmamalı, Windows/Program Files/Belgelerim/İndirilenler
/// gibi korunan klasörlerin içinde (veya onları içeren) olmamalı ve adı geçici dosya/önbellek klasörüne benzemeli.
/// Bir dosya yalnızca izinli bir klasörün içindeyse silinebilir.
/// </summary>
public sealed class CleanupSafetyPolicy
{
    private readonly string _allowedBase;
    private readonly List<string> _protectedRoots;

    public CleanupSafetyPolicy(string allowedBase, IEnumerable<string> protectedRoots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(allowedBase);
        ArgumentNullException.ThrowIfNull(protectedRoots);

        _allowedBase = Normalize(allowedBase);

        _protectedRoots = protectedRoots
            .Select(TryNormalize)
            .Where(path => path is not null)
            .Select(path => path!)
            .ToList();
    }

    /// <summary>Gerçek Windows ortamı için kurallar.</summary>
    public static CleanupSafetyPolicy FromEnvironment()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var protectedRoots = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.SystemDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Path.Combine(profile, "Downloads"),
            Environment.GetEnvironmentVariable("OneDrive") ?? string.Empty,
            Environment.GetEnvironmentVariable("OneDriveConsumer") ?? string.Empty,
            Environment.GetEnvironmentVariable("OneDriveCommercial") ?? string.Empty
        };

        return new CleanupSafetyPolicy(profile, protectedRoots);
    }

    /// <summary>Bu klasörün içindeki dosyalar temizleme adayı olabilir mi?</summary>
    public bool IsAllowedRoot(string root)
    {
        string full;

        try
        {
            full = Normalize(root);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (IsDriveRoot(full) || !IsStrictlyUnder(full, _allowedBase))
        {
            return false;
        }

        foreach (var protectedRoot in _protectedRoots)
        {
            // Korunan bir klasörün içinde ya da onu içeriyor: kesinlikle yasak.
            if (IsSameOrUnder(full, protectedRoot) || IsStrictlyUnder(protectedRoot, full))
            {
                return false;
            }
        }

        return IsAllowedName(Path.GetFileName(full));
    }

    /// <summary>Bu dosya, verilen izinli klasörün içinde mi (ve klasörün kendisi izinli mi)?</summary>
    public bool IsAllowedFile(string filePath, string root)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !IsAllowedRoot(root))
        {
            return false;
        }

        try
        {
            return IsStrictlyUnder(Normalize(filePath), Normalize(root));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>Geçici dosya veya önbellek klasörüne benzeyen adlar.</summary>
    public static bool IsAllowedName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var lower = name.ToLowerInvariant();

        return lower.Contains("cache")
               || lower.Contains("temp")
               || lower.Contains("tmp")
               || lower is "crashdumps" or "wer";
    }

    /// <summary>Geçersiz/boş yollar korunan listeye eklenmez (örneğin tanımsız ortam değişkenleri).</summary>
    private static string? TryNormalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Normalize(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string Normalize(string path) =>
        Path.GetFullPath(path).TrimEnd('\\', '/');

    private static bool IsDriveRoot(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath)?.TrimEnd('\\', '/');

        return string.IsNullOrEmpty(root) || string.Equals(root, fullPath, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsStrictlyUnder(string path, string root) =>
        path.Length > root.Length
        && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
        && path[root.Length] is '\\' or '/';

    private static bool IsSameOrUnder(string path, string root) =>
        string.Equals(path, root, StringComparison.OrdinalIgnoreCase) || IsStrictlyUnder(path, root);
}
