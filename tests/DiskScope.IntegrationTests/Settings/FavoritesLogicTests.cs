using DiskScope.Storage.Settings;

namespace DiskScope.IntegrationTests.Settings;

public sealed class FavoritesLogicTests
{
    [Theory]
    [InlineData(@"D:\Games\", @"D:\Games")]
    [InlineData(@"  D:\Games  ", @"D:\Games")]
    [InlineData("C:", @"C:\")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normalize_TrimsAndFixesDriveRoots(string? input, string expected)
    {
        Assert.Equal(expected, FavoritesLogic.Normalize(input));
    }

    [Fact]
    public void Add_IgnoresDuplicatesCaseInsensitivelyAndBlankValues()
    {
        var list = new List<string>();

        Assert.True(FavoritesLogic.Add(list, @"D:\Games"));
        Assert.False(FavoritesLogic.Add(list, @"d:\games\"));
        Assert.False(FavoritesLogic.Add(list, "   "));

        Assert.Single(list);
    }

    [Fact]
    public void Add_StopsAtMaximum()
    {
        var list = new List<string>();

        for (var i = 0; i < FavoritesLogic.MaxFavorites + 5; i++)
        {
            FavoritesLogic.Add(list, $@"D:\Folder{i}");
        }

        Assert.Equal(FavoritesLogic.MaxFavorites, list.Count);
    }

    [Fact]
    public void Remove_IsCaseInsensitive()
    {
        var list = new List<string> { @"D:\Games", @"E:\Videos" };

        Assert.True(FavoritesLogic.Remove(list, @"d:\GAMES\"));
        Assert.False(FavoritesLogic.Remove(list, @"D:\Games"));
        Assert.Equal(new[] { @"E:\Videos" }, list);
    }

    [Fact]
    public void Contains_FindsNormalizedPath()
    {
        Assert.True(FavoritesLogic.Contains(new[] { @"D:\Games" }, @"D:\Games\"));
        Assert.False(FavoritesLogic.Contains(new[] { @"D:\Games" }, @"D:\Other"));
        Assert.False(FavoritesLogic.Contains(new[] { @"D:\Games" }, ""));
    }

    [Fact]
    public void Clean_RemovesBlankAndDuplicateEntries()
    {
        var cleaned = FavoritesLogic.Clean(new[] { @"D:\A", "", @"d:\a\", @"E:\B", "  " });

        Assert.Equal(new[] { @"D:\A", @"E:\B" }, cleaned);
    }

    [Fact]
    public void Clean_HandlesNull()
    {
        Assert.Empty(FavoritesLogic.Clean(null));
    }

    [Fact]
    public void Validator_CleansFavoritesThemeAndThreshold()
    {
        var settings = new AppSettings
        {
            ThemeMode = "pembe",
            NotifyThresholdPercent = 5,
            FavoriteFolders = new List<string> { @"D:\A", @"d:\a", "" }
        };

        Assert.False(AppSettingsValidator.Validate(settings));

        Assert.Equal("dark", settings.ThemeMode);
        Assert.Equal(90, settings.NotifyThresholdPercent);
        Assert.Equal(new[] { @"D:\A" }, settings.FavoriteFolders);
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    [InlineData("system")]
    public void Validator_AcceptsKnownThemeModes(string mode)
    {
        var settings = new AppSettings { ThemeMode = mode };

        Assert.True(AppSettingsValidator.Validate(settings));
    }

    [Fact]
    public void Validator_RecoversFromNullFavoriteList()
    {
        var settings = new AppSettings { FavoriteFolders = null! };

        Assert.False(AppSettingsValidator.Validate(settings));
        Assert.NotNull(settings.FavoriteFolders);
    }
}
