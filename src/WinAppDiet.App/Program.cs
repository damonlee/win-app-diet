namespace WinAppDiet.App;

public static class Program
{
    public const int HelperUnavailable = 2;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--helper", ..])
        {
            return HelperUnavailable;
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run(new MainWindow());
    }
}
