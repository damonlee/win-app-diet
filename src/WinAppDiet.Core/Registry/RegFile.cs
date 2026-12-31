using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace WinAppDiet.Core.Registry;

/// <summary>앱 키 하나를 .reg 형식으로 쓰고, 그 범위를 벗어나지 않는 파일만 읽는다.</summary>
public static class RegFile
{
    private const string Header = "Windows Registry Editor Version 5.00";
    private const string Uninstall = @"\Microsoft\Windows\CurrentVersion\Uninstall\";

    private static readonly (Hive Hive, string Prefix)[] Roots =
    [
        (Hive.LocalMachine64, @"HKEY_LOCAL_MACHINE\SOFTWARE" + Uninstall),
        (Hive.LocalMachine32, @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node" + Uninstall),
        (Hive.CurrentUser, @"HKEY_CURRENT_USER\Software" + Uninstall),
    ];

    public static string FullPath(AppKey key) => Roots.First(r => r.Hive == key.Hive).Prefix + key.Name;

    /// <exception cref="NotSupportedException">그대로 되돌릴 수 없는 값이 있다.</exception>
    public static string Write(AppKey key, RegNode node)
    {
        var text = new StringBuilder(Header).Append("\r\n\r\n");
        WriteNode(text, FullPath(key), node);
        return text.ToString();
    }

    /// <exception cref="FormatException">앱 키 하나의 백업이 아니다.</exception>
    public static (AppKey Key, RegNode Node) Parse(string text)
    {
        var lines = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Split('\n');
        if (lines[0] != Header)
        {
            throw new FormatException("Unexpected header.");
        }

        AppKey? appKey = null;
        Builder? root = null, current = null;
        foreach (var line in lines.Skip(1).Where(l => l.Length > 0))
        {
            if (line[0] == '[')
            {
                var (key, path) = ParseKeyLine(line);
                if (appKey is not null && !SameKey(appKey.Value, key))
                {
                    throw new FormatException("More than one app key.");
                }

                appKey ??= key;
                root ??= new Builder(key.Name);
                current = path.Aggregate(root, (node, name) => node.Child(name));
            }
            else
            {
                (current ?? throw new FormatException("Value before key.")).Values.Add(ParseValue(line));
            }
        }

        return appKey is null ? throw new FormatException("No key.") : (appKey.Value, root!.Build());
    }

    private static void WriteNode(StringBuilder text, string path, RegNode node)
    {
        EnsurePrintable(path);
        text.Append('[').Append(path).Append("]\r\n");
        foreach (var value in node.Values)
        {
            EnsurePrintable(value.Name);
            text.Append(value.Name.Length == 0 ? "@" : Quote(value.Name)).Append('=').Append(Format(value)).Append("\r\n");
        }

        text.Append("\r\n");
        foreach (var child in node.Children)
        {
            WriteNode(text, $@"{path}\{child.Name}", child);
        }
    }

    private static string Format(RegValue value) => value.Kind switch
    {
        RegistryValueKind.String when IsPrintable((string)value.Data) => Quote((string)value.Data),
        RegistryValueKind.String => Hex("hex(1):", Utf16((string)value.Data + '\0')),
        RegistryValueKind.ExpandString => Hex("hex(2):", Utf16((string)value.Data + '\0')),
        RegistryValueKind.MultiString => Hex("hex(7):", Utf16(string.Concat(((string[])value.Data).Select(s => s + '\0')) + '\0')),
        RegistryValueKind.DWord => "dword:" + ((int)value.Data).ToString("x8", CultureInfo.InvariantCulture),
        RegistryValueKind.QWord => Hex("hex(b):", BitConverter.GetBytes((long)value.Data)),
        RegistryValueKind.Binary => Hex("hex:", (byte[])value.Data),
        RegistryValueKind.None => Hex("hex(0):", (byte[])value.Data),
        _ => throw new NotSupportedException($"Unsupported registry value type: {value.Name}"),
    };

    private static (AppKey, string[]) ParseKeyLine(string line)
    {
        if (line[^1] != ']')
        {
            throw new FormatException("Malformed key.");
        }

        var path = line[1..^1];
        foreach (var (hive, prefix) in Roots)
        {
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var parts = path[prefix.Length..].Split('\\');
                if (parts.Any(string.IsNullOrWhiteSpace))
                {
                    break;
                }

                return (new AppKey(hive, parts[0]), parts[1..]);
            }
        }

        throw new FormatException("Key is not an uninstall entry.");
    }

    private static RegValue ParseValue(string line)
    {
        string name;
        int equals;
        if (line[0] == '@')
        {
            (name, equals) = ("", 1);
        }
        else
        {
            (name, equals) = Unquote(line, 0);
        }

        if (equals >= line.Length || line[equals] != '=')
        {
            throw new FormatException("Malformed value.");
        }

        var data = line[(equals + 1)..];
        if (data.StartsWith('"'))
        {
            var (text, end) = Unquote(data, 0);
            return end == data.Length
                ? new RegValue(name, RegistryValueKind.String, text)
                : throw new FormatException("Malformed string.");
        }

        if (data.StartsWith("dword:", StringComparison.Ordinal))
        {
            return new RegValue(name, RegistryValueKind.DWord,
                int.TryParse(data[6..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number)
                    ? number
                    : throw new FormatException("Malformed dword."));
        }

        var colon = data.IndexOf(':');
        var bytes = colon < 0 ? throw new FormatException("Unknown value type.") : ParseHex(data[(colon + 1)..]);
        return data[..colon] switch
        {
            "hex" => new RegValue(name, RegistryValueKind.Binary, bytes),
            "hex(0)" => new RegValue(name, RegistryValueKind.None, bytes),
            "hex(1)" => new RegValue(name, RegistryValueKind.String, FromUtf16(bytes)),
            "hex(2)" => new RegValue(name, RegistryValueKind.ExpandString, FromUtf16(bytes)),
            "hex(7)" => new RegValue(name, RegistryValueKind.MultiString, SplitMulti(FromUtf16(bytes))),
            "hex(b)" when bytes.Length == 8 => new RegValue(name, RegistryValueKind.QWord, BitConverter.ToInt64(bytes)),
            _ => throw new FormatException("Unknown value type."),
        };
    }

    private static string Quote(string text) => $"\"{text.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    private static (string Text, int End) Unquote(string line, int start)
    {
        if (line[start] != '"')
        {
            throw new FormatException("Expected a quoted string.");
        }

        var text = new StringBuilder();
        for (var i = start + 1; i < line.Length; i++)
        {
            if (line[i] == '"')
            {
                return (text.ToString(), i + 1);
            }

            if (line[i] == '\\' && ++i == line.Length)
            {
                break;
            }

            text.Append(line[i]);
        }

        throw new FormatException("Unterminated string.");
    }

    private static string Hex(string prefix, byte[] bytes) =>
        prefix + string.Join(',', bytes.Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));

    private static byte[] ParseHex(string text) => text.Length == 0
        ? []
        : [.. text.Split(',').Select(p => byte.TryParse(p, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b)
            ? b
            : throw new FormatException("Malformed hex data."))];

    // Encoding.Unicode는 짝이 맞지 않는 서로게이트를 바꿔 버리므로 메모리를 그대로 옮긴다.
    private static byte[] Utf16(string text) => MemoryMarshal.AsBytes(text.AsSpan()).ToArray();

    private static string FromUtf16(byte[] bytes)
    {
        var text = bytes.Length % 2 == 0
            ? new string(MemoryMarshal.Cast<byte, char>(bytes))
            : throw new FormatException("Malformed string data.");
        return text.EndsWith('\0') ? text[..^1] : text;
    }

    private static string[] SplitMulti(string text) =>
        text.Length == 0 ? [] : (text.EndsWith('\0') ? text[..^1] : text).Split('\0');

    private static bool IsPrintable(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsControl(text[i]))
            {
                return false;
            }

            if (char.IsSurrogate(text[i]) && !(i + 1 < text.Length && char.IsSurrogatePair(text[i], text[++i])))
            {
                return false;
            }
        }

        return true;
    }

    private static void EnsurePrintable(string name)
    {
        if (!IsPrintable(name))
        {
            throw new NotSupportedException("Unsupported characters in a registry name.");
        }
    }

    private static bool SameKey(AppKey a, AppKey b) =>
        a.Hive == b.Hive && a.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase);

    private sealed class Builder(string name)
    {
        private readonly List<Builder> _children = [];

        public List<RegValue> Values { get; } = [];

        public Builder Child(string childName)
        {
            var child = _children.Find(c => c.Name.Equals(childName, StringComparison.OrdinalIgnoreCase));
            if (child is null)
            {
                _children.Add(child = new Builder(childName));
            }

            return child;
        }

        public RegNode Build() => new(Name, Values, [.. _children.Select(c => c.Build())]);

        private string Name => name;
    }
}
