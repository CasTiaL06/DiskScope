using DiskScope.Scanning;

namespace DiskScope.IntegrationTests.Scanning;

public sealed class ScanInsightTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "NexDiskInsights_" + Guid.NewGuid().ToString("N"));

    public ScanInsightTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void WriteFile(string relative, int size)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
    }

    private static ScanOptions Options() => new() { MinFileNodeSize = 100 };

    private Task<ScanResult> ScanAsync() => new FolderScanner().ScanAsync(_root, Options());

    // ---- LargeFileFinder ----

    [Fact]
    public async Task LargeFileFinder_ReturnsLargestFilesInOrder()
    {
        WriteFile("a.bin", 500);
        WriteFile(Path.Combine("x", "b.bin"), 9000);
        WriteFile(Path.Combine("x", "y", "c.bin"), 3000);
        WriteFile("tiny.txt", 10);

        var result = await ScanAsync();

        var top = LargeFileFinder.Find(result, 2);

        Assert.Equal(new[] { "b.bin", "c.bin" }, top.Select(n => n.Name));
    }

    [Fact]
    public async Task LargeFileFinder_NeverReturnsFoldersOrSmallFileGroups()
    {
        WriteFile("big.bin", 5000);
        WriteFile("tiny.txt", 10);

        var result = await ScanAsync();

        var files = LargeFileFinder.Find(result, 10);

        Assert.All(files, f => Assert.False(f.IsDirectory || f.IsSmallFilesGroup));
        Assert.Single(files);
    }

    [Fact]
    public async Task LargeFileFinder_NonPositiveCount_ReturnsEmpty()
    {
        WriteFile("a.bin", 500);

        var result = await ScanAsync();

        Assert.Empty(LargeFileFinder.Find(result, 0));
    }

    // ---- ScanSearch ----

    [Fact]
    public async Task ScanSearch_FindsFilesAndFoldersCaseInsensitiveLargestFirst()
    {
        WriteFile(Path.Combine("Games", "Witcher.exe"), 8000);
        WriteFile(Path.Combine("Docs", "witcher-notes.txt"), 300);
        WriteFile("other.bin", 4000);

        var result = await ScanAsync();

        var found = ScanSearch.Find(result, "WITCHER");

        Assert.Equal(new[] { "Witcher.exe", "witcher-notes.txt" }, found.Select(n => n.Name));
    }

    [Fact]
    public async Task ScanSearch_EmptyQuery_ReturnsNothing()
    {
        WriteFile("a.bin", 500);

        var result = await ScanAsync();

        Assert.Empty(ScanSearch.Find(result, "  "));
    }

    // ---- ScanInsights ----

    [Fact]
    public async Task Insights_DetectHibernationAndPageFileAtRoot()
    {
        WriteFile("hiberfil.sys", 7000);
        WriteFile("pagefile.sys", 5000);
        WriteFile("small.txt", 150);

        var result = await ScanAsync();

        var insights = ScanInsights.Create(result, max: 10, bigFileThreshold: 1000);

        Assert.Contains(insights, i => i.Kind == InsightKind.Hibernation && i.Bytes == 7000);
        Assert.Contains(insights, i => i.Kind == InsightKind.PageFile && i.Bytes == 5000);
    }

    [Fact]
    public async Task Insights_BelowThreshold_ProduceNoFileInsights()
    {
        WriteFile("hiberfil.sys", 500);
        WriteFile("note.txt", 200);

        var result = await ScanAsync();

        var insights = ScanInsights.Create(result, max: 10, bigFileThreshold: 1_000_000);

        Assert.DoesNotContain(insights, i => i.Kind is InsightKind.Hibernation or InsightKind.LargestFile);
    }

    [Fact]
    public async Task Insights_ReportTopFoldersShare()
    {
        WriteFile(Path.Combine("A", "a.bin"), 6000);
        WriteFile(Path.Combine("B", "b.bin"), 5000);
        WriteFile(Path.Combine("C", "c.bin"), 200);

        var result = await ScanAsync();

        var insight = Assert.Single(
            ScanInsights.Create(result, max: 10, bigFileThreshold: 1_000_000),
            i => i.Kind == InsightKind.TopFoldersShare);

        Assert.True(insight.Percent >= 50);
        Assert.Contains("A", insight.Subject);
    }

    [Fact]
    public async Task Insights_RespectMaximumCount()
    {
        WriteFile("hiberfil.sys", 7000);
        WriteFile("pagefile.sys", 5000);
        WriteFile(Path.Combine("A", "a.mp4"), 6000);
        WriteFile(Path.Combine("B", "b.mp4"), 5000);

        var result = await ScanAsync();

        Assert.True(ScanInsights.Create(result, max: 2, bigFileThreshold: 1000).Count <= 2);
    }

    [Fact]
    public async Task Insights_EmptyScan_ReturnsEmpty()
    {
        var result = await ScanAsync();

        Assert.Empty(ScanInsights.Create(result));
    }
}
