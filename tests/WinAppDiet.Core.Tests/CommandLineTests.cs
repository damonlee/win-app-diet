using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Tests;

public class CommandLineTests
{
    private const string Guid = "{11111111-2222-3333-4444-555555555555}";

    [Theory]
    [InlineData("\"C:\\A B\\un.exe\" /S", @"C:\A B\un.exe", "/S")]
    [InlineData("\"C:\\A B\\un.exe\"", @"C:\A B\un.exe", "")]
    [InlineData(@"C:\Program Files\A B\uninst.exe /S", @"C:\Program Files\A B\uninst.exe", "/S")]
    [InlineData(@"C:\A\UN.EXE", @"C:\A\UN.EXE", "")]
    [InlineData(@"C:\A\remove.cmd now", @"C:\A\remove.cmd", "now")]
    [InlineData("winget uninstall --id X", "winget", "uninstall --id X")]
    public void Splits_executable_and_arguments(string text, string exe, string args)
    {
        var parsed = CommandLine.Parse(text, new FakeFileSystem());

        Assert.Equal(new ParsedCommand(exe, args, null), parsed);
    }

    [Fact]
    public void Prefers_the_candidate_that_exists()
    {
        var fs = new FakeFileSystem().Add(@"C:\my.exe files\un.exe");

        var parsed = CommandLine.Parse(@"C:\my.exe files\un.exe /S", fs);

        Assert.Equal(new ParsedCommand(@"C:\my.exe files\un.exe", "/S", null), parsed);
    }

    [Theory]
    [InlineData("MsiExec.exe /I" + Guid)]
    [InlineData("msiexec /x " + Guid + " /qn")]
    [InlineData("\"C:\\Windows\\System32\\msiexec.exe\" /X" + Guid)]
    public void Extracts_msi_product_code(string text)
    {
        Assert.Equal(Guid, CommandLine.Parse(text, new FakeFileSystem())?.MsiProductCode);
    }

    [Fact]
    public void Expands_environment_variables()
    {
        var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "A", "un.exe");

        Assert.Equal(expected, CommandLine.Parse(@"%ProgramFiles%\A\un.exe", new FakeFileSystem())?.Executable);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("\"")]
    public void Returns_null_when_there_is_no_command(string? text)
    {
        Assert.Null(CommandLine.Parse(text, new FakeFileSystem()));
    }

    [Theory]
    [InlineData(@"C:\Program Files\A B\remove.vbs /S", @"C:\Program Files\A B\remove.vbs", "/S")]
    [InlineData(@"C:\Program Files\A B\uninstall /S", @"C:\Program Files\A B\uninstall.exe", "/S")]
    [InlineData("\"C:\\Program Files\\A B\\uninstall\" /S", @"C:\Program Files\A B\uninstall.exe", "/S")]
    public void Finds_existing_uninstallers_without_a_usual_extension(string text, string exe, string args)
    {
        var fs = new FakeFileSystem().Add(@"C:\Program Files\A B\remove.vbs", @"C:\Program Files\A B\uninstall.exe");
        Assert.Equal(new ParsedCommand(exe, args, null), CommandLine.Parse(text, fs));
    }

    [Fact]
    public void A_folder_is_not_taken_for_the_uninstaller()
    {
        var fs = new FakeFileSystem().Add(@"C:\Foo 1.0 beta\remove.vbs", @"C:\Foo 1.0\x.txt");
        Assert.Equal(@"C:\Foo 1.0 beta\remove.vbs", CommandLine.Parse(@"C:\Foo 1.0 beta\remove.vbs /S", fs)?.Executable);
    }

    [Fact]
    public void A_folder_with_a_dot_is_not_taken_for_a_missing_uninstaller()
    {
        var fs = new FakeFileSystem().Add(@"C:\Foo 1.0\x.txt");
        Assert.Null(CommandLine.Parse(@"C:\Foo 1.0 beta\remove.vbs /S", fs));
    }

    [Fact]
    public void A_folder_named_like_a_program_is_skipped()
    {
        var fs = new FakeFileSystem().Add(@"C:\my.exe\x.txt", @"C:\my.exe files\un.exe");
        Assert.Equal(@"C:\my.exe files\un.exe", CommandLine.Parse(@"C:\my.exe files\un.exe /S", fs)?.Executable);
    }

    [Fact]
    public void An_ambiguous_path_is_not_guessed() =>
        Assert.Null(CommandLine.Parse(@"C:\Program Files\A B\remove.vbs /S", new FakeFileSystem()));
}
