#if DEBUG
using WinAppDiet.App.Design;

namespace WinAppDiet.App.Tests;

public class DesignDataTests
{
    [Fact]
    public void Fills_every_part_of_the_window_without_waiting()
    {
        var model = DesignData.Main;
        Assert.NotEmpty(model.Rows);
        Assert.Equal(1, model.SelectedCount);
        Assert.Contains(model.Rows, r => r.CanOpenFolder);
        Assert.Contains(model.Rows, r => !r.CanOpenFolder);
        Assert.All(model.Tabs, t => Assert.True(t.Count > 0));
        Assert.NotEmpty(model.Panel.Lines);
        Assert.NotEmpty(DesignData.Confirm.Sections);
        Assert.NotEmpty(DesignData.Backups);
    }
}
#endif
