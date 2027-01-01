using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinAppDiet.Core.Privileged;

public sealed record HelperRequest(
    int Id, string Op, Hive? Hive = null, string? Name = null, string? Fingerprint = null, string? Path = null, string? RegText = null);

/// <param name="AccessDenied">권한 부족과 그 밖의 실패를 메인 앱이 구분할 수 있게 한다.</param>
/// <param name="PermanentlyDeleted">휴지통을 거치지 않고 지워졌다. 메인 앱은 작업 전체를 멈춘다.</param>
public sealed record HelperResponse(int Id, bool Ok, string? Error = null, bool AccessDenied = false, bool PermanentlyDeleted = false);

/// <summary>한 줄에 JSON 하나를 주고받는다.</summary>
public sealed class HelperChannel(Stream stream)
{
    public const int MaxLineBytes = 4 * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly byte[] _buffer = new byte[16 * 1024];
    private int _start, _end;

    public async Task WriteAsync<T>(T message, CancellationToken ct)
    {
        byte[] line = [.. JsonSerializer.SerializeToUtf8Bytes(message, Options), (byte)'\n'];
        if (line.Length > MaxLineBytes)
        {
            throw new InvalidDataException("Message is too long.");
        }

        await stream.WriteAsync(line, ct);
        await stream.FlushAsync(ct);
    }

    /// <summary>연결이 끝났으면 null.</summary>
    /// <exception cref="InvalidDataException">너무 길거나 JSON이 아니다.</exception>
    public async Task<T?> ReadAsync<T>(CancellationToken ct) where T : class
    {
        var line = new ArrayBufferWriter<byte>();
        while (true)
        {
            var chunk = _buffer.AsMemory(_start, _end - _start);
            var newline = chunk.Span.IndexOf((byte)'\n');
            var take = newline < 0 ? chunk : chunk[..newline];
            if (line.WrittenCount + take.Length > MaxLineBytes)
            {
                throw new InvalidDataException("Message is too long.");
            }

            line.Write(take.Span);
            if (newline >= 0)
            {
                _start += newline + 1;
                try
                {
                    return JsonSerializer.Deserialize<T>(line.WrittenSpan, Options) ?? throw new InvalidDataException("Empty message.");
                }
                catch (JsonException e)
                {
                    throw new InvalidDataException("Malformed message.", e);
                }
            }

            _start = 0;
            _end = await stream.ReadAsync(_buffer, ct);
            if (_end == 0)
            {
                return null;
            }
        }
    }
}
