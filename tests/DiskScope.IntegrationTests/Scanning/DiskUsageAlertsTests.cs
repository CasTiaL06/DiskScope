using DiskScope.Scanning;

namespace DiskScope.IntegrationTests.Scanning;

public sealed class DiskUsageAlertsTests
{
    private static DiskInfo Disk(string letter, long total, long free, string type = "Fixed") => new()
    {
        DriveLetter = letter,
        Name = letter,
        DriveType = type,
        TotalSize = total,
        AvailableFreeSpace = free
    };

    [Fact]
    public void Find_ReturnsOnlyFixedDisksAtOrAboveThreshold_MostFullFirst()
    {
        var disks = new[]
        {
            Disk(@"C:\", 1000, 50),    // %95
            Disk(@"D:\", 1000, 400),   // %60
            Disk(@"E:\", 1000, 100),   // %90 (eşit)
            Disk(@"F:\", 1000, 0, "Removable") // çıkarılabilir diskler için uyarı yok
        };

        var alerts = DiskUsageAlerts.Find(disks, 90);

        Assert.Equal(new[] { @"C:\", @"E:\" }, alerts.Select(a => a.DriveLetter));
        Assert.Equal(50, alerts[0].FreeBytes);
    }

    [Fact]
    public void Find_IgnoresDisksWithoutCapacity()
    {
        Assert.Empty(DiskUsageAlerts.Find(new[] { Disk(@"C:\", 0, 0) }, 50));
    }

    [Fact]
    public void Find_NothingWhenAllDisksAreBelowThreshold()
    {
        Assert.Empty(DiskUsageAlerts.Find(new[] { Disk(@"C:\", 1000, 500) }, 90));
    }
}
