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
            if (registry.Read(key) is { } node && AppReader.Read(key, node) is { } app)
            {
                result.Add(classifier.Classify(app));
            }
        }

        attempts.Prune(result.Select(r => r.App));
        return result;
    }, ct);
}
