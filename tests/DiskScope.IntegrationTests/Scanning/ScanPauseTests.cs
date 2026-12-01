using DiskScope.Scanning;

namespace DiskScope.IntegrationTests.Scanning;

public sealed class ScanPauseTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "NexDiskPause_" + Guid.NewGuid().ToString("N"));

    public ScanPauseTests()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(Path.Combine(_root, "a.bin"), new byte[5000]);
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

    [Fact]
    public void Token_PauseAndResume_ChangeState()
    {
        var token = new ScanPauseToken();

        Assert.False(token.IsPaused);

        token.Pause();
        Assert.True(token.IsPaused);

        token.Resume();
        Assert.False(token.IsPaused);
    }

    [Fact]
    public async Task Token_TotalPaused_GrowsWhilePaused()
    {
        var token = new ScanPauseToken();

        token.Pause();
        await Task.Delay(120);

        Assert.True(token.TotalPaused >= TimeSpan.FromMilliseconds(80));

        token.Resume();
        var afterResume = token.TotalPaused;
        await Task.Delay(60);

        Assert.Equal(afterResume, token.TotalPaused);
    }

    [Fact]
    public async Task Scan_WaitsWhilePaused_ThenCompletesAfterResume()
    {
        var token = new ScanPauseToken();
        token.Pause();

        var task = new FolderScanner().ScanAsync(_root, null, null, CancellationToken.None, token);

        await Task.Delay(300);
        Assert.False(task.IsCompleted);

        token.Resume();

        var result = await task.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.Equal(5000, result.TotalSize);
    }

    [Fact]
    public async Task Scan_CancelWhilePaused_StopsWithoutResume()
    {
        var token = new ScanPauseToken();
        token.Pause();

        using var cts = new CancellationTokenSource();

        var task = new FolderScanner().ScanAsync(_root, null, null, cts.Token, token);

        await Task.Delay(150);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task.WaitAsync(TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public async Task Scan_ElapsedExcludesPausedTime()
    {
        var token = new ScanPauseToken();
        token.Pause();

        var task = new FolderScanner().ScanAsync(_root, null, null, CancellationToken.None, token);

        await Task.Delay(600);
        token.Resume();

        var result = await task.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.True(result.Elapsed < TimeSpan.FromMilliseconds(500), $"Geçen süre duraklatma hariç olmalı, ama {result.Elapsed}");
    }
}
