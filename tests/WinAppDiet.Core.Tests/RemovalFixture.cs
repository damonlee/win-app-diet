using WinAppDiet.Core.Files;
using WinAppDiet.Core.Privileged;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Tests;

public sealed class ListLog : IOperationLog
{
    public List<(LogKind Kind, string Detail, bool Failed)> Entries { get; } = [];
    public void Write(LogKind kind, string detail, bool failed = false) => Entries.Add((kind, detail, failed));
}

public sealed class FakeRecycleBin(FakeFileSystem fs) : IRecycleBin
{
    public List<string> Sent { get; } = [];
    public Func<string, Exception?> Fail { get; set; } = _ => null;

    public void Send(string path)
    {
        if (Fail(path) is { } error)
        {
            throw error;
        }

        Sent.Add(path);
        fs.Remove(path);
    }
}

/// <summary>실제 Core 부품에 Windows 어댑터만 가짜로 끼운 환경.</summary>
public sealed class RemovalFixture : IDisposable, IShortcutSource, IProcessInspector
{
    private readonly TempFolder _temp = new();

    public FakeFileSystem Files { get; } = new FakeFileSystem().Add(@"D:\Games", @"C:\");
    public FakeRegistry Registry { get; } = new();
    public FakeMsiCatalog Msi { get; } = new();
    public FakeRecycleBin Bin { get; }
    public ListLog Log { get; } = new();
    public List<Shortcut> Links { get; } = [];
    public List<string> Running { get; } = [];
    public AttemptStore Attempts { get; }
    public BackupStore Backups { get; private set; }
    public string BackupPath => _temp.File("backups");
    public LocalPrivilegedActions Local { get; }
    public AppClassifier Classifier { get; }

    public RemovalFixture()
    {
        Bin = new FakeRecycleBin(Files);
        Attempts = new AttemptStore(_temp.File("attempts.json"));
        Backups = new BackupStore(BackupPath);
        Classifier = new AppClassifier(Files, Msi, Attempts);
        var guard = new FolderGuard(Files, FolderGuard.SystemFolders());
        var shortcuts = new ShortcutFinder(this, Files, guard);
        Local = new LocalPrivilegedActions(Registry, guard, shortcuts, this, Bin);
        Services = new RemovalServices(Registry, Files, Classifier, Attempts, Backups, guard, shortcuts, this, Local);
    }

    public RemovalServices Services { get; set; }

    IReadOnlyList<Shortcut> IShortcutSource.List() => Links;
    IReadOnlyList<string> IProcessInspector.FindRunning(string folder) => Running;

    public void Dispose() => _temp.Dispose();

    /// <summary>폴더를 만들 수 없는 경로를 써서 백업을 실패시킨다.</summary>
    public void BreakBackups()
    {
        File.WriteAllText(_temp.File("file"), "");
        Services = Services with { Backups = new BackupStore(_temp.File(@"file\backups")) };
    }

    public ScannedApp Register(string name = "A", string? location = @"D:\Games\A", string? uninstall = @"D:\Games\A\un.exe", Hive hive = Hive.LocalMachine32)
    {
        var values = new List<(string, object)> { ("DisplayName", name) };
        if (location is not null)
        {
            values.Add(("InstallLocation", location));
        }

        if (uninstall is not null)
        {
            values.Add(("UninstallString", uninstall));
        }

        var key = Make.Key(name, hive);
        Registry.Nodes[key] = Make.Node([.. values]);
        return Classifier.Classify(AppReader.Read(key, Registry.Nodes[key])!);
    }

    /// <summary>사용자가 확인 창에서 excluded만 빼고 모두 승인한 것으로 본다.</summary>
    public Task<OperationResult> RemoveEntry(ScannedApp app, params string[] excluded) =>
        new RemoveEntryOperation(Services, Set(Links.Select(l => l.Path).Except(excluded, StringComparer.OrdinalIgnoreCase))).RunAsync(app, Log, default);

    public Task<OperationResult> Force(ScannedApp app, bool entryOnly = false) =>
        new ForceRemoveOperation(Services, Set(entryOnly ? [] : [app.App.InstallLocation ?? ""]), entryOnly).RunAsync(app, Log, default);

    public static HashSet<string> Set(IEnumerable<string> paths) => new(paths, StringComparer.OrdinalIgnoreCase);

    public bool Has(ScannedApp app) => Registry.Nodes.ContainsKey(app.App.Key);
}
