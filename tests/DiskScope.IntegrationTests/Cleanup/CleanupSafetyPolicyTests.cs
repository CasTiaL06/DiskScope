using DiskScope.Scanning.Cleanup;

namespace DiskScope.IntegrationTests.Cleanup;

public sealed class CleanupSafetyPolicyTests
{
    private static readonly CleanupSafetyPolicy Policy = new(
        @"C:\Users\tester",
        new[]
        {
            @"C:\Windows",
            @"C:\Program Files",
            @"C:\Users\tester\Documents",
            @"C:\Users\tester\Downloads",
            @"C:\Users\tester\AppData\Roaming"
        });

    [Theory]
    [InlineData(@"C:\Users\tester\AppData\Local\Temp", true)]
    [InlineData(@"C:\Users\tester\AppData\Local\Google\Chrome\User Data\Default\Cache", true)]
    [InlineData(@"C:\Users\tester\AppData\Local\Google\Chrome\User Data\Default\Code Cache", true)]
    [InlineData(@"C:\Users\tester\AppData\Local\D3DSCache", true)]
    [InlineData(@"C:\Users\tester\AppData\Local\CrashDumps", true)]
    [InlineData(@"C:\Users\tester\AppData\Local\Microsoft\Windows\WER", true)]
    public void IsAllowedRoot_AllowsKnownTempAndCacheFolders(string root, bool expected)
    {
        Assert.Equal(expected, Policy.IsAllowedRoot(root));
    }

    [Theory]
    [InlineData(@"C:\")]                                              // disk kökü
    [InlineData(@"C:\Users\tester")]                                  // profilin kendisi
    [InlineData(@"C:\Users\tester\Documents")]                        // korunan klasör
    [InlineData(@"C:\Users\tester\Documents\Temp")]                   // korunan klasörün içi
    [InlineData(@"C:\Users\tester\Downloads")]
    [InlineData(@"C:\Users\tester\Downloads\cache")]
    [InlineData(@"C:\Users\tester\AppData\Roaming\App\Cache")]        // Roaming korunur
    [InlineData(@"C:\Windows\Temp")]                                  // Windows klasörü
    [InlineData(@"C:\Program Files\App\Cache")]
    [InlineData(@"C:\Users\other\AppData\Local\Temp")]                // başka kullanıcının profili
    [InlineData(@"D:\Temp")]                                          // profil dışı
    [InlineData(@"C:\Users\tester\Stuff")]                            // adı geçici klasöre benzemiyor
    [InlineData(@"C:\Users\tester\AppData\Local\Temp\..\..\..\Documents")] // ".." ile kaçış denemesi
    [InlineData("")]
    public void IsAllowedRoot_RejectsDangerousOrUnrelatedFolders(string root)
    {
        Assert.False(Policy.IsAllowedRoot(root));
    }

    [Fact]
    public void IsAllowedRoot_RejectsFolderThatContainsProtectedFolder()
    {
        var policy = new CleanupSafetyPolicy(
            @"C:\Users\tester",
            new[] { @"C:\Users\tester\AppData\Local\Temp\Keep" });

        Assert.False(policy.IsAllowedRoot(@"C:\Users\tester\AppData\Local\Temp"));
    }

    private const string Root = @"C:\Users\tester\AppData\Local\Temp";

    [Fact]
    public void IsAllowedFile_AcceptsFilesInsideAllowedRoot()
    {
        Assert.True(Policy.IsAllowedFile(Root + @"\a.tmp", Root));
        Assert.True(Policy.IsAllowedFile(Root + @"\sub\deep\b.bin", Root));
    }

    [Theory]
    [InlineData(Root)]                                               // klasörün kendisi
    [InlineData(@"C:\Users\tester\AppData\Local\Temp2\a.tmp")]       // benzer adlı kardeş klasör
    [InlineData(@"C:\Users\tester\Documents\secret.docx")]           // tamamen başka yer
    [InlineData(Root + @"\..\..\..\Documents\secret.docx")]          // ".." ile kaçış
    [InlineData(@"C:\Windows\System32\kernel32.dll")]
    [InlineData("")]
    public void IsAllowedFile_RejectsFilesOutsideRoot(string file)
    {
        Assert.False(Policy.IsAllowedFile(file, Root));
    }

    [Fact]
    public void IsAllowedFile_RejectsEverythingWhenRootItselfIsNotAllowed()
    {
        Assert.False(Policy.IsAllowedFile(@"C:\Users\tester\Documents\Temp\a.tmp", @"C:\Users\tester\Documents\Temp"));
    }

    [Theory]
    [InlineData("Temp", true)]
    [InlineData("MyCache", true)]
    [InlineData("GPUCache", true)]
    [InlineData("cache2", true)]
    [InlineData("CrashDumps", true)]
    [InlineData("WER", true)]
    [InlineData("Documents", false)]
    [InlineData("Stuff", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsAllowedName_RecognizesTempAndCacheFolders(string? name, bool expected)
    {
        Assert.Equal(expected, CleanupSafetyPolicy.IsAllowedName(name));
    }
}
