using System.IO.Pipes;
using WinAppDiet.Core;
using WinAppDiet.Core.Privileged;

namespace WinAppDiet.App.Tests;

/// <summary>실제 exe를 일반 권한 도우미로 띄운다. 없는 키만 요청하므로 시스템은 바뀌지 않는다.</summary>
public class HelperProcessTests
{
    private static readonly string Exe = Path.Combine(AppContext.BaseDirectory, "win-app-diet.exe");

    [Fact]
    public async Task Real_helper_process_refuses_another_program()
    {
        await using var actions = new ElevatedPrivilegedActions(ct => HelperProcess.LaunchAsync(Exe, elevate: false, ct));

        // 테스트 실행기는 win-app-diet.exe가 아니므로, 도우미는 요청을 처리하지 않고 끝나야 한다.
        var error = await Assert.ThrowsAnyAsync<IOException>(() => actions
            .DeleteKeyAsync(new AppKey(Hive.LocalMachine64, "win-app-diet-no-such-app"), "F", default)
            .WaitAsync(TimeSpan.FromSeconds(20)));

        Assert.NotEqual("The entry changed after it was checked.", error.Message);
    }

    /// <summary>도우미를 같은 프로세스에서 돌리면 양쪽 실행 파일과 계정이 같다.</summary>
    [Fact]
    public async Task Helper_serves_the_same_program_and_user()
    {
        var name = "wad-test-" + Guid.NewGuid();
        await using var main = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var helper = HelperProcess.RunAsync(name, new WindowsAdapters().Local, default);
        await main.WaitForConnectionAsync().WaitAsync(TimeSpan.FromSeconds(20));
        await using (var actions = new ElevatedPrivilegedActions(_ => Task.FromResult<Stream>(main)))
        {
            // 계정이 다르다고 보면 항목을 읽기 전에 다른 오류로 거부한다.
            var error = await Assert.ThrowsAsync<IOException>(() => actions
                .RecycleFolderAsync(new AppKey(Hive.LocalMachine64, "win-app-diet-no-such-app"), "F", default)
                .WaitAsync(TimeSpan.FromSeconds(20)));
            Assert.Equal("The entry changed after it was checked.", error.Message);
        }

        await helper.WaitAsync(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task A_program_that_never_connects_is_reported() =>
        await Assert.ThrowsAsync<IOException>(() =>
            HelperProcess.LaunchAsync(Path.Combine(Environment.SystemDirectory, "whoami.exe"), elevate: false, default)
                .WaitAsync(TimeSpan.FromSeconds(20)));
}
