using Microsoft.Win32;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Tests;

public sealed class BackupStoreTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly BackupStore _store;

    public BackupStoreTests() => _store = new BackupStore(_temp.File("backups"));

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("Castlevania: Belmont's Curse")]
    [InlineData("CON")]
    [InlineData("a/b?*|<>\"")]
    public void Saves_and_lists(string name)
    {
        var app = Make.App(name: name);
        var node = Make.Node(("DisplayName", name));

        var path = _store.Save(app, node);

        var info = Assert.Single(_store.List());
        Assert.Equal((path, app.Key, name), (info.Path, info.Key, info.DisplayName));
        Assert.Equal(node.ComputeFingerprint(), _store.Load(path).Node.ComputeFingerprint());
    }

    [Fact]
    public void Never_overwrites_an_earlier_backup()
    {
        var paths = Enumerable.Range(0, 20).Select(i => _store.Save(Make.App(), Make.Node(("DisplayName", "A"), ("N", i)))).ToList();

        Assert.Equal(20, paths.Distinct().Count());
        Assert.Equal(20, _store.List().Count);
    }

    [Fact]
    public void Leaves_no_file_when_the_value_cannot_be_restored()
    {
        var node = new RegNode("A", [new("X", RegistryValueKind.Unknown, Array.Empty<byte>())], []);

        Assert.Throws<NotSupportedException>(() => _store.Save(Make.App(), node));
        Assert.False(Directory.Exists(_temp.File("backups")) && Directory.EnumerateFiles(_temp.File("backups")).Any());
    }

    [Fact]
    public void List_skips_damaged_files()
    {
        _store.Save(Make.App(), Make.Node(("DisplayName", "A")));
        File.WriteAllText(_temp.File(@"backups\bad.reg"), "nope");

        Assert.Single(_store.List());
    }
}
