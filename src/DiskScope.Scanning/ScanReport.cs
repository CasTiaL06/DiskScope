using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using DiskScope.Core.Formatting;

namespace DiskScope.Scanning;

public sealed record ReportFolder(string Path, int Depth, long Size, long FileCount, double Percent);

public sealed record ReportFile(string Path, long Size, double Percent);

public sealed record ReportCategory(string Category, long Size, long FileCount, double Percent);

public sealed record ReportExtension(string Extension, string Category, long Size, long FileCount);

/// <summary>Dışa aktarılacak analiz raporunun verisi (biçimden bağımsız).</summary>
public sealed class ScanReportData
{
    public string RootPath { get; init; } = string.Empty;

    public DateTime ScannedAtUtc { get; init; }

    public long TotalSize { get; init; }

    public long TotalFiles { get; init; }

    public long TotalFolders { get; init; }

    public double ElapsedSeconds { get; init; }

    public long SkippedItems { get; init; }

    public IReadOnlyList<ReportCategory> Categories { get; init; } = Array.Empty<ReportCategory>();

    public IReadOnlyList<ReportExtension> Extensions { get; init; } = Array.Empty<ReportExtension>();

    public IReadOnlyList<ReportFolder> Folders { get; init; } = Array.Empty<ReportFolder>();

    public IReadOnlyList<ReportFile> LargeFiles { get; init; } = Array.Empty<ReportFile>();
}

/// <summary>HTML raporundaki başlıklar (yerelleştirilmiş metinleri çağıran verir).</summary>
public sealed record ReportLabels(
    string Title = "NexDisk Report",
    string Generated = "Generated",
    string TotalSize = "Total size",
    string Files = "Files",
    string Folders = "Folders",
    string Duration = "Duration",
    string Skipped = "Skipped items",
    string Categories = "File types",
    string Extensions = "Extensions",
    string TopFolders = "Largest folders",
    string LargeFiles = "Largest files",
    string Path = "Path",
    string Name = "Name",
    string Size = "Size",
    string Share = "Share",
    string Count = "Files");

public static class ScanReport
{
    private const int MaxFolderEntries = 1000;

    /// <summary>Tarama sonucundan rapor verisi üretir.</summary>
    public static ScanReportData Build(
        ScanResult result,
        DateTime scannedAtUtc,
        int maxFolderDepth = 3,
        int largeFileCount = 100,
        int extensionCount = 30)
    {
        ArgumentNullException.ThrowIfNull(result);

        var total = result.TotalSize;

        double Percent(long size) => total > 0 ? size * 100.0 / total : 0;

        // Klasörler: kökten başlayarak seviye seviye (büyükler önce), en fazla MaxFolderEntries kadar.
        var folders = new List<ReportFolder>();
        var queue = new Queue<(ScanNode Node, int Depth)>();

        foreach (var child in result.Root.Children.Where(c => c.IsDirectory && c.Size > 0))
        {
            queue.Enqueue((child, 1));
        }

        while (queue.Count > 0 && folders.Count < MaxFolderEntries)
        {
            var (node, depth) = queue.Dequeue();

            folders.Add(new ReportFolder(node.GetFullPath(), depth, node.Size, node.FileCount, Percent(node.Size)));

            if (depth < maxFolderDepth)
            {
                foreach (var child in node.Children.Where(c => c.IsDirectory && c.Size > 0))
                {
                    queue.Enqueue((child, depth + 1));
                }
            }
        }

        return new ScanReportData
        {
            RootPath = result.RootPath,
            ScannedAtUtc = scannedAtUtc,
            TotalSize = total,
            TotalFiles = result.TotalFiles,
            TotalFolders = result.TotalFolders,
            ElapsedSeconds = result.Elapsed.TotalSeconds,
            SkippedItems = result.IssueCount,

            Categories = result.Categories
                .Where(c => c.Size > 0)
                .Select(c => new ReportCategory(c.Category.ToString(), c.Size, c.FileCount, Percent(c.Size)))
                .ToList(),

            Extensions = result.Extensions
                .Where(e => e.Size > 0)
                .Take(extensionCount)
                .Select(e => new ReportExtension(e.Extension, e.Category.ToString(), e.Size, e.FileCount))
                .ToList(),

            Folders = folders,

            LargeFiles = LargeFileFinder.Find(result, largeFileCount)
                .Select(f => new ReportFile(f.GetFullPath(), f.Size, Percent(f.Size)))
                .ToList()
        };
    }

    // ------------------------------------------------------------------
    // CSV
    // ------------------------------------------------------------------

    /// <summary>
    /// CSV: Type,Path,SizeBytes,Files,Percent. Sayılar kültürden bağımsızdır (nokta ondalık),
    /// böylece Excel ve diğer araçlar aynı şekilde okur.
    /// </summary>
    public static string ToCsv(ScanReportData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var builder = new StringBuilder();

        builder.Append("Type,Path,SizeBytes,Files,Percent\r\n");

        foreach (var folder in data.Folders)
        {
            AppendCsvRow(builder, "Folder", folder.Path, folder.Size, folder.FileCount.ToString(CultureInfo.InvariantCulture), folder.Percent);
        }

        foreach (var file in data.LargeFiles)
        {
            AppendCsvRow(builder, "File", file.Path, file.Size, "1", file.Percent);
        }

        return builder.ToString();
    }

    private static void AppendCsvRow(StringBuilder builder, string type, string path, long size, string files, double percent)
    {
        builder.Append(type).Append(',')
            .Append(CsvEscape(path)).Append(',')
            .Append(size.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(files).Append(',')
            .Append(percent.ToString("0.00", CultureInfo.InvariantCulture))
            .Append("\r\n");
    }

    /// <summary>Virgül, tırnak ve satır sonu içeren değerleri tırnaklar; formül gibi başlayan değerleri etkisizleştirir.</summary>
    public static string CsvEscape(string value)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@')
        {
            value = "'" + value;
        }

        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }

    // ------------------------------------------------------------------
    // JSON
    // ------------------------------------------------------------------

    public static string ToJson(ScanReportData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        return JsonSerializer.Serialize(data, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
    }

    // ------------------------------------------------------------------
    // HTML
    // ------------------------------------------------------------------

    /// <summary>Tek dosyalık, dışarıya bağlanmayan (çevrimdışı açılır) koyu temalı HTML rapor.</summary>
    public static string ToHtml(ScanReportData data, ReportLabels labels, IFormatProvider culture)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(culture);

        static string E(string value) => WebUtility.HtmlEncode(value);

        string Size(long bytes) => E(SizeFormatter.Format(bytes, culture));
        string Pct(double value) => E(value.ToString("0.0", culture) + "%");

        var html = new StringBuilder();

        html.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\">");
        html.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        html.Append("<title>").Append(E(labels.Title)).Append(" - ").Append(E(data.RootPath)).Append("</title>");
        html.Append("<style>");
        html.Append("body{margin:0;background:#0a0d17;color:#f2f5ff;font-family:'Segoe UI',system-ui,sans-serif;padding:32px;}");
        html.Append("h1{margin:0 0 4px;font-size:28px}h2{margin:32px 0 12px;font-size:18px}");
        html.Append(".sub{color:#a3adcb;margin-bottom:24px}");
        html.Append(".cards{display:flex;gap:14px;flex-wrap:wrap}");
        html.Append(".card{background:linear-gradient(135deg,#141a31,#0e1224);border:1px solid #222a4a;border-radius:14px;padding:16px 20px;min-width:150px}");
        html.Append(".card b{display:block;font-size:22px;margin-top:4px}.card span{color:#a3adcb;font-size:12px}");
        html.Append("table{width:100%;border-collapse:collapse;background:#0f1322;border:1px solid #222a4a;border-radius:12px;overflow:hidden}");
        html.Append("th,td{text-align:left;padding:9px 14px;border-bottom:1px solid #1c2340;font-size:13px;word-break:break-all}");
        html.Append("th{color:#a3adcb;font-weight:600;background:#121830}td.n,th.n{text-align:right;white-space:nowrap}");
        html.Append(".bar{height:6px;border-radius:3px;background:linear-gradient(90deg,#4c8dff,#8b5cf6)}");
        html.Append(".foot{margin-top:36px;color:#626c8e;font-size:12px}");
        html.Append("</style></head><body>");

        html.Append("<h1>").Append(E(labels.Title)).Append("</h1>");
        html.Append("<div class=\"sub\">").Append(E(data.RootPath)).Append(" &middot; ")
            .Append(E(labels.Generated)).Append(": ")
            .Append(E(data.ScannedAtUtc.ToLocalTime().ToString("g", culture))).Append("</div>");

        html.Append("<div class=\"cards\">");
        AppendCard(html, labels.TotalSize, Size(data.TotalSize));
        AppendCard(html, labels.Files, E(data.TotalFiles.ToString("N0", culture)));
        AppendCard(html, labels.Folders, E(data.TotalFolders.ToString("N0", culture)));
        AppendCard(html, labels.Duration, E(TimeSpan.FromSeconds(data.ElapsedSeconds).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)));
        AppendCard(html, labels.Skipped, E(data.SkippedItems.ToString("N0", culture)));
        html.Append("</div>");

        // Dosya türleri
        html.Append("<h2>").Append(E(labels.Categories)).Append("</h2><table><tr><th>")
            .Append(E(labels.Name)).Append("</th><th class=\"n\">").Append(E(labels.Count)).Append("</th><th class=\"n\">")
            .Append(E(labels.Size)).Append("</th><th class=\"n\">").Append(E(labels.Share)).Append("</th><th style=\"width:22%\"></th></tr>");

        foreach (var category in data.Categories)
        {
            html.Append("<tr><td>").Append(E(category.Category)).Append("</td><td class=\"n\">")
                .Append(E(category.FileCount.ToString("N0", culture))).Append("</td><td class=\"n\">")
                .Append(Size(category.Size)).Append("</td><td class=\"n\">").Append(Pct(category.Percent))
                .Append("</td><td><div class=\"bar\" style=\"width:")
                .Append(Math.Clamp(category.Percent, 0, 100).ToString("0.0", CultureInfo.InvariantCulture))
                .Append("%\"></div></td></tr>");
        }

        html.Append("</table>");

        // Uzantılar
        html.Append("<h2>").Append(E(labels.Extensions)).Append("</h2><table><tr><th>")
            .Append(E(labels.Name)).Append("</th><th>").Append(E(labels.Categories)).Append("</th><th class=\"n\">")
            .Append(E(labels.Count)).Append("</th><th class=\"n\">").Append(E(labels.Size)).Append("</th></tr>");

        foreach (var extension in data.Extensions)
        {
            html.Append("<tr><td>").Append(E(extension.Extension)).Append("</td><td>").Append(E(extension.Category))
                .Append("</td><td class=\"n\">").Append(E(extension.FileCount.ToString("N0", culture)))
                .Append("</td><td class=\"n\">").Append(Size(extension.Size)).Append("</td></tr>");
        }

        html.Append("</table>");

        // Klasörler
        html.Append("<h2>").Append(E(labels.TopFolders)).Append("</h2><table><tr><th>")
            .Append(E(labels.Path)).Append("</th><th class=\"n\">").Append(E(labels.Count)).Append("</th><th class=\"n\">")
            .Append(E(labels.Size)).Append("</th><th class=\"n\">").Append(E(labels.Share)).Append("</th></tr>");

        foreach (var folder in data.Folders)
        {
            html.Append("<tr><td style=\"padding-left:").Append(14 + (folder.Depth - 1) * 18).Append("px\">")
                .Append(E(folder.Path)).Append("</td><td class=\"n\">").Append(E(folder.FileCount.ToString("N0", culture)))
                .Append("</td><td class=\"n\">").Append(Size(folder.Size)).Append("</td><td class=\"n\">")
                .Append(Pct(folder.Percent)).Append("</td></tr>");
        }

        html.Append("</table>");

        // En büyük dosyalar
        html.Append("<h2>").Append(E(labels.LargeFiles)).Append("</h2><table><tr><th>")
            .Append(E(labels.Path)).Append("</th><th class=\"n\">").Append(E(labels.Size)).Append("</th><th class=\"n\">")
            .Append(E(labels.Share)).Append("</th></tr>");

        foreach (var file in data.LargeFiles)
        {
            html.Append("<tr><td>").Append(E(file.Path)).Append("</td><td class=\"n\">").Append(Size(file.Size))
                .Append("</td><td class=\"n\">").Append(Pct(file.Percent)).Append("</td></tr>");
        }

        html.Append("</table><div class=\"foot\">NexDisk</div></body></html>");

        return html.ToString();
    }

    private static void AppendCard(StringBuilder html, string label, string encodedValue)
    {
        html.Append("<div class=\"card\"><span>").Append(WebUtility.HtmlEncode(label)).Append("</span><b>")
            .Append(encodedValue).Append("</b></div>");
    }

    // ------------------------------------------------------------------
    // Yinelenen dosyalar (CSV)
    // ------------------------------------------------------------------

    /// <summary>Yinelenen dosya gruplarını CSV yapar: Group,Path,SizeBytes,WastedBytes (israf yalnızca grubun ilk satırında).</summary>
    public static string DuplicatesToCsv(DuplicateResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var builder = new StringBuilder();

        builder.Append("Group,Path,SizeBytes,GroupWastedBytes\r\n");

        for (var i = 0; i < result.Groups.Count; i++)
        {
            var group = result.Groups[i];

            for (var j = 0; j < group.Paths.Count; j++)
            {
                builder.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(CsvEscape(group.Paths[j])).Append(',')
                    .Append(group.FileSize.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(j == 0 ? group.WastedBytes.ToString(CultureInfo.InvariantCulture) : string.Empty)
                    .Append("\r\n");
            }
        }

        return builder.ToString();
    }
}
