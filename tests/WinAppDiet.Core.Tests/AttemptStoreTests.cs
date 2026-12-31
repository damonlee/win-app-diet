using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Tests;

public sealed class AttemptStoreTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private string FilePath => _temp.File(@"sub\attempts.json");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Survives_restart_and_matches_fingerprint()
    {
        var app = Make.App();
        new AttemptStore(FilePath).MarkTried(app);
        var store = new AttemptStore(FilePath);

        Assert.True(store.WasTried(app));
        Assert.False(store.WasTried(app with { Fingerprint = "other" }));
        Assert.False(store.WasTried(app with { Key = Make.Key("A", Hive.CurrentUser) }));
    }

    [Fact]
    public void Prune_keeps_current_apps()
    {
        var store = new AttemptStore(FilePath);
        store.MarkTried(Make.App(name: "A"));
        store.MarkTried(Make.App(name: "B"));

        store.Prune([Make.App(name: "A")]);

        var reloaded = new AttemptStore(FilePath);
        Assert.True(reloaded.WasTried(Make.App(name: "A")));
        Assert.False(reloaded.WasTried(Make.App(name: "B")));
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("null")]
    public void Reads_damaged_file_as_empty(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, content);

        Assert.False(new AttemptStore(FilePath).WasTried(Make.App()));
    }
}
