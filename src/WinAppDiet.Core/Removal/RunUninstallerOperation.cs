using System.ComponentModel;
using System.Diagnostics;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Removal;

/// <summary>앱 자체의 제거 프로그램을 실행한다.</summary>
public sealed class RunUninstallerOperation(RemovalServices services, Func<ParsedCommand, CancellationToken, Task<int>> run) : IRemovalOperation
{
    private const int ElevationDeclined = 1223, MsiUserExit = 1602, RestartRequired = 3010, RestartInitiated = 1641;

    public async Task<OperationResult> RunAsync(ScannedApp app, IOperationLog log, CancellationToken ct)
    {
        var allowed = app.Verdict == Verdict.Normal || app.Reason == Reason.UninstallFailed;
        if (!allowed
            || EntrySteps.Recheck(services, app, log) is null
            || CommandLine.Parse(app.App.UninstallString, services.Files) is not { } command)
        {
            return new OperationResult(Outcome.Skipped);
        }

        if (command.MsiProductCode is { } code)
        {
            // /I로 등록된 항목은 제거가 아니라 변경 화면을 연다.
            command = new ParsedCommand(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), "/X" + code, code);
        }

        log.Write(LogKind.Run, $"{command.Executable} {command.Arguments}".TrimEnd());
        int exitCode;
        try
        {
            exitCode = await run(command, ct);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ElevationDeclined)
        {
            log.Write(LogKind.Run, e.Message, failed: true);
            return new OperationResult(Outcome.Cancelled);
        }

        log.Write(LogKind.Run, $"exit code {exitCode}");
        var removed = services.Registry.Read(app.App.Key) is null;
        log.Write(LogKind.Verify, Registry.RegFile.FullPath(app.App.Key), failed: !removed);
        if (exitCode is RestartRequired or RestartInitiated)
        {
            return new OperationResult(Outcome.RestartRequired);
        }

        if (removed)
        {
            return new OperationResult(Outcome.Removed);
        }

        if (command.MsiProductCode is not null && exitCode == MsiUserExit)
        {
            return new OperationResult(Outcome.Cancelled);
        }

        services.Attempts.MarkTried(app.App);
        return new OperationResult(Outcome.StillInstalled);
    }

    public static async Task<int> StartProcessAsync(ParsedCommand command, CancellationToken ct)
    {
        using var process = Process.Start(new ProcessStartInfo(command.Executable, command.Arguments)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(command.Executable) ?? "",
        });
        if (process is null)
        {
            return 0;
        }

        await process.WaitForExitAsync(ct);
        return process.ExitCode;
    }
}
