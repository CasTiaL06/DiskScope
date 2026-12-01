using DiskScope.Scanning.Cleanup;

namespace DiskScope.IntegrationTests.Cleanup;

public sealed class CleanupEngineTests : IDisposable
{
    private readonly string _base =
        Path.Combine(Path.GetTempPath(), "NexDiskCleanup_" + Guid.NewGuid().ToString("N"));

    private readonly string _root;
    private readonly CleanupSafetyPolicy _policy;

    public CleanupEngineTests()
    {
        _root = Path.Combine(_base, "Cache");
        Directory.CreateDirectory(_root);

        _policy = new CleanupSafetyPolicy(_base, Array.Empty<string>());
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_base, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private string Write(string relative, int size, int ageDays = 5, FileAttributes? attributes = null)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-ageDays));

        if (attributes is { } value)
        {
            File.SetAttributes(path, value);
        }

        return path;
    }

    private sealed class FakeRecycler : IFileRecycler
    {
        private readonly Func<string, RecycleOutcome> _decide;

        public FakeRecycler(Func<string, RecycleOutcome>? decide = null)
        {
            _decide = decide ?? (_ => RecycleOutcome.Recycled);
        }

        public List<string> Received { get; } = new();

        public RecycleOutcome Recycle(string path)
        {
            Received.Add(path);
            return _decide(path);
        }
    }

    // ---------------- Scanner ----------------

    [Fact]
    public async Task Scanner_ListsOldFilesOnly_AndSkipsSystemFilesAndFreshFiles()
    {
        var oldFile = Write("old.tmp", 1000);
        var deep = Write(Path.Combine("sub", "deep", "deep.bin"), 3000);
        Write("fresh.tmp", 500, ageDays: 0);
        Write("sys.dat", 700, attributes: FileAttributes.System);

        var locations = new[] { new CleanupLocation(CleanupCategory.UserTemp, _root, TimeSpan.FromDays(1)) };

        var result = await new CleanupScanner().ScanAsync(locations, _policy);

        var category = result.Categories.Single(c => c.Category == CleanupCategory.UserTemp);

        Assert.Equal(new[] { deep, oldFile }, category.Files.Select(f => f.Path));
        Assert.Equal(4000, category.TotalBytes);
        Assert.Equal(4000, result.TotalBytes);
    }

    [Fact]
    public async Task Scanner_WithoutMinAge_IncludesFreshFiles()
    {
        Write("fresh.tmp", 500, ageDays: 0);

        var locations = new[] { new CleanupLocation(CleanupCategory.BrowserCache, _root, null) };

        var result = await new CleanupScanner().ScanAsync(locations, _policy);

        Assert.Equal(500, result.Categories.Single(c => c.Category == CleanupCategory.BrowserCache).TotalBytes);
    }

    [Fact]
    public async Task Scanner_IgnoresLocationsThatSafetyPolicyRejects()
    {
        // Politikanın izin verdiği tabanın dışında bir klasör.
        var outside = Path.Combine(Path.GetTempPath(), "NexDiskOutside_" + Guid.NewGuid().ToString("N"), "Cache");
        Directory.CreateDirectory(outside);
        File.WriteAllBytes(Path.Combine(outside, "x.tmp"), new byte[100]);

        try
        {
            var locations = new[] { new CleanupLocation(CleanupCategory.UserTemp, outside, null) };

            var result = await new CleanupScanner().ScanAsync(locations, _policy);

            Assert.Equal(0, result.TotalBytes);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(outside)!, recursive: true);
        }
    }

    [Fact]
    public async Task Scanner_NeverDeletesAnything()
    {
        var file = Write("old.tmp", 1000);

        var locations = new[] { new CleanupLocation(CleanupCategory.UserTemp, _root, TimeSpan.FromDays(1)) };

        await new CleanupScanner().ScanAsync(locations, _policy);

        Assert.True(File.Exists(file));
    }

    // ---------------- Executor ----------------

    private CleanupFile Candidate(string path, long size = 1000) =>
        new(CleanupCategory.UserTemp, _root, path, size, DateTime.UtcNow.AddDays(-5));

    [Fact]
    public async Task Executor_SendsAllowedFilesToRecycler_AndCountsThem()
    {
        var a = Write("a.tmp", 1000);
        var b = Write(Path.Combine("sub", "b.tmp"), 2000);
        var recycler = new FakeRecycler();

        var result = await new CleanupExecutor().RunAsync(
            new[] { Candidate(a, 1000), Candidate(b, 2000) },
            _policy,
            recycler);

        Assert.Equal(2, result.RecycledFiles);
        Assert.Equal(3000, result.RecycledBytes);
        Assert.Equal(0, result.FailedFiles);
        Assert.Equal(new[] { a, b }, recycler.Received);
    }

    [Fact]
    public async Task Executor_NeverPassesPathsOutsideRootToRecycler()
    {
        var inside = Write("inside.tmp", 100);

        var outsideDir = Path.Combine(_base, "Documents");
        Directory.CreateDirectory(outsideDir);
        var outside = Path.Combine(outsideDir, "precious.docx");
        File.WriteAllBytes(outside, new byte[100]);

        // Sahte (kurcalanmış) listeler: kök dışı yol ve ".." ile kaçış denemesi.
        var traversal = Path.Combine(_root, "..", "Documents", "precious.docx");
        var recycler = new FakeRecycler();

        var result = await new CleanupExecutor().RunAsync(
            new[] { Candidate(outside), Candidate(traversal), Candidate(inside, 100) },
            _policy,
            recycler);

        Assert.Equal(new[] { inside }, recycler.Received);
        Assert.Equal(2, result.ProtectedSkipped);
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public async Task Executor_SkipsSystemAttributedFilesAndCountsMissingOnes()
    {
        var system = Write("sys.dat", 100, attributes: FileAttributes.System);
        var missing = Path.Combine(_root, "gone.tmp");
        var normal = Write("ok.tmp", 100);
        var recycler = new FakeRecycler();

        var result = await new CleanupExecutor().RunAsync(
            new[] { Candidate(system), Candidate(missing), Candidate(normal) },
            _policy,
            recycler);

        Assert.Equal(new[] { normal }, recycler.Received);
        Assert.Equal(1, result.ProtectedSkipped);
        Assert.Equal(1, result.MissingFiles);
        Assert.Equal(1, result.RecycledFiles);
    }

    [Fact]
    public async Task Executor_CountsFailures()
    {
        var a = Write("a.tmp", 100);
        var b = Write("b.tmp", 100);
        var recycler = new FakeRecycler(path => path == a ? RecycleOutcome.Failed : RecycleOutcome.Recycled);

        var result = await new CleanupExecutor().RunAsync(new[] { Candidate(a), Candidate(b) }, _policy, recycler);

        Assert.Equal(1, result.FailedFiles);
        Assert.Equal(1, result.RecycledFiles);
    }

    [Fact]
    public async Task Executor_StopsWhenWindowsOperationIsDeclined()
    {
        var a = Write("a.tmp", 100);
        var b = Write("b.tmp", 100);
        var c = Write("c.tmp", 100);
        var recycler = new FakeRecycler(path => path == b ? RecycleOutcome.Declined : RecycleOutcome.Recycled);

        var result = await new CleanupExecutor().RunAsync(
            new[] { Candidate(a), Candidate(b), Candidate(c) },
            _policy,
            recycler);

        Assert.True(result.Declined);
        Assert.Equal(1, result.RecycledFiles);
        Assert.DoesNotContain(c, recycler.Received);
    }

    [Fact]
    public async Task Executor_WhenCancelledBeforeStart_DoesNothing()
    {
        var a = Write("a.tmp", 100);
        var recycler = new FakeRecycler();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await new CleanupExecutor().RunAsync(new[] { Candidate(a) }, _policy, recycler, null, cts.Token);

        Assert.True(result.Cancelled);
        Assert.Empty(recycler.Received);
        Assert.True(File.Exists(a));
    }

    [Fact]
    public async Task Executor_NeverDeletesFilesItself()
    {
        var a = Write("a.tmp", 100);

        await new CleanupExecutor().RunAsync(new[] { Candidate(a) }, _policy, new FakeRecycler());

        // Sahte geri dönüştürücü hiçbir şey yapmaz; yürütücü dosyayı kendisi silmemelidir.
        Assert.True(File.Exists(a));
    }

    [Fact]
    public void ShellRecycler_InvalidPath_ReturnsFailedWithoutThrowing()
    {
        Assert.Equal(RecycleOutcome.Failed, new ShellFileRecycler().Recycle(string.Empty));
    }
}
