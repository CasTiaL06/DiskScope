namespace DiskScope.Storage.Settings;

/// <summary>Favori klasör listesini güncelleyen saf mantık (dosya/arayüz kullanmaz).</summary>
public static class FavoritesLogic
{
    public const int MaxFavorites = 20;

    /// <summary>Yolu karşılaştırmaya uygun hâle getirir (boşluk ve sondaki ayraçlar atılır; "C:" -> "C:\").</summary>
    public static string Normalize(string? path)
    {
        var trimmed = (path ?? string.Empty).Trim().TrimEnd('\\', '/');

        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed;
    }

    public static bool Contains(IEnumerable<string> favorites, string path)
    {
        var normalized = Normalize(path);

        return normalized.Length > 0
               && favorites.Any(item => string.Equals(Normalize(item), normalized, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Ekler; zaten varsa, boşsa veya liste doluysa eklemez ve false döner.</summary>
    public static bool Add(List<string> favorites, string path)
    {
        ArgumentNullException.ThrowIfNull(favorites);

        var normalized = Normalize(path);

        if (normalized.Length == 0 || favorites.Count >= MaxFavorites || Contains(favorites, normalized))
        {
            return false;
        }

        favorites.Add(normalized);
        return true;
    }

    public static bool Remove(List<string> favorites, string path)
    {
        ArgumentNullException.ThrowIfNull(favorites);

        var normalized = Normalize(path);

        return favorites.RemoveAll(item =>
            string.Equals(Normalize(item), normalized, StringComparison.OrdinalIgnoreCase)) > 0;
    }

    /// <summary>Boş ve yinelenen kayıtları ayıklar, en fazla <see cref="MaxFavorites"/> öğe bırakır.</summary>
    public static List<string> Clean(IEnumerable<string>? items)
    {
        var result = new List<string>();

        foreach (var item in items ?? Enumerable.Empty<string>())
        {
            if (result.Count >= MaxFavorites)
            {
                break;
            }

            Add(result, item);
        }

        return result;
    }
}
