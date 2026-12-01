namespace DiskScope.Scanning.Cleanup;

public enum CleanupCategory
{
    UserTemp,
    BrowserCache,
    SystemCache
}

/// <summary>Temizlenebilecek bir klasör. MinAge verilirse yalnızca bu süreden eski dosyalar adaydır.</summary>
public sealed record CleanupLocation(CleanupCategory Category, string Root, TimeSpan? MinAge);

/// <summary>Temizleme adayı bir dosya.</summary>
public sealed record CleanupFile(CleanupCategory Category, string Root, string Path, long Size, DateTime LastWriteUtc);

public sealed class CleanupCategoryResult
{
    public CleanupCategoryResult(CleanupCategory category, IReadOnlyList<CleanupFile> files, long skipped)
    {
        Category = category;
        Files = files;
        Skipped = skipped;
        TotalBytes = files.Sum(file => file.Size);
    }

    public CleanupCategory Category { get; }

    /// <summary>Büyükten küçüğe sıralıdır.</summary>
    public IReadOnlyList<CleanupFile> Files { get; }

    public long TotalBytes { get; }

    /// <summary>Okunamadığı için atlanan klasör/dosya sayısı.</summary>
    public long Skipped { get; }
}

public sealed class CleanupScanResult
{
    public CleanupScanResult(IReadOnlyList<CleanupCategoryResult> categories, DateTime scannedAtUtc)
    {
        Categories = categories;
        ScannedAtUtc = scannedAtUtc;
        TotalBytes = categories.Sum(category => category.TotalBytes);
    }

    public IReadOnlyList<CleanupCategoryResult> Categories { get; }

    public DateTime ScannedAtUtc { get; }

    public long TotalBytes { get; }
}

public enum RecycleOutcome
{
    Recycled,
    Failed,

    /// <summary>Windows kullanıcıya sordu ve kullanıcı vazgeçti (örneğin dosya kutuya sığmıyor).</summary>
    Declined
}

/// <summary>Bir dosyayı Geri Dönüşüm Kutusu'na gönderir. Kalıcı silme yapan bir uygulama kabul edilmez.</summary>
public interface IFileRecycler
{
    RecycleOutcome Recycle(string path);
}

public sealed record CleanupProgress(long Processed, long Total, string CurrentPath);

public sealed class CleanupResult
{
    public long RecycledFiles { get; init; }

    public long RecycledBytes { get; init; }

    public long FailedFiles { get; init; }

    /// <summary>Güvenlik kuralları nedeniyle dokunulmayan dosyalar.</summary>
    public long ProtectedSkipped { get; init; }

    /// <summary>Artık yerinde olmayan dosyalar.</summary>
    public long MissingFiles { get; init; }

    /// <summary>Windows bir uyarı gösterdi ve kullanıcı vazgeçtiği için işlem durduruldu.</summary>
    public bool Declined { get; init; }

    /// <summary>Kullanıcı iptal etti.</summary>
    public bool Cancelled { get; init; }
}
