namespace DiskScope.Scanning;

public sealed record DiskUsageAlert(string DriveLetter, string Name, double UsedPercent, long FreeBytes);

/// <summary>Doluluk eşiğini aşan yerel diskleri bulur.</summary>
public static class DiskUsageAlerts
{
    public static IReadOnlyList<DiskUsageAlert> Find(IEnumerable<DiskInfo> disks, int thresholdPercent)
    {
        ArgumentNullException.ThrowIfNull(disks);

        return disks
            .Where(disk => disk.DriveType == nameof(DriveType.Fixed)
                           && disk.TotalSize > 0
                           && disk.UsagePercentage >= thresholdPercent)
            .Select(disk => new DiskUsageAlert(disk.DriveLetter, disk.Name, disk.UsagePercentage, disk.AvailableFreeSpace))
            .OrderByDescending(alert => alert.UsedPercent)
            .ToList();
    }
}
