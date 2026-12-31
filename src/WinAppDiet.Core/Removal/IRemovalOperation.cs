namespace WinAppDiet.Core.Removal;

public enum Outcome { Removed, Skipped, Failed, Cancelled, StillInstalled, RestartRequired, InUse, NeedsEntryOnlyConfirmation }

/// <param name="Detail">번역하지 않는 값(프로그램 이름, enum 이름, 시스템 오류).</param>
public sealed record OperationResult(Outcome Outcome, string? Detail = null);

public interface IRemovalOperation
{
    Task<OperationResult> RunAsync(ScannedApp app, IOperationLog log, CancellationToken ct);
}
