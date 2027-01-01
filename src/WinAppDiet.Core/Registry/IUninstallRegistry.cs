using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace WinAppDiet.Core.Registry;

public sealed record RegValue(string Name, RegistryValueKind Kind, object Data);

public sealed record RegNode(string Name, IReadOnlyList<RegValue> Values, IReadOnlyList<RegNode> Children)
{
    public string? GetString(string name) => Find(name)?.Data as string;

    public int? GetInt(string name) => Find(name)?.Data as int?;

    /// <summary>값과 하위 키가 같으면 읽은 순서와 관계없이 같은 지문을 만든다.</summary>
    public string ComputeFingerprint()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Unicode);
        WriteTo(writer);
        writer.Flush();
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    private RegValue? Find(string name) =>
        Values.FirstOrDefault(v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private void WriteTo(BinaryWriter writer)
    {
        writer.Write(Values.Count);
        foreach (var value in Values.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase))
        {
            writer.Write(value.Name);
            writer.Write((int)value.Kind);
            string[] parts = value.Data switch
            {
                byte[] bytes => [Convert.ToHexString(bytes)],
                string[] strings => strings,
                var other => [Convert.ToString(other, System.Globalization.CultureInfo.InvariantCulture) ?? ""],
            };
            writer.Write(parts.Length);
            foreach (var part in parts)
            {
                // 짝이 맞지 않는 서로게이트도 구분되도록 UTF-16 값을 그대로 쓴다.
                writer.Write(part.Length);
                foreach (var c in part)
                {
                    writer.Write((ushort)c);
                }
            }
        }

        writer.Write(Children.Count);
        foreach (var child in Children.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            writer.Write(child.Name);
            child.WriteTo(writer);
        }
    }
}

public interface IUninstallRegistry
{
    IReadOnlyList<AppKey> List();

    /// <summary>키가 없으면 null. 환경 변수는 풀지 않는다.</summary>
    /// <exception cref="UnauthorizedAccessException">키가 있지만 읽을 수 없다.</exception>
    RegNode? Read(AppKey key);

    void Delete(AppKey key);

    /// <exception cref="IOException">같은 키가 이미 있다.</exception>
    void Create(AppKey key, RegNode node);
}
