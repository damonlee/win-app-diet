using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Scanning;

public sealed class AppScanner(IUninstallRegistry registry, AppClassifier classifier, AttemptStore attempts)
{
    public Task<IReadOnlyList<ScannedApp>> ScanAsync(CancellationToken ct) => Task.Run<IReadOnlyList<ScannedApp>>(() =>
    {
        var result = new List<ScannedApp>();
        foreach (var key in registry.List())
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (registry.Read(key) is { } node && AppReader.Read(key, node) is { } app)
                {
                    result.Add(classifier.Classify(app));
                }
            }
            catch (UnauthorizedAccessException)
            {
                // 읽을 수 없는 항목 하나 때문에 검사 전체를 멈추지 않는다.
            }
        }

        attempts.Prune(result.Select(r => r.App));
        return result;
    }, ct);
}
