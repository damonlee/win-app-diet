using System.Security;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Privileged;

/// <summary>관리자 도우미 쪽 루프. 메인 앱의 요청도 그대로 믿지 않는다.</summary>
public static class HelperServer
{
    private const string Restore = "restore";

    /// <param name="sameUser">다른 관리자 계정이면 그 계정의 휴지통으로 들어가므로 파일을 옮기지 않는다.</param>
    public static async Task RunAsync(Stream pipe, IPrivilegedActions actions, bool sameUser, CancellationToken ct)
    {
        var channel = new HelperChannel(pipe);
        string? firstOp = null;
        try
        {
            while (true)
            {
                HelperRequest? request;
                try
                {
                    request = await channel.ReadAsync<HelperRequest>(ct);
                }
                catch (InvalidDataException e)
                {
                    await channel.WriteAsync(new HelperResponse(0, false, e.Message), ct);
                    return;
                }

                if (request is null)
                {
                    return;
                }

                // 되살린 항목을 근거로 폴더를 지우게 하지 못하도록, 복원하는 연결은 복원 한 번만 한다.
                var allowed = firstOp is null || (firstOp != Restore && request.Op != Restore);
                firstOp ??= request.Op;
                await channel.WriteAsync(
                    allowed
                        ? await HandleAsync(request, actions, sameUser, ct)
                        : new HelperResponse(request.Id, false, "Restoring cannot be combined with other operations."),
                    ct);
            }
        }
        catch (IOException)
        {
            // 메인 앱이 끝났다. 도우미도 조용히 끝난다.
        }
    }

    private static async Task<HelperResponse> HandleAsync(
        HelperRequest request, IPrivilegedActions actions, bool sameUser, CancellationToken ct)
    {
        try
        {
            await ExecuteAsync(request, actions, sameUser, ct);
            return new HelperResponse(request.Id, true);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException)
        {
            return new HelperResponse(request.Id, false, e.Message, AccessDenied: true);
        }
        catch (Exception e)
        {
            return new HelperResponse(request.Id, false, e.Message, PermanentlyDeleted: e is PermanentlyDeletedException);
        }
    }

    private static Task ExecuteAsync(HelperRequest request, IPrivilegedActions actions, bool sameUser, CancellationToken ct)
    {
        if (request.Op == Restore)
        {
            var text = request.RegText ?? throw new InvalidDataException("Missing backup text.");
            RequireMachineKey(RegFile.Parse(text).Key);
            return actions.RestoreAsync(text, ct);
        }

        if (request is not { Hive: { } hive, Name: { } name, Fingerprint: { } fingerprint })
        {
            throw new InvalidDataException("Missing key.");
        }

        var key = RequireMachineKey(new AppKey(hive, name));
        switch (request.Op)
        {
            case "delete":
                return actions.DeleteKeyAsync(key, fingerprint, ct);
            case "recycle" or "shortcut" when !sameUser:
                throw new IOException("The administrator is a different account.");
            case "recycle":
                return actions.RecycleFolderAsync(key, fingerprint, ct);
            case "shortcut":
                return actions.RecycleShortcutAsync(key, fingerprint, request.Path ?? throw new InvalidDataException("Missing path."), ct);
            default:
                throw new InvalidDataException("Unknown operation.");
        }
    }

    private static AppKey RequireMachineKey(AppKey key) =>
        key.Hive is Hive.LocalMachine64 or Hive.LocalMachine32 && !string.IsNullOrWhiteSpace(key.Name) && !key.Name.Contains('\\')
            ? key
            : throw new InvalidDataException("Key is not allowed.");
}
