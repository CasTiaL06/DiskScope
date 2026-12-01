using System.Diagnostics;

namespace DiskScope.Scanning.Cleanup;

/// <summary>
/// Seçilen dosyaları Geri Dönüşüm Kutusu'na gönderir. KALICI SİLME YAPMAZ.
/// Her dosya gönderilmeden hemen önce güvenlik kurallarından yeniden geçirilir.
/// </summary>
public sealed class CleanupExecutor
{
    public Task<CleanupResult> RunAsync(
        IReadOnlyList<CleanupFile> files,
        CleanupSafetyPolicy policy,
        IFileRecycler recycler,
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(recycler);

        return Task.Run(() => Run(files, policy, recycler, progress, cancellationToken));
    }

    private static CleanupResult Run(
        IReadOnlyList<CleanupFile> files,
        CleanupSafetyPolicy policy,
        IFileRecycler recycler,
        IProgress<CleanupProgress>? progress,
        CancellationToken ct)
    {
        long recycled = 0;
        long recycledBytes = 0;
        long failed = 0;
        long protectedSkipped = 0;
        long missing = 0;
        var declined = false;
        var cancelled = false;
        long processed = 0;
        var lastReport = Stopwatch.GetTimestamp();

        foreach (var file in files)
        {
            if (ct.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            processed++;

            if (Stopwatch.GetTimestamp() - lastReport > Stopwatch.Frequency / 8)
            {
                lastReport = Stopwatch.GetTimestamp();
                progress?.Report(new CleanupProgress(processed, files.Count, file.Path));
            }

            // 1) Güvenlik: yol hâlâ izinli klasörün içinde mi?
            if (!policy.IsAllowedFile(file.Path, file.Root))
            {
                protectedSkipped++;
                continue;
            }

            // 2) Dosya hâlâ var mı, bağlantı veya sistem dosyası değil mi?
            FileAttributes attributes;

            try
            {
                attributes = File.GetAttributes(file.Path);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                missing++;
                continue;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                failed++;
                continue;
            }

            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Directory)) != 0)
            {
                protectedSkipped++;
                continue;
            }

            // 3) Geri Dönüşüm Kutusu'na gönder
            switch (recycler.Recycle(file.Path))
            {
                case RecycleOutcome.Recycled:
                    recycled++;
                    recycledBytes += file.Size;
                    break;

                case RecycleOutcome.Declined:
                    declined = true;
                    break;

                default:
                    failed++;
                    break;
            }

            if (declined)
            {
                break;
            }
        }

        progress?.Report(new CleanupProgress(processed, files.Count, string.Empty));

        return new CleanupResult
        {
            RecycledFiles = recycled,
            RecycledBytes = recycledBytes,
            FailedFiles = failed,
            ProtectedSkipped = protectedSkipped,
            MissingFiles = missing,
            Declined = declined,
            Cancelled = cancelled
        };
    }
}
