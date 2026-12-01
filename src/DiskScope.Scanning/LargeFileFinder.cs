namespace DiskScope.Scanning;

/// <summary>Tarama sonucundaki en büyük dosyaları bulur (küçük dosya grupları sayılmaz).</summary>
public static class LargeFileFinder
{
    /// <summary>En büyük <paramref name="count"/> dosyayı büyükten küçüğe sıralı döndürür.</summary>
    public static IReadOnlyList<ScanNode> Find(ScanResult result, int count = 100)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (count <= 0)
        {
            return Array.Empty<ScanNode>();
        }

        // En küçük elemanı hızlıca atabilmek için min-heap kullanılır; bellek count ile sınırlıdır.
        var heap = new PriorityQueue<ScanNode, long>();
        var stack = new Stack<ScanNode>();

        stack.Push(result.Root);

        while (stack.Count > 0)
        {
            var node = stack.Pop();

            foreach (var child in node.Children)
            {
                // Alt öğeler büyükten küçüğe sıralıdır: heap doluysa ve bu öğe en küçüğün altındaysa gerisi de elenir.
                if (heap.Count >= count && heap.TryPeek(out _, out var smallest) && child.Size <= smallest)
                {
                    break;
                }

                if (child.IsDirectory)
                {
                    stack.Push(child);
                }
                else if (!child.IsSmallFilesGroup)
                {
                    heap.Enqueue(child, child.Size);

                    if (heap.Count > count)
                    {
                        heap.Dequeue();
                    }
                }
            }
        }

        var items = new List<ScanNode>(heap.Count);

        while (heap.TryDequeue(out var item, out _))
        {
            items.Add(item);
        }

        items.Reverse();

        return items;
    }
}
