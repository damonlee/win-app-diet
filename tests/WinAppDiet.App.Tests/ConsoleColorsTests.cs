using System.Windows;
using System.Windows.Media;

namespace WinAppDiet.App.Tests;

public class ConsoleColorsTests
{
    private const double ReadableContrast = 4.5;

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void Every_line_is_readable(string theme)
    {
        var colors = (ResourceDictionary)Application.LoadComponent(new Uri($"/win-app-diet;component/Styles/Console.{theme}.xaml", UriKind.Relative));
        var background = Luminance(colors["LogBackground"]);
        Assert.Equal(theme == "Light", background > 0.5);
        foreach (var key in new[] { "LogText", "LogDelete", "LogError", "LogTime" })
        {
            var text = Luminance(colors[key]);
            var contrast = (Math.Max(text, background) + 0.05) / (Math.Min(text, background) + 0.05);
            Assert.True(contrast >= ReadableContrast, $"{key}: {contrast:F1}");
        }
    }

    private static double Luminance(object brush)
    {
        var c = ((SolidColorBrush)brush).Color;
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    private static double Linear(byte value)
    {
        var v = value / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }
}
