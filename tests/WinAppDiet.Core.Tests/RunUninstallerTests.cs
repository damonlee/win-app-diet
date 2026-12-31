using System.ComponentModel;
using WinAppDiet.Core.Removal;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Tests;

public sealed class RunUninstallerTests : IDisposable
{
    private const string Code = "{11111111-2222-3333-4444-555555555555}";
    private readonly RemovalFixture _f = new();
    private ParsedCommand? _ran;

    public RunUninstallerTests() => _f.Files.Add(@"D:\Games\A\un.exe");

    public void Dispose() => _f.Dispose();

    private Task<OperationResult> Run(ScannedApp app, int exitCode, bool removes = false, Exception? error = null) =>
        new RunUninstallerOperation(_f.Services, (command, _) =>
        {
            _ran = command;
            if (removes)
            {
                _f.Registry.Delete(app.App.Key);
            }

            return error is null ? Task.FromResult(exitCode) : Task.FromException<int>(error);
        }).RunAsync(app, _f.Log, default);

    [Fact]
    public async Task Reports_removed_when_the_key_disappears()
    {
        var app = _f.Register(uninstall: "\"D:\\Games\\A\\un.exe\" /S");

        Assert.Equal(Outcome.Removed, (await Run(app, 0, removes: true)).Outcome);
        Assert.Equal(new ParsedCommand(@"D:\Games\A\un.exe", "/S", null), _ran);
        Assert.Contains(_f.Log.Entries, e => e.Kind == LogKind.Run && e.Detail.Contains("0"));
        Assert.False(_f.Attempts.WasTried(app.App));
    }

    [Fact]
    public async Task Remembers_the_attempt_when_the_key_stays()
    {
        var app = _f.Register();

        Assert.Equal(Outcome.StillInstalled, (await Run(app, 0)).Outcome);
        Assert.Equal(Reason.UninstallFailed, _f.Classifier.Classify(app.App).Reason);

        Assert.Equal(Outcome.Removed, (await Run(_f.Classifier.Classify(app.App), 0, removes: true)).Outcome);
    }

    [Theory]
    [InlineData(3010)]
    [InlineData(1641)]
    public async Task Reports_a_required_restart(int code)
    {
        var app = _f.Register();
        Assert.Equal(Outcome.RestartRequired, (await Run(app, code)).Outcome);
        Assert.False(_f.Attempts.WasTried(app.App));
    }

    [Fact]
    public async Task Uninstalls_msi_products_directly()
    {
        _f.Msi.Registered.Add(Code);
        var app = _f.Register(uninstall: "MsiExec.exe /I" + Code);

        await Run(app, 0, removes: true);

        Assert.Equal(("/X" + Code, "msiexec.exe"), (_ran!.Arguments, Path.GetFileName(_ran.Executable).ToLowerInvariant()));
    }

    [Fact]
    public async Task Cancelled_elevation_is_not_an_attempt()
    {
        var app = _f.Register();
        Assert.Equal(Outcome.Cancelled, (await Run(app, 0, error: new Win32Exception(1223))).Outcome);
        Assert.False(_f.Attempts.WasTried(app.App));
    }

    [Fact]
    public async Task Cancelled_msi_is_not_an_attempt()
    {
        _f.Msi.Registered.Add(Code);
        var app = _f.Register(uninstall: "MsiExec.exe /X" + Code);
        Assert.Equal(Outcome.Cancelled, (await Run(app, 1602)).Outcome);
        Assert.False(_f.Attempts.WasTried(app.App));
    }

    [Fact]
    public async Task Does_not_run_a_missing_uninstaller()
    {
        var app = _f.Register();
        _f.Files.Remove(@"D:\Games\A\un.exe");

        Assert.Equal(Outcome.Skipped, (await Run(app, 0)).Outcome);
        Assert.Null(_ran);
    }
}
