using RouteFit.Core;
using Xunit;

public class SettingsTests
{
    [Fact]
    public void SaveLoad_RoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rf-{Guid.NewGuid():N}.json");
        var store = new SettingsStore(path);
        var s = AppSettings.Default with { SelectedEndpointId = "abc", Theme = "light" };
        store.Save(s);
        var loaded = store.Load();
        Assert.Equal("abc", loaded.SelectedEndpointId);
        Assert.Equal("light", loaded.Theme);
        File.Delete(path);
    }

    [Fact]
    public void Invalid_Theme_Falls_Back_To_Dark()
    {
        var s = SettingsStore.Validate(AppSettings.Default with { Theme = "neon" });
        Assert.Equal("dark", s.Theme);
    }

    [Fact]
    public void SplitTunnel_Entries_Are_Trimmed_And_Deduped()
    {
        var s = SettingsStore.Validate(AppSettings.Default with
        {
            SplitTunnelInclude = new[] { " app.exe ", "APP.exe", "other.exe", "  " },
        });
        Assert.Equal(new[] { "app.exe", "other.exe" }, s.SplitTunnelInclude);
    }

    [Fact]
    public void Corrupt_Json_Is_Surfaced_Not_Silently_Reset()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rf-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ this is not json ");
        var store = new SettingsStore(path);
        Assert.Throws<SettingsException>(() => store.Load());
        File.Delete(path);
    }
}
