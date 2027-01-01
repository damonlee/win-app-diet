using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Privileged;

/// <summary>관리자 도우미에게 동작을 맡긴다. 일괄 작업 한 번에 하나를 만들어 UAC를 한 번만 띄운다.</summary>
public sealed class ElevatedPrivilegedActions(Func<CancellationToken, Task<Stream>> connect) : IPrivilegedActions, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Stream? _stream;
    private HelperChannel? _channel;
    private bool _broken;
    private int _lastId;

    public async Task PrepareAsync(AppKey key, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await ConnectAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task DeleteKeyAsync(AppKey key, string fingerprint, CancellationToken ct) =>
        SendAsync(new HelperRequest(0, "delete", key.Hive, key.Name, fingerprint), ct);

    public Task RecycleFolderAsync(AppKey key, string fingerprint, CancellationToken ct) =>
        SendAsync(new HelperRequest(0, "recycle", key.Hive, key.Name, fingerprint), ct);

    public Task RecycleShortcutAsync(AppKey key, string fingerprint, string shortcutPath, CancellationToken ct) =>
        SendAsync(new HelperRequest(0, "shortcut", key.Hive, key.Name, fingerprint, shortcutPath), ct);

    public Task RestoreAsync(string regText, CancellationToken ct) =>
        SendAsync(new HelperRequest(0, "restore", RegText: regText), ct);

    public async ValueTask DisposeAsync()
    {
        if (_stream is not null)
        {
            await _stream.DisposeAsync();
        }

        _gate.Dispose();
    }

    private async Task<HelperChannel> ConnectAsync(CancellationToken ct)
    {
        if (_broken)
        {
            throw new IOException("The administrator helper is no longer running.");
        }

        if (_channel is null)
        {
            try
            {
                _stream = await connect(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // 앱마다 권한 창을 다시 띄우지 않는다.
                _broken = true;
                throw;
            }

            _channel = new HelperChannel(_stream);
        }

        return _channel;
    }

    private async Task SendAsync(HelperRequest request, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var channel = await ConnectAsync(ct);
            request = request with { Id = ++_lastId };
            HelperResponse? response;
            try
            {
                await channel.WriteAsync(request, ct);
                response = await channel.ReadAsync<HelperResponse>(ct);
            }
            catch
            {
                _broken = true;
                throw;
            }

            if (response is null || response.Id != request.Id)
            {
                _broken = true;
                throw new IOException("The administrator helper stopped unexpectedly.");
            }

            if (!response.Ok)
            {
                throw response.AccessDenied ? new UnauthorizedAccessException(response.Error)
                    : response.PermanentlyDeleted ? new PermanentlyDeletedException(response.Error ?? "")
                    : new IOException(response.Error);
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
