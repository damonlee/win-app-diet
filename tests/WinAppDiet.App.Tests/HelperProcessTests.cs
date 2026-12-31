using WinAppDiet.Core;
using WinAppDiet.Core.Privileged;

namespace WinAppDiet.App.Tests;

/// <summary>실제 exe를 일반 권한 도우미로 띄운다. 없는 키만 요청하므로 시스템은 바뀌지 않는다.</summary>
public class HelperProcessTests
{
    private static readonly string Exe = Path.Combine(AppContext.BaseDirectory, "win-app-diet.exe");

    [Fact]
    public async Task Real_helper_process_answers()
    {
        await using var actions = new ElevatedPrivilegedActions(ct => HelperProcess.LaunchAsync(Exe, elevate: false, ct));

        var error = await Assert.ThrowsAsync<IOException>(() => actions
            .DeleteKeyAsync(new AppKey(Hive.LocalMachine64, "win-app-diet-no-such-app"), "F", default)
            .WaitAsync(TimeSpan.FromSeconds(20)));

        Assert.Equal("The entry changed after it was checked.", error.Message);
    }

    [Fact]
    public async Task A_program_that_never_connects_is_reported() =>
        await Assert.ThrowsAsync<IOException>(() =>
            HelperProcess.LaunchAsync(Path.Combine(Environment.SystemDirectory, "whoami.exe"), elevate: false, default)
                .WaitAsync(TimeSpan.FromSeconds(20)));
}
