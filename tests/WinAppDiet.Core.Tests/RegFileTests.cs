using Microsoft.Win32;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Tests;

public class RegFileTests
{
    private const string Header = "Windows Registry Editor Version 5.00\r\n\r\n";
    private const string Root = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static RegNode EveryKind(string name = "A") => new(name,
    [
        new("", RegistryValueKind.String, "default"),
        new("@", RegistryValueKind.String, "at"),
        new("한글 \"이름\" \\", RegistryValueKind.String, "값 \"인용\" C:\\x\\"),
        new("Lines", RegistryValueKind.String, "a\r\nb\tc"),
        new("Empty", RegistryValueKind.String, ""),
        new("Broken", RegistryValueKind.String, "x\uD800y"),
        new("Expand", RegistryValueKind.ExpandString, "%ProgramFiles%\\앱"),
        new("Multi", RegistryValueKind.MultiString, new[] { "하나", "two" }),
        new("MultiEmpty", RegistryValueKind.MultiString, Array.Empty<string>()),
        new("Dword", RegistryValueKind.DWord, -1),
        new("Qword", RegistryValueKind.QWord, long.MinValue + 5),
        new("Bin", RegistryValueKind.Binary, new byte[] { 0, 255, 16 }),
        new("BinEmpty", RegistryValueKind.Binary, Array.Empty<byte>()),
    ],
    [
        new("Child [x]", [new("V", RegistryValueKind.DWord, 7)], [new("Deep", [], [])]),
        new("Empty child", [], []),
    ]);

    [Theory]
    [InlineData(Hive.LocalMachine64)]
    [InlineData(Hive.LocalMachine32)]
    [InlineData(Hive.CurrentUser)]
    public void Round_trips_every_value_kind(Hive hive)
    {
        var key = new AppKey(hive, "A");
        var node = EveryKind();

        var (parsedKey, parsed) = RegFile.Parse(RegFile.Write(key, node));

        Assert.Equal(key, parsedKey);
        Assert.Equal(node.ComputeFingerprint(), parsed.ComputeFingerprint());
        Assert.Equal(node.Values.Select(v => v.Data), parsed.Values.Select(v => v.Data));
    }

    [Fact]
    public void Writes_the_regedit_format()
    {
        var text = RegFile.Write(new AppKey(Hive.LocalMachine32, "A"), Make.Node(("DisplayName", "Astro"), ("Size", 26)));

        Assert.Equal(
            "Windows Registry Editor Version 5.00\r\n\r\n"
            + @"[HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\A]" + "\r\n"
            + "\"DisplayName\"=\"Astro\"\r\n\"Size\"=dword:0000001a\r\n\r\n", text);
    }

    [Fact]
    public void Refuses_values_it_cannot_restore()
    {
        var node = new RegNode("A", [new("X", RegistryValueKind.Unknown, Array.Empty<byte>())], []);
        Assert.Throws<NotSupportedException>(() => RegFile.Write(Make.Key(), node));
    }

    [Theory]
    [InlineData("[" + Root + "]\r\n")]
    [InlineData("[" + Root + "\\]\r\n")]
    [InlineData("[" + Root + "Evil\\A]\r\n")]
    [InlineData(@"[HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Run]" + "\r\n")]
    [InlineData("[-" + Root + "\\A]\r\n")]
    [InlineData("[" + Root + "\\A]\r\n\"X\"=-\r\n")]
    [InlineData("[" + Root + "\\A]\r\n[" + Root + "\\B]\r\n")]
    [InlineData("[" + Root + "\\A\\\\B]\r\n")]
    [InlineData("[" + Root + "\\A]\r\n\"X\"=dword:zz\r\n")]
    [InlineData("[" + Root + "\\A]\r\n\"X\"=\"unterminated\r\n")]
    [InlineData("\"X\"=\"1\"\r\n")]
    [InlineData("")]
    public void Rejects_anything_outside_one_app_key(string body) =>
        Assert.Throws<FormatException>(() => RegFile.Parse(Header + body));

    [Fact]
    public void Rejects_a_missing_header() =>
        Assert.Throws<FormatException>(() => RegFile.Parse("[" + Root + "\\A]\r\n"));
}
