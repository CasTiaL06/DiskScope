using DiskScope.Scanning;

namespace DiskScope.IntegrationTests.Scanning;

public sealed class FolderComparerTests : IDisposable
{
    private readonly string _base =
        Path.Combine(Path.GetTempPath(), "NexDiskCompare_" + Guid.NewGuid().ToString("N"));

    private readonly string _a;
    private readonly string _b;

    public FolderComparerTests()
    {
        _a = Path.Combine(_base, "A");
        _b = Path.Combine(_base, "B");

        Directory.CreateDirectory(_a);
        Directory.CreateDirectory(_b);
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

    private static readonly DateTime Stamp = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static void Write(string root, string relative, byte[] content, DateTime? stamp = null)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        File.SetLastWriteTimeUtc(path, stamp ?? Stamp);
    }

    private static byte[] Bytes(int length, byte value) => Enumerable.Repeat(value, length).ToArray();

    [Fact]
    public async Task Compare_SeparatesOnlyInAOnlyInBDifferentAndIdentical()
    {
        Write(_a, "same.txt", Bytes(100, 1));
        Write(_b, "same.txt", Bytes(100, 1));
        Write(_a, Path.Combine("sub", "onlyA.bin"), Bytes(500, 2));
        Write(_b, "onlyB.bin", Bytes(300, 3));
        Write(_a, "size.dat", Bytes(10, 4));
        Write(_b, "size.dat", Bytes(20, 4));

        var result = await new FolderComparer().CompareAsync(_a, _b);

        Assert.Equal(1, result.IdenticalCount);
        Assert.Equal(100, result.IdenticalBytes);
        Assert.Equal("sub" + Path.DirectorySeparatorChar + "onlyA.bin", Assert.Single(result.OnlyInA).RelativePath);
        Assert.Equal("onlyB.bin", Assert.Single(result.OnlyInB).RelativePath);

        var different = Assert.Single(result.Different);

        Assert.Equal("size.dat", different.RelativePath);
        Assert.Equal(DifferenceKind.SizeDiffers, different.Kind);
        Assert.Equal(10, different.SizeA);
        Assert.Equal(20, different.SizeB);

        Assert.Equal(3, result.FilesA);
        Assert.Equal(3, result.FilesB);
        Assert.Equal(610, result.BytesA);
        Assert.Equal(420, result.BytesB);
        Assert.False(result.ContentVerified);
    }

    [Fact]
    public async Task Compare_SameSizeDifferentDate_IsReportedAsDateDiffersWithoutVerification()
    {
        Write(_a, "a.bin", Bytes(50, 1), Stamp);
        Write(_b, "a.bin", Bytes(50, 1), Stamp.AddHours(3));

        var result = await new FolderComparer().CompareAsync(_a, _b);

        Assert.Equal(DifferenceKind.DateDiffers, Assert.Single(result.Different).Kind);
        Assert.Equal(0, result.IdenticalCount);
    }

    [Fact]
    public async Task Compare_WithVerification_TreatsSameContentAsIdenticalEvenWhenDatesDiffer()
    {
        Write(_a, "a.bin", Bytes(50, 1), Stamp);
        Write(_b, "a.bin", Bytes(50, 1), Stamp.AddHours(3));

        var result = await new FolderComparer().CompareAsync(_a, _b, verifyContent: true);

        Assert.Empty(result.Different);
        Assert.Equal(1, result.IdenticalCount);
        Assert.True(result.ContentVerified);
    }

    [Fact]
    public async Task Compare_WithVerification_DetectsSameSizeDifferentContent()
    {
        var first = Bytes(50, 1);
        var second = Bytes(50, 1);
        second[49] = 9;

        Write(_a, "a.bin", first);
        Write(_b, "a.bin", second);

        var withoutVerify = await new FolderComparer().CompareAsync(_a, _b);
        var withVerify = await new FolderComparer().CompareAsync(_a, _b, verifyContent: true);

        // Doğrulama yokken boyut ve tarih aynı olduğu için "aynı" görünür; doğrulayınca fark yakalanır.
        Assert.Equal(1, withoutVerify.IdenticalCount);
        Assert.Equal(DifferenceKind.ContentDiffers, Assert.Single(withVerify.Different).Kind);
    }

    [Fact]
    public async Task Compare_MatchesRelativePathsCaseInsensitively()
    {
        Write(_a, "Photo.JPG", Bytes(40, 1));
        Write(_b, "photo.jpg", Bytes(40, 1));

        var result = await new FolderComparer().CompareAsync(_a, _b);

        Assert.Equal(1, result.IdenticalCount);
        Assert.Empty(result.OnlyInA);
        Assert.Empty(result.OnlyInB);
    }

    [Fact]
    public async Task Compare_NeverModifiesAnything()
    {
        Write(_a, "a.bin", Bytes(30, 1));
        Write(_b, "b.bin", Bytes(30, 2));

        await new FolderComparer().CompareAsync(_a, _b, verifyContent: true);

        Assert.True(File.Exists(Path.Combine(_a, "a.bin")));
        Assert.True(File.Exists(Path.Combine(_b, "b.bin")));
    }

    [Fact]
    public async Task Compare_SameFolder_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => new FolderComparer().CompareAsync(_a, _a + Path.DirectorySeparatorChar));
    }

    [Fact]
    public async Task Compare_MissingFolder_Throws()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => new FolderComparer().CompareAsync(_a, Path.Combine(_base, "yok")));
    }

    [Fact]
    public async Task Compare_AlreadyCancelled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new FolderComparer().CompareAsync(_a, _b, false, cts.Token));
    }
}
