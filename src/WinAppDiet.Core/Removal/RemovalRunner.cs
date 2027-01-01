using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Removal;

public sealed class RemovalRunner
{
    /// <summary>결과가 null이면 처리 중이라는 뜻이다.</summary>
    public event Action<AppKey, OperationResult?>? Progress;

    /// <param name="stop">처리 중인 앱은 끝까지 마치고 다음 앱부터 멈춘다.</param>
    public async Task RunAsync(IReadOnlyList<ScannedApp> apps, IRemovalOperation operation, IOperationLog log, CancellationToken stop)
    {
        var stopped = false;
        foreach (var app in apps)
        {
            var key = app.App.Key;
            if (stopped || stop.IsCancellationRequested)
            {
                Progress?.Invoke(key, new OperationResult(Outcome.Cancelled));
                continue;
            }

            Progress?.Invoke(key, null);
            log.Write(LogKind.App, app.App.DisplayName);
            OperationResult result;
            try
            {
                result = await operation.RunAsync(app, log, CancellationToken.None);
            }
            catch (OperationCanceledException e)
            {
                // 관리자 권한을 거절했다. 남은 앱마다 다시 묻지 않는다.
                stopped = true;
                log.Write(LogKind.Error, e.Message, failed: true);
                result = new OperationResult(Outcome.Cancelled);
            }
            catch (Exception e)
            {
                // 휴지통이 듣지 않으면 다음 앱도 되돌릴 수 없게 지워질 수 있다.
                stopped = e is PermanentlyDeletedException;
                log.Write(LogKind.Error, e.Message, failed: true);
                result = new OperationResult(Outcome.Failed, e.Message);
            }

            Progress?.Invoke(key, result);
        }
    }
}
