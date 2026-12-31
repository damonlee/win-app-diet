using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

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
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        var pipe = NamedPipeServerStreamAcl.Create(
            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);
        try
        {
            using var process = await StartAsync(executable, $"{Argument} {name} {user}", elevate);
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
    public static async Task RunAsync(string pipeName, string mainUserSid, IPrivilegedActions actions, CancellationToken ct)
    {
        await using var pipe = new NamedPipeClientStream(
            ".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(ConnectTimeout, ct);
        await HelperServer.RunAsync(pipe, actions, WindowsIdentity.GetCurrent().User?.Value == mainUserSid, ct);
    }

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
}
