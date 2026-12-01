using System.Diagnostics;
using System.IO.Enumeration;
using System.Security.Cryptography;

namespace DiskScope.Scanning;

public enum DuplicatePhase
{
    Enumerating,
    PartialHashing,
    FullHashing
}

/// <summary>
/// Yinelenen dosya aramasının ilerlemesi.
/// Enumerating: Processed = bulunan aday dosya sayısı. PartialHashing: Processed/Total = dosya sayısı.
/// FullHashing: Processed/Total = bayt.
/// </summary>
public sealed record DuplicateProgress(DuplicatePhase Phase, long Processed, long Total, string CurrentPath);

public sealed class DuplicateOptions
{
    /// <summary>Bu boyutun altındaki dosyalar aranmaz (çok küçük dosyaların yinelenmesi genelde anlamsızdır).</summary>
    public long MinFileSize { get; init; } = 1024 * 1024;

    public int MaxDegreeOfParallelism { get; init; } = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
}

/// <summary>Aynı içeriğe sahip dosyalar.</summary>
public sealed class DuplicateGroup
{
    public DuplicateGroup(long fileSize, IReadOnlyList<string> paths)
    {
        FileSize = fileSize;
        Paths = paths;
    }

    public long FileSize { get; }

    public IReadOnlyList<string> Paths { get; }

    /// <summary>Kopyalardan biri korunursa geri kazanılabilecek alan.</summary>
    public long WastedBytes => FileSize * (Paths.Count - 1);
}

public sealed class DuplicateResult
{
    public DuplicateResult(
        string rootPath,
        IReadOnlyList<DuplicateGroup> groups,
        long filesConsidered,
        long skippedFiles,
        TimeSpan elapsed)
    {
        RootPath = rootPath;
        Groups = groups;
        FilesConsidered = filesConsidered;
        SkippedFiles = skippedFiles;
        Elapsed = elapsed;
        TotalWastedBytes = groups.Sum(group => group.WastedBytes);
    }

    public string RootPath { get; }

    /// <summary>Boyut sınırını geçen ve karşılaştırmaya giren dosya sayısı.</summary>
    public long FilesConsidered { get; }

    /// <summary>Okunamadığı için atlanan dosya/klasör sayısı.</summary>
    public long SkippedFiles { get; }

    public TimeSpan Elapsed { get; }

    /// <summary>En çok alan kaybettiren gruplar önce olacak şekilde sıralıdır.</summary>
    public IReadOnlyList<DuplicateGroup> Groups { get; }

    public long TotalWastedBytes { get; }
}

/// <summary>
/// İçeriği birebir aynı olan dosyaları bulur. Yalnızca dosya adına bakılmaz:
/// 1) boyuta göre gruplanır, 2) ilk 64 KB'ın SHA-256 özeti karşılaştırılır, 3) kalanlar için tüm içeriğin SHA-256 özeti karşılaştırılır.
/// Hiçbir dosyayı silmez veya değiştirmez; yalnızca okur.
/// </summary>
public sealed class DuplicateFinder
{
    private const int PartialBytes = 64 * 1024;
    private const int BufferSize = 256 * 1024;

    private static readonly EnumerationOptions EnumOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false
    };

    public Task<DuplicateResult> FindAsync(
        string rootPath,
        DuplicateOptions? options = null,
        IProgress<DuplicateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        var effectiveOptions = options ?? new DuplicateOptions();

        return Task.Run(() => Find(rootPath, effectiveOptions, progress, cancellationToken), cancellationToken);
    }

    private static DuplicateResult Find(
        string rootPath,
        DuplicateOptions options,
        IProgress<DuplicateProgress>? progress,
        CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var root = Path.GetFullPath(rootPath);

        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Folder not found: {root}");
        }

        var reporter = new Reporter(progress);
        long skipped = 0;

        // 1) Dosyaları boyutlarına göre grupla
        var bySize = new Dictionary<long, List<string>>();
        long considered = 0;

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
                        (entry.Attributes & FileAttributes.ReparsePoint) != 0),
                    EnumOptions);

                foreach (var entry in entries)
                {
                    // Bağlantılar (junction/symlink) ve bulut yer tutucuları atlanır.
                    if (entry.IsReparsePoint)
                    {
                        continue;
                    }

                    if (entry.IsDirectory)
                    {
                        pending.Push(Path.Combine(directory, entry.Name));
                        continue;
                    }

                    if (entry.Length < options.MinFileSize)
                    {
                        continue;
                    }

                    considered++;

                    if (!bySize.TryGetValue(entry.Length, out var list))
                    {
                        list = new List<string>();
                        bySize[entry.Length] = list;
                    }

                    list.Add(Path.Combine(directory, entry.Name));
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                skipped++;
            }

            reporter.Report(DuplicatePhase.Enumerating, considered, 0, directory);
        }

        var candidates = bySize.Where(pair => pair.Value.Count > 1).ToList();
        bySize = null!;

        var parallelOptions = new ParallelOptions
        {
            CancellationToken = ct,
            MaxDegreeOfParallelism = options.MaxDegreeOfParallelism
        };

        // 2) İlk 64 KB'ın özetiyle eleme
        var totalCandidates = candidates.Sum(pair => (long)pair.Value.Count);
        long processed = 0;
        var partialGroups = new List<(long Size, List<string> Paths)>();

        Parallel.ForEach(candidates, parallelOptions, pair =>
        {
            var byPartial = new Dictionary<string, List<string>>();

            foreach (var path in pair.Value)
            {
                ct.ThrowIfCancellationRequested();

                var hash = TryHash(path, PartialBytes, null, ct);

                if (hash is null)
                {
                    Interlocked.Increment(ref skipped);
                }
                else
                {
                    if (!byPartial.TryGetValue(hash, out var list))
                    {
                        list = new List<string>();
                        byPartial[hash] = list;
                    }

                    list.Add(path);
                }

                var done = Interlocked.Increment(ref processed);
                reporter.Report(DuplicatePhase.PartialHashing, done, totalCandidates, path);
            }

            foreach (var group in byPartial.Values.Where(list => list.Count > 1))
            {
                lock (partialGroups)
                {
                    partialGroups.Add((pair.Key, group));
                }
            }
        });

        // 3) Tüm içeriğin özetiyle kesinleştirme
        long totalBytes = partialGroups.Sum(group => group.Size * group.Paths.Count);
        long bytesDone = 0;
        var confirmed = new List<DuplicateGroup>();

        Parallel.ForEach(partialGroups, parallelOptions, group =>
        {
            // Dosya zaten 64 KB'tan küçükse ilk 64 KB özeti tüm içeriktir.
            var fullyCompared = group.Size <= PartialBytes;
            var byHash = new Dictionary<string, List<string>>();

            foreach (var path in group.Paths)
            {
                ct.ThrowIfCancellationRequested();

                string? hash;

                if (fullyCompared)
                {
                    hash = "same";
                    Interlocked.Add(ref bytesDone, group.Size);
                }
                else
                {
                    hash = TryHash(path, long.MaxValue, read =>
                    {
                        var total = Interlocked.Add(ref bytesDone, read);
                        reporter.Report(DuplicatePhase.FullHashing, total, totalBytes, path);
                    }, ct);
                }

                if (hash is null)
                {
                    Interlocked.Increment(ref skipped);
                    continue;
                }

                if (!byHash.TryGetValue(hash, out var list))
                {
                    list = new List<string>();
                    byHash[hash] = list;
                }

                list.Add(path);
            }

            foreach (var duplicates in byHash.Values.Where(list => list.Count > 1))
            {
                lock (confirmed)
                {
                    confirmed.Add(new DuplicateGroup(
                        group.Size,
                        duplicates.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToList()));
                }
            }
        });

        var groups = confirmed
            .OrderByDescending(group => group.WastedBytes)
            .ThenBy(group => group.Paths[0], StringComparer.OrdinalIgnoreCase)
            .ToList();

        stopwatch.Stop();

        return new DuplicateResult(root, groups, considered, Interlocked.Read(ref skipped), stopwatch.Elapsed);
    }

    /// <summary>
    /// Dosyanın (ilk <paramref name="limit"/> baytının) SHA-256 özetini hesaplar; okunamazsa null döner.
    /// </summary>
    private static string? TryHash(string path, long limit, Action<int>? onRead, CancellationToken ct)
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

            long remaining = limit;

            while (remaining > 0)
            {
                ct.ThrowIfCancellationRequested();

                var toRead = (int)Math.Min(buffer.Length, remaining);
                var read = stream.Read(buffer, 0, toRead);

                if (read == 0)
                {
                    break;
                }

                hasher.AppendData(buffer, 0, read);
                remaining -= read;

                onRead?.Invoke(read);
            }

            return Convert.ToHexString(hasher.GetHashAndReset());
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private readonly record struct EntryData(string Name, bool IsDirectory, long Length, bool IsReparsePoint);

    private sealed class Reporter
    {
        private readonly IProgress<DuplicateProgress>? _progress;
        private long _last = Stopwatch.GetTimestamp();

        public Reporter(IProgress<DuplicateProgress>? progress)
        {
            _progress = progress;
        }

        // Saniyede en fazla ~8 bildirim; arayüz kuyruğu şişmesin.
        public void Report(DuplicatePhase phase, long processed, long total, string path)
        {
            if (_progress is null)
            {
                return;
            }

            var now = Stopwatch.GetTimestamp();
            var last = Interlocked.Read(ref _last);

            if (now - last < Stopwatch.Frequency / 8 ||
                Interlocked.CompareExchange(ref _last, now, last) != last)
            {
                return;
            }

            _progress.Report(new DuplicateProgress(phase, processed, total, path));
        }
    }
}
