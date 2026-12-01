using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Tests.V3;

public sealed class ConfigStoreV3Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lyric-v3-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public ConfigStoreV3Tests()
    {
        Directory.CreateDirectory(_dir);
        _path = Path.Combine(_dir, "config.json");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void MissingFile_ReturnsDefaultWithoutError()
    {
        var result = new ConfigStore(_path).Load();
        Assert.Null(result.Error);
        Assert.NotEmpty(result.Config.Layouts);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var store = new ConfigStore(_path);
        var config = DefaultConfig.Create();
        config.Hotkeys.NextLayout = "Ctrl+Shift+N";
        store.Save(config);
        store.Save(config); // second save exercises File.Replace over an existing file

        var result = store.Load();
        Assert.Null(result.Error);
        Assert.Equal("Ctrl+Shift+N", result.Config.Hotkeys.NextLayout);
        Assert.False(File.Exists(_path + ".tmp"));
    }

    [Fact]
    public void CorruptFile_IsBackedUpAndReported()
    {
        File.WriteAllText(_path, "{ not json");
        var store = new ConfigStore(_path, () => new DateTime(2026, 12, 1, 8, 9, 10));

        var result = store.Load();

        Assert.NotNull(result.Error);
        Assert.NotEmpty(result.Config.Layouts);
        var backup = Path.Combine(_dir, "config.corrupt-20261201-080910.json");
        Assert.Equal(backup, result.BackupPath);
        Assert.Equal("{ not json", File.ReadAllText(backup));
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public void InterruptedWrite_LeavesOriginalIntact()
    {
        var store = new ConfigStore(_path);
        store.Save(DefaultConfig.Create());
        var original = File.ReadAllText(_path);

        // Simulate a crash after the temp file was partially written but before the swap.
        File.WriteAllText(_path + ".tmp", "{ partial");

        Assert.Equal(original, File.ReadAllText(_path));
        Assert.Null(store.Load().Error);

        store.Save(DefaultConfig.Create()); // a stale temp file must not block the next save
        Assert.Null(store.Load().Error);
    }

    [Fact]
    public void OlderVersion_UsesLegacyReader()
    {
        File.WriteAllText(_path, """{ "Elements": [] }""");
        var called = false;

        var result = new ConfigStore(_path).Load(_ =>
        {
            called = true;
            return DefaultConfig.Create();
        });

        Assert.True(called);
        Assert.Null(result.Error);
        Assert.Equal(2, ConfigStore.ReadVersion("""{ "Elements": [] }"""));
    }
}
