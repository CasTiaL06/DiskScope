using System.Diagnostics;
using System.IO.Enumeration;
using System.Security.Cryptography;

namespace DiskScope.Scanning;

public enum DifferenceKind
{
    /// <summary>Boyutlar farklı.</summary>
    SizeDiffers,

    /// <summary>Boyutlar aynı, değiştirilme tarihleri farklı (içerik doğrulanmadı).</summary>
    DateDiffers,

    /// <summary>Boyutlar aynı ama içerik (SHA-256) farklı.</summary>
    ContentDiffers
}

public sealed record ComparedFile(string RelativePath, long Size);

public sealed record DifferentFile(string RelativePath, long SizeA, long SizeB, DifferenceKind Kind);

public sealed class FolderComparisonResult
{
    public string PathA { get; init; } = string.Empty;

    public string PathB { get; init; } = string.Empty;

    public long FilesA { get; init; }

    public long FilesB { get; init; }

    public long BytesA { get; init; }

    public long BytesB { get; init; }

    public IReadOnlyList<ComparedFile> OnlyInA { get; init; } = Array.Empty<ComparedFile>();

    public IReadOnlyList<ComparedFile> OnlyInB { get; init; } = Array.Empty<ComparedFile>();

    public IReadOnlyList<DifferentFile> Different { get; init; } = Array.Empty<DifferentFile>();

    public long IdenticalCount { get; init; }

    public long IdenticalBytes { get; init; }

    /// <summary>Okunamadığı için atlanan klasör/dosya sayısı.</summary>
    public long SkippedItems { get; init; }

    /// <summary>İçerik SHA-256 ile doğrulandı mı (değilse "aynı" kararı boyut + tarihe dayanır)?</summary>
    public bool ContentVerified { get; init; }

    public TimeSpan Elapsed { get; init; }
}

/// <summary>
/// İki klasörü karşılaştırır: yalnızca birinde olan dosyalar, ikisinde de olup farklı olanlar ve aynı olanlar.
/// Dosyalar klasöre göreli yollarıyla eşleştirilir (büyük/küçük harf fark etmez). Hiçbir şeyi değiştirmez.
/// </summary>
public sealed class FolderComparer
{
    private const int BufferSize = 256 * 1024;
    private static readonly TimeSpan DateTolerance = TimeSpan.FromSeconds(2);

    private static readonly EnumerationOptions EnumOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false
    };

    public Task<FolderComparisonResult> CompareAsync(
        string pathA,
        string pathB,
        bool verifyContent = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pathA);
        ArgumentException.ThrowIfNullOrWhiteSpace(pathB);

        return Task.Run(() => Compare(pathA, pathB, verifyContent, cancellationToken), cancellationToken);
    }

    private static FolderComparisonResult Compare(string pathA, string pathB, bool verify, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        var rootA = Path.GetFullPath(pathA).TrimEnd('\\', '/');
        var rootB = Path.GetFullPath(pathB).TrimEnd('\\', '/');

        if (!Directory.Exists(rootA))
        {
            throw new DirectoryNotFoundException($"Folder not found: {rootA}");
        }

        if (!Directory.Exists(rootB))
        {
            throw new DirectoryNotFoundException($"Folder not found: {rootB}");
        }

        if (string.Equals(rootA, rootB, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The two folders must be different.");
        }

        long skipped = 0;

        var filesA = Enumerate(rootA, ref skipped, ct);
        var filesB = Enumerate(rootB, ref skipped, ct);

        var onlyA = new List<ComparedFile>();
        var onlyB = new List<ComparedFile>();
        var different = new List<DifferentFile>();
        long identicalCount = 0;
        long identicalBytes = 0;

        foreach (var (relative, a) in filesA)
        {
            ct.ThrowIfCancellationRequested();

            if (!filesB.TryGetValue(relative, out var b))
            {
                onlyA.Add(new ComparedFile(a.RelativePath, a.Size));
                continue;
            }

            if (a.Size != b.Size)
            {
                different.Add(new DifferentFile(a.RelativePath, a.Size, b.Size, DifferenceKind.SizeDiffers));
                continue;
            }

            if (verify)
            {
                var hashA = TryHash(a.FullPath, ct);
                var hashB = TryHash(b.FullPath, ct);

                if (hashA is null || hashB is null)
                {
                    skipped++;
                    continue;
                }

                if (hashA == hashB)
                {
                    identicalCount++;
                    identicalBytes += a.Size;
                }
                else
                {
                    different.Add(new DifferentFile(a.RelativePath, a.Size, b.Size, DifferenceKind.ContentDiffers));
                }

                continue;
            }

            if ((a.LastWriteUtc - b.LastWriteUtc).Duration() <= DateTolerance)
            {
                identicalCount++;
                identicalBytes += a.Size;
            }
            else
            {
                different.Add(new DifferentFile(a.RelativePath, a.Size, b.Size, DifferenceKind.DateDiffers));
            }
        }

        foreach (var (relative, b) in filesB)
        {
            if (!filesA.ContainsKey(relative))
            {
                onlyB.Add(new ComparedFile(b.RelativePath, b.Size));
            }
        }

        stopwatch.Stop();

        return new FolderComparisonResult
        {
            PathA = rootA,
            PathB = rootB,
            FilesA = filesA.Count,
            FilesB = filesB.Count,
            BytesA = filesA.Values.Sum(file => file.Size),
            BytesB = filesB.Values.Sum(file => file.Size),
            OnlyInA = onlyA.OrderByDescending(file => file.Size).ToList(),
            OnlyInB = onlyB.OrderByDescending(file => file.Size).ToList(),
            Different = different.OrderByDescending(file => Math.Max(file.SizeA, file.SizeB)).ToList(),
            IdenticalCount = identicalCount,
            IdenticalBytes = identicalBytes,
            SkippedItems = skipped,
            ContentVerified = verify,
            Elapsed = stopwatch.Elapsed
        };
    }

    private sealed record FileEntry(string RelativePath, string FullPath, long Size, DateTime LastWriteUtc);

    private static Dictionary<string, FileEntry> Enumerate(string root, ref long skipped, CancellationToken ct)
    {
        var files = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();

        pending.Push(root);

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
                        (entry.Attributes & FileAttributes.ReparsePoint) != 0,
                        entry.LastWriteTimeUtc.UtcDateTime),
                    EnumOptions);

                foreach (var entry in entries)
                {
                    if (entry.IsReparsePoint)
                    {
                        continue;
                    }

                    var full = Path.Combine(directory, entry.Name);

                    if (entry.IsDirectory)
                    {
                        pending.Push(full);
                        continue;
                    }

                    var relative = Path.GetRelativePath(root, full);
                    files[relative] = new FileEntry(relative, full, entry.Length, entry.LastWriteUtc);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                skipped++;
            }
        }

        return files;
    }

    private static string? TryHash(string path, CancellationToken ct)
    {
        var buffer = new byte[BufferSize];

        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                BufferSize,
                FileOptions.SequentialScan);

            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            int read;

            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                hasher.AppendData(buffer, 0, read);
            }

            return Convert.ToHexString(hasher.GetHashAndReset());
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private readonly record struct EntryData(
        string Name,
        bool IsDirectory,
        long Length,
        bool IsReparsePoint,
        DateTime LastWriteUtc);
}
