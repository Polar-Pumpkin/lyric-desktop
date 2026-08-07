using LyricOverlay.Core.Startup;

namespace LyricOverlay.Core.Tests;

public sealed class AutoStartManagerTests
{
    private sealed class FakeAutoStartStore : IAutoStartStore
    {
        public Dictionary<string, string> Values { get; } = new();

        public string? Read(string name) => Values.GetValueOrDefault(name);

        public void Write(string name, string command) => Values[name] = command;

        public void Remove(string name) => Values.Remove(name);
    }

    private static AutoStartManager Create(FakeAutoStartStore store) =>
        new(store, () => "\"C:\\app\\LyricOverlay.App.exe\"");

    [Fact]
    public void Apply_WhenEnabled_WritesProviderCommandUnderName()
    {
        var store = new FakeAutoStartStore();
        var manager = Create(store);

        manager.Apply("LyricOverlay", true);

        Assert.Equal("\"C:\\app\\LyricOverlay.App.exe\"", store.Values["LyricOverlay"]);
    }

    [Fact]
    public void Apply_WhenDisabled_RemovesValue()
    {
        var store = new FakeAutoStartStore();
        store.Values["LyricOverlay"] = "some-old-command";
        var manager = Create(store);

        manager.Apply("LyricOverlay", false);

        Assert.False(store.Values.ContainsKey("LyricOverlay"));
    }

    [Fact]
    public void Apply_WhenDisabledAndAbsent_IsNoOp()
    {
        var store = new FakeAutoStartStore();
        var manager = Create(store);

        manager.Apply("LyricOverlay", false);

        Assert.Empty(store.Values);
    }
}
