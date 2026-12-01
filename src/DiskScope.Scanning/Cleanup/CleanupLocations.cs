namespace DiskScope.Scanning.Cleanup;

/// <summary>Temizlenebilecek bilinen klasörler (yalnızca kullanıcıya ait geçici dosyalar ve önbellekler).</summary>
public static class CleanupLocations
{
    private static readonly string[] ChromiumRoots =
    [
        Path.Combine("Google", "Chrome", "User Data"),
        Path.Combine("Microsoft", "Edge", "User Data"),
        Path.Combine("BraveSoftware", "Brave-Browser", "User Data")
    ];

    private static readonly string[] ChromiumCacheFolders = ["Cache", "Code Cache", "GPUCache"];

    public static IReadOnlyList<CleanupLocation> FromEnvironment()
    {
        var locations = new List<CleanupLocation>();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        void Add(CleanupCategory category, string path, TimeSpan? minAge = null)
        {
            if (Directory.Exists(path))
            {
                locations.Add(new CleanupLocation(category, path, minAge));
            }
        }

        // Kullanıcı geçici klasörü: son 24 saatte değişen dosyalar kullanımda olabilir, dokunulmaz.
        Add(CleanupCategory.UserTemp, Path.GetTempPath().TrimEnd('\\', '/'), TimeSpan.FromDays(1));

        // Tarayıcı önbellekleri
        foreach (var relative in ChromiumRoots)
        {
            foreach (var profile in SafeDirectories(Path.Combine(local, relative)))
            {
                var name = Path.GetFileName(profile);

                if (name == "Default" || name.StartsWith("Profile ", StringComparison.Ordinal))
                {
                    foreach (var cacheFolder in ChromiumCacheFolders)
                    {
                        Add(CleanupCategory.BrowserCache, Path.Combine(profile, cacheFolder));
                    }
                }
            }
        }

        foreach (var profile in SafeDirectories(Path.Combine(local, "Mozilla", "Firefox", "Profiles")))
        {
            Add(CleanupCategory.BrowserCache, Path.Combine(profile, "cache2"));
        }

        // Uygulama ve sistem önbellekleri (kullanıcıya ait; gerektiğinde yeniden oluşturulur)
        Add(CleanupCategory.SystemCache, Path.Combine(local, "D3DSCache"));
        Add(CleanupCategory.SystemCache, Path.Combine(local, "Microsoft", "Windows", "INetCache"));
        Add(CleanupCategory.SystemCache, Path.Combine(local, "CrashDumps"));
        Add(CleanupCategory.SystemCache, Path.Combine(local, "Microsoft", "Windows", "WER"));

        return locations;
    }

    private static IEnumerable<string> SafeDirectories(string path)
    {
        try
        {
            return Directory.Exists(path)
                ? Directory.EnumerateDirectories(path).ToList()
                : Enumerable.Empty<string>();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return Enumerable.Empty<string>();
        }
    }
}
