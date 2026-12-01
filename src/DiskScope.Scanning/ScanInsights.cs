namespace DiskScope.Scanning;

public enum InsightKind
{
    Hibernation,
    PageFile,
    LargestFile,
    DominantCategory,
    TopFoldersShare,
    SkippedItems
}

/// <summary>
/// Analiz sonucundan çıkan bir ipucu. Metni arayüz üretir (yerelleştirme için).
/// Subject: ilgili ad (dosya adı, kategori adı, klasör adları); Bytes: boyut (veya öğe sayısı); Percent: toplam içindeki pay.
/// </summary>
public sealed record ScanInsight(InsightKind Kind, string Subject, long Bytes, double Percent);

/// <summary>
/// Gerçek tarama verisinden ipuçları üretir. Hiçbir dosyaya dokunmaz, yalnızca bilgi verir.
/// </summary>
public static class ScanInsights
{
    public const long DefaultBigFileThreshold = 1L << 30; // 1 GiB

    public static IReadOnlyList<ScanInsight> Create(
        ScanResult result,
        int max = 4,
        long bigFileThreshold = DefaultBigFileThreshold)
    {
        ArgumentNullException.ThrowIfNull(result);

        var insights = new List<ScanInsight>();
        var total = result.TotalSize;

        if (total <= 0)
        {
            return insights;
        }

        AddRootFile(insights, result, "hiberfil.sys", InsightKind.Hibernation, bigFileThreshold);
        AddRootFile(insights, result, "pagefile.sys", InsightKind.PageFile, bigFileThreshold);

        var largest = LargeFileFinder.Find(result, 1).FirstOrDefault();

        if (largest is not null && largest.Size >= bigFileThreshold)
        {
            insights.Add(new ScanInsight(InsightKind.LargestFile, largest.Name, largest.Size, largest.Size * 100.0 / total));
        }

        var dominant = result.Categories.FirstOrDefault();

        if (dominant is not null && dominant.Size * 100.0 / total >= 50)
        {
            insights.Add(new ScanInsight(
                InsightKind.DominantCategory,
                dominant.Category.ToString(),
                dominant.Size,
                dominant.Size * 100.0 / total));
        }

        var topFolders = result.Root.Children
            .Where(child => child.IsDirectory && child.Size > 0)
            .Take(3)
            .ToList();

        if (topFolders.Count >= 2)
        {
            var share = topFolders.Sum(folder => folder.Size) * 100.0 / total;

            if (share >= 50)
            {
                insights.Add(new ScanInsight(
                    InsightKind.TopFoldersShare,
                    string.Join(", ", topFolders.Select(folder => folder.Name)),
                    topFolders.Sum(folder => folder.Size),
                    share));
            }
        }

        if (result.IssueCount > 0)
        {
            insights.Add(new ScanInsight(InsightKind.SkippedItems, string.Empty, result.IssueCount, 0));
        }

        return insights.Take(max).ToList();
    }

    private static void AddRootFile(
        List<ScanInsight> insights,
        ScanResult result,
        string fileName,
        InsightKind kind,
        long threshold)
    {
        var file = result.Root.Children.FirstOrDefault(child =>
            !child.IsDirectory
            && !child.IsSmallFilesGroup
            && string.Equals(child.Name, fileName, StringComparison.OrdinalIgnoreCase));

        if (file is not null && file.Size >= threshold)
        {
            insights.Add(new ScanInsight(kind, file.Name, file.Size, file.Size * 100.0 / result.TotalSize));
        }
    }
}
