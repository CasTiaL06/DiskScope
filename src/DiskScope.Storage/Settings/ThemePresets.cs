namespace DiskScope.Storage.Settings;

/// <summary>Vurgu rengi (tema) seçenekleri.</summary>
public static class ThemePresets
{
    public const string Default = "neon";

    public static readonly IReadOnlyList<string> All = ["neon", "aqua", "sunset"];

    public static bool IsKnown(string? id) => id is not null && All.Contains(id);
}
