using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Privileged;

/// <summary>관리자 도우미 프로세스를 띄우고 연결한다.</summary>
public static partial class HelperProcess
{
    public const string Argument = "--helper";
    private const int ElevationDeclined = 1223;
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(30);

    /// <summary>메인 앱에서 부른다. UAC를 거절하면 OperationCanceledException.</summary>
    public static Task<Stream> LaunchAsync(CancellationToken ct) => LaunchAsync(Environment.ProcessPath!, elevate: true, ct);

    public static async Task<Stream> LaunchAsync(string executable, bool elevate, CancellationToken ct)
    {
        var user = WindowsIdentity.GetCurrent().User!;
        var name = $"win-app-diet-{Guid.NewGuid():N}";
        var security = new PipeSecurity();
        // 도우미가 메인 앱의 계정을 여기서 읽는다.
        security.SetOwner(user);
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        var pipe = NamedPipeServerStreamAcl.Create(
            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);
        try
        {
            using var process = await StartAsync(executable, $"{Argument} {name}", elevate);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(ConnectTimeout);
            var connected = pipe.WaitForConnectionAsync(timeout.Token);
            var exited = process.WaitForExitAsync(timeout.Token);
            if (await Task.WhenAny(connected, exited) == exited && !pipe.IsConnected)
            {
                throw new IOException("The administrator helper did not start.");
            }

            try
            {
                await connected;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new IOException("The administrator helper did not connect in time.");
            }

            if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var client) || client != process.Id)
            {
                throw new IOException("An unexpected process connected.");
            }

            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync();
            throw;
        }
    }

    /// <summary>도우미 프로세스에서 부른다. 메인 앱의 연결이 끊기면 끝난다.</summary>
    /// <exception cref="UnauthorizedAccessException">같은 실행 파일이 아닌 프로그램이 도우미를 부렸다.</exception>
    public static async Task RunAsync(string pipeName, IPrivilegedActions actions, CancellationToken ct)
    {
        await using var pipe = new NamedPipeClientStream(
            ".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(ConnectTimeout, ct);
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || !IsSameProgram((int)server))
        {
            throw new UnauthorizedAccessException("An unexpected program started the administrator helper.");
        }

        // 명령줄은 누구나 꾸밀 수 있으므로 계정은 pipe에서 직접 읽는다.
        var sameUser = pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is { } owner
            && owner.Equals(WindowsIdentity.GetCurrent().User);
        await HelperServer.RunAsync(pipe, actions, sameUser, ct);
    }

    private static bool IsSameProgram(int processId) =>
        WindowsProcessInspector.GetImagePath(processId) is { } image
        && image.Equals(WindowsProcessInspector.GetImagePath(Environment.ProcessId), StringComparison.OrdinalIgnoreCase);

    // UAC 창이 떠 있는 동안 Process.Start가 막히므로 UI 스레드 밖에서 실행한다.
    private static Task<Process> StartAsync(string executable, string arguments, bool elevate) => Task.Run(() =>
    {
        try
        {
            return Process.Start(new ProcessStartInfo(executable, arguments)
            {
                UseShellExecute = elevate,
                Verb = elevate ? "runas" : "",
            }) ?? throw new IOException("The administrator helper did not start.");
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ElevationDeclined)
        {
            throw new OperationCanceledException(e.Message, e);
        }
    });

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafeHandle pipe, out uint processId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafeHandle pipe, out uint processId);
}
