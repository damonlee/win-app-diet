using WinAppDiet.App.Services;

namespace WinAppDiet.App.Tests;

public sealed class CrashReportTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"win-app-diet-tests-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    [Fact]
    public void Writes_the_whole_error_to_a_file()
    {
        var error = new TypeInitializationException("Outer", new BadImageFormatException("한글 inner"));

        var path = CrashReport.Write(_folder, error);

        Assert.Equal(_folder, Path.GetDirectoryName(path));
        var text = File.ReadAllText(path!);
        Assert.Contains("TypeInitializationException", text);
        Assert.Contains("한글 inner", text);
    }

    [Fact]
    public void Keeps_every_report()
    {
        var paths = Enumerable.Range(0, 3).Select(_ => CrashReport.Write(_folder, new InvalidOperationException())).ToList();
        Assert.Equal(3, paths.Distinct().Count());
    }

    [Fact]
    public void An_unwritable_folder_does_not_hide_the_original_error()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, "file");
        File.WriteAllText(file, "");
        Assert.Null(CrashReport.Write(file, new InvalidOperationException()));
    }

    [Fact]
    public void Shows_the_root_cause()
    {
        var error = new TypeInitializationException("Outer", new BadImageFormatException("root cause"));
        Assert.Equal("root cause", CrashReport.Cause(error));
        Assert.Equal("BadImageFormatException", CrashReport.Cause(new TypeInitializationException("Outer", new BadImageFormatException(""))));
    }
}
