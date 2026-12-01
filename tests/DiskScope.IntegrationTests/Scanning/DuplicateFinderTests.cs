using DiskScope.Scanning;

namespace DiskScope.IntegrationTests.Scanning;

public sealed class DuplicateFinderTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "NexDiskDup_" + Guid.NewGuid().ToString("N"));

    public DuplicateFinderTests()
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

    private string Write(string relative, byte[] content)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static byte[] Pattern(int length, byte seed)
    {
        var data = new byte[length];

        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((i * 31 + seed) % 251);
        }

        return data;
    }

    private static DuplicateOptions Options(long min = 100) => new() { MinFileSize = min, MaxDegreeOfParallelism = 2 };

    [Fact]
    public async Task Find_GroupsFilesWithIdenticalContent()
    {
        var content = Pattern(5000, 1);

        Write("a.bin", content);
        Write(Path.Combine("sub", "copy-of-a.dat"), content);
        Write(Path.Combine("sub", "deep", "another.bin"), content);
        Write("different.bin", Pattern(5000, 2));

        var result = await new DuplicateFinder().FindAsync(_root, Options());

        var group = Assert.Single(result.Groups);

        Assert.Equal(3, group.Paths.Count);
        Assert.Equal(5000, group.FileSize);
        Assert.Equal(10000, group.WastedBytes);
        Assert.Equal(10000, result.TotalWastedBytes);
    }

    [Fact]
    public async Task Find_SameNameButDifferentContent_IsNotDuplicate()
    {
        Write(Path.Combine("one", "same-name.bin"), Pattern(4000, 1));
        Write(Path.Combine("two", "same-name.bin"), Pattern(4000, 9));

        var result = await new DuplicateFinder().FindAsync(_root, Options());

        Assert.Empty(result.Groups);
    }

    [Fact]
    public async Task Find_SameSizeAndSamePrefix_ButDifferentTail_IsNotDuplicate()
    {
        // İlk 64 KB aynı, sonu farklı: kısmi özet eşleşir ama tam özet farklı olmalı.
        var first = Pattern(200 * 1024, 5);
        var second = (byte[])first.Clone();
        second[^1] ^= 0xFF;

        Write("a.bin", first);
        Write("b.bin", second);

        var result = await new DuplicateFinder().FindAsync(_root, Options(min: 1000));

        Assert.Empty(result.Groups);
    }

    [Fact]
    public async Task Find_LargeIdenticalFiles_AreDetected()
    {
        var content = Pattern(300 * 1024, 7);

        Write("big1.bin", content);
        Write("big2.bin", content);

        var result = await new DuplicateFinder().FindAsync(_root, Options(min: 1000));

        var group = Assert.Single(result.Groups);

        Assert.Equal(2, group.Paths.Count);
    }

    [Fact]
    public async Task Find_IgnoresFilesBelowMinimumSize()
    {
        var small = Pattern(500, 3);

        Write("s1.bin", small);
        Write("s2.bin", small);

        var result = await new DuplicateFinder().FindAsync(_root, Options(min: 1000));

        Assert.Empty(result.Groups);
        Assert.Equal(0, result.FilesConsidered);
    }

    [Fact]
    public async Task Find_SortsGroupsByWastedSpace()
    {
        var small = Pattern(1000, 1);
        var large = Pattern(9000, 2);

        Write("s1.bin", small);
        Write("s2.bin", small);
        Write("l1.bin", large);
        Write("l2.bin", large);

        var result = await new DuplicateFinder().FindAsync(_root, Options());

        Assert.Equal(2, result.Groups.Count);
        Assert.Equal(9000, result.Groups[0].FileSize);
    }

    [Fact]
    public async Task Find_NeverModifiesFiles()
    {
        var content = Pattern(3000, 4);
        var a = Write("a.bin", content);
        var b = Write("b.bin", content);

        await new DuplicateFinder().FindAsync(_root, Options());

        Assert.Equal(content, await File.ReadAllBytesAsync(a));
        Assert.Equal(content, await File.ReadAllBytesAsync(b));
    }

    [Fact]
    public async Task Find_MissingFolder_Throws()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => new DuplicateFinder().FindAsync(Path.Combine(_root, "yok"), Options()));
    }

    [Fact]
    public async Task Find_AlreadyCancelled_Throws()
    {
        Write("a.bin", Pattern(2000, 1));

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new DuplicateFinder().FindAsync(_root, Options(), null, cts.Token));
    }
}
