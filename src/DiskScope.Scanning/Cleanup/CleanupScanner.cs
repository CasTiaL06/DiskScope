using System.IO.Enumeration;

namespace DiskScope.Scanning.Cleanup;

/// <summary>
/// Temizlenebilecek dosyaları listeler. Hiçbir şey silmez.
/// Yalnızca güvenlik kurallarının izin verdiği klasörlere bakar; bağlantıları (junction/symlink),
/// sistem özniteliğine sahip dosyaları ve yeni (kullanımda olabilecek) dosyaları atlar.
/// </summary>
public sealed class CleanupScanner
{
    private static readonly EnumerationOptions EnumOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false
    };

    public Task<CleanupScanResult> ScanAsync(
        IReadOnlyList<CleanupLocation> locations,
        CleanupSafetyPolicy policy,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(policy);

        return Task.Run(() => Scan(locations, policy, cancellationToken), cancellationToken);
    }

    private static CleanupScanResult Scan(
        IReadOnlyList<CleanupLocation> locations,
        CleanupSafetyPolicy policy,
        CancellationToken ct)
    {
        var files = new Dictionary<CleanupCategory, List<CleanupFile>>();
        var skipped = new Dictionary<CleanupCategory, long>();

        foreach (var category in Enum.GetValues<CleanupCategory>())
        {
            files[category] = new List<CleanupFile>();
            skipped[category] = 0;
        }

        var now = DateTime.UtcNow;

        foreach (var location in locations)
        {
            ct.ThrowIfCancellationRequested();

            // Güvenlik kuralları klasörü onaylamıyorsa hiç bakılmaz.
            if (!policy.IsAllowedRoot(location.Root) || !Directory.Exists(location.Root))
            {
                continue;
            }

            var cutoff = location.MinAge is { } age ? now - age : (DateTime?)null;
            var pending = new Stack<string>();

            pending.Push(location.Root);

            while (pending.Count > 0)
            {
                ct.ThrowIfCancellationRequested();

                var directory = pending.Pop();

                try
                {
                    var entries = new FileSystemEnumerable<EntryData>(
                        directory,
                        static (ref FileSystemEntry entry) => new EntryData(
                            entry.FileName.ToString(),
                            entry.IsDirectory,
                            entry.Length,
                            entry.Attributes,
                            entry.LastWriteTimeUtc.UtcDateTime),
                        EnumOptions);

                    foreach (var entry in entries)
                    {
                        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }

                        var path = Path.Combine(directory, entry.Name);

                        if (entry.IsDirectory)
                        {
                            pending.Push(path);
                            continue;
                        }

                        // Sistem dosyalarına dokunulmaz; yeni dosyalar kullanımda olabilir.
                        if ((entry.Attributes & FileAttributes.System) != 0)
                        {
                            continue;
                        }

                        if (cutoff is { } limit && entry.LastWriteUtc > limit)
                        {
                            continue;
                        }

                        if (!policy.IsAllowedFile(path, location.Root))
                        {
                            continue;
                        }

                        files[location.Category].Add(new CleanupFile(
                            location.Category,
                            location.Root,
                            path,
                            entry.Length,
                            entry.LastWriteUtc));
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    skipped[location.Category]++;
                }
            }
        }

        var categories = Enum.GetValues<CleanupCategory>()
            .Select(category => new CleanupCategoryResult(
                category,
                files[category].OrderByDescending(file => file.Size).ToList(),
                skipped[category]))
            .ToList();

        return new CleanupScanResult(categories, DateTime.UtcNow);
    }

    private readonly record struct EntryData(
        string Name,
        bool IsDirectory,
        long Length,
        FileAttributes Attributes,
        DateTime LastWriteUtc);
}
