namespace DiskScope.Scanning;

/// <summary>Tarama sonucundaki klasör ve dosya adlarında arama yapar.</summary>
public static class ScanSearch
{
    private const int MaxCandidates = 2000;

    /// <summary>
    /// Adında <paramref name="query"/> geçen klasör ve dosyaları büyükten küçüğe sıralı döndürür.
    /// Büyük klasörler önce gezilir; iptal edilebilir.
    /// </summary>
    public static IReadOnlyList<ScanNode> Find(
        ScanResult result,
        string query,
        int max = 40,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (string.IsNullOrWhiteSpace(query) || max <= 0)
        {
            return Array.Empty<ScanNode>();
        }

        query = query.Trim();

        var matches = new List<ScanNode>();
        var stack = new Stack<ScanNode>();
        var visited = 0;

        stack.Push(result.Root);

        while (stack.Count > 0 && matches.Count < MaxCandidates)
        {
            if ((++visited & 0xFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var node = stack.Pop();
            var children = node.Children;

            // Sondan başa itilir; böylece en büyük alt öğe önce işlenir.
            for (var i = children.Count - 1; i >= 0; i--)
            {
                var child = children[i];

                if (child.IsSmallFilesGroup)
                {
                    continue;
                }

                if (child.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(child);
                }

                if (child.IsDirectory)
                {
                    stack.Push(child);
                }
            }
        }

        return matches
            .OrderByDescending(node => node.Size)
            .Take(max)
            .ToList();
    }
}
