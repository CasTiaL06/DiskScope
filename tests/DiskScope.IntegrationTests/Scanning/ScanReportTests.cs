using System.Globalization;
using System.Text.Json;
using DiskScope.Scanning;

namespace DiskScope.IntegrationTests.Scanning;

public sealed class ScanReportTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "NexDiskReport_" + Guid.NewGuid().ToString("N"));

    public ScanReportTests()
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

    private async Task<ScanReportData> BuildAsync()
    {
        WriteFile(Path.Combine("Games", "big.pak"), 9000);
        WriteFile(Path.Combine("Games", "Sub", "x.mp4"), 4000);
        WriteFile(Path.Combine("a&b", "note.txt"), 600);
        WriteFile(Path.Combine("x,y", "data.bin"), 700);

        var result = await new FolderScanner().ScanAsync(_root, new ScanOptions { MinFileNodeSize = 100 });

        return ScanReport.Build(result, new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Build_ContainsTotalsFoldersAndLargeFiles()
    {
        var data = await BuildAsync();

        Assert.Equal(14300, data.TotalSize);
        Assert.Equal(4, data.TotalFiles);
        Assert.Contains(data.Folders, f => f.Depth == 1 && f.Path.EndsWith("Games"));
        Assert.Contains(data.Folders, f => f.Depth == 2 && f.Path.EndsWith("Sub"));
        Assert.Equal("big.pak", Path.GetFileName(data.LargeFiles[0].Path));
    }

    [Fact]
    public async Task Csv_HasHeaderQuotesSpecialCharactersAndUsesInvariantNumbers()
    {
        var data = await BuildAsync();

        var csv = ScanReport.ToCsv(data);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Type,Path,SizeBytes,Files,Percent", lines[0]);

        // Klasör adındaki virgül nedeniyle yol tırnaklanmalı.
        Assert.Contains(lines, l => l.StartsWith("Folder,\"") && l.Contains("x,y"));

        // Ondalık ayracı nokta olmalı (kültürden bağımsız): Games = 13000 / 14300 = %90,91.
        Assert.Contains(lines, l => l.StartsWith("Folder,") && l.EndsWith(",13000,2,90.91"));
    }

    [Theory]
    [InlineData("normal", "normal")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("", "")]
    public void CsvEscape_HandlesSpecialCases(string input, string expected)
    {
        Assert.Equal(expected, ScanReport.CsvEscape(input));
    }

    [Fact]
    public async Task Json_IsValidAndContainsKeyFields()
    {
        var data = await BuildAsync();

        using var document = JsonDocument.Parse(ScanReport.ToJson(data));

        Assert.Equal(14300, document.RootElement.GetProperty("totalSize").GetInt64());
        Assert.True(document.RootElement.GetProperty("folders").GetArrayLength() >= 3);
        Assert.True(document.RootElement.GetProperty("largeFiles").GetArrayLength() == 4);
    }

    [Fact]
    public async Task Html_EncodesNamesAndIsSelfContained()
    {
        var data = await BuildAsync();

        var html = ScanReport.ToHtml(data, new ReportLabels(), CultureInfo.InvariantCulture);

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("a&amp;b", html);
        Assert.DoesNotContain("a&b\\", html);
        Assert.DoesNotContain("http://", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DuplicatesCsv_ListsEveryPathAndWaste()
    {
        var content = new byte[3000];

        WriteFile("one.bin", 0);
        File.WriteAllBytes(Path.Combine(_root, "d1.bin"), content);
        File.WriteAllBytes(Path.Combine(_root, "d2.bin"), content);

        var duplicates = await new DuplicateFinder().FindAsync(_root, new DuplicateOptions { MinFileSize = 100 });

        var csv = ScanReport.DuplicatesToCsv(duplicates);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Group,Path,SizeBytes,GroupWastedBytes", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.EndsWith(",3000", lines[1]);
    }
}
