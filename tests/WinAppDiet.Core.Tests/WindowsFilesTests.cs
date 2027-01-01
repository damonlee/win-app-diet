using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Tests;

public sealed class RecycleBinTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Sends_a_folder_to_the_recycle_bin()
    {
        var folder = Directory.CreateDirectory(_temp.File("app")).FullName;
        File.WriteAllText(Path.Combine(folder, "a.txt"), "x");

        new WindowsRecycleBin().Send(folder);

        Assert.False(Directory.Exists(folder));
        var info = Assert.Single(FindInRecycleBin(folder));
        var data = info.Replace("$I", "$R");
        Assert.Equal("x", File.ReadAllText(Path.Combine(data, "a.txt")));
        Directory.Delete(data, recursive: true);
        File.Delete(info);
    }

    [Fact]
    public void Fails_when_the_path_does_not_exist() =>
        Assert.ThrowsAny<IOException>(() => new WindowsRecycleBin().Send(_temp.File("none")));

    private static IEnumerable<string> FindInRecycleBin(string original)
    {
        var bin = $@"{Path.GetPathRoot(original)}$Recycle.Bin\{WindowsIdentity.GetCurrent().User}";
        return Directory.EnumerateFiles(bin, "$I*").Where(f => Encoding.Unicode.GetString(File.ReadAllBytes(f)[28..]).TrimEnd('\0') == original);
    }

    [Fact]
    public void Notices_when_an_item_did_not_reach_the_bin()
    {
        var recycled = new WindowsRecycleBin.Sink();
        recycled.PostDeleteItem(0, 0, 0, created: 1);
        Assert.False(recycled.DeletedPermanently);

        var gone = new WindowsRecycleBin.Sink();
        gone.PostDeleteItem(0, 0, 0, created: 0);
        Assert.True(gone.DeletedPermanently);

        var failed = new WindowsRecycleBin.Sink();
        failed.PostDeleteItem(0, 0, unchecked((int)0x80004005), created: 0);
        Assert.False(failed.DeletedPermanently);
    }
}

public sealed class RecycleBinInUseTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Fails_and_keeps_a_folder_in_use()
    {
        var folder = Directory.CreateDirectory(_temp.File("busy")).FullName;
        var file = Path.Combine(folder, "a.txt");
        using (new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => new WindowsRecycleBin().Send(folder));
        }

        Assert.True(File.Exists(file));
    }
}

public sealed class ProcessInspectorTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Finds_programs_running_from_a_folder()
    {
        var folder = Directory.CreateDirectory(_temp.File("run")).FullName;
        var exe = Path.Combine(folder, "wad-test.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
        using var process = Process.Start(new ProcessStartInfo(exe, "-n 30 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        try
        {
            var inspector = new WindowsProcessInspector();
            Assert.Equal(["wad-test.exe"], inspector.FindRunning(folder));
            Assert.Equal(["wad-test.exe"], inspector.FindRunning(folder.ToUpperInvariant() + "\\"));
            Assert.Empty(inspector.FindRunning(folder[..^1]));
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }
    }

    [Fact]
    public void Sees_services_without_admin_rights() =>
        Assert.Contains("services.exe", new WindowsProcessInspector().FindRunning(Environment.SystemDirectory), StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Refuses_to_answer_when_programs_cannot_be_listed() =>
        Assert.Throws<IOException>(() => new WindowsProcessInspector(_ => null).FindRunning(_temp.Path));

    [Fact]
    public void Ignores_a_single_program_that_cannot_be_read()
    {
        var inspector = new WindowsProcessInspector(id => id == Environment.ProcessId ? @"\Device\X\a.exe" : null);
        Assert.Empty(inspector.FindRunning(_temp.Path));
    }
}
