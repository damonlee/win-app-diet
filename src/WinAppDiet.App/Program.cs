using WinAppDiet.Core;
using WinAppDiet.Core.Privileged;

namespace WinAppDiet.App;

public static class Program
{
    private const int HelperFailed = 2;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args is [HelperProcess.Argument, ..])
        {
            return args is [_, var pipe, var user] ? RunHelper(pipe, user) : HelperFailed;
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run(new MainWindow());
    }

    private static int RunHelper(string pipe, string user)
    {
        try
        {
            HelperProcess.RunAsync(pipe, user, new WindowsAdapters().Local, CancellationToken.None).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return HelperFailed;
        }
    }
}
